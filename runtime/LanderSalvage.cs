using System;
using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Networking;
using Assets.Scripts.Objects;
using HarmonyLib;
using UnityEngine;

namespace KrakenMare;

[HarmonyPatch]
internal static class LanderSalvage
{
    // Lethal damage bypasses DraggableThing.Delete's inventory release.
    // Detach on the host before Unity destroys the Mk II's child hierarchy.
    // Slot.Empty replicates each move before the lander destruction event.
    [HarmonyPrefix, HarmonyPatch(typeof(DynamicThing),nameof(DynamicThing.OnDamageDestroyed))]
    private static bool ReleaseCargo(DynamicThing __instance)
    {
        if (__instance is not Lander lander || !lander || lander.PrefabName!="LanderMkII" ||
            !lander.DeleteOnDestroyed || lander.IsBeingDestroyed || lander.IsCursor ||
            !GameManager.RunSimulation || NetworkManager.IsClient ||
            GameManager.GameState is not (GameState.Running or GameState.Paused) ||
            !Titan.IsWorld(WorldManager.CurrentWorldId)) return true;

        return Unload(lander);
    }

    // Storm losses happen synchronously, before the next frame can put a
    // passenger in an empty seat. Keep a released crate and its entire
    // inventory safe from successive sweeps of the same storm.
    internal static bool Unload(DynamicThing carrier, HashSet<long> released = null)
    {
        // Only the direct occupants move. Use their rack poses and keep the
        // original crates, nested items, tank contents and reference IDs.
        foreach (var slot in carrier.Slots)
        {
            var cargo=slot.Get();
            if (!cargo || cargo.IsBeingDestroyed || cargo.ParentSlot!=slot) continue;
            try
            {
                OnServer.MoveToWorld(cargo,cargo.ThingTransformPosition,cargo.ThingTransformRotation);
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"Titan could not release cargo #{cargo.ReferenceId} from {carrier.PrefabName} #{carrier.ReferenceId}. {ex}");
            }
            finally
            {
                // A slot callback can throw after the item has detached.
                if (cargo && cargo.ParentSlot==null) released?.Add(cargo.ReferenceId);
            }
        }

        // A failed inventory callback must never cost the remaining supplies.
        foreach (var slot in carrier.Slots)
        {
            var cargo=slot.Get();
            if (cargo && !cargo.IsBeingDestroyed && cargo.ParentSlot==slot) return false;
        }
        return true;
    }
}
