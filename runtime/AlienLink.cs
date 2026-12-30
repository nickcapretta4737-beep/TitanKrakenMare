using System;
using System.Collections.Generic;
using System.Reflection;
using Assets.Scripts;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Networking;
using LaunchPadBooster.Networking;
using UnityEngine;
using Stopwatch=System.Diagnostics.Stopwatch;

namespace KrakenMare;

// Host-to-client only. An empty slot is an explicit removal, and the
// sequence number prevents a late motion update from reviving a dead animal.
public sealed class AlienFrameV2 : INetworkMessage
{
    internal long Sequence;
    internal int Seed, Slot, Serial, Kind, Wounds;
    internal bool Deep;
    internal float Speed, Burrow, Attack, Death, Gait;
    internal bool Howling;
    internal float LeapPhase;
    internal long Held;
    internal int AcidId;
    internal Vector3 AcidPoint,AcidVelocity;
    internal Vector3 Feet, Forward, Blood, Normal;
    public void Serialize(RocketBinaryWriter w)
    {
        w.WriteInt64(Sequence);w.WriteInt32(Seed);w.WriteBoolean(Deep);
        w.WriteInt32(Slot);w.WriteInt32(Serial);
        if(Serial==0)return;
        w.WriteInt32(Kind);w.WriteInt32(Wounds);
        w.WriteVector3(Feet);w.WriteVector3(Forward);
        w.WriteSingle(Speed);w.WriteSingle(Burrow);w.WriteSingle(Attack);w.WriteSingle(Death);w.WriteSingle(Gait);
        w.WriteBoolean(Howling);w.WriteSingle(LeapPhase);
        if(Wounds>0){w.WriteVector3(Blood);w.WriteVector3(Normal);}
        if(Kind==AlienRules.Flyer){
            w.WriteInt64(Held);w.WriteInt32(AcidId);
            if(AcidId!=0){w.WriteVector3(AcidPoint);w.WriteVector3(AcidVelocity);}
        }
    }
    public void Deserialize(RocketBinaryReader r)
    {
        Sequence=r.ReadInt64();Seed=r.ReadInt32();Deep=r.ReadBoolean();
        Slot=r.ReadInt32();Serial=r.ReadInt32();
        if(Serial==0)return;
        Kind=r.ReadInt32();Wounds=r.ReadInt32();
        Feet=r.ReadVector3();Forward=r.ReadVector3();
        Speed=r.ReadSingle();Burrow=r.ReadSingle();Attack=r.ReadSingle();Death=r.ReadSingle();Gait=r.ReadSingle();
        Howling=r.ReadBoolean();LeapPhase=r.ReadSingle();
        if(Wounds>0){Blood=r.ReadVector3();Normal=r.ReadVector3();}
        if(Kind==AlienRules.Flyer){
            Held=r.ReadInt64();AcidId=r.ReadInt32();
            if(AcidId!=0){AcidPoint=r.ReadVector3();AcidVelocity=r.ReadVector3();}
        }
    }
    public void Process(long clientId) => AlienLink.Receive(this,clientId);
}

// A kill cannot be inferred from a missing actor or a timed-out motion
// update. Only the host publishes a completed defense, once per pack.
public sealed class BlackwaterHowlVictory : INetworkMessage
{
    internal int Seed;
    internal bool Deep;
    internal double Seconds;
    internal long Shooter;
    internal Vector3 Point;
    public void Serialize(RocketBinaryWriter w)
    {
        w.WriteInt32(Seed);w.WriteBoolean(Deep);
        w.WriteInt64(BitConverter.DoubleToInt64Bits(Seconds));
        w.WriteInt64(Shooter);w.WriteVector3(Point);
    }
    public void Deserialize(RocketBinaryReader r)
    {
        Seed=r.ReadInt32();Deep=r.ReadBoolean();
        Seconds=BitConverter.Int64BitsToDouble(r.ReadInt64());
        Shooter=r.ReadInt64();Point=r.ReadVector3();
    }
    public void Process(long sender)=>AlienLink.ReceiveVictory(this,sender);
}

// A single cosmetic event per confirmed impact, sent by the host only.
public sealed class BlackwaterImpact : INetworkMessage
{
    internal Vector3 Point, Direction;
    internal int Seed;
    internal bool Deep;
    public void Serialize(RocketBinaryWriter w)
    {w.WriteInt32(Seed);w.WriteBoolean(Deep);w.WriteVector3(Point);w.WriteVector3(Direction);}
    public void Deserialize(RocketBinaryReader r)
    {Seed=r.ReadInt32();Deep=r.ReadBoolean();Point=r.ReadVector3();Direction=r.ReadVector3();}
    public void Process(long sender)=>AlienLink.ReceiveImpact(this,sender);
}

// One bounded path per shot, with only the host deciding where it lands.
public sealed class BlackwaterArc : INetworkMessage
{
    internal readonly Vector3[] Points=new Vector3[5];
    internal Vector3 Origin;
    internal int Seed, Count;
    internal long Gun;
    internal bool Deep, Heavy;
    public BlackwaterArc(){}
    internal BlackwaterArc(Vector3 origin,Vector3 hit,bool heavy,long gun)
    {
        Origin=origin;Points[0]=hit;Count=1;Heavy=heavy;Gun=gun;
        Deep=WorldManager.CurrentWorldId==Titan.Deep;Seed=WorldManager.Seed;
    }
    public void Serialize(RocketBinaryWriter w)
    {
        w.WriteInt32(Seed);w.WriteBoolean(Deep);w.WriteBoolean(Heavy);w.WriteInt64(Gun);
        w.WriteVector3(Origin);w.WriteInt32(Count);
        for(int i=0;i<Count;i++)w.WriteVector3(Points[i]);
    }
    public void Deserialize(RocketBinaryReader r)
    {
        Seed=r.ReadInt32();Deep=r.ReadBoolean();Heavy=r.ReadBoolean();Gun=r.ReadInt64();
        Origin=r.ReadVector3();Count=r.ReadInt32();
        if(Count is <1 or >5){Count=0;return;}
        for(int i=0;i<Count;i++)Points[i]=r.ReadVector3();
    }
    public void Process(long sender)=>AlienLink.ReceiveArc(this,sender);
}

internal static partial class AlienLink
{
    private static readonly FieldInfo Host=typeof(NetworkManager).GetField("_hostId",BindingFlags.NonPublic|BindingFlags.Static);
    private static readonly AlienFrameV2[] inbox=new AlienFrameV2[AlienRules.SnapshotSlots];
    private static readonly Queue<BlackwaterImpact> impacts=new();
    private static readonly Queue<BlackwaterArc> arcs=new();
    private static readonly Queue<(BlackwaterTrace Shot,long Received)> traces=new();
    private static readonly long[] seenTraces=new long[64];
    private static long traceSequence,latestTrace;
    private static readonly long[] newest=new long[AlienRules.SnapshotSlots];
    private static bool registered;
    private static long host=-1, sequence;
    private static int seed;
    private static bool deep;
    private static BlackwaterHowlVictory victory;
    private static double latestVictory=-1;

    internal static void Register()
    {
        if(registered)return;
        var mod=new LaunchPadBooster.Mod(Titan.Id+".wildlife","2");
        mod.Networking.RegisterMessage<AlienFrameV2>();
        mod.Networking.RegisterMessage<BlackwaterWeaponAction>();
        mod.Networking.RegisterMessage<BlackwaterImpact>();
        mod.Networking.RegisterMessage<RescuePulse>();
        mod.Networking.RegisterMessage<RescueRequest>();
        mod.Networking.RegisterMessage<BlackwaterArc>();
        mod.Networking.RegisterMessage<BlackwaterTrace>();
        mod.Networking.RegisterMessage<BlackwaterHowlVictory>();
        mod.Networking.RegisterMessage<BlackwaterGrind>();
        mod.Networking.RegisterMessage<BlackwaterHuntReport>();
        mod.Networking.RegisterMessage<BandageRequest>();
        mod.Networking.RegisterMessage<AuroraFlush>();
        registered=true;
    }
    internal static bool Trusted(long sender,int worldSeed,bool isDeep)
    {
        lock(inbox)return sender!=-1 && sender==host && worldSeed==seed && isDeep==deep;
    }

    internal static void Reset()
    {
        lock(inbox){
            host=-1;
            impacts.Clear();
            arcs.Clear();
            traces.Clear();
            latestTrace=0;
            victory=null;
            latestVictory=-1;
            reports.Reset();
            Array.Clear(seenTraces,0,seenTraces.Length);
            Array.Clear(inbox,0,inbox.Length);
            Array.Clear(newest,0,newest.Length);
        }
        AlienArcEffects.Reset();
        AlienTracers.Reset();
        AlienCalls.EndWarning();
    }

    internal static void HowlVictory(Vector3 point,long shooter)
    {
        if(!GameManager.RunSimulation || NetworkManager.IsClient)return;
        var won=new BlackwaterHowlVictory{Point=point,Shooter=shooter,Seconds=Titan.SurfaceTime,
            Deep=WorldManager.CurrentWorldId==Titan.Deep,Seed=WorldManager.Seed};
        if(!GameManager.IsBatchMode && !Application.isBatchMode)lock(inbox)victory=won;
        if(!registered || !NetworkManager.IsServer)return;
        foreach(Client client in NetworkBase.Clients)
            if(client!=null && !client.IsHost && client.state==ClientState.Ready)
                try{won.SendToClient(client);}catch(Exception ex){AlienDirector.Warn(ex);}
    }

    internal static void ReceiveVictory(BlackwaterHowlVictory won,long sender)
    {
        if(sender==-1 || !double.IsFinite(won.Seconds) || won.Seconds<0 ||
           won.Shooter<0 || !(won.Point.sqrMagnitude<5e7f))return;
        lock(inbox){
            if(sender!=host || won.Seed!=seed || won.Deep!=deep || won.Seconds<=latestVictory)return;
            latestVictory=won.Seconds;
            victory=won;
        }
    }

    internal static bool TakeHowlVictory(long listener,Vector3 point)
    {
        BlackwaterHowlVictory won;
        lock(inbox){won=victory;victory=null;}
        // Include a rifle user firing from beyond the normal hearing radius.
        return won!=null && Math.Abs(Titan.SurfaceTime-won.Seconds)<5d &&
            ((won.Shooter>0 && won.Shooter==listener) ||
             (point-won.Point).sqrMagnitude<AlienRules.HowlRange*AlienRules.HowlRange);
    }

    internal static void SendTrace(BlackwaterTrace shot)
    {
        if(!GameManager.RunSimulation || NetworkManager.IsClient)return;
        shot.Sequence=++traceSequence;
        if(!GameManager.IsBatchMode && !Application.isBatchMode)AlienTracers.Emit(shot);
        if(!registered || !NetworkManager.IsServer)return;
        foreach(Client client in NetworkBase.Clients)
            if(client!=null && !client.IsHost && client.state==ClientState.Ready)
                try{shot.SendToClient(client);}catch(Exception ex){AlienDirector.Warn(ex);}
    }
    internal static void ReceiveTrace(BlackwaterTrace shot,long sender)
    {
        if(sender==-1 || shot.Sequence<=0 || !shot.Valid())return;
        lock(inbox)
        {
            if(sender!=host || shot.Seed!=seed || shot.Deep!=deep ||
                shot.Sequence<=latestTrace-seenTraces.Length)return;
            // Different shooters can arrive out of order. Suppress only a
            // duplicate or a packet outside the small replay window.
            int index=(int)(shot.Sequence%seenTraces.Length);
            if(seenTraces[index]==shot.Sequence)return;
            latestTrace=Math.Max(latestTrace,shot.Sequence);
            seenTraces[index]=shot.Sequence;
            if(traces.Count>=32)traces.Dequeue();
            traces.Enqueue((shot,Stopwatch.GetTimestamp()));
        }
    }

    private static void ShowTraces()
    {
        if(NetworkManager.IsClient)for(int i=0;i<32;i++)
        {
            (BlackwaterTrace Shot,long Received) entry;
            lock(inbox)
            {
                if(traces.Count==0)break;
                entry=traces.Dequeue();
            }
            // The shared surface clock rejects late network traffic. The
            // monotonic arrival time also catches a stalled or paused client.
            if(Stopwatch.GetTimestamp()-entry.Received>Stopwatch.Frequency/4 ||
                Math.Abs(Titan.SurfaceTime-entry.Shot.Seconds)>1d)continue;
            AlienTracers.Emit(entry.Shot);
        }
        AlienTracers.Draw();
    }
    internal static void Arc(Vector3 origin,Vector3 hit,bool heavy,long gunId=0) =>
        SendArc(new BlackwaterArc(origin,hit,heavy,gunId));

    internal static void SendArc(BlackwaterArc path)
    {
        if(!GameManager.RunSimulation || NetworkManager.IsClient)return;
        if(!GameManager.IsBatchMode && !Application.isBatchMode)AlienArcEffects.Emit(path);
        if(!registered || !NetworkManager.IsServer)return;
        foreach(Client client in NetworkBase.Clients)
            if(client!=null && !client.IsHost && client.state==ClientState.Ready)
                try{path.SendToClient(client);}catch(Exception ex){AlienDirector.Warn(ex);}
    }
    internal static void ReceiveArc(BlackwaterArc path,long sender)
    {
        if(sender==-1 || path.Count is <1 or >5 || !(path.Origin.sqrMagnitude<5e7f))return;
        for(int i=0;i<path.Count;i++)
            if(!(path.Points[i].sqrMagnitude<5e7f))return;
        lock(inbox)if(sender==host && path.Seed==seed && path.Deep==deep && arcs.Count<32)arcs.Enqueue(path);
    }
    internal static void Splash(Vector3 point,Vector3 direction)
    {
        if(!GameManager.RunSimulation || NetworkManager.IsClient)return;
        if(!GameManager.IsBatchMode && !Application.isBatchMode)AlienSplash.Emit(point,direction);
        if(!registered || !NetworkManager.IsServer)return;
        var impact=new BlackwaterImpact{Point=point,Direction=direction,Seed=WorldManager.Seed,
            Deep=WorldManager.CurrentWorldId==Titan.Deep};
        foreach(Client client in NetworkBase.Clients)
            if(client!=null && !client.IsHost && client.state==ClientState.Ready)
                try{impact.SendToClient(client);}catch(Exception ex){AlienDirector.Warn(ex);}
    }
    internal static void ReceiveImpact(BlackwaterImpact impact,long sender)
    {
        if(sender==-1 || !(impact.Point.sqrMagnitude<5e7f) ||
           !(impact.Direction.sqrMagnitude is >.98f and <1.02f) || impact.Direction.y>=0f)return;
        lock(inbox)if(sender==host && impact.Seed==seed && impact.Deep==deep && impacts.Count<32)
            impacts.Enqueue(impact);
    }
    internal static void ShowImpacts()
    {
        ShowTraces();
        if(NetworkManager.IsClient)for(int i=0;i<32;i++){
            BlackwaterArc path;
            lock(inbox){
                if(arcs.Count==0)break;
                path=arcs.Dequeue();
            }
            AlienArcEffects.Emit(path);
        }
        AlienArcEffects.Draw();
        if(!NetworkManager.IsClient)return;
        for(int i=0;i<32;i++){
            BlackwaterImpact hit;
            lock(inbox){
                if(impacts.Count==0)return;
                hit=impacts.Dequeue();
            }
            AlienSplash.Emit(hit.Point,hit.Direction);
        }
    }
    internal static void Listen()
    {
        long sender=Host?.GetValue(null) is long id ? id : -1;
        if(sender==host && seed==WorldManager.Seed && deep==(WorldManager.CurrentWorldId==Titan.Deep))return;
        Reset();
        lock(inbox){
            seed=WorldManager.Seed;
            deep=WorldManager.CurrentWorldId==Titan.Deep;
            host=sender;
        }
    }
    internal static void Receive(AlienFrameV2 a,long sender)
    {
        if(a.Kind==AlienRules.Flyer && (!(a.AcidPoint.sqrMagnitude<5e7f) ||
           !(a.AcidVelocity.sqrMagnitude<1600f) || a.AcidId==int.MinValue))return;
        if(sender==-1 || a.Sequence<=0 || (uint)a.Slot>=AlienRules.SnapshotSlots || a.Serial<0 ||
            (a.Serial>0 && ((uint)a.Kind>=AlienRules.KindCount || !AlienRules.FitsSlot(a.Kind,a.Slot) || !(a.LeapPhase is >=0 and <=1) ||
            // At the edge of shotgun range a wound can take just one HP.
            // Allow the final hit and death pose even after many glancing hits.
            (uint)a.Wounds>AlienRules.Health(a.Kind) ||
            !(a.Feet.sqrMagnitude<5e7f) ||
            !(a.Forward.sqrMagnitude is >.9f and <1.1f) || !(a.Speed is >=0 and <20) || !(a.Gait is >=0 and <5000) ||
            !(a.Burrow is >=0 and <=1) || !(a.Attack is >=0 and <=1) || !(a.Death is >=0 and <=1) ||
            !(a.Blood.sqrMagnitude<5e7f) || !(a.Normal.sqrMagnitude<1.1f))))return;
        lock(inbox){
            if(sender!=host || a.Seed!=seed || a.Deep!=deep || a.Sequence<=newest[a.Slot])return;
            newest[a.Slot]=a.Sequence;
            inbox[a.Slot]=a;
        }
    }
    internal static AlienFrameV2 Take(int i)
    {
        lock(inbox){
            var a=inbox[i];inbox[i]=null;return a;
        }
    }
    internal static void Send(int slot,AlienHunter h)
    {
        if(!registered || NetworkManager.NetworkRole!=NetworkRole.Server || !GameManager.RunSimulation)return;
        var a=new AlienFrameV2 {Sequence=++sequence,Slot=slot,Seed=WorldManager.Seed,Deep=WorldManager.CurrentWorldId==Titan.Deep};
        if(h!=null){
            a.Serial=h.Serial;a.Kind=h.Kind;a.Wounds=h.Wounds;
            a.Feet=h.Feet;a.Forward=h.Forward;a.Speed=h.Speed;a.Gait=h.Gait;
            a.Howling=h.Howling;a.LeapPhase=h.LeapPhase;
            if(h.Kind==AlienRules.Flyer){
                a.Held=h.Health>0?h.Held:0;
                a.AcidId=h.AcidId;
                a.AcidPoint=h.AcidPoint;
                a.AcidVelocity=h.AcidVelocity;
            }
            a.Burrow=h.Burrow;a.Attack=h.Attack;a.Death=h.Death;
            a.Blood=h.Blood;a.Normal=h.Normal;
        }
        foreach(Client client in NetworkBase.Clients)
            if(client!=null && !client.IsHost && client.state==ClientState.Ready)
                try{a.SendToClient(client);}catch(Exception ex){AlienDirector.Warn(ex);}
    }
}
