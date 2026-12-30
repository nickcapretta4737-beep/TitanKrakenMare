using System;
using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Networking;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Electrical;
using Assets.Scripts.Objects.Entities;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.Util;
using TerrainSystem;
using UnityEngine;
using Weather;

namespace KrakenMare;

// Independent of the terrain survey budget. Loose stacks can be exposed even
// in a region with no excavations, or on the roof of a protected building.
internal static class EquinoxWear
{
    private const int Period = LooseWear.Period, Batch = 48;
    private static readonly List<(DynamicThing Item, long Id)> targets = new();
    private static readonly HashSet<long> released = new();
    private static int cursor, seed;
    private static double lastAge = -1, next;
    private static bool finishing, warned, standaloneSnow;
    private static GridController world;

    internal static void Reset()
    {
        targets.Clear();
        released.Clear();
        cursor = 0;
        world = null;
        lastAge = -1;
        next = Period;
        finishing = warned = standaloneSnow = false;
    }

    internal static void Tick(Front f)
    {
        bool snow = f.Mode != 2 && f.Snow > 0f;
        // One loose-object scan for every front. CycloneDamage handles
        // people and buildings separately. Avoid double hits in native events.
        bool equinox = f.Mode == 2 && f.Kind == 10;
        if ((!snow && (f.Mode != 2 || !(f.Remaining > 0) || !(f.StormAge >= 0))) ||
            (!equinox && !f.InCyclone && !f.InCategoryFive && WeatherManager.IsWeatherEventRunning &&
                WeatherManager.CurrentWeatherEvent?.WeatherDamageMultiplier is { } native && (float)native > 0f) ||
            !GameManager.RunSimulation || NetworkManager.IsClient || !Titan.IsWorld(WorldManager.CurrentWorldId))
        {
            if (lastAge >= 0) Reset();
            return;
        }
        if (ThreadedManager.IsThread || WorldManager.IsGamePaused || GameManager.GameState != GameState.Running ||
            GridController.World?.RoomController == null || VoxelTerrain.Octree?.Root == null ||
            VoxelTerrain.ReadOnlyOctree == null) return;

        double age = snow ? f.Seconds : f.StormAge;
        if (lastAge < 0 || seed != f.StormSeed || age < lastAge || world != GridController.World || snow != standaloneSnow)
        {
            Reset();
            world = GridController.World;
            seed = f.StormSeed;
            standaloneSnow = snow;
            if (snow) next = age + Period;
        }
        lastAge = age;
        // The forecast switches to the next storm at the end. Start a new
        // sweep while this front is still active and revisit late drops.
        if (equinox && !finishing && f.Remaining <= Period)
        {
            finishing = true;
            targets.Clear();
            cursor = 0;
            next = lastAge;
        }
        if (targets.Count == 0 && lastAge >= next)
        {
            next = (Math.Floor(lastAge / Period) + 1) * Period;
            if (finishing)
            {
                // One pass per second, then once per new forecast sample
                // (10 Hz) in the last quarter-second, never per render frame.
                next = f.Remaining <= .25 ? lastAge + .05 :
                    Math.Min(Math.Floor(lastAge) + 1, lastAge + f.Remaining - .25);
            }
            // Deleting from the live registry during iteration can skip items.
            try
            {
                foreach (var item in OcclusionManager.AllDynamicThings.Active())
                    if (item && item.ParentSlot == null && item.ReferenceId > 0 && Candidate(item))
                        targets.Add((item, item.ReferenceId));
            }
            catch (Exception e) { Warn(e); }
        }
        if (targets.Count == 0) return;
        int batch = Batch;
        if (finishing)
            batch = Math.Max(batch, (int)Math.Ceiling((targets.Count - cursor) / Math.Max(1, (f.Remaining - .25) * 6)));
        int end = Math.Min(targets.Count, cursor + batch);
        while (cursor < end)
        {
            var (item, id) = targets[cursor++];
            try { Inspect(item, id, f); }
            catch (Exception e) { Warn(e); }
        }
        if (cursor == targets.Count)
        {
            targets.Clear();
            cursor = 0;
        }
    }

    // A lander and an ejected door are draggable, but neither is an Item.
    // Match the specific disposable types, never arbitrary player vehicles.
    internal static bool Candidate(DynamicThing item) =>
        item is Item or Container or PlayloadDeliveryContainer or PortableAtmospherics or
            DynamicGenerator or PortableGenerator or DynamicComposter or
            Lander { PrefabName: "LanderMkII" } or LanderCapsule { PrefabName: "LanderCapsuleSmall" } or
            LanderCapsuleDoor { PrefabName: "LanderCapsuleSmallDoor" };

    internal static bool Unsecured(DynamicThing item)
    {
        if (!Candidate(item) || item.ParentSlot != null || item.RootParentHuman || item.IsBeingDragged || item.Joint ||
            item.OnConveyor || item.RegisteredCollector != null || item.CurrentMachineInputTriggers?.Count > 0 ||
            item.IsForceKinematic || item is Organ or IPlayerVehicle or Plant { IsPlanted: true } ||
            MissionControl.Host?.Crate == item.ReferenceId || MissionControl.Host?.Capsule == item.ReferenceId ||
            released.Contains(item.ReferenceId)) return false;
        // The return flight reuses the spawn capsule. Slots 0 and 1 are the
        // door and seat. Remaining slots can hold food, water or waste.
        return item is not LanderCapsule pod || (pod.IsOpen && !pod.IsLocked && pod.LanderMode == LanderMode.AtRest &&
            pod.Slots is {Count: >= 2} && !pod.Slots[0].Get() && !pod.Slots[1].Get());
    }

    private static bool Live(DynamicThing item, long id) =>
        item && item.ReferenceId == id && Thing.TryFind(id, out DynamicThing live) && ReferenceEquals(item, live) &&
        item.GridController == world && !item.IsBeingDestroyed && !item.IsCursor && !item.Indestructable &&
        item.DamageState is { Indestructable: false, Defend: false, MaxDamage: > 0f } damage &&
        float.IsFinite(damage.MaxDamage) && Unsecured(item);

    private static void Inspect(DynamicThing item, long id, Front f)
    {
        // Recheck live identity, attachments and shelter at the instant of
        // damage. A player can rescue a stack between two batches.
        if (!Live(item,id)) return;
        Vector3 p = item.CenterPosition;
        if (!float.IsFinite(p.sqrMagnitude) || !WorldManager.HasGravityAtHeight(p.y)) return;
        float fraction = LooseWear.Fraction(f, p.x, p.z);
        if (!(fraction > 0f) || (standaloneSnow && !WeatherManager.CurrentEventAffects(p.y)) ||
            (p.y <= f.SeaLevel && Sea.Open(p)) || CycloneDamage.Covered(item, p)) return;
        Apply(item, fraction, finishing, f.InCategoryFive);
    }

    internal static void Apply(DynamicThing item, float fraction, bool finishing = false, bool categoryFive = false)
    {
        var damage = item.DamageState;
        float max = damage.MaxDamage, before = damage.Total;
        if (!(before >= 0 && before < max && fraction > 0f)) return;
        float rate = item is LanderCapsuleDoor ? 5f : item is Lander or LanderCapsule ? 2.5f : 1f;
        float amount = max * fraction * rate;
        if (categoryFive)
        {
            // Never enter the cleanup/rupture path, including for weakened
            // pressurized tanks, abandoned hulls and occupied cargo crates.
            amount = Math.Min(amount, max * LooseWear.CategoryFiveLimit - before);
            if (amount > 0f && before + amount < max)
                damage.Damage(ChangeDamageType.Increment, amount, DamageUpdateType.Brute);
            return;
        }
        if (finishing || before + amount >= max)
        {
            // Let the game handle a pressure vessel rupturing and releasing
            // its contents. Never discard the gas by deleting a full tank.
            if (item is GasCanister or DynamicGasCanister)
            {
                damage.Damage(ChangeDamageType.Increment, max, DamageUpdateType.Brute);
                return;
            }
            long id = item.ReferenceId;
            if (item.HasOccupiedSlot && item is Lander or LanderCapsule or Container or PlayloadDeliveryContainer)
                LanderSalvage.Unload(item, released);
            // Unloading can trigger callbacks. Require the same empty,
            // unclaimed shell now, before any new passenger can board.
            if (!Live(item,id)) return;
            if (!item.HasOccupiedSlot)
            {
                // Native Stackable breakage consumes just one unit. Retire
                // the entire exposed stack or abandoned shell on the host.
                OnServer.Destroy(item);
                return;
            }
            // Preserve installed components in loaded tools, and retry a
            // failed cargo release on a later sweep without erasing stock.
            amount = Math.Min(amount, max * .985f - before);
        }
        if (amount > 0 && before + amount < max)
            damage.Damage(ChangeDamageType.Increment, amount, DamageUpdateType.Brute);
    }

    private static void Warn(Exception e)
    {
        if (warned) return;
        warned = true;
        Debug.LogWarning("Kraken Mare skipped a loose-item storm damage check. " + e.Message);
    }
}
