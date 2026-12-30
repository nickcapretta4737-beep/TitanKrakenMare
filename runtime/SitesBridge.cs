using System;
using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Entities;
using TerrainSystem;
using UnityEngine;

namespace KrakenMare;

// Created only by Sites.NewWorld on the simulation host. The bridge has no
// repair loop. As soon as a bay is placed its parts belong to the world.
internal sealed class SitesBridge
{
    private const int PartsPerFrame = 36;
    private readonly Vector3 origin;
    private readonly List<SitesPlan.Part> plan;
    private readonly Dictionary<string,Structure> prefabs = new();
    private readonly HashSet<Structure> complete = new();
    private readonly List<Structure> batch = new(PartsPerFrame);
    private int next;

    private SitesBridge(Vector3 origin)
    {
        this.origin = origin;
        plan = SitesBridgePlan.Layout(Titan.Rise);
    }

    internal static SitesBridge Prepare(Vector3 origin)
    {
        try
        {
            var bridge = new SitesBridge(origin);
            var corridor = new Bounds(origin, Vector3.zero);
            // Sign.Awake reads the label camera even on some headless builds.
            if (!CursorManager.Instance || !CursorManager.Instance.TextCamera)
                bridge.plan.RemoveAll(p => p.Id == "StructureSign2x1");
            foreach (var part in bridge.plan)
            {
                if (!bridge.prefabs.ContainsKey(part.Id))
                {
                    var prefab = Prefab.Find<Structure>(part.Id);
                    if (!prefab) throw new InvalidOperationException("Missing prefab " + part.Id);
                    bridge.prefabs.Add(part.Id, prefab);
                }
                var position = origin + new Vector3(part.X,part.Y,part.Z);
                corridor.Encapsulate(position);
                // The piers and first two landing frames intentionally enter
                // the seabed or bank. Only the walking surface needs headroom.
                if (part.Y == -1 && part.Id == "StructureFrame" &&
                    VoxelTerrain.GetDensityWorldSpace(Vector3Int.RoundToInt(position) + Vector3Int.up * 3) >= 127f / 255f)
                    throw new InvalidOperationException("Terrain crosses the approach at " + position);
                if (!bridge.Free(position))
                    throw new InvalidOperationException("Occupied approach at " + position);
            }
            corridor.Expand(6f);
            foreach (Thing thing in OcclusionManager.AllThings.Active())
            {
                if (!thing || thing.IsCursor || thing.IsBeingDestroyed || thing is DynamicThing { ParentSlot: not null })
                    continue;
                if (corridor.Contains(thing.CenterPosition))
                    throw new InvalidOperationException("Object in the bridge corridor at " + thing.CenterPosition);
            }
            return bridge;
        }
        catch (Exception error)
        {
            Debug.LogWarning($"Kraken Mare left the Blackwater approach untouched. {error.Message}");
            return null;
        }
    }

    private bool Free(Vector3 position)
    {
        var world = GridController.World;
        var grid = new WorldGrid(position);
        // End rails from an adjacent inspection landing share a cell
        // with the next span, but occupy a different face in that cell.
        var cell = world.GetCell(grid);
        if (cell != null)
        {
            if (Cell.IsInCrewModule(cell, out _)) return false;
            foreach (var part in cell.AllStructures)
                if (part && !complete.Contains(part)) return false;
        }
        return !RoomController.IsRoomValid(world.RoomController.GetRoom(grid));
    }

    // Parts are ordered from the station to shore. A pier, its deck and
    // its guardrails stay in the same transaction, including end returns.
    private int BatchEnd()
    {
        int end = next;
        while (end < plan.Count)
        {
            int bayEnd = end + 1;
            while (bayEnd < plan.Count && Mathf.Abs(plan[bayEnd].Z - plan[end].Z) <= 1f) bayEnd++;
            if (end != next && bayEnd - next > PartsPerFrame) break;
            end = bayEnd;
        }
        return end;
    }

    internal bool Advance()
    {
        if (next >= plan.Count) return false;
        batch.Clear();
        try
        {
            int end = BatchEnd();
            var first = plan[next];
            var area = new Bounds(origin + new Vector3(first.X,first.Y,first.Z), Vector3.zero);
            for (int i = next; i < end; i++)
            {
                var part = plan[i];
                var pos = origin + new Vector3(part.X,part.Y,part.Z);
                area.Encapsulate(pos);
                if (!Free(pos))
                    throw new InvalidOperationException("The approach became occupied at " + pos);
            }
            area.Expand(4f);
            foreach (var human in Human.AllHumans)
                if (human && !human.IsBeingDestroyed && area.Contains(human.CenterPosition))
                    throw new InvalidOperationException("A player entered the approach.");

            for (int i = next; i < end; i++)
            {
                var part = plan[i];
                var placed = Sites.PlacePart(part, prefabs[part.Id], origin, batch);
                if (placed.IsBeingDestroyed) throw new InvalidOperationException("Grid rejected " + part.Id);
            }
            complete.UnionWith(batch);
            next = end;
            if (next < plan.Count) return true;
            Debug.Log($"Kraken Mare placed {next} Blackwater bridge parts.");
        }
        catch (Exception error)
        {
            // Never touch another site's parts or earlier, playable bays.
            for (int i = batch.Count - 1; i >= 0; i--)
                if (batch[i] && !batch[i].IsBeingDestroyed) OnServer.Destroy(batch[i]);
            Debug.LogWarning($"Kraken Mare stopped the Blackwater approach after {next} parts. {error}");
        }
        return false;
    }
}
