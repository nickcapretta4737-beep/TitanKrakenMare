using System;
using Assets.Scripts;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Clothing;
using Assets.Scripts.Objects.Entities;
using Assets.Scripts.Objects.Items;
using CharacterCustomisation;
using HarmonyLib;
using UnityEngine;
using Object = UnityEngine.Object;

namespace KrakenMare;

// Native wearable and battery components retain their slots, seal state,
// repair interactions and save/network records. The store alone issues them.
[HarmonyPatch]
internal static class ExpeditionGear
{
    internal const string Suit="ItemKrakenArmouredHardsuit";
    internal const string Helmet="ItemKrakenArmouredHelmet";
    internal const string Battery="ItemKrakenWirelessCellXL";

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
        ExpeditionPlates.Dispose();
        AuroraShell.Dispose();
        AuroraUniformLook.Dispose();
    }
    private static void DuringLoad()=>Register(false);
    private static void Register(bool late)
    {
        Clone<Item>("ItemHardSuit",Suit,late);
        Clone<Item>("ItemHardsuitHelmet",Helmet,late);
        Clone<WirelessBattery>("Battery_Wireless_cell_Big",Battery,late);
        Clone<Jetpack>("ItemHardJetpack",AuroraDrive.Id,late);
        Clone<Uniform>("UniformOrangeJumpSuit",AuroraUniform.Id,late);
    }

    private static void Clone<T>(string donor,string id,bool late) where T:Item
    {
        if(Prefab.Find<Thing>(id))return;
        T item=null;
        try{
            item=Object.Instantiate(Rod.FindSource<T>(donor),Prefab.PrefabsGameObject.transform);
            Rod.SetIdentity(item,id);
            ExpeditionSlots.Expand(item);
            if(id==AuroraUniform.Id){
                AuroraUniform.Configure(item);
                AuroraUniformLook.Fit(item);
            }
            if(id==Suit){
                var reserve=item.Slots[item.Slots.Count-1];
                reserve.StringKey="KrakenReserveBattery";
                reserve.StringHash=Animator.StringToHash(reserve.StringKey);
            }
            if(item is Jetpack pack && id==AuroraDrive.Id){
                AuroraDrive.Configure(pack);
                AuroraShell.Fit(pack);
            }
            if(id is Suit or Helmet)ExpeditionPlates.Fit(item,id==Helmet);
            // Keep the actual wireless receiver. Omni range, efficiency and
            // transmitter power sharing stay under the native power system.
            if(item is WirelessBattery cell)cell.PowerMaximum*=4f;
            item.OnPrefabLoad();
            Rod.Publish(item);
            if(late)item.OnAllPrefabsLoaded();
        }catch(Exception ex){
            if(item && !Prefab.AllPrefabs.Contains(item))Object.Destroy(item.gameObject);
            Debug.LogError($"Kraken Mare could not register {id}. {ex}");
        }
    }

    // The game clears the separate armour renderer after applying a full
    // suit and again after refreshing cosmetics. Refill only that empty
    // layer on this particular suit. Native unequip clears it as usual.
    [HarmonyPostfix,HarmonyPatch(typeof(PlayerCosmeticsBehaviour),nameof(PlayerCosmeticsBehaviour.ApplyArmor))]
    private static void WearPlates(PlayerCosmeticsBehaviour __instance,KitItem __0,Human ____human)
    {
        if(__0 || !____human || ____human.SuitSlot?.Get()?.PrefabName!=Suit)return;
        ExpeditionPlates.Wear(__instance);
    }

    [HarmonyPrefix,HarmonyPatch(typeof(Thing),nameof(Thing.Awake))]
    private static void ResetRenderers(Thing __instance)
    {
        if(__instance.PrefabName is Suit or Helmet or Battery or AuroraDrive.Id or AuroraUniform.Id)Rod.ClearRenderers(__instance);
    }

    // Some suits have their own whitelist in addition to the back slot.
    // Use the donor's identity only for that compatibility check.
    [HarmonyPrefix,HarmonyPatch(typeof(SuitBase),nameof(SuitBase.IsAllowedBackpackPrefab))]
    private static void CheckHarness(ref Backpack __0)
    {
        if(__0 && __0.PrefabName==AuroraDrive.Id && Prefab.Find<Jetpack>("ItemHardJetpack") is { } donor)
            __0=donor;
    }

    // RegisterNew covers both store orders and Creative spawns. Saved items
    // and network replicas use RegisterAs and keep the player's paint.
    [HarmonyPostfix,HarmonyPatch(typeof(Referencable),nameof(Referencable.RegisterNew))]
    private static void PaintNewArmour(IReferencable __0,bool __result)
    {
        if(!__result || __0 is not Item item || item.PrefabName is not (Suit or Helmet) ||
            !GameManager.RunSimulation || GameManager.GameState is not (GameState.Running or GameState.Paused))return;
        try{
            // GetColorSwatch matches the material name, including its Color prefix.
            var paint=GameManager.GetColorSwatch("ColorBlack") ?? GameManager.GetColorSwatch("Black");
            if(paint!=null)item.SetCustomColor(paint);
        }catch(Exception ex){
            // A missing renderer must never interrupt creation of a registered item.
            Debug.LogWarning("Titan could not apply the black armour finish. "+ex.Message);
        }
    }

    // Called once at purchase. Loading a cell must never replenish its charge.
    internal static void Prepare(Thing item)
    {
        if(!GameManager.RunSimulation || !item)return;
        if(item is WirelessBattery cell && item.PrefabName==Battery){
            cell.PowerStored=cell.PowerMaximum;
            cell.UpdateBatteryState();
            cell.CurrentPowerPercentage=100;
        }
    }

    [HarmonyPrefix,HarmonyPatch(typeof(BatteryCell),nameof(BatteryCell.HandleColdLoss))]
    private static void Insulation(BatteryCell __instance,ref float __1)
    {
        if(__instance.PrefabName==Battery)__1*=.2f;
    }

    // Scale attacks on the host. ArmouredSeal handles punctures and repairs.
    private static bool Ready(Thing gear,string id)=>gear && gear.PrefabName==id &&
        !gear.IsBeingDestroyed && !gear.IsBroken && (id!=Helmet || !gear.IsOpen);
    internal static float ClawMultiplier(Human player)=>
        1f-(Ready(player.SuitSlot?.Get(),Suit)?.35f:0f)-(Ready(player.HelmetSlot?.Get(),Helmet)?.15f:0f);
    internal static float ImpactMultiplier(Human player,bool head)=>
        (head ? Ready(player.HelmetSlot?.Get(),Helmet) : Ready(player.SuitSlot?.Get(),Suit)) ? .5f : 1f;
    internal static float WearMultiplier(Thing gear)=>
        Ready(gear,Suit) || Ready(gear,Helmet) ? .4f : 1f;
}
