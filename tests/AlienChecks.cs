using System;
using KrakenMare;

internal static class AlienChecks
{
    internal static void Check()
    {
        static void Expect(bool ok,string label)
        {
            if(!ok)throw new Exception("Titan encounter rule failed for "+label);
        }
        var reserve=new WeaponReserveCache();
        var held=(World:1,Owner:2L,Left:true,Gun:3L,Magazine:4L,Loaded:10,ReloadUntil:0d,Reloading:false);
        int scans=0;
        int ReadReserve(double now)
        {
            if(reserve.NeedsScan(now,held))reserve.Count=++scans;
            return reserve.Count;
        }
        for(int frame=0;frame<120;frame++)ReadReserve(frame/120d);
        Expect(scans==10,"120 steady HUD repaints require ten reserve searches");
        Console.WriteLine($"PASS ammo HUD, {scans} reserve searches in 120 steady repaints");
        reserve.Clear();
        Expect(ReadReserve(1)==11 && ReadReserve(1.099)==11 && ReadReserve(1.1)==12,"reserve expires at 100 ms");
        held.Owner++;
        Expect(ReadReserve(1.11)==13,"new owner");
        held.Left=false;
        Expect(ReadReserve(1.12)==14,"hand swap");
        held.Gun++;
        Expect(ReadReserve(1.13)==15,"weapon swap");
        held.Magazine++;
        Expect(ReadReserve(1.14)==16,"magazine swap");
        held.Loaded--;
        Expect(ReadReserve(1.15)==17,"fired round");
        held.ReloadUntil=3;
        held.Reloading=true;
        Expect(ReadReserve(1.16)==18,"reload starts");
        held.Reloading=false;
        Expect(ReadReserve(1.17)==19,"reload finishes");
        held.World++;
        Expect(ReadReserve(1.18)==20,"world transition");
        reserve.Clear();
        Expect(ReadReserve(1.19)==21 && ReadReserve(0)==22,"HUD reopened or clock rewound");
        foreach(int day in new[]{600,1200,2375,86400}){
            Expect(AlienRules.Window(0,day)<0 && AlienRules.Window(day-.001,day)<0,
                "full first-day grace");
            Expect(AlienRules.Window(day,day)==0,"first encounter window");
            Expect(AlienRules.Due(0,-1,day,0) && AlienRules.Due(4,-1,1,0),"first hunt survives time skips");
            Expect(!AlienRules.Due(-1,-1,10,0) && !AlienRules.Due(0,0,75,0),"grace and no repeat");
            double age=AlienRules.AdvanceAge(AlienRules.WaitingForCrew,day*4,false);
            Expect(age==AlienRules.WaitingForCrew,"empty server and descending pod");
            age=AlienRules.AdvanceAge(age,day*2,true);
            Expect(age==0 && AlienRules.Window(AlienRules.AdvanceAge(age,20,false),day)<0,
                "first arrival ignores the initial sky phase and landing delay");
            Expect(AlienRules.Window(AlienRules.AdvanceAge(age,day,false),day)==0,"simulated day");
            age=AlienRules.AdvanceAge(age,day-1,false);
            Expect(AlienRules.AdvanceAge(age,0,true)==age &&
                AlienRules.Window(AlienRules.AdvanceAge(age,1,true),day)==0,"joins do not restart the grace period");
            Expect(AlienRules.Window(AlienRules.LegacyAge(20,1,day),day)<0 &&
                AlienRules.Window(AlienRules.LegacyAge(day*2,0,day),day)>=0 &&
                AlienRules.Window(AlienRules.LegacyAge(null,2,day),day)>=0,
                "legacy early attack suppressed and mature worlds preserved");
            const double offset=1560, scale=72;
            double phase=offset*day/1200d;
            Expect(Math.Abs(AlienRules.LegacyAge(4*day,1,day,(phase+20)*scale,scale,offset)-20)<.001 &&
                AlienRules.LegacyAge(20,1,day,(phase+2*day)*scale,scale,offset)==20 &&
                AlienRules.LegacyAge(day,2,day,(phase+day)*scale,scale,offset)==day,
                "old save cannot inherit playtime or skip grace through sky phase");
        }
        Expect(AlienRules.Window(1439.99,1200)==0 && AlienRules.Window(1440,1200)==1,"first four minutes");
        Expect(!AlienRules.Due(2,0,699,700) && AlienRules.Due(2,0,700,700),"late placement cooldown");
        for(int n=0;n<100;n++)Expect(AlienRules.Interval(14,n) is >=480 and <=840,"hunt spacing");
        Expect(AlienRules.BodyLifetime==180 && !AlienRules.Due(1,0,300,240,true) &&
            AlienRules.Due(1,0,300,240,false),"late kills keep their slots until the body clears");
        Expect(AlienRules.Remaining(720,4)==720 && AlienRules.Remaining(300,11)==600 &&
            AlienRules.Remaining(600,12)==600 && AlienRules.Remaining(double.NaN,5)==0,
            "legacy short hunt timer is doubled only once");
        int[] odds=new int[3];
        for(int i=0;i<100;i++)odds[AlienRules.Species(i)]++;
        Expect(odds[0]==70 && odds[1]==23 && odds[2]==7,"species weights");
        Expect(AlienRules.Capacity==6 && AlienRules.PackWidth==5,"one pack and one reserved reinforcement");
        Expect(AlienRules.HowlSeconds==25 && AlienRules.FitsSlot(AlienRules.Burrower,5) &&
            !AlienRules.FitsSlot(AlienRules.Stalker,5) && !AlienRules.FitsSlot(AlienRules.Mantis,5),
            "a single heavy can answer the call");
        Expect(AlienRules.ChargeRange==42f && AlienRules.NoticeRange==80f,"rush and roaming ranges");
        for(int rank=0;rank<5;rank++)
            Expect(AlienRules.Lane(rank)==new[]{0,1,-1,2,-2}[rank],"pack lane "+rank);
        for(int i=0;i<3;i++){
            Expect(AlienRules.PackSize(i)==new[]{5,3,1}[i],"members per pack "+i);
            Expect(AlienRules.DropQuantity(i)==new[]{2,3,5}[i],"immediate loot "+i);
            Expect(AlienRules.ClawDamage(i)==new[]{10f,20f,30f}[i] &&
                Math.Abs(AlienRules.HelmetFraction(i)-new[]{.05f,.10f,.15f}[i])<.0001f &&
                Math.Abs(AlienRules.SuitFraction(i)-new[]{.10f,.20f,.30f}[i])<.0001f &&
                Math.Abs(AlienRules.StructureFraction(i)-new[]{.055f,.11f,.27f}[i])<.0001f,
                "attack strength "+i);
            int health=AlienRules.Health(i);
            Expect(health==new[]{100,300,600}[i],"health "+i);
            int remaining=AlienRules.Wound(health,true);
            Expect(remaining==health-50 && remaining>0,"double damage on headshot "+i);
            for(int j=1;j<new[]{2,6,12}[i]-1;j++)remaining=AlienRules.Wound(remaining,true);
            Expect(remaining==50 && AlienRules.Wound(remaining,true)==0,"headshot count "+i);
            for(int j=0;j<new[]{4,12,24}[i]-1;j++)health=AlienRules.Wound(health,false);
            Expect(health==25 && AlienRules.Wound(health,false)==0,"body shot count "+i);
        }
        Expect(AlienRules.Wound(25,true)==0 && AlienRules.Wound(0,false)==0,"damage stops at zero");
        Expect(AlienRules.PumpInterval==.64f && AlienRules.PumpInterval==2f*AlienRules.HandgunInterval,
            "pump shotgun fires at half the handgun rate");
        Expect(AlienRules.Wound(300,false,AlienRules.SlugMultiplier)==225 &&
            AlienRules.Wound(300,true,AlienRules.SlugMultiplier)==150 &&
            AlienRules.Wound(100,true,AlienRules.SlugMultiplier)==0,"single slug and critical hits");
        Expect(!AlienRules.CutsSuit(2) && AlienRules.CutsSuit(3) && AlienRules.CutsSuit(4) &&
            AlienRules.CutsSuit(10),"claws puncture worn gear starting at hit three");
    }
}
