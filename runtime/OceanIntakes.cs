using System;
using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.Atmospherics;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Entities;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.Objects.Pipes;
using Assets.Scripts.Util;
using HarmonyLib;
using Objects.Electrical;
using UnityEngine;

namespace KrakenMare;

// Stop gas exchange at an exposed, submerged opening. Sealed equipment,
// enclosed rooms, pipe-to-pipe pumps and real liquid handling remain native.
[HarmonyPatch]
internal static class OceanIntakes
{
    private static bool Submerged(Thing device) =>
        Titan.Read(out Front f) && device.Position.y<f.SeaLevel &&
        device.GridController==GridController.World && Sea.Open(device.Position);

    private static bool WetCell(Atmosphere cell) =>
        cell?.Mode==AtmosphereHelper.AtmosphereMode.World && !cell.BeingDestroyed &&
        cell.ParentGridController==GridController.World && cell.Room==null && Sea.Open(cell.Grid.ToVector3());

    [HarmonyPrefix,HarmonyPatch(typeof(PassiveVent),nameof(PassiveVent.OnAtmosphericTick))]
    private static bool Passive(PassiveVent __instance) => !Submerged(__instance);

    [HarmonyPrefix,HarmonyPatch(typeof(WallVent),nameof(WallVent.OnAtmosphericTick))]
    private static bool ThroughWall(WallVent __instance,WorldGrid ____facingGrid,WorldGrid ____rearGrid)
    {
        if(!Titan.Read(out _) || __instance.GridController!=GridController.World) return true;
        return !Sea.Open(____facingGrid.Value.ToVector3()) && !Sea.Open(____rearGrid.Value.ToVector3());
    }

    // Keep ActiveVent.OnAtmosphericTick running so its power, operability and
    // flow state are maintained. Crew module internals are never world gas.
    [HarmonyPrefix,HarmonyPatch(typeof(ActiveVent),"PumpGasToPipe")]
    private static bool ActiveIn(ActiveVent __instance,Atmosphere __0,ref PressurekPa __result) =>
        Active(__instance,__0,ref __result);

    [HarmonyPrefix,HarmonyPatch(typeof(ActiveVent),"PumpGasToWorld")]
    private static bool ActiveOut(ActiveVent __instance,Atmosphere __0,ref PressurekPa __result) =>
        Active(__instance,__0,ref __result);

    private static bool Active(ActiveVent vent,Atmosphere cell,ref PressurekPa moved)
    {
        if(cell?.Mode!=AtmosphereHelper.AtmosphereMode.World || !Submerged(vent)) return true;
        moved=PressurekPa.Zero;
        return false;
    }

    [HarmonyPrefix,HarmonyPatch(typeof(PoweredVentSingleGrid),"ExchangeWithWorld")]
    private static bool Single(PoweredVentSingleGrid __instance) => Powered(__instance);

    [HarmonyPrefix,HarmonyPatch(typeof(PoweredVentMultiGrid),"ExchangeWithWorld")]
    private static bool Multiple(PoweredVentMultiGrid __instance) => Powered(__instance);

    private static bool Powered(PoweredVent vent)
    {
        if(!Submerged(vent)) return true;
        vent.FlowIndicatorStatus=FlowIndicatorState.None;
        return false;
    }

    // The multi-grid vent and industrial filtration fan can reach six grids
    // away. Exclude submerged sources even when the aperture itself is dry.
    [HarmonyPrefix,HarmonyPatch(typeof(MultiGridAtmospherics),nameof(MultiGridAtmospherics.PumpGasToPipe))]
    private static bool Neighbour(Atmosphere __0,ref PressurekPa __result)
    {
        if(!Titan.Read(out _) || !WetCell(__0)) return true;
        __result=PressurekPa.Zero;
        return false;
    }

    [HarmonyPrefix,HarmonyPatch(typeof(MultiGridAtmospherics),nameof(MultiGridAtmospherics.VentWorldToInternal))]
    private static bool Fan(ref List<WorldGrid> __1)
    {
        if(!Titan.Read(out _) || __1==null || __1.Count==0) return true;
        List<WorldGrid> dry=null;
        for(int i=0;i<__1.Count;i++){
            if(Sea.Open(__1[i].Value.ToVector3())) dry??=__1.GetRange(0,i);
            else dry?.Add(__1[i]);
        }
        if(dry==null) return true;
        __1=dry;
        return dry.Count>0;
    }

    [HarmonyPrefix,HarmonyPatch(typeof(DynamicScrubber),"GetFromAtmos")]
    private static bool Scrubber(DynamicScrubber __instance) => !Submerged(__instance);

    [HarmonyPrefix,HarmonyPatch(typeof(DynamicScrubber),"GetFromCell")]
    private static bool ScrubberCell(DynamicScrubber __instance,Grid3 __0) =>
        !Titan.Read(out _) || __instance.GridController!=GridController.World || !Sea.Open(__0.ToVector3());

    // A ruptured line or organ pipe must not siphon free nitrogen underwater.
    // Preserve pressure relief into the environment from the pressurised side.
    [HarmonyPrefix,HarmonyPatch(typeof(AtmosphereHelper),nameof(AtmosphereHelper.MoveToEqualizeBidirectional))]
    private static bool Equalise(Atmosphere __0,Atmosphere __1,AtmosphereHelper.MatterState __3)
    {
        if(__3!=AtmosphereHelper.MatterState.Gas || __0?.Mode!=AtmosphereHelper.AtmosphereMode.Network ||
           !Titan.Read(out _) || !WetCell(__1)) return true;
        return __0.PressureGassesAndLiquids > __1.PressureGassesAndLiquids;
    }

    [HarmonyPrefix,HarmonyPatch(typeof(AtmosphereHelper),nameof(AtmosphereHelper.Mix))]
    private static bool Mix(Atmosphere __0,Atmosphere __1,AtmosphereHelper.MatterState __2)
    {
        if(__2==AtmosphereHelper.MatterState.Liquid || !Titan.Read(out _))return true;
        if(__0?.Mode==AtmosphereHelper.AtmosphereMode.Network) return !WetCell(__1);
        if(__1?.Mode==AtmosphereHelper.AtmosphereMode.Network) return !WetCell(__0);
        return true;
    }

    // The game's liquid tool calls DrainLiquids only after checking power,
    // direction, trigger and capacity. Spend the unused part of that same
    // per-tick budget on methane after finite local puddles have gone first.
    [HarmonyPrefix,HarmonyPatch(typeof(AtmosphereHelper),nameof(AtmosphereHelper.DrainLiquids))]
    private static void BeforeVacuum(Atmosphere __0,Atmosphere __1,VolumeLitres __2,out double __state)
    {
        __state=0;
        if(__1?.Mode!=AtmosphereHelper.AtmosphereMode.Thing || __1.Thing is not LiquidVacuum vacuum ||
           __0?.Mode!=AtmosphereHelper.AtmosphereMode.World || __1.BeingDestroyed || __1.IsAwaitingEvent ||
           __0.ParentGridController!=GridController.World || !GameManager.RunSimulation ||
           !AtmosphereHelper.CanWriteAccess || !Titan.Read(out _) ||
           vacuum.ParentSlot?.Parent is not Human holder ||
           (vacuum.ParentSlot!=holder.LeftHandSlot && vacuum.ParentSlot!=holder.RightHandSlot) ||
           holder.GridController!=GridController.World || !Sea.Open(holder.Position)) return;
        double litres=__2.ToDouble()/__0.LiquidWorldVolumeScale;
        if(double.IsFinite(litres) && litres>0) __state=__1.TotalVolumeLiquids.ToDouble()+litres;
    }

    [HarmonyPostfix,HarmonyPatch(typeof(AtmosphereHelper),nameof(AtmosphereHelper.DrainLiquids))]
    private static void AfterVacuum(Atmosphere __1,float __3,double __state,bool __runOriginal)
    {
        if(!__runOriginal || !(__state>0) || __1.BeingDestroyed || !__1.GasMixture.IsValid) return;
        double maximum=Math.Min(__1.Volume.ToDouble()*__3,
            (__1.Volume-Atmosphere.GetMinimumGasVolume(__1.Mode)).ToDouble());
        double amount=Math.Min(maximum,__state)-__1.TotalVolumeLiquids.ToDouble();
        if(amount>1e-8 && double.IsFinite(amount)) __1.Add(Liquid.Sample(amount));
    }
}
