using System;
using Assets.Scripts;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Entities;
using UnityEngine;

namespace KrakenMare;

// A hunter is simulated only by the host. Its feet are world-space surface
// contacts. Hiding animates below a verified patch of soil without excavating it.
internal sealed partial class AlienHunter
{
    internal int Kind, Health, Serial, Wounds;
    // Zero is live or already paid in an earlier save. One is available
    // for the grinder, two keeps the pack slot occupied after harvest.
    internal byte CorpseState;
    internal readonly int Rank;
    internal Vector3 Feet, Forward, Blood, Normal;
    internal float Speed, Burrow=1f, Attack, Death, Gait;
    internal double Born, Died, AlertUntil, NextBodyUpdate;
    internal double ShockUntil;
    internal double WaveUntil;
    internal readonly Vector3 Origin;
    internal bool Roaming;
    private Structure support, strikePart, ledge, climbFace;
    private Human victim;
    private Vector3 aim, climbFrom, climbEdge, climbTo;
    private double swing, ready, hideUntil, hideAgain, climbTime, blockedSince, lastSeen;
    private bool struck;

    internal AlienHunter(int kind,int serial,Vector3 feet,Vector3 forward,double now,int rank)
    {
        Kind=kind;
        Serial=serial;
        Rank=rank;
        Health=AlienRules.Health(kind);
        Origin=Feet=bank=feet;
        Forward=forward;
        Born=lastSeen=now;
        hideUntil=now+2+rank*.15;
        hideAgain=now+12;
        ready=now+3+rank*.16;
    }

    private Vector3 Chest => Feet + Vector3.up*(AlienRules.Height(Kind)*.53f);
    private bool Giant=>Kind==AlienRules.Burrower;
    private static Vector3 Flat(Vector3 v) => new(v.x,0,v.z);
    internal bool BlockedLong(double now)=>blockedSince>0 && now-blockedSince>35d;

    private bool? legacyHQ;
    private float DigRate => Kind switch {AlienRules.Burrower=>.98f,AlienRules.Mantis=>.60f,_=>.78f};

    // The bridge starts at Z 20. Both approaches cross the beach near Z 44,
    // even on saves where the far end ran all the way out to the old rig.
    // Cover the apron plus one sentry radius to either side. Resolve which
    // deck actually exists only once per hunter that reaches either bank.
    private bool OnBlackwaterShore()
    {
        var hq=SitesPlan.Locations[1];
        if(Feet.z<20f || Feet.z>hq.Z || Feet.y>hq.Deck+Titan.Rise+1f)return false;
        var old=SitesHeadquarters.Legacy;
        bool current=Mathf.Abs(Feet.x-hq.X)<=38f;
        if(!current && Mathf.Abs(Feet.x-old.X)>38f)return false;
        legacyHQ??=BlackwaterMission.Address==$"X {old.X}, Z {old.Z}";
        return current!=legacyHQ.Value;
    }

    // SpawnSite still requires solid, empty soil. Once a hunter has dry
    // footing on the approach, surface even if the crew just went inside.
    private bool TakeCover(double now,float dt,bool idle=false,bool watched=false,bool charging=false,float range=0f)
    {
        if(OnBlackwaterShore()){
            hideUntil=now;
            if(Burrow<=0f)return false;
            Burrow=Mathf.MoveTowards(Burrow,0f,dt*DigRate*1.18f);
        }else if(idle){
            if(now-lastSeen>=12d && AlienTerrain.CanBurrow(Feet,support))
                Burrow=Mathf.MoveTowards(Burrow,1f,dt*DigRate);
        }else if(Roaming){
            Burrow=Mathf.MoveTowards(Burrow,now<hideUntil?1f:0f,dt*DigRate);
        }else{
            // Freeze, then tuck underground when caught in a long sightline.
            // A shot breaks concealment and commits the creature to its rush.
            if(!Howling && watched && !charging && range>22f && now>=hideAgain && AlienTerrain.CanBurrow(Feet,support)){
                hideUntil=now+3.4;
                hideAgain=now+19;
            }
            if(Burrow<=0f && now>=hideUntil)return false;
            float goal=now<hideUntil && !charging && AlienTerrain.CanBurrow(Feet,support) ? 1f : 0f;
            Burrow=Mathf.MoveTowards(Burrow,goal,dt*DigRate*(goal==0f ? 1.18f : 1f));
        }
        Speed=0;
        return Burrow>0f;
    }

    internal bool Think(double now,float dt,float sea,in AlienDirector.Hunt hunt)
    {
        if(Health<=0){
            if(now-Died>=AlienRules.BodyLifetime)return false;
            Death=Mathf.Clamp01((float)(now-Died)*1.45f+.001f);
            Burrow=Mathf.MoveTowards(Burrow,0f,dt*1.8f);
            // Settle a mid-climb kill and recheck occasionally if somebody
            // takes out the deck beneath it. No chasing, sounds or attacks.
            if(now>=NextBodyUpdate && AlienTerrain.Ground(Feet+Vector3.up*.45f,32f,sea,out var floor,out _))
                Feet=floor;
            return true;
        }
        if(LeapPhase>0)return ContinueLeap(now,sea);
        // Check the old support before the downward ray can replace it with
        // terrain (or a lower floor) beneath a newly retracted panel.
        if(AlienTerrain.Folded(support,Feet,Feet))return RegainFooting(sea,true);
        if(!AlienTerrain.Dry(Feet,sea))return RegainFooting(sea);
        if(!ReferenceEquals(ledge,null)){
            if(!AlienTerrain.ClimbPath(climbFrom,support,climbEdge,climbFace,climbTo,ledge,sea) ||
               !AlienTerrain.ClearBody(climbTo,Kind,ledge)){
                // The ledge may have been dismantled during the animation.
                // Stay on the original side if it still has dry footing.
                ledge=climbFace=null;
                Speed=0;
                Feet=climbFrom;
                return RegainFooting(sea);
            }
            float t=Mathf.Clamp01((float)(now-climbTime)*1.65f);
            // Run up to the face, brace against it, then pull over the lip.
            var brace=Vector3.MoveTowards(climbEdge,climbFrom,.32f);
            var approach=Vector3.Lerp(climbFrom,brace,Mathf.SmoothStep(0,1,t/.22f));
            float rise=Mathf.SmoothStep(0,1,(t-.18f)/.48f);
            float pull=Mathf.SmoothStep(0,1,(t-.61f)/.39f);
            Feet=Vector3.Lerp(approach,climbTo,pull);
            Feet.y=Mathf.Lerp(climbFrom.y,climbTo.y,rise)+.09f*Mathf.Sin(Mathf.PI*pull);
            Speed=3f;
            if(t>=1){support=ledge;ledge=climbFace=null;}
            return true;
        }
        // Re-sample when miners remove terrain or a floor under the hunter.
        if(!AlienTerrain.Ground(Feet+Vector3.up*.45f,3.6f,sea,out var ground,out var under))return RegainFooting(sea);
        support=under;
        Feet=ground;
        if(support is not Objects.Pipes.AccessBridge)bank=Feet;
        if(swing>0){
            Attack=Mathf.Clamp01((float)(now-swing)/.68f);
            if(!struck && Attack>=.44f){
                struck=true;
                Strike(sea);
            }
            if(Attack>=1){Attack=0;swing=0;victim=null;strikePart=null;}
            return true;
        }
        Human target=hunt.Target;
        if(hunt.Leaving)return Withdraw(now,dt,sea,in hunt);
        if(!Roaming && !target && !hunt.Signal.HasValue){
            ResetRoute();
            StopCall();
            Speed=0;
            // Sitting down, taking cover and dipping below the surface can
            // all briefly remove a crew member from the attackable list.
            if(AlienDirector.ObserverNearby(Feet))lastSeen=now;
            TakeCover(now,dt,idle:true);
            return now-lastSeen<18d;
        }
        lastSeen=now;
        if(Roaming){
            ResetRoute();
            StopCall();
            Speed=0;
            if(TakeCover(now,dt))return true;
            // Travel broadside with a gentle change of heading. Use the
            // normal dry-footing checks, even while nobody is in reach.
            var lead=hunt.Lead;
            // Break the march occasionally to listen. Use a pack-wide
            // pause, staggered glances, and return to the patrol heading.
            double listen=(now-lead.Born+3d)%(11d+lead.Serial%4);
            if(listen<1.8d){
                float angle=Mathf.Sin((float)listen*Mathf.PI/ .9f)*dt*(Rank%2==0?48f:-48f);
                Face(Quaternion.Euler(0,angle,0)*Forward,dt);
                return true;
            }
            float bend=Mathf.Sin((float)(now-Born)*.26f+lead.Serial%7)*dt*6f;
            Vector3 course=Quaternion.Euler(0,bend,0)*lead.Forward;
            float walk=2.4f;
            if(lead!=this){
                var goal=lead.Feet+AlienDirector.Offset(course,Rank)-AlienDirector.Offset(course,lead.Rank);
                Vector3 motion=course*walk+Flat(goal-Feet)*.9f;
                walk=Mathf.Clamp(motion.magnitude,.6f,4.9f);
                if(motion.sqrMagnitude>.01f)course=motion.normalized;
            }
            course=hunt.Steer(this,course);
            if(now<ShockUntil)walk*=.35f;
            if(Advance(course,walk*dt,sea,now,false)){
                Face(course,dt);Speed=walk;blockedSince=0;
            }else{
                if(blockedSince==0)blockedSince=now;
                Face(Quaternion.Euler(0,(Serial&1)==0?28:-28,0)*Forward,dt);
            }
            return true;
        }
        Vector3 body=target ? target.CenterPosition : hunt.Signal.Value;
        Vector3 delta=Flat(body-Feet);
        float range=delta.magnitude;
        Vector3 direction=range>.01f ? delta/range : Forward;
        var facing=target ? target.CharacterRotationY : null;
        Vector3 gaze=target ? Flat(facing ? facing.forward : target.Forward).normalized : Vector3.zero;
        bool watched=Vector3.Dot(gaze,-direction)>.68f;
        bool charging=hunt.Charging;
        if(TakeCover(now,dt,watched:watched,charging:charging,range:range))return true;

        Structure shield=null;
        Vector3 contact=default;
        bool wall=false,siege=false;
        Human contactOwner=target ? target : hunt.Witness;
        if(!contactOwner && !hunt.Assault){
            // The sound still draws hunters to an unattended instrument.
            // Approach on foot, but never strike a beacon or an empty base.
            StopCall();
            if(range<=2.5f && Mathf.Abs(body.y-Feet.y)<2.2f){
                ResetRoute();Speed=0;
                float sweep=Mathf.Sin((float)(now%9d)*Mathf.PI/4.5f+Rank)*70f;
                Face(Quaternion.Euler(0,sweep,0)*direction,dt);
                return true;
            }
        }else{
            // A target can be deep inside a base while its outer wall is in reach.
            bool hidden=AlienTerrain.Blocked(Chest,Vector3.MoveTowards(Chest,body,Giant?4.8f:2.3f),out shield,out contact);
            bool inside=(range<(Giant?5f:3f) || shield) && RoomController.IsRoomValid(GridController.World.RoomController.GetRoom(new WorldGrid(body)));
            bool close=range<(Giant?4.1f:1.85f) && Mathf.Abs(body.y-Chest.y)<(Giant?2.25f:1.45f);
            if(target && close && !hidden && !inside){
                ResetRoute();
                StopCall();
                Face(direction,dt);
                Begin(now,target,null,body);
                return true;
            }
            // An occupied shelter draws attacks on the first reachable wall,
            // door or roof. No damage is projected across a room or through rock.
            wall=hidden && AlienTerrain.Vulnerable(shield) && (contact-Chest).sqrMagnitude<(Giant?18.5f:4.65f);
            siege=wall || hunt.AtBase;
        }

        Vector3 direct=direction;

        int lane=AlienRules.Lane(Rank);
        float side=lane!=0 ? Mathf.Sign(lane) : ((Serial&1)==0?1f:-1f);
        Vector3 lateral=new(-direction.z,0,direction.x);
        if(!charging && range>10f && target){
            // The point hunter stalks from behind. Its wings take wider lines.
            float spread=Kind==AlienRules.Mantis ? 12f : 5f;
            var flank=delta-gaze*6f+lateral*(lane==0 ? side*2f : lane*spread);
            if(flank.sqrMagnitude>.01f)direction=flank.normalized;
        }else if(lane!=0 && range>1.8f && Rank!=AlienRules.PackWidth){
            direction=(delta+lateral*(lane*Mathf.Clamp(range*.2f,.7f,3f))).normalized;
        }
        if(Kind==AlienRules.Mantis && target)direction=AlienNoise.Flank(Feet,direction,range,side,now);
        direction=hunt.Steer(this,direction);
        float pace=charging ? AlienRules.RunSpeed(Kind) : watched ? 2.8f : 4.9f;
        if(!charging && now-Born<8)pace=Mathf.Min(3.4f,pace);
        if(now<ShockUntil)pace*=.35f;
        if(Pursue(body,contactOwner ? contactOwner.ReferenceId : 0,direction,direct,pace,dt,now,sea,siege,contactOwner))return true;
        if(contactOwner && !hunt.SurveyHunter && Perimeter(contactOwner,range,direct,wall,siege,sea,now,dt))return true;
        Face(direct,dt);
        if(wall)Begin(now,null,shield,contact);
        return true;
    }

    private void Face(Vector3 dir,float dt)
    {
        if(dir.sqrMagnitude>.1f)Forward=Flat(Vector3.RotateTowards(Forward,dir,dt*13f,0f)).normalized;
        if(Forward.sqrMagnitude<.5f)Forward=dir;
    }

    private void Begin(double now,Human player,Structure part,Vector3 contact)
    {
        Speed=0;
        if(now<ready)return;
        swing=now;
        ready=now+(part ? 1.95 : 1.28);
        struck=false;
        victim=player;
        strikePart=part;
        aim=contact;
    }

    private void Strike(float sea)
    {
        if(victim){
            Vector3 p=victim.CenterPosition;
            if(!AlienDirector.Available(victim,sea) || (p-Chest).sqrMagnitude>(Giant?22.1f:5.1f) ||
               RoomController.IsRoomValid(GridController.World.RoomController.GetRoom(new WorldGrid(p))) ||
               AlienTerrain.Blocked(Chest,p,out _,out _))return;
            AlienDirector.Claw(victim,Kind);
            return;
        }
        if(!AlienTerrain.Vulnerable(strikePart) || (aim-Chest).sqrMagnitude>(Giant?18.6f:4.7f) ||
           !AlienDirector.Closest(Feet,30f))return;
        var end=aim+(aim-Chest).normalized*.2f;
        if(!AlienTerrain.Blocked(Chest,end,out var first,out _) || first!=strikePart)return;
        var damage=strikePart.DamageState;
        damage.Damage(ChangeDamageType.Increment,damage.MaxDamage*AlienRules.StructureFraction(Kind),
            DamageUpdateType.Brute);
    }
}
