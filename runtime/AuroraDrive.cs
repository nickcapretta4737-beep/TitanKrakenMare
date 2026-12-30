using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using Assets.Scripts.Networking;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Clothing;
using Assets.Scripts.Objects.Entities;
using Assets.Scripts.Objects.Items;
using HarmonyLib;
using UnityEngine;

namespace KrakenMare;

[HarmonyPatch]
internal static class AuroraDrive
{
    internal const string Id = "ItemKrakenAuroraJetpack";

    internal static int Speed(int mode) => mode switch { 1 => 18, 2 => 22, 3 => 25, _ => 14 };
    internal static int BurnPercent(int mode) => mode switch { 1 => 112, 2 => 129, 3 => 150, _ => 100 };
    internal static int Mode(Jetpack pack) => ModeForOutput(pack.OutputSetting);

    // The hard pack starts at .50. Its native fuel check and atmospheric
    // tick both multiply the same per-emission amount by OutputSetting.
    internal static float Output(int mode) => BurnPercent(mode) / 200f;

    // Midpoints between .50, .56, .645 and .75. The native +/- .1 buttons
    // fall in the next bucket in either direction, including .50 + .1.
    internal static int ModeForOutput(float output)
    {
        if (float.IsNaN(output) || float.IsInfinity(output)) return 0;
        return output < .53f ? 0 : output < .6025f ? 1 : output < .6975f ? 2 : 3;
    }

    internal static void Configure(Jetpack pack)
    {
        if (pack.PrefabName != Id) return;
        pack.JetPackPower = 14f;
        pack.JetPackSpeed = Speed(0);
        pack.OutputSetting = Output(0);
    }

    // Human.MaxMovementSpeed reads the direct backpack slot. A SuitBase
    // can instead house a jetpack in its own slot and still return 20 m/s.
    [HarmonyPostfix, HarmonyPatch(typeof(Human), nameof(Human.MaxMovementSpeed), MethodType.Getter)]
    private static void NestedPack(Human __instance, ref float __result)
    {
        if (__result == 20f && __instance.Suit is SuitBase suit &&
            suit.BackSlot?.Get() is Jetpack pack && pack.PrefabName == Id && pack.Activate == 1)
            __result = pack.JetPackSpeed;
    }

    // This property is also used by save loading, joining and live updates.
    // Keep the built-in change flag, authority, height limits and gas removal.
    [HarmonyPrefix, HarmonyPatch(typeof(Jetpack), nameof(Jetpack.OutputSetting), MethodType.Setter)]
    private static void SelectMode(Jetpack __instance, ref float __0)
    {
        if (__instance.PrefabName != Id) return;
        int mode = ModeForOutput(__0);
        __0 = Output(mode);
        __instance.JetPackSpeed = Speed(mode);
    }

    [HarmonyPrefix, HarmonyPatch(typeof(Jetpack), nameof(Jetpack.InteractWith))]
    private static bool Limit(Jetpack __instance, Interactable __0, ref Thing.DelayedActionInstance __result)
    {
        if (__instance.PrefabName != Id) return true;
        bool up = __0.Action == InteractableType.Button1;
        if (!(up && Mode(__instance) == 3 || __0.Action == InteractableType.Button2 && Mode(__instance) == 0))
            return true;
        __result = new Thing.DelayedActionInstance { ActionMessage = __0.ContextualName }
            .Fail(up ? "Maximum speed is 25 m/s." : "Minimum speed is 14 m/s.");
        return false;
    }

    private static readonly string[] Raise = { "Up to 18 m/s", "Up to 22 m/s", "Up to 25 m/s", "Max 25 m/s" };
    private static readonly string[] Lower = { "Min 14 m/s", "Down to 14 m/s", "Down to 18 m/s", "Down to 22 m/s" };

    [HarmonyPostfix, HarmonyPatch(typeof(Jetpack), nameof(Jetpack.GetContextualName))]
    private static void Label(Jetpack __instance, Interactable __0, ref string __result)
    {
        if (__instance.PrefabName != Id) return;
        if (__0.Action == InteractableType.Button1) __result = Raise[Mode(__instance)];
        if (__0.Action == InteractableType.Button2) __result = Lower[Mode(__instance)];
    }

    // Vanilla discards the speed update on observers. Retain the server's
    // setting on clients even when the pack is put down or changes hands.
    // Leave the original float on the stack for normal owner processing.
    [HarmonyTranspiler, HarmonyPatch(typeof(Jetpack), nameof(Jetpack.ProcessUpdate))]
    internal static IEnumerable<CodeInstruction> SyncObservers(IEnumerable<CodeInstruction> instructions)
    {
        var code = new List<CodeInstruction>(instructions);
        var read = typeof(RocketBinaryReader).GetMethod(nameof(RocketBinaryReader.ReadSingle), Type.EmptyTypes);
        var calls = code.FindAll(op => read != null && op.Calls(read));
        if (calls.Count != 1)
        {
            Debug.LogWarning("Titan could not identify the jetpack output update. Using native owner sync.");
            return code;
        }
        int position = code.IndexOf(calls[0]) + 1;
        code.Insert(position, new CodeInstruction(OpCodes.Ldarg_0));
        code.Insert(position + 1, new CodeInstruction(OpCodes.Call,
            typeof(AuroraDrive).GetMethod(nameof(Receive), BindingFlags.NonPublic | BindingFlags.Static)));
        return code;
    }

    private static float Receive(float value, Jetpack pack)
    {
        if (pack.PrefabName == Id && NetworkManager.IsClient) pack.OutputSetting = value;
        return value;
    }
}
