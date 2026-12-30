using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Inventory;
using Assets.Scripts.Networking;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Clothing;
using Assets.Scripts.Objects.Entities;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.Objects.Weapons;
using HarmonyLib;
using LaunchPadBooster.Networking;
using UnityEngine;

namespace KrakenMare;

// The client identifies the held gun and its current magazine. The host finds
// the replacement, owns the drop, and rejects stale or repeated requests.
public sealed class BlackwaterWeaponAction : INetworkMessage
{
    internal long Gun, Current;
    internal int Seed;
    internal bool Shoot;
    internal Vector3 Aim;
    public void Serialize(RocketBinaryWriter w)
    { w.WriteInt32(Seed); w.WriteInt64(Gun); w.WriteInt64(Current); w.WriteBoolean(Shoot); if(Shoot)w.WriteVector3(Aim); }
    public void Deserialize(RocketBinaryReader r)
    { Seed=r.ReadInt32(); Gun=r.ReadInt64(); Current=r.ReadInt64(); Shoot=r.ReadBoolean(); if(Shoot)Aim=r.ReadVector3(); }
    public void Process(long sender)=>AlienArms.Enqueue(sender,this);
}

internal static partial class AlienArms
{
    private static readonly Queue<(long Sender,BlackwaterWeaponAction Request)> reloads=new();
    private static double nextAuto;
    private static bool receiving;

    private static Backpack Pack(Human human)
    {
        if(!human)return null;
        var pack=human.SuitSlot?.Get<SuitBase>()?.BackSlot?.Get<Backpack>();
        return pack ? pack : human.BackpackSlot?.Get<Backpack>();
    }

    // The eight new-character starts execute this group after dressing the
    // player. Resolve the actual equipped pack, including suit-mounted packs.
    // The normal spawn system still creates and serializes all four stacks.
    [HarmonyPrefix,HarmonyPatch(typeof(SpawnData),nameof(SpawnData.Execute),typeof(Thing),typeof(Human))]
    private static bool PackSidearm(SpawnData __instance,Thing __0,Human __1)
    {
        if(__instance.Id!="KrakenMareSidearm" || __instance.Items.Count==0 || !OnTitan ||
           __0 is not Human human || human!=__1)return true;
        if(!GameManager.RunSimulation || NetworkManager.IsClient)return false;
        var pack=Pack(human);
        if(pack){
            // The basic kit can be short one free slot. Install the tracker
            // in its own tablet if needed, keeping all native gear available.
            int free=0;
            DynamicThing tablet=null, tracker=null;
            foreach(var slot in pack.Slots){
                if(slot.IsEmpty() && slot.Type==Slot.Class.None && !slot.IsLocked)free++;
                var gear=slot.Get();
                if(gear?.PrefabName=="ItemTablet")tablet=gear;
                if(gear?.PrefabName=="CartridgeTracker")tracker=gear;
            }
            if(free<2 && tablet && tracker)
                foreach(var slot in tablet.Slots)
                    if(Slot.AllowMove(tracker,slot)){OnServer.MoveToSlot(tracker,slot);break;}
        }
        foreach(var item in __instance.Items){
            if(Stow(item,pack,human))continue;
            // Only a modified kit with no pack space should take this path.
            var uniform=human.UniformSlot?.Get();
            if(Stow(item,uniform,human))continue;
            Debug.LogWarning("Titan starter pack full. Placing "+item.PrefabId+" next to the player.");
            item.Execute(null,human.CenterPosition+Vector3.up*.25f,Quaternion.identity);
        }
        return false;
    }

    private static bool Stow(DynamicSpawnData item,DynamicThing storage,Human player)
    {
        if(!storage || item.Prefab is not DynamicThing gear)return false;
        for(int i=0;i<storage.Slots.Count;i++){
            var slot=storage.Slots[i];
            if(slot.IsLocked || !slot.IsEmpty() || !slot.IsAllowedType(gear) ||
               !slot.TakesSpecificItem(gear.PrefabHash))continue;
            int prior=item.SlotIndex;
            try{item.SlotIndex=i;return item.Execute(storage,player);}
            finally{item.SlotIndex=prior;}
        }
        return false;
    }

    // Search only actual gear in this player's worn pack. Never draw from
    // another weapon, a nearby crate or an ammo box lying on the ground.
    private static Stackable Spare(ProjectileLauncher gun,out int count)
    {
        count=0;
        var required=AmmoFor(gun.PrefabName);
        var pack=Pack(gun.RootParentHuman);
        if(!pack || pack.IsBeingDestroyed)return null;
        Stackable best=null;
        foreach(var slot in pack.Slots){
            if(slot.IsLocked)continue;
            var item=slot.Get();
            if(!item || item.IsBeingDestroyed || item.IsBroken)continue;
            if(item.PrefabName==Box){
                foreach(var stored in item.Slots)
                    Consider(stored,required,ref best,ref count);
            }else if(item.PrefabName==required)Consider(slot,required,ref best,ref count);
        }
        return best;
    }

    private static void Consider(Slot slot,string required,ref Stackable best,ref int count)
    {
        if(slot.IsLocked)return;
        var mag=Rounds(slot,required);
        if(!mag)return;
        count+=mag.Quantity;
        if(!best || mag.Quantity>best.Quantity)best=mag;
    }

    private static bool CanHandle(Human human,ProjectileLauncher gun) =>
        GameManager.RunSimulation && !NetworkManager.IsClient && OnTitan && !WorldManager.IsGamePaused &&
        GameManager.GameState==GameState.Running && human && human.State==EntityState.Alive &&
        !human.IsDead && !human.IsSleeping && !human.IsBeingDestroyed && !human.IsRagdoll &&
        Weapon(gun) && HasSupport(gun) && !gun.IsBroken && !gun.IsBeingDestroyed && gun.RootParentHuman==human &&
        (human.LeftHandSlot?.Get()==gun || human.RightHandSlot?.Get()==gun);

    private static void ReloadGun(Human human,ProjectileLauncher gun,long expected)
    {
        if(!CanHandle(human,gun))return;
        var timer=timers.GetOrCreateValue(gun);
        double now=Time.timeAsDouble;
        if(now<timer.ReloadUntil)return;
        if(Electric(gun.PrefabName)){
            ReloadArcCell(gun,expected,timer,now);
            return;
        }
        var well=gun.Slots[0];
        var current=Loaded(gun);
        // Native zero-quantity destruction can hold the slot until next frame.
        if(well.IsLocked || (current ? current.ReferenceId!=expected : expected!=0 || !well.IsEmpty()))return;
        var next=Spare(gun,out _);
        if(!next || next.RootParentHuman!=human)return;
        int limit=LoadLimit(gun.PrefabName);
        // Prepare a new stack for a split before touching either inventory.
        // The stock SplitStack subtracts first, even when creation fails.
        bool split=next.Quantity>limit;
        Stackable load=split ? OnServer.Create<Stackable>(next.PrefabName,human.CenterPosition,Quaternion.identity) : next;
        if(!load)return;
        bool inserted=false;
        try{
            if(split){
                load.SetQuantity(limit);
                load.DamageState.Copy(next.DamageState);
                if(next.CustomColor.IsSet)OnServer.SetCustomColor(load,next.CustomColor.Index);
            }
            if(!Slot.AllowSwap(well,load))return;
            if(current){
                // Eject the original stack, preserving its exact ammo count.
                OnServer.MoveToWorld(current);
                if(current.ParentSlot!=null || !well.IsEmpty())return;
            }
            if(!Slot.AllowMove(load,well))return;
            OnServer.MoveToSlot(load,well);
            if(well.Get()!=load)return;
            inserted=true;
            if(split)next.RemoveQuantity(limit);
        }finally{
            if(!inserted && split && load && !load.IsBeingDestroyed)OnServer.Destroy(load);
            if(!inserted && current && !current.IsBeingDestroyed && current.ParentSlot==null && well.IsEmpty())
                OnServer.MoveToSlot(current,well);
        }
        // A 25-round SMG can draw from multiple partly spent stacks.
        while(load.Quantity<limit){
            var more=Spare(gun,out _);
            if(!more || more==load || more.RootParentHuman!=human)break;
            int take=Mathf.Min(limit-load.Quantity,more.Quantity);
            if(take<=0)break;
            int taken=more.RemoveQuantity(take);
            if(taken<=0)break;
            load.Quantity+=taken;
        }
        timer.NextShot=timer.NextRequest=timer.ReloadUntil=now+ReloadTime(gun);
        timer.EmptyHintUntil=0;
    }

    private static bool AimInput(out ProjectileLauncher gun)
    {
        gun=null;
        if(GameManager.IsBatchMode || !OnTitan || WorldManager.IsGamePaused || Cursor.visible ||
           KeyManager.InputState!=KeyInputState.Game || !InventoryManager.EnablePlayerKeys ||
           GameManager.GameState!=GameState.Running || !InventoryManager.Instance)return false;
        gun=InventoryManager.ActiveHandSlot?.Get<ProjectileLauncher>();
        return Weapon(gun) && gun.RootParentHuman && gun.RootParentHuman.IsLocalPlayer;
    }

    // This input loop already excludes typing, console and cursor interaction.
    // Keep the mouse shortcut for opening the weapon's single physical slot.
    [HarmonyPrefix,HarmonyPatch(typeof(InventoryManager),"CheckDisplaySlotInput")]
    private static void ManualReload()
    {
        if(!Input.GetKeyDown(KeyCode.R) || !AimInput(out var gun) || gun.IsBroken || !HasSupport(gun))return;
        var timer=timers.GetOrCreateValue(gun);
        double now=Time.timeAsDouble;
        if(now<timer.ReloadUntil)return;
        bool electric=Electric(gun.PrefabName);
        if(electric){
            if(!SpareArcCell(gun))return;
        }else if(!Spare(gun,out _)){timer.EmptyHintUntil=now+1.35;return;}
        long current=(electric ? gun.Slots[0].Get() : Loaded(gun))?.ReferenceId ?? 0;
        if(GameManager.RunSimulation)ReloadGun(gun.RootParentHuman,gun,current);
        else if(NetworkManager.IsClient){
            timer.ReloadUntil=timer.NextRequest=now+ReloadTime(gun);
            new BlackwaterWeaponAction{Seed=WorldManager.Seed,Gun=gun.ReferenceId,Current=current}.SendToHost();
        }
    }

    [HarmonyPrefix,HarmonyPatch(typeof(InventoryManager),"CheckDisplaySlot",typeof(SlotDisplay),typeof(string))]
    private static bool ReserveR(SlotDisplay __0,string __1,ref bool __result)
    {
        if(__0?.Slot!=InventoryManager.ActiveHandSlot || KeyManager.GetKey(__1)!=KeyCode.R ||
           !AimInput(out var gun))return true;
        // If there's no better Arc Cell in the pack, let R open the
        // normal socket panel for removal or fitting by hand.
        if(Electric(gun.PrefabName) && Time.timeAsDouble>=timers.GetOrCreateValue(gun).ReloadUntil)return true;
        __result=false;
        return false;
    }

    internal static void Enqueue(long sender,BlackwaterWeaponAction request)
    {
        if(sender==-1 || request.Gun<=0 || request.Current<0)return;
        lock(reloads)if(receiving && reloads.Count<64)reloads.Enqueue((sender,request));
    }

    internal static void ResetReloads()
    {
        lock(reloads){receiving=false;reloads.Clear();}
        nextAuto=0;
    }

    internal static void TickReloads()
    {
        if(!GameManager.RunSimulation || NetworkManager.IsClient)return;
        if(NetworkManager.NetworkRole==NetworkRole.Server){
            for(int i=0;i<8;i++){
                (long Sender,BlackwaterWeaponAction Request) entry;
                lock(reloads){
                    receiving=true;
                    if(reloads.Count==0)break;
                    entry=reloads.Dequeue();
                }
                if(entry.Request.Seed!=WorldManager.Seed)continue;
                var sender=Client.Find(entry.Sender);
                if(sender==null || sender.IsHost || sender.state!=ClientState.Ready)continue;
                var gun=Thing.Find<ProjectileLauncher>(entry.Request.Gun);
                if(!Weapon(gun))continue;
                var human=gun.RootParentHuman;
                if(!human || human.OwnerClientId!=sender.ClientId || human.OrganBrain?.IsOnline!=true)continue;
                if(entry.Request.Shoot){
                    if(Supply(gun)?.ReferenceId==entry.Request.Current)
                        Fire(gun,human,human.CenterPosition,entry.Request.Aim);
                }else ReloadGun(human,gun,entry.Request.Current);
            }
        }
        // Also handles picking up an empty weapon, or finding ammunition
        // after running out. Scan reserves only if the held gun needs them.
        double now=Time.timeAsDouble;
        if(now<nextAuto)return;
        nextAuto=now+.15;
        foreach(var player in Human.AllHumans){
            if(!player || !(player.IsLocalPlayer || player.OrganBrain?.IsOnline==true))continue;
            Auto(player,player.LeftHandSlot);
            Auto(player,player.RightHandSlot);
        }
    }

    private static void Auto(Human player,Slot hand)
    {
        if(hand?.Get() is not ProjectileLauncher gun || !Weapon(gun))return;
        if(Electric(gun.PrefabName)){
            if(!Supply(gun))ReloadGun(player,gun,gun.Slots[0].Get()?.ReferenceId ?? 0);
        }else if(gun.Slots[0].IsEmpty())ReloadGun(player,gun,0);
    }
}
