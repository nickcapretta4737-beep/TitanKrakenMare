using System;
using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.Atmospherics;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Inventory;
using Assets.Scripts.Networking;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Clothing;
using Assets.Scripts.Objects.Entities;
using Assets.Scripts.Objects.Items;
using HarmonyLib;
using Trading;
using UnityEngine;
using Object=UnityEngine.Object;

namespace KrakenMare;

// A one-diver wet sub. Native harness, directional jets, stabilizer, inventory,
// suit breathing, gas and repairs stay in charge of movement and survival.
[HarmonyPatch]
internal static partial class Abyss
{
    internal const string Suit="ItemKrakenDiveSuit", Helmet="ItemKrakenDiveHelmet",
        Sub="ItemKrakenDiverSub", Core="ItemKrakenLabCore";
    private const string Tank="ItemGasCanisterEmpty";
    private static double lastPower=double.NaN;
    private static volatile long[] insulated=Array.Empty<long>();
    private static readonly List<long> shellIds=new();

    internal static void Install()
    {
        Prefab.OnPrefabsLoaded-=Register;
        Prefab.OnPrefabsLoaded+=Register;
        if(Prefab.Character && Prefab.PrefabsGameObject && Prefab.Character==Prefab.Find<Thing>("Character"))
            Register(true);
    }

    internal static void Dispose()
    {
        Prefab.OnPrefabsLoaded-=Register;
        Reset();
        AbyssView.Dispose();
    }

    internal static void Reset()
    {
        attempted=false;
        insulated=Array.Empty<long>();
        shellIds.Clear();
        lastPower=double.NaN;
        AbyssView.Reset();
    }

    private static void Register()=>Register(false);
    private static void Register(bool late)
    {
        Clone("ItemHardSuit",Suit,late);
        Clone("ItemHardsuitHelmet",Helmet,late);
        Clone("ItemHardJetpack",Sub,late);
        Clone("ItemDataDisk",Core,late);
    }

    private static void Clone(string donor,string id,bool late)
    {
        if(Prefab.Find<Thing>(id))return;
        Item item=null;
        try{
            item=Object.Instantiate(Rod.FindSource<Item>(donor),Prefab.PrefabsGameObject.transform);
            Rod.SetIdentity(item,id);
            if(id==Core){
                item.SlotType=Slot.Class.None;
                item.CreatedReagentMixture=new Reagents.ReagentMixture();
            }else if(item is Jetpack pack){
                pack.JetPackPower=10;
                pack.JetPackSpeed=9;
                // Keep all original slot indices, including the gas drive.
                AddSocket(pack,"AirTank",Slot.Class.GasCanister);
                AddSocket(pack,"Battery",Slot.Class.Battery);
                AbyssView.Fit(pack);
            }else{
                // Only the new pressure shells get this rating. This does
                // not patch atmospheric pressure, the lung or tank limits.
                item.PressureDecayRateMultiplier=0;
                if(id==Helmet)
                    foreach(var lamp in item.GetComponentsInChildren<Light>(true))
                        if(lamp.type==LightType.Spot){
                            lamp.range=Math.Max(38,lamp.range);
                            lamp.spotAngle=68;
                            lamp.intensity*=2f;
                        }
            }
            item.OnPrefabLoad();
            Rod.Publish(item);
            if(late)item.OnAllPrefabsLoaded();
        }catch(Exception ex){
            if(item && !Prefab.AllPrefabs.Contains(item))Object.Destroy(item.gameObject);
            Debug.LogError("Titan failed to register "+id+". "+ex);
        }
    }

    private static void AddSocket(Jetpack pack,string name,Slot.Class type)
    {
        pack.Slots.Add(new Slot{
            Parent=pack,Action=(InteractableType)((int)InteractableType.Slot1+pack.Slots.Count),
            Type=type,StringKey=name,StringHash=Animator.StringToHash(name),
            SpecificTypePrefabHashes=Array.Empty<int>(),RealWorldScale=true,
            Size=new Vector3(.5f,.65f,.5f),HidesOccupant=true,IsInteractable=true,IsSwappable=true
        });
    }

    [HarmonyPrefix,HarmonyPatch(typeof(Thing),nameof(Thing.Awake))]
    private static void Renderers(Thing __instance)
    {
        if(__instance.PrefabName is Suit or Helmet or Sub or Core)Rod.ClearRenderers(__instance);
    }

    [HarmonyPrefix,HarmonyPatch(typeof(SuitBase),nameof(SuitBase.IsAllowedBackpackPrefab))]
    private static void Harness(ref Backpack __0)
    {
        if(__0 && __0.PrefabName==Sub && Prefab.Find<Jetpack>("ItemHardJetpack") is {} donor)__0=donor;
    }

    // A closed matched shell limits heat transfer in a flooded column only.
    // Protect the regulator from cold without giving the diver infinite air.
    [HarmonyPostfix,HarmonyPatch(typeof(SuitBase),nameof(SuitBase.ConvectionFactor),MethodType.Getter)]
    private static void Jacket(SuitBase __instance,ref float __result)
    {
        var ids=insulated;
        if(ids.Length!=0 && __result>0 && Array.IndexOf(ids,__instance.ReferenceId)>=0)__result*=.3f;
    }

    private static bool TankFill(Slot slot,Chemistry.GasType gas,ColorSwatch paint,List<DynamicThing> made)
    {
        if(slot==null || !slot.IsEmpty())return false;
        var tank=OnServer.Create<GasCanister>(Tank,slot);
        if(!tank)return false;
        made.Add(tank);
        if(tank.ParentSlot!=slot || tank.InternalAtmosphere==null)return false;
        if(paint!=null)tank.SetCustomColor(paint);
        return new GasAction{Type=gas,Moles=150f,Celsius=20f}.Execute(tank,null);
    }

    internal static bool Fit(DynamicThing cargo,ColorSwatch green,List<DynamicThing> made)
    {
        if(!GameManager.RunSimulation || NetworkManager.IsClient || cargo is not Jetpack pack ||
           pack.PrefabName!=Sub || pack.Slots.Count<3)return false;
        if(!TankFill(pack.PropellentSlot,Chemistry.GasType.Nitrogen,green,made) ||
           !TankFill(pack.Slots[pack.Slots.Count-2],Chemistry.GasType.Oxygen,GameManager.GetColorSwatch("ColorWhite"),made))return false;
        var cell=OnServer.Create<BatteryCell>("ItemBatteryCellLarge",pack.Slots[pack.Slots.Count-1]);
        if(!cell)return false;
        made.Add(cell);
        cell.PowerStored=cell.PowerMaximum;
        cell.UpdateBatteryState();
        cell.CurrentPowerPercentage=100;
        return Verify(cargo,made);
    }

    private static BatteryCell CellOf(Jetpack pack)=>pack.Slots[pack.Slots.Count-1].Get<BatteryCell>();

    internal static bool Verify(DynamicThing cargo,List<DynamicThing> made)
    {
        if(cargo is not Jetpack pack || pack.PrefabName!=Sub || pack.Slots.Count<3)return false;
        var drive=pack.PropellentSlot?.Get<GasCanister>();
        var air=pack.Slots[pack.Slots.Count-2].Get<GasCanister>();
        var cell=CellOf(pack);
        return drive && air && cell && air!=drive && made.Contains(air) && made.Contains(drive) && made.Contains(cell)
            && cell.PowerStored>0 && !air.IsBeingDestroyed && !drive.IsBeingDestroyed && !cell.IsBeingDestroyed;
    }

    internal static Jetpack Worn(Human h)=>h && !h.IsDead && !h.IsBeingDestroyed && !h.IsCursor &&
        h.TryGetJetpack(out var pack) && pack && pack.PrefabName==Sub && !pack.IsBroken ? pack : null;

    internal static float Charge(Jetpack pack)
    {
        var cell=CellOf(pack);
        if(!cell || cell.IsBroken || cell.IsBeingDestroyed || cell.PowerMaximum<=0)return 0;
        float level=GameManager.RunSimulation ? cell.PowerStored/cell.PowerMaximum : cell.CurrentPowerPercentage*.01f;
        return float.IsFinite(level)?Mathf.Clamp01(level):0;
    }

    internal static void Tick(Front f,bool holding)
    {
        if(holding)return;
        if(GameManager.RunSimulation && !NetworkManager.IsClient){
            PlaceLab();
            if(double.IsNaN(lastPower) || f.Seconds<lastPower)lastPower=f.Seconds;
            if(f.Seconds-lastPower>=.5){
                float seconds=(float)Math.Min(2,f.Seconds-lastPower);
                lastPower=f.Seconds;
                shellIds.Clear();
                foreach(var h in Human.AllHumans){
                    if(!h || h.IsDead || h.IsCursor || h.IsSleeping || !h.IsLocalPlayer && h.OrganBrain?.IsOnline!=true ||
                       h.IsBeingDestroyed || h.GridController!=GridController.World ||
                       h.CenterPosition.y>=f.SeaLevel)continue;
                    var pack=Worn(h);
                    var shell=h.SuitSlot?.Get();
                    bool sealedDive=shell && shell.PrefabName==Suit && !shell.IsBroken && !shell.IsLeaking &&
                        h.HasInternals && h.InternalsOn && h.HeadAsSpaceHelmet is {PrefabName:Helmet,IsBroken:false,IsLeaking:false};
                    if((!pack && !sealedDive) || !Sea.Open(h.CenterPosition))continue;
                    if(sealedDive)shellIds.Add(shell.ReferenceId);
                    if(!pack || Charge(pack)<=0)continue;
                    var cell=CellOf(pack);
                    cell.PowerStored=Mathf.Max(0,cell.PowerStored-seconds*(pack.AnyEmissions?105:35));
                    cell.UpdateBatteryState();
                }
                // Convection also runs on atmospheric workers. Never call
                // Unity or traverse ocean cells on the worker thread.
                var prior=insulated;
                bool same=prior.Length==shellIds.Count;
                for(int i=0;same && i<prior.Length;i++)same=prior[i]==shellIds[i];
                if(!same)insulated=shellIds.ToArray();
            }
        }
        if(!GameManager.IsBatchMode && !Application.isBatchMode)AbyssView.Tick(f,InventoryManager.ParentHuman);
    }

    internal static void Show()=>AbyssView.Show();
}
