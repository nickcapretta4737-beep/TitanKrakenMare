using System;
using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.Genetics;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Networking;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.Objects.Pipes;
using HarmonyLib;
using UnityEngine;

namespace KrakenMare;

// The breached bridge and failed lighting killed the nursery. The water loop
// is still plumbed but dry. Only the packets in the lockers are viable.
internal static class SitesGarden
{
    private static (string Id, float X, float Z)[] Crops => SitesHeadquarters.NurseryCrops;

    // Only the newly built headquarters supplies this list. Never infer a
    // new world from missing equipment or restock a salvaged nursery.
    internal static bool TryPlace(IReadOnlyList<Structure> fresh)
    {
        if (NetworkManager.IsClient || !GameManager.RunSimulation || GameManager.GameState != GameState.Running ||
            WorldManager.IsGamePaused || !Titan.IsWorld(WorldManager.CurrentWorldId) ||
            GridController.World?.RoomController == null) return false;
        var site = SitesPlan.Locations[1];
        var origin = new Vector3(site.X, site.Deck + Titan.Rise, site.Z);
        var built = new List<Structure>(SitesHeadquarters.Nursery.Length);
        Item loose = null;
        try
        {
            if (!Available(origin, fresh)) return false;
            // The clearance check intentionally rejects occupied faces and
            // ceilings. Check before placing the greenhouse's own shell.
            foreach (var piece in SitesHeadquarters.Nursery)
                Sites.PlacePart(piece, Prefab.Find<Structure>(piece.Id), origin, built);
            // The intact part of the building should survive a crop mod
            // removing one of the optional seed or plant prefabs.
            built.Clear();
            var lockerPrefab = Prefab.Find<Structure>(SitesPlan.Locker);
            if (!lockerPrefab) throw new InvalidOperationException("Missing nursery locker.");
            var packets = new Dictionary<string,Seed>();
            for (int i = 0; i < SitesHeadquarters.SeedLockers.Length; i++)
            {
                var locker = Sites.PlacePart(SitesHeadquarters.SeedLockers[i], lockerPrefab, origin, built);
                foreach (var id in SitesHeadquarters.SeedPackets[i])
                {
                    var seed = Prefab.Find<Seed>(id);
                    if (!seed)
                    {
                        Debug.LogWarning("Kraken Mare could not find nursery seed " + id);
                        continue;
                    }
                    var slot = locker.GetNextFreeSlot(seed);
                    if (slot == null) throw new InvalidOperationException("No slot for " + id);
                    var packet = OnServer.Create<Seed>(seed, slot);
                    loose = packet;
                    if (!packet || packet.ReferenceId <= 0 || packet.ParentSlot != slot)
                        throw new InvalidOperationException("Could not store " + id);
                    loose = null;
                    packet.SetQuantity(1);
                    packets.Add(id, packet);
                }
                // A failed second cabinet or wilted plant cannot remove saved seed stock.
                built.Clear();
            }

            // Place the complete water circuit independently of crop availability.
            // Trays are native liquid pipes and join adjacent ports on registration.
            var trayPrefab = Prefab.Find<HydroponicTray>("StructureHydroponicsTray");
            if (!trayPrefab) throw new InvalidOperationException("Missing hydroponics tray.");
            var trays = new HydroponicTray[Crops.Length];
            for (int i = 0; i < Crops.Length; i++)
            {
                var crop = Crops[i];
                var piece = new SitesPlan.Part(trayPrefab.PrefabName,crop.X,0,crop.Z,"White",SitesHeadquarters.TrayYaw);
                trays[i] = (HydroponicTray)Sites.PlacePart(piece, trayPrefab, origin, built);
            }
            foreach (var fitting in SitesHeadquarters.Irrigation)
                Sites.PlacePart(fitting, Prefab.Find<Structure>(fitting.Id), origin, built);
            built.Clear();

            var stage = AccessTools.PropertySetter(typeof(Plant), nameof(Plant.Stage));
            if (stage == null) throw new InvalidOperationException("Missing plant stage setter.");
            for (int i = 0; i < Crops.Length; i++)
            {
                var crop = Crops[i];
                if (!packets.TryGetValue(crop.Id, out var packet) || !packet.PlantType ||
                    packet.PlantType.GrowthStates is not { Count: > 1 } states ||
                    states[states.Count - 1] is not { Dead: true, Mature: false, Seed: false })
                {
                    Debug.LogWarning("Kraken Mare skipped the dead crop for " + crop.Id);
                    continue;
                }

                var tray = trays[i];
                var plant = OnServer.Create<Plant>(packet.PlantType, tray.InputSlot);
                loose = plant;
                if (!plant || plant.ReferenceId <= 0 || plant.ParentSlot != tray.InputSlot)
                    throw new InvalidOperationException("Could not plant " + crop.Id);
                plant.ApplySeedTraits(GeneCollection.Copy(packet.Genes));
                // The native setter replicates and refreshes the wilted
                // model without triggering growth or harvest objectives.
                plant.HarvestQuantity = 0;
                stage.Invoke(plant, new object[] { plant.GrowthStates.Count - 1 });
                if (!plant.IsDead || !plant.IsPlanted || tray.Plant != plant)
                    throw new InvalidOperationException("Could not wilt " + crop.Id);
                loose = null;
            }
            Debug.Log("Kraken Mare placed the Blackwater nursery and seed reserve.");
            return true;
        }
        catch (Exception error)
        {
            if (loose && (loose.ParentSlot == null || loose is Plant) && !loose.IsBeingDestroyed) OnServer.Destroy(loose);
            for (int i = built.Count - 1; i >= 0; i--)
            {
                if (!built[i] || built[i].IsBeingDestroyed) continue;
                built[i].DestroyChildrenOnDead = true;
                OnServer.Destroy(built[i]);
            }
            Debug.LogWarning($"Kraken Mare could not finish the Blackwater nursery. {error}");
            return false;
        }
    }

    private static bool Available(Vector3 origin, IReadOnlyList<Structure> fresh)
    {
        bool locker = false;
        var entry = SitesHeadquarters.EntryLockers[0];
        int floor = 0;
        var apron = new Bounds(origin + new Vector3(7, 1.5f, 7), new Vector3(4, 3, 4));
        // Sites.IsClear already checked the existing world. Inspect the new
        // parts directly because the occlusion manager can lag by one frame.
        foreach (var part in fresh)
        {
            if (!part || part.IsBeingDestroyed) continue;
            Vector3 p = part.Position - origin;
            if (part.PrefabName == SitesPlan.Locker)
            {
                foreach (var reserve in SitesHeadquarters.SeedLockers)
                    if (part.CustomName == reserve.Label) return false;
                if (part.CustomName == entry.Label && p == new Vector3(entry.X, entry.Y, entry.Z)) locker = true;
            }
            // Stage 2 is solid, even before the optional cladding goes on.
            if (part.PrefabName == "StructureFrame" && part.CurrentBuildStateIndex >= 2 && !part.IsBroken && p.y == -1 &&
                (p.x == 6 || p.x == 8) && (p.z == 6 || p.z == 8))
            {
                floor |= 1 << ((p.x == 8 ? 1 : 0) + (p.z == 8 ? 2 : 0));
                continue;
            }
            if (apron.Contains(part.Position) || apron.Contains(part.CenterPosition)) return false;
        }
        return locker && floor == 15;
    }
}
