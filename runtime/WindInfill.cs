using System;
using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Networking;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Entities;
using Assets.Scripts.Objects.Structures;
using Assets.Scripts.Util;
using HarmonyLib;
using Objects.Structures;
using TerrainSystem;
using TerrainSystem.Lods;
using UnityEngine;
using Stopwatch = System.Diagnostics.Stopwatch;

namespace KrakenMare;

// Adapted from Miller's TideSoilRefill. Only the host surveys altered leaves.
// Wind settles on exposed land, never through a roof or into sealed pockets.
[HarmonyPatch]
internal sealed class WindInfill
{
    private const int MaximumWritesPerTick = 16;
    private const int MaximumSamples = 262144;
    internal const int SurveyTop = 512; // Authored ground, well below orbital terrain.
    private const byte Surface = 127; // MarchingCubes treats equality as air.
    private const int GridStep = 20; // Grid3 uses decimetres.
    private static readonly long BudgetTicks = Math.Max(1, Stopwatch.Frequency / 1000);
    private static readonly Vector3Int[] Faces =
    {
        new(1, 0, 0), new(-1, 0, 0), new(0, 1, 0), new(0, -1, 0), new(0, 0, 1), new(0, 0, -1)
    };
    private enum Step { Scan, Wait, Added }
    private readonly struct Sample
    {
        internal readonly Vector3Int Point;
        internal readonly byte Before, Target;
        internal readonly VoxelNodeType Material;
        internal Sample(Vector3Int point, byte before, byte target, VoxelNodeType material)
        {
            Point = point; Before = before; Target = target; Material = material;
        }
    }
    // Use the same entry for the live air search and the player's route out.
    // -1 is enclosed, Faces.Length touches outside, otherwise point back along
    // the face from which the breadth-first search reached this sample.
    private readonly struct AirCell
    {
        internal readonly WorldGrid Grid;
        internal readonly int ExitFace;
        internal AirCell(WorldGrid grid, int exitFace = -1) { Grid = grid; ExitFace = exitFace; }
    }
    private sealed class Block
    {
        internal readonly WorldGrid Grid;
        internal readonly List<Sample> Samples = new(8);
        internal Block(WorldGrid grid) => Grid = grid;
    }

    private sealed class Dig
    {
        internal readonly List<Block> Blocks = new();
        private readonly Dictionary<WorldGrid, Block> index = new();
        internal readonly Dictionary<(int x, int z), int> PlayerColumns = new();
        internal readonly HashSet<Vector3Int> Escape = new();
        // A partially cut solid can still separate two voids in the same build cell.
        internal int AirCount;
        internal Dictionary<Vector3Int, AirCell> Air;
        internal bool Surveyed;
        private Vector3 min;
        private Vector3 max;
        private int lastPlayerTick = -1;

        internal void Include(Sample sample)
        {
            Vector3 point = (Vector3)sample.Point + VoxelConstants.TerrainMeshOffset;
            if (Blocks.Count == 0)
                min = max = point;
            var grid = new WorldGrid(point);
            if (!index.TryGetValue(grid, out Block block))
            {
                index.Add(grid, block = new Block(grid));
                Blocks.Add(block);
            }
            block.Samples.Add(sample);
            if (sample.Before <= Surface) AirCount++;
            ExpandBounds(point);
        }

        internal void ExpandBounds(Vector3 point)
        {
            min = Vector3.Min(min, point);
            max = Vector3.Max(max, point);
        }

        internal bool HasExit(Vector3Int point) => Air.TryGetValue(point, out var cell) && cell.ExitFace >= 0;

        internal void ReservePlayers(int tick)
        {
            if (lastPlayerTick == tick)
                return;
            lastPlayerTick = tick;
            PlayerColumns.Clear();
            Escape.Clear();
            const float clearance = 4.001f; // allow for round-off on the 4 m boundary
            foreach (Human human in Human.AllHumans)
            {
                if (!human)
                    continue;
                Vector3 p = human.CenterPosition;
                if (p.x < min.x - clearance || p.x > max.x + clearance ||
                    p.y < min.y - clearance || p.y > max.y + clearance ||
                    p.z < min.z - clearance || p.z > max.z + clearance)
                    continue;
                // Each parent is one step closer to the outside. A player's
                // center can land in either layer of a standing-height passage.
                // Preserve existing air above and below without treating a
                // clearance voxel as an already traversed route.
                Vector3Int step = Vector3Int.FloorToInt(p);
                while (Air.TryGetValue(step, out var cell) && cell.ExitFace >= 0)
                {
                    Escape.Add(step);
                    var above = new Vector3Int(step.x, step.y + 1, step.z);
                    var below = new Vector3Int(step.x, step.y - 1, step.z);
                    if (HasExit(above)) Escape.Add(above);
                    if (HasExit(below)) Escape.Add(below);
                    if (cell.ExitFace == Faces.Length) break;
                    step -= Faces[cell.ExitFace];
                }
                // Keep vertical clearance around offline players too.
                Grid3 lo = new WorldGrid(p + new Vector3(-clearance, -clearance, -clearance)).Value;
                Grid3 hi = new WorldGrid(p + new Vector3(clearance, clearance, clearance)).Value;
                for (int x = lo.x; x <= hi.x; x += GridStep)
                for (int y = lo.y; y <= hi.y; y += GridStep)
                for (int z = lo.z; z <= hi.z; z += GridStep)
                {
                    if (!index.TryGetValue(new WorldGrid(x, y, z), out Block block))
                        continue;
                    foreach (Sample sample in block.Samples)
                    {
                        Vector3 s = (Vector3)sample.Point + VoxelConstants.TerrainMeshOffset;
                        if (Math.Abs(s.x - p.x) <= clearance && Math.Abs(s.y - p.y) <= clearance &&
                            Math.Abs(s.z - p.z) <= clearance)
                        {
                            var column = (sample.Point.x, sample.Point.z);
                            if (!PlayerColumns.TryGetValue(column, out int low) || low > sample.Point.y)
                                PlayerColumns[column] = sample.Point.y;
                        }
                    }
                }
            }
        }
    }

    private static class Protection
    {
        // A doorway or panel can be mounted on either side of a 2 m cell.
        internal static bool HasPanel(GridController world, WorldGrid grid)
        {
            var center = grid.Value;
            foreach (var d in Faces)
            {
                var next = new Grid3(center.x + d.x * GridStep, center.y + d.y * GridStep, center.z + d.z * GridStep);
                if (world.GetFaceStructures(center.Middle(next)).Count != 0) return true;
            }
            return false;
        }

        // A neighbouring frame only protects a cut reaching its surface.
        internal static bool ClearAt(GridController world, HashSet<WorldGrid> devices, WorldGrid grid, Vector3Int p)
        {
            if (HasPanel(world, grid)) return false;
            foreach (var d in Faces)
            {
                var next = new WorldGrid((Vector3)(p + d) + VoxelConstants.TerrainMeshOffset);
                if (!grid.Equals(next) && Occupied(world, devices, next)) return false;
            }
            return true;
        }

        internal static bool Occupied(GridController world, HashSet<WorldGrid> devices, WorldGrid grid) =>
            devices.Contains(grid) || world.GetCell(grid)?.AllStructures.Count > 0 || Cell.IsInCrewModule(grid, out _);
    }

    private static volatile WindInfill active;
    [ThreadStatic] private static bool depositing;
    private readonly GridController world;
    private readonly VoxelOctree terrain;
    private readonly int storm;
    private readonly HashSet<Vector3Int> dirtyChunks = new();
    private readonly HashSet<Vector3Int> recentCuts = new();
    private readonly Collider[] nearby = new Collider[64];
    private IEnumerator<Step> work;
    private double lastUpdate, revisit;
    private double credit;
    private Front weather;
    private int tick;
    private bool retry;
    private volatile bool cancelled;

    private WindInfill(Front f)
    {
        storm = f.StormSeed;
        world = GridController.World;
        terrain = VoxelTerrain.Octree;
        lastUpdate = f.Seconds;
    }

    internal static void Reset()
    {
        var old = active;
        active = null;
        old?.work?.Dispose();
        WindSoilClient.Reset();
    }

    // Drill callbacks can arrive on another thread. Only collect edit keys
    // here. A freshly worked sample must wait for the next coherent survey.
    [HarmonyPostfix, HarmonyPatch(typeof(VoxelTerrain), nameof(VoxelTerrain.SetDensityWorldSpace),
        typeof(Vector3), typeof(float), typeof(RoomChangeSource), typeof(bool), typeof(bool), typeof(VoxelNodeType))]
    private static void Edited(Vector3 __0, RoomChangeSource __2)
    {
        var model = active;
        if (model == null || depositing || model.cancelled || __0.y >= SurveyTop ||
            __2 is not (RoomChangeSource.VoxelRemove or RoomChangeSource.VoxelAdd)) return;
        lock (model.recentCuts)
        {
            if (model.recentCuts.Count >= MaximumSamples) model.cancelled = true;
            else model.recentCuts.Add(Vector3Int.FloorToInt(__0));
        }
    }

    internal static void Tick(Front f)
    {
        if (!GameManager.RunSimulation || NetworkManager.IsClient || !Titan.Read(out _) ||
            !(f.InfillRate > 0d) || GridController.World?.RoomController == null ||
            VoxelTerrain.Octree?.Root == null || VoxelTerrain.ReadOnlyOctree == null ||
            WorldSetting.Current?.StartConditionData == null)
        {
            if (active != null) Reset();
            return;
        }
        if (GameManager.GameState != GameState.Running || WorldManager.IsGamePaused ||
            !double.IsFinite(f.Seconds)) return;
        var model = active;
        if (model == null || model.storm != f.StormSeed || model.terrain != VoxelTerrain.Octree ||
            model.world != GridController.World || f.Seconds < model.lastUpdate - .6d)
        {
            Reset();
            active = model = new WindInfill(f);
        }
        if (model.cancelled) return;
        try { model.Advance(f); }
        catch (Exception error)
        {
            // Fail closed on an incomplete survey. Never reset terrain, retry
            // an uncertain write or cancel unrelated weather effects.
            model.cancelled = true;
            model.work?.Dispose();
            model.work = null;
            Debug.LogWarning("Kraken Mare paused terrain infill for this windstorm. " + error);
        }
    }

    private void Advance(Front f)
    {
        double elapsed = Math.Clamp(f.Seconds - lastUpdate, 0d, .25d);
        lastUpdate = f.Seconds;
        weather = f;
        if (work == null)
        {
            if (f.Seconds < revisit) return;
            lock (recentCuts)
            {
                if (revisit > 0 && !retry && recentCuts.Count == 0) return;
                recentCuts.Clear();
            }
            retry = false;
            work = Refill((storm & 1) == 0 ? 1 : -1);
        }
        // Dose whole native samples instead of painting intermediate density
        // values. Clients can recognise the exact authored material and density.
        // Never bank time while the world is paused or a survey is running.
        double rate = f.InfillRate;
        credit = Math.Min(credit + elapsed * rate, Math.Max(1d, rate * .25d));
        tick++;
        long started = Stopwatch.GetTimestamp();
        long budget = GameManager.IsBatchMode ? BudgetTicks * 4 : BudgetTicks;
        int scanLimit = GameManager.IsBatchMode ? 4096 : 1024;
        int writes = 0;
        dirtyChunks.Clear();
        for (int step = 0; step < scanLimit && !cancelled; step++)
        {
            if (!work.MoveNext())
            {
                work.Dispose();
                work = null;
                revisit = f.Seconds + f.InfillRevisit;
                credit = 0;
                return;
            }
            if (work.Current == Step.Wait) return;
            if (work.Current == Step.Added && ++writes >= MaximumWritesPerTick) return;
            if (Stopwatch.GetTimestamp() - started >= budget) return;
        }
    }

    private IEnumerator<Step> Refill(int direction)
    {
        var tree = terrain;
        var original = VoxelTerrain.ReadOnlyOctree;
        const int surveyTop = SurveyTop;
        // The coordinate already lives in the dictionary key. Keep just the
        // material and densities in the value while this index is growing.
        var unvisited = new Dictionary<Vector3Int, (byte Before, byte Target, VoxelNodeType Material)>();
        var order = new List<Vector3Int>();
        var pending = new Stack<(Node Node, Vector3Int Origin, int Size)>();
        pending.Push((tree.Root, Vector3Int.zero, 1 << tree.MaxDepth));
        int count = 0;
        while (pending.Count > 0)
        {
            yield return Step.Scan;
            var (node, origin, size) = pending.Pop();
            if (node == null || !node.IsModified || origin.y >= surveyTop)
                continue;
            if (node.Children is { } children)
            {
                int half = size / 2;
                for (int i = 0; i < 8; i++)
                    if (children[i]?.IsModified == true)
                        pending.Push((children[i], origin + new Vector3Int((i & 1) * half,
                            ((i >> 1) & 1) * half, (i >> 2) * half), half));
                continue;
            }
            byte before = node.Density;
            if (before == byte.MaxValue)
                continue;

            // Native saves combine uniform edited cubes into a single leaf.
            for (int y = 0; y < size && origin.y + y < surveyTop; y++)
            for (int z = 0; z < size; z++)
            for (int x = 0; x < size; x++)
            {
                yield return Step.Scan;
                var oct = origin + new Vector3Int(x, y, z);
                var natural = original.Get(oct, (sbyte)tree.MaxDepth);
                if (natural.Density <= before || !IsSoil(natural.NodeType))
                    continue;
                Vector3Int point = VoxelTerrain.OctreeToWorldSpace(oct);
                if (LodManager.IsAtOrUnderBedrock(point))
                    continue;
                // Never decide that an incomplete scan represents an isolated hole.
                if (++count > MaximumSamples)
                    throw new InvalidOperationException("Too many missing terrain samples to check connected digs safely.");
                order.Add(point);
                unvisited.Add(point, (before, natural.Density, natural.NodeType));
            }
        }

        // Group adjoining edits for scheduling. TraceOutside checks air paths
        // and seals separately within each dig. Schedule strips across all
        // digs so a long trench cannot hold up nearby holes.
        var strips = new SortedDictionary<int, List<(Dig Dig, Block Block)>>();
        var search = new Queue<Sample>();
        bool Enqueue(Vector3Int point)
        {
            if (!unvisited.Remove(point, out var soil)) return false;
            search.Enqueue(new Sample(point, soil.Before, soil.Target, soil.Material));
            return true;
        }
        foreach (Vector3Int point in order)
        {
            // The flood can consume the entire remaining list in a single dig.
            if (unvisited.Count == 0) break;
            yield return Step.Scan;
            if (!Enqueue(point))
                continue;
            var dig = new Dig();
            while (search.Count > 0)
            {
                yield return Step.Scan;
                Sample sample = search.Dequeue();
                dig.Include(sample);
                foreach (Vector3Int offset in Faces)
                    Enqueue(sample.Point + offset);
            }
            foreach (Block block in dig.Blocks)
            {
                int x = block.Grid.Value.x * direction;
                if (!strips.TryGetValue(x, out var strip))
                    strips.Add(x, strip = new());
                strip.Add((dig, block));
                block.Samples.Sort((a, b) => a.Point.y.CompareTo(b.Point.y));
                yield return Step.Scan;
            }
        }
        order = null;
        unvisited = null;
        foreach (var strip in strips.Values)
        {
            strip.Sort((a, b) => a.Block.Grid.Value.y.CompareTo(b.Block.Grid.Value.y));
            yield return Step.Scan;
        }

        var smallDevices = new HashSet<WorldGrid>();
        var nextDevices = new HashSet<WorldGrid>();
        var deviceKeys = world.SmallGridCells.Keys.GetEnumerator();
        int previousCount = -1;
        int validatedTick = -1;

        // A cable can move between two batches with no net change in cell count.
        // The native Dictionary invalidates its enumerators on insertion. Probe a
        // copy once per busy tick to avoid rescanning a whole base every frame.
        bool DevicesUnchanged()
        {
            if (previousCount != world.SmallGridCells.Count)
                return false;
            if (validatedTick == tick)
                return true;
            var probe = deviceKeys;
            try
            {
                probe.MoveNext();
                validatedTick = tick;
                return true;
            }
            catch (InvalidOperationException)
            {
                previousCount = -1;
                return false;
            }
        }

        IEnumerable<Step> RefreshDevices()
        {
            // Yield through long construction lists even if a tool edits the grid.
            for (;;)
            {
                nextDevices.Clear();
                deviceKeys = world.SmallGridCells.Keys.GetEnumerator();
                var keys = deviceKeys;
                previousCount = world.SmallGridCells.Count;
                validatedTick = tick;
                // Only a yield can let a construction tick intervene. The
                // enumerator still checks its own version on every move.
                while ((validatedTick == tick || DevicesUnchanged()) && keys.MoveNext())
                {
                    var grid = new WorldGrid(keys.Current);
                    nextDevices.Add(grid);
                    yield return Step.Scan;
                }
                if (!DevicesUnchanged())
                    continue;
                (smallDevices, nextDevices) = (nextDevices, smallDevices);
                yield break;
            }
        }

        if (count == 0) yield break;
        bool CurrentWorld() => world == GridController.World && tree == VoxelTerrain.Octree &&
            original == VoxelTerrain.ReadOnlyOctree && world.RoomController != null &&
            GameManager.RunSimulation && !NetworkManager.IsClient && !cancelled;

        // Include sleeping objects with disabled colliders in the initial map.
        // This is a single snapshot per survey. Moving objects get a live
        // overlap check immediately before each write.
        var equipment = new HashSet<WorldGrid>();
        foreach (var item in OcclusionManager.AllDynamicThings.ToList())
        {
            yield return Step.Scan;
            if (!item || item is Human || item.IsBeingDestroyed || item.IsCursor ||
                item.ParentSlot != null || item.GridController != world) continue;
            Vector3 center = item.CenterPosition;
            float radius = Mathf.Max(.25f, item.Bounds.size.magnitude * .5f) + 1f;
            if (center.y - radius > surveyTop) continue;
            if (!float.IsFinite(radius) || radius > 64f)
                throw new InvalidOperationException("Unknown loose equipment bounds.");
            var lo = new WorldGrid(center - Vector3.one * radius).Value;
            var hi = new WorldGrid(center + Vector3.one * radius).Value;
            for (int x = lo.x; x <= hi.x; x += GridStep)
            for (int y = lo.y; y <= hi.y; y += GridStep)
            for (int z = lo.z; z <= hi.z; z += GridStep)
            {
                equipment.Add(new WorldGrid(x, y, z));
                if (equipment.Count > MaximumSamples)
                    throw new InvalidOperationException("Too many occupied cells to check safely.");
                if (radius > 6f) yield return Step.Scan;
            }
        }
        foreach (Step step in RefreshDevices()) yield return step;
        foreach (var strip in strips.Values)
        {
            // Each two-metre strip is ordered from the lowest cut upwards.
            for (int i = 0; i < strip.Count; i++)
            {
                var (dig, block) = strip[i];
                strip[i] = default;
                yield return Step.Scan;
                if (!CurrentWorld()) yield break;
                if (!dig.Surveyed)
                {
                    foreach (Step step in TraceOutside(world, dig))
                    {
                        yield return step;
                        if (!CurrentWorld()) yield break;
                    }
                    dig.Surveyed = true;
                }
                foreach (Sample sample in block.Samples)
                {
                    yield return Step.Scan;
                    while (credit < 1d) yield return Step.Wait;
                    if (!CurrentWorld()) yield break;
                    while (!DevicesUnchanged())
                    {
                        foreach (Step step in RefreshDevices()) yield return step;
                        if (!CurrentWorld()) yield break;
                    }
                    if (!CurrentWorld()) yield break;
                    var p = sample.Point;
                    if (p.y <= weather.SeaLevel || SeaBasin.Source(p.x, p.z)) continue;
                    // Preserve the complete dig for air and escape checks.
                    // Only deposit on the part currently under strong wind.
                    if (!weather.CanRestoreAt(p.x, p.z))
                    {
                        retry |= weather.WindMayArrive(p.x, p.z);
                        continue;
                    }
                    if (sample.Before <= Surface && !dig.HasExit(p)) continue;
                    if (IsRoom(world, block.Grid) || Protection.Occupied(world, smallDevices, block.Grid) ||
                        !Protection.ClearAt(world, smallDevices, block.Grid, p)) continue;
                    dig.ReservePlayers(tick);
                    if (dig.Escape.Contains(p) ||
                        (dig.PlayerColumns.TryGetValue((p.x, p.z), out int low) && p.y >= low) ||
                        equipment.Contains(block.Grid))
                    {
                        retry = true;
                        continue;
                    }
                    lock (recentCuts) if (recentCuts.Contains(p)) continue;
                    if (!Exposed(p, block.Grid, smallDevices)) continue;
                    if (!ClearOfThings(p))
                    {
                        retry = true;
                        continue;
                    }
                    if (AddMissingSoil(sample))
                    {
                        credit -= 1d;
                        yield return Step.Added;
                    }
                }
            }
        }
    }

    private bool Exposed(Vector3Int p, WorldGrid grid, HashSet<WorldGrid> devices)
    {
        // Settle from the bottom, never span a missing floor. Prevent an open
        // tunnel or the underside of an overhang filling through intact rock.
        if (VoxelTerrain.GetNodeInfoWorldSpace(p - Vector3Int.up).Density <= Surface) return false;
        var column = p + VoxelConstants.OriginOffsetInt + Vector3Int.up;
        int depth = terrain.MaxDepth;
        while (column.y < SurveyTop)
        {
            var n = VoxelTerrain.Get(column.x, column.y, column.z, (sbyte)depth);
            int shift = depth - n.Depth;
            if (n.Depth < 0 || shift is < 0 or > 29 || n.Density > Surface) return false;
            int size = 1 << shift;
            column.y = (column.y & -size) + size;
        }
        // Structural roofs, decks, cables and pipes also intercept wind.
        for (var above = grid.Value + Grid3.Up; above.y < SurveyTop * 10; above += Grid3.Up)
        {
            var cell = new WorldGrid(above);
            if (IsRoom(world, cell) || Protection.Occupied(world, devices, cell)) return false;
        }
        return true;
    }

    private bool ClearOfThings(Vector3Int p)
    {
        var centre = (Vector3)p + VoxelConstants.TerrainMeshOffset;
        int n = Physics.OverlapBoxNonAlloc(centre, Vector3.one * 1.05f, nearby, Quaternion.identity,
            Physics.AllLayers, QueryTriggerInteraction.Collide);
        if (n == nearby.Length) return false;
        for (int i = 0; i < n; i++)
        {
            var part = nearby[i];
            if (part && (part.attachedRigidbody || Thing.Find(part) || part.GetComponentInParent<Thing>()))
                return false;
        }
        return true;
    }

    private static bool IsIntactSeal(Structure structure)
    {
        if (!structure || structure.IsBeingDestroyed || structure.CanAirPass)
            return false;
        if (structure.Indestructable || structure.DamageState is { Indestructable: true })
            return true;
        if (structure.IsBroken)
            return false;
        // Damage is recorded immediately even if the native build-state change is deferred.
        return !(structure.DamageState is { MaxDamage: > 0f } damage && damage.Total >= damage.MaxDamage);
    }

    private static bool IsRoom(GridController world, WorldGrid grid) =>
        RoomController.IsRoomValid(world.RoomController.GetRoom(grid)) || Cell.IsInCrewModule(grid, out _);

    private static bool ClosedCell(GridController world, WorldGrid grid)
    {
        if (IsRoom(world, grid)) return true;
        var cell = world.GetCell(grid);
        if (cell != null)
            foreach (var part in cell.AllStructures)
                if (part is Frame frame && !frame.IsCursor && IsIntactSeal(frame))
                    return true;
        return false;
    }

    private static bool IsBoundary(GridController world, WorldGrid from, WorldGrid to)
    {
        if (from.Equals(to)) return false;
        // Doorways count even while open, but only across the exact faces they
        // occupy. A side door cannot seal the rest of a shaft or a second exit.
        foreach (var part in world.GetFaceStructures(from.Value.Middle(to.Value)))
        {
            if (!part || part.IsCursor || part.IsBeingDestroyed || part.GridController != world) continue;
            if (part is Door door && door is not WindowShutter && door.PrefabName != "CompositeRollCover")
            {
                if (door.IsStructureCompleted && !door.IsBroken) return true;
            }
            else if (part is Door or Wall or Cladding && IsIntactSeal(part)) return true;
        }
        return false;
    }

    // The unmodified shores are height fields. Find actual contact with
    // exterior air at the original surface, including the side of a cliff.
    // Flood inward along matching one-metre air faces to preserve escape routes.
    private IEnumerable<Step> TraceOutside(GridController world, Dig dig)
    {
        // The initial survey already counted the candidate air. Allocate once
        // at first contact, including only samples still open in the live world.
        var air = dig.Air = new Dictionary<Vector3Int, AirCell>(dig.AirCount);
        if (dig.AirCount == 0) yield break;
        var outside = new Queue<Vector3Int>();
        var inspect = new Queue<Vector3Int>(dig.AirCount);
        foreach (Block block in dig.Blocks)
        {
            bool sealedCell = ClosedCell(world, block.Grid);
            foreach (Sample sample in block.Samples)
            {
                if (sample.Before > Surface) continue;
                if (sealedCell || VoxelTerrain.GetNodeInfoWorldSpace(sample.Point).Density > Surface) continue;
                air.Add(sample.Point, new AirCell(block.Grid));
                inspect.Enqueue(sample.Point);
            }
            yield return Step.Scan;
        }
        var tree = VoxelTerrain.Octree;
        int size = 1 << tree.MaxDepth;
        while (inspect.Count > 0)
        {
            Vector3Int p = inspect.Dequeue();
            WorldGrid from = air[p].Grid;
            foreach (Vector3Int offset in Faces)
            {
                Vector3Int q = p + offset;
                if (air.ContainsKey(q)) continue;
                Vector3Int oct = q + VoxelConstants.OriginOffsetInt;
                if ((uint)oct.x >= size || (uint)oct.y >= size || (uint)oct.z >= size) continue;
                if (VoxelTerrain.GetNodeInfoWorldSpace(q).Density > Surface) continue;
                Vector3 point = (Vector3)q + VoxelConstants.TerrainMeshOffset;
                var to = new WorldGrid(point);
                if (IsBoundary(world, from, to) || ClosedCell(world, to)) continue;
                if (VoxelTerrain.ReadOnlyOctree.Get(oct, (sbyte)tree.MaxDepth).Density <= Surface)
                {
                    air[p] = new AirCell(from, Faces.Length);
                    outside.Enqueue(p);
                    break;
                }
                // A player can already be inside a new branch beyond the old
                // bounds. Include it in the player search only, never the writes.
                if (air.Count >= MaximumSamples)
                    throw new InvalidOperationException("Too many connected edits to establish a safe path.");
                dig.ExpandBounds(point);
                air.Add(q, new AirCell(to));
                inspect.Enqueue(q);
            }
            yield return Step.Scan;
        }
        while (outside.Count > 0)
        {
            Vector3Int p = outside.Dequeue();
            WorldGrid from = air[p].Grid;
            for (int i = 0; i < Faces.Length; i++)
            {
                Vector3Int q = p + Faces[i];
                if (!air.TryGetValue(q, out var cell) || cell.ExitFace >= 0 ||
                    IsBoundary(world, from, cell.Grid)) continue;
                air[q] = new AirCell(cell.Grid, i);
                outside.Enqueue(q);
            }
            yield return Step.Scan;
        }
    }

    internal static bool IsSoil(VoxelNodeType type) =>
        type == (VoxelNodeType.Macro | VoxelNodeType.Dirt) ||
        type == (VoxelNodeType.Macro | VoxelNodeType.Crust) ||
        type == (VoxelNodeType.Macro | VoxelNodeType.Dirt | VoxelNodeType.Crust);

    // A trace left by a dirt brush below the mesh threshold is still air.
    // Only complete the fill inside originally solid ground, never on a slope.
    internal static bool LooseDirt(byte density, VoxelNodeType type, byte target) =>
        type == VoxelNodeType.Dirt && density <= Surface && target == byte.MaxValue;

    private bool AddMissingSoil(Sample sample)
    {
        // No terrain reset or vein operations. Check again on the simulation
        // thread in case someone added soil or dug here during the survey.
        var tree = VoxelTerrain.Octree;
        if (tree == null || tree != terrain || world != GridController.World || !IsSoil(sample.Material))
            return false;
        var live = tree.Get(sample.Point + VoxelConstants.OriginOffsetInt, out Node leaf, tree.MaxDepth);
        if (leaf?.IsModified != true || live.Density != sample.Before || live.Density >= sample.Target ||
            (live.Density != 0 && live.NodeType != sample.Material &&
                !LooseDirt(live.Density, live.NodeType, sample.Target)) ||
            CouldFlattenNeighbor(leaf, tree.MaxDepth, sample.Target))
            return false;
        // Skip every active mineral. Never recreate consumed veins or let a
        // low-density update look like an ore release on an unmodified client.
        if (Vein.GetVeinAtPosition(sample.Point) != null)
            return false;
        // The smallest native LOD is an aligned 8 m cube. Queue the same
        // mesh and all its neighbours once per simulation frame. Every edit
        // still goes through the native air, room and network path.
        var p = sample.Point;
        if (cancelled || !GameManager.RunSimulation || NetworkManager.IsClient ||
            !Titan.Read(out var front) || front.StormSeed != storm ||
            !front.CanRestoreAt(p.x, p.z) || p.y <= front.SeaLevel || SeaBasin.Source(p.x, p.z)) return false;
        bool dirty = dirtyChunks.Add(new Vector3Int(p.x >> 3, p.y >> 3, p.z >> 3));
        depositing = true;
        try
        {
            VoxelTerrain.SetDensityWorldSpace(p, sample.Target / 255f,
                RoomChangeSource.VoxelAdd, dirty, true, sample.Material);
        }
        finally { depositing = false; }
        var restored = VoxelTerrain.GetNodeInfoWorldSpace(sample.Point);
        return restored.Density == sample.Target && restored.NodeType == sample.Material;
    }

    private static bool CouldFlattenNeighbor(Node leaf, int depth, byte target)
    {
        // Native CollapseUp compares child averages. A subdivided neighbor can
        // have the same average as a partial fill but contain a raised corner.
        // A new split always has untouched siblings at the old density.
        if (leaf.Depth != depth)
            return target - leaf.Density <= 1;
        if (target == byte.MaxValue)
            return false;
        for (Node branch = leaf; branch.Parent != null; branch = branch.Parent)
        {
            bool mixed = false;
            foreach (Node other in branch.Parent.Children)
            {
                if (other == branch)
                    continue;
                if (other.Children != null || (!other.IsModified && other.Depth < depth))
                    mixed = true;
                else if (other.Density != target)
                    return false; // This parent cannot merge, so neither can its ancestors.
            }
            if (mixed)
                return true;
        }
        return false;
    }
}
