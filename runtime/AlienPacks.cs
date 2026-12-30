using System;
using Assets.Scripts.Objects.Entities;
using UnityEngine;

namespace KrakenMare;

internal static partial class AlienDirector
{
    private const int Width=AlienRules.Capacity;
    private static readonly Vector3[] sites=new Vector3[Width];
    private static int serial;

    // Give each new body a fresh identity for playback and lag compensation.
    private static int NextSerial() => serial=serial==int.MaxValue ? 1 : serial+1;

    internal static Vector3 Offset(Vector3 forward,int rank)
    {
        int lane=AlienRules.Lane(rank);
        return new Vector3(-forward.z,0,forward.x)*(2.7f*lane)-forward*(1.65f*Math.Abs(lane));
    }

    // Keep followers on the same bank and validate their short routes to
    // the leader. A tighter second formation fits narrow beaches and still
    // keeps adjacent lanes nearly two metres apart.
    private static bool Formation(int kind,Vector3 feet,Vector3 facing,float sea,float clearance,float spacing)
    {
        int size=AlienRules.PackSize(kind);
        sites[0]=feet;
        for(int rank=1;rank<size;rank++){
            Vector3 offset=Offset(facing,rank)*spacing;
            bool found=false;
            for(int probe=0;probe<3;probe++){
                float trail=probe switch {1=>-2.6f,2=>2.6f,_=>0f};
                Vector3 origin=feet+offset+facing*trail+Vector3.up*4.5f;
                if(!AlienTerrain.Ground(origin,9f,sea,out var site,out var part) || part ||
                    Closest(site,clearance) || !AlienTerrain.SpawnSite(site,kind,feet,sea,false))continue;
                sites[rank]=site;
                found=true;
                break;
            }
            if(!found)return false;
        }
        return true;
    }

    private static bool PlacePack(int start,int kind,Vector3 feet,Vector3 facing,double now,float sea,bool roaming,float clearance)
    {
        if(Blackout.Suppress(feet))return false;
        if(!Formation(kind,feet,facing,sea,clearance,1f) &&
           !Formation(kind,feet,facing,sea,clearance,.72f))return false;
        int size=AlienRules.PackSize(kind);
        ResetSiege();
        for(int rank=0;rank<size;rank++){
            int i=start+rank;
            animals[i]=new AlienHunter(kind,NextSerial(),sites[rank],facing,now,rank){Roaming=roaming};
            positions[i]=sites[rank];
            directions[i]=facing;
        }
        return true;
    }

    // Choose one target before anyone moves. An alert speeds the response
    // without revealing a hidden player to the entire pack.
    internal readonly struct Hunt
    {
        internal readonly AlienHunter Lead;
        internal readonly Human Target,Witness;
        internal readonly Vector3? Signal;
        internal readonly bool Charging,AtBase,SurveyHunter,Leaving,Assault;
        internal readonly Vector3 Home,Away;
        internal Hunt(int start,double now)
        {
            SurveyHunter=start>=Width;
            Assault=AssaultActive && (!SurveyHunter || start==AlienRules.FlyerSlot);
            int end=SurveyHunter ? start+1 : Width;
            Lead=null;
            Target=Witness=null;
            Signal=null;
            Home=Away=default;
            AtBase=Leaving=false;
            Charging=false;
            double alert=0;
            for(int i=start;i<end;i++){
                var h=animals[i];
                if(h==null)continue;
                alert=Math.Max(alert,h.AlertUntil);
                if(h.Health>0 && Lead==null)Lead=h;
            }
            if(Lead==null){
                if(!SurveyHunter && AlienNoise.Active)AlienNoise.Reset();
                return;
            }
            var dish=Assault ? null : SignalNear(Lead.Feet);
            if(Assault){
                Target=AssaultTarget();
                Signal=AssaultPoint;
                AtBase=Charging=true;
                if(!SurveyHunter){
                    // Give the flankers live sentry positions during raids.
                    // Keep the beach as a viable exit if the defence fails.
                    if(!trail.Started){
                        trail.Started=true;trail.Began=now;
                        trail.Home=Lead.Origin;
                        trail.Point=AssaultPoint;
                    }
                    if(now>=nextLook){
                        nextLook=now+.5d;
                        AlienNoise.Listen(Lead.Feet,1f,out _);
                    }
                }
            }else if(dish.HasValue && (SurveyHunter || !Withdrawing)){
                // Keep an immediate melee threat, then prefer defenders.
                Signal=dish;
                for(int i=start;i<end && !Target;i++)
                    if(animals[i] is {Health:>0} h)Target=Closest(h.Feet,5f);
                if(!Target)Target=Closest(dish.Value,DefendRange);
                alert=Math.Max(alert,now+4d);
                Charging=true;
                if(SurveyHunter)Lead.WaveUntil=now+30d;
            }else if(SurveyHunter){
                Target=Closest(Lead.Feet,alert>now ? 300f : 135f);
                Charging=true;
                if(start!=AlienRules.FlyerSlot && now>Math.Max(Lead.Born+45d,Lead.WaveUntil)){
                    Leaving=true;
                    Away=Target ? (Lead.Feet-Target.CenterPosition).normalized : Lead.Forward;
                    Home=Lead.Origin;
                }
            }else{
                Target=Track(Lead,now,alert,out Signal,out Witness);
                Leaving=trail.Leaving;
                Home=trail.Home;Away=trail.Away;
                AtBase=Witness || Target && trail.Fortified;
                if(Target){
                    float charge=Lead.Kind==AlienRules.Burrower ? 60f : AlienRules.ChargeRange;
                    for(int i=start;i<end;i++)
                        if(animals[i] is {Health:>0} h && (h.Feet-Target.CenterPosition).sqrMagnitude<=charge*charge)
                            alert=Math.Max(alert,now+4d);
                }
                Charging=alert>now && !Leaving;
            }
            bool roam=Leaving || !SurveyHunter && !Target && !Signal.HasValue;
            for(int i=start;i<end;i++){
                var h=animals[i];
                if(h==null || h.Health<=0)continue;
                h.Roaming=roam;
                h.AlertUntil=alert;
            }
        }

        // Keep separate lanes without adding colliders or extra terrain probes.
        internal Vector3 Steer(AlienHunter self,Vector3 course)
        {
            Vector3 away=Vector3.zero;
            for(int i=0;i<Count;i++){
                var other=animals[i];
                if(other==null || other==self || other.Health<=0 || other.Burrow>.6f)continue;
                Vector3 d=self.Feet-other.Feet;
                if(Mathf.Abs(d.y)>1.35f)continue;
                d.y=0;
                if(d.sqrMagnitude>=4f)continue;
                if(d.sqrMagnitude<.0001f)
                    away+=new Vector3(-course.z,0,course.x)*(self.Serial>other.Serial ? 1f : -1f);
                else away+=d.normalized*(2f-d.magnitude);
            }
            return (course+Vector3.ClampMagnitude(away,.8f)).normalized;
        }
    }
}
