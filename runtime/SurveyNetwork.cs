using System;
using System.Collections.Generic;
using System.Reflection;
using Assets.Scripts;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Networking;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Motherboards;
using HarmonyLib;
using LaunchPadBooster.Networking;
using UI.Motherboard;
using UnityEngine;

namespace KrakenMare;

// The native join snapshot covers existing discoveries. While a rocket is
// mapping, send the actual receiving board's 64 x 64 mask, never another
// independently randomized orbital sample. No coordinates or ore data are sent.
internal sealed class SurveyNetwork : IDisposable
{
    private sealed class Board
    {
        internal MapMotherboard Owner;
        internal bool Dirty;
        internal float Refresh;
    }

    private static readonly int Size = MapMotherboardPanel.MASK_TEX_SIZE;
    private static bool registered;
    private static volatile SurveyNetwork active;
    private readonly Harmony hooks = new(Titan.Id + ".surveyNetwork");
    private readonly FieldInfo hostId;
    private readonly AccessTools.FieldRef<MapMotherboard, MapMotherboardPanel> panel;
    private readonly AccessTools.FieldRef<MapMotherboardPanel, Texture2D> mask;
    private readonly Dictionary<long, Board> boards = new();
    private readonly List<long> removed = new();
    private readonly object gate = new();
    private Dictionary<long, SurveyMaskMessage> incoming = new(), received = new();
    private string world;
    private int seed;
    private long host = -1;
    private float next;
    private bool warned;

    internal SurveyNetwork()
    {
        if (Size != 64) throw new NotSupportedException("Stationeers changed its rocket survey grid.");
        hostId = typeof(NetworkManager).GetField("_hostId", BindingFlags.NonPublic | BindingFlags.Static);
        if (hostId?.FieldType != typeof(long)) throw new MissingFieldException("NetworkManager._hostId");
        panel = AccessTools.FieldRefAccess<MapMotherboard, MapMotherboardPanel>("_panel");
        mask = AccessTools.FieldRefAccess<MapMotherboardPanel, Texture2D>("_maskTexture");
        if (!registered)
        {
            var mod = new LaunchPadBooster.Mod(Titan.Id + ".survey", "1");
            mod.Networking.RegisterMessage<SurveyMaskMessage>();
            registered = true;
        }
        hooks.Patch(AccessTools.DeclaredMethod(typeof(MapMotherboard), nameof(MapMotherboard.MapUpdate)),
            postfix: new HarmonyMethod(typeof(SurveyNetwork), nameof(AfterScan)));
        active = this;
    }

    private static void AfterScan(MapMotherboard __instance)
    {
        var relay = active;
        if (relay == null || !GameManager.RunSimulation || NetworkManager.NetworkRole != NetworkRole.Server ||
            !Titan.IsWorld(WorldManager.CurrentWorldId) || !__instance || __instance.ReferenceId == 0) return;
        long id = __instance.ReferenceId;
        if (!relay.boards.TryGetValue(id, out var state) || state.Owner != __instance)
            relay.boards[id] = state = new Board { Owner = __instance };
        state.Dirty = true;
    }

    internal void Tick()
    {
        try
        {
            string id = WorldManager.CurrentWorldId;
            bool server = GameManager.RunSimulation && NetworkManager.NetworkRole == NetworkRole.Server;
            bool client = !GameManager.RunSimulation && NetworkManager.NetworkRole == NetworkRole.Client;
            if ((!server && !client) || !Titan.IsWorld(id) ||
                GameManager.GameState is not (GameState.Running or GameState.Paused))
            {
                if (world != null || boards.Count != 0) Reset();
                return;
            }
            float now = Time.unscaledTime;
            if (now < next) return;
            next = now + .25f;
            long sender = client ? (long)hostId.GetValue(null) : -1;
            if (world != id || seed != WorldManager.Seed || sender != host)
            {
                if (world != null) Reset();
                lock (gate) { world = id; seed = WorldManager.Seed; host = sender; }
            }
            if (server) Broadcast(now);
            else Apply();
        }
        catch (Exception ex) { Warn(ex); }
    }

    private void Broadcast(float now)
    {
        removed.Clear();
        foreach (var entry in boards)
        {
            var state = entry.Value;
            if (!state.Owner || state.Owner.IsBeingDestroyed || state.Owner.ReferenceId != entry.Key)
            {
                removed.Add(entry.Key);
                continue;
            }
            // Periodic snapshots also cover cells gained while a peer was joining.
            if (!state.Dirty && now < state.Refresh) continue;
            state.Dirty = false;
            state.Refresh = now + 20f;
            SurveyMaskMessage message = null;
            foreach (Client client in NetworkBase.Clients)
            {
                if (client == null || client.IsHost || client.state != ClientState.Ready) continue;
                if (message == null)
                {
                    Texture2D texture = MaskOf(state.Owner);
                    if (!texture) break;
                    byte[] alpha = texture.GetRawTextureData();
                    if (alpha.Length != Size * Size) break;
                    message = new SurveyMaskMessage { BoardId = entry.Key, Seed = seed, Deep = world == Titan.Deep };
                    for (int i = 0; i < alpha.Length; i++)
                        if (alpha[i] < 128) message.Rows[i / Size] |= 1UL << (i % Size);
                }
                try { message.SendToClient(client); }
                catch (Exception ex) { Warn(ex); }
            }
        }
        foreach (long id in removed) boards.Remove(id);
    }

    private Texture2D MaskOf(MapMotherboard board)
    {
        var view = panel(board);
        if (!view) return null;
        var texture = mask(view);
        return texture && texture.width == Size && texture.height == Size && texture.format == TextureFormat.Alpha8
            ? texture : null;
    }

    internal static void Receive(SurveyMaskMessage message, long sender)
    {
        var relay = active;
        if (relay == null || sender == -1 || message.BoardId == 0) return;
        lock (relay.gate)
        {
            if (sender != relay.host || message.Seed != relay.seed || message.Deep != (relay.world == Titan.Deep))
                return;
            if (relay.incoming.Count < 256 || relay.incoming.ContainsKey(message.BoardId))
                relay.incoming[message.BoardId] = message;
        }
    }

    private void Apply()
    {
        lock (gate)
        {
            if (incoming.Count == 0) return;
            (incoming, received) = (received, incoming);
        }
        try
        {
            foreach (var pair in received)
            {
                if (!Thing.TryFind<MapMotherboard>(pair.Key, out var board) || !board || board.IsBeingDestroyed)
                    continue;
                var texture = MaskOf(board);
                if (!texture) continue;
                byte[] alpha = texture.GetRawTextureData();
                if (alpha.Length != Size * Size) continue;
                bool changed = false;
                for (int i = 0; i < alpha.Length; i++)
                {
                    if (alpha[i] < 128 || (pair.Value.Rows[i / Size] & (1UL << (i % Size))) == 0) continue;
                    // Only add reveals. A late packet cannot erase a newer discovery.
                    texture.SetPixel(i % Size, i / Size, Color.clear);
                    changed = true;
                }
                if (changed) texture.Apply(false);
            }
        }
        finally { received.Clear(); }
    }

    private void Reset()
    {
        lock (gate) { incoming.Clear(); host = -1; world = null; }
        received.Clear();
        boards.Clear();
        next = 0;
    }

    private void Warn(Exception ex)
    {
        if (!warned) Debug.LogWarning($"Kraken Mare skipped a live survey update. {ex.Message}");
        warned = true;
    }

    public void Dispose()
    {
        if (active == this) active = null;
        hooks.UnpatchSelf();
        Reset();
    }
}

public sealed class SurveyMaskMessage : INetworkMessage
{
    internal long BoardId;
    internal int Seed;
    internal bool Deep;
    internal readonly ulong[] Rows = new ulong[64];

    public void Serialize(RocketBinaryWriter writer)
    {
        writer.WriteInt64(BoardId);
        writer.WriteInt32(Seed);
        writer.WriteByte(Deep ? (byte)1 : (byte)0);
        foreach (ulong row in Rows) writer.WriteUInt64(row);
    }

    public void Deserialize(RocketBinaryReader reader)
    {
        BoardId = reader.ReadInt64();
        Seed = reader.ReadInt32();
        Deep = reader.ReadByte() != 0;
        for (int i = 0; i < Rows.Length; i++) Rows[i] = reader.ReadUInt64();
    }

    public void Process(long clientId) => SurveyNetwork.Receive(this, clientId);
}
