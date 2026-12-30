using System;
using Assets.Scripts;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Pipes;
using UnityEngine;

namespace KrakenMare;

internal static partial class SentryKit
{
    internal const string Head = "Arc sentry traverse";
    internal const string Barrels = "Arc sentry elevation";
    internal static readonly Vector3 Pivot = new(0, -.313218f, 0);
    internal static readonly Vector3 Muzzle = new(.965288f, -.236547f, .100155f);
    // A forward trunnion keeps the lower barrels clear of the footplate at
    // full depression. Pivot and cell bounds stay put on existing mounts.
    internal static readonly Vector3 Hinge = new(.54f, -.313218f, 0);
    internal const float Depression=60f, Elevation=85f;

    // The yaw bearing is centred on the cell. Only the barrels elevate,
    // about a separate horizontal axis at the front of the rotating body.
    // Use this same transform for server raycasts and the client mesh.
    private static Vector3 Pose(Transform root, Vector3 hit, out Quaternion yaw, out Quaternion elevation)
    {
        var delta = root.InverseTransformPoint(hit) - Pivot;
        // Aim along the bore that emits the shot. Its side and height offsets
        // are most visible when tracking a close target below a raised deck.
        float radius2 = delta.x * delta.x + delta.z * delta.z;
        float lateral = Mathf.Sqrt(Mathf.Max(0f, radius2 - Muzzle.z * Muzzle.z));
        float turn = Mathf.Atan2(-delta.z, delta.x);
        turn += Mathf.Atan2(Muzzle.z, Mathf.Max(Hinge.x, lateral));
        yaw = Quaternion.AngleAxis(turn * Mathf.Rad2Deg, Vector3.up);
        float reach = lateral - Hinge.x, offset = Muzzle.y - Hinge.y;
        float along = Mathf.Sqrt(Mathf.Max(.0001f, reach * reach + delta.y * delta.y - offset * offset));
        float pitch = (Mathf.Atan2(delta.y, Mathf.Max(.01f, reach)) - Mathf.Atan2(offset, along)) * Mathf.Rad2Deg;
        elevation = Quaternion.AngleAxis(Mathf.Clamp(pitch, -Depression, Elevation), Vector3.forward);
        return root.TransformPoint(yaw * (Hinge + elevation * (Muzzle - Hinge)));
    }

    internal static Vector3 Aim(Device turret, Vector3 hit) => Pose(turret.ThingTransform, hit, out _, out _);

    // Allocate a view only when this completed turret first gets a lock.
    // It belongs to the ready stage, not the pedestal, hologram or wreck.
    private static SentryKitTracking Tracker(Device turret)
    {
        var visual = turret.CurrentBuildState?.Visualizer;
        if (!visual) return null;
        if (!visual.TryGetComponent<SentryKitTracking>(out var view))
        {
            var head = visual.transform.Find(Head);
            if (!head) return null; // The fallback model has no hinge.
            var barrels = head.Find(Barrels);
            if (!barrels) return null;
            view = visual.gameObject.AddComponent<SentryKitTracking>();
            view.Bearing = head;
            view.Tubes = barrels;
        }
        view.Owner = turret;
        view.enabled = true;
        return view;
    }

    // A host may acquire a new target while the capacitors are recharging.
    internal static void Follow(Device turret)
    {
        if (!turret || GameManager.IsBatchMode || Application.isBatchMode) return;
        try { Tracker(turret); }
        catch (Exception error) { AlienDirector.Warn(error); }
    }

    private static void Orient(SentryKitTracking view, Quaternion yaw, Quaternion elevation)
    {
        view.Bearing.localRotation = yaw;
        view.Tubes.localRotation = elevation;
        view.Tubes.localPosition = Hinge - elevation * Hinge;
    }

    internal static void Slew(SentryKitTracking view, Vector3 hit, float dt)
    {
        Pose(view.Owner.ThingTransform, hit, out var yaw, out var elevation);
        // Ease through the discrete hunter samples. Bound the angular travel
        // on a target change and keep the barrel origin on its real hinge.
        float blend = 1f - Mathf.Exp(-24f * dt);
        Quaternion Step(Quaternion from, Quaternion to, float speed) =>
            Quaternion.RotateTowards(from, Quaternion.Slerp(from, to, blend), speed * dt);
        Orient(view, Step(view.Bearing.localRotation, yaw, 540f),
            Step(view.Tubes.localRotation, elevation, 270f));
    }

    // The arc has a fixed origin. Match it immediately on both host and client.
    internal static void Track(long turretId, Vector3 muzzle, Vector3 hit)
    {
        if (turretId <= 0 || !Thing.TryFind<Device>(turretId, out var turret) || !turret ||
            turret.PrefabName is not (StructureName or GuardName) || turret.IsBeingDestroyed || turret.IsCursor ||
            !turret.IsStructureCompleted || turret.IsBroken || !Titan.IsWorld(WorldManager.CurrentWorldId)) return;

        var expected = Pose(turret.ThingTransform, hit, out var yaw, out var elevation);
        if (!((muzzle - expected).sqrMagnitude < .01f)) return;
        try
        {
            var view = Tracker(turret);
            if (!view) return;
            Orient(view, yaw, elevation);
            view.Fired(hit);
        }
        catch (Exception error) { AlienDirector.Warn(error); }
    }
}
