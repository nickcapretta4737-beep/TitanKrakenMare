using System;
using Assets.Scripts;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Networking;
using HarmonyLib;
using TerrainSystem;
using TerrainSystem.Lods;
using UnityEngine;

namespace KrakenMare;

// The native network message carries only a position and a density. Its normal
// mining handler leaves an empty voxel's material at None and reports a removal.
// Use the shipped terrain tile to recover the material for an exact restoration.
[HarmonyPatch]
internal static class WindSoilClient
{
    private static bool warned;
    private static bool confirmed;

    internal static void Reset() => warned = confirmed = false;

    private static bool RemoteWorld => NetworkManager.IsClient && !NetworkManager.IsServer &&
        Titan.IsWorld(WorldManager.CurrentWorldId);

    // The join snapshot also omits material, even on previously restored soil.
    // The terrain tiles are ready here but rooms are not. Repair only the local
    // material before meshing, without sending edits or changing any densities.
    [HarmonyPostfix, HarmonyPatch(typeof(VoxelTerrain), nameof(VoxelTerrain.DeSerializeOnJoin))]
    private static void RestoreJoinedMaterials()
    {
        if (!RemoteWorld)
            return;
        try
        {
            var tree = VoxelTerrain.Octree;
            var original = VoxelTerrain.ReadOnlyOctree;
            if (tree?.Root == null || original == null)
                return;
            int restored = 0;
            Visit(tree.Root, Vector3Int.zero, 1 << tree.MaxDepth);
            if (restored > 0)
                Debug.Log($"Kraken Mare recovered soil material on {restored} terrain leaves at join.");

            void Visit(Node node, Vector3Int oct, int size)
            {
                if (node == null || !node.IsModified || oct.y >= WindInfill.SurveyTop)
                    return;
                if (node.Children is { } children)
                {
                    int half = size / 2;
                    for (int i = 0; i < 8; i++)
                        Visit(children[i], oct + new Vector3Int((i & 1) * half,
                            ((i >> 1) & 1) * half, (i >> 2) * half), half);
                    return;
                }
                // A compressed solid cube can start below bedrock while its
                // upper samples form the floor of a visible excavation.
                if (node.Density == 0 || node.NodeType != VoxelNodeType.None ||
                    LodManager.IsAtOrUnderBedrock(VoxelTerrain.OctreeToWorldSpace(oct) + new Vector3Int(0, size - 1, 0)))
                    return;
                var natural = original.Get(oct, (sbyte)tree.MaxDepth);
                // Also recover partially mined edges. Raised terrain and air
                // are never assigned material from the buried surface.
                if (node.Density <= natural.Density && WindInfill.IsSoil(natural.NodeType))
                {
                    node.NodeType = natural.NodeType;
                    restored++;
                }
            }
        }
        catch (Exception error)
        {
            Debug.LogWarning($"Kraken Mare could not recover all soil materials at join. {error}");
        }
    }

    [HarmonyPrefix, HarmonyPatch(typeof(VoxelTerrain.VoxelChangeEvent), "Execute")]
    private static bool ApplyServerAddition(Vector3Int ____octTreePosition, byte ____density)
    {
        if (____density == 0 || !RemoteWorld || GridController.World == null ||
            GameManager.GameState is not (GameState.Running or GameState.Paused))
            return true;

        try
        {
            if (!TryRestore(____octTreePosition, ____density))
                return true;
            if (!confirmed)
            {
                confirmed = true;
                Debug.Log("Kraken Mare received a server soil restoration.");
            }
            return false;
        }
        catch (Exception error)
        {
            if (!warned)
            {
                warned = true;
                Debug.LogWarning($"Kraken Mare is using the native terrain update for this edit. {error}");
            }
            return true;
        }
    }

    internal static bool TryRestore(Vector3Int oct, byte target)
    {
        var tree = VoxelTerrain.Octree;
        var original = VoxelTerrain.ReadOnlyOctree;
        if (tree?.Root == null || original == null || target == 0 ||
            (uint)oct.x >= VoxelConstants.Size || (uint)oct.z >= VoxelConstants.Size ||
            oct.y < 0 || oct.y >= WindInfill.SurveyTop)
            return false;

        var live = tree.Get(oct, out Node leaf, tree.MaxDepth);
        if (leaf?.IsModified != true || live.Density >= target)
            return false;
        var natural = original.Get(oct, (sbyte)tree.MaxDepth);
        if (natural.Density != target || !WindInfill.IsSoil(natural.NodeType) ||
            (live.NodeType != VoxelNodeType.None && live.NodeType != natural.NodeType &&
                !WindInfill.LooseDirt(live.Density, live.NodeType, target)))
            return false;

        Vector3Int point = VoxelTerrain.OctreeToWorldSpace(oct);
        if (LodManager.IsAtOrUnderBedrock(point) || SeaBasin.Source(point.x, point.z) ||
            (Titan.Read(out var front) && point.y <= front.SeaLevel))
            return false;

        // A remote join supplies the world ID without a start condition. The
        // world-space setter reads StartConditionData.IdHash *after* editing,
        // which would replay the addition as a mining event on fallback.
        if (WorldSetting.Current?.StartConditionData == null)
        {
            var lods = LodManager.Instance;
            if (lods == null)
                return false;
            tree.SetDensity(oct, target, true, natural.NodeType);
            VoxelTerrain.UpdateCanAirPass(point);
            lods.DirtyLods(point, true);
            VoxelTerrain.ApplyVoxelWorldEffects(point, RoomChangeSource.VoxelAdd);
        }
        else
        {
            VoxelTerrain.SetDensityWorldSpace(point, target / 255f, RoomChangeSource.VoxelAdd, true, true, natural.NodeType);
        }
        var restored = VoxelTerrain.GetNodeInfoWorldSpace(point);
        return restored.Density == target && restored.NodeType == natural.NodeType;
    }
}
