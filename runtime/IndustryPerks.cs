using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using Assets.Scripts.Networking;
using Assets.Scripts.Objects.Electrical;
using Assets.Scripts.Objects.Items;
using HarmonyLib;
using Reagents;

namespace KrakenMare;

[HarmonyPatch]
internal static class IndustryPerks
{
    // All recipe previews and WaitThenMake pass through this overload. The
    // printer saves the returned value for the duration of the job and uses
    // it for both the resource check and the one authoritative subtraction.
    // Neither the shared recipe table nor the recycler is ever rewritten.
    [HarmonyPostfix, HarmonyPatch(typeof(SimpleFabricatorBase), nameof(SimpleFabricatorBase.GetRecipe), typeof(int))]
    internal static void Printer(SimpleFabricatorBase __instance, ref Recipe __result)
    {
        if (__instance is not (Autolathe or ElectronicsPrinter or SecurityPrinter or
            ToolManufactory or HydraulicPipeBender or OrganicsPrinter) ||
            __instance.ReferenceId <= 0 || __instance.IsCursor || __instance.IsBeingDestroyed) return;

        // Research.Level is world-gated and replicated for client previews.
        int speed = Research.Level(6), materials = Research.Level(8), energy = Research.Level(12);
        if ((speed | materials | energy) == 0 || __result.IsNaN() || __result.CountTypes == 0) return;

        // Recipe multiplication scales ingredient doubles only. Even fractional
        // recipes pay at least 90% before native tier modifiers, without rounding.
        if (materials is 1 or 2) __result *= materials == 1 ? .95d : .90d;
        if (speed is 1 or 2 && __result.Time > 0f)
            __result.Time /= speed == 1 ? 1.20f : 1.40f;
        if (energy is 1 or 2 && __result.Energy > 0f)
            __result.Energy *= energy == 1 ? .85f : .70f;
    }

    // Scale only the positive stage increment after light, water, temperature
    // and fertiliser have been evaluated. Scaling the tick argument instead
    // would also accelerate age and the plant's recorded time under stress.
    [HarmonyTranspiler, HarmonyPatch(typeof(Plant), nameof(Plant.OnLifeTick), typeof(float))]
    internal static IEnumerable<CodeInstruction> StageProgress(IEnumerable<CodeInstruction> instructions)
    {
        var code = new List<CodeInstruction>(instructions);
        var stage = typeof(Plant).GetField("_stageTime", BindingFlags.NonPublic | BindingFlags.Instance);
        int at = -1;
        for (int i = 1; i + 1 < code.Count; i++)
        {
            if (code[i-1].opcode != OpCodes.Mul || code[i].opcode != OpCodes.Add ||
                code[i+1].opcode != OpCodes.Stfld || stage == null || !stage.Equals(code[i+1].operand)) continue;
            if (at >= 0) { at = -1; break; }
            at = i;
        }
        if (at < 0)
        {
            UnityEngine.Debug.LogWarning("Titan could not identify plant stage progress. Retaining normal growth.");
            return code;
        }
        code.Insert(at, new CodeInstruction(OpCodes.Ldarg_0));
        code.Insert(at+1, new CodeInstruction(OpCodes.Call,
            typeof(IndustryPerks).GetMethod(nameof(Growth), BindingFlags.NonPublic | BindingFlags.Static)));
        return code;
    }

    internal static float Growth(float increment, Plant plant)
    {
        if (!(increment > 0f) || NetworkManager.IsClient || !plant.IsPlanted || plant.IsDead) return increment;
        return Research.Level(10) switch { 1 => increment * 1.15f, 2 => increment * 1.30f, _ => increment };
    }
}
