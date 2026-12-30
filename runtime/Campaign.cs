using System;
using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Items;
using UnityEngine;

namespace KrakenMare;

internal static partial class MissionControl
{
    // The first sixteen assignments occupy IDs 0..15 including an extra
    // phase of 0 and excluding the permanent flight service at ID 8.
    // Keep catalogue IDs fixed. Assignment handles the early water and reserve slots.
    private static Contract[] Catalogue()
    {
        var jobs=new List<Contract>(Opening());
        int surveys=0,reserves=0;
        for(int chapter=0;chapter<36;chapter++)
        {
            jobs.Add(StationProjects.Get(chapter*3));
            Survey();
            jobs.Add(ReserveProjects.Get(reserves++));
            jobs.Add(StationProjects.Get(chapter*3+1));
            if(chapter!=35)jobs.Add(FreightProjects.Get(chapter));
            if(chapter%3!=2 || chapter<30)Survey();
            jobs.Add(StationProjects.Get(chapter*3+2));
            if(chapter!=16 && chapter!=31)jobs.Add(ReserveProjects.Get(reserves++));
        }
        jobs.Add(FreightProjects.Get(35));

        // Keep 300..335 compatible with orders already in flight. Copy the
        // base payment so the repeatable version gets the same increase once.
        // Repeatable jobs consume freight or a new survey chip on each run.
        for(int i=0;i<36;i++)
        {
            var order=FreightProjects.Get(i);
            jobs.Add(new Contract("Orbital resupply","A freighter needs a top-up before its next departure.",
                order.A,order.QtyA,order.B,order.QtyB,order.BasePay,report:"Cargo stowed. The next freighter can take an order when you're ready."));
        }
        for(int i=0;i<24;i++)jobs.Add(ResourceFreight.Get(i));
        for(int i=0;i<18;i++)jobs.Add(ResourceFreight.Revisit(i));
        return jobs.ToArray();

        void Survey()
        {
            var site=SurveySites.Get(surveys++);
            jobs.Add(new Contract(site.Name,site.Brief,pay:180+5*surveys,site:site.Site,report:site.Report));
        }
    }

    // A board slot owns a separate price band, so each list includes an
    // affordable shipment and a choice of short, medium and long surveys.
    // The world seed fixes the start and direction. Five is coprime to all
    // three band sizes. Every job in a band appears once before any repeat.
    internal static int Offer(int seed,int rotation,int index)
    {
        if(index<0 || index>=12)throw new ArgumentOutOfRangeException(nameof(index));
        var (first,width)=index switch
        {
            <3 => (300,12),
            <6 => (336,4),
            <9 => (348,4),
            _  => (360,6)
        };
        uint bits=unchecked((uint)(seed+7919*(index+1)));
        bits^=bits>>16;
        bits=unchecked(bits*0x7feb352du);
        bits^=bits>>15;
        int start=(int)(bits%(uint)width);
        int stride=(bits&0x80000000u)==0 ? 5 : -5;
        int offset=(start+stride*(rotation%width))%width;
        return first+width*(index%3)+(offset<0 ? offset+width : offset);
    }

    internal static string Debrief(int job) => job switch
    {
        0 when BlackwaterMission.Local==BlackwaterMission.Crew.Robot=>"There's current at the socket. Somewhere to come back to when that little charge light goes red.",
        0=>"Pressure's holding. That's the first breathable room we've had down there in months.",
        1=>"Hay and charcoal. Good thinking, keeping some back. That grass is your coal seam now.",
        2=>"Wind speed and pressure are coming through. Keep the dish on the Wayfarer for storm calls.",
        3=>"Iron for the hull, copper for the bus bars. The welders were waiting at the hatch.",
        4=>"Gale Watch is back on the air. First thing they asked was how you lot were getting on.",
        5=>"The nickel's in the mix. That steel will hold the hub together through the next squall.",
        6=>"The shielding's going round the lab now. They've asked me to pass on their thanks.",
        7=>"Docking collar's sealed. We can use the hub for the rest of the survey.",
        9=>"That old mast was reading low. Your figures just bought the pilots another minute of warning.",
        10=>"See that ridge on your scan? There's an old track under it. The wind buried the whole road.",
        11=>"That echo on the rim was a landing strut. We've finally found the first survey ship.",
        12=>"Both rotors are feeding the grid. We used to lose the whole station every time one froze up.",
        13=>"I can feel that drill from here. Feed the dirty ore into your centrifuge for cobalt and nickel.",
        14=>"Two green shoots on a frozen moon. Save me a bowl of that stew, will you?",
        15=>"There's next year's crop, right there. Put a few seeds somewhere safe, away from the greenhouse.",
        _=>Jobs[job].Report ?? ""
    };
}

internal sealed class StationGoal
{
    private readonly string first,second;
    private readonly int a,b;
    private readonly bool reserve;
    private string A => StationProjects.Label(first);
    private string B => reserve ? ReserveProjects.Label(second) : StationProjects.Label(second);
    internal string Summary => $"{A} × {a}   •   {B} × {b}"+(reserve?" in storage within 100 m of the computer.":"");
    internal StationGoal(string first,int a,string second,int b)
    {
        this.first=first; this.a=a; this.second=second; this.b=b;
        reserve=second.StartsWith("Item",StringComparison.Ordinal);
    }

    internal bool Check(Vector3 terminal,out string status)
    {
        bool active=StationGoals.Check(first,a,terminal,out int present);
        int total;
        if(reserve)total=Stored(terminal);
        else StationGoals.Check(second,b,terminal,out total);
        status=$"{A} {present}/{a}   •   {B} {total}/{b}"+(reserve?" in storage within 100 m.":"");
        return active && total>=b;
    }

    // Count only inventory at this terminal's depot. Use actual stack
    // quantities, never the remaining charge or fill ratio on a tool.
    private int Stored(Vector3 terminal)
    {
        double sum=0;
        foreach(var thing in OcclusionManager.AllThings.Active())
        {
            if(thing is not Item item || !item || item.PrefabName!=second || item.IsCursor ||
               item.IsBeingDestroyed || item.IsBroken || item.IsBeingDragged ||
               item.ParentSlot==null || item.ParentSlot.Get()!=item || !item.RootParent ||
               (item.RootParent.Position-terminal).sqrMagnitude>100*100)continue;
            double n=item is Stackable or Ingot ? item.GetQuantity : 1;
            if(!double.IsFinite(n) || n<=0) continue;
            sum+=n;
            if(sum>=b)return b;
        }
        return (int)sum;
    }
}
