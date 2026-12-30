using System;
using System.Collections.Generic;
using System.Reflection.Emit;
using Assets.Scripts;
using Assets.Scripts.Atmospherics;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Clothing;
using Assets.Scripts.Objects.Entities;
using Assets.Scripts.Objects.Motherboards;
using Assets.Scripts.UI;
using HarmonyLib;
using UnityEngine;

namespace KrakenMare;

[HarmonyPatch]
internal static class OceanPressure
{
    // WorldCenterOfMass is also available on a dedicated server and during
    // an IC tick, when the character's animated head transform may be stale.
    internal static Vector3 AtHead(Human player) => player.CenterPosition + Vector3.up * .72f;

    private static bool Sample(Human player, out double kPa)
    {
        kPa = 0;
        return Titan.IsWorld(WorldManager.CurrentWorldId) && player && !player.IsBeingDestroyed &&
            player.GridController == GridController.World && Sea.TryColumn(AtHead(player), out _, out kPa);
    }

    private static bool Exposed(Human player, out double kPa)
    {
        kPa = 0;
        // A sealed helmet is the usual case. Avoid repeating the column
        // search for each internal gauge, pressure warning and life tick.
        return Titan.IsWorld(WorldManager.CurrentWorldId) && player && !player.IsBeingDestroyed &&
            !(player.HasInternals && player.InternalsOn) && Sample(player, out kPa);
    }

    // PressureExternal is the suit's native logic channel. Leave the regulator
    // setting, the helmet, and the suit's internal gas inventory independent.
    [HarmonyPostfix, HarmonyPatch(typeof(SuitBase), nameof(SuitBase.GetLogicValue), typeof(LogicType))]
    private static void SuitPressure(SuitBase __instance, LogicType __0, ref double __result)
    {
        if (__0 == LogicType.PressureExternal && Titan.IsWorld(WorldManager.CurrentWorldId) &&
            Sample(__instance.ParentEntity, out double kPa)) __result = kPa;
    }

    private static PressurekPa Outside(PressurekPa gas, PlayerStateWindow window) =>
        Sample(window.Parent, out double kPa) ? new PressurekPa(kPa) : gas;

    private static PressurekPa Inside(PressurekPa gas, PlayerStateWindow window) =>
        Exposed(window.Parent, out double kPa) ? new PressurekPa(kPa) : gas;

    private static PressurekPa Status(PressurekPa gas) =>
        Exposed(StatusUpdates.Parent?.AsHuman, out double kPa) ? new PressurekPa(kPa) : gas;

    private static PressurekPa BreathingPressure(PressurekPa gas, Human player) =>
        Exposed(player, out double kPa) ? new PressurekPa(kPa) : gas;

    private static AtmosphereHelper.MatterState Exchange(AtmosphereHelper.MatterState native, Entity entity)
    {
        // OceanExposure stops submerged breaths before this method runs.
        // With the head still dry, the native 50% cell rule must not pump
        // the rising methane into the lungs along with breathable room air.
        if (native==AtmosphereHelper.MatterState.All && Titan.Read(out Front f) &&
            entity is Human h && !h.IsArtificial && !(h.HasInternals && h.InternalsOn) &&
            h.BreathingAtmosphere is { Mode:AtmosphereHelper.AtmosphereMode.World } cell &&
            cell.Grid.y*.1f-1f<f.SeaLevel && OceanExposure.MethaneFlood(cell))
            return AtmosphereHelper.MatterState.Gas;
        return native;
    }

    // Insert at the individual sampling sites. Patching Atmosphere itself
    // would change every pipe, room and canister sharing the same method.
    // The HUD's normal smoothing and Miller's own interpolation patch remain
    // untouched. Both the null-atmosphere and valid paths join after the read.
    private static void Insert(List<CodeInstruction> code, int index, string callback, bool receiver)
    {
        var call = new CodeInstruction(OpCodes.Call, AccessTools.DeclaredMethod(typeof(OceanPressure), callback));
        var first = receiver ? new CodeInstruction(OpCodes.Ldarg_0) : call;
        first.labels.AddRange(code[index].labels);
        code[index].labels.Clear();
        code.Insert(index, call);
        if (receiver) code.Insert(index, first);
    }

    [HarmonyTranspiler, HarmonyPatch(typeof(PlayerStateWindow), "Update", new Type[] { })]
    private static IEnumerable<CodeInstruction> Hud(IEnumerable<CodeInstruction> instructions)
    {
        var code = new List<CodeInstruction>(instructions);
        var read = AccessTools.PropertyGetter(typeof(Atmosphere), nameof(Atmosphere.PressureGassesAndLiquids));
        var world = AccessTools.PropertyGetter(typeof(DynamicThing), nameof(DynamicThing.WorldAtmosphere));
        var breath = AccessTools.PropertyGetter(typeof(Entity), nameof(Entity.BreathingAtmosphere));
        for (int i = code.Count - 2; i > 0; i--)
        {
            if (!code[i].Calls(read)) continue;
            if (code[i - 1].Calls(world)) Insert(code, i + 1, nameof(Outside), true);
            else if (code[i - 1].Calls(breath)) Insert(code, i + 1, nameof(Inside), true);
        }
        return code;
    }

    [HarmonyTranspiler, HarmonyPatch(typeof(StatusUpdates), nameof(StatusUpdates.RefreshAtmosphereValues), new Type[] { })]
    private static IEnumerable<CodeInstruction> Alerts(IEnumerable<CodeInstruction> instructions)
    {
        var code = new List<CodeInstruction>(instructions);
        var read = AccessTools.PropertyGetter(typeof(Atmosphere), nameof(Atmosphere.PressureGassesAndLiquids));
        int i = code.FindIndex(ins => ins.Calls(read));
        if (i >= 0 && i + 1 < code.Count) Insert(code, i + 1, nameof(Status), false);
        return code;
    }

    [HarmonyTranspiler, HarmonyPatch(typeof(Human), "UpdateBreathingState", new Type[] { })]
    private static IEnumerable<CodeInstruction> Breathing(IEnumerable<CodeInstruction> instructions)
    {
        var code = new List<CodeInstruction>(instructions);
        var read = AccessTools.PropertyGetter(typeof(Atmosphere), nameof(Atmosphere.PressureGassesAndLiquids));
        for (int i = code.Count - 2; i >= 0; i--)
            if (code[i].Calls(read)) Insert(code, i + 1, nameof(BreathingPressure), true);
        return code;
    }

    [HarmonyTranspiler, HarmonyPatch(typeof(Entity), "LifeBreathe", new Type[] { })]
    private static IEnumerable<CodeInstruction> LungExchange(IEnumerable<CodeInstruction> instructions)
    {
        var code = new List<CodeInstruction>(instructions);
        var mix = AccessTools.DeclaredMethod(typeof(AtmosphereHelper), nameof(AtmosphereHelper.Mix),
            new[] { typeof(Atmosphere), typeof(Atmosphere), typeof(AtmosphereHelper.MatterState) });
        for (int i = code.Count - 1; i >= 0; i--)
            if (code[i].Calls(mix)) Insert(code, i, nameof(Exchange), true);
        return code;
    }
}
