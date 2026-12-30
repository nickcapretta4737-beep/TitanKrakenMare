using System;
using System.Collections.Concurrent;
using Assets.Scripts;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Inventory;
using Assets.Scripts.Networking;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Entities;
using Assets.Scripts.Objects.Items;
using HarmonyLib;
using LaunchPadBooster.Networking;
using UnityEngine;

namespace KrakenMare;

// Native secondary-use traffic identifies a hand only. Bind the completed
// hold to the exact stack and its owner, even if inventory changes in transit.
public sealed class BandageRequest : INetworkMessage
{
    internal int Seed,Quantity;
    internal bool Deep,Left;
    internal long Body,Stack;
    public void Serialize(RocketBinaryWriter w)
    {
        w.WriteInt32(Seed);w.WriteBoolean(Deep);w.WriteBoolean(Left);
        w.WriteInt64(Body);w.WriteInt64(Stack);w.WriteInt32(Quantity);
    }
    public void Deserialize(RocketBinaryReader r)
    {
        Seed=r.ReadInt32();Deep=r.ReadBoolean();Left=r.ReadBoolean();
        Body=r.ReadInt64();Stack=r.ReadInt64();Quantity=r.ReadInt32();
    }
    public void Process(long sender)=>Rescue.QueueBandage(sender,this);
}

internal static partial class Rescue
{
    internal const string BandageId="ItemKrakenBandage";
    internal const int BandageLimit=5, BandageBatch=2;
    private const float WrapSeconds=1.5f;
    private static BandageRequest wrapping;
    private static readonly ConcurrentQueue<(long Sender,BandageRequest Request)> dressings=new();

    private static void ResetBandages()
    {
        wrapping=null;
        while(dressings.TryDequeue(out _)){}
    }

    private static bool CanWrap(Human user,Stackable roll)
    {
        if(!user || !roll || roll.PrefabName!=BandageId || roll.IsBeingDestroyed ||
           roll.IsCursor || roll.IsBroken || roll.Quantity is <1 or >BandageLimit ||
           roll.ParentSlot==null || roll.ParentSlot.Get()!=roll ||
           (roll.ParentSlot!=user.LeftHandSlot && roll.ParentSlot!=user.RightHandSlot) ||
           user.IsDead || user.IsBeingDestroyed || user.IsCursor || user.IsBroken ||
           user.State!=EntityState.Alive || user.IsRagdoll || user.IsSleeping)return false;
        var damage=user.DamageState;
        return damage!=null && !damage.Defend && float.IsFinite(damage.MaxDamage) &&
               damage.Total>0 && damage.Total<damage.MaxDamage;
    }

    // InventoryManager starts the same progress bar, hold and release
    // handling as duct tape. A preview never changes health or inventory.
    [HarmonyPrefix,HarmonyPatch(typeof(Item),nameof(Item.OnUseSecondary))]
    private static bool Wrap(Item __instance,bool __0,ref Thing.DelayedActionInstance __result)
    {
        if(__instance is not Stackable roll || roll.PrefabName!=BandageId ||
           !Titan.IsWorld(WorldManager.CurrentWorldId))return true;
        __result=null;
        if(__0)return false;
        wrapping=null;
        var user=InventoryManager.ParentHuman;
        if(!user || !user.IsLocalPlayer || InventoryManager.ActiveHandSlot?.Get()!=roll ||
           !CanWrap(user,roll))return false;
        wrapping=new BandageRequest{
            Seed=WorldManager.Seed,Deep=WorldManager.CurrentWorldId==Titan.Deep,
            Body=user.ReferenceId,Stack=roll.ReferenceId,Quantity=roll.Quantity,
            Left=user.LeftHandSlot==roll.ParentSlot
        };
        __result=new Thing.DelayedActionInstance(WrapSeconds){
            ActionMessage="Apply bandage",
            ExtendedMessage="Restore up to 25 health. Release to cancel.",
            ActionSoundHash=DuctTape.DuctTapeUsingHash,
            ActionCompleteSoundHash=DuctTape.DuctTapeFinishedHash
        };
        return false;
    }

    // Stationeers also calls this on a cancelled hold, with a partial ratio.
    [HarmonyPrefix,HarmonyPatch(typeof(InventoryManager),"UseSecondaryComplete")]
    private static bool FinishWrap(InventoryManager __instance)
    {
        var request=wrapping;
        if(request==null)return true;
        wrapping=null;
        if(__instance.LastCompletedRatio!=1f || WorldManager.IsGamePaused)return false;
        var user=InventoryManager.ParentHuman;
        if(!user || !user.IsLocalPlayer || user.ReferenceId!=request.Body ||
           InventoryManager.ActiveHandSlot!=(request.Left ? user.LeftHandSlot : user.RightHandSlot) ||
           InventoryManager.ActiveHandSlot?.Get() is not Stackable roll ||
           roll.ReferenceId!=request.Stack || roll.Quantity!=request.Quantity || !CanWrap(user,roll))return false;
        if(NetworkManager.IsClient)request.SendToHost();
        else ApplyBandage(user,request);
        return false;
    }

    internal static void QueueBandage(long sender,BandageRequest request)
    {
        if(sender==-1 || request.Body<=0 || request.Stack<=0 ||
           request.Quantity is <1 or >BandageLimit || dressings.Count>=64)return;
        dressings.Enqueue((sender,request));
    }

    private static void ReceiveBandages()
    {
        if(!NetworkManager.IsServer || dressings.IsEmpty)return;
        for(int i=0;i<8 && dressings.TryDequeue(out var entry);i++){
            var client=Client.Find(entry.Sender);
            if(client==null || client.IsHost || client.state!=ClientState.Ready)continue;
            var user=Thing.Find<Human>(entry.Request.Body);
            if(Online(user) && user.OwnerClientId==client.ClientId)
                ApplyBandage(user,entry.Request);
        }
    }

    private static void ApplyBandage(Human user,BandageRequest request)
    {
        if(!Host || !GameManager.IsMainThread || GameManager.GameState!=GameState.Running ||
           WorldManager.IsGamePaused || request.Seed!=WorldManager.Seed ||
           request.Deep!=(WorldManager.CurrentWorldId==Titan.Deep) || !Online(user) ||
           user.ReferenceId!=request.Body || down.ContainsKey(user.ReferenceId))return;
        var slot=request.Left ? user.LeftHandSlot : user.RightHandSlot;
        if(slot?.Get() is not Stackable roll || roll.ReferenceId!=request.Stack ||
           roll.ParentSlot!=slot || roll.Quantity!=request.Quantity ||
           !CanWrap(user,roll) || !OrgansStable(user))return;

        // The HUD normalizes a human's 200 internal points to 100. Spend
        // one budget across injuries. Native Heal would spend it per type.
        var damage=user.DamageState;
        float before=damage.Total, remaining=Math.Min(before,damage.MaxDamage*
            (Expeditions.Knows(ExpeditionState.Tissue)?.4f:.25f));
        void Mend(DamageUpdateType channel,float injury)
        {
            float amount=Math.Min(injury,remaining);
            if(!(amount>0))return;
            damage.Damage(ChangeDamageType.Decrement,amount,channel);
            remaining-=amount;
        }
        Mend(DamageUpdateType.Brute,damage.Brute);
        Mend(DamageUpdateType.Burn,damage.Burn);
        Mend(DamageUpdateType.Toxic,damage.Toxic);
        Mend(DamageUpdateType.Radiation,damage.Radiation);
        Mend(DamageUpdateType.Hydration,damage.Hydration);
        Mend(DamageUpdateType.Starvation,damage.Starvation);
        Mend(DamageUpdateType.Decay,damage.Decay);
        if(remaining>0 && !user.OrganBrain.DamageState.Defend)
            Mend(DamageUpdateType.Oxygen,damage.Oxygen);
        if(damage.Total<before)roll.DecrementQuantity();
    }
}
