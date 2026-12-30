using Assets.Scripts.Networking;
namespace KrakenMare;
internal static partial class MissionControl {
    static int errors;
    static void Check(bool b,string context){if(!b){Console.WriteLine("FAIL "+context);errors++;}}
    static MissionState Reload(MissionState s,bool legacy=false,bool previous=false){
        using var stream=new MemoryStream();
        var writer=new BinaryWriter(stream);
        s.SaveRoster(writer);
        // Re-create v1 records without the battery slot, with and without the
        // habitat and Wayfarer trailers.
        if(previous || legacy){
            var original=stream.ToArray();
            stream.SetLength(0);
            writer.Write((byte)1);
            writer.Write(original,2,original.Length-2);
        }
        if(legacy)stream.SetLength(stream.Length-1);
        else {
            s.Link.Save(writer);
            if(!previous){s.Expedition.Save(writer);s.Blackout.Save(writer);}
        }
        var t=new MissionState{Stage=s.Stage,Job=s.Job,WaterAt=s.WaterAt};
        stream.Position=0;
        var reader=new BinaryReader(stream);
        t.LoadRoster(reader);
        t.Link.Load(reader);
        t.Expedition.Load(reader);
        t.Blackout.Load(reader);
        Check(stream.Position==stream.Length,"whole save read");
        t.RestoreRoster();
        MigrateDrill(t);
        Check(t.ValidRoster(),"valid restored roster");
        return t;
    }
    static void CheckSnapshot(MissionState host,string context){
        using var stream=new MemoryStream();
        var writer=new RocketBinaryWriter(stream);
        host.Serialize(writer);
        writer.Flush();
        stream.Position=0;
        var client=new MissionState();
        client.Deserialize(new RocketBinaryReader(stream));
        Check(stream.Position==stream.Length && client.ValidRoster() &&
              client.Expedition.ValidSnapshot() && client.Expedition.Research==host.Expedition.Research &&
              client.Expedition.Files==host.Expedition.Files && client.Expedition.LabX==host.Expedition.LabX &&
              client.Expedition.OldDrill==host.Expedition.OldDrill &&
              client.Expedition.Notice==host.Expedition.Notice && client.Blackout.ValidSnapshot() &&
              client.Blackout.Stage==host.Blackout.Stage && client.Blackout.Seconds==host.Blackout.Seconds &&
              client.Link.ValidSnapshot() && client.Link.DishId==host.Link.DishId && client.Link.Paid==host.Link.Paid &&
              client.Link.KWh==host.Link.KWh && client.Link.Status==host.Link.Status && client.Link.Watts==host.Link.Watts &&
              client.Link.Horizontal==host.Link.Horizontal && client.Link.Vertical==host.Link.Vertical &&
              client.Job==host.Job && client.Stage==host.Stage && client.StoryJob==host.StoryJob &&
              client.EarlierHarvest==host.EarlierHarvest && client.ReserveAt==host.ReserveAt &&
              WeatherUnlocked(client)==WeatherUnlocked(host) && Assignment(client)==Assignment(host),
              "client mission snapshot "+context);
    }
    static void OpeningRoundTrips(){
        foreach(int job in new[]{1,2})
        foreach(int stage in new[]{Ready,Work})
        foreach(bool legacy in new[]{false,true})
        foreach(bool parked in new[]{false,true})
        foreach(bool low in new[]{false,true}){
            string context=$"job {job}, stage {stage}, legacy {legacy}, parked {parked}, low {low}";
            WaterProduction.Low=low;
            var s=new MissionState();
            s.RestoreRoster();
            s.Job=job; s.Stage=stage;
            if(parked){
                RosterAction(s,10); RosterAction(s,19);
                RosterAction(s,23);
                s.Scanned=3; s.Scanner=728; s.Waves=2;
                RosterAction(s,22);
            }
            int tracked=s.Job, survey=s.Extras[1];
            int expectedJob=legacy ? 2 : job;
            // The old Weather watch follows an already completed harvest.
            int expectedIndex=legacy ? (job==2 ? 4 : 3) : (job==1 ? 4 : 3);
            for(int save=0;save<2;save++){
                s=Reload(s,legacy && save==0);
                Check(s.StoryJob==expectedJob && s.StoryStage==stage && s.EarlierHarvest==(legacy && job==2),
                      "story and harvest credit restored on load "+(save+1)+" "+context);
                if(parked){
                    Check(s.Job==tracked && s.Job==s.Extras[0] && s.Stage==Work &&
                          s.Parked[2] is {Scanner:728,Scanned:3,Waves:2} && s.Parked[2].Job==survey,
                          "tracked extra and parked survey retained "+context);
                }
            }
            CheckSnapshot(s,context);
            if(parked)RosterAction(s,28);
            CheckSnapshot(s,context);
            Host=s;
            Check(Host.Job==expectedJob && Host.Stage==stage && Assignment(Host)==expectedIndex,
                  "resume opening assignment "+context);
            if(expectedIndex==3){
                Host.Job=NextJob(4); Host.Stage=Ready;
                Host=Reload(Host);
                Check(Host.Job==1 && Assignment(Host)==4,"harvest after weather "+context);
            }
            Check(NextJob(5)==(low ? WaterJob : 3),"leave habitat setup without repeating harvest "+context);
        }
    }
    static void MissionPayments(){
        int surveys=0;
        for(int i=0;i<Jobs.Length;i++){
            var job=Jobs[i];
            if(job.Site!=null)surveys++;
            decimal rate=job.Site==null ? 1.5m : 1.75m;
            int minimum=job.Site==null ? 500 : 600;
            int rounded=(int)Math.Round(rate*job.BasePay,MidpointRounding.AwayFromZero);
            int expected=i==LastWatch ? 0 : Math.Max(minimum,rounded);
            Check(job.Pay==expected,"whole-credit total "+i+" expected "+expected+" got "+job.Pay);
        }
        Check(surveys==91,"opening, generated and repeatable surveys");
        Check(Jobs[LastWatch].Pay==0 && Jobs.Take(AssignmentCount).Count(j=>j.Pay>=500)==299 &&
              Jobs.Skip(AssignmentCount).Count(j=>j.Pay>=500)==78,"only extraction is unpaid");
        Check(Jobs[3].Pay==500 && Jobs[7].Pay==788 && Jobs[12].Pay==500,"floor preserves larger freight payouts");
        Check(Jobs[9].Pay==600 && Jobs[17].Pay==600 && Jobs[WaterJob].Pay==500,"opening and generated jobs");
        Check(Jobs.Where(j=>j.Site!=null).Max(j=>j.Pay)==928,"high-tier survey rounded up above floor");
        Check(Jobs[300].Pay==500 && Jobs[336].Pay==500 && Jobs[348].Pay==500 &&
              Jobs[360].Pay==600,"ingot, ore, produce and survey offers");
        for(int i=0;i<36;i++)
            Check(Jobs[300+i].Pay==FreightProjects.Get(i).Pay,"repeatable freight priced once "+i);
    }
    static void ObjectivePayments(){
        void Expect(int job,int stage,int awards,int credits,string context){
            Check(Host.Job==job && Host.Stage==stage && MissionLedger.Settlements==awards &&
                  MissionLedger.pending.Values.Sum()==credits,context);
        }
        BlackwaterMission.Reset();
        WaterProduction.Low=false;
        MissionLedger.SetCrew(3);
        Host=new MissionState{Stage=Work};
        Host.RestoreRoster();
        var home=BlackwaterMission.Find(BlackwaterMission.Home);
        var console=BlackwaterMission.Find(BlackwaterMission.Computer);
        CheckSurvival();
        CheckIn();
        Expect(0,Work,0,0,"incomplete shelter cannot pay or check in");
        home.Completed=true;
        MissionLedger.SetCrew(0);
        CheckSurvival();
        Expect(0,Work,0,0,"shelter waits for connected crew");
        MissionLedger.SetCrew(3);
        CheckSurvival();
        Expect(0,ComputerSetup,1,500,"shelter pays once before check-in");
        Check(console.Triggered && !console.Completed && Host.Note.Contains("500") &&
              MissionLedger.pending.Values.Order().SequenceEqual(new[]{166,167,167}),"shelter receipt and split");
        CompleteObjective();
        Expect(0,ComputerSetup,1,500,"stale shelter completion cannot pay for the computer");
        Host=Reload(Host);
        CheckSnapshot(Host,"paid shelter");
        MissionLedger.SetCrew(0);
        CheckIn();
        Expect(0,ComputerSetup,1,500,"offline computer cannot pay or advance");
        Check(!console.Completed,"offline check-in remains available");
        MissionLedger.SetCrew(3);
        CheckIn();
        CheckIn();
        Expect(12,Ready,2,1000,"repeated check-in does not pay twice");
        Check(console.Completed && Host.Note.Contains("500") &&
              MissionLedger.pending.Values.Order().SequenceEqual(new[]{333,333,334}),"computer receipt and rotated share");

        foreach(var (job,next) in new[]{(12,2),(2,1)}){
            Host.Stage=Work;
            int before=MissionLedger.Settlements;
            MissionLedger.SetCrew(0);
            CompleteObjective();
            Expect(job,Work,before,500*before,"offline local work held "+job);
            MissionLedger.SetCrew(3);
            CompleteObjective();
            CompleteObjective();
            Expect(next,Ready,before+1,500*(before+1),"local work pays once "+job);
        }
        Host.Stage=Work;
        OcclusionManager.AllThings.Add(new Item("ItemCropHay"));
        CheckSurvival();
        Expect(1,Work,4,2000,"harvest still needs charcoal");
        OcclusionManager.AllThings.Add(new Item("ItemCharcoal"));
        MissionLedger.SetCrew(0);
        CheckSurvival();
        Expect(1,Work,4,2000,"completed harvest waits for crew");
        MissionLedger.SetCrew(3);
        CheckSurvival();
        CheckSurvival();
        Expect(3,Ready,5,2500,"harvest paid once after reconnection");
        foreach(int job in new[]{3,9,LastWatch,300,360}){
            Host=new MissionState{Job=job,Stage=Work};
            CompleteObjective();
            Expect(job,Work,5,2500,"local award rejects freight, survey or flight "+job);
        }
        Host=new MissionState{Job=3,Stage=Outgoing};
        Advance("Shipment paid");
        Expect(9,Ready,5,2500,"freight departure does not issue a second award");
        foreach(int oldJob in new[]{1,2}){
            Host=Reload(new MissionState{Job=oldJob,Stage=Work},legacy:true);
            CompleteObjective();
            CompleteObjective();
            Expect(oldJob==1 ? 1 : 3,Ready,5+oldJob,2500+500*oldJob,"migrated weather pays once "+oldJob);
        }
        int project=Array.FindIndex(Jobs,j=>j.Goal!=null && j.Pay>500);
        Host=new MissionState{Job=project,Stage=Work};
        CompleteObjective();
        Check(MissionLedger.pending.Values.Sum()==3500+Jobs[project].Pay,"larger project pays its quoted value");
    }
    static void WayfarerRoundTrips(){
        MissionLedger.pending.Clear();
        MissionLedger.SetCrew(0);
        var s=new MissionState{Job=12,Stage=Work};
        s.RestoreRoster();
        RosterAction(s,10);
        RosterAction(s,13);
        Check(SlotCount(s)==3 && s.ValidRoster(),"full mission board before linking");
        s.Link.Bind(123);
        s.Link.Horizontal=120;s.Link.Vertical=40;
        for(int i=0;i<18000;i++)s.Link.Delivered(7500,.5);
        Check(s.Link.KWh==18.75 && !s.Link.Pay(),"halfway without payment");
        CheckSnapshot(s,"active independent power link");
        s.Track(1);
        Check(s.StoryJob==12 && s.Job>=300 && s.Link.DishId==123,"tracker switch preserves linked dish");
        s=Reload(s);
        Check(s.Link.DishId==123 && s.Link.KWh==18.75 && SlotCount(s)==3,"load with all three slots");
        s.Link.Pause();
        s=Reload(s);
        Check(!s.Link.Armed && s.Link.KWh==18.75,"pause persists");
        s.Link.Bind(456);
        for(int i=0;i<18000;i++)s.Link.Delivered(7500,.5);
        Check(!s.Link.Pay() && s.Link.Complete && !s.Link.Armed,"no online crew at completion");
        s=Reload(s);
        MissionLedger.SetCrew(3);
        Check(s.Link.Pay() && !s.Link.Pay() && MissionLedger.pending.Values.Order().SequenceEqual(new[]{6666,6667,6667}),
              "one shared 20000 credit payout");
        s=Reload(s);
        Check(s.Link.Complete && s.Link.Paid && !s.Link.Pay() && MissionLedger.pending.Values.Sum()==20000,"no payout after reload");
        CheckSnapshot(s,"completed independent power link");
        var previous=new MemoryStream();
        s.SaveRoster(new BinaryWriter(previous));
        previous.Position=0;
        var older=new MissionState{Job=s.Job,Stage=s.Stage};
        var reader=new BinaryReader(previous);
        older.LoadRoster(reader);
        older.Link.Load(reader);
        Check(older.ValidRoster() && !older.Link.Armed && older.Link.KWh==0,"0.5.26 roster has no link");
        foreach(double bad in new[]{double.NaN,-1,135000001}){
            using var broken=new MemoryStream();
            var w=new BinaryWriter(broken);
            w.Write((byte)1);w.Write(bad);w.Write(12L);w.Write(true);
            broken.Position=0;
            try{older.Link.Load(new BinaryReader(broken)); Check(false,"invalid transfer accepted");}
            catch(InvalidDataException){Check(!older.Link.Paid && !older.Link.Armed && older.ValidRoster(),"bad transfer isolated");}
        }
    }
    static void RevisedObjectives(){
        Check(Jobs[ReserveJob].Name=="Power in reserve" && Jobs[ReserveJob].Brief.Contains("90%") &&
              !Jobs[2].Brief.Contains("Battery") && Jobs[2].Brief.Contains("satellite dish") &&
              Jobs[13].Brief.Contains("Centrifuge") && Jobs[13].Brief.Contains("cobalt"),"briefs match new objectives");
        foreach(int id in new[]{0,12,2,1,3,ReserveJob,13,LastWatch}){
            var s=new MissionState{Job=id,Stage=Work};
            bool unlocked=id is not (0 or 12 or 2);
            Check(WeatherUnlocked(s)==unlocked,"weather progress "+id);
            if(id!=0){
                RosterAction(s,10);RosterAction(s,22);
                Check(s.Job>=AssignmentCount && WeatherUnlocked(s)==unlocked,"extra contract cannot unlock or hide weather "+id);
                CheckSnapshot(s,"weather "+id);
            }
        }
        WaterProduction.Low=false;
        foreach(int water in Enumerable.Range(5,15)){
            var old=new int[AssignmentCount];
            Host=new MissionState{Job=12,WaterAt=water,ReserveAt=ReserveJob};
            Host.Expedition.OldDrill=true;
            for(int slot=2;slot<old.Length;slot++)old[slot]=NextJob(slot);
            for(int slot=2;slot<old.Length;slot++){
                var s=new MissionState{Job=old[slot],WaterAt=water,Stage=Work};
                s.Link.Bind(125);
                s.Link.Delivered(7500,.5);
                Host=Reload(s,previous:true);
                Check(Assignment(Host)==slot && Host.Job==old[slot] && Host.Link.DishId==125 &&
                    Host.Link.KWh>0,"0.5.28 save retains current job and link "+slot);
                if(slot<=ReserveJob+1){
                    Host=Reload(Host);
                    CheckSnapshot(Host,"migrated "+slot);
                    int limit=ReserveJob+2;
                    var left=new HashSet<int>(old.Skip(slot+1).Take(limit-slot-1));
                    for(int i=slot+1;i<limit;i++){
                        Host.Job=NextJob(i);
                        Check(left.Remove(Host.Job) && Assignment(Host)==i,"no lost jobs or replay after migration "+i);
                    }
                    Check(left.Count==0,"all remaining contracts accounted for");
                }
            }
        }
        Host=new MissionState{Job=ReserveJob,Stage=Work};
        MissionLedger.pending.Clear();
        MissionLedger.Settlements=0;
        MissionLedger.SetCrew(1);
        CompleteObjective(); CompleteObjective();
        Check(Host.Job==4 && MissionLedger.Settlements==1 && MissionLedger.pending.Values.Sum()==500,
            "independent one-time station battery payout");
    }
    static void ExpeditionChecks(){
        var s=new MissionState{Job=70,Stage=Work};
        s.RestoreRoster();
        var e=s.Expedition;
        Check(!e.CanStudy(3,false) && !e.CanStudy(5,true) && e.CanStudy(6,false) && !e.CanStudy(7,true),"prerequisites");
        e.LabPlaced=e.Search=e.LabVisited=true;e.LabX=232;e.LabZ=440;
        e.Files=15;e.Notice="Pelagos recovered.";
        Check(e.CaseSolved && !e.CanStudy(5,false) && e.CanStudy(5,true),"heart required");
        for(int i=0;i<30;i++){
            Check(e.CanStudy(i,true) && ExpeditionState.Studies[i].Cost is >0 and <=50,"affordable study "+i);
            e.Research|=1<<i;
            Check(!e.CanStudy(i,true),"no duplicate research "+i);
        }
        s.Blackout.Stage=BlackoutState.Hold;s.Blackout.Tower=123;s.Blackout.Seconds=99;
        RosterAction(s,10);RosterAction(s,13);RosterAction(s,22);
        CheckSnapshot(s,"case and countdown during contract switch");
        var t=Reload(s);
        Check(t.Expedition.CaseSolved && t.Expedition.Research==(1<<30)-1 && t.Expedition.LabPlaced &&
              t.Expedition.Search && t.Expedition.LabVisited && t.Expedition.LabX==232 && t.Expedition.LabZ==440 &&
              t.Blackout.Seconds==99 && t.Blackout.Tower==123 && t.Blackout.Stage==BlackoutState.Hold,"independent projects reload");
        using var save=new MemoryStream();
        e.Save(new BinaryWriter(save));
        var bytes=save.ToArray();
        for(int n=1;n<bytes.Length;n++){
            var target=new ExpeditionState();
            try{target.Load(new BinaryReader(new MemoryStream(bytes,0,n))); Check(false,"truncated expedition appendix");}
            catch(EndOfStreamException){Check(!target.CaseSolved && target.Research==0,"no partial unlock");}
        }
        var invalid=new ExpeditionState{Files=16};
        Check(!invalid.ValidSnapshot(),"unknown evidence bit rejected");
        invalid.Files=0;invalid.Research=8;
        Check(!invalid.ValidSnapshot(),"no advanced research before prerequisite");
        Console.WriteLine("Case recovery, all studies, blackout countdown, roster switches, save truncation and V8 snapshots checked.");
    }
    static void Main(){
        ExpeditionChecks();
        Check(Jobs.Length==378,"catalogue size");
        MissionPayments();
        ObjectivePayments();
        OpeningRoundTrips();
        WayfarerRoundTrips();
        RevisedObjectives();
        for(int at=5;at<=19;at++){
            Host=new MissionState{Stage=ComputerSetup};
            var seen=new HashSet<int>{0};
            for(int i=2;i<300;i++){
                WaterProduction.Low=i==at || (at==5 && i<5);
                Host.Job=NextJob(i);Host.Stage=Ready;
                if(i<=5)Check(Host.Job==(i switch {2=>12,3=>2,4=>1,_=>at==5 ? WaterJob : 3}),
                              "grid, weather, harvest, then water or consignment at "+i);
                Check(Assignment(Host)==i && seen.Add(Host.Job),"assignment "+i);
                if(Host.Job==ReserveJob)Check(i==(at<=7?8:7),"battery after first survey");
                if(Host.Job==13)Check(i==23,"cobalt at assignment 24");
            }
            Check(Host.WaterAt==at && NextJob(300)==LastWatch,"water schedule and finish");
        }
        for(int seed=-20;seed<=20;seed++){
            var seen=new HashSet<int>();
            for(int rot=0;rot<12;rot++){
                var page=new HashSet<int>();
                for(int i=0;i<12;i++){
                    int id=Offer(seed,rot,i);
                    Check(id>=300 && id<378 && page.Add(id),"unique offer");
                    seen.Add(id);
                }
            }
            Check(seen.Count==78,"all extras repeat");
        }
        var s=new MissionState{Job=19,Stage=Work};
        s.RestoreRoster();
        RosterAction(s,10); RosterAction(s,11); RosterAction(s,12);
        Check(SlotCount(s)==3 && s.Extras[2]==-1,"one story + two extras");
        s.Stage=Ready; RosterAction(s,21);
        Check(s.Extras[2]>=360 && SlotCount(s)==3,"three extras when paused");
        RosterAction(s,24);
        s.Waves=2; s.Chip=101; s.Scanned=12;
        RosterAction(s,23);
        s=Reload(s); RosterAction(s,24);
        Check(s.Chip==101 && s.Waves==2 && s.Scanned==12 && s.StoryJob==19,"survey round trip");
        s.Stage=Incoming; RosterAction(s,28); RosterAction(s,27);
        Check(s.Job>=360 && s.Extras[2]==s.Job,"flight lock");
        s.Stage=Work;
        RosterAction(s,27); RosterAction(s,21);
        Check(s.Job==19 && s.Extras[2]==-1 && s.Extras[1]>=0,"release, same rotation lock");
        Titan.SurfaceTime=2400;
        RefreshOffers(s);
        RosterAction(s,21);
        Check(s.ValidRoster() && s.Extras[2]>=360 && s.Rotation==1,"rotation accept");
        Titan.SurfaceTime=0;
        s=new MissionState{Job=Offer(7,0,0),Stage=Ready};
        s.RestoreRoster(); RosterAction(s,28);
        Check(s.ValidRoster(),"legacy ready extra remains valid after switching");
        RosterAction(s,25); RosterAction(s,10);
        Check(s.Extras[0]<0,"legacy extras stay claimed");
        int extra=Offer(7,0,9);
        int story=Array.FindIndex(Jobs,j=>j.Site?.Address==Jobs[extra].Site.Address);
        s=new MissionState{Job=story,Stage=Ready};
        s.RestoreRoster();
        Check(!SiteBusy(s,extra),"paused story leaves survey available");
        s.Scanned=11; s.Scanner=129; s.Waves=1;
        RosterAction(s,19);
        Check(s.Extras[0]==extra && SiteBusy(s,s.Job),"cannot resume before releasing matching extra");
        RosterAction(s,22); s.Scanned=3; s.Scanner=728;
        s=Reload(s);
        RosterAction(s,28);
        Check(s.Scanned==11 && s.Scanner==129 && s.Waves==1 && s.Job==story,"paused story retains survey");
        RosterAction(s,25);
        Check(!SiteBusy(s,s.Job),"released revisit permits story resume");
        s.Stage=Work;
        Check(SiteBusy(s,extra),"active story reserves its survey site");
        for(int stage=2;stage<=4;stage++){
            s=new MissionState{Job=19,Stage=1};
            s.RestoreRoster();
            RosterAction(s,10); RosterAction(s,11);
            RosterAction(s,25); RosterAction(s,23);
            s.Stage=stage;
            RosterAction(s,28); RosterAction(s,26);
            Check(s.Extras[0]==-1 && s.Extras[1]==s.Job && s.Stage==stage && s.ValidRoster(),"locked after slot hole "+stage);
            s=Reload(s);
            Check(s.StoryJob==19 && s.Job==s.Extras[1],"restore flight with hole "+stage);
        }
        Console.WriteLine($"378 payouts, 300 assignments, 15 water schedules, 4470 prior saves, weather unlock, 32 opening round trips and roster snapshots. {errors} failures");
        Environment.ExitCode=errors;
    }
}
