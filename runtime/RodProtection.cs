using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.Atmospherics;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Pipes;
using TerrainSystem;
using UnityEngine;

namespace KrakenMare;

internal sealed partial class Rod
{
    internal const float Radius = 25f;
    private static readonly List<Vector3> exposed = new();
    private static readonly RaycastHit[] coverHits = new RaycastHit[24];
    private static int lastFrame = -1;

    internal static bool Protected(Vector3 point) => TryCover(point, out _);

    // Called from the main thread. A strike checking many candidate targets
    // shares one exposure pass. Store points, never references to past worlds.
    internal static bool TryCover(Vector3 point, out Vector3 tip)
    {
        tip = default;
        if (!Titan.Read(out var front) || !WorldManager.HasGravityAtHeight(point.y)) return false;
        if (lastFrame != Time.frameCount)
        {
            exposed.Clear();
            var world = GridController.World;
            if (world?.RoomController == null) return false;
            foreach (Device device in Device.AllDevices.Active())
            {
                if (!device || device.PrefabName is not (StructureName or
                        "StructureMillerTideLightningRod" or "StructureLightningStormsRod") ||
                    device.GridController != world || device.IsCursor || device.IsBeingDestroyed ||
                    device.IsBroken || !device.IsStructureCompleted || device.ThingTransform.up.y < .99f)
                    continue;

                var head = Tip(device);
                if (head.y > front.SeaLevel && TipIsExposed(world, device, head)) exposed.Add(head);
            }
            lastFrame = Time.frameCount;
        }
        bool found = false;
        float nearest = Radius * Radius;
        foreach (var head in exposed)
        {
            Vector3 delta = head - point;
            float distance = delta.x * delta.x + delta.z * delta.z;
            if (!(distance <= nearest)) continue;
            found = true;
            nearest = distance;
            tip = head;
        }
        return found;
    }

    private static bool TipIsExposed(GridController world, Device rod, Vector3 tip)
    {
        if (!float.IsFinite(tip.sqrMagnitude) || !WorldManager.HasGravityAtHeight(tip.y)) return false;
        Vector3 air = tip + Vector3.up * .06f;
        var cell = new WorldGrid(air);
        if (RoomController.IsRoomValid(world.RoomController.GetRoom(cell)) || Cell.IsInCrewModule(cell, out _))
            return false;

        float skyDistance = Mathf.Max(24f, PlanetaryAtmosphereSimulation.SpaceHeight - air.y);
        var terrain = VoxelTerrain.Instance;
        if (terrain && VoxelTerrain.Octree != null && terrain.OctreeRaycast(air, Vector3.up, out Vector3? rock) &&
            (!rock.HasValue || rock.Value.y - air.y <= skyDistance)) return false;

        int count = Physics.RaycastNonAlloc(air, Vector3.up, coverHits, skyDistance,
            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        bool covered = count == coverHits.Length;
        for (int i = 0; i < count && !covered; ++i)
        {
            Collider c = coverHits[i].collider;
            covered = c && (c.gameObject.layer == (int)Layers.Terrain ||
                Thing.TryFind(c, out Thing owner) && owner && owner != rod && owner is Structure &&
                !owner.IsCursor && !owner.IsBeingDestroyed);
        }
        System.Array.Clear(coverHits, 0, count);
        return !covered;
    }
}
