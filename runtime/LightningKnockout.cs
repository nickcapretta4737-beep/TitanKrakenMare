using System;
using Assets.Scripts;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Networking;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Clothing;
using Assets.Scripts.Objects.Entities;
using HarmonyLib;
using UnityEngine;

namespace KrakenMare;

internal static class LightningKnockout
{
    private const float StrikeStun = 200f;
    private const float UnconsciousThreshold = 100f;
    private const float SuitDamageFraction = .20f;
    private static readonly Harmony Patches = new(Titan.Id + ".lightningknockout");
    private static bool patchReady;
    private static bool patchUnavailable;

    [ThreadStatic]
    private static Human keepingHeldItems;

    internal static void Apply(Human player)
    {
        if (!GameManager.RunSimulation || NetworkManager.IsClient || GameManager.GameState != GameState.Running || WorldManager.IsGamePaused ||
            !Titan.IsWorld(WorldManager.CurrentWorldId) || ThreadedManager.IsThread ||
            !player || player.IsBeingDestroyed || player.State != EntityState.Alive || player.IsSleeping ||
            player.Invulnerability > 0f || player.DamageState is { Defend: true } or { Indestructable: true })
            return;

        // Damage only the worn suit. Let its native damage state handle breakage
        // and replication, independent of the brain's ability to receive stun.
        var worn = player.SuitSlot?.Get<ISuit>();
        var suit = worn?.AsThing;
        if (suit && !suit.IsBeingDestroyed && !suit.IsBroken && !worn.Indestructable &&
            suit.DamageState is { Indestructable: false, Defend: false, MaxDamage: > 0f } damage &&
            float.IsFinite(damage.MaxDamage))
            damage.Damage(ChangeDamageType.Increment, damage.MaxDamage * SuitDamageFraction, DamageUpdateType.Brute);

        if ((player.IsArtificial && (!player.RobotBattery || player.RobotBattery.IsEmpty)) ||
            player.OrganBrain?.DamageState is not { Indestructable: false, Defend: false } brain || !EnsureDropProtection())
            return;

        // Native stun replicates independently of health, and the ordinary brain tick lowers it until the player wakes.
        brain.Damage(ChangeDamageType.Set, Math.Max(StrikeStun, brain.Stun), DamageUpdateType.Stun);
        if (brain.Stun < UnconsciousThreshold)
            return;

        // On the main thread the native state setter calls the unconsciousness handler synchronously.
        Human previous = keepingHeldItems;
        keepingHeldItems = player;
        try
        {
            player.State = EntityState.Unconscious;
        }
        finally
        {
            keepingHeldItems = previous;
        }
    }

    private static bool EnsureDropProtection()
    {
        if (patchReady || patchUnavailable)
            return patchReady;

        try
        {
            var dropHeldItems = AccessTools.DeclaredMethod(typeof(Human), nameof(Human.DropHeldItems)) ??
                throw new MissingMethodException(typeof(Human).FullName, nameof(Human.DropHeldItems));
            Patches.Patch(dropHeldItems, prefix: new HarmonyMethod(typeof(LightningKnockout), nameof(AllowItemDrop)));
            patchReady = true;
        }
        catch (Exception exception)
        {
            patchUnavailable = true;
            Debug.LogWarning($"Kraken Mare could not protect held equipment during a lightning knockout. {exception.Message}");
        }
        return patchReady;
    }

    private static bool AllowItemDrop(Human __instance) => !ReferenceEquals(keepingHeldItems, __instance);

    internal static void Unregister()
    {
        if (patchReady)
            Patches.UnpatchSelf();
        patchReady = false;
        patchUnavailable = false;
    }
}
