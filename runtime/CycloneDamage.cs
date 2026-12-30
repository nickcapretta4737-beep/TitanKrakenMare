using System;
using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.Atmospherics;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Networking;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Clothing;
using Assets.Scripts.Objects.Electrical;
using Assets.Scripts.Objects.Entities;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.Objects.Pipes;
using Assets.Scripts.Objects.Structures;
using Objects;
using Objects.Electrical;
using Objects.Rockets;
using Objects.Structures;
using TerrainSystem;
using UnityEngine;

namespace KrakenMare;

// Only the host inflicts damage. Sample people separately so a fast pass
// through the funnel cannot disappear between two ten-second base surveys.
internal static class CycloneDamage
{
    private const int Period = 10, Batch = 48;
    private const int ImpactsPerSecond = 5;
    private const float ShelterDistance = 32f;
    private static readonly List<Thing> targets = new();
    private static readonly Dictionary<long, (int Step, float Fraction)> wear = new();
    private static readonly Dictionary<long, (double Last, float Height)> contacts = new();
    private static readonly LightningPlayerProtection cabins = new();
    private static readonly RaycastHit[] hits = new RaycastHit[32];
    private static readonly Vector3[] axes = { Vector3.right, Vector3.up, Vector3.forward };
    private static int step = -1, playerStep = -1, seed, cursor;
    private static bool warned;

    internal static void Reset()
    {
        targets.Clear();
        wear.Clear();
        contacts.Clear();
        cabins.Reset();
        step = playerStep = -1;
        cursor = 0;
        warned = false;
    }

    internal static void Tick(Front f)
    {
        bool severe = f.InCategoryFive;
        if ((!f.InCyclone && !severe) || !GameManager.RunSimulation || NetworkManager.IsClient ||
            !Titan.IsWorld(WorldManager.CurrentWorldId))
        {
            if (step >= 0) Reset();
            return;
        }
        if (WorldManager.IsGamePaused || GameManager.GameState != GameState.Running ||
            GridController.World?.RoomController == null || ThreadedManager.IsThread) return;

        int pulse = (int)(f.StormAge / Period);
        int impact = severe ? pulse : (int)(f.StormAge * ImpactsPerSecond);
        if (step < 0 || seed != f.StormSeed || impact < playerStep)
        {
            Reset();
            seed = f.StormSeed;
            step = pulse;
        }

        bool survey = pulse != step;
        step = pulse;
        if (impact != playerStep)
        {
            // Never replay missed hits after a load, pause or time skip.
            playerStep = impact;
            try
            {
                foreach (Human player in Human.AllHumans)
                    try { HitPlayer(player, f, survey); }
                    catch (Exception ex) { Warn(ex); }
            }
            catch (Exception ex) { Warn(ex); }
        }
        if (survey && (!severe || f.Wind > 12f))
        {
            try
            {
                // Loose gear has its own five-second sweep. Only enumerate
                // structures here and finish a pending pass before the next.
                if (targets.Count == 0)
                    foreach (var part in GridController.AllStructuresPool.Active())
                        if (part && (severe || Shell(part) || Equipment(part)))
                            targets.Add(part);
            }
            catch (Exception ex) { Warn(ex); }
        }
        // Whole-base passes include pipes, wiring and automation. Bound
        // the extra exposure checks instead of processing a base at once.
        int end = Math.Min(cursor + (severe ? Batch / 2 : Batch), targets.Count);
        while (cursor < end)
        {
            Thing item = targets[cursor++];
            try { Inspect(item, f); }
            catch (Exception ex) { Warn(ex); }
        }
        if (cursor == targets.Count && cursor > 0)
        {
            targets.Clear();
            cursor = 0;
        }
    }

    private static void Warn(Exception ex)
    {
        if (warned) return;
        warned = true;
        Debug.LogWarning($"Kraken Mare skipped a storm wear target. {ex.Message}");
    }

    private static bool Load(Front f, Vector3 p, float threshold, out Vector3 upstream, out float load)
    {
        upstream = default;
        load = 0f;
        if (!float.IsFinite(p.sqrMagnitude) || p.y <= f.SeaLevel || !WorldManager.HasGravityAtHeight(p.y))
            return false;
        var wind = f.WindAt(p.x, p.z);
        if (!(wind.Speed > threshold)) return false;
        upstream = new Vector3(-wind.X, 0f, -wind.Z);
        load = Mathf.Clamp01((wind.Speed * wind.Speed - threshold * threshold) / (400f - threshold * threshold));
        return load > 0f && float.IsFinite(upstream.sqrMagnitude);
    }

    private static void HitPlayer(Human player, Front f, bool survey)
    {
        if (!player || player.ReferenceId <= 0 || player.IsDead || player.State != EntityState.Alive || player.IsSleeping ||
            player.IsBeingDestroyed || player.ParentSlot != null || player.GridController != GridController.World ||
            (!player.IsLocalPlayer && player.OrganBrain?.IsOnline != true) || player.Invulnerability > 0f ||
            player.DamageState is not { Defend: false, Indestructable: false, MaxDamage: > 0f } health ||
            !float.IsFinite(health.MaxDamage)) return;
        Vector3 p = player.CenterPosition;
        float power = f.FunnelAt(p.x, p.y, p.z, out _);
        bool caught = power >= .5f;
        if ((!caught && !survey) || !Load(f, p, caught ? 7f : 15f, out var upstream, out float load) ||
            Sheltered(player, p, upstream)) return;
        var worn = player.SuitSlot?.Get<ISuit>();
        var suit = worn?.AsThing;
        bool vulnerableSuit = suit && !worn.Indestructable && CanWear(suit);
        if (!caught)
        {
            if (vulnerableSuit) AddWear(suit, .008f * load, .08f, .15f);
            return;
        }

        // One heavy impact on entry, followed by fast debris hits. The
        // densest debris stays low while the player is flung above it.
        long id = player.ReferenceId;
        bool entry = !contacts.TryGetValue(id, out var last) || f.Seconds - last.Last > 1d;
        float height = entry ? p.y : last.Height;
        contacts[id] = (f.Seconds, height);
        float intensity = power * Mathf.Lerp(1f, .15f, Mathf.InverseLerp(35f, 85f, p.y - height));
        // Body damage is independent of suit availability, wear and breakage.
        health.Damage(ChangeDamageType.Increment, health.MaxDamage * (entry ? .10f : .04f) * intensity,
            DamageUpdateType.Brute);
        if (vulnerableSuit && suit && !suit.IsBeingDestroyed)
            suit.DamageState.Damage(ChangeDamageType.Increment,
                suit.DamageState.MaxDamage * (entry ? .18f : .07f) * intensity, DamageUpdateType.Brute);
    }

    private static void Inspect(Thing item, Front f)
    {
        if (!CanWear(item) || item.GridController != GridController.World) return;
        Vector3 p = item.CenterPosition;
        if (!Load(f, p, 12f, out var upstream, out float load)) return;
        bool shell = false;
        if (item is Structure part)
        {
            if (!part.IsStructureCompleted || part.CurrentBuildStateIndex < 0 ||
                part is IRocketInternals { RocketNetwork: not null } || Protected(part) ||
                (f.InCategoryFive && CategoryFiveProtection.Protected(part))) return;
            shell = Shell(part);
            if (shell)
            {
                if (Braced(part)) return;
                // A wall's pivot can snap inside the room it protects. Look on both sides.
                Vector3 normal = part is Frame ? upstream : part is Floor ? Vector3.up : part.ThingTransform.forward;
                Vector3 side = normal * (part is Frame ? 1.1f : .9f);
                if (Inside(p + side) && Inside(p - side)) return;
                if (part is Wall or Door)
                    load *= Mathf.Lerp(.45f, 1f, Mathf.Abs(Vector3.Dot(normal, upstream)));
            }
        }
        if (shell ? Blocked(item, p, upstream) : Sheltered(item, p, upstream)) return;
        if (f.InCategoryFive)
            AddWear(item, (shell ? .024f : .032f) * load, shell ? .35f : .45f, LooseWear.CategoryFiveLimit);
        else if (shell) AddWear(item, .012f * load, .12f, .40f);
        else AddWear(item, .020f * load, .20f, .50f);
    }

    private static bool CanWear(Thing item) => item && item.ReferenceId > 0 && !item.IsCursor &&
        !item.IsBeingDestroyed && !item.IsBroken && !item.Indestructable &&
        item.DamageState is { Indestructable: false, Defend: false, MaxDamage: > 0f } state &&
        float.IsFinite(state.MaxDamage);

    private static void AddWear(Thing item, float fraction, float stormCap, float totalCap)
    {
        long id = item.ReferenceId;
        if (wear.TryGetValue(id, out var used) && used.Step == step) return;
        var damage = item.DamageState;
        float before = damage.Total, max = damage.MaxDamage;
        if (!(before >= 0f && before < max * totalCap)) return;
        // Include existing wear on every damage channel. This ceiling survives
        // reloads and never heals pre-existing damage or reaches the break point.
        float amount = Math.Min(max * Math.Min(fraction, stormCap - used.Fraction), max * totalCap - before);
        if (!(amount > 0f && before + amount < max)) return;
        damage.Damage(ChangeDamageType.Increment, amount, DamageUpdateType.Brute);
        if (damage.Total > before)
            wear[id] = (step, used.Fraction + (damage.Total - before) / max);
    }

    private static bool Shell(Structure part) => part is Frame or Wall or Door or Cladding;

    // Miller's wave device families, excluding rocket equipment and unrelated
    // filtration variants. The cyclone never removes a device or empties a locker.
    private static bool Equipment(Structure part) => part is SolarPanel or WindTurbineGenerator or AreaPowerControl ||
        part is Transformer && part.PrefabName != "StructureRocketTransformerSmall" ||
        part.PrefabName is "StructureStorageLocker" or "StructureLockerSmall" or "StructureCornerLocker" or
            "StructureShortLocker" or "StructureShortCornerLocker" or "StructureOverheadShortCornerLocker" or
            "StructureOverheadShortLocker" or "StructureSuitStorageLocker" or "StructureLocker" or
            "StructureAirConditioner" or "StructureFiltration" or "StructureElectrolyzer" or
            "StructureCombustor" or "StructureNitrolyzer" or "StructureFermenter";

    private static bool Protected(Structure part)
    {
        string name = part.PrefabName;
        if (name is null or "StructureWeatherStation" or "StructureTidalWeatherStation" or "StructureNaniteMiningHub" or
            "StructureAirlock" or "StructureAirlockWide" or "StructureBlastDoor" or "StructureAirlockGate" or
            "StructureMediumHangerDoor" or "StructureLargeHangerDoor" or "StructureManualHatch" or
            "StructureManualFloorHatch" or "StructureCrewUmbilicalDoor" or "CompositeRollCover") return true;
        if (part is Door door && (door.IsOpen || door.CanAirPass)) return true;
        if (part is not (Wall or Frame or Door)) return false;

        bool concrete = name.StartsWith("StructureAAFConcrete", StringComparison.Ordinal);
        if (part is Frame && (concrete || LightningFrameProtection.BlocksSteelIgnition(part))) return true;
        if (name != "StructureFrameIron" && part.CurrentBuildState is { BlockAir: true } &&
            (concrete || !name.StartsWith("StructureAAF", StringComparison.Ordinal)) &&
            part.MaxPressureDelta.ToFloat() >= 1000f) return true;

        // AAF's lit, unlit and steel kits share the same shape numbers. Solid
        // infills and end caps also withstand waves, unlike the thin steel skins.
        int shape = Shape(name);
        if (SteelKit(name) && shape > 0)
        {
            if (part is Frame && shape is 8 or 15 or 16 or 18 or 19 or 21 or 31 or 34 or
                37 or 38 or 39 or 40 or 41 or 42 or 43 or 44 or 45 or 47 or 48 or 49 or 50 or 56 or 57) return true;
            if (shape == 54 || part is Frame && Thin(shape)) return false;
        }
        return part is not Door && part.RepairTools?.IsValid() != true;
    }

    private static bool SteelKit(string name) => name.StartsWith("StructureAAFSteel", StringComparison.Ordinal) ||
        name.StartsWith("StructureAAFLit", StringComparison.Ordinal) || name.StartsWith("StructureAAFUnlit", StringComparison.Ordinal);

    private static int Shape(string name)
    {
        if (!name.StartsWith("StructureAAF", StringComparison.Ordinal)) return 0;
        int a = name[name.Length - 2] - '0', b = name[name.Length - 1] - '0';
        return (uint)a <= 9 && (uint)b <= 9 ? 10 * a + b : 0;
    }

    private static bool Thin(int shape) => shape is 12 or 13 or 14 or 24 or 27 or 29 or 35 or 36 or 55 or
        58 or 61 or 65 or 66 or 67 or 68 or 71 or 72 or 73 or 74;

    private static bool Braced(Structure part)
    {
        if (part is Wall or Frame && Iron(part) && Anchored(part.CenterPosition)) return true;
        Transform pose = part.ThingTransform;
        if (part is Wall wall && part is not Floor && wall.BlockingGrids is { Length: > 0 } faces)
        {
            foreach (Grid3 face in faces)
            {
                Vector3 p = face.ToVector3();
                if (Brace(p + pose.forward) || Brace(p - pose.forward)) continue;
                if (!Padded(wall) || !Opposite(wall, face)) return false;
            }
            return true;
        }
        if (part is Cladding)
        {
            if (part.PlacementType is PlacementSnap.Face or PlacementSnap.FaceMount)
                return Brace(pose.position + pose.forward) || Brace(pose.position - pose.forward);
            if (part.GridBounds?._grids is not { Length: > 0 } cells) return Adjacent(pose.position);
            foreach (Grid3 cell in cells)
                if (Adjacent(pose.position + pose.rotation * cell.ToVector3())) return true;
        }
        if (part is not Frame) return false;
        int shape = Shape(part.PrefabName);
        if (shape is not (24 or 27 or 29 or 35 or 37 or 58 or 61 or 65 or 66 or 67 or 68 or 71 or 72 or 73 or 74)
            && !(SteelKit(part.PrefabName) && Thin(shape))) return false;
        foreach (Vector3 axis in axes)
        {
            float offset = Vector3.Dot(axis, part.Bounds.center), radius = Vector3.Dot(axis, part.Bounds.extents);
            Vector3 delta = pose.rotation * axis * 2f;
            if (offset + radius >= .999f && Brace(pose.position + delta) ||
                offset - radius <= -.999f && Brace(pose.position - delta)) return true;
        }
        return false;
    }

    private static bool Iron(Structure part)
    {
        string name = part.PrefabName;
        if (name.StartsWith("StructureAAF", StringComparison.Ordinal))
            return name.StartsWith("StructureAAFIron", StringComparison.Ordinal);
        return name is "StructureFrameIron" or "StructureWallIron" or "StructureWallIron02" or
            "StructureWallIron03" or "StructureWallIron04" or "StructureCompositeWindowIron" ||
            part.RepairTools?.ToolEntry2?.PrefabName == "ItemIronSheets";
    }

    // Match Miller's iron anchoring rule. A whole rock face or roof braces
    // the part. Merely resting on the ground leaves it exposed to the wind.
    private static bool Anchored(Vector3 p)
    {
        if (VoxelTerrain.Octree?.Root == null || VoxelTerrain.ReadOnlyOctree == null) return false;
        var lower = Vector3Int.FloorToInt(p - VoxelConstants.TerrainMeshOffset);
        int limit = VoxelConstants.Offset;
        if (lower.x < -limit || lower.x >= limit - 1 || lower.z < -limit || lower.z >= limit - 1 ||
            lower.y < 0 || lower.y >= VoxelConstants.Size - 1) return false;
        bool roof = true, west = true, east = true, north = true, south = true;
        for (int x = 0; x < 2; ++x)
        for (int z = 0; z < 2; ++z)
        {
            var bottom = lower + new Vector3Int(x, 0, z);
            bool top = VoxelTerrain.GetDensityWorldSpace(bottom + Vector3Int.up) > 127f / 255f;
            roof &= top;
            if (top && VoxelTerrain.GetDensityWorldSpace(bottom) > 127f / 255f) continue;
            if (x == 0) west = false; else east = false;
            if (z == 0) north = false; else south = false;
        }
        return roof || west || east || north || south;
    }

    private static bool Adjacent(Vector3 p)
    {
        foreach (Vector3 axis in axes)
            if (Brace(p + 2f * axis) || Brace(p - 2f * axis)) return true;
        return false;
    }

    private static bool Brace(Vector3 p)
    {
        var cell = new WorldGrid(p);
        if ((cell.Value.ToVector3() - p).sqrMagnitude > .0001f) return false;
        var frame = GridController.World.Get<Frame>(cell);
        return Intact(frame) && frame.PrefabName is "StructureFrame" or "StructureFrameIron" or
            "StructureAAFSteel26" or "StructureAAFLit26" or "StructureAAFUnlit26" or "StructureAAFIron26" or "StructureAAFConcrete26";
    }

    private static bool Padded(Wall wall) => Intact(wall) && !wall.CanAirPass && wall.PrefabName is
        "StructureWallPaddedWindow" or "StructureWallPaddedWindowThin" or "StructureReinforcedWallPaddedWindow" or
        "StructureReinforcedWallPaddedWindowThin";

    private static bool Opposite(Wall wall, Grid3 face)
    {
        foreach (var other in GridController.World.GetFaceStructures(face))
            if (other is Wall pane && pane != wall && Padded(pane) &&
                Vector3.Dot(wall.ThingTransform.forward, pane.ThingTransform.forward) < -.999f) return true;
        return false;
    }

    private static bool UnderRollCover(Vector3 point)
    {
        Vector3 center = new WorldGrid(point).Value.ToVector3();
        foreach (Vector3 axis in axes)
        {
            float distance = Vector3.Dot(point - center, axis);
            if (Mathf.Abs(distance) < .759f) continue;
            Grid3 face = new Grid3(center + Mathf.Sign(distance) * axis);
            foreach (var cover in GridController.World.GetFaceStructures(face))
            {
                if (cover is not Door { PrefabName: "CompositeRollCover", IsOpen: false } ||
                    !Intact(cover) || cover.CanAirPass) continue;
                Vector3 q = cover.ThingTransform.InverseTransformPoint(point);
                if (q.z >= 0f && q.z <= .236f && Mathf.Abs(q.x) <= .865f && Mathf.Abs(q.y) <= .870f) return true;
            }
        }
        return false;
    }

    // Loose gear needs overhead cover. A low hill or single wall upwind
    // can screen a gust without keeping a dropped object out of the storm.
    internal static bool Covered(Thing item, Vector3 p) =>
        Inside(p) || UnderRollCover(p) || Blocked(item, p, Vector3.up);

    // Shared with local wind forces. Call only on the main thread with a
    // normalized direction *toward* the incoming wind, above the sea surface.
    internal static bool Sheltered(Thing target, Vector3 p, Vector3 upstream)
    {
        if (ThreadedManager.IsThread || !target || GridController.World?.RoomController == null ||
            !float.IsFinite(p.sqrMagnitude) || !(upstream.sqrMagnitude is > .9f and < 1.1f) || Inside(p)) return true;
        if (target is Human player)
        {
            if (player.ParentSlot != null || cabins.Protected(player) || Inside(p + Vector3.up * .6f)) return true;
        }
        else if (UnderRollCover(p)) return true;
        return Blocked(target, p, upstream) || Blocked(target, p, Vector3.up);
    }

    private static bool Inside(Vector3 point)
    {
        var cell = new WorldGrid(point);
        return RoomController.IsRoomValid(GridController.World.RoomController.GetRoom(cell)) ||
            Cell.IsInCrewModule(cell, out _) || AtmosphereHelper.IsSubmerged(point,
                AtmosphericsController.World?.GetAtmosphereLocal(cell, allowCrewModules: false), onlyWhenLiquidRendered: false);
    }

    private static bool Intact(Structure part) => part && !part.IsCursor && !part.IsBeingDestroyed && !part.IsBroken &&
        part.GridController == GridController.World && part.CurrentBuildStateIndex >= 0 &&
        !(part.DamageState is { MaxDamage: > 0f } d && d.Total >= d.MaxDamage);

    private static bool Blocked(Thing target, Vector3 p, Vector3 direction)
    {
        Vector3 start = p + direction * .03f;
        int count = Physics.RaycastNonAlloc(start, direction, hits, ShelterDistance,
            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        bool covered = count == hits.Length;
        for (int i = 0; i < count && !covered; i++)
        {
            var collider = hits[i].collider;
            covered = collider && (collider.gameObject.layer == (int)Layers.Terrain ||
                Thing.TryFind(collider, out Thing owner) && owner != target && owner is Structure panel &&
                Intact(panel) && !panel.CanAirPass && panel is not Door { IsOpen: true });
        }
        Array.Clear(hits, 0, count);
        if (covered) return true;
        // A headless server may have unloaded the local terrain collider.
        var terrain = VoxelTerrain.Instance;
        return terrain && VoxelTerrain.Octree?.Root != null && terrain.OctreeRaycast(start, direction, out Vector3? rock) &&
            (!rock.HasValue || (rock.Value + VoxelConstants.TerrainMeshOffset - start).sqrMagnitude <= ShelterDistance * ShelterDistance);
    }
}
