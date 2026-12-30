using System;
using System.Collections.Generic;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using Assets.Scripts;
using Assets.Scripts.Inventory;
using Assets.Scripts.Voxel;
using HarmonyLib;
using Objects.Items;
using TerrainSystem;
using UnityEngine;

namespace KrakenMare;

// Keep the native detector modes, sounds, display and IC logic.
internal sealed class VeinInstruments : IDisposable
{
    private readonly Harmony patches = new(Titan.Id + ".veinInstruments");
    private static AccessTools.FieldRef<Vein, Minable[]> nodes;

    internal VeinInstruments()
    {
        // AIMEE's logic output also runs on a headless server.
        try
        {
            nodes = AccessTools.FieldRefAccess<Vein, Minable[]>("_minables");
            patches.Patch(AccessTools.DeclaredMethod(typeof(VoxelTerrain), nameof(VoxelTerrain.GetNumberOfMinablesNearSurface),
                new[] { typeof(Vector3), typeof(float), typeof(int) }),
                prefix: new HarmonyMethod(typeof(VeinInstruments), nameof(CountInReach)) { priority = Priority.Last });
        }
        catch (Exception error) { Debug.LogWarning($"Kraken Mare kept the game's AIMEE count. {error.Message}"); }
        if (Application.isBatchMode || GameManager.IsBatchMode) return;
        Install(typeof(OreDetector), "UpdateSignalStrength", nameof(DetectorCalls));
        Install(typeof(InventoryManager), "NormalMode", nameof(MiningNameCall));
    }

    private void Install(Type owner, string method, string replacement)
    {
        // One changed instrument must not disable the other or ore generation.
        try
        {
            var target = AccessTools.DeclaredMethod(owner, method, Type.EmptyTypes)
                ?? throw new MissingMethodException(owner.FullName, method);
            patches.Patch(target, transpiler: new HarmonyMethod(typeof(VeinInstruments), replacement)
                { priority = Priority.Last });
        }
        catch (Exception error)
        {
            Debug.LogWarning($"Kraken Mare could not adapt {owner.Name}.{method}. {error.Message}");
        }
    }

    private static IEnumerable<CodeInstruction> DetectorCalls(IEnumerable<CodeInstruction> instructions)
    {
        var code = new List<CodeInstruction>(instructions);
        var nearest = AccessTools.DeclaredMethod(typeof(Vein), nameof(Vein.GetNearestVeinOfType),
            new[] { typeof(Vector3), typeof(float), typeof(MinableType) });
        var distance = AccessTools.DeclaredMethod(typeof(Vein), nameof(Vein.DistanceToNearestMinableInVein),
            new[] { typeof(Vector3), typeof(Vein) });
        int find = code.FindIndex(op => op.Calls(nearest));
        int read = code.FindIndex(op => op.Calls(distance));
        if (find < 0 || read <= find || code.FindLastIndex(op => op.Calls(nearest)) != find ||
            code.FindLastIndex(op => op.Calls(distance)) != read)
        {
            Debug.LogWarning("Kraken Mare left the modified ore detector queries unchanged.");
            return code;
        }
        // Pass the detector through so two active devices never share a reading.
        // Keep the existing instruction's labels on the first load.
        code[read].operand = AccessTools.DeclaredMethod(typeof(VeinInstruments), nameof(ActiveDistance));
        code[find].opcode = OpCodes.Ldarg_0;
        code[find].operand = null;
        code.Insert(find+1, new CodeInstruction(OpCodes.Call,
            AccessTools.DeclaredMethod(typeof(VeinInstruments), nameof(NearestActive))));
        return code;
    }

    private sealed class Reading
    {
        internal Vector3 Origin;
        internal MinableType Mode;
        internal float Range, Expires;
        internal Vein Target;
        internal int Node;
        internal OctTreeCluster Terrain;
    }

    private static readonly ConditionalWeakTable<OreDetector, Reading> Readings = new();
    [ThreadStatic] private static List<Vein> candidates;

    private static bool CountInReach(Vector3 __0, float __1, int __2, ref int __result)
    {
        if (!Titan.IsWorld(WorldManager.CurrentWorldId)) return true;
        // Match the robot's target search box and depth without reserving any
        // targets. A vein may extend far outside a bucket touched by the box.
        var min = Vector3Int.FloorToInt(__0 - Vector3.one * (__1 * .5f));
        var area = new BoundsInt(min, Vector3Int.one * ((int)__1 + 1));
        candidates ??= new List<Vein>(128);
        candidates.Clear();
        Vein.GetVeinsInBounds(area, ref candidates);
        int count = 0;
        foreach (var vein in candidates)
        {
            var ore = nodes(vein);
            for (int i = 0; i < ore.Length; i++)
                if (ore[i].IsActive && area.Contains(ore[i].WorldPositionInt(vein.VeinWorldPosition)) &&
                    vein.IsMinableNearSurface(i, __2)) count++;
        }
        candidates.Clear();
        __result = count;
        return false;
    }

    private static Vein NearestActive(Vector3 point, float range, MinableType mode, OreDetector detector)
    {
        if (!Titan.IsWorld(WorldManager.CurrentWorldId))
            return Vein.GetNearestVeinOfType(point, range, mode);
        if (!detector.OnOff || !detector.IsOperable || VoxelTerrain.ReadOnlyOctree == null ||
            !(range > 0f) || !float.IsFinite(range) || !float.IsFinite(point.sqrMagnitude)) return null;

        var sample = Readings.GetValue(detector, static _ => new Reading());
        float now = Time.unscaledTime;
        if (sample.Mode == mode && sample.Range == range && now < sample.Expires &&
            sample.Terrain == VoxelTerrain.ReadOnlyOctree && (sample.Origin-point).sqrMagnitude < .04f &&
            (sample.Target == null || sample.Target.GetActive(sample.Node))) return sample.Target;

        // The game's query takes a box width, but the detector specifies a
        // radius. Search every intersecting bucket, then apply the sphere
        // test to live ore nodes instead of the vein's generation root.
        Vector3 centre = point - VoxelConstants.TerrainMeshOffset;
        Vector3 extent = Vector3.one * range;
        Vector3Int lower = Vector3Int.FloorToInt(centre-extent);
        Vector3Int upper = Vector3Int.CeilToInt(centre+extent);
        candidates ??= new List<Vein>(128);
        candidates.Clear();
        Vein.GetVeinsInBounds(new BoundsInt(lower, upper-lower+Vector3Int.one), ref candidates);
        float best = range * range;
        Vein target = null;
        int node = -1;
        foreach (Vein vein in candidates)
        {
            if (vein.Type != mode) continue;
            int index = vein.GetClosestActiveIndex(centre);
            if (index < 0) continue;
            float squared = (vein.GetMinableWorldPosition(index)-point).sqrMagnitude;
            if (squared > best) continue;
            best = squared;
            target = vein;
            node = index;
        }
        candidates.Clear();
        sample.Origin = point;
        sample.Mode = mode;
        sample.Range = range;
        sample.Terrain = VoxelTerrain.ReadOnlyOctree;
        sample.Target = target;
        sample.Node = node;
        sample.Expires = now + .15f;
        return target;
    }

    private static float ActiveDistance(Vector3 point, Vein vein)
    {
        if (!Titan.IsWorld(WorldManager.CurrentWorldId))
            return Vein.DistanceToNearestMinableInVein(point, vein);
        // Keep the native pitch and LEDs responsive between bucket scans.
        int index = vein.GetClosestActiveIndex(point - VoxelConstants.TerrainMeshOffset);
        return index < 0 ? float.MaxValue : Vector3.Distance(point, vein.GetMinableWorldPosition(index));
    }

    private static IEnumerable<CodeInstruction> MiningNameCall(IEnumerable<CodeInstruction> instructions)
    {
        var code = new List<CodeInstruction>(instructions);
        var name = AccessTools.DeclaredMethod(typeof(Localization), nameof(Localization.GetName),
            new[] { typeof(MinableType) });
        int at = code.FindIndex(op => op.Calls(name));
        if (at < 0 || code.FindLastIndex(op => op.Calls(name)) != at)
        {
            Debug.LogWarning("Kraken Mare left the modified mining tooltip unchanged.");
            return code;
        }
        code[at].operand = AccessTools.DeclaredMethod(typeof(VeinInstruments), nameof(MiningName));
        return code;
    }

    private static string MiningName(MinableType type)
    {
        if (Titan.IsWorld(WorldManager.CurrentWorldId))
        {
            Vein vein = CursorManager.CursorTerrain.CursorVein;
            if (vein != null && vein.Type == type && vein.VeinWorldPosition.y >= 1500 &&
                AsteroidIce.TryLabel(vein.Data?.Id, out string label)) return label;
        }
        return Localization.GetName(type);
    }

    public void Dispose() => patches.UnpatchSelf();
}
