using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Assets.Scripts;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Inventory;
using Assets.Scripts.Networking;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Electrical;
using Assets.Scripts.Objects.Entities;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.Objects.Weapons;
using Cysharp.Threading.Tasks;
using HarmonyLib;
using LaunchPadBooster.Networking;
using UnityEngine;
using Object = UnityEngine.Object;

namespace KrakenMare;

// The old firearm scripts are gone. Reuse Stationeers' surviving handheld
// launcher, native inventory, replicated activation, audio and fire message.
// All custom behavior is keyed to the Blackwater prefabs.
[HarmonyPatch]
internal static partial class AlienArms
{
    private const string Pistol="ItemKrakenHandgun", Smg="ItemKrakenSMG", Magazine="ItemKrakenMagazine";
    private const string Box="ItemKrakenAmmoBox", Shotgun="ItemKrakenShotgun";
    internal const string Sniper="ItemKrakenSniper", RifleAmmo="ItemKrakenRifleMagazine";
    internal const string ArcPistol="ItemKrakenArcPistol", ArcCarbine="ItemKrakenArcCarbine";
    private static bool Electric(string id)=>id is ArcPistol or ArcCarbine;
    // One third of the old draw, including on partially used cells in existing saves.
    private static int Joules(string id)=>(id==ArcCarbine?2:1)*(Expeditions.Knows(ExpeditionState.Queen)?450:600);
    // The original shared prefab remains the .45, so loose stacks and
    // issued handgun rounds keep their save identity and remaining count.
    private const string SmgMag="ItemKrakenSMGMagazine", Slugs="ItemKrakenSlugMagazine";
    private static bool IsAmmo(string id)=>id is Magazine or SmgMag or Slugs or RifleAmmo or GuardAmmo.Id;
    private static string AmmoFor(string id)=>id switch {
        Pistol=>Magazine, Smg=>SmgMag, Shotgun=>Slugs, Sniper=>RifleAmmo, _=>null
    };
    private const int ReserveLimit=50, PrintBatch=10, CaseSlots=4;
    private static int StackLimit(string id)=>id==GuardAmmo.Id ? GuardAmmo.Limit : ReserveLimit;
    private static int LoadLimit(string weapon)=>weapon switch {
        Pistol=>10, Smg=>25, Shotgun=>6, Sniper=>5, _=>0
    };
    private static double ReloadTime(ProjectileLauncher gun)=>(TwoHands(gun.PrefabName) ? 1.85d : 1.15d)*(1d-.1d*Research.Level(22));
    private static bool OnTitan => Titan.IsWorld(WorldManager.CurrentWorldId);
    private static bool Weapon(ProjectileLauncher gun) => gun && gun.PrefabName is Pistol or Smg or Shotgun or Sniper or ArcPistol or ArcCarbine;
    private static bool Owned(Thing item) => item &&
        (item.PrefabName is Pistol or Smg or Shotgun or Sniper or Box or ArcCell or AlienRules.Organics or Rescue.BandageId || Electric(item.PrefabName) || IsAmmo(item.PrefabName));

    internal static void Install()
    {
        Prefab.OnPrefabsLoaded-=DuringLoad;
        Prefab.OnPrefabsLoaded+=DuringLoad;
        if(Prefab.Character && Prefab.PrefabsGameObject && Prefab.Character==Prefab.Find<Thing>("Character"))
            Register(true);
    }

    internal static void Dispose()
    {
        Prefab.OnPrefabsLoaded-=DuringLoad;
        hudReserve.Clear();
        ResetReloads();
        ReleaseArcCellArt();
        BandageVisuals.Dispose();
        ReleaseArt();
    }

    private static void DuringLoad() => Register(false);
    private static void Register(bool late)
    {
        // All peers need the same names for game-data lookup, saves and
        // multiplayer joins. The printer filters its local choices by map.
        Clone<Stackable>("ItemElectronicParts",Magazine,late);
        Clone<Stackable>("ItemElectronicParts",SmgMag,late);
        Clone<Stackable>("ItemElectronicParts",Slugs,late);
        Clone<Stackable>("ItemElectronicParts",RifleAmmo,late);
        Clone<Stackable>("ItemElectronicParts",GuardAmmo.Id,late);
        Clone<Stackable>("ItemElectronicParts",Rescue.BandageId,late);
        Clone<ProjectileLauncher>("FlareGun",Sniper,late);
        Clone<ProjectileLauncher>("FlareGun",Pistol,late);
        Clone<ProjectileLauncher>("FlareGun",Smg,late);
        Clone<ProjectileLauncher>("FlareGun",Shotgun,late);
        Clone<BatteryCell>("ItemBatteryCell",ArcCell,late);
        Clone<ProjectileLauncher>("FlareGun",ArcPistol,late);
        Clone<ProjectileLauncher>("FlareGun",ArcCarbine,late);
        Clone<CardboardBox>("CardboardBox",Box,late);
        // Retain the game's raw organic component. The Recycler extracts one
        // biomass per unit, while the separate prefab hash keeps stacks distinct.
        Clone<global::Objects.Items.DecayedFood>("DecayedFood",AlienRules.Organics,late);
    }

    private static void Clone<T>(string source,string id,bool late) where T : Item
    {
        if(Prefab.Find<Thing>(id))return;
        T item=null;
        try{
            item=Object.Instantiate(Rod.FindSource<T>(source),Prefab.PrefabsGameObject.transform);
            Rod.SetIdentity(item,id);
            if(item is Stackable dressing && id==Rescue.BandageId){
                Rescue.ConfigureBandage(dressing);
                BandageVisuals.Apply(item);
            }else if(item is BatteryCell cell && id==ArcCell){
                ConfigureArcCell(cell);
            }else if(item is global::Objects.Items.DecayedFood tissue){
                tissue.MaxQuantity=AlienRules.OrganicStackLimit;
            }else{
                ConfigureGear(item,id);
            }
            item.OnPrefabLoad();
            Rod.Publish(item);
            if(id==Box)item.Bounds=new Bounds(Vector3.zero,CaseSize);
            else if(item is ProjectileLauncher)item.Bounds=GunBounds(id);
            else if(IsAmmo(id))item.Bounds=AmmoBounds;
            else if(id==Rescue.BandageId)BandageVisuals.Fit(item);
            if(late)item.OnAllPrefabsLoaded();
        }catch(Exception ex){
            if(item && !Prefab.AllPrefabs.Contains(item))Object.Destroy(item.gameObject);
            Debug.LogError($"Kraken Mare could not register {id}. {ex}");
        }
    }

    private static void ConfigureGear(Item item,string id)
    {
        item.RecipeTier=MachineTier.TierOne;
        item.PaintableMaterial=null;
        if(item is Stackable rounds){
            rounds.MaxQuantity=StackLimit(id);
            rounds.SlotType=Slot.Class.Magazine;
            rounds.DeleteOnDestroyed=true;
            var batch=id==GuardAmmo.Id ? GuardAmmo.Batch : PrintBatch;
            rounds.CreatedReagentMixture=new Reagents.ReagentMixture(new Reagents.Recipe(iron:4d/batch,copper:1d/batch));
        }else if(item is ProjectileLauncher gun){
            bool automatic=id==Smg, pump=id==Shotgun, arc=Electric(id);
            // InventoryManager must sample the owner's sights here.
            // The actual shot and magazine changes still run on the host.
            gun.AllowSelfUse=true;
            gun.AttackWithEvent=AttackWithEvent.Local;
            gun.CooldownSeconds=pump ? AlienRules.PumpInterval : automatic ? .155f : AlienRules.HandgunInterval;
            gun.MuzzlePosition=pump ? new Vector3(-.530f,.012f,0f) : new Vector3(automatic?-.340f:-.173f,.01f,0f);
            if(id==Sniper){
                gun.CooldownSeconds=1.2f;
                gun.MuzzlePosition=new Vector3(-.84f,.012f,0f);
            }
            if(arc){
                gun.CooldownSeconds=id==ArcCarbine?.65f:.38f;
                gun.MuzzlePosition=new Vector3(id==ArcCarbine?-.405f:-.243f,.012f,0f);
                gun.CreatedReagentMixture=new Reagents.ReagentMixture();
            }
            if(gun.MuzzleFlashTransform)gun.MuzzleFlashTransform.localPosition=gun.MuzzlePosition;
            foreach(var action in gun.Interactables){
                if(action.Action!=InteractableType.Activate)continue;
                ConfigureReports(gun,action,id);
            }
            if(arc)GearSlots(gun,1,Slot.Class.Battery,ArcCell);
            else GearSlots(gun,1,Slot.Class.Magazine,AmmoFor(id));
        }else if(item is CardboardBox){
            item.SlotType=Slot.Class.None;
            item.CreatedReagentMixture=new Reagents.ReagentMixture(new Reagents.Recipe(iron:5,copper:1));
            // Mixed slots still have an explicit whitelist. Native swaps require
            // None for a case that accepts both Battery and Magazine items.
            GearSlots(item,CaseSlots,Slot.Class.None,Magazine,SmgMag,Slugs,RifleAmmo,GuardAmmo.Id,ArcCell);
        }
        try{Model(item,id);}
        catch(Exception ex){Debug.LogWarning("Blackwater weapon art unavailable. "+ex.Message);}
    }

    private static void GearSlots(Item owner,int count,Slot.Class type,params string[] accepted)
    {
        string key=type==Slot.Class.Battery?"Battery":"Magazine";
        var size=type==Slot.Class.Battery?new Vector3(.2f,.2f,.2f):new Vector3(.08f,.16f,.05f);
        var old=owner.Slots;
        owner.Slots=new List<Slot>(count);
        // Drop the flare chamber and any unused donor slot interactions too.
        owner.Interactables.RemoveAll(e=>old.Exists(s=>s.Action==e.Action) &&
            (int)e.Action>=(int)InteractableType.Slot1+count);
        for(int i=0;i<count;i++){
            var action=(InteractableType)((int)InteractableType.Slot1+i);
            owner.Slots.Add(new Slot{
                StringKey=key,StringHash=Animator.StringToHash(key),
                Type=type,Parent=owner,Action=action,RealWorldScale=true,
                SpecificTypePrefabHashes=Array.ConvertAll(accepted,Animator.StringToHash),
                Size=size,HidesOccupant=true,OccupantCastsShadows=false,
                IsInteractable=true,IsSwappable=true
            });
            var existing=owner.Interactables.Find(e=>e.Action==action);
            if(existing==null)
                owner.Interactables.Add(new Interactable{
                    StringKey=key,StringHash=Animator.StringToHash(key),
                    Action=action,Parent=owner,CanKeyInteract=true,KeyMap="",ActionName=""
                });
            else if(type==Slot.Class.Battery){
                existing.StringKey=key;
                existing.StringHash=Animator.StringToHash(key);
            }
        }
    }

    [HarmonyPrefix,HarmonyPatch(typeof(Thing),nameof(Thing.Awake))]
    private static void FreshRenderers(Thing __instance)
    {
        if(Owned(__instance))Rod.ClearRenderers(__instance);
    }

    [HarmonyPostfix,HarmonyPatch(typeof(SecurityPrinter),nameof(SecurityPrinter.PopulateDynamicThingsDict))]
    private static void Printer(Dictionary<MachineTier,List<DynamicThing>> __0)
    {
        if(!OnTitan)
            foreach(var tier in __0.Values)
                tier.RemoveAll(item=>Owned(item) || item && item.PrefabName is SentryKit.GuardKit or SentryKit.StripKit);
    }

    // Only a new Security Printer output gets a batch. Moving, splitting,
    // merging or loading an existing stack never tops off a magazine.
    [HarmonyPrefix,HarmonyPatch(typeof(DynamicThing),nameof(DynamicThing.ItemManufactured))]
    private static void Printed(DynamicThing __0,ref int __1)
    {
        if(__0 && IsAmmo(__0.PrefabName) && __1>0 && OnTitan)
            __1=__0.PrefabName==GuardAmmo.Id ? GuardAmmo.Batch : PrintBatch;
    }

    // SwapSlots moves one occupant to the world before calling CanEnter on
    // its replacement. Check both sides first, including slot-to-world swaps.
    private static bool WeaponSlotConflict(Thing incoming,Slot slot)
    {
        if(CellConflict(incoming,slot))return true;
        if(slot?.Parent is not ProjectileLauncher gun || !Weapon(gun))return false;
        if(slot.IsLocked || !incoming || incoming.IsBeingDestroyed)return true;
        if(Electric(gun.PrefabName))return !IsArcCell(incoming);
        return incoming is not Stackable ammo || ammo.PrefabName!=AmmoFor(gun.PrefabName) ||
            ammo.Quantity<=0 || ammo.Quantity>LoadLimit(gun.PrefabName);
    }

    // Use the real slot limit for native inventory merges, including manual
    // top-ups. Keep this check on individual moves and inventory previews too.
    [HarmonyPostfix,HarmonyPatch(typeof(Thing),nameof(Thing.CanEnter),typeof(Slot))]
    private static void CheckLoad(Thing __instance,Slot __0,ref CanEnterResult __result)
    {
        // Only check changing inventory relationships on the live host here.
        // Joining clients can receive child and parent moves in either order.
        if(GameManager.RunSimulation && GameManager.GameState==GameState.Running &&
            CellConflict(__instance,__0)){
            __result=CanEnterResult.Fail(__0?.Parent?.PrefabName==SentryKit.GuardName ?
                "Load up to 100 Guard rounds in this feed." : "Separate a single Arc Cell first. A group holds up to five.");
            return;
        }
        if(__0?.Parent is not ProjectileLauncher gun || !Weapon(gun))return;
        if(Electric(gun.PrefabName)){
            if(!IsArcCell(__instance))
                __result=RestoringCell(__instance,__0,gun) ? CanEnterResult.Succeed :
                    CanEnterResult.Fail("This weapon requires an Arc Cell from the orbital store.");
            return;
        }
        if(__instance is not Stackable ammo || !IsAmmo(ammo.PrefabName) || !__result)return;
        int limit=LoadLimit(gun.PrefabName);
        if(ammo.Quantity>limit)__result=CanEnterResult.Fail($"Holds {limit} rounds. Press R to load from your pack.");
    }

    [HarmonyPostfix,HarmonyPatch(typeof(Item),nameof(Item.OnEnterInventory))]
    private static void Chamber(Item __instance,Thing __0)
    {
        if(__instance is Stackable ammo && IsAmmo(ammo.PrefabName)){
            hudReserve.Clear();
            ammo.MaxQuantity=__0 is ProjectileLauncher gun && Weapon(gun) ? LoadLimit(gun.PrefabName) : StackLimit(ammo.PrefabName);
        }
    }

    [HarmonyPostfix,HarmonyPatch(typeof(Item),nameof(Item.OnExitInventory))]
    private static void Unload(Item __instance)
    {
        if(__instance is Stackable ammo && IsAmmo(ammo.PrefabName)){
            hudReserve.Clear();
            ammo.MaxQuantity=StackLimit(ammo.PrefabName);
        }
    }

    private sealed class Cycle
    {
        internal double NextRequest, NextShot, ReloadUntil, EmptyHintUntil;
    }

    // Keep transient timers tied to the actual gun, including during a
    // hand-off. Quantity and remaining magazines live only in native slots.
    private static readonly ConditionalWeakTable<ProjectileLauncher,Cycle> timers=new();

    private static Stackable Rounds(Slot slot,string required)
    {
        var mag=slot.Get<Stackable>();
        return mag && mag.ParentSlot==slot && !mag.IsBeingDestroyed && !mag.IsBroken && required!=null && mag.PrefabName==required &&
            mag.Quantity is >0 and <=ReserveLimit ? mag : null;
    }

    private static Stackable Loaded(ProjectileLauncher gun)
    {
        var stack=Rounds(gun.Slots[0],AmmoFor(gun.PrefabName));
        return stack && stack.Quantity<=LoadLimit(gun.PrefabName) ? stack : null;
    }

    // Battery charge is authoritative on the host. Clients receive a rounded
    // percentage, so stale or low readings must not veto the last legal shot.
    private static Item Supply(ProjectileLauncher gun)
    {
        if(!Electric(gun.PrefabName))return Loaded(gun);
        var slot=gun.Slots[0];
        var cell=slot.Get<BatteryCell>();
        if(!IsArcCell(cell) || cell.IsBeingDestroyed || cell.IsBroken || cell.ParentSlot!=slot)return null;
        if(GameManager.RunSimulation && (!float.IsFinite(cell.PowerStored) || cell.PowerStored<Joules(gun.PrefabName)))return null;
        return cell;
    }

    [HarmonyPostfix,HarmonyPatch(typeof(ProjectileLauncher),nameof(ProjectileLauncher.IsOperable),MethodType.Getter)]
    private static void LoadedWeapon(ProjectileLauncher __instance,ref bool __result)
    {
        if(Weapon(__instance))__result=OnTitan && !__instance.IsBroken && HasSupport(__instance) && Supply(__instance);
    }

    [HarmonyPrefix,HarmonyPatch(typeof(ProjectileLauncher),nameof(ProjectileLauncher.OnUsePrimary))]
    private static bool Trigger(ProjectileLauncher __instance)
    {
        var gun=__instance;
        if(!Weapon(gun))return true;
        if(!OnTitan || GameManager.IsBatchMode || !InventoryManager.Instance ||
           InventoryManager.ActiveHandSlot?.Get()!=gun || !gun.RootParentHuman || !gun.RootParentHuman.IsLocalPlayer ||
           !CameraController.CurrentCamera || gun.IsBroken || gun.IsBeingDestroyed || !HasSupport(gun) ||
           (gun.PrefabName!=Smg && !KeyManager.GetMouseDown("Primary")))return false;
        var timer=timers.GetOrCreateValue(gun);
        double now=Time.timeAsDouble;
        if(now<timer.NextRequest || gun.SupressFire)return false;
        var mag=Supply(gun);
        if(!mag)return false;
        Vector3 origin=CameraController.CameraOrigin;
        Vector3 aim=Scope.Direction(gun,CameraController.CurrentCamera);
        if(GameManager.RunSimulation)Fire(gun,gun.RootParentHuman,origin,aim);
        else if(NetworkManager.IsClient){
            timer.NextRequest=now+gun.CooldownSeconds;
            if(mag is Stackable { Quantity:1 } && Spare(gun,out _))
                timer.ReloadUntil=timer.NextRequest=now+ReloadTime(gun);
            new BlackwaterWeaponAction{Seed=WorldManager.Seed,Gun=gun.ReferenceId,
                Current=mag.ReferenceId,Shoot=true,Aim=aim}.SendToHost();
        }
        return false;
    }

    // The native fallback would launch a magazine into the world as a flare.
    [HarmonyPrefix,HarmonyPatch(typeof(ProjectileLauncher),nameof(ProjectileLauncher.Fire))]
    private static bool PreserveMagazine(ProjectileLauncher __instance)=>!Weapon(__instance);

    private static void Fire(ProjectileLauncher gun,Human human,Vector3 origin,Vector3 aim)
    {
        if(!CanHandle(human,gun) || gun.SupressFire ||
           !float.IsFinite(origin.sqrMagnitude) || !(aim.sqrMagnitude is >.95f and <1.05f))return;
        var timer=timers.GetOrCreateValue(gun);
        double now=Time.timeAsDouble;
        if(now<timer.NextShot)return;
        var mag=Supply(gun);
        if(!mag)return;
        // Use the local sight exactly. For a remote player, derive the
        // ray origin from their replicated head so it cannot cross cover.
        if(!human.IsLocalPlayer)
            origin=human.HeadBone?human.HeadBone.position:human.CenterPosition+Vector3.up*.65f;
        // Input can run before the first world tick. Do not spend a round
        // or flash the muzzle until combat has a matching world to trace.
        if(!float.IsFinite(origin.sqrMagnitude) || (origin-human.CenterPosition).sqrMagnitude>4f ||
           !AlienDirector.ShotReady(out var front))return;
        timer.NextShot=now+gun.CooldownSeconds;
        if(mag is BatteryCell cell){
            cell.PowerStored-=Joules(gun.PrefabName);
            cell.CurrentPowerPercentage=(byte)Mathf.Clamp(Mathf.RoundToInt(cell.PowerRatio*100f),0,100);
            if(cell.PowerStored<Joules(gun.PrefabName))nextAuto=0;
        }
        else if(!((Stackable)mag).DecrementQuantity())nextAuto=0;
        Flash(gun).Forget();
        // Derive damage from the host's held item. The client only sends aim.
        var round=gun.PrefabName switch {
            Sniper=>AlienRules.Round.Rifle, Shotgun=>AlienRules.Round.Slug,
            Smg=>AlienRules.Round.Smg, _=>AlienRules.Round.Handgun
        };
        AlienDirector.Shoot(human,origin,aim.normalized,round,gun,front.SeaLevel);
    }

    private static async UniTaskVoid Flash(ProjectileLauncher gun)
    {
        // The launcher's replicated activation already drives its muzzle
        // flash and positional audio on every viewing client.
        if(gun.InteractActivate==null)return;
        OnServer.Interact(gun.InteractActivate,1);
        await UniTask.Delay(90);
        if(gun && !gun.IsBeingDestroyed && GameManager.RunSimulation && gun.Activate==1)
            OnServer.Interact(gun.InteractActivate,0);
    }

    private static WeaponReserveCache hudReserve;

    internal static void Show()
    {
        Scope.Show();
        if(UnityEngine.Event.current.type!=UnityEngine.EventType.Repaint)return;
        if(Scoped || !OnTitan || !InventoryManager.Instance || WorldManager.IsGamePaused || Cursor.visible ||
           !InventoryManager.ShowUi || CameraController.CinematicMode ||
           InventoryManager.ActiveHandSlot?.Get() is not ProjectileLauncher gun || !Weapon(gun)){
            hudReserve.Clear();
            return;
        }
        var cycle=timers.GetOrCreateValue(gun);
        if(Electric(gun.PrefabName)){
            hudReserve.Clear();
            var cell=gun.Slots[0].Get<BatteryCell>();
            int percent=!IsArcCell(cell)?0:GameManager.RunSimulation?Mathf.Clamp(Mathf.RoundToInt(cell.PowerRatio*100f),0,100):cell.CurrentPowerPercentage;
            bool heavy=gun.PrefabName==ArcCarbine;
            string state=gun.IsBroken?"DAMAGED":Time.timeAsDouble<cycle.ReloadUntil?"SWAPPING":
                !IsArcCell(cell)?"[R] FIT ARC CELL":cell.IsBroken?"[R] REPLACE CELL":
                (GameManager.RunSimulation?!Supply(gun):(percent+.51f)*.01f*cell.PowerMaximum<Joules(gun.PrefabName))?"[R] RECHARGE":
                Time.timeAsDouble<Math.Max(cycle.NextShot,cycle.NextRequest)?"CYCLING":"[R] ARC CELL";
            WeaponHud.Draw(heavy?"STORM CARBINE":"ARC PISTOL",percent,100,Joules(gun.PrefabName),state,true);
            return;
        }
        var mag=Loaded(gun);
        int loaded=mag?mag.Quantity:0;
        var owner=gun.RootParentHuman;
        bool left=InventoryManager.ActiveHandSlot==owner?.LeftHandSlot;
        double now=Time.timeAsDouble;
        bool reloading=now<cycle.ReloadUntil;
        if(hudFrame<Time.frameCount-1)hudReserve.Clear();
        if(hudReserve.NeedsScan(Time.unscaledTimeAsDouble,
           (RuntimeHelpers.GetHashCode(OrbitalSimulation.System),owner?.ReferenceId??0,left,gun.ReferenceId,
            mag?.ReferenceId??0,loaded,cycle.ReloadUntil,reloading)))
            Spare(gun,out hudReserve.Count);
        int spare=hudReserve.Count;
        bool supported=HasSupport(gun);
        string name=gun.PrefabName switch {
            Pistol => left?"LEFT / .45":"RIGHT / .45",
            Shotgun => supported?"BOTH HANDS / SHOTGUN":"SHOTGUN",
            Sniper => "RIFLE / 5×",
            _ => left?"LEFT / SMG / 9 mm":"RIGHT / SMG / 9 mm"
        };
        string action=gun.IsBroken?"DAMAGED":!supported?"FREE OTHER HAND":reloading?"RELOADING":
            gun.PrefabName==Shotgun && now<Math.Max(cycle.NextShot,cycle.NextRequest)?"PUMPING":
            gun.PrefabName==Sniper && now<Math.Max(cycle.NextShot,cycle.NextRequest)?"CYCLING":
            spare>0?"[R] RELOAD":!mag?"CHECK PACK":now<cycle.EmptyHintUntil?"NO SPARES":"";
        WeaponHud.Draw(name,loaded,LoadLimit(gun.PrefabName),spare,action);
    }
}
