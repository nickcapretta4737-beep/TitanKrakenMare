using System;
using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Networking;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Entities;
using Assets.Scripts.Objects.Motherboards;
using Assets.Scripts.Objects.Pipes;
using UnityEngine;

namespace KrakenMare;

// One authority selects physical contacts. Listeners receive only the final
// endpoint, never a damage command. A busy base gets one surge opportunity
// per area even when multiple crew are standing at the same power station.
internal sealed class LightningImpacts : IDisposable
{
    private const int MaximumAreas = 8;
    private const float AreaSquared = 95f * 95f;
    private readonly List<Vector3> areas = new(MaximumAreas);
    private readonly List<Device> loads = new();
    private readonly Dictionary<Vector3, (Device Rod, long Grid)> collectors = new();
    private readonly HashSet<Vector3> struck = new();
    private readonly HashSet<long> considered = new();
    private readonly LightningPlayerProtection protection = new();
    private readonly LightningRodStormBudget ledger = new();
    private readonly Action<Vector3, Vector3, int, long> publish;
    private readonly LightningRodPower power;
    private bool warned;
    private System.Random random;

    internal LightningImpacts(Action<Vector3, Vector3, int, long> publish, Front f)
    {
        this.publish = publish;
        try { power = new LightningRodPower(); }
        catch (Exception error) { Debug.LogWarning($"Kraken Mare rod charging unavailable. {error.Message}"); }
        var data = LightningRodPersistence.TakeLoaded();
        if (data != null && f.Electric > 0f && data.StartsWith(Stamp(f), StringComparison.Ordinal))
        {
            ledger.Restore(data.Substring(Stamp(f).Length));
            ledger.Observe(Start(f));
        }
        LightningRodPersistence.Live = this;
    }

    private static float Start(Front f) => (float)Math.Round(f.Seconds - f.StormAge);
    private static string Stamp(Front f) => f.StormSeed.ToString("X8") + "/";
    internal string Capture() => Titan.Read(out var f) && f.Electric > 0f &&
        ledger.Capture(Start(f)) is string data ? Stamp(f) + data : null;

    internal static bool IsStormAt(float y) => Titan.Read(out var f) && f.Electric > 0f &&
        float.IsFinite(y) && y > f.SeaLevel && WorldManager.HasGravityAtHeight(y);

    internal void Discharge(Front f, int index)
    {
        if (!GameManager.RunSimulation || NetworkManager.IsClient || GameManager.GameState != GameState.Running ||
            WorldManager.IsGamePaused || !Titan.IsWorld(WorldManager.CurrentWorldId) || !(f.Electric > 0f) ||
            GridController.World?.RoomController == null) return;

        ledger.Observe(Start(f));
        random = new System.Random(unchecked(f.StormSeed ^ (index + 1) * 747796405));
        struck.Clear();
        considered.Clear();
        areas.Clear();
        try
        {
            CollectDevices(index % 3 == 2);
            foreach (var player in Human.AllHumans)
            {
                if (!Online(player)) continue;
                var center = player.CenterPosition;
                if (!WorldManager.HasGravityAtHeight(center.y) || !AddArea(center)) continue;
                try
                {
                    if (!StrikePlayers(center)) StrikeArea(center, player.Forward);
                }
                catch (Exception error) { Warn(error); }
                if (areas.Count >= MaximumAreas) break;
            }
        }
        catch (Exception error) { Warn(error); }
        finally
        {
            loads.Clear();
            collectors.Clear();
        }
    }

    private static bool Online(Human player) => player && !player.IsDead && !player.IsBeingDestroyed &&
        player.ReferenceId > 0 && (player.IsLocalPlayer || player.OrganBrain?.IsOnline == true) &&
        player.GridController == GridController.World;

    private static bool Nearby(Vector3 a, Vector3 b)
    {
        var delta = a - b;
        return delta.x * delta.x + delta.z * delta.z <= AreaSquared;
    }

    private bool AddArea(Vector3 point)
    {
        foreach (var other in areas)
            if (Nearby(point, other)) return false;
        areas.Add(point);
        return true;
    }

    private void CollectDevices(bool surge)
    {
        foreach (var device in Device.AllDevices.Active())
        {
            if (!device || device.GridController != GridController.World || device.IsCursor ||
                device.IsBeingDestroyed || device.IsBroken || !device.IsStructureCompleted) continue;
            if (device.PrefabName == Rod.StructureName)
            {
                var output = device.PowerCableNetwork;
                if (output == null || output.BeingDestroyed || !output.IsNetworkValid()) continue;
                ledger.Register(output.ReferenceId, device.ReferenceId);
                collectors[Rod.Tip(device)] = (device, output.ReferenceId);
            }
            else if (surge && device is not WeatherStation && !device.Indestructable && device.OnOff &&
                device.Powered && device.HasOnOffState && device.CanLogicWrite(LogicType.On) &&
                device.PowerCableNetwork is { BeingDestroyed: false } network && network.IsNetworkValid())
                loads.Add(device);
        }
    }

    private bool Intercept(Vector3 point)
    {
        // Protection includes unwired rods, exhausted grids and compatible
        // third-party rods. Only a wired Kraken rod offers power to its cable.
        if (!Rod.TryCover(point, out var tip)) return false;
        if (!struck.Add(tip)) return true;
        try
        {
            if (power != null && collectors.TryGetValue(tip, out var collector) && ledger.TrySpend(collector.Grid))
                LightningRodPower.BeginStrike(collector.Rod);
        }
        catch (Exception error) { Warn(error); }
        publish(tip, Vector3.up, random.Next() | int.MinValue, 0L);
        return true;
    }

    private bool StrikePlayers(Vector3 observer)
    {
        bool hit = false;
        foreach (var player in Human.AllHumans)
        {
            if (!Online(player) || player.State != EntityState.Alive || player.IsSleeping ||
                !Nearby(player.CenterPosition, observer) || !considered.Add(player.ReferenceId) ||
                protection.Protected(player) || !LightningExposure.TryMeasure(player, out var point, out bool high))
                continue;
            // Keep Titan's safeguard against a jetpack blackout at altitude.
            if (!Physics.Raycast(player.CenterPosition, Vector3.down, 2f, Physics.DefaultRaycastLayers,
                    QueryTriggerInteraction.Ignore) || random.NextDouble() >= (high ? .15d : .05d)) continue;
            hit = true;
            if (Intercept(point) || Intercept(player.CenterPosition)) continue;
            protection.Record(player);
            try
            {
                try { LightningCharge.Apply(player); }
                catch (Exception error) { Warn(error); }
                LightningKnockout.Apply(player);
            }
            finally { publish(point, Vector3.up, random.Next(), player.ReferenceId); }
        }
        return hit;
    }

    private void StrikeArea(Vector3 center, Vector3 forward)
    {
        if (loads.Count != 0)
        {
            int start = random.Next(loads.Count);
            int probes = 0;
            for (int i = 0; i < loads.Count && probes < 12; ++i)
            {
                var device = loads[(start + i) % loads.Count];
                if (!device || !device.OnOff || (device.CenterPosition - center).sqrMagnitude > 65f * 65f) continue;
                probes++;
                if (!LightningTargets.TryFindDevice(center, device, out var hit)) continue;
                StrikeSurface(hit, device);
                return;
            }
        }
        if (!Intercept(center) && LightningTargets.TryFindImpact(center, forward, null, random, out var ground))
            StrikeSurface(ground);
    }

    private void StrikeSurface(LightningTargets.Impact hit, Device load = null)
    {
        if (!IsStormAt(hit.Point.y) || hit.Target is Human || Intercept(hit.Point) ||
            hit.Target && Intercept(hit.Target.CenterPosition)) return;
        try
        {
            if (load) load.SetLogicValue(LogicType.On, 0d);
            if (hit.Target && hit.Target.PrefabName != "StructureNaniteMiningHub" &&
                !(hit.Target is Structure part && LightningFrameProtection.BlocksSteelIgnition(part)))
                LightningIgnition.TryIgnite(hit.Target, hit.Point, hit.Normal);
        }
        finally { publish(hit.Point, hit.Normal, random.Next(), 0L); }
    }

    private void Warn(Exception error)
    {
        if (warned) return;
        warned = true;
        Debug.LogWarning($"Kraken Mare skipped part of a lightning strike. {error}");
    }

    public void Dispose()
    {
        if (LightningRodPersistence.Live == this) LightningRodPersistence.Live = null;
        protection.Reset();
        power?.Dispose();
        LightningKnockout.Unregister();
    }
}
