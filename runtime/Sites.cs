using System;
using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Networking;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Items;
using HarmonyLib;
using TerrainSystem;
using UnityEngine;

namespace KrakenMare;

// The host creates normal structures only on the new-world path. Native
// saves own the subsequent build states, inventories and removals. Never
// infer a fresh world from a missing structure, save age or world seed.
[HarmonyPatch]
internal sealed class Sites : IDisposable
{
    private static OrbitalSimulation pending;
    private static SitesBridge bridge;
    private static int next;

    [HarmonyPostfix, HarmonyPatch(typeof(WorldSetting), nameof(WorldSetting.SpawnOnNewWorld))]
    private static void NewWorld(WorldSetting __instance)
    {
        Cancel();
        next = 0;
        pending = Titan.IsWorld(__instance.Id) && !NetworkManager.IsClient ? OrbitalSimulation.System : null;
    }

    [HarmonyPrefix, HarmonyPatch(typeof(WorldManager), nameof(WorldManager.ClearWorld))]
    private static void Cancel()
    {
        pending = null;
        bridge = null;
    }

    // Structure's initial join packet reads a byte, while subsequent state
    // updates read a signed byte. Recover the negative deck and equipment wreck
    // states before the native setter clamps 254/255 to an unfinished part.
    // Never infer damage from the layout, so repairs and replacements survive.
    [HarmonyPrefix, HarmonyPatch(typeof(Structure), nameof(Structure.UpdateBuildStateAndVisualizer))]
    private static void ReadSiteWreck(Structure __instance, ref int __0)
    {
        if (__0 is not (254 or 255) || !NetworkManager.IsClient || !Titan.IsWorld(WorldManager.CurrentWorldId) ||
            __instance.PrefabName is not ("StructureFrame" or "StructureCompositeWindow" or "StructureGrowLight" or "StructureActiveVent") ||
            __instance.BrokenBuildStates == null ||
            __instance.BrokenBuildStates.Count < 256 - __0) return;
        Vector3 p = __instance.RegisteredLocalGrid.ToVector3();
        if (SitesHeadquarters.IsWreckSite(__instance.PrefabName, p.x, p.y, p.z, Titan.Rise) ||
            SitesPlan.IsOutpostWreck(__instance.PrefabName,p.x,p.y,p.z,Titan.Rise)) __0 -= 256;
    }

    public void Dispose() => Cancel();

    internal void Tick(Front front)
    {
        if (pending == null) return;
        if (!ReferenceEquals(pending, OrbitalSimulation.System) || NetworkManager.IsClient ||
            !Titan.IsWorld(WorldManager.CurrentWorldId))
        {
            Cancel();
            return;
        }
        if (!GameManager.RunSimulation || GameManager.GameState != GameState.Running ||
            WorldManager.IsGamePaused || GridController.World?.RoomController == null ||
            VoxelTerrain.ReadOnlyOctree == null) return;

        // Finish the three sites first. The approach has no
        // inventories, so its individual bays can be staged over later frames.
        if (next >= SitesPlan.Locations.Length)
        {
            if (bridge == null || !bridge.Advance()) Cancel();
            return;
        }

        // One complete site per frame. Never leave a partly populated locker
        // between updates. Consume the request even if the ground is occupied.
        int index = next++;
        var site = SitesPlan.Locations[index];
        var origin = new Vector3(site.X, site.Deck + Titan.Rise, site.Z);
        try
        {
            if (!IsClear(origin, Titan.Rise == 0 ? site.Ground : site.DeepGround, index == 1))
            {
                Debug.LogWarning($"Kraken Mare left {site.Name} untouched. The site is occupied or the terrain has changed.");
                return;
            }
            // Check the route before the HQ's own fixtures occupy the landing.
            // Only a successfully built HQ may enqueue an approach.
            var approach = index == 1 ? SitesBridge.Prepare(origin) : null;
            Build(index, origin);
            if (index == 1) bridge = approach;
            Debug.Log($"Kraken Mare placed {site.Name} at {origin}.");
        }
        catch (Exception error)
        {
            Debug.LogWarning($"Kraken Mare skipped {site.Name}. {error}");
        }
    }

    private static bool IsClear(Vector3 origin, int ground, bool headquarters)
    {
        var world = GridController.World;
        int extent = headquarters ? 14 : 6;
        // The HQ straddles the shelf. Check the whole footprint for deck
        // clearance, then check support at each independently surveyed pile.
        int ceiling = headquarters ? (int)origin.y - 4 : ground + 2;
        if (headquarters)
        {
            foreach (var pile in SitesHeadquarters.Piles)
            {
                int foot = Titan.Rise == 0 ? pile.Foot : pile.DeepFoot;
                var bed = new Vector3Int((int)origin.x + pile.X, foot, (int)origin.z + pile.Z);
                if (VoxelTerrain.GetDensityWorldSpace(bed - Vector3Int.up) < 127f / 255f ||
                    VoxelTerrain.GetDensityWorldSpace(bed + Vector3Int.up * 5) >= 127f / 255f)
                    return false;
            }
        }
        // Leave headroom around the tower and the broken mast.
        float top = origin.y + (headquarters ? 13 : 11);
        foreach (Thing thing in OcclusionManager.AllThings.Active())
        {
            if (!thing || thing.IsCursor || thing.IsBeingDestroyed || thing is DynamicThing { ParentSlot: not null }) continue;
            var p = thing.CenterPosition;
            if (Mathf.Abs(p.x - origin.x) <= extent + 3 && Mathf.Abs(p.z - origin.z) <= extent + 3 &&
                p.y >= ground - 3 && p.y <= top) return false;
        }
        for (int x = -extent; x <= extent; x += 2)
        for (int z = -extent; z <= extent; z += 2)
        {
            var floor = new Vector3Int((int)origin.x + x, ground, (int)origin.z + z);
            if (VoxelTerrain.GetDensityWorldSpace(floor - Vector3Int.up * 2) < 127f / 255f ||
                VoxelTerrain.GetDensityWorldSpace(new Vector3Int(floor.x, ceiling, floor.z)) >= 127f / 255f)
                return false;
            for (int y = ground - 1; y <= top - 2; y += 2)
            {
                var grid = new WorldGrid(new Vector3(floor.x, y, floor.z));
                if (world.GetCell(grid)?.AllStructures.Count is > 0 || Cell.IsInCrewModule(grid, out _) ||
                    RoomController.IsRoomValid(world.RoomController.GetRoom(grid))) return false;
            }
        }
        return true;
    }

    internal static Structure PlacePart(SitesPlan.Part piece, Structure prefab, Vector3 origin, List<Structure> built)
    {
        if (!prefab) throw new InvalidOperationException("Missing prefab " + piece.Id);
        var position = origin + new Vector3(piece.X, piece.Y, piece.Z);
        var rotation = Quaternion.Euler(piece.Pitch, piece.Yaw, piece.Roll);
        var part = OnServer.Create<Structure>(prefab, position, rotation);
        if (part) built.Add(part);
        if (!part || part.ReferenceId <= 0) throw new InvalidOperationException("Could not place " + piece.Id);
        int stage = piece.Stage < 0 ? Math.Max(0, part.BuildStates.Count - (piece.Unfinished ? 2 : 1))
            : Math.Min(piece.Stage, part.BuildStates.Count - 1);
        if (part.CurrentBuildStateIndex != stage) part.UpdateBuildStateAndVisualizer(stage, 0);
        var color = GameManager.GetColorSwatch(piece.Color);
        if (color != null) part.SetCustomColor(color);
        if (piece.Broken)
        {
            // Native wreck states retain the occupied grid and dismantle
            // action. Avoid a lethal damage event that could delete the part.
            int wreck = part.GetBrokenState();
            if (wreck < 0) part.UpdateBuildStateAndVisualizer(wreck, 0);
            // Pipes store their own burst mesh, leak and network state instead
            // of a negative build index. Their native break hook handles all three.
            if (wreck < 0 || part is Assets.Scripts.Objects.Pipes.Pipe) part.OnStructureBroken();
        }
        if (piece.Label != null) part.RenameThing(piece.Label);
        return part;
    }

    private static void FitAirlockBoard(Structure console)
    {
        // Insert through the native slot before fitting glass. Commissioning
        // now would lock the doors and bind the controller to a wrecked vent.
        var card = Prefab.Find<Circuitboard>(SitesHeadquarters.AirlockBoard);
        var slot = card ? console.GetNextFreeSlot(card) : null;
        if (slot == null)
        {
            Debug.LogWarning("Kraken Mare could not fit the advanced airlock board. Left the console open.");
            return;
        }
        var installed = OnServer.Create<Circuitboard>(card, slot);
        if (!installed || installed.ReferenceId <= 0 || installed.ParentSlot != slot)
        {
            if (installed && !installed.IsBeingDestroyed) OnServer.Destroy(installed);
            Debug.LogWarning("Kraken Mare could not seat the advanced airlock board. Left the console open.");
            return;
        }
        console.UpdateBuildStateAndVisualizer(console.BuildStates.Count - 1, 0);
    }

    private static void Build(int site, Vector3 origin)
    {
        var plan = SitesPlan.Layout(site, Titan.Rise);
        if (site == 1 && !Prefab.Find<Structure>(Rod.StructureName))
        {
            plan.RemoveAll(piece => piece.Id == Rod.StructureName);
            Debug.LogWarning("Kraken Mare could not find the lightning rod prefab. The HQ tower will be empty.");
        }
        var cargo = SitesPlan.Cargo(site);
        var prefabs = new Dictionary<string, Structure>();
        foreach (var piece in plan)
        {
            if (prefabs.ContainsKey(piece.Id)) continue;
            var prefab = Prefab.Find<Structure>(piece.Id);
            if (!prefab) throw new InvalidOperationException("Missing prefab " + piece.Id);
            if (site!=1 && (prefab.BrokenBuildStates==null || prefab.BrokenBuildStates.Count==0))
                throw new InvalidOperationException("Outpost requires a wreck state for " + piece.Id);
            prefabs.Add(piece.Id, prefab);
        }
        foreach (var entry in cargo)
            if (!Prefab.Find<Item>(entry.Id)) throw new InvalidOperationException("Missing supply " + entry.Id);

        var built = new List<Structure>(plan.Count);
        var keepsakes = new List<Item>();
        Item loose = null;
        try
        {
            int nextSupply = 0;
            foreach (var piece in plan)
            {
                var part = PlacePart(piece,prefabs[piece.Id],origin,built);
                if (site == 1 && piece.Id == "StructureConsole") FitAirlockBoard(part);
                if (piece.Id != SitesPlan.Locker) continue;
                // Continue in the next cabinet once this one fills. Each
                // cargo record belongs to the site, never to every locker.
                while (nextSupply < cargo.Length)
                {
                    var entry = cargo[nextSupply];
                    var item = Prefab.Find<Item>(entry.Id);
                    var slot = part.GetNextFreeSlot(item);
                    if (slot == null) break;
                    loose = OnServer.Create<Item>(item, part.Position + Vector3.up, Quaternion.identity);
                    if (!loose || loose.ReferenceId <= 0) throw new InvalidOperationException("Could not place " + entry.Id);
                    // Ingots and construction kits expose the same native
                    // quantity interface, but only the latter are Stackable.
                    if (loose is IQuantity stack) stack.SetQuantity(Math.Min(entry.Quantity, stack.GetMaxQuantity));
                    OnServer.MoveToSlot(loose, slot);
                    if (loose.ParentSlot != slot) throw new InvalidOperationException("Could not stow " + entry.Id);
                    loose = null;
                    nextSupply++;
                }
            }
            if (nextSupply < cargo.Length)
                throw new InvalidOperationException("No locker slot for " + cargo[nextSupply].Id);
            if (site == 1) foreach (var prop in SitesHeadquarters.Keepsakes)
            {
                var template = Prefab.Find<Item>(prop.Id);
                if (!template) continue;
                var p = origin + new Vector3(prop.X,prop.Y,prop.Z);
                var item = OnServer.Create<Item>(template,p,Quaternion.Euler(prop.Pitch,prop.Yaw,prop.Roll));
                if (!item) continue;
                keepsakes.Add(item);
                if (prop.Label != null) item.RenameThing(prop.Label);
                if (item is HumanSkull skull) CrewSeats.Furnish(skull, built);
            }
        }
        catch
        {
            foreach(var item in keepsakes) if (item && !item.IsBeingDestroyed) OnServer.Destroy(item);
            // Roll back only things we created during this call.
            if (loose && !loose.IsBeingDestroyed) OnServer.Destroy(loose);
            for (int i = built.Count - 1; i >= 0; i--)
            {
                var part = built[i];
                if (!part || part.IsBeingDestroyed) continue;
                part.DestroyChildrenOnDead = true;
                OnServer.Destroy(part);
            }
            throw;
        }
        // The garden is optional salvage. A missing crop from another mod
        // must never unwind the rest of an otherwise complete headquarters.
        if (site == 1) SitesGarden.TryPlace(built);
    }
}
