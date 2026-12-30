using System;
using Assets.Scripts;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Inventory;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Entities;
using Assets.Scripts.Objects.Items;
using UnityEngine;

namespace KrakenMare;

internal static partial class MissionControl
{
    internal readonly struct Contract
    {
        internal readonly string Name, Brief, A, B, Report, SiteAddress;
        internal readonly int QtyA, QtyB, BasePay;
        // Both the terminal and crew ledger use the same whole-credit total.
        // Round once, before dividing the reward. The repeatable flight
        // service is outside the 300 assignments and earns no bounty.
        internal readonly int Pay;
        internal readonly FieldSurvey Site;
        internal readonly StationGoal Goal;
        internal Contract(string name, string brief, string a=null, int qa=0, string b=null, int qb=0, int pay=0,
            FieldSurvey site=null, string report=null,StationGoal goal=null,string idA=null,string idB=null,bool flight=false)
        {
            Name=name; Brief=brief; A=a; QtyA=qa; B=b; QtyB=qb; BasePay=pay; Site=site; Report=report; Goal=goal;
            Pay=flight ? 0 : Math.Max(site==null ? 500 : 600,(pay*(site==null ? 6 : 7)+2)/4);
            SiteAddress=site?.Address;
            IdA=idA ?? (a==null?null:"Item"+a+"Ingot");
            IdB=idB ?? (b==null?null:"Item"+b+"Ingot");
        }
        internal readonly string IdA,IdB;
    }

    private static Contract[] Opening() => new Contract[]
    {
        new("Crew shelter","Establish a sealed shelter for the crew on Titan."),
        new("The first harvest","Grow switchgrass and set one hay aside. Keep one charcoal too.\nRecycle spare hay, centrifuge the slag and smelt the biomass."),
        new("Weather watch","Power an outdoor Weather Station within 100 m of this computer.\nAim a powered satellite dish at the Wayfarer. Even a small dish works.\n"+WeatherRelay.Target+"  •  No power transfer needed.\nKeep the dish powered and aimed to hear Mercer's storm calls."),
        new("First consignment","Orbital Control needs replacement hull plates.","Iron",40,"Copper",20,150),
        new("Signal return","Gale Watch needs replacement radio components.","Silicon",30,"Silver",15,225),
        new("Reinforce the hub","Build a reserve of carbon before committing your steel.","Steel",60,"Nickel",20,325),
        new("Shield the lab","Supply shielding and contacts for the orbital laboratory.","Lead",45,"Gold",15,400),
        new("Pressure seals","Ship the alloy stock for a new docking collar.","Electrum",25,"Steel",80,525),
        new("Last watch","Keep earning credits on open contracts or call a one-way flight to open space.\nEnter the capsule with an empty hand. Staying seated for 8 seconds commits you to launch.\nCheck life support, batteries and jetpack fuel before you leave.",flight:true),
        new("Beacon Point","The old mast has drifted out of calibration. Record the local pressure field.",
            pay:100,site:new("Mast",73,35,14,20)),
        new("Eastern Dunes","The last windstorm shifted the ridge. Map the depth of the new dune crest.",
            pay:175,site:new("Dunes",488,-244,24,30)),
        new("Impact Rim","Orbital radar picked up a buried reflector. Scan the western shoulder of the basin.",
            pay:250,site:new("Rim",792,-1080,32,45)),
        new("Restore the grid","Wire two wind turbines within 100 m of HQ or this terminal to a load or station battery. Check while both are generating.",pay:160),
        new("Into bedrock","Find cobalt near Blackwater HQ. Try dry land at X 16, Z 24 by the bridge.\nRun a Deep Miner over cobalt and switch on a Centrifuge anywhere on Titan. Separate cobalt and nickel from the dirty ore. Existing cobalt outposts count.",pay:220),
        new("The kitchen garden","Grow a living potato and a soybean plant at the same time. Check in before harvesting.",pay:190),
        new("Seed stock","Let wheat ripen until it has both grain and seed. Check in before harvesting.",pay:270)
    };
    // Save IDs are permanent. Interleave the surveys without reinterpreting a
    // cargo crate or passenger flight already in progress on an older world.
    private static readonly int[] OpeningOrder = { 0,12,2,1,3,9,4,14,10,13,5,15,6,11,7 };
    internal static readonly Contract[] Jobs = Catalogue();
    internal const int LastWatch=8;
    private const int Ready=0, Work=1, Incoming=2, Loading=3, Outgoing=4, Finished=5;
    // Keep the original job IDs in saves and network packets. The new second
    // assignment sits between the habitat and the original harvest contract.
    internal const int ComputerSetup=6;
    internal static bool ValidPhase(int job, int stage) =>
        job>=0 && job<Jobs.Length && (stage is >=Ready and <=Finished || job==0 && stage==ComputerSetup);
    internal const int AssignmentCount=300;
    // Fresh water retains a deadline of assignment 20. A shortage moves it
    // to the next handoff after the habitat sequence.
    internal const int WaterJob=19;
    // Bring the old Wind to storage project forward without reassigning
    // any saved job, survey chip or freight ID. Positions are zero-based.
    internal const int ReserveJob=51, FirstReserveSlot=7;
    private static int CatalogueSlot(int job,int stage,bool earlierHarvest)
    {
        if(stage==ComputerSetup)return 1;
        if(job==0)return 0;
        // A pre-0.5.20 crew that finished the harvest keeps that credit.
        if(job==2 && earlierHarvest)return 4;
        if(job==LastWatch || job>=AssignmentCount)return AssignmentCount-1;
        return job>=16 ? job : Array.IndexOf(OpeningOrder,job)+1;
    }
    internal static int ResumeReserve(MissionState s)
    {
        int next=s.StoryJob==WaterJob ? s.WaterAt :
            CatalogueSlot(s.StoryJob,s.StoryStage,s.EarlierHarvest)+1;
        return Math.Min(ReserveJob,Math.Max(FirstReserveSlot,next));
    }

    // First move the battery project, then give fresh water its absolute
    // deadline. Undo the same moves in reverse to find the next saved ID.
    private static int Forward(int slot,int from,int to) =>
        slot==from ? to : slot>=to && slot<from ? slot+1 : slot;
    private static int Reverse(int slot,int from,int to) =>
        slot==to ? from : slot>to && slot<=from ? slot-1 : slot;
    // Drill ID 13 used to be at catalogue index 10. Move it to index 22
    // before inserting the battery. Water then keeps its existing deadline.
    private const int DrillFrom=10,DrillTo=22;
    private static int WithReserve(int slot,MissionState s)=>Forward(
        s.Expedition.OldDrill ? slot : Reverse(slot,DrillTo,DrillFrom),ReserveJob,s.ReserveAt);
    internal static void MigrateDrill(MissionState s)
    {
        if(s.Expedition.ScheduleLoaded)return;
        // Old crews already drilling or past it must never replay the job.
        // For the two variable assignments use the actual saved position.
        s.Expedition.OldDrill=s.StoryJob switch {
            WaterJob=>s.WaterAt>DrillFrom,
            ReserveJob=>s.ReserveAt>DrillFrom,
            _=>CatalogueSlot(s.StoryJob,s.StoryStage,s.EarlierHarvest)>=DrillFrom
        };
    }

    internal static int Assignment(MissionState s)
    {
        int slot=CatalogueSlot(s.Job,s.Stage,s.EarlierHarvest);
        return Forward(WithReserve(slot,s),WithReserve(WaterJob,s),s.WaterAt);
    }
    private static int NextJob(int index)
    {
        if(Host.Job>=AssignmentCount || index>=AssignmentCount)return LastWatch;
        if(index>=5 && index<WaterJob && Host.WaterAt==WaterJob)
        {
            // An unavailable inventory must never interrupt a committed payment.
            try { if(WaterProduction.BelowReserve())Host.WaterAt=index; }
            catch(Exception ex){Debug.LogWarning("Blackwater deferred the water reserve check. "+ex.Message);}
        }
        index=Reverse(index,WithReserve(WaterJob,Host),Host.WaterAt);
        index=Reverse(index,ReserveJob,Host.ReserveAt);
        if(!Host.Expedition.OldDrill)index=Forward(index,DrillTo,DrillFrom);
        return index>=16 ? index : OpeningOrder[Math.Max(1,index-1)];
    }
    internal const double ApproachSeconds=22, DepartureSeconds=14;
    internal static MissionState Host {get; private set;}
    internal static MissionState State => GameManager.RunSimulation ? Host : MissionLink.Remote;
    private static MissionRocket model;
    private static OrbitalSimulation world;
    private static double nextPoll;
    private static bool visualError;
    private static float firstTick, manifestNoticeUntil;
    internal static bool Story => TitanModes.Story;
    private static bool Final(MissionState s) => s.Job==LastWatch;
    internal static bool LocalJob(MissionState s) => s.Job<3 || s.Job is >=12 and <=15 or WaterJob or ReserveJob || Jobs[s.Job].Goal!=null;
    internal static bool WeatherUnlocked(MissionState s)=>s!=null && s.StoryJob is not (0 or 12 or 2);
    internal static string Title(MissionState s)=>s.Stage==ComputerSetup ? "Mission computer" :
        s.Job==0 ? BlackwaterMission.Title : Jobs[s.Job].Name;
    internal static bool OpenWork => State is {Job:LastWatch,Stage:Ready or Work or Finished};
    internal static bool NeedsScan(MissionState s) => Jobs[s.Job].Site!=null && s.Chip==0;
    internal static bool CanAbort => State is {Job:>0, Stage: Work or Incoming or Loading};
    internal static bool Boarding => State is {Stage: Loading} s && Final(s);
    internal static bool VendingOption(MissionState s) => s is { Stage:Loading, Crate:>0 } &&
        !Final(s) && !LocalJob(s) && Jobs[s.Job].Site==null && MissionLanding.OnTradingPad(s);
    internal static int Revision => State?.Serial ?? -1;

    internal static string Status => State is { } s ?
        (Final(s) ? "Blackwater • Campaign complete" :
            s.Job>=AssignmentCount ? "Open contract • "+Jobs[s.Job].Name :
            $"{Assignment(s)+1:000} / {AssignmentCount}   {Title(s)}") :
        "Connecting to Orbital Control";

    internal static string ActionLabel => State is { } s ? s.Stage switch
    {
        Ready when Final(s) => "Prepare crew flight",
        Ready => "Start mission",
        ComputerSetup => "Check in",
        Work when LocalJob(s) => "Check objective",
        Work when Final(s) => "Call return rocket",
        Work when NeedsScan(s) => null,
        Work => "Call supply rocket",
        Incoming => null,
        Loading when Final(s) => null,
        Loading => s.ManifestReady ? "Confirm shipment" : "Check manifest",
        Outgoing => null,
        Finished => "Request crew flight",
        _ => null
    } : null;

    // The compact overlay and terminal read the same host snapshot. In
    // particular, a client must never evaluate the crew's habitat locally.
    internal static string NextStep(MissionState s)
    {
        if (s.Stage == ComputerSetup)
            return "Power the Titan Mission Motherboard. Select Missions → Check in.";
        if (s.Job == 0) return string.IsNullOrEmpty(s.Note) ? BlackwaterMission.Direction : s.Note;
        if (s.Stage == Ready) return Final(s)?"Campaign complete. Take open contracts or prepare a flight.":
            "At the computer, select Missions → Start mission.";
        if (s.Stage == Incoming)
        {
            int eta = (int)Math.Max(0,Math.Ceiling(s.Start + ApproachSeconds - Titan.SurfaceTime));
            return $"Rocket inbound in {eta} s    •    X {s.Point.x:F0}   Z {s.Point.z:F0}    •    Keep clear";
        }
        if (s.Stage == Outgoing) return Final(s) ? "Crew capsule ascending." : "Shipment accepted. Rocket ascending.";
        if (Final(s)) return s.Stage == Loading ? s.Note :
            "Open Missions to take a contract or call the return rocket.";
        if (s.Job == 1) return "Grow switchgrass. Keep one hay and one charcoal together.";
        if (s.Job == 2) return "Outdoor station ≤100 m  •  Powered dish 120° H / 40° V";
        if (s.Job == ReserveJob) return s.Note=="Mission active." ? "Charge a Station Battery within 100 m to 90%." : s.Note;
        if (s.Job == 13) return s.Note=="Mission active." ? "Cobalt drill near HQ at X 16, Z 24  •  Centrifuge online" : s.Note;
        var j = Jobs[s.Job];
        if(s.Job==WaterJob)return s.Note=="Mission active." ? "Produce 2 L of new water. Keep 2 L of liquid water stored." : s.Note;
        if(j.Goal!=null) return s.Note=="Mission active." ? j.Goal.Summary : s.Note;
        if(s.Job is >=12 and <=15) return s.Note=="Mission active." ? j.Brief : s.Note;
        if (j.Site!=null) return j.Site.Instruction(s);
        if (s.Stage != Loading) return $"Call a supply rocket in Missions    •    {j.QtyA} {j.A} + {j.QtyB} {j.B}";
        if (s.ManifestReady) return "Manifest ready. Missions → Confirm shipment.";
        return $"{(VendingOption(s)?"Crate or vending":"Orange crate")}    •    {j.A} {s.CountA}/{j.QtyA}    •    {j.B} {s.CountB}/{j.QtyB}";
    }

    // IMGUI requests this for layout, repaint and mouse events. The
    // weather row only needs new text when its displayed values change.
    private static (string name,bool live,int category,int seconds) weatherKey;
    private static string weatherRow;
    internal static string Details
    {
        get
        {
            var s=State;
            if (s==null) return "Waiting for the host’s mission record.";
            if (s.Stage==ComputerSetup)
                return (string.IsNullOrEmpty(s.Note) ? "Habitat secure." : s.Note)+"\n"+
                    "Fit the Titan Mission Motherboard in a finished computer. Connect power, switch it on and unlock it.\n"+
                    $"Select Missions on the screen within 4 m.\nSelect Check in to establish contact with Orbital Control.   •   {Jobs[0].Pay} cr total";
            if (s.Stage==Finished) return s.Note + "\nTake another open contract or call a flight for another crew member.\nOne departure per player. Flights end in open space. Bring EVA gear.";
            Contract j=Jobs[s.Job];
            string body=s.Job==0 ? $"Blackwater HQ • {BlackwaterMission.Address}\n{BlackwaterMission.Brief}" : j.Brief;
            if (s.Job==0 || s.Job==1) body+=$"\nChecked automatically.   •   {j.Pay} cr total";
            else if (LocalJob(s) && j.Pay>0)
                body+=(j.Goal!=null?"\n"+j.Goal.Summary:"")+$"\nSelect Check objective when ready.   •   {j.Pay} cr total";
            else if (j.Site!=null) body+="\n"+j.Site.Description(s);
            else if (j.Pay>0)
            {
                body += $"\n{j.A}  {(s.Stage==Outgoing?j.QtyA:s.CountA)}/{j.QtyA}    •    {j.B}  {(s.Stage==Outgoing?j.QtyB:s.CountB)}/{j.QtyB}    •    {j.Pay:N0} cr total";
                if (s.Stage==Work) body+="\nOptional smoke grenade within 100 m. Clear pads take priority.";
            }
            if (s.Stage is Incoming or Loading or Outgoing)
            {
                Vector3 p=s.Point;
                body += $"\n{s.Surface}  •  X {p.x:F0}   Y {p.y:F1}   Z {p.z:F0}";
                if (s.Stage==Incoming) body+=$"\nTouchdown in {Math.Max(0,Math.Ceiling(s.Start+ApproachSeconds-Titan.SurfaceTime))} s. Keep clear.";
                if (s.Stage==Loading && !Final(s)) body+=j.Site!=null
                    ? "\nLoad only this survey’s data chip in the orange crate."
                    : VendingOption(s) ? "\nCounts show the crate. Select Use vending stock to draw the rest from powered machines on this pad’s data network. Crate surplus drops below."
                    : "\nUnload supplies first. Extra cargo drops under the rocket.";
                if (s.Stage==Outgoing) body+="\nAscent in progress.";
            }
            if (!string.IsNullOrEmpty(s.Note)) body+="\n"+s.Note;
            if (WeatherUnlocked(s) && !WeatherRelay.Live)
                body+="\nForecast offline  •  Power a dish and aim at "+WeatherRelay.Target;
            if (WeatherRelay.Live && Titan.Read(out var weather) && weather.Mode>0)
            {
                int seconds=(int)Math.Ceiling(weather.Mode==2?weather.Remaining:weather.Until);
                var key=(weather.Name,weather.Mode==2,weather.Category,seconds);
                if(weatherKey!=key){
                    weatherKey=key;
                    weatherRow=$"\nWeather  /  Category {weather.Category}  •  {weather.Name}  •  {(weather.Mode==2?"clears":"arrives")} in {seconds/60}:{seconds%60:00}";
                }
                body+=weatherRow;
            }
            return body;
        }
    }

    internal static void Request(long boardId,int action)
    {
        if (!Story || State==null || TitanListener.Quiet) return;
        if (action==3) { MissionRadio.Replay(State.Job); return; }
        if (action==1 && State.Stage==Loading && State.ManifestReady) action=5;
        if (action is 1 or 2 or 5 or 7 or MissionIntent.ShipFromVending or >=10 and <=28
            or WayfarerState.Connect or WayfarerState.Disconnect or >=160 and <=167 or >=180 and <=189 or >=200 and <=223)
            MissionLink.Request(boardId,action,State.Serial);
    }

    internal static void Commit(){if(Host!=null)Host.Serial++;}

    internal static void Reset()
    {
        WeatherRelay.Reset();
        Expeditions.Reset();
        Blackout.Reset();
        Wayfarer.Reset();
        MissionFlight.Reset();
        WaterProduction.Reset();
        MissionLink.Reset();
        MissionLedger.Reset();
        MissionBoard.Reset();
        model?.Dispose(); model=null;
        nextPoll=manifestNoticeUntil=0; world=null; visualError=false; Host=null; MissionCargo.Reset();
    }

    internal static void Tick(Front front)
    {
        if (!Story)
        {
            if(GameManager.RunSimulation)WeatherRelay.Poll(true,front.Seconds);
            Wayfarer.Reset();
            MissionLink.Tick();
            DrawTraffic(front.Seconds);
            return;
        }
        if (!ReferenceEquals(world,OrbitalSimulation.System))
        {
            Reset();
            world=OrbitalSimulation.System;
            firstTick=Time.unscaledTime;
            if (GameManager.RunSimulation)
            {
                Host=MissionLedger.Restore();
                Host.RestoreRoster();
                MigrateDrill(Host);
                if(Host.StoryJob==WaterJob && Host.StoryStage==Work)WaterProduction.Tick();
                if (Host.Job==0 && Host.Stage==Ready) Move(Work,BlackwaterMission.Status);
            }
        }
        if (!GameManager.RunSimulation) MissionLink.Tick();
        MissionFlight.Tick(State,front.Seconds);
        if (Host!=null)
        {
            var s=Host;
            RefreshOffers(s);
            double elapsed=front.Seconds-s.Start;
            if (s.Stage==Incoming && elapsed>=ApproachSeconds) Touchdown();
            if (s.Stage==Loading && Final(s) && MissionFlight.Departing(s,front.Seconds) is {} passenger)
                ReturnFlight(passenger);
            if (s.Stage==Outgoing && front.Seconds-s.Start>=(Final(s)?MissionFlight.Duration:DepartureSeconds))
            {
                if (Final(s)) Move(Finished,"Flight concluded. Other crew can still request extraction.");
                else Advance(s.Note);
            }
            if (front.Seconds>=nextPoll || nextPoll-front.Seconds>2)
            {
                nextPoll=front.Seconds+1;
                WeatherRelay.Poll(WeatherUnlocked(s),front.Seconds);
                Wayfarer.Poll(s);
                try{
                    if(Expeditions.Poll(s))Commit();
                    if(Blackout.Tick(s,front.Seconds))MissionLink.Refresh();
                }catch(Exception ex){AlienDirector.Warn(ex);}
                MissionLedger.Settle();
                // Previously advanced crews already used the computer in 0.4.1.
                // The native objective list can arrive after the saved ledger.
                if (s.Job>0 && BlackwaterMission.Find(BlackwaterMission.Computer) is {Completed:false} legacy)
                    legacy.Triggered=legacy.Completed=true;
                if (s.Stage==ComputerSetup && BlackwaterMission.Find(BlackwaterMission.Computer) is {} setup)
                    setup.Triggered=true;
                if (s.StoryJob==2 && !s.EarlierHarvest &&
                    BlackwaterMission.Find(BlackwaterMission.Harvest) is { Triggered:true, Completed:false } early)
                    early.Triggered=false;
                if (s.Stage==Work && s.Job<2) CheckSurvival();
                if (s.Stage==Work && s.Job==WaterJob)
                {
                    WaterProduction.Tick();
                    double made=Math.Floor(WaterProduction.Progress*100)/100;
                    if(made<2)s.Note=$"Water made {made:F2}/2 L. Keep 2 L of liquid water stored.";
                    else if(!s.Note.Contains("Liquid stored"))s.Note="Production complete. Store 2 L of liquid water and check in.";
                }
                PollRoster(s,front.SeaLevel);
                if (s.Stage==Work && Jobs[s.Job].Site is { } site)
                    site.Tick(s,front.SeaLevel);
                if (s.Stage==Loading && !Final(s) && Time.unscaledTime-firstTick>5 &&
                    Time.unscaledTime>=manifestNoticeUntil) ReadCrate(false);
            }
        }
        if (GameManager.RunSimulation) MissionLink.Tick();
        DrawTraffic(front.Seconds);
    }

    private static void DrawTraffic(double now)
    {
        StoreFlight.Tick(now);
        var flight=StoreFlight.Current ?? State;
        if(model==null && flight?.Stage is not (Incoming or Loading or Outgoing))return;
        if(!visualError && !Application.isBatchMode && !GameManager.IsBatchMode)
            try { (model??=new MissionRocket()).Tick(flight,now); }
            catch(Exception ex){visualError=true;model?.Dispose();model=null;Debug.LogWarning("Blackwater rocket visual unavailable. "+ex);}
    }

    private static void Move(int phase,string note)
    {
        manifestNoticeUntil=0;
        Host.Stage=phase; Host.Note=note; Host.Start=Titan.SurfaceTime; Host.Serial++;
        Host.Debrief=0;
        Host.CountA=Host.CountB=0; Host.ManifestReady=false;
        if (phase is Ready or Work or ComputerSetup) { Host.Point=default; Host.Surface=""; Host.Crate=0; Host.Capsule=Host.Rider=0; }
    }

    private static void Advance(string note)
    {
        int old=Host.Job;
        if(old>=AssignmentCount){
            ReleaseExtra(Host,Array.IndexOf(Host.Extras,old),note);
            return;
        }
        bool computer=Host.Stage==ComputerSetup;
        int next=Assignment(Host)+1;
        Host.Job=NextJob(next);
        Host.Waves=0;
        Host.WaveNoticeUntil=0;
        if(old==WaterJob)WaterProduction.Reset();
        string report=computer?"I’ve got your screen up here now. Welcome back, Blackwater.":Debrief(old);
        string payment=Jobs[old].Pay>0 ? "\n"+note : "";
        if(report.Length+payment.Length>200)report=report.Substring(0,Math.Max(0,199-payment.Length))+"…";
        Move(Ready,report+payment);
        Host.Debrief=computer?-1:old+1;
    }

    private static void CheckSurvival()
    {
        string id=Host.Job==0?BlackwaterMission.Home:BlackwaterMission.Harvest;
        if (Host.Job==0){Host.Shelter=BlackwaterMission.Needs; Host.Note=BlackwaterMission.Status;}
        if (Host.Job==1 && BlackwaterMission.Find(id) is { Completed:false } harvest)
        {
            if (!harvest.Triggered) harvest.Triggered = true;
            // Dismissed hints are skipped by the stock evaluator. Keep the
            // mission playable with hints disabled, even on a headless server.
            bool hay=false, carbon=false;
            foreach(var thing in OcclusionManager.AllThings.Active())
            {
                if(thing is not Item item || !item || item.IsCursor || item.IsBeingDestroyed ||
                    item.PrefabName is not ("ItemCropHay" or "ItemCharcoal") || item.GetQuantity<1) continue;
                if(item.PrefabName=="ItemCropHay") hay=true; else carbon=true;
                if(!hay || !carbon) continue;
                harvest.Completed=true;
                break;
            }
            Host.Note=$"Hay  {(hay?1:0)}/1   •   Charcoal  {(carbon?1:0)}/1";
        }
        if (BlackwaterMission.Find(id)?.Completed!=true) return;
        CompleteObjective();
    }

    // Shelter and terminal check-in are distinct assignments sharing save ID
    // zero. Commit the new phase before settling the crew's pending credits.
    // A freight departure already pays in Ship and must never pay in Advance.
    private static void CompleteObjective()
    {
        if(Host.Stage is not (Work or ComputerSetup) || !LocalJob(Host))return;
        if(Host.Stage==ComputerSetup && BlackwaterMission.Find(BlackwaterMission.Computer)?.Completed!=true)return;
        int pay=Jobs[Host.Job].Pay;
        int crew=MissionLedger.Award(pay,Assignment(Host));
        if(crew==0)return;
        string receipt=$"{pay:N0} credits shared across {crew} online crew.";
        if (Host.Job==0 && Host.Stage==Work && BlackwaterMission.Find(BlackwaterMission.Computer)?.Completed!=true)
        {
            Move(ComputerSetup,"Habitat secure. "+receipt);
            Host.Debrief=1;
            if (BlackwaterMission.Find(BlackwaterMission.Computer) is {} setup) setup.Triggered=true;
        }
        else Advance(receipt);
        MissionLedger.Settle();
    }

    private static void CheckIn()
    {
        if (Host.Stage!=ComputerSetup || Host.Job!=0 || BlackwaterMission.Find(BlackwaterMission.Home)?.Completed!=true ||
            BlackwaterMission.Find(BlackwaterMission.Computer) is not {} setup || MissionLedger.CountReady()==0)return;
        setup.Triggered=true;
        setup.Completed=true;
        CompleteObjective();
    }

    internal static void Act(int action,Vector3 origin,Human caller)
    {
        var s=Host;
        if (s==null || !GameManager.RunSimulation || !Story) return;
        if (s.Stage==ComputerSetup)
        {
            // MissionLink has rechecked the physical board, power, range,
            // operator and revision on the host for this specific button press.
            if(action==1)CheckIn();
            return;
        }
        if(action is >=160 and <=167 or >=180 and <=189 or >=200 and <=223)
        {
            try{
                if(action<180 || action>=200)Expeditions.Act(s,caller,origin,action);
                else if(!Blackout.Handle(s,caller,origin,action,Titan.SurfaceTime))return;
            }catch(Exception ex){
                if(action<180 || action>=200)s.Expedition.Notice="Check your hands and lab equipment before trying again.";
                else s.Blackout.Info="Operation interrupted. Check the linked equipment.";
                Debug.LogWarning("Titan expedition request interrupted. "+ex.Message);
            }
            Commit();
            return;
        }
        if(action is WayfarerState.Connect or WayfarerState.Disconnect)
        {
            Wayfarer.Act(s,action,origin);
            return;
        }
        if(action is >=10 and <=28)
        {
            RosterAction(s,action);
            return;
        }
        if(action==5 && s.Stage==Loading && !Final(s) && s.ManifestReady) {Ship();return;}
        if(action==MissionIntent.ShipFromVending)
        {
            if (caller && VendingOption(s)) Ship(caller);
            return;
        }
        if(action==7 && s.Stage==Work && s.Chip!=0 && Jobs[s.Job].Site!=null)
        {
            FieldSurvey.Clear(s);
            Move(Work,"Old recording voided. Deploy the beacon at the same site for a replacement.");
            return;
        }
        if (action==2)
        {
            if(s.Stage==Incoming) Move(Work,"Approach cancelled. The contract remains open.");
            else if (s.Stage==Loading && Final(s))
            {
                if(MissionFlight.Recall(s,out string reason)) Move(Work,"Return flight cancelled.");
                else s.Note=reason;
            }
            else if(s.Stage==Loading)
            {
                var box=Box();
                if (!box || box.HasOccupiedSlot || !AtHatch(box)) {s.Note="Return the empty crate to the rocket before recall.";return;}
                OnServer.Destroy(box);
                Move(Work,"Empty rocket recalled. The contract remains open.");
            }
            else if(s.Stage==Work && s.Job>=AssignmentCount)ReleaseExtra(s,Array.IndexOf(s.Extras,s.Job),null);
            else if(s.Stage==Work && s.Job!=0)
            {
                if(s.Job==WaterJob)WaterProduction.Pause();
                Move(Ready,"Assignment paused. Progress and inventory kept.");
            }
            return;
        }
        if(action!=1) return;
        if(s.Stage==Finished && Final(s))
        {
            if (MissionLedger.HasFlown(caller.OwnerClientId)) {s.Note="You have already used your flight.";return;}
            Move(Work,"Flight service open. Select Call return rocket when ready.");return;
        }
        if(s.Stage==Ready)
        {
            if(!Final(s) && SlotCount(s)>=3){s.Note="Three active contracts. Complete or release one to resume the story.";return;}
            if(SiteBusy(s,s.Job)){
                s.Note="A contract already covers this site. Finish or release it before starting this survey.";
                s.Serial++;
                return;
            }
            Move(Work,"Mission active.");
            if(s.Job==WaterJob)WaterProduction.Tick();
            if(s.Job<2) CheckSurvival();
            return;
        }
        if(s.Stage==Work)
        {
            if(s.Job<2){ CheckSurvival();return; }
            if(s.Job==2){ CheckWeatherKit(origin);return; }
            if(LocalJob(s))
            {
                var job=Jobs[s.Job];
                if(MissionLedger.CountReady()==0)return;
                bool ready=s.Job==WaterJob ? WaterProduction.Check(out s.Note) :
                    job.Goal!=null ? job.Goal.Check(origin,out s.Note) : FieldObjectives.Check(s.Job,origin,out s.Note);
                if(!ready)return;
                CompleteObjective();
                return;
            }
            if(NeedsScan(s)) return;
            CallRocket(origin);return;
        }
        if(s.Stage==Loading && !Final(s)) ReadCrate(true);
    }

    private static void CheckWeatherKit(Vector3 origin)
    {
        if(MissionLedger.CountReady()==0 || !FieldObjectives.Check(2,origin,out Host.Note))return;
        if(!WeatherRelay.Check(out Host.Note))return;
        CompleteObjective();
        if(WeatherUnlocked(Host))WeatherRelay.Poll(true,Titan.SurfaceTime,true);
    }

    internal static Vector3 Guidance(Vector3 board)
    {
        if(PickupSignal.Find(board,out var signal))return signal;
        Vector3 origin=board;
        float best=100*100;
        foreach(var thing in ITrackable.Trackables)
        {
            if(thing is not Beacon b || !b || b.PrefabName!=MissionBoard.BeaconId ||
                b.ParentSlot!=null || b.IsBeingDestroyed || b.IsCursor || !b.OnOff || !b.Powered ||
                b.IsBeingDragged || b.Velocity.sqrMagnitude>.04f) continue;
            float d=(b.Position-board).sqrMagnitude;
            if(d>best) continue;
            origin=b.Position; best=d;
        }
        return origin;
    }

    private static void CallRocket(Vector3 board)
    {
        if(StoreFlight.Current!=null)
        {
            Host.Note="Store delivery in progress. Wait for the ship to clear the site.";
            return;
        }
        Vector3 origin=Guidance(board);
        if(!MissionLanding.TryFind(origin,out var point,out var kind))
        {
            Host.Note="No safe site within 100 m. Clear the approach or mark another site.";return;
        }
        Host.Point=point; Host.Surface=kind;
        Move(Incoming,origin==board?"Guidance from the mission terminal.":"Guidance from the pickup signal.");
    }

    private static void Touchdown()
    {
        var s=Host;
        if (!MissionLanding.StillClear(s.Point,s.Surface,out var measured))
        {
            Move(Work,"Approach obstructed or flooded. Clear the site and call again.");return;
        }
        s.Point=measured;
        if(Final(s))
        {
            if(MissionFlight.Land(s,out string reason))Move(Loading,reason);
            else Move(Work,reason);
            return;
        }
        DynamicThing crate;
        try {crate=OnServer.Create<DynamicThing>("DynamicCrate",Hatch(s),Quaternion.identity);}
        catch(Exception ex)
        {
            Debug.LogWarning("Blackwater cargo deployment failed. "+ex.Message);
            Move(Work,"Crate deployment failed. Call again.");return;
        }
        if (!crate || crate.ReferenceId<=0) {Move(Work,"Crate deployment failed. Call again.");return;}
        s.Crate=crate.ReferenceId;
        s.WelcomeParcel=0;
        s.CargoPadId=0;
        Move(Loading,"Cargo hatch open.");
        try
        {
            if (MissionLanding.OnTradingPad(s)) s.CargoPadId=MissionLanding.CargoPad(s)?.ReferenceId ?? 0;
            crate.RenameThing(s.Job>=AssignmentCount ? "BW / Orbital resupply" : $"BW {Assignment(s)+1:000} / {Jobs[s.Job].Name}");
            var paint=GameManager.GetColorSwatch("Orange");
            if(paint!=null) crate.SetCustomColor(paint);
            // Supply one small carbon reserve per contract, never per recall.
            if (Jobs[s.Job].Site==null && !s.Supplied)
            {
                var cargo=Prefab.Find<Item>("ItemBiomass");
                var slot=cargo ? crate.GetNextFreeSlot(cargo) : null;
                if (slot==null) return;
                s.Supplied=true;
                var parcel=OnServer.Create<Item>(cargo,slot);
                if (parcel) s.WelcomeParcel=parcel.ReferenceId;
                if (parcel is IQuantity stack) stack.SetQuantity(Math.Min(4,stack.GetMaxQuantity));
            }
        }
        catch(Exception ex){Debug.LogWarning("Blackwater crate preparation incomplete. "+ex.Message);}
    }

    internal static Vector3 Hatch(MissionState s) => s.Point + new Vector3(0,.75f,1.95f);
    private static DynamicThing Box() => Host.Crate>0 && Thing.TryFind<DynamicThing>(Host.Crate,out var crate) &&
        crate && !crate.IsBeingDestroyed && crate.PrefabName=="DynamicCrate" ? crate:null;
    private static bool AtHatch(DynamicThing crate) => crate.ParentSlot==null && !crate.IsBeingDragged &&
        (crate.Position-Hatch(Host)).sqrMagnitude<=4 && crate.Velocity.sqrMagnitude<.25f;

    private static bool ReadCrate(bool verbose, Human vendingUser=null)
    {
        var s=Host;
        Contract job=Jobs[s.Job];
        MissionCargo.Reset();
        s.CountA=s.CountB=0; s.ManifestReady=false;
        var box=Box();
        if(!box)
        {
            if(verbose) Move(Work,"Cargo crate lost. Call for a replacement.");
            return false;
        }
        if(!AtHatch(box))
        {
            s.Note="Return the marked crate to the hatch and release it.";
            return false;
        }
        s.ManifestReady=job.Site!=null ? FieldSurvey.Inspect(s,box) : MissionCargo.Inspect(s,job,box,vendingUser);
        return s.ManifestReady;
    }

    private static void Ship(Human vendingUser=null)
    {
        if(MissionLedger.CountReady()==0){Host.Note="No connected crew. Shipment held.";return;}
        if(!ReadCrate(true,vendingUser))
        {
            if (vendingUser && Host.Stage==Loading)
            {
                manifestNoticeUntil=Time.unscaledTime+8f;
                Host.Serial++;
            }
            return;
        }
        Contract job=Jobs[Host.Job];
        var crate=Box();
        if(!crate) return;
        Item chip=null;
        if(job.Site!=null)
        {
            if(!Thing.TryFind(Host.Chip,out chip) || !chip || chip.ParentSlot?.Parent!=crate) return;
        }
        else if(!MissionCargo.ReturnSurplus(Host,vendingUser))
        {
            // Keep a blocked hatch explanation visible across automatic
            // manifest refreshes. A manual recheck still works immediately.
            manifestNoticeUntil=Time.unscaledTime+6f;
            Host.ManifestReady=false;
            Host.Serial++;
            return;
        }
        // The cargo is committed. Invalidate outstanding crew confirmations
        // before removing the crate and crediting the online accounts.
        Host.Crate=0;
        Host.Supplied=false;
        Move(Outgoing,"Cargo accepted.");
        int n=MissionLedger.Award(job.Pay,Host.Job);
        Host.Note=$"{job.Pay:N0} credits shared across {n} online crew.";
        try{
            if(chip) { FieldSurvey.Clear(Host); OnServer.Destroy(chip); }
            else MissionCargo.Consume();
        }catch(Exception ex){Debug.LogWarning("Blackwater cargo cleanup interrupted. "+ex.Message);}
        try{if(crate && !crate.IsBeingDestroyed)OnServer.Destroy(crate);}
        catch(Exception ex){Debug.LogWarning("Blackwater crate cleanup interrupted. "+ex.Message);}
        MissionLedger.Settle();
    }

    private static void ReturnFlight(Human caller)
    {
        if(MissionLedger.HasFlown(caller.OwnerClientId)){Host.Note="You have already used your flight.";return;}
        if(!MissionFlight.Begin(Host,caller,out string reason)){Host.Note=reason;return;}
        MissionLedger.RecordFlight(caller.OwnerClientId);
        Move(Outgoing,"Crew capsule climbing. Blackwater remains available.");
    }
}
