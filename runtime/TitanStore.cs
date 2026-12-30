using System;
using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.Objects;
using UnityEngine;
using Offer=KrakenMare.TradeCatalog.Offer;

namespace KrakenMare;

internal static class TitanStore
{
    internal const string DeepChip="ItemKrakenDeepScan";
    internal static readonly Offer ArcCells=new("arccell","Arc Cell · 180 kJ rechargeable",AlienArms.ArcCell,4500);
    internal static readonly Offer[] Specials={
        new("sidearm","Blackwater .45 handgun","ItemKrakenHandgun",425),
        new("smg","Blackwater SMG","ItemKrakenSMG",875),
        new("pump","Pump shotgun","ItemKrakenShotgun",1150),
        new("rifle","Sniper rifle · 5× scope",AlienArms.Sniper,2250),
        new("case","Ammo box","ItemKrakenAmmoBox",125),
        new("45",".45 rounds","ItemKrakenMagazine",60,10),
        new("9mm","SMG rounds","ItemKrakenSMGMagazine",65,10),
        new("slug","Buckshot shells","ItemKrakenSlugMagazine",110,10),
        new("rifleammo","Precision rifle rounds",AlienArms.RifleAmmo,160,10),
        new("guard","Guard turret kit · wired 500 W",SentryKit.GuardKit,450),
        new("guardammo","Guard rounds · turret only",GuardAmmo.Id,30,GuardAmmo.Batch),
        new("strip","Shock strip kit · wired 100 W",SentryKit.StripKit,200),
        new("arc","Arc Pistol · Arc Cell required",AlienArms.ArcPistol,18000),
        new("storm","Storm Carbine · Arc Cell required",AlienArms.ArcCarbine,42000),
        ArcCells,
        new("sentry","Arc Sentry kit · wired 500 W",SentryKit.KitName,6800),
        new("armour","Armoured Hardsuit",ExpeditionGear.Suit,5200),
        new("visor","Armoured Hardsuit Helmet",ExpeditionGear.Helmet,2400),
        new("aurora","Aurora IV Plasma Jetpack · Exotic",AuroraDrive.Id,12000),
        new("flow","Aurora Flow Uniform · Exotic",AuroraUniform.Id,8500),
        new("wireless","XL Wireless Battery · charged",ExpeditionGear.Battery,2900),
        new("field","Titan Survey Beacon",MissionBoard.SurveyId,130),
        new("deepscan","Deep Ore Scanner · crew map",DeepChip,2500),
        new("seismic","Seismic sensor kit · wired 50 W",Blackout.SensorKit,150),
        new("silo","Blackout silo kit · wired 2 kW",Blackout.SiloKit,2750),
        new("pelagos","Pelagos Pressure Suit",Abyss.Suit,2400),
        new("pelagoslight","Pelagos Floodlight Helmet",Abyss.Helmet,1400),
        new("manta","Manta One · wet sub / sonar",Abyss.Sub,4200),
        new("pickup","Pickup grenade · 90 s",PickupSignal.Id,110)
    };
    internal const int MaxLots=StoreCargo.Capacity;
    private static readonly List<Offer> cart=new(MaxLots);
    private static readonly Dictionary<string,int> quantities=new(StringComparer.Ordinal);
    internal static IReadOnlyList<Offer> Cart => cart;
    internal static long Total {get; private set;}
    internal static int Units(Offer o)=>o!=null && quantities.TryGetValue(o.Id,out int count) ? count : 0;
    // One paid unit is always one cell. Group only our own listing for
    // freight, leaving native battery quantities and trader packages alone.
    internal static int StackSize(Offer o)=>o==ArcCells ? AlienArms.ArcCellLimit : TradeCatalog.StackSize(o);
    internal static int InitialUnits(Offer o)=>StackSize(o)>1 ? Mathf.Max(1,Mathf.CeilToInt(o.Quantity)) : 1;
    internal static int Limit(Offer o)
    {
        int slots=MaxLots-cart.Count;
        foreach(var lot in cart) if(lot.Id==o.Id)slots++;
        if(o.PrefabName==DeepChip)return ChartSurvey.DeepUnlocked?0:Math.Min(slots,1);
        return (int)Math.Min(int.MaxValue, (long)slots*StackSize(o));
    }
    // Keep the configured price per pack but round only the line total,
    // never each bullet or each crate slot. Packages sell as complete units.
    private static long Price(Offer o,int count)
    {
        if(count<=0)return 0;
        double size=StackSize(o)>1 ? o.Quantity : 1d;
        if(!(size>0) || !double.IsFinite(size))return int.MaxValue;
        return (long)Math.Min(int.MaxValue, Math.Ceiling((double)o.Cost*count/size));
    }
    internal static long LineCost(Offer o)=>Price(o,Units(o));
    private static long waiting;
    private static float sent;
    private static float receiptUntil;
    internal static bool ShowReceipt=>waiting!=0 || (Time.unscaledTime<receiptUntil && Notice!=null);
    internal static string Notice { get; private set; }
    internal static bool Waiting
    {
        get
        {
            if(waiting!=0 && Time.unscaledTime-sent>50 && StoreFlight.Current==null)
            {
                waiting=0;
                Notice="Receipt missing. Check the pad and your card before reordering.";
                receiptUntil=Time.unscaledTime+9;
            }
            return waiting!=0;
        }
    }
    internal static bool Busy => StoreFlight.Current!=null || MissionControl.State is { Stage: 2 or 3 or 4 };
    internal static bool ValidCard(CreditCard card)=>card && card.ReferenceId>0 && !card.IsBeingDestroyed &&
        !card.IsCursor && !card.IsBeingDragged && float.IsFinite(card.Currency) && card.Currency>=0;
    internal static string FlightStatus => StoreFlight.Status ??
        (Busy ? "Ship busy with a mission. Finish or recall that flight first." : null);

    internal static void Add(Offer offer)=>SetUnits(offer,Units(offer)==0 ? InitialUnits(offer) : Units(offer)+1);
    internal static void Remove(Offer offer)=>SetUnits(offer,Units(offer)-1);
    internal static void SetUnits(Offer offer,int count)
    {
        if(Waiting || offer==null)return;
        count=Math.Clamp(count,0,Limit(offer));
        if(Units(offer)==count)return;
        int first=cart.FindIndex(o=>o.Id==offer.Id);
        if(first<0)first=cart.Count;
        cart.RemoveAll(o=>o.Id==offer.Id);
        if(count==0)quantities.Remove(offer.Id);
        else
        {
            quantities[offer.Id]=count;
            int capacity=StackSize(offer);
            for(int left=count;left>0;left-=capacity)cart.Insert(first,offer);
        }
        Total=0;
        for(int i=0;i<cart.Count;i++)
            if(i==0 || cart[i].Id!=cart[i-1].Id)Total+=LineCost(cart[i]);
        Notice=null;
    }
    internal static void ClearCart()
    {
        if(Waiting)return;
        cart.Clear();
        quantities.Clear();
        Total=0;
        Notice=null;
    }
    internal static void Reset()
    {
        StoreFlight.Reset();
        TradeCatalog.Reset();
        waiting=0;
        receiptUntil=0;
        ClearCart();
    }

    // Keep the cart locked until the ship unloads. Declining a request or
    // aborting an obstructed flight leaves the exact order available to retry.
    internal static void Request(long board,CreditCard card)
    {
        if(Waiting || Busy || !ValidCard(card) || cart.Count is <1 or >MaxLots || Total<=0 ||
            Total>CreditCard.MAX_CURRENCY || card.Currency<Total)return;
        var ids=new string[quantities.Count];
        var counts=new int[ids.Length];
        int index=0;
        for(int i=0;i<cart.Count;i++)
            if(i==0 || cart[i].Id!=cart[i-1].Id)
            {
                ids[index]=cart[i].Id;
                counts[index++]=Units(cart[i]);
            }
        sent=Time.unscaledTime;
        waiting=DateTime.UtcNow.Ticks;
        Notice="Requesting ship. Keep the same card until delivery.";
        MissionLink.Send(new MissionIntent{ Action=MissionIntent.Purchase, Seed=WorldManager.Seed, Board=board,
            Offers=ids, Counts=counts, Quote=(int)Total, Card=card.ReferenceId, Order=waiting });
    }

    internal static void Receive(StoreReceipt receipt)
    {
        if(receipt.Order!=waiting || waiting==0)return;
        if(receipt.Result!=StoreReceipt.Inbound)
        {
            waiting=0;
            if(receipt.Result==StoreReceipt.Delivered)ClearCart();
            receiptUntil=Time.unscaledTime+9;
        }
        Notice=receipt.Message;
    }

    // Prices, lot contents and quantities always come from the host's listings.
    internal static bool Resolve(MissionIntent request, out List<(Offer Lot,int Count)> lots)
    {
        lots=null;
        if(request.Offers is not {Length: >=1 and <=MaxLots} ||
            request.Counts?.Length!=request.Offers.Length ||
            request.Quote<=0 || request.Quote>CreditCard.MAX_CURRENCY)return false;
        long sum=0;
        var records=new List<(Offer,int)>(MaxLots);
        var used=new HashSet<string>(StringComparer.Ordinal);
        for(int i=0;i<request.Offers.Length;i++)
        {
            string id=request.Offers[i];
            if(id is not {Length: >0 and <=96} || !used.Add(id))return false;
            var offer=Array.Find(Specials,o=>o.Id==id) ?? TradeCatalog.Find(id);
            if(offer==null || offer.Cost<=0 || !offer.Prefab)return false;
            int amount=request.Counts[i], capacity=StackSize(offer);
            if(offer.PrefabName==DeepChip && (ChartSurvey.DeepUnlocked || amount!=1))return false;
            if(amount<1 || capacity<1 || amount>(long)capacity*(MaxLots-records.Count))return false;
            sum+=Price(offer,amount);
            for(int left=amount;left>0;left-=capacity)records.Add((offer,Math.Min(left,capacity)));
        }
        if(sum!=request.Quote)return false;
        lots=records;
        return true;
    }
}
