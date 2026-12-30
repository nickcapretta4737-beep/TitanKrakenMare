using System;
using System.Runtime.CompilerServices;
using Assets.Scripts;
using Assets.Scripts.Atmospherics;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Electrical;
using Assets.Scripts.Objects.Entities;
using Assets.Scripts.Objects.Items;
using HarmonyLib;
using UnityEngine;

namespace KrakenMare;

// Sensors need a local sample of the sea. Never register it in the grid, send
// it to the gas solver, or replace the global atmosphere shared by dry cells.
[HarmonyPatch]
internal static class OceanSensors
{
    private static readonly ConditionalWeakTable<Thing,Atmosphere> Samples = new();
    private static readonly AccessTools.FieldRef<Atmosphere,VolumeLitres> Volume =
        AccessTools.FieldRefAccess<Atmosphere,VolumeLitres>("_totalVolumeLiquidsCached");
    private static readonly AccessTools.FieldRef<Atmosphere,MoleQuantity> Moles =
        AccessTools.FieldRefAccess<Atmosphere,MoleQuantity>("_totalMolesCached");
    private static readonly AccessTools.FieldRef<Atmosphere,PressurekPa> Pressure =
        AccessTools.FieldRefAccess<Atmosphere,PressurekPa>("_pressureGassesAndLiquidsCached");

    private static Atmosphere Read(Thing device,Atmosphere air,Vector3 point)
    {
        if(air==null || air.BeingDestroyed ||
           air.Mode is not (AtmosphereHelper.AtmosphereMode.World or AtmosphereHelper.AtmosphereMode.Global) ||
           !Sea.TryColumn(point,out _,out double kPa)) return air;
        double litres=air.Volume.ToDouble();
        if(!(litres>0) || !double.IsFinite(litres)) return air;

        // Global mode allows remote clients to use the mixture's own temperature.
        // Cache the totals used by UI and IC readers off the atmosphere thread.
        var sea=Samples.GetValue(device,static _=>new Atmosphere {
            Mode=AtmosphereHelper.AtmosphereMode.Global, WillSave=false, IsCachable=true
        });
        if(Volume(sea).ToDouble()!=litres){
            sea.Volume=air.Volume;
            sea.GasMixture=Liquid.Sample(litres);
            Moles(sea)=sea.GasMixture.GetTotalMolesGassesAndLiquids;
            Volume(sea)=air.Volume;
        }
        Pressure(sea)=new PressurekPa(kPa);
        return sea;
    }

    [HarmonyPostfix,HarmonyPatch(typeof(AtmosAnalyser),"GetScannedAtmosphere")]
    private static void Tablet(AtmosAnalyser __instance,ref Atmosphere __result)
    {
        if(!Titan.Read(out _) || CursorManager.CursorThing is IThermal) return;
        var owner=__instance.RootParentHuman;
        if(owner && owner==Human.LocalHuman && owner.GridController==GridController.World)
            __result=Read(__instance,__result,OceanPressure.AtHead(owner));
    }

    [HarmonyPostfix,HarmonyPatch(typeof(GasSensor),nameof(GasSensor.FindAtmosphere))]
    private static void Sensor(GasSensor __instance)
    {
        if(!Titan.Read(out _) || __instance.GridController!=GridController.World || __instance.IsCursor) return;
        __instance.WorldAtmosphere=Read(__instance,__instance.WorldAtmosphere,__instance.CenterPosition);
    }

    // An atmosphere worker normally calculates pressure from the gas inventory.
    // Liquid head is an external load and the sample contains no gas at all.
    [HarmonyPostfix,HarmonyPatch(typeof(GasSensor),nameof(GasSensor.AirPressure),MethodType.Getter)]
    private static void LogicPressure(GasSensor __instance,ref PressurekPa __result)
    {
        if(Titan.Read(out _) && Samples.TryGetValue(__instance,out var sample) &&
           ReferenceEquals(sample,__instance.WorldAtmosphere)) __result=Pressure(sample);
    }

    [HarmonyPrefix,HarmonyPatch(typeof(GasSensor),nameof(GasSensor.GetPassiveTooltip),typeof(Collider))]
    private static void Refresh(GasSensor __instance)
    {
        if(Titan.Read(out _) && !__instance.IsCursor && __instance.GridController==GridController.World)
            __instance.FindAtmosphere();
    }
}
