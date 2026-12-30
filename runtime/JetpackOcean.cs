using System.Collections.Generic;
using System.Reflection.Emit;
using Assets.Scripts.Objects.Items;
using HarmonyLib;
using UnityEngine;
using Jets = Assets.Scripts.Objects.Items.Jetpack.Emission;

namespace KrakenMare;

// Feed the native jetpack limiter one more local surface. Keep its terrain
// casts, overlap, room checks, max height and thrust falloff intact.
[HarmonyPatch(typeof(Jetpack), nameof(Jetpack.CalculateHeightEfficiency))]
internal static class JetpackOcean
{
    [HarmonyTranspiler]
    internal static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        var code = new List<CodeInstruction>(instructions);
        var lookup = AccessTools.DeclaredMethod(typeof(WorldSetting), nameof(WorldSetting.GetLavaHeight), new[] { typeof(Vector3) });
        var calls = code.FindAll(op => lookup != null && op.Calls(lookup));
        if (calls.Count != 1)
        {
            Debug.LogWarning("Titan could not identify the jetpack height probe. Using native flight limits.");
            return code;
        }
        // Preserve any labels or exception boundaries on the original call.
        calls[0].opcode = OpCodes.Call;
        calls[0].operand = AccessTools.DeclaredMethod(typeof(JetpackOcean), nameof(Surface));
        return code;
    }

    internal static float Surface(WorldSetting world, Vector3 position)
    {
        float native = world.GetLavaHeight(position);
        if (!Titan.IsWorld(world.Id) || !Titan.Read(out var front) || front.SeaLevel <= native)
            return native;
        if (position.y >= front.SeaLevel)
        {
            if (!Sea.SurfaceConnected(position.x, position.z, front.SeaLevel)) return native;
            position.y = front.SeaLevel - .02f;
        }
        // Below the surface, sample the wearer's own cell so a dry tunnel
        // under the seabed never gains an artificial flight floor.
        return Sea.Open(position) ? front.SeaLevel : native;
    }

    // Emissions point opposite the requested movement. Keep full resistance
    // to cross-drift and braking. Only the velocity used for drag changes.
    internal static Vector3 DragVelocity(Vector3 v, Vector3 forward, Vector3 right, Jets jets, float efficiency)
    {
        static int Axis(Jets firing, Jets positive, Jets negative) =>
            ((firing & positive) != 0 ? 1 : 0) - ((firing & negative) != 0 ? 1 : 0);

        // 60% less drag at travel speeds. Restore full entry resistance
        // progressively between 6 and 10 m/s, even with a jet held down.
        float relief = .60f * Mathf.Clamp01((100f - v.sqrMagnitude) / 64f);
        Vector3 course = forward * Axis(jets, Jets.Backward, Jets.Forward) +
                         right * Axis(jets, Jets.Left, Jets.Right);
        float length2 = course.x * course.x + course.z * course.z;
        float along = v.x * course.x + v.z * course.z;
        if (along > 0f && length2 > .0001f)
        {
            float correction = relief * along / length2;
            v.x -= correction * course.x;
            v.z -= correction * course.z;
        }
        if (v.y * Axis(jets, Jets.Down, Jets.Up) > 0f)
            v.y *= 1f - relief * Mathf.Clamp01(efficiency);
        return v;
    }
}
