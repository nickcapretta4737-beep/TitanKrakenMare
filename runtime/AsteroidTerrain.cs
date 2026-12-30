using System;
using Assets.Scripts;
using HarmonyLib;
using Objects.Rockets;
using TerrainSystem;
using TerrainSystem.Lods;
using UnityEngine;

namespace KrakenMare;

internal sealed class AsteroidTerrain : IDisposable
{
    private const int SurfaceLodCeiling = 1023;
    private const int MapExtent = 4096;
    private const int CellShift = 8; // The coarsest terrain mesh spans 256 metres.
    private const int CellsPerSide = MapExtent >> CellShift;
    private const int CellOffset = CellsPerSide / 2;
    private static readonly int[] FieldIndex = IndexFields();

    private readonly Harmony patches = new Harmony(Titan.Id + ".asteroidterrain");

    internal AsteroidTerrain()
    {
        try
        {
            patches.Patch(AccessTools.DeclaredMethod(typeof(LodManager), "OutOfBounds",
                    new[] { typeof(Vector3Int), typeof(int) }),
                postfix: new HarmonyMethod(typeof(AsteroidTerrain), nameof(AllowAsteroidLod)));
            var clear = AccessTools.DeclaredMethod(typeof(OrbitalLaunchMountPayload), "IsClearOfStructures",
                new[] { typeof(Vector3), typeof(Bounds) });
            if (clear?.ReturnType == typeof(bool))
                patches.Patch(clear, postfix: new HarmonyMethod(typeof(AsteroidTerrain), nameof(ClearApproach)));
            else Debug.LogWarning("Kraken Mare: no orbital payload clearance hook on this game version.");
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    // The stock mount search checks a 200-metre-wide column of loaded colliders.
    // Reject only an individual candidate, including when nearby rock is unloaded.
    private static void ClearApproach(Vector3 __0, Bounds __1, ref bool __result)
    {
        if (!__result || !Titan.IsWorld(WorldManager.CurrentWorldId)) return;
        var column = new Bounds(new Vector3(__0.x, __1.center.y, __0.z), new Vector3(200f, __1.size.y, 200f));
        foreach (var rock in AsteroidLayout.Fields)
            if (column.Intersects(rock)) { __result = false; return; }
    }

    // The generator guarantees one body at most per cell, including 32 m of
    // overlap for mesh sampling. Use the same lookup for culling and drawing.
    private static int[] IndexFields()
    {
        var index = new int[CellsPerSide * CellsPerSide];
        for (int i = 0; i < AsteroidLayout.Fields.Length; i++)
        {
            Bounds field = AsteroidLayout.Fields[i];
            int firstX = ((int)Math.Floor(field.min.x - 32) >> CellShift) + CellOffset;
            int lastX = ((int)Math.Floor(field.max.x + 32) >> CellShift) + CellOffset;
            int firstZ = ((int)Math.Floor(field.min.z - 32) >> CellShift) + CellOffset;
            int lastZ = ((int)Math.Floor(field.max.z + 32) >> CellShift) + CellOffset;
            for (int z = firstZ; z <= lastZ; z++)
                for (int x = firstX; x <= lastX; x++)
                    index[z * CellsPerSide + x] = i + 1;
        }
        return index;
    }

    internal static int FieldAt(Vector3Int chunk)
    {
        int x = (chunk.x >> CellShift) + CellOffset;
        int z = (chunk.z >> CellShift) + CellOffset;
        return (uint)x < CellsPerSide && (uint)z < CellsPerSide ? FieldIndex[z * CellsPerSide + x] - 1 : -1;
    }

    internal static bool TryGetField(Vector3Int chunk, out Bounds field)
    {
        if (chunk.y >= 2048) { field = default; return false; }
        int index = FieldAt(chunk);
        field = index < 0 ? default : AsteroidLayout.Fields[index];
        return index >= 0;
    }

    private static void AllowAsteroidLod(Vector3Int __0, int __1, ref bool __result)
    {
        if (!__result || __0.y <= SurfaceLodCeiling || __0.y >= 2048 || __1 <= 0 || __0.y + __1 < 1792 ||
            !IsTitanTerrain() ||
            (!GameManager.IsBatchMode && !AsteroidView.IsReady) ||
            __0.y >= VoxelConstants.Size || __0.x < -VoxelConstants.Offset || __0.x >= VoxelConstants.Offset ||
            __0.z < -VoxelConstants.Offset || __0.z >= VoxelConstants.Offset)
            return;

        // Render and collision LOD requests share this check. Let them reach only the upper
        // chunks touching authored rock, while leaving the rest of low orbit empty.
        if (!TryGetField(__0, out Bounds field)) return;
        Vector3 min = field.min;
        Vector3 max = field.max;
        if (__0.x <= max.x && __0.x + __1 >= min.x &&
            __0.y <= max.y && __0.y + __1 >= min.y &&
            __0.z <= max.z && __0.z + __1 >= min.z)
            __result = false;
    }

    private static bool IsTitanTerrain() => VoxelConstants.Size == MapExtent &&
        Titan.IsWorld(WorldSetting.Current?.Id);

    public void Dispose() => patches.UnpatchSelf();
}
