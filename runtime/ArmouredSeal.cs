using System;
using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.Networking;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Items;
using HarmonyLib;
using UnityEngine;

namespace KrakenMare;

[HarmonyPatch]
internal static class ArmouredSeal
{
    private static readonly List<DynamicThing> armour=new();
    private static double lastRepair=double.NaN;
    private static bool warned;

    // Collisions, claws, bullets and saved or replicated leaks all pass
    // through this setter. Check the struck piece independently so a mixed
    // outfit still leaves the ordinary helmet or suit vulnerable.
    [HarmonyPrefix,HarmonyPatch(typeof(AtmosphericItem),nameof(AtmosphericItem.LeakRatio),MethodType.Setter)]
    internal static bool PreventPuncture(AtmosphericItem __instance,ref float __0)
    {
        if(__instance.PrefabName is not (ExpeditionGear.Suit or ExpeditionGear.Helmet))return true;
        // Only use the native setter (including its network update) if
        // there is an old puncture to seal. No leak effect on a fresh hit.
        __0=0f;
        return __instance.LeakRatio!=0f;
    }

    // RegisterNew and RegisterAs both assign references. An item keeps the
    // same reference when dropped, equipped, packed or moved between players.
    [HarmonyPostfix,HarmonyPatch(typeof(DynamicThing),nameof(DynamicThing.OnAssignedReference))]
    private static void Track(DynamicThing __instance)
    {
        if(__instance.PrefabName is ExpeditionGear.Suit or ExpeditionGear.Helmet &&
           !__instance.IsCursor && !NetworkManager.IsClient && !armour.Contains(__instance))
            armour.Add(__instance);
    }

    [HarmonyPrefix,HarmonyPatch(typeof(WorldManager),nameof(WorldManager.ClearWorld))]
    private static void Reset()
    {
        armour.Clear();
        lastRepair=double.NaN;
        warned=false;
    }

    // The host calls this with the unpaused Titan clock. Native saves store
    // repaired damage, so start a fresh interval after loading. Never grant
    // elapsed save time twice, or bank repairs for a future injury.
    internal static void Tick(double now,int daySeconds)
    {
        if(armour.Count==0 || !GameManager.RunSimulation)return;
        float fraction=RepairFraction(ref lastRepair,now,daySeconds);
        if(fraction<=0)return;
        fraction=Math.Min(1f,fraction*(1f+.5f*Research.Level(28)));
        for(int i=armour.Count-1;i>=0;i--){
            var item=armour[i];
            if(!item || item.IsBeingDestroyed || item.ReferenceId<=0){
                armour.RemoveAt(i);
                continue;
            }
            try{Repair(item,fraction);}
            catch(Exception ex){
                if(!warned)Debug.LogWarning("Titan armour repair failed. "+ex);
                warned=true;
            }
        }
        if(armour.Count==0)lastRepair=double.NaN;
    }

    internal static float RepairFraction(ref double previous,double now,int daySeconds)
    {
        if(!double.IsFinite(now) || daySeconds<=0)return 0;
        if(!double.IsFinite(previous) || now<previous){previous=now;return 0;}
        double elapsed=now-previous;
        if(elapsed<daySeconds/100d)return 0;
        previous=now;
        return (float)Math.Min(1d,.05d*elapsed/daySeconds);
    }

    internal static void Repair(DynamicThing item,float fraction)
    {
        if(item.PrefabName is not (ExpeditionGear.Suit or ExpeditionGear.Helmet) ||
           item.DamageState is not {Indestructable:false,Defend:false,MaxDamage:>0} damage ||
           !float.IsFinite(damage.MaxDamage) || !(fraction>0))return;
        // Native Heal(quantity) spends the amount on each channel. Share one
        // budget across both channels, including any repair mesh upgrade.
        float total=damage.Brute+damage.Burn;
        float budget=damage.MaxDamage*fraction;
        if(total>0){
            if(budget>=total)damage.HealAll();
            else{
                float brute=Math.Min(budget,damage.Brute);
                if(brute>0)damage.Damage(ChangeDamageType.Decrement,brute,DamageUpdateType.Brute);
                if(budget>brute)damage.Damage(ChangeDamageType.Decrement,budget-brute,DamageUpdateType.Burn);
            }
        }
        // Clear any legacy puncture independently of the durability budget.
        if(item is AtmosphericItem air && air.LeakRatio>0)air.LeakRatio=0f;
    }
}
