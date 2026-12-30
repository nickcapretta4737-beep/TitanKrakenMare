using System;
using System.Collections.Generic;
using System.Reflection;
using Assets.Scripts;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Inventory;
using Assets.Scripts.Networking;
using Assets.Scripts.Objects.Entities;
using LaunchPadBooster.Networking;
using UnityEngine;

namespace KrakenMare;

// Server snapshots describe a world-owned mission. Clients can request one
// action on a board, never specify a target, payload, reward or account.
internal sealed partial class MissionState
{
    internal readonly WayfarerState Link=new();
    internal int Job, Stage, Serial, CountA, CountB, Seed, Debrief;
    internal int WaterAt=MissionControl.WaterJob;
    internal BlackwaterMission.Crew Shelter;
    internal long Crate, Capsule, Rider;
    // Host-only identities for the current landing. A restored flight can
    // still identify its pad by surface, centre and elevation.
    internal long CargoPadId, WelcomeParcel;
    internal long Chip, Scanner;
    internal bool Recording;
    internal Vector3 Anchor;
    internal int Scanned;
    internal bool Supplied;
    internal string Surface = "", Note = "";
    internal double Start;
    internal Vector3 Point;
    internal bool ManifestReady;

    public void Serialize(RocketBinaryWriter w)
    {
        w.WriteInt32(Seed); w.WriteInt32(Job); w.WriteInt32(Stage); w.WriteInt32(Serial);
        w.WriteVector3(Point); w.WriteInt64(BitConverter.DoubleToInt64Bits(Start));
        w.WriteInt64(Crate); w.WriteString(Surface); w.WriteString(Note);
        w.WriteInt32(CountA); w.WriteInt32(CountB); w.WriteBoolean(ManifestReady);
        w.WriteInt64(Capsule); w.WriteInt64(Rider);
        w.WriteInt32(Debrief); w.WriteInt32(WaterAt); w.WriteInt32((int)Shelter);
        if (MissionControl.Jobs[Job].Site!=null)
        {
            w.WriteInt64(Chip); w.WriteInt32(Scanned);
            w.WriteInt64(Scanner); w.WriteBoolean(Recording);
        }
        WriteRoster(w);
        w.WriteBoolean(EarlierHarvest);
        w.WriteInt32(ReserveAt);
        Link.Write(w);
        Expedition.Write(w);
        Blackout.Write(w);
    }

    public void Deserialize(RocketBinaryReader r)
    {
        Seed=r.ReadInt32(); Job=r.ReadInt32(); Stage=r.ReadInt32(); Serial=r.ReadInt32();
        Point=r.ReadVector3(); Start=BitConverter.Int64BitsToDouble(r.ReadInt64());
        Crate=r.ReadInt64(); Surface=r.ReadString(); Note=r.ReadString();
        CountA=r.ReadInt32(); CountB=r.ReadInt32(); ManifestReady=r.ReadBoolean();
        Capsule=r.ReadInt64(); Rider=r.ReadInt64();
        Debrief=r.ReadInt32(); WaterAt=r.ReadInt32(); Shelter=(BlackwaterMission.Crew)r.ReadInt32();
        if (Job>=0 && Job<MissionControl.Jobs.Length && MissionControl.Jobs[Job].Site!=null)
        {
            Chip=r.ReadInt64(); Scanned=r.ReadInt32();
            Scanner=r.ReadInt64(); Recording=r.ReadBoolean();
        }
        ReadRoster(r);
        EarlierHarvest=r.ReadBoolean();
        ReserveAt=r.ReadInt32();
        hasHabOrder=true;
        Link.Read(r);
        Expedition.Read(r);
        Blackout.Read(r);
    }

}

// V5 tells clients when the older habitat order already credited the harvest.
// V6 adds the independent Wayfarer link and its live power meter.
// V7 records the crew’s battery assignment slot.
// V8 carries the crew archive, research and independent Blackout operation.
public sealed class MissionSnapshotV8 : INetworkMessage
{
    internal MissionState State;
    public void Serialize(RocketBinaryWriter w) => State.Serialize(w);
    public void Deserialize(RocketBinaryReader r)
    {
        State=new MissionState();
        State.Deserialize(r);
    }
    public void Process(long clientId) => MissionLink.Receive(State,clientId);
}

public sealed class MissionIntent : INetworkMessage
{
    internal int Action, Serial, Seed;
    internal long Board;
    internal const int ShipFromVending=6, Purchase=8;
    internal long Order,Card;
    internal string[] Offers;
    internal int[] Counts;
    internal int Quote;
    public void Serialize(RocketBinaryWriter w)
    {
        w.WriteInt32(Seed); w.WriteInt64(Board); w.WriteInt32(Action); w.WriteInt32(Serial);
        if(Action!=Purchase)return;
        w.WriteInt64(Order); w.WriteInt64(Card); w.WriteInt32(Quote); w.WriteInt32(Offers.Length);
        for(int i=0;i<Offers.Length;i++){ w.WriteString(Offers[i]); w.WriteInt32(Counts[i]); }
    }
    public void Deserialize(RocketBinaryReader r)
    {
        Seed=r.ReadInt32(); Board=r.ReadInt64(); Action=r.ReadInt32(); Serial=r.ReadInt32();
        if(Action!=Purchase)return;
        Order=r.ReadInt64(); Card=r.ReadInt64(); Quote=r.ReadInt32();
        int n=r.ReadInt32();
        if(n is <1 or >TitanStore.MaxLots){ Order=0; return; }
        Offers=new string[n]; Counts=new int[n];
        for(int i=0;i<n;i++){ Offers[i]=r.ReadString(); Counts[i]=r.ReadInt32(); }
    }
    public void Process(long clientId) => MissionLink.Route(this,clientId);
}

public sealed class StoreReceipt : INetworkMessage
{
    internal const int Rejected=0, Inbound=1, Delivered=2;
    internal int Result;
    internal long Order;
    internal string Message;
    public void Serialize(RocketBinaryWriter w) { w.WriteInt64(Order); w.WriteInt32(Result); w.WriteString(Message); }
    public void Deserialize(RocketBinaryReader r) { Order=r.ReadInt64(); Result=r.ReadInt32(); Message=r.ReadString(); }
    public void Process(long clientId) => MissionLink.Receive(this,clientId);
}

internal static class MissionLink
{
    private static readonly FieldInfo Connection = typeof(NetworkManager).GetField("_hostId",BindingFlags.Static|BindingFlags.NonPublic);
    private static readonly Queue<(long Sender, MissionIntent Intent)> inbox = new();
    private static readonly Dictionary<ulong,float> cooldown = new();
    private static long host = -1;
    private static bool accepting, registered;
    private static float next;
    internal static void Refresh()=>next=0;
    private static int serial = -1;
    private static MissionState pending;
    private static StoreReceipt receipt;
    private static StoreTraffic traffic;
    internal static MissionState Remote { get; private set; }

    internal static void Register()
    {
        if (registered) return;
        var mod = new LaunchPadBooster.Mod(Titan.Id + ".missions", "5");
        mod.Networking.RegisterMessage<MissionSnapshotV8>();
        mod.Networking.RegisterMessage<MissionIntent>();
        mod.Networking.RegisterMessage<StoreReceipt>();
        mod.Networking.RegisterMessage<StoreTraffic>();
        registered = true;
    }

    internal static void Reset()
    {
        lock (inbox) { inbox.Clear(); accepting=false; host=-1; pending=null; receipt=null; traffic=null; }
        TitanStore.Reset();
        cooldown.Clear(); next=0; serial=-1; Remote=null;
    }

    internal static void Request(long board, int action, int revision)
    {
        var intent = new MissionIntent {Seed=WorldManager.Seed,Board=board,Action=action,Serial=revision};
        Send(intent);
    }

    internal static void Send(MissionIntent intent)
    {
        if (GameManager.RunSimulation) Run(intent,InventoryManager.ParentHuman);
        else if (registered) intent.SendToHost();
    }

    internal static void Receive(StoreReceipt value,long sender)
    {
        if(sender==-1 || value.Result is <0 or >2 || value.Message is not {Length:>0 and <=180}) return;
        lock(inbox) if(sender==host) receipt=value;
    }

    internal static void Receive(StoreTraffic value,long sender)
    {
        if(sender==-1 || value.Phase is not (0 or 2 or 3 or 4) || !double.IsFinite(value.Start) ||
            !float.IsFinite(value.Point.sqrMagnitude) || value.Surface is not {Length:<=32}) return;
        lock(inbox) if(sender==host && (traffic==null || value.Revision>=traffic.Revision))traffic=value;
    }

    internal static void Reply(Client client,StoreReceipt value)
    {
        if(client==null) TitanStore.Receive(value);
        else try { value.SendToClient(client); }
        catch(Exception e){ Debug.LogWarning("Titan receipt unavailable. "+e.Message); }
    }

    internal static void Receive(MissionState value, long sender)
    {
        if (sender == -1 || !MissionControl.ValidPhase(value.Job,value.Stage) || !value.ValidRoster() || !value.Link.ValidSnapshot() ||
            !value.Expedition.ValidSnapshot() || !value.Blackout.ValidSnapshot() ||
            value.Note == null || value.Note.Length > 200 || value.Debrief < -1 ||
            value.Debrief > MissionControl.Jobs.Length || value.WaterAt is <5 or >MissionControl.WaterJob ||
            value.Surface == null || value.Surface.Length > 32 || !double.IsFinite(value.Start) ||
            !float.IsFinite(value.Point.sqrMagnitude)) return;
        lock (inbox) if (sender==host) pending=value;
    }

    internal static void Route(MissionIntent intent, long sender)
    {
        if (sender == -1 || intent.Board == 0 ||
            intent.Action is not (1 or 2 or 5 or 7 or MissionIntent.ShipFromVending or MissionIntent.Purchase or >=10 and <=28
                or WayfarerState.Connect or WayfarerState.Disconnect or >=160 and <=167 or >=180 and <=189 or >=200 and <=223)) return;
        lock (inbox) if (accepting && inbox.Count < 64) inbox.Enqueue((sender,intent));
    }

    private static void Run(MissionIntent intent, Human player,Client buyer=null)
    {
        bool order=intent.Action==MissionIntent.Purchase;
        if (!GameManager.RunSimulation || WorldManager.IsGamePaused ||
            GameManager.GameState != GameState.Running || intent.Seed!=WorldManager.Seed ||
            (!order && (!MissionControl.Story || intent.Serial != MissionControl.Host?.Serial)) ||
            !player || player.IsDead || player.IsBeingDestroyed ||
            !MissionBoard.IsReady(intent.Board,out Vector3 origin,player) ||
            !WorldManager.HasGravityAtHeight(player.Position.y) || player.Position.y>=1500 ||
            (origin-player.CenterPosition).sqrMagnitude>Assets.Scripts.Objects.Electrical.Computer.GRAPHICS_RAYCAST_SQR_RANGE)
        {
            if(order && intent.Order>0)Reply(buyer,new StoreReceipt{Order=intent.Order,Message="Return to a powered mission computer to order."});
            return;
        }
        ulong id=player.OwnerClientId;
        bool waiting=cooldown.TryGetValue(id,out float time) && time>Time.unscaledTime;
        if (order)
        {
            if (intent.Order<=0)return;
            var result=new StoreReceipt{Order=intent.Order,Message="Wait a moment before placing another order."};
            if (!waiting)
            {
                cooldown[id]=Time.unscaledTime+.65f;
                try { result=StoreFlight.Dispatch(player,buyer,intent,origin); }
                catch(Exception e)
                {
                    Debug.LogWarning("Titan store could not schedule delivery. "+e.Message);
                    result.Message="Dispatch unavailable. No charge.";
                }
            }
            Reply(buyer,result);
            return;
        }
        if (waiting) return;
        cooldown[id]=Time.unscaledTime+.65f;
        MissionControl.Act(intent.Action,origin,player);
    }

    internal static void Tick()
    {
        if (!registered) return;
        if (!GameManager.RunSimulation)
        {
            lock (inbox)
            {
                host=Connection?.GetValue(null) is long sender ? sender : -1;
                if (receipt!=null) { TitanStore.Receive(receipt); receipt=null; }
                if (traffic!=null) { StoreFlight.Sync(traffic); traffic=null; }
                if (pending!=null && pending.Seed==WorldManager.Seed && (Remote==null || pending.Serial>=Remote.Serial))
                    Remote=pending;
                pending=null;
            }
            return;
        }
        if (NetworkManager.NetworkRole!=NetworkRole.Server) return;
        for(int i=0;i<8;i++)
        {
            (long Sender,MissionIntent Intent) request;
            lock(inbox)
            {
                accepting=true;
                if(inbox.Count==0) break;
                request=inbox.Dequeue();
            }
            Client client=Client.Find(request.Sender);
            if(client==null||client.state!=ClientState.Ready||client.IsHost)continue;
            foreach(var human in Human.AllHumans)
                if(human && human.OwnerClientId==client.ClientId && human.OrganBrain?.IsOnline==true && !human.IsDead)
                {Run(request.Intent,human,client); break;}
        }
        var state=MissionControl.Host;
        if(state==null || (state.Serial==serial && Time.unscaledTime<next)) return;
        serial=state.Serial;
        next=Time.unscaledTime+(state.Stage is 2 or 3 or 4 || state.Recording || state.Scanned>0 || state.Link.Armed ? 1f:3f);
        state.Seed=WorldManager.Seed;
        var snapshot=new MissionSnapshotV8 { State=state };
        foreach(Client client in NetworkBase.Clients)
            if(client!=null && !client.IsHost && client.state==ClientState.Ready)
                try {snapshot.SendToClient(client);}
                catch(Exception e) { Debug.LogWarning("Blackwater status update skipped. "+e.Message); }
    }
}
