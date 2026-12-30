using System;
using Assets.Scripts;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Inventory;
using Assets.Scripts.Networking;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Entities;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.Objects.Pipes;
using TerrainSystem;
using UnityEngine;
using static KrakenMare.BlackoutState;

namespace KrakenMare;

internal static partial class Blackout
{
    internal const int FirstAction=180, Reward=5000;
    internal static readonly string[] Names={"Relay Spur","West Notch","Broken Cape"};
    private static readonly Vector3[] centres={new(228,0,-132),new(-276,0,-204),new(216,0,180)};
    private static double lastTick=-1;
    private static bool busy;
    internal static Vector3? Signal {get;private set;}
    // The extraction assignment still has its original saved ID of eight.
    internal static bool Open(MissionState s)=>(s.StoryJob>=59 || s.StoryJob==MissionControl.LastWatch) && s.Expedition.CaseSolved;
    internal static bool AtHive(MissionState s,Vector3 point)=>s?.Blackout.Stage==Hive &&
        (s.Blackout.Nest-point).sqrMagnitude<=24*24;

    // All attempts in the same encounter window must agree or a rejected
    // placement just rerolls on the next terrain probe.
    internal static bool Suppress(Vector3 point)
    {
        var b=MissionControl.Host?.Blackout;
        if(b==null || b.Cleared==0 || AlienDirector.BlackoutWindow%4==0)return false;
        for(int i=0;i<b.Cleared;i++)
        {
            Vector3 delta=centres[i]-point;
            if(delta.x*delta.x+delta.z*delta.z<=185*185)return true;
        }
        return false;
    }
    private static bool Online(Human h)=>h && h.ReferenceId>0 && !h.IsCursor &&
        !h.IsBeingDestroyed && h.State==EntityState.Alive && !h.IsSleeping &&
        h.OrganBrain && (h.IsLocalPlayer || h.OrganBrain.IsOnline);

    private static Human Defender(Vector3 point,float radius)
    {
        foreach(var h in Human.AllHumans)
            if(Online(h) && (h.Position-point).sqrMagnitude<=radius*radius)return h;
        return null;
    }

    private static bool Built(Device d,string id)=>d && d.ReferenceId>0 && !d.IsCursor &&
        d.PrefabName==id && !d.IsBeingDestroyed && d.GridController==GridController.World &&
        d.IsStructureCompleted && WorldManager.HasGravityAtHeight(d.Position.y);
    private static bool Powered(Device d)=>!d.IsBroken && d.Powered && d.OnOff;
    private static bool Clear(Device d)=>!Physics.SphereCast(d.Position+Vector3.up*5.6f,.4f,
        Vector3.up,out _,50,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);

    private static bool Locate(BlackoutState b,Vector3 origin,float sea)
    {
        var positions=new System.Collections.Generic.List<Vector3>(4);
        foreach(var d in Device.AllDevices.Active()){
            if(!Built(d,Sensor) || !Powered(d) || (d.Position-origin).sqrMagnitude>10000 ||
               !AlienTerrain.Dry(d.Position,sea))continue;
            bool baseline=false;
            var location=d.Position;
            foreach(var other in positions){
                var delta=other-location;
                if(delta.x*delta.x+delta.z*delta.z>=144){baseline=true;break;}
            }
            if(!baseline){positions.Add(location);continue;}
            // These are dry campaign survey sites. If a player has built on
            // the centre, try adjacent ground instead of targeting their roof.
            for(int i=0;i<=16;i++){
                Vector3 site=centres[b.Sector]+Quaternion.Euler(0,i*45,0)*Vector3.right*(i==0?0:i<=8?9:17);
                site.y=VoxelConstants.Size-1;
                if(!AlienTerrain.Ground(site,VoxelConstants.Size,sea,out var p,out var support) || support)continue;
                b.Nest=p;
                b.Move(Hive,"Mercer  /  Two echoes. The second one is answering us.");
                return true;
            }
            b.Info="No clear ground at the echo. Wait for the tide to fall and try again.";
            return true;
        }
        b.Info="Need two powered sensors at least 12 m apart within 100 m of this computer.";
        return true;
    }

    private static Device SelectSilo(Vector3 origin,Vector3 target)
    {
        Device silo=null;
        float best=100*100;
        foreach(var d in Device.AllDevices.Active()){
            if(!Built(d,Silo) || !Powered(d) || (d.Position-target).sqrMagnitude<60*60)continue;
            float range=(d.Position-origin).sqrMagnitude;
            if(range<=best && Clear(d)){best=range;silo=d;}
        }
        return silo;
    }

    private static bool Feed(Human actor)
    {
        Stackable Sheets(Slot slot)=>slot is { IsLocked:false } && slot.Get() is Stackable stack &&
            stack && stack.ParentSlot==slot && !stack.IsCursor && !stack.IsBeingDestroyed && !stack.IsBeingDragged &&
            stack.PrefabName=="ItemSteelSheets" && stack.Quantity>=4 ? stack : null;
        var steel=Sheets(actor.LeftHandSlot) ?? Sheets(actor.RightHandSlot);
        if(!steel)return false;
        if(steel.Quantity==4)OnServer.Destroy(steel);
        else steel.SetQuantity(steel.Quantity-4);
        return true;
    }

    internal static bool Handle(MissionState state,Human actor,Vector3 origin,int action,double now)
    {
        if(!GameManager.RunSimulation || NetworkManager.IsClient || !ReferenceEquals(state,MissionControl.Host) ||
           state==null || !Online(actor) || !Titan.Read(out var front) || !double.IsFinite(now) || now<0 ||
           busy || action!=FirstAction+state.Blackout.Stage)return false;
        busy=true;
        try{
            var b=state.Blackout;
            switch(b.Stage){
                case Done:
                    if(b.Sector>=Sectors-1 || !Open(state))return false;
                    b.Sector++;b.Tower=0;b.Collected=false;
                    b.Nest=b.Base=default;
                    goto case Locked;
                case Locked:
                    if(!Open(state))return false;
                    b.Move(Listen,"Mercer  /  The floor keeps ticking after the drills stop. Get a fix on it.");
                    break;
                case Listen:return Locate(b,origin,front.SeaLevel);
                case Confirm:
                    if(!WeatherRelay.Check(out b.Info))return true;
                    b.Move(Build,"Mercer  /  Wayfarer confirms the chambers join under the ridge. We have a target.");
                    break;
                case Build:
                    var tower=SelectSilo(origin,b.Nest);
                    if(!tower){b.Info="No suitable silo. Check distance, power, switch and overhead clearance.";break;}
                    b.Tower=tower.ReferenceId;
                    b.Base=tower.Position;
                    b.Move(Charge,"Mercer  /  Control link established. Feed four steel sheets to begin assembly.");
                    break;
                case Charge:
                    if(b.Seconds>0)return false;
                    if(!Ready(b,out _))return true;
                    if(!Feed(actor)){b.Info="Hold a stack of at least four steel sheets in one hand.";break;}
                    b.Seconds=1;
                    b.Info="Silo fabricator engaged. Keep 2 kW online.";
                    break;
                case Hold:
                    if(b.Seconds>0 || !Ready(b,out _))return b.Seconds==0;
                    b.Seconds=1;
                    b.Info="Mercer  /  They're coming for the silo. Keep a defender within 45 m.";
                    break;
                case BlackoutState.Fire:
                    if(b.Flying || !Ready(b,out var d))return !b.Flying;
                    if(!Clear(d)){b.Info="Launch inhibited. Clear the space above the silo.";break;}
                    b.Launch=now;
                    b.Info="Mercer  /  Doors cycling. Follow the light over the ridge.";
                    break;
                default:return false;
            }
            return true;
        }finally{busy=false;}
    }

    private static bool Ready(BlackoutState b,out Device d)
    {
        if(!Thing.TryFind<Device>(b.Tower,out d) || !Built(d,Silo)){
            b.Tower=0;
            b.Move(Build,"Silo disconnected. Rebuild and link a new silo to resume.");
            return false;
        }
        if(Powered(d))return true;
        b.Info="Sequence paused. Restore the silo and its 2 kW supply.";
        return false;
    }

    private static void Survey(MissionState state,BlackoutState b,float sea)
    {
        Beacon active=null;
        foreach(var item in ITrackable.Trackables){
            if(item is not Beacon dish || !dish || dish.PrefabName!=MissionBoard.SurveyId ||
               !AtHive(state,dish.Position) || !dish.OnOff || !dish.Powered || dish.IsBroken ||
               !FieldSurvey.Grounded(dish,sea))continue;
            active=dish;
            if(dish.ReferenceId==b.Scanner)break;
        }
        b.Scanner=active?active.ReferenceId:0;
        if(!active || !Defender(active.Position,45)){
            b.Info=active?"Return to within 45 m to defend the beacon.":"Waiting for an active Titan survey beacon at the nest.";
            return;
        }
        Signal=active.Position;
        b.Info="Mercer  /  Movement beneath you. Keep the dish turning.";
        b.Seconds++;
        AlienDirector.BlackoutPulse(b,active.Position,sea);
        if(b.Seconds<ScanTime)return;
        Signal=null;
        b.Move(Confirm,"Mercer  /  We have the shape of it. Get me a clear line to the Wayfarer.");
        if(!state.Scanning(active.ReferenceId) && active.InteractOnOff!=null)OnServer.Interact(active.InteractOnOff,0);
    }

    // Only the main simulation may advance, debit materials or issue loot.
    // No clock catch-up on load. Participants must defend each powered tick.
    internal static bool Tick(MissionState state,double now)
    {
        if(!GameManager.RunSimulation || NetworkManager.IsClient || state==null || busy ||
            !ReferenceEquals(state,MissionControl.Host) || !double.IsFinite(now))return false;
        var b=state.Blackout;
        if(b.Stage is not (Hive or Charge or Hold or BlackoutState.Fire or Inspect)){Signal=null;return false;}
        if(now>=lastTick && now-lastTick<.99)return false;
        lastTick=now;
        if(!Titan.Read(out var front))return false;
        Signal=null;
        var old=(b.Stage,b.Seconds,b.Info,b.Scanner,b.Collected);
        switch(b.Stage){
            case Hive:Survey(state,b,front.SeaLevel);break;
            case Charge:
                if(b.Seconds==0 || !Ready(b,out _))break;
                b.Info="Missile fabrication and reserve charging underway.";
                if(++b.Seconds>=ChargeTime)b.Move(Hold,"Mercer  /  Loaded. Get the crew clear of the doors and set a perimeter.");
                break;
            case Hold:
                if(b.Seconds==0 || !Ready(b,out _))break;
                if(!Defender(b.Base,45)){b.Info="Sequence paused. A defender must stay within 45 m.";break;}
                Signal=b.Base;
                b.Info="Hold the perimeter. Keep the silo powered until launch clearance.";
                b.Seconds++;
                AlienDirector.BlackoutPulse(b,b.Base,front.SeaLevel);
                if(b.Seconds>=DefenceTime){
                    Signal=null;
                    b.Move(BlackoutState.Fire,"Mercer  /  Launch clearance granted. Your call, Commander.");
                }
                break;
            case BlackoutState.Fire:
                if(b.Flying && now-b.Launch>=FlightTime)
                    b.Move(Inspect,"Mercer  /  The clicking stopped. Something survived at the centre. Bring it up.");
                break;
            case Inspect:
                var h=Defender(b.Nest,6);
                if(!h)break;
                if(!b.Collected){
                    var heart=OnServer.Create<Item>(Heart,h.Position+Vector3.up*.5f,Quaternion.identity);
                    if(!heart)break;
                    b.Collected=true;
                    var slot=h.LeftHandSlot.IsEmpty()?h.LeftHandSlot:h.RightHandSlot;
                    if(slot.IsEmpty() && !slot.IsLocked && Slot.AllowMove(heart,slot))OnServer.MoveToSlot(heart,slot);
                }
                if(MissionLedger.Award(Reward,60+b.Sector)>0)
                    b.Move(Done,"Mercer  /  You can feel the pulse through your gloves. Keep that heart safe.");
                break;
        }
        return old!=(b.Stage,b.Seconds,b.Info,b.Scanner,b.Collected);
    }
}

internal static partial class AlienDirector
{
    internal static int BlackoutWindow=>activeWindow;
    private static MissionState waveSite;
    internal static void BlackoutPulse(BlackoutState b,Vector3 anchor,float sea)
    {
        // Two attempts per hive, six evenly spaced signals during launch.
        int interval=b.Stage==Hive?22:30;
        int due=(b.Seconds-2)/interval;
        if(b.Seconds<2 || b.Waves>due || (b.Seconds-2)%interval>10 || activeWindow<0 ||
           AssaultReserved || !ReferenceEquals(world,OrbitalSimulation.System) || LiveRoom()==0)return;
        int slot=Width;
        while(slot<AlienRules.FlyerSlot && animals[slot]!=null)slot++;
        if(slot==AlienRules.FlyerSlot)return;
        try{
            GatherListeners(sea);
            waveSite??=new MissionState();
            waveSite.Job=60+b.Sector;
            waveSite.Anchor=anchor;
            waveSite.Scanned=b.Seconds;
            if(WaveSites(waveSite,sea,1)!=1)return;
            Vector3 feet=sites[0],facing=anchor-feet;
            facing.y=0;facing.Normalize();
            animals[slot]=new AlienHunter(AlienRules.Stalker,NextSerial(),feet,facing,previous,AlienRules.Rank(slot)){
                AlertUntil=previous+20d
            };
            positions[slot]=feet;
            directions[slot]=facing;
            b.Waves=due+1;
            replication=0;
            lastWindow=activeWindow;
            nextHunt=previous+AlienRules.Interval(WorldManager.Seed,activeWindow);
        }catch(Exception ex){Warn(ex);}
    }
}

