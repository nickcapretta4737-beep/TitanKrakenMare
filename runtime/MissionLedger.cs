using System;
using System.Collections.Generic;
using System.IO;
using Assets.Scripts;
using Assets.Scripts.Networking;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Clothing;
using Assets.Scripts.Objects.Entities;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.Serialization;
using HarmonyLib;
using UnityEngine;

namespace KrakenMare;

// Board and cargo are real saved things. Write only to an unused field on
// the detached save records, never to live logic stacks. Keep a backup on
// Blackwater's original emergency locker if the board was dismantled.
[HarmonyPatch]
internal static class MissionLedger
{
    private const string Header = "BW01/";
    private static readonly Dictionary<ulong, int> pending = new();
    private static readonly HashSet<ulong> passengers = new();
    internal static bool HasFlown(ulong id) => passengers.Contains(id);
    internal static void RecordFlight(ulong id) => passengers.Add(id);
    private static readonly SortedDictionary<ulong, Human> crew = new();
    private static (OrbitalSimulation World, string Data) loading;

    private static void Online()
    {
        crew.Clear();
        foreach (var h in Human.AllHumans)
        {
            if (!h || h.IsBeingDestroyed || h.IsCursor) continue;
            ulong id = h.OwnerClientId;
            if (!h.IsLocalPlayer && (h.OrganBrain?.IsOnline != true || id == 0 ||
                Client.Find(id)?.state != ClientState.Ready)) continue;
            if (!crew.TryGetValue(id, out var old) || old.IsDead) crew[id] = h;
        }
    }

    internal static int CountReady() { Online(); return crew.Count; }

    // Robots use their uniform slot for the life-support battery. Prefer
    // the game's normal card, then check only the worn pack's own slots.
    internal static CreditCard PaymentCard(Human member)
    {
        if (!member) return null;
        var native = member.GetCreditCard();
        if (native || !member.IsArtificial) return native;
        var back = member.BackpackSlot;
        if (member.SuitSlot?.Get() is SuitBase suit && suit && suit.ParentSlot == member.SuitSlot)
            back = suit.BackSlot;
        if (back?.Get() is not Backpack pack || !pack || pack.ParentSlot != back ||
            pack.IsCursor || pack.IsBeingDestroyed || pack.IsBeingDragged) return null;
        foreach (var slot in pack.Slots)
            if (slot?.Parent == pack && slot.Get() is CreditCard card && card && card.ParentSlot == slot &&
                card.ReferenceId > 0 && !card.IsCursor && !card.IsBeingDestroyed && !card.IsBeingDragged)
                return card;
        return null;
    }

    internal static int Award(int value, int number)
    {
        Online();
        int total = crew.Count;
        if (total == 0) return 0;
        int i = 0;
        foreach (ulong id in crew.Keys)
        {
            pending.TryGetValue(id, out int old);
            // Rotate the first recipient of indivisible credits per contract.
            int extra = (i++ + number) % total < value % total ? 1 : 0;
            pending[id] = old + value / total + extra;
        }
        return total;
    }

    internal static void Settle()
    {
        if (pending.Count == 0) return;
        Online();
        foreach (var member in crew)
        {
            if (!pending.TryGetValue(member.Key, out int owed) || member.Value.IsDead) continue;
            var card = PaymentCard(member.Value);
            if (!card || card.IsBeingDestroyed || !float.IsFinite(card.Currency) || card.Currency < 0) continue;
            int pay = Math.Min(owed, Mathf.FloorToInt(CreditCard.MAX_CURRENCY - card.Currency));
            if (pay <= 0) continue;
            card.Currency += pay;
            if (pay == owed) pending.Remove(member.Key);
            else pending[member.Key] = owed - pay;
        }
    }

    internal static void Reset()
    {
        passengers.Clear();
        pending.Clear();
        crew.Clear();
    }

    private static bool Carrier(ThingSaveData thing, long crate, long capsule) =>
        thing != null && (thing.PrefabName is MissionBoard.Id or MissionBoard.BeaconId or MissionBoard.SurveyId or MissionBoard.ChipId ||
        (thing.PrefabName == "DynamicCrate" && thing.ReferenceId == crate) ||
        (thing.PrefabName == "LanderCapsuleSmall" && capsule>0 && thing.ReferenceId==capsule) ||
        (thing.PrefabName is (SitesPlan.Locker or "StructureShortLocker") &&
         thing.CustomName?.StartsWith("BW / Break seal", StringComparison.Ordinal) == true));

    [HarmonyPostfix, HarmonyPatch(typeof(XmlSaveLoad), nameof(XmlSaveLoad.GetWorldData))]
    private static void Save(XmlSaveLoad.WorldData __result)
    {
        if (!GameManager.RunSimulation || !MissionControl.Story || __result?.WorldSetting?.Id != WorldManager.CurrentWorldId ||
            __result.GetThings() is not { } things) return;
        var state = MissionControl.Host;
        if (state == null) return;
        try
        {
            using var bytes = new MemoryStream();
            using var w = new BinaryWriter(bytes);
            w.Write(state.Job); w.Write(state.Stage); w.Write(state.Serial);
            w.Write(state.Point.x); w.Write(state.Point.y); w.Write(state.Point.z);
            w.Write(state.Surface); w.Write(state.Start); w.Write(state.Crate);
            w.Write(pending.Count);
            foreach (var entry in pending) { w.Write(entry.Key); w.Write(entry.Value); }
            w.Write(state.Note ?? ""); w.Write(state.Supplied); w.Write(state.Capsule); w.Write(state.Rider);
            w.Write(passengers.Count);
            foreach (ulong id in passengers) w.Write(id);
            if (MissionControl.Jobs[state.Job].Site!=null)
            {
                w.Write(state.Chip); w.Write(state.Scanner); w.Write(state.Scanned);
                w.Write(state.Anchor.x); w.Write(state.Anchor.y); w.Write(state.Anchor.z);
            }
            // Append after the original and optional survey records, so
            // existing saves keep their mission, passengers and credit balances.
            w.Write(state.WaterAt);
            w.Write(state.StoryJob==MissionControl.WaterJob ? WaterProduction.Progress : 0d);
            state.SaveRoster(w);
            state.Link.Save(w);
            state.Expedition.Save(w);
            state.Blackout.Save(w);
            w.Flush();
            var data = Header + Convert.ToBase64String(bytes.ToArray());
            bool recorded=false;
            ThingSaveData backup=null;
            foreach (var thing in things)
            {
                if (thing==null || thing.LogicStack!=null) continue;
                if (thing is HumanSaveData) backup ??= thing;
                if (!Carrier(thing, state.Crate, state.Stage is 3 or 4?state.Capsule:0)) continue;
                thing.LogicStack = LightningRodPersistence.Encode(data);
                recorded |= thing.LogicStack != null;
            }
            // A destroyed computer and a salvaged station must not cancel
            // unpaid shares. Native humans have no programmable stack.
            if (!recorded && backup!=null) backup.LogicStack=LightningRodPersistence.Encode(data);
        }
        catch (Exception ex) { Debug.LogWarning("Blackwater manifest save failed. " + ex); }
    }

    [HarmonyPostfix, HarmonyPatch(typeof(OrbitalSimulation), nameof(OrbitalSimulation.DeserializeSave))]
    private static void Load(XmlSaveLoad.WorldData __0)
    {
        loading = default;
        if (!GameManager.RunSimulation || !Titan.IsWorld(__0?.WorldSetting?.Id) ||
            __0.GetThings() is not { } things) return;
        foreach (var item in things)
        {
            if (item == null || item.LogicStack == null ||
                (item is not HumanSaveData && !Carrier(item, item.ReferenceId,item.ReferenceId))) continue;
            string data = LightningRodPersistence.Decode(item.LogicStack);
            if (data?.StartsWith(Header, StringComparison.Ordinal) != true) continue;
            loading = (OrbitalSimulation.System, data.Substring(Header.Length));
            return;
        }
    }

    internal static MissionState Restore()
    {
        var saved = loading;
        loading = default;
        Reset();
        if (!ReferenceEquals(saved.World, OrbitalSimulation.System) || string.IsNullOrEmpty(saved.Data))
            return new MissionState();
        try
        {
            using var r = new BinaryReader(new MemoryStream(Convert.FromBase64String(saved.Data)));
            var s = new MissionState
            {
                Job = r.ReadInt32(), Stage = r.ReadInt32(), Serial = r.ReadInt32(),
                Point = new Vector3(r.ReadSingle(),r.ReadSingle(),r.ReadSingle()),
                Surface = r.ReadString(), Start = r.ReadDouble(), Crate = r.ReadInt64()
            };
            if (!MissionControl.ValidPhase(s.Job,s.Stage) ||
                !double.IsFinite(s.Start) || !float.IsFinite(s.Point.sqrMagnitude) || s.Surface.Length > 32)
                throw new InvalidDataException("Invalid mission data.");
            int count = r.ReadInt32();
            if (count < 0 || count > 4096) throw new InvalidDataException("Invalid share count.");
            for (int i = 0; i < count; i++)
            {
                ulong id = r.ReadUInt64();
                int value = r.ReadInt32();
                if (value > 0 && value <= 1000000) pending[id] = value;
            }
            if (r.BaseStream.Position<r.BaseStream.Length)
            {
                s.Note=r.ReadString(); s.Supplied=r.ReadBoolean();
                s.Capsule=r.ReadInt64(); s.Rider=r.ReadInt64();
                if (s.Note.Length>200) s.Note="";
                if (r.BaseStream.Position<r.BaseStream.Length)
                {
                    int passengerCount=r.ReadInt32();
                    if (passengerCount<0 || passengerCount>4096) throw new InvalidDataException("Invalid passenger count.");
                    for (int i=0;i<passengerCount;i++) passengers.Add(r.ReadUInt64());
                    if (MissionControl.Jobs[s.Job].Site is { } site && r.BaseStream.Position<r.BaseStream.Length)
                    {
                        s.Chip=r.ReadInt64(); s.Scanner=r.ReadInt64(); s.Scanned=r.ReadInt32();
                        s.Anchor=new Vector3(r.ReadSingle(),r.ReadSingle(),r.ReadSingle());
                        if (!float.IsFinite(s.Anchor.sqrMagnitude) || s.Scanned<0 || s.Scanned>site.Duration)
                            FieldSurvey.Clear(s);
                    }
                    if (r.BaseStream.Length-r.BaseStream.Position>=12)
                    {
                        int at=r.ReadInt32();
                        if (at is >=5 and <=MissionControl.WaterJob)s.WaterAt=at;
                        double made=r.ReadDouble();
                        if(r.BaseStream.Position<r.BaseStream.Length){
                            // A damaged optional appendix must not discard
                            // settled flights, unpaid shares or the live crate.
                            try{
                                s.LoadRoster(r);
                                try{
                                    s.Link.Load(r);
                                    if(r.BaseStream.Position<r.BaseStream.Length)
                                    {
                                        try{
                                            s.Expedition.Load(r);
                                            s.Blackout.Load(r);
                                        }catch(Exception err){Debug.LogWarning("Titan expedition record incomplete. "+err.Message);}
                                    }
                                }
                                catch(Exception badLink){
                                    Debug.LogWarning("Wayfarer power record unavailable. "+badLink.Message);
                                }
                            }
                            catch(Exception damaged){
                                Debug.LogWarning("Blackwater recovered the active manifest without its contract list. "+damaged.Message);
                                Array.Fill(s.Extras,-1);
                                var story=s.Parked[0];
                                Array.Clear(s.Parked,0,s.Parked.Length);
                                s.CargoPadId=s.WelcomeParcel=0;
                                s.Rotation=s.Claimed=0;
                                if(s.Job>=MissionControl.AssignmentCount){
                                    s.Extras[0]=s.Job;
                                    s.Parked[0]=story!=null && story.Job>0 && story.Job<MissionControl.AssignmentCount &&
                                        story.Stage is 0 or 1 or 5 ? story : new MissionState {Job=12};
                                }
                            }
                        }
                        if(s.StoryJob==MissionControl.WaterJob)WaterProduction.Progress=made;
                    }
                }
            }
            return s;
        }
        catch (Exception ex)
        {
            Reset();
            Debug.LogWarning("Blackwater could not restore the manifest. " + ex.Message);
            return new MissionState();
        }
    }
}
