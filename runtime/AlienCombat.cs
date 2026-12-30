using System;
using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.Networking;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Clothing;
using Assets.Scripts.Objects.Entities;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.Objects.Weapons;
using UnityEngine;

namespace KrakenMare;

internal static partial class AlienDirector
{
    // Per native character, across species and encounters. A new body gets
    // a new reference. Swapping or repairing a suit does not reset the count.
    private static readonly Dictionary<long,int> hitsTaken=new();
    internal static void Claw(Human player,int kind)
    {
        if(!GameManager.RunSimulation || NetworkManager.IsClient || player.Invulnerability>0f ||
           player.DamageState is not { Indestructable:false, Defend:false, MaxDamage:>0f } health)return;
        float before=health.Brute;
        float plating=player.SuitSlot?.Get() is ISuit or IBodyArmor && Expeditions.Knows(ExpeditionState.Chitin)?.75f:1f;
        health.Damage(ChangeDamageType.Increment,AlienRules.ClawDamage(kind)*ExpeditionGear.ClawMultiplier(player)*plating,DamageUpdateType.Brute);
        if(health.Brute<=before)return;
        hitsTaken.TryGetValue(player.ReferenceId,out int count);
        hitsTaken[player.ReferenceId]=count=Math.Min(4,count+1);
        if(!AlienRules.CutsSuit(count))return;
        var suit=player.SuitSlot?.Get();
        var helmet=player.HelmetSlot?.Get();
        if(suit is ISuit or IBodyArmor)DamageGear(player,suit,AlienRules.SuitFraction(kind));
        if(helmet is GasMask or HelmetBase)DamageGear(player,helmet,AlienRules.HelmetFraction(kind));
    }

    private readonly struct Pose
    {
        internal readonly double When;
        internal readonly int Serial;
        internal readonly Vector3 Feet,Direction;
        internal readonly float Speed,Burrow,Attack,Gait;
        internal readonly bool Howling;
        internal readonly float LeapPhase;
        internal Pose(AlienHunter h,Vector3 feet,Vector3 direction,double time)
        {
            When=time; Serial=h.Serial;
            Feet=feet;Direction=direction;
            Speed=h.Speed;Burrow=h.Burrow;Attack=h.Attack;Gait=h.Gait;
            Howling=h.Howling;LeapPhase=h.LeapPhase;
        }
    }
    private static readonly Pose[,] recent=new Pose[Count,5];
    private static readonly int[] lastPose=new int[Count];

    private static void Record(int i,AlienHunter h,double now)
    {
        if(h.Health<=0 || h.Burrow>.7f)return;
        int slot=lastPose[i]=(lastPose[i]+1)%recent.GetLength(1);
        recent[i,slot]=new Pose(h,h.Feet,h.Forward,now);
    }

    private const int Pellets=9;
    private struct ContactPoint
    {
        internal Thing Target;
        internal AlienHunter Hunter;
        internal Vector3 Point, Ray;
        internal float Distance;
        internal bool Head, Water;
    }
    private static readonly ContactPoint[] impacts=new ContactPoint[Pellets];
    private static readonly Vector3[] streakEnds=new Vector3[Pellets];

    internal static bool ShotReady(out Front front) =>
        Titan.Read(out front) && world!=null && ReferenceEquals(world,OrbitalSimulation.System);

    // Trace every pellet before applying damage, so a wall destroyed by the
    // first pellet still shields whatever was behind it for this same shot.
    internal static void Shoot(Human shooter,Vector3 origin,Vector3 direction,AlienRules.Round round,ProjectileLauncher gun,float sea)
    {
        if(!GameManager.RunSimulation || NetworkManager.IsClient || !shooter || shooter.IsDead || !gun ||
           WorldManager.IsGamePaused || !ReferenceEquals(world,OrbitalSimulation.System) ||
           !(direction.sqrMagnitude is >.98f and <1.02f) || !float.IsFinite(origin.sqrMagnitude))return;
        bool heavy=gun.PrefabName==AlienArms.ArcCarbine;
        bool arc=heavy || gun.PrefabName==AlienArms.ArcPistol;
        AlienNoise.Report(origin,AlienNoise.Gun);
        int count=!arc && round==AlienRules.Round.Slug ? Pellets : 1;
        try{
            float reach=arc ? (heavy?70f:42f) : round switch {
                AlienRules.Round.Rifle=>Mathf.Infinity, AlienRules.Round.Slug=>25f,
                AlienRules.Round.Smg=>100f, _=>70f
            };
            Vector3 right=default, up=default;
            if(count>1){
                right=Vector3.Cross(Mathf.Abs(direction.y)>.95f?Vector3.right:Vector3.up,direction).normalized;
                up=Vector3.Cross(direction,right);
            }
            // A centre pellet and eight dispersed contacts inside a 2.75°
            // half-angle. Rotate the pattern without touching global RNG.
            float phase=((Time.frameCount*73+(int)(gun.ReferenceId%360))%360)*Mathf.Deg2Rad;
            for(int i=0;i<count;i++){
                Vector3 ray=direction;
                if(i>0){
                    float angle=phase+2.399963f*i;
                    float radius=.048f*Mathf.Sqrt(i/(float)(Pellets-1));
                    ray=(direction+radius*(right*Mathf.Cos(angle)+up*Mathf.Sin(angle))).normalized;
                }
                impacts[i]=FindImpact(shooter,origin,ray,reach,sea);
                streakEnds[i]=impacts[i].Point;
            }
            int spray=0;
            for(int i=0;i<count;i++){
                ref var impact=ref impacts[i];
                if(impact.Water){
                    if(spray++<3)AlienLink.Splash(impact.Point,impact.Ray);
                    if(arc)AlienLink.Arc(origin,impact.Point,heavy,gun.ReferenceId);
                    continue;
                }
                if(arc){
                    if(impact.Hunter!=null)
                        ChainArc(gun.ReferenceId,heavy,origin,impact.Point,direction,impact.Hunter,impact.Head,sea,shooter.ReferenceId);
                    else{
                        AlienLink.Arc(origin,impact.Point,heavy,gun.ReferenceId);
                        if(impact.Target)DamageTarget(impact.Target,shooter,impact.Point,ArcPower(heavy));
                    }
                    continue;
                }
                float power=AlienRules.ImpactMultiplier(round,impact.Distance);
                if(power<=0)continue;
                if(impact.Hunter!=null){
                    // Single rounds use the normal doubled integer wound, even
                    // at the edge of falloff where body damage rounds to one.
                    if(count==1){
                        WoundHunter(impact.Hunter,impact.Point,impact.Ray,impact.Head,power,shooter.ReferenceId);
                        continue;
                    }
                    // Sum per-pellet falloff and head hits, then round once per
                    // hunter. All nine body pellets at close range total 75.
                    if(impact.Head)power*=2f;
                    for(int j=i+1;j<count;j++){
                        ref var other=ref impacts[j];
                        if(other.Hunter!=impact.Hunter)continue;
                        power+=AlienRules.ImpactMultiplier(round,other.Distance)*(other.Head?2f:1f);
                        other.Hunter=null;
                    }
                    WoundHunter(impact.Hunter,impact.Point,impact.Ray,false,power/count,shooter.ReferenceId);
                }
                else if(impact.Target) DamageTarget(impact.Target,shooter,impact.Point,power/count);
            }
            if(!arc)AlienTracers.Send(gun.ReferenceId,origin,streakEnds,count);
        }catch(Exception error){Warn(error);}
        finally { Array.Clear(impacts,0,count); }
    }

    private static float ArcPower(bool heavy)=>heavy?6f:4f;

    private static ContactPoint FindImpact(Human shooter,Vector3 origin,Vector3 direction,float nearest,float sea)
    {
        var target=AlienWorldHit.Trace(shooter,origin,direction,ref nearest);
        AlienHunter victim=null;
        bool critical=false;
        for(int i=0;i<Count;i++){
            var h=animals[i];
            if(h==null || h.Health<=0 || h.Burrow>.7f)continue;
            bool local=shooter.IsLocalPlayer && models[i]!=null;
            // The owner sees the smoothed local pose. Remote callers
            // get a short history of real host poses to allow for latency.
            int limit=local ? 1 : recent.GetLength(1);
            for(int k=0;k<limit;k++){
                var pose=local ? new Pose(h,positions[i],directions[i],previous) :
                    recent[i,(lastPose[i]+limit-k)%limit];
                if(pose.Serial!=h.Serial || previous-pose.When>.20 || previous<pose.When)continue;
                float range=AlienVisuals.Trace(h.Kind,pose.Feet,pose.Direction,pose.Speed,pose.Burrow,
                    pose.Attack,pose.Gait,pose.When,origin,direction,local ? models[i] : null,out bool head,
                    pose.Howling,pose.LeapPhase,pose.Serial);
                if(range>=nearest)continue;
                Vector3 impact=origin+direction*range;
                if(impact.y<pose.Feet.y-.05f)continue;
                nearest=range;
                victim=h;
                critical=head;
                break;
            }
        }
        if(AlienWaterHit.Trace(origin,direction,sea,nearest,out var water))
            return new ContactPoint{Water=true,Ray=direction,Point=water};
        // Limit only the visual trail on an empty rifle ray.
        return new ContactPoint{ Hunter=victim,Target=victim==null?target:null,Head=critical,
            Ray=direction,Distance=nearest,Point=origin+direction*(float.IsFinite(nearest)?nearest:500f) };
    }

    private static void WoundHunter(AlienHunter victim,Vector3 hit,Vector3 direction,bool critical,float multiplier,long shooter=0)
    {
        if(!GameManager.RunSimulation || NetworkManager.IsClient || victim==null || victim.Health<=0 || !(multiplier>0))return;
        victim.Health=AlienRules.Wound(victim.Health,critical,multiplier);
        victim.Blood=hit;
        victim.Normal=-direction;
        victim.Wounds++;
        victim.AlertUntil=previous+12;
        // Broadcast the wound even if native item creation fails.
        replication=0;
        if(victim.Health!=0)return;
        victim.Died=previous;
        victim.Death=.001f;
        victim.Speed=victim.Attack=0;
        victim.LeapPhase=0f;
        victim.CorpseState=1;
        try{PackDeath(victim,shooter);}catch(Exception ex){Warn(ex);}
        victim.Howling=false;
    }

    // Primary impacts use the usual sight ray, including the remote shooter's
    // short pose history. Each jump must be clear in the current world. Other
    // crew and structures stop the arc and never become secondary targets.
    private static void ChainArc(long gun,bool heavy,Vector3 origin,Vector3 hit,Vector3 direction,
        AlienHunter first,bool critical,float sea,long shooter)
    {
        var path=new BlackwaterArc(origin,hit,heavy,gun);
        float multiplier=ArcPower(heavy);
        WoundHunter(first,hit,direction,critical,multiplier,shooter);
        int touched=0;
        while(path.Count<(heavy?5:3)){
            float best=heavy?12f:8f;
            int next=-1;
            Vector3 contact=default;
            for(int i=0;i<Count;i++){
                var h=animals[i];
                if((touched&(1<<i))!=0 || h==null || h==first || h.Health<=0 || h.Burrow>.25f)continue;
                var aim=h.Feet+Vector3.up*(AlienRules.Height(h.Kind)*.53f);
                var to=aim-hit;
                float distance=to.magnitude;
                if(!(distance>.03f && distance<=best))continue;
                var ray=to/distance;
                float clear=distance;
                AlienWorldHit.Trace(null,hit,ray,ref clear);
                if(clear<distance || AlienWaterHit.Trace(hit,ray,sea,distance,out _))continue;
                next=i;
                best=distance;
                contact=aim;
            }
            if(next<0)break;
            touched|=1<<next;
            multiplier*=.8f;
            WoundHunter(animals[next],contact,(contact-hit).normalized,false,multiplier,shooter);
            path.Points[path.Count++]=hit=contact;
        }
        AlienLink.SendArc(path);
    }
}
