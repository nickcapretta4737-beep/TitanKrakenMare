using System;
using Assets.Scripts;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Networking;
using LaunchPadBooster.Networking;
using UnityEngine;

namespace KrakenMare;

// Cosmetic only. Neither receiving a victory nor replaying a warning
// can change the assault state, grant credits or call another hunter.
public sealed class BlackwaterHuntReport : INetworkMessage
{
    internal int Seed;
    internal bool Deep;
    internal long Sequence;
    internal HuntNotice Notice;
    internal Vector3 Point;
    internal double Seconds,Lead;

    public void Serialize(RocketBinaryWriter w)
    {
        w.WriteInt32(Seed);w.WriteBoolean(Deep);w.WriteInt64(Sequence);
        w.WriteInt32((int)Notice);w.WriteVector3(Point);
        w.WriteInt64(BitConverter.DoubleToInt64Bits(Seconds));
        w.WriteInt64(BitConverter.DoubleToInt64Bits(Lead));
    }

    public void Deserialize(RocketBinaryReader r)
    {
        Seed=r.ReadInt32();Deep=r.ReadBoolean();Sequence=r.ReadInt64();
        Notice=(HuntNotice)r.ReadInt32();Point=r.ReadVector3();
        Seconds=BitConverter.Int64BitsToDouble(r.ReadInt64());
        Lead=BitConverter.Int64BitsToDouble(r.ReadInt64());
    }

    public void Process(long sender) => AlienLink.ReceiveReport(this,sender);
}

internal static partial class AlienLink
{
    private static readonly HuntBulletins reports=new();
    private static long noticeSequence;

    internal static void Advise(HuntNotice notice,Vector3 point,double secondsLeft=0)
    {
        if(!GameManager.RunSimulation || NetworkManager.IsClient)return;
        var report=new BlackwaterHuntReport{
            Seed=WorldManager.Seed,Deep=WorldManager.CurrentWorldId==Titan.Deep,
            Sequence=++noticeSequence,Notice=notice,Point=point,Seconds=Titan.SurfaceTime,Lead=secondsLeft
        };
        if(!GameManager.IsBatchMode && !Application.isBatchMode)
            lock(inbox)reports.Receive(report.Sequence,notice,point,report.Seconds,secondsLeft);
        if(!registered || !NetworkManager.IsServer)return;
        foreach(Client client in NetworkBase.Clients)
            if(client!=null && !client.IsHost && client.state==ClientState.Ready)
                try{report.SendToClient(client);}catch(Exception ex){AlienDirector.Warn(ex);}
    }

    internal static void ReceiveReport(BlackwaterHuntReport report,long sender)
    {
        lock(inbox){
            if(sender==-1 || sender!=host || report.Seed!=seed || report.Deep!=deep)return;
            reports.Receive(report.Sequence,report.Notice,report.Point,report.Seconds,report.Lead);
        }
    }

    internal static HuntNotice TakeReport(Vector3 listener,out double deadline,out Vector3 point)
    {
        lock(inbox)return reports.Take(Titan.SurfaceTime,listener,out deadline,out point);
    }

    internal static void CallInDistance(double now,bool hold)
    {
        int call;
        Vector3 point;
        lock(inbox)call=reports.DistantCall(now,out point);
        if(AlienCalls.Warning(call,point,hold) && call>0)
            lock(inbox)reports.Heard(call);
    }
}
