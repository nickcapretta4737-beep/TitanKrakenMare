using System;
using Assets.Scripts;
using TerrainSystem;
using UnityEngine;

namespace KrakenMare;

internal static class SeafloorOre
{
    // VeinCluster indexes by clamped octree position. The seed queue walks
    // bottom up, so Y=-32 can otherwise take the Y=0 slot for the whole game.
    // The terrain mesh and the drill both stop below Y=2.
    private const int Lowest = 2;

    internal static bool BeforeSeed(Vector3Int origin)
    {
        if (origin.y < 0) return false;
        if (origin.y > 32) return true;
        if (origin.x < -2048 || origin.x >= 2048 || origin.z < -2048 || origin.z >= 2048) return false;
        int sea = 20 + Titan.Rise;
        if (origin.y >= sea) return true;
        if (VoxelTerrain.ReadOnlyOctree == null || VoxelTerrain.Octree == null) return false;
        if (VeinCluster.GetCluster(origin, out var cluster) && cluster.Status != VeinClusterStatus.Partial)
            return true;

        // Silt has the Dirt flag, so even a partly empty block of ocean floor
        // gets the native buried pool. Most open water has only 4-6 m of
        // mineable rock in the bottom 32 m. Sample the floor directly, then
        // let the stock random box pass run unchanged (including on land).
        Abyss.Seed(origin);
        MinablesGenerationData shore = null, shelf = null;
        foreach (var pool in WorldSetting.Current.Data.MinablesData)
        {
            if (pool.Id == "KrakenMareShoreDeposits") shore = pool;
            if (pool.Id == "KrakenMareShelfDeposits") shelf = pool;
        }
        int seed = unchecked(WorldManager.Seed ^ origin.x * 73856093 ^ origin.z * 19349663);
        int start = (seed ^ (seed >> 12)) & 3;
        for (int i = 0; i < 3; i++)
        {
            bool buried = i == 2;
            var pool = buried ? shelf : shore;
            if (pool == null || pool.OreDensity <= 0 || pool.TotalWeight <= 0) continue;
            int quadrant = (start + i) & 3;
            int x = origin.x + 3 + (quadrant & 1) * 16;
            int z = origin.z + 3 + (quadrant >> 1) * 16;
            // Most requested tiles are dry. Do not allocate random streams
            // or probe the octree there.
            if (!SeaBasin.Source(x + 5, z + 5) && !SeaBasin.Source(x, z) &&
                !SeaBasin.Source(x + 9, z + 9)) continue;
            // Independent rolls keep the other roots stable after part of
            // this tile has been mined and restored from a save.
            var random = new System.Random(unchecked(seed + i * 7919));
            int depth = buried ? random.Next(2, 5) : 0;
            if (!Locate(x, z, sea, depth, random, out var root) || (root.y & ~31) != origin.y ||
                AsteroidOres.HasRoot(root)) continue;
            var data = MinablesGenerationData.GetRandomVeinType(pool, random);
            Place(data, root, sea, depth, random);
        }
        return true;
    }

    // Only consult the unedited height field when choosing a vein. Mining
    // must never relocate an outcrop to a different patch on the next load.
    private static int Top(int x, int z, int sea)
    {
        if (!SeaBasin.Source(x, z)) return -1;
        int lo = Lowest - 1, hi = sea;
        while (hi - lo > 1)
        {
            int mid = (lo + hi) / 2;
            if (VoxelTerrain.GetReadonlyDensityWorldSpace(new Vector3Int(x, mid, z)) >= 128) lo = mid;
            else hi = mid;
        }
        return lo;
    }

    private static bool Locate(int x, int z, int sea, int depth, System.Random random, out Vector3Int root)
    {
        root = default;
        int best = 256;
        for (int i = 0; i < 8; i++)
        {
            int a = x + random.Next(10), b = z + random.Next(10);
            int y = Top(a, b, sea) - depth;
            if (y < Lowest) continue;
            var p = new Vector3Int(a, y, b);
            int density = VoxelTerrain.GetReadonlyDensityWorldSpace(p);
            if (density >= best) continue;
            // A solid sample close to the isosurface leaves a visible crown.
            root = p;
            best = density;
            if (depth > 0 || density <= 141) break;
        }
        return best < 256;
    }

    private static void Place(VeinGenerationData data, Vector3Int root, int sea, int depth, System.Random random)
    {
        // Follow the slope of the silt. Taper the ends and vary the bend,
        // width and thickness of each seam.
        bool alongX = random.Next(2) == 0;
        int radius = random.Next(2, 4), bend = random.Next(-1, 2);
        Span<Minable> nodes = stackalloc Minable[24];
        int count = 0;
        for (int i = -radius; i <= radius; i++)
        for (int j = -1; j <= 1; j++)
        {
            if (j != 0 && (Math.Abs(i) == radius || random.Next(3) == 0)) continue;
            int across = j + (Math.Abs(i) >= 2 ? bend : 0);
            int dx = alongX ? i : across, dz = alongX ? across : i;
            int y = Top(root.x + dx, root.z + dz, sea) - depth;
            if (y < Lowest || Math.Abs(y - root.y) > 1) continue;
            nodes[count++] = new Minable((byte)(127 + dx), (byte)(127 + y - root.y), (byte)(127 + dz), 0, true);
            if (j == 0 && y > Lowest && (i == 0 || random.Next(4) > 0))
                nodes[count++] = new Minable((byte)(127 + dx), (byte)(126 + y - root.y), (byte)(127 + dz), 0, true);
        }
        // Filters run after generation, so encountering a saved node never
        // changes the shape or random seed of the remaining ore.
        for (int i = count - 1; i >= 0; i--)
            if (AsteroidOres.SavedNode(nodes[i].WorldPositionInt(root))) nodes[i] = nodes[--count];
        // Vein.Register creates a partial cluster. The native pass sees these
        // roots, avoids duplicates and runs its normal overlap resolution.
        if (count > 0) Vein.Register(AsteroidOres.CreateVein(data, root, nodes.Slice(0, count).ToArray()));
    }

    // Called before native registration on the seed and generation workers.
    // Never rewrite saved data. Apply the same bounds to vanilla branches
    // newly unlocked by the Y=0 fix as to our hand-placed deposits.
    internal static void Protect(Vein __0)
    {
        if (__0.IsModified || __0.ClusterPosition.y > 32 || !Titan.IsWorld(WorldManager.CurrentWorldId)) return;
        int sea = 20 + Titan.Rise;
        var nodes = AsteroidOres.Nodes(__0);
        for (int i = 0; i < nodes.Length; i++)
        {
            if (!nodes[i].IsActive) continue;
            var p = nodes[i].WorldPositionInt(__0.VeinWorldPosition);
            bool offMap = p.x < -2048 || p.x >= 2048 || p.z < -2048 || p.z >= 2048;
            bool bottom = p.y < 32 || p.y < sea && SeaBasin.Source(p.x, p.z);
            if (p.y < Lowest || offMap || bottom && !Intact(p))
                nodes[i] = Minable.Mined(nodes[i]);
        }
    }

    private static bool Intact(Vector3Int p)
    {
        var live = VoxelTerrain.Octree;
        if (live == null || VoxelTerrain.ReadOnlyOctree == null) return false;
        // Native subdivision briefly publishes incomplete children. If a
        // concurrent dig is changing the sample, leave the excavated area alone.
        try
        {
            var info = live.Get(p + VoxelConstants.OriginOffsetInt, out var node, out var local);
            return node != null && node.IsLeaf &&
                (!node.IsModified || info.Density == VoxelTerrain.GetReadonlyDensityWorldSpace(p));
        }
        catch (NullReferenceException) { return false; }
    }
}
