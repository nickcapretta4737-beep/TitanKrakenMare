using System;
using HarmonyLib;
using TerrainSystem;
using Trading;

namespace KrakenMare;

// Titan's dry rock has the Crust material all the way to bedrock. The
// native surface condition alone would treat even buried blocks as beach.
[HarmonyPatch(typeof(WorldSetting), nameof(WorldSetting.Initialize), new Type[] { })]
internal static class TitanOreLayers
{
    [HarmonyPostfix]
    private static void SetLayers(WorldSetting __instance)
    {
        if (!Titan.IsWorld(__instance.Id)) return;
        foreach (var pool in __instance.Data.MinablesData)
        {
            if (pool.Id is not ("KrakenMareShoreDeposits" or "KrakenMareShelfDeposits")) continue;
            for (int i = 0; i < pool.Conditions.Count; i++)
            {
                // Only replace the two simple XML predicates. Leave other mods'
                // custom conditions alone, including any nested conditions.
                if (pool.Conditions[i] is SurfaceCondition condition &&
                    condition.GetType() == typeof(SurfaceCondition) &&
                    condition.Conditions.Count == 0 && condition.ConditionCollections.Count == 0)
                    pool.Conditions[i] = new Layer { Value = condition.Value, Hidden = condition.Hidden };
            }
        }
    }

    private sealed class Layer : SurfaceCondition
    {
        public override bool Evaluate<T>(T target)
        {
            if (target is not VeinCluster cluster || cluster.WorldPosition.y >= 512 ||
                VoxelTerrain.ReadOnlyOctree == null) return base.Evaluate(target);

            // A parent density of 255 requires every child to be solid.
            // Use the original terrain so excavations cannot change the pool.
            var origin = VoxelTerrain.WorldToOctreeSpace(cluster.WorldPosition);
            var node = VoxelTerrain.ReadOnlyOctree.Get(origin, VoxelTerrain.GetDepth(32));
            bool surface = node.Density < byte.MaxValue && (node.NodeType & VoxelNodeType.Crust) != 0;
            return surface == Value;
        }
    }
}
