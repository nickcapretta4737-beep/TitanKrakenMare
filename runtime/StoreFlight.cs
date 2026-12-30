using System;
using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.Networking;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Entities;
using LaunchPadBooster.Networking;
using UnityEngine;

namespace KrakenMare;

// Everyone sees the same approach. Only the purchaser gets a receipt.
public sealed class StoreTraffic : INetworkMessage
{
    internal int Seed, Revision, Phase;
    internal double Start;
    internal Vector3 Point;
    internal string Surface;
    internal bool Unloaded;
    public void Serialize(RocketBinaryWriter w)
    {
        w.WriteInt32(Seed); w.WriteInt32(Revision); w.WriteInt32(Phase);
        w.WriteInt64(BitConverter.DoubleToInt64Bits(Start)); w.WriteVector3(Point);
        w.WriteString(Surface); w.WriteBoolean(Unloaded);
    }
    public void Deserialize(RocketBinaryReader r)
    {
        Seed=r.ReadInt32(); Revision=r.ReadInt32(); Phase=r.ReadInt32();
        Start=BitConverter.Int64BitsToDouble(r.ReadInt64()); Point=r.ReadVector3();
        Surface=r.ReadString(); Unloaded=r.ReadBoolean();
    }
    public void Process(long sender)=>MissionLink.Receive(this,sender);
}

internal static class StoreFlight
{
    private const int Inbound=2, Landed=3, Departing=4;
    private const double UnloadSeconds=5;
    private static readonly HashSet<(ulong,long)> dispatched=new();
    private static int revision, announced;
    private static float rebroadcast;
    private static Human buyer;
    private static ulong owner;
    private static Client recipient;
    private static MissionIntent request;
    internal static MissionState Current {get;private set;}

    internal static string Status
    {
        get
        {
            var s=Current;
            if(s==null)return null;
            int eta=(int)Math.Max(0,Math.Ceiling(s.Start+MissionControl.ApproachSeconds-Titan.SurfaceTime));
            string flight=s.Stage switch
            {
                Inbound=>$"Inbound in {eta} s",
                Landed=>"Green crate unloaded",
                _=>s.ManifestReady ? "Departing" : "Approach aborted"
            };
            return $"{flight}  •  {s.Surface}  •  X {s.Point.x:F0}, Z {s.Point.z:F0}";
        }
    }

    internal static void Reset()
    {
        // No inventory or currency is reserved in flight. On world unload
        // an unpaid approach lapses. Landed crates save as ordinary cargo.
        Current=null; request=null; buyer=null; recipient=null; owner=0;
        dispatched.Clear();
        revision=announced=0; rebroadcast=0;
    }

    internal static StoreReceipt Dispatch(Human player,Client client,MissionIntent order,Vector3 board)
    {
        StoreReceipt Decline(string message)=>new(){Order=order.Order,Message=message};
        if(!GameManager.RunSimulation || NetworkManager.IsClient || !player || player.Unconscious)
            return Decline("Store unavailable.");
        var key=(player.OwnerClientId,order.Order);
        if(dispatched.Contains(key))return Decline("Already dispatched. Check the ship and your card.");
        if(TitanStore.Busy)return Decline("The ship is busy. Wait for departure, then request delivery.");
        var card=MissionLedger.PaymentCard(player);
        if(!TitanStore.ValidCard(card) || card.ReferenceId!=order.Card)
            return Decline("Equip the same credit card before ordering.");
        if(!TitanStore.Resolve(order,out _))return Decline("Listing or price changed. Check the order.");
        if(card.Currency<order.Quote)return Decline("Insufficient credits.");
        if(!MissionLanding.TryFind(MissionControl.Guidance(board),out var point,out var site))
            return Decline("No clear landing site within 100 m. Check the pad or pickup signal.");
        var approach=new MissionState{Point=point,Surface=site,Stage=Inbound,Start=Titan.SurfaceTime};
        buyer=player;
        owner=player.OwnerClientId;
        recipient=client;
        request=order;
        dispatched.Add(key);
        Current=approach;
        revision++;
        return new StoreReceipt{Order=order.Order,Result=StoreReceipt.Inbound,
            Message="Keep your card equipped and the landing area clear until touchdown."};
    }

    private static bool Unload(MissionState s,out string reason)
    {
        reason="Site blocked or flooded. Clear the landing area and retry.";
        if(!MissionLanding.StillClear(s.Point,s.Surface,out var measured))return false;
        s.Point=measured;
        reason="Buyer unavailable. Request delivery again when ready.";
        if(!buyer || buyer.OwnerClientId!=owner || buyer.IsDead || buyer.IsBeingDestroyed ||
            (recipient!=null && (recipient.state!=ClientState.Ready || recipient.ClientId!=owner ||
                buyer.OrganBrain?.IsOnline!=true)))return false;
        var card=MissionLedger.PaymentCard(buyer);
        reason="Card missing or balance changed. Check the order.";
        if(!TitanStore.ValidCard(card) || card.ReferenceId!=request.Card || card.Currency<request.Quote)return false;
        reason="A listing changed. Review the order again.";
        if(!TitanStore.Resolve(request,out var lots))return false;
        return StoreCargo.TryDeliver(lots,buyer,card,request.Quote,MissionControl.Hatch(s),
            $"Blackwater / Delivery {request.Order%100000:00000}",out reason);
    }

    private static void Touchdown(MissionState s,double now)
    {
        bool success=false;
        string reason="Could not unload.";
        try { success=Unload(s,out reason); }
        catch(Exception e){ Debug.LogWarning("Titan store approach failed. "+e.Message); }
        // Commit the transition before any network call. A late message
        // or failed receipt can never cause the host to unpack twice.
        s.Stage=success ? Landed : Departing;
        s.Start=now;
        s.ManifestReady=success;
        revision++;
        var destination=recipient;
        var order=request;
        request=null; buyer=null; recipient=null;
        Vector3 hatch=MissionControl.Hatch(s);
        MissionLink.Reply(destination,new StoreReceipt{
            Order=order.Order, Result=success ? StoreReceipt.Delivered : StoreReceipt.Rejected,
            Message=success ? $"Paid {order.Quote:N0} cr  •  Green crate at X {hatch.x:F0}, Z {hatch.z:F0}" : reason+" No charge."
        });
    }

    internal static void Sync(StoreTraffic message)
    {
        if(GameManager.RunSimulation || message.Seed!=WorldManager.Seed || message.Revision<revision)return;
        revision=message.Revision;
        Current=message.Phase==0 ? null : new MissionState { Stage=message.Phase, Start=message.Start,
            Point=message.Point, Surface=message.Surface, ManifestReady=message.Unloaded };
    }

    internal static void Tick(double now)
    {
        if(!GameManager.RunSimulation || NetworkManager.IsClient)return;
        var s=Current;
        if(s!=null)
        {
            double elapsed=now-s.Start;
            if(elapsed<-.1) s.Start=now;
            if(s.Stage==Inbound && elapsed>=MissionControl.ApproachSeconds)Touchdown(s,now);
            else if(s.Stage==Landed && elapsed>=UnloadSeconds)
            {
                s.Stage=Departing; s.Start=now; revision++;
            }
            else if(s.Stage==Departing && elapsed>=MissionControl.DepartureSeconds)
            {
                Current=null; revision++;
            }
        }
        if(NetworkManager.NetworkRole!=NetworkRole.Server || revision==0 ||
            (announced==revision && Time.unscaledTime<rebroadcast))return;
        announced=revision;
        rebroadcast=Time.unscaledTime+(Current==null ? 10f : 2f);
        var message=new StoreTraffic{Seed=WorldManager.Seed,Revision=revision,Phase=Current?.Stage??0,
            Start=Current?.Start??0,Point=Current?.Point??default,Surface=Current?.Surface??"",
            Unloaded=Current?.ManifestReady==true};
        foreach(Client client in NetworkBase.Clients)
            if(client!=null && !client.IsHost && client.state==ClientState.Ready)
                try {message.SendToClient(client);}
                catch(Exception e){ Debug.LogWarning("Titan delivery status unavailable. "+e.Message); }
    }
}
