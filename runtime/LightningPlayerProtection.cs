using System;
using System.Collections.Generic;
using System.Reflection;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Entities;
using Objects.Rockets;
using UnityEngine;

namespace KrakenMare;

// Owned by one world's host. The guard spans weather changes, including a stop
// followed by a restart. Keep IDs only, never references to disconnected players.
internal sealed class LightningPlayerProtection
{
    private const double Cooldown = 90d;
    private readonly List<(ulong Owner, long Character, double Until)> hits = new();

    internal void Record(Human player) =>
        hits.Add((player.OwnerClientId, player.ReferenceId, Time.timeAsDouble + Cooldown));

    internal bool Protected(Human player)
    {
        var now = Time.timeAsDouble;
        for (int i = hits.Count - 1; i >= 0; i--)
        {
            var hit = hits[i];
            if (now >= hit.Until) { hits.RemoveAt(i); continue; }
            if (hit.Character == player.ReferenceId ||
                (hit.Owner != 0 && hit.Owner == player.OwnerClientId)) return true;
        }

        var slot = player.ParentSlot;
        if (slot?.Parent is IPlayerVehicle or CrewModuleChair or LanderCapsule &&
            ReferenceEquals(slot.Get(), player)) return true;
        return Cargo.Aboard(player);
    }

    internal void Reset() => hits.Clear();

    // Standing passengers in the two optional shuttle mods have no seat slot.
    // Resolve their own cabin checks once, and only query them on a strike roll.
    private static class Cargo
    {
        private static Func<Human, Shuttle> hauler = Resolve("ShuttlecraftMk3.CargoCabinMotion");
        private static Func<Human, Shuttle> lander = Resolve("EmergencyLanding.CargoCabinMotion");

        private static Func<Human, Shuttle> Resolve(string type)
        {
            foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                if (assembly.IsDynamic) continue;
                var method = assembly.GetType(type, false)?.GetMethod("FindShip",
                    BindingFlags.NonPublic | BindingFlags.Static, null, new[] { typeof(Human) }, null);
                if (method != null)
                    return (Func<Human, Shuttle>)Delegate.CreateDelegate(typeof(Func<Human, Shuttle>), method, false);
            }
            return null;
        }

        internal static bool Aboard(Human player) => Inside(ref hauler, player) || Inside(ref lander, player);

        private static bool Inside(ref Func<Human, Shuttle> lookup, Human player)
        {
            if (lookup == null) return false;
            try { return lookup(player); }
            catch (Exception error)
            {
                lookup = null;
                Debug.LogWarning($"Lightning will use seat and overhead cover checks for this shuttle. {error.Message}");
                return false;
            }
        }
    }
}

