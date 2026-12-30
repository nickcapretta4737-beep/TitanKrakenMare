using System;
using System.Collections.Concurrent;
using Assets.Scripts;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Inventory;
using Assets.Scripts.Networking;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Clothing;
using Assets.Scripts.Objects.Entities;
using HarmonyLib;
using LaunchPadBooster.Networking;
using UnityEngine;

namespace KrakenMare;

// A request identifies only the wearer and the three physical inventory
// items. The host checks them again before handling any water or waste.
public sealed class AuroraFlush : INetworkMessage
{
    internal int Seed;
    internal bool Deep;
    internal long Body,Uniform,Clean,Dirty;
    internal string Feedback;
    public void Serialize(RocketBinaryWriter w)
    {
        w.WriteInt32(Seed);w.WriteBoolean(Deep);w.WriteInt64(Body);w.WriteInt64(Uniform);
        w.WriteInt64(Clean);w.WriteInt64(Dirty);w.WriteBoolean(Feedback!=null);
        if(Feedback!=null)w.WriteString(Feedback);
    }
    public void Deserialize(RocketBinaryReader r)
    {
        Seed=r.ReadInt32();Deep=r.ReadBoolean();Body=r.ReadInt64();Uniform=r.ReadInt64();
        Clean=r.ReadInt64();Dirty=r.ReadInt64();Feedback=r.ReadBoolean()?r.ReadString():null;
    }
    public void Process(long sender)=>AuroraUniform.Enqueue(sender,this);
}

internal static partial class AuroraUniform
{
    private static readonly ConcurrentQueue<(long Sender,AuroraFlush Packet)> inbox=new();
    private static float nextPress;
    internal static void Reset()
    {
        nextPress=0;
        while(inbox.TryDequeue(out _)){}
        AuroraBathroom.Reset();
    }
    private static bool Button(Interactable key)=>key?.Action==InteractableType.Button1 &&
        key.Parent is Uniform uniform && uniform && uniform.PrefabName==Id;

    // The native inventory builds its own button from CanKeyInteract. Hover
    // probes are informational only. Only the actual button click sends a request.
    [HarmonyPrefix,HarmonyPatch(typeof(Thing),nameof(Thing.InteractWith))]
    private static bool Preview(Interactable __0,ref Thing.DelayedActionInstance __result)
    {
        if(!Button(__0))return true;
        __result=new Thing.DelayedActionInstance{ActionMessage="Use toilet",
            ExtendedMessage="Above 25% waste. Requires clean water and space in the waste canister."}.Succeed();
        return false;
    }

    [HarmonyPrefix,HarmonyPatch(typeof(Interactable),nameof(Interactable.PlayerInteractWith),new Type[0])]
    private static bool Press(Interactable __instance)
    {
        if(!Button(__instance))return true;
        var user=InventoryManager.ParentHuman;
        var uniform=__instance.Parent;
        if(!user || !user.IsLocalPlayer || WorldManager.IsGamePaused || Time.unscaledTime<nextPress)return false;
        nextPress=Time.unscaledTime+.6f;
        if(!Worn(user) || user.UniformSlot.Get()!=uniform || uniform.Slots.Count<2){
            Notice("Put on a working Aurora Flow Uniform first.");
            return false;
        }
        var request=new AuroraFlush{
            Seed=WorldManager.Seed,Deep=WorldManager.CurrentWorldId==Titan.Deep,
            Body=user.ReferenceId,Uniform=uniform.ReferenceId,
            Clean=uniform.Slots[uniform.Slots.Count-2].Get()?.ReferenceId??0,
            Dirty=uniform.Slots[uniform.Slots.Count-1].Get()?.ReferenceId??0
        };
        if(request.Clean<=0 || request.Dirty<=0)Notice("Fit both liquid canisters. Blue for water, orange for waste.");
        else if(NetworkManager.IsClient)request.SendToHost();
        else Run(user,request,null);
        return false;
    }

    private static void Notice(string text)=>global::UI.AlertMessage.Show("Aurora Flow   •   "+text,4f);

    internal static void Enqueue(long sender,AuroraFlush packet)
    {
        if(sender==-1 || packet.Body<=0 || packet.Uniform<=0 || packet.Clean<=0 || packet.Dirty<=0 ||
           packet.Feedback is {Length:>200} || !inbox.IsEmpty && inbox.Count>=32)return;
        if(packet.Feedback!=null && !AlienLink.Trusted(sender,packet.Seed,packet.Deep))return;
        inbox.Enqueue((sender,packet));
    }

    internal static void Receive()
    {
        if(inbox.IsEmpty)return;
        for(int i=0;i<4 && inbox.TryDequeue(out var work);i++){
            var packet=work.Packet;
            if(packet.Seed!=WorldManager.Seed || packet.Deep!=(WorldManager.CurrentWorldId==Titan.Deep))continue;
            if(packet.Feedback!=null){
                if(!NetworkManager.IsClient || !AlienLink.Trusted(work.Sender,packet.Seed,packet.Deep))continue;
                var local=InventoryManager.ParentHuman;
                if(local && local.ReferenceId==packet.Body && local.UniformSlot?.Get()?.ReferenceId==packet.Uniform)
                    Notice(packet.Feedback);
            }else if(NetworkManager.IsServer){
                var client=Client.Find(work.Sender);
                if(client==null || client.IsHost || client.state!=ClientState.Ready ||
                   !Thing.TryFind<Human>(packet.Body,out var h) || !h || h.OwnerClientId!=client.ClientId)continue;
                Run(h,packet,client);
            }
        }
    }

    private static void Run(Human user,AuroraFlush request,Client client)
    {
        if(!GameManager.RunSimulation || NetworkManager.IsClient || !GameManager.IsMainThread ||
           GameManager.GameState!=GameState.Running || WorldManager.IsGamePaused ||
           !Worn(user) || user.ReferenceId!=request.Body || user.State!=EntityState.Alive ||
           user.IsSleeping || user.IsUnresponsive || user.UniformSlot.Get() is not Uniform uniform ||
           uniform.ReferenceId!=request.Uniform || uniform.Slots.Count<2)return;
        var clean=uniform.Slots[uniform.Slots.Count-2];
        var dirty=uniform.Slots[uniform.Slots.Count-1];
        void Result(string status)
        {
            if(!user || user.IsBeingDestroyed || user.ReferenceId!=request.Body)return;
            if(client==null){if(user.IsLocalPlayer)Notice(status);return;}
            if(client.state!=ClientState.Ready || user.OwnerClientId!=client.ClientId)return;
            request.Feedback=status;
            request.SendToClient(client);
        }
        if(clean.Get()?.ReferenceId!=request.Clean || dirty.Get()?.ReferenceId!=request.Dirty){
            Result("The canisters changed. Check them and try again.");
            return;
        }
        string problem=AuroraBathroom.Use(user,clean,dirty,Result);
        if(problem!=null)Result(problem);
    }
}
