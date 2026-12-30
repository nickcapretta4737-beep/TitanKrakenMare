using System;
using Assets.Scripts;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Networking;
using Assets.Scripts.Objects.Pipes;
using Assets.Scripts.Serialization;
using Assets.Scripts.Sound;
using UnityEngine;

namespace KrakenMare;

// Only a live lock or a replicated shot enables this component. When the
// target is lost the head holds its last pose with no idle Update work.
internal sealed class SentryKitTracking : MonoBehaviour
{
    internal Device Owner;
    internal Transform Bearing, Tubes;
    private double fired = double.NegativeInfinity, nextSight;
    private Vector3 impact;
    private AlienHunter replica;
    private int slot;
    private bool high;
    private AudioSource report;
    private int shot;

    internal void Fired(Vector3 hit)
    {
        impact = hit;
        fired = nextSight = Time.timeAsDouble;
        replica = null;
        if (Owner.PrefabName != SentryKit.GuardName || !Settings.SoundOn) return;
        var clip = FieldAudio.Get((shot++ % 3) switch { 0 => "SMG1", 1 => "SMG2", _ => "SMG3" });
        if (!clip) return;
        if (!report)
        {
            report = gameObject.AddComponent<AudioSource>();
            report.playOnAwake = false;
            report.spatialBlend = 1;
            report.dopplerLevel = 0;
            report.minDistance = 2;
            report.maxDistance = 48;
            report.rolloffMode = AudioRolloffMode.Linear;
        }
        var settings = Settings.CurrentData;
        report.volume = Mathf.Clamp01(settings.MasterVolume*.01f)*Mathf.Clamp01(settings.SoundVolume*.01f)
            *Mathf.Clamp01(ListenerEffectManager.WorldVolumeMultiplier)*.45f;
        report.PlayOneShot(clip);
    }

    private void OnDisable()
    {
        replica = null;
        fired = double.NegativeInfinity;
    }

    private void LateUpdate()
    {
        try
        {
            if (!Track()) enabled = false;
        }
        catch (Exception error)
        {
            enabled = false;
            AlienDirector.Warn(error);
        }
    }

    private bool Track()
    {
        if (!Owner || !Bearing || !Tubes || Owner.IsBeingDestroyed || Owner.IsBroken ||
            !Owner.IsStructureCompleted || !Owner.OnOff || !Owner.Powered || !Titan.Read(out var weather))
            return false;
        if (WorldManager.IsGamePaused || GameManager.GameState == GameState.Paused) return true;
        double now = Time.timeAsDouble, elapsed = now - fired;
        if (elapsed < 0) return false;
        if (elapsed < .152d) return true; // Match the light arc's fixed muzzle until it fades.

        bool client = NetworkManager.IsClient;
        AlienHunter target;
        Vector3 visualOffset = default;
        if (client)
        {
            if (elapsed > 1.15d) return false;
            replica ??= AlienDirector.SentryReplica(impact, out slot, out high);
            if (replica == null || !AlienDirector.SentryPlayback(slot, replica, out visualOffset)) return false;
            target = replica;
        }
        else target = ArcSentry.Locked(Owner.ReferenceId, out high);

        if (target == null || target.Health <= 0 || target.Burrow > .25f || target.Feet.y <= weather.SeaLevel)
            return false;
        var aim = AlienDirector.SentryAim(target, high);
        bool guard = Owner.PrefabName == SentryKit.GuardName;
        if (guard && !AlienDirector.InGuardSector(Owner,aim)) return false;
        // Host locks already include exposure. Clients test only the last
        // hit hunter, at most five times between consecutive discharges.
        if (client && now >= nextSight)
        {
            nextSight = now + .2d;
            Vector3 pivot = Owner.ThingTransform.TransformPoint(SentryKit.Pivot);
            var delta = aim - pivot;
            float distance = delta.magnitude, clear = distance;
            if (!(distance > .01f && distance <= (guard ? AlienDirector.GuardRange : AlienDirector.WiredRange)) ||
                pivot.y <= weather.SeaLevel) return false;
            AlienWorldHit.Trace(null, pivot, delta / distance, ref clear, Owner);
            if (clear < distance) return false;
        }
        SentryKit.Slew(this, aim + visualOffset, Mathf.Min(.05f, Time.deltaTime));
        return true;
    }
}

internal static partial class AlienDirector
{
    // The existing shot and hunter snapshot both carry the hit position.
    // Prefer an exact wound, falling back to a nearby aim point only when
    // the wound packet is delayed. Check the bounded snapshot array once.
    internal static AlienHunter SentryReplica(Vector3 hit, out int slot, out bool high)
    {
        slot = -1;
        high = false;
        float nearest = 1.6f * 1.6f;
        for (int i = 0; i < animals.Length; i++)
        {
            var h = animals[i];
            if (h == null) continue;
            bool wound = h.Wounds > 0 && (h.Blood - hit).sqrMagnitude < .0001f;
            if (!wound && (h.Health <= 0 || h.Burrow > .25f)) continue;
            float body = (SentryAim(h, false) - hit).sqrMagnitude;
            float head = (SentryAim(h, true) - hit).sqrMagnitude;
            float distance = Mathf.Min(body, head);
            if (!wound && !(distance < nearest)) continue;
            slot = i;
            high = head < body;
            nearest = distance;
            if (wound) break;
        }
        return slot < 0 ? null : animals[slot];
    }

    internal static bool SentryPlayback(int slot, AlienHunter hunter, out Vector3 offset)
    {
        offset = default;
        if (!ReferenceEquals(world, OrbitalSimulation.System) || (uint)slot >= animals.Length ||
            !ReferenceEquals(animals[slot], hunter)) return false;
        // Use the same interpolated position as the rendered hunter between
        // packets. Neither the host's hit test nor the client's sight ray moves.
        if (models[slot] != null) offset = positions[slot] - hunter.Feet;
        return true;
    }
}
