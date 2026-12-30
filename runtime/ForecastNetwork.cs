using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using Assets.Scripts;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Networking;
using LaunchPadBooster.Networking;

namespace KrakenMare;

// A small world-wide snapshot. Nearby lightning contacts still use their own channel.
internal sealed class ForecastNetwork : IDisposable
{
    private const int Deep = 1, Snow = 2, Paused = 4, Radio = 8, Dawn = 16, Paid = 32;
    private static volatile ForecastNetwork active;
    private static bool registered;
    private static long serial;
    private readonly FieldInfo hostId;
    private readonly object gate = new();
    private (long Sequence, long At, double Seconds, int Seed, int Flags, int DaySeconds, double Age) latest;
    private double landingOffset=double.NaN;
    private int nightResult;
    internal static int NightResult=>GameManager.RunSimulation ? AlienDirector.NightResult : active?.nightResult ?? 0;
    internal static double NightAge(double now)=>GameManager.RunSimulation ? AlienDirector.NightAge(now) :
        active is { } relay && double.IsFinite(relay.landingOffset) ? Math.Max(0,now+relay.landingOffset) : -1;
    private long host = -1, applied;
    private string world;
    private OrbitalSimulation system;
    private double offset, previous = -1;
    private HashSet<Client> ready = new(), seen = new();
    private long nextScan, nextSync;
    private int sentSeed, sentDay, sentFlags = -1;
    private bool warned;

    internal ForecastNetwork()
    {
        try
        {
            hostId = typeof(NetworkManager).GetField("_hostId", BindingFlags.NonPublic | BindingFlags.Static);
            if (hostId?.FieldType != typeof(long))
                throw new MissingFieldException(typeof(NetworkManager).FullName, "_hostId");
            if (!registered)
            {
                var mod = new LaunchPadBooster.Mod(Titan.Id + ".forecast", "2");
                mod.Networking.RegisterMessage<ForecastMessage>();
                registered = true;
            }
            active = this;
        }
        catch (Exception ex) { Warn(ex); }
    }

    // Called on the main thread, including while paused. Only the orbital clock
    // advances weather. Wall time schedules network traffic and detects stale data.
    internal double Sample(double raw, ref int seed, ref bool nativeSnow, ref int daySeconds)
    {
        if (active != this) return raw;
        try
        {
            string id = WorldManager.CurrentWorldId;
            bool server = GameManager.RunSimulation && NetworkManager.NetworkRole == NetworkRole.Server;
            long sender = !GameManager.RunSimulation && NetworkManager.NetworkRole == NetworkRole.Client
                ? (long)hostId.GetValue(null) : -1;
            if ((!server && sender == -1) || !Titan.IsWorld(id) || !ValidTime(raw) ||
                GameManager.GameState is not (GameState.Running or GameState.Paused))
            {
                if (world != null) Reset();
                return raw;
            }
            if (world != id || host != sender || !ReferenceEquals(system, OrbitalSimulation.System))
            {
                Reset();
                system = OrbitalSimulation.System;
                lock (gate) { world = id; host = sender; }
            }

            long now = Stopwatch.GetTimestamp();
            if (server)
            {
                bool paused = GameManager.GameState == GameState.Paused || WorldManager.IsGamePaused;
                int flags = (id == Titan.Deep ? Deep : 0) | (nativeSnow ? Snow : 0) | (paused ? Paused : 0);
                if(WeatherRelay.Live)flags|=Radio;
                if(AlienDirector.NightResult==1)flags|=Dawn;
                if(AlienDirector.NightResult==2)flags|=Paid;
                Broadcast(now, raw, seed, flags, daySeconds);
                previous = raw;
                return raw;
            }

            (long Sequence, long At, double Seconds, int Seed, int Flags, int DaySeconds, double Age) sample;
            lock (gate) sample = latest;
            if (sample.Sequence == 0 || now - sample.At > 15 * Stopwatch.Frequency)
            {
                WeatherRelay.Remote=false;
                nightResult=0;
                applied = 0;
                return raw;
            }

            WeatherRelay.Remote=(sample.Flags & Radio)!=0;
            nightResult=(sample.Flags & Paid)!=0 ? 2 : (sample.Flags & Dawn)!=0 ? 1 : 0;
            landingOffset=sample.Age<0 ? double.NaN : sample.Age-sample.Seconds;
            bool frozen = (sample.Flags & Paused) != 0;
            if (sample.Sequence != applied)
            {
                double correction = sample.Seconds - raw;
                // Ignore ordinary packet jitter when orbital clocks already agree.
                if (applied == 0 || frozen || Math.Abs(correction - offset) > .15)
                    offset = !frozen && Math.Abs(correction) < .10 ? 0 : correction;
                applied = sample.Sequence;
            }
            daySeconds = sample.DaySeconds;
            seed = sample.Seed;
            nativeSnow = (sample.Flags & Snow) != 0;
            return frozen ? sample.Seconds : Math.Max(0d, raw + offset);
        }
        catch (Exception ex)
        {
            Warn(ex);
            Reset();
            return raw;
        }
    }

    private void Broadcast(long now, double seconds, int seed, int flags, int daySeconds)
    {
        bool all = now >= nextSync || seed != sentSeed || daySeconds != sentDay || flags != sentFlags || seconds < previous;
        if (!all && now < nextScan) return;
        nextScan = now + Stopwatch.Frequency / 4;
        if (all) nextSync = now + 3 * Stopwatch.Frequency;
        sentDay = daySeconds;
        sentSeed = seed;
        sentFlags = flags;
        seen.Clear();
        long sequence = ++serial;
        foreach (Client client in NetworkBase.Clients)
        {
            if (client == null || client.IsHost || client.state != ClientState.Ready) continue;
            // A newly ready connection may not have an owner ID or a character yet.
            seen.Add(client);
            if (!all && ready.Contains(client)) continue;
            try
            {
                new ForecastMessage { Sequence = sequence, Seconds = seconds, Seed = seed, Flags = flags,
                    DaySeconds = daySeconds, Age = AlienDirector.NightAge(seconds) }
                    .SendToClient(client);
            }
            catch (Exception ex) { Warn(ex); }
        }
        (seen, ready) = (ready, seen);
    }

    // Copy the newest authorized snapshot only. Never touch the game scene on a network callback.
    internal static void Receive(ForecastMessage message, long sender)
    {
        ForecastNetwork relay = active;
        if (relay == null || sender == -1 || message.Sequence <= 0 || !ValidTime(message.Seconds) || message.DaySeconds<=0 ||
            message.Age!=-1 && !ValidTime(message.Age) ||
            (message.Flags & ~(Deep | Snow | Paused | Radio | Dawn | Paid)) != 0) return;
        lock (relay.gate)
        {
            if (sender != relay.host || message.Sequence <= relay.latest.Sequence ||
                ((message.Flags & Deep) != 0) != (relay.world == Titan.Deep)) return;
            relay.latest = (message.Sequence, Stopwatch.GetTimestamp(), message.Seconds, message.Seed, message.Flags, message.DaySeconds,message.Age);
        }
    }

    private static bool ValidTime(double seconds) => seconds >= 0 && seconds < (int.MaxValue - 1d) * Front.Cycle;

    internal void Reset()
    {
        WeatherRelay.Remote=false;
        landingOffset=double.NaN;
        nightResult=0;
        lock (gate) { host = -1; world = null; latest = default; }
        system = null;
        ready.Clear();
        seen.Clear();
        nextScan = nextSync = applied = 0;
        sentFlags = -1;
        previous = -1;
        offset = 0;
    }

    public void Dispose()
    {
        if (active == this) active = null;
        Reset();
    }

    private void Warn(Exception ex)
    {
        if (warned) return;
        warned = true;
        UnityEngine.Debug.LogWarning("Kraken Mare forecast sync unavailable. Using local weather if needed. " + ex);
    }
}

public sealed class ForecastMessage : INetworkMessage
{
    internal long Sequence;
    internal double Seconds,Age;
    internal int Seed, Flags, DaySeconds;

    public void Serialize(RocketBinaryWriter writer)
    {
        writer.WriteInt64(Sequence);
        writer.WriteInt64(BitConverter.DoubleToInt64Bits(Seconds));
        writer.WriteInt32(Seed);
        writer.WriteInt32(Flags);
        writer.WriteInt32(DaySeconds);
        writer.WriteInt64(BitConverter.DoubleToInt64Bits(Age));
    }

    public void Deserialize(RocketBinaryReader reader)
    {
        Sequence = reader.ReadInt64();
        Seconds = BitConverter.Int64BitsToDouble(reader.ReadInt64());
        Seed = reader.ReadInt32();
        Flags = reader.ReadInt32();
        DaySeconds = reader.ReadInt32();
        Age=BitConverter.Int64BitsToDouble(reader.ReadInt64());
    }

    public void Process(long clientId) => ForecastNetwork.Receive(this, clientId);
}
