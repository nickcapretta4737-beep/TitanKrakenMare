using Assets.Scripts;
using Assets.Scripts.Networking;
using Assets.Scripts.Objects.Entities;
using LaunchPadBooster.Networking;

namespace KrakenMare;

internal static partial class AlienDirector
{
    private static int checks;
    private static double previous=-1,surfaceAge=-1;
    private static OrbitalSimulation world=OrbitalSimulation.System;
    private static NightWatch watch=new();
    private static AssaultRecord raid=new();
    private const int Seed=WorldManager.Seed,Day=1200;
    private static void Expect(bool valid,string label){
        if(!valid)throw new Exception(label);
        ++checks;
    }
    private static void Clock(double age)
    {
        surfaceAge=age;
        previous=age+12345;
        Titan.Current=new Front(previous,Seed,false,0,Day,age);
        TickWatch(previous,Day);
    }
    private static void SaveLoad()
    {
        using var bytes=new MemoryStream();
        using var w=new BinaryWriter(bytes);
        watch.Write(w);
        raid.Write(w);
        w.Flush();
        bytes.Position=0;
        using var r=new BinaryReader(bytes);
        ResetWatch(false);
        watch=NightWatch.Read(r);
        raid=AssaultRecord.Read(r);
        Expect(bytes.Position==bytes.Length,"save alignment");
    }
    private static void Main()
    {
        int gaps=0;
        foreach(int day in new[]{120,1200,3600})
        foreach(int seed in new[]{-193,0,1,308,int.MinValue,int.MaxValue}){
            double last=0;
            for(int n=1;n<=512;++n){
                double start=Front.LongNight.StartDay(seed,n)*day;
                int gap=(int)((start-last)/day);
                gaps|=1<<gap;
                Expect(gap is >=4 and <=6,"cadence");
                Front.LongNight At(double fraction)=>new(start+fraction*day,seed,day);
                Expect(!At(-.251).Warning && At(-.25).Warning && !At(0).Warning,"advance warning");
                Expect(At(0).Sequence==n && At(0).Active && At(0).Depth==0,"onset");
                Expect(At(.5).Active && At(.5).Depth==1 && At(.749).Depth<.01f,"envelope");
                Expect(!At(.75).Active && At(.75).Sequence==n+1,"dawn");
                last=start;
            }
        }
        Expect(gaps==112,"seed variation");
        double first=Day*Front.LongNight.StartDay(Seed,1);
        double end=first+.75*Day;
        var dark=new Front(300,Seed,false,0,Day,first+82);
        var clear=new Front(300,Seed,false,0,Day,0);
        Expect(dark.Transmission==0 && dark.Haze>=.85 && dark.Cold==1 && clear.Transmission>0,"weather impacts");
        Expect(dark.Night.Reception<.1 && clear.Night.Reception==1,"radio");
        Expect(dark.SeaLevel==clear.SeaLevel && dark.Kind==clear.Kind && dark.Wind==clear.Wind,"ordinary front unchanged");
        Expect(NightAge(90000)<0,"pre-landing clock");
        var crew=Human.AllHumans;
        for(int i=1;i<=6;i++)crew.Add(new(i,(ulong)i));
        crew[5].Cell=true;
        crew.Add(new Human(22,1));
        Clock(first);
        Expect(nightHunt && watch.Crew.Count==6,"opening roster");
        crew[3].ReferenceId=100;
        crew[4].IsDead=true;
        crew[5].Cell=false;
        SaveLoad();
        Clock(first+100);
        Expect(watch.Crew.Contains(4) && !watch.Crew.Contains(100),"respawn exclusion");
        Clock(end);
        Expect(!nightHunt && NightResult==2 && raid.Owed.Count==3,"survivors");
        Expect(raid.Owed.Values.Sum()==5000 && raid.Owed[3]==1666,"exact split");
        Network();
        SaveLoad();
        Clock(first);
        Clock(end);
        Expect(raid.Owed.Values.Sum()==5000 && watch.Resolved==1,"no double payment");
        double second=Day*Front.LongNight.StartDay(Seed,2);
        Clock(second+700);
        Clock(second+900);
        Expect(NightResult==1 && raid.Owed.Values.Sum()==5000,"late upgrade");
        long initial=GC.GetAllocatedBytesForCurrentThread();
        float total=0;
        for(int i=0;i<100000;i++)total+=new Front.LongNight(i,Seed,Day).Depth;
        Expect(total>0 && initial==GC.GetAllocatedBytesForCurrentThread(),"allocation-free forecast");
        Console.WriteLine($"{checks} Long Night checks passed.");
    }
    private static void Network()
    {
        using var host=new ForecastNetwork();
        WeatherRelay.Live=true;
        int seed=Seed,day=Day;
        bool snow=false;
        host.Sample(previous,ref seed,ref snow,ref day);
        using var bytes=new MemoryStream();
        using var w=new RocketBinaryWriter(bytes);
        Loop.Latest.Serialize(w);
        w.Flush();
        bytes.Position=0;
        using var r=new RocketBinaryReader(bytes);
        var packet=new ForecastMessage();
        packet.Deserialize(r);
        host.Dispose();
        NetworkManager.NetworkRole=NetworkRole.Client;
        GameManager.RunSimulation=false;
        using var client=new ForecastNetwork();
        client.Sample(31,ref seed,ref snow,ref day);
        packet.Process(99);
        client.Sample(31,ref seed,ref snow,ref day);
        Expect(ForecastNetwork.NightAge(31)<0,"ignore untrusted packet");
        packet.Process(NetworkManager.Host);
        double now=client.Sample(31,ref seed,ref snow,ref day);
        Expect(ForecastNetwork.NightAge(now)==surfaceAge && WeatherRelay.Remote && ForecastNetwork.NightResult==2,
            "host landing clock, downlink and payout");
        client.Reset();
        Expect(ForecastNetwork.NightAge(now)<0 && !WeatherRelay.Remote && ForecastNetwork.NightResult==0,"session reset");
        GameManager.RunSimulation=true;
    }
}
