using System;
using System.Collections.Generic;
using System.Reflection;
using Assets.Scripts;
using Assets.Scripts.Networking;
using LaunchPadBooster.Networking;

namespace KrakenMare;

// A join request names the current session. No client supplies cells or
// unlocks. The host echoes the session even for an empty initial chart.
public sealed class ChartJoin : INetworkMessage
{
    internal int Seed;
    internal long Session;
    internal bool Deep;
    public void Serialize(RocketBinaryWriter w){w.WriteInt32(Seed);w.WriteBoolean(Deep);w.WriteInt64(Session);}
    public void Deserialize(RocketBinaryReader r){Seed=r.ReadInt32();Deep=r.ReadBoolean();Session=r.ReadInt64();}
    public void Process(long sender)=>ChartSurvey.Request(this,sender);
}

public sealed class ChartDiscovery : INetworkMessage
{
    internal const int Capacity=48;
    internal int Seed,Total,Count;
    internal long Session;
    internal bool Deep,Upgrade;
    internal readonly int[] Index=new int[Capacity];
    internal readonly ulong[] Bits=new ulong[Capacity];
    public void Serialize(RocketBinaryWriter w)
    {
        w.WriteInt32(Seed);w.WriteBoolean(Deep);w.WriteInt64(Session);
        w.WriteInt32(Total);w.WriteBoolean(Upgrade);w.WriteByte((byte)Count);
        for(int i=0;i<Count;i++){
            w.WriteByte((byte)Index[i]);w.WriteByte((byte)(Index[i]>>8));w.WriteUInt64(Bits[i]);
        }
    }
    public void Deserialize(RocketBinaryReader r)
    {
        Seed=r.ReadInt32();Deep=r.ReadBoolean();Session=r.ReadInt64();
        Total=r.ReadInt32();Upgrade=r.ReadBoolean();Count=r.ReadByte();
        if(Count>Capacity)return;
        for(int i=0;i<Count;i++){
            Index[i]=r.ReadByte()|(r.ReadByte()<<8);Bits[i]=r.ReadUInt64();
        }
    }
    public void Process(long sender)=>ChartSurvey.Receive(this,sender);
}

internal static partial class ChartSurvey
{
    private static readonly FieldInfo HostField=typeof(NetworkManager).GetField("_hostId",BindingFlags.NonPublic|BindingFlags.Static);
    private static bool registered,accept;
    private static long host=-1,session;
    private static readonly object gate=new();
    private static readonly Dictionary<long,ChartJoin> requests=new();
    private static readonly Dictionary<Client,Peer> peers=new();
    private static readonly List<Client> removed=new();
    private sealed class Peer
    {
        internal int Sent=-1;
        internal long Session;
        internal float Retry;
    }
    private static readonly ulong[] incoming=new ulong[Words];
    private static int expected=-1;
    private static bool pending,upgrade;
    private static float ask;

    internal static void Register()
    {
        if(registered)return;
        if(HostField?.FieldType!=typeof(long))throw new MissingFieldException("NetworkManager._hostId");
        var mod=new LaunchPadBooster.Mod(Titan.Id+".chart","1");
        mod.Networking.RegisterMessage<ChartJoin>();
        mod.Networking.RegisterMessage<ChartDiscovery>();
        registered=true;
    }

    private static void ResetNetwork()
    {
        lock(gate){
            accept=pending=upgrade=false;
            requests.Clear();
            host=expected=-1;session=0;ask=0;
            Array.Clear(incoming,0,Words);
        }
        peers.Clear();removed.Clear();
    }

    internal static void Request(ChartJoin join,long sender)
    {
        lock(gate){
            if(!accept || sender==-1 || join.Session<=0 || join.Seed!=seed ||
               join.Deep!=(planet==Titan.Deep) || requests.Count>=128)return;
            requests[sender]=join;
        }
    }

    internal static void Receive(ChartDiscovery msg,long sender)
    {
        if(sender==-1 || msg.Count is <0 or >ChartDiscovery.Capacity || msg.Total is <0 or >Side*Side)return;
        for(int i=0;i<msg.Count;i++)if((uint)msg.Index[i]>=Words)return;
        lock(gate){
            if(sender!=host || msg.Session!=session || msg.Seed!=seed || msg.Deep!=(planet==Titan.Deep))return;
            for(int i=0;i<msg.Count;i++)incoming[msg.Index[i]]|=msg.Bits[i];
            upgrade|=msg.Upgrade;
            expected=Math.Max(expected,msg.Total);
            pending=true;
        }
    }

    private static void Sync(float now)
    {
        if(authority){
            if(NetworkManager.NetworkRole==NetworkRole.Server)Publish(now);
            return;
        }
        long sender=(long)HostField.GetValue(null);
        if(host!=-1 && host!=sender){Reset();return;}
        if(sender==-1)return;
        lock(gate){
            if(host==-1){host=sender;session=DateTime.UtcNow.Ticks;}
            if(pending){
                int old=population;
                for(int i=0;i<Words;i++){
                    Add(i,incoming[i]);
                    incoming[i]=0;
                }
                if(old!=population || upgrade && !DeepUnlocked)Revision++;
                DeepUnlocked|=upgrade;
                pending=false;
            }
            // A new delta must not restart the gap timer. Otherwise a crew
            // on the move could indefinitely defer a missing join chunk.
            if(expected==population){ask=0;return;}
            if(ask==0 && expected>=0)ask=now+3;
            if(now<ask)return;
            ask=now+3;
        }
        new ChartJoin{Seed=seed,Deep=planet==Titan.Deep,Session=session}.SendToHost();
    }

    private static void Publish(float now)
    {
        lock(gate){
            accept=true;
            foreach(var entry in requests){
                var client=Client.Find(entry.Key);
                if(client==null || client.IsHost || client.state!=ClientState.Ready)continue;
                if(peers.TryGetValue(client,out var peer) && now<peer.Retry)continue;
                peers[client]=new Peer{Session=entry.Value.Session,Retry=now+2};
            }
            requests.Clear();
        }
        foreach(var pair in peers){
            var client=pair.Key;
            if(client.state!=ClientState.Ready || client.IsHost || !NetworkBase.Clients.Contains(client)){
                removed.Add(client);continue;
            }
            var peer=pair.Value;
            if(peer.Sent==Revision)continue;
            try{
                Send(client,peer);
                peer.Sent=Revision;
            }catch(Exception ex){Warn(ex);}
        }
        foreach(var client in removed)peers.Remove(client);
        removed.Clear();
    }

    // A word contains 64 contiguous cells. Re-send only words changed since
    // this peer's last successful send. OR makes retries order-independent.
    private static void Send(Client client,Peer peer)
    {
        ChartDiscovery New()=>new(){Seed=seed,Deep=planet==Titan.Deep,Session=peer.Session,
            Total=population,Upgrade=DeepUnlocked};
        var msg=New();
        for(int i=0;i<Words;i++){
            if(explored[i]==0 || changedAt[i]<=peer.Sent)continue;
            if(msg.Count==ChartDiscovery.Capacity){msg.SendToClient(client);msg=New();}
            msg.Index[msg.Count]=i;
            msg.Bits[msg.Count++]=explored[i];
        }
        msg.SendToClient(client);
    }
}
