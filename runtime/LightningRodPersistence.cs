using System;
using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.Objects.Electrical;
using Assets.Scripts.Serialization;
using HarmonyLib;
using UnityEngine;

namespace KrakenMare;

// Store one storm ledger on one of our rods in the detached world snapshot.
// The RTG backing this prefab does not implement ILogicStack. The game's normal
// XML serializer preserves this field and native device loading leaves it alone.
[HarmonyPatch]
internal static class LightningRodPersistence
{
    private const int Header = -0x4B4D5231; // KMR1, outside native register indices.
    private const int MaxLength = LightningRodStormBudget.MaximumSnapshotLength + 256;
    private const int WordSize = 7;
    private static (OrbitalSimulation System, string Snapshot) loaded;
    internal static LightningImpacts Live;

    [HarmonyPostfix, HarmonyPatch(typeof(XmlSaveLoad), nameof(XmlSaveLoad.GetWorldData))]
    private static void Save(XmlSaveLoad.WorldData __result)
    {
        var owner = Live;
        if (owner == null || !GameManager.RunSimulation || !Titan.IsWorld(WorldManager.CurrentWorldId) ||
            __result?.WorldSetting?.Id != WorldManager.CurrentWorldId) return;
        try
        {
            var snapshot = owner.Capture();
            if (string.IsNullOrEmpty(snapshot) || __result.GetThings() is not { } things) return;
            foreach (var thing in things)
            {
                if (thing?.PrefabName != Rod.StructureName || thing.LogicStack != null) continue;
                thing.LogicStack = Encode(snapshot);
                return;
            }
        }
        catch (Exception error)
        {
            Debug.LogWarning($"Kraken Mare could not save rod charges. {error.Message}");
        }
    }

    [HarmonyPostfix, HarmonyPatch(typeof(OrbitalSimulation), nameof(OrbitalSimulation.DeserializeSave))]
    private static void Load(XmlSaveLoad.WorldData __0)
    {
        loaded = default;
        // The world clock is available before the first live weather update.
        if (!GameManager.RunSimulation || !Titan.IsWorld(WorldManager.CurrentWorldId) || __0?.WorldSetting?.Id != WorldManager.CurrentWorldId ||
            OrbitalSimulation.System == null) return;
        try
        {
            if (__0.GetThings() is not { } things) return;
            foreach (var thing in things)
            {
                if (thing?.PrefabName != Rod.StructureName ||
                    Decode(thing.LogicStack) is not { } snapshot) continue;
                loaded = (OrbitalSimulation.System, snapshot);
                return;
            }
        }
        catch (Exception error)
        {
            Debug.LogWarning($"Kraken Mare could not load rod charges. {error.Message}");
        }
    }

    internal static string TakeLoaded()
    {
        var pending = loaded;
        loaded = default;
        return GameManager.RunSimulation && ReferenceEquals(pending.System, OrbitalSimulation.System)
            ? pending.Snapshot : null;
    }

    internal static LogicStackData Encode(string snapshot)
    {
        if (snapshot is not { Length: > 0 and <= MaxLength }) return null;
        var words = new List<LogicStackItemData>(1 + (snapshot.Length + WordSize - 1) / WordSize)
        {
            new() { Index = Header, Value = snapshot.Length }
        };
        for (int start = 0; start < snapshot.Length; start += WordSize)
        {
            long value = 0;
            int count = Math.Min(WordSize, snapshot.Length - start);
            for (int i = 0; i < count; i++)
            {
                char c = snapshot[start + i];
                if (c < ' ' || c > '~') return null;
                value |= (long)c << (7 * i);
            }
            words.Add(new LogicStackItemData { Index = start / WordSize, Value = value });
        }
        return new LogicStackData { Registers = words };
    }

    internal static string Decode(LogicStackData stack)
    {
        var words = stack?.Registers;
        if (words == null || words.Count < 2 || words[0]?.Index != Header) return null;
        double size = words[0].Value;
        if (!(size > 0 && size <= MaxLength) || size != (int)size ||
            words.Count != 1 + ((int)size + WordSize - 1) / WordSize) return null;
        var text = new char[(int)size];
        int offset = 0;
        for (int i = 1; i < words.Count; i++)
        {
            var item = words[i];
            if (item?.Index != i - 1 || !(item.Value >= 0 && item.Value < (1L << (7 * WordSize))) ||
                item.Value != (long)item.Value) return null;
            long value = (long)item.Value;
            for (int j = 0; j < WordSize && offset < text.Length; j++, value >>= 7)
            {
                char c = (char)(value & 127);
                if (c < ' ' || c > '~') return null;
                text[offset++] = c;
            }
            if (value != 0) return null;
        }
        return new string(text);
    }
}
