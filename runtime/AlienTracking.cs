using System;
using System.IO;
using Assets.Scripts.Objects.Entities;
using UnityEngine;

namespace KrakenMare;

// A single host-side memory shared by the ground pack. Do not replicate
// sensor events, or let a temporarily hidden player become a moving marker.
internal static partial class AlienDirector
{
    private struct Trail
    {
        internal bool Started,Known,Fortified,Ordered,Leaving;
        internal long Player;
        internal Vector3 Home,Point,Away;
        internal double Began,SearchUntil,SiegeUntil;
    }
    private static Trail trail;
    private static double nextLook;
    private static Human visible;
    internal static bool Withdrawing=>trail.Leaving || trail.Ordered;
    internal static void OrderRetreat()=>trail.Ordered=true;

    private static void ResetTracking()
    {
        visible=null;
        trail=default;
        nextLook=0d;
        AlienNoise.Reset();
    }

    private static void SaveTracking(BinaryWriter w,double now)
    {
        w.Write(trail.Started);
        if(!trail.Started)return;
        void Point(Vector3 p){w.Write(p.x);w.Write(p.y);w.Write(p.z);}
        w.Write(trail.Known);w.Write(trail.Fortified);
        w.Write(trail.Ordered);w.Write(trail.Leaving);
        w.Write(trail.Player);
        Point(trail.Home);Point(trail.Point);Point(trail.Away);
        w.Write(Math.Max(0d,now-trail.Began));
        w.Write(Math.Max(0d,trail.SearchUntil-now));
        w.Write(trail.SiegeUntil==0 ? -1d : Math.Max(0d,trail.SiegeUntil-now));
    }

    private static void ReadTracking(BinaryReader r,double now)
    {
        if(!r.ReadBoolean())return;
        Vector3 Point()=>new(r.ReadSingle(),r.ReadSingle(),r.ReadSingle());
        var loaded=new Trail{
            Started=true,Known=r.ReadBoolean(),Fortified=r.ReadBoolean(),
            Ordered=r.ReadBoolean(),Leaving=r.ReadBoolean(),Player=r.ReadInt64(),
            Home=Point(),Point=Point(),Away=Point()
        };
        double age=r.ReadDouble(),search=r.ReadDouble(),siege=r.ReadDouble();
        if(!float.IsFinite(loaded.Home.sqrMagnitude) || !float.IsFinite(loaded.Point.sqrMagnitude) ||
           !(loaded.Away.sqrMagnitude<=1.01f) || loaded.Player<0 ||
           !(age>=0d && double.IsFinite(age)) || !(search is >=0d and <=30d) ||
           !(siege==-1d || siege is >=0d and <=120d))
            throw new InvalidDataException("Invalid hunter trail.");
        loaded.Began=now-age;
        loaded.SearchUntil=now+search;
        loaded.SiegeUntil=siege<0 ? 0d : now+siege;
        trail=loaded;
    }

    private static void Leave(AlienHunter lead)
    {
        if(trail.Leaving)return;
        var away=trail.Ordered && !trail.Known ? trail.Home-trail.Point :
            trail.Known ? lead.Feet-trail.Point : lead.Forward;
        away.y=0f;
        trail.Away=away.sqrMagnitude>.1f ? away.normalized : -lead.Forward;
        trail.Leaving=true;
        visible=null;
        AlienNoise.Reset();
        // A failed assault already has a specific message from Mercer.
        if(trail.Known || BrokenPack(lead))AlienLink.Advise(HuntNotice.Retreat,lead.Feet);
    }

    private static bool BrokenPack(AlienHunter lead)
    {
        if(lead.Kind!=AlienRules.Stalker || animals[AlienRules.PackWidth] is {Health:>0})return false;
        int losses=0;
        for(int i=0;i<AlienRules.PackWidth;i++)if((packKills&(1<<i))!=0)losses++;
        return losses>=3;
    }

    // A search lasts thirty seconds from losing contact. Constant machinery
    // may shift the point of interest, but cannot keep a pack outside forever.
    private static void Look(AlienHunter lead,double now,bool alarm)
    {
        nextLook=now+.23d;
        visible=null;
        float mask=AlienNoise.Masking(lead.Feet);
        var sound=AlienNoise.Listen(lead.Feet,mask,out var score);
        float best=float.MaxValue;
        int budget=12;
        foreach(var player in listeners){
            if(!player || player.IsDead || player.IsBeingDestroyed)continue;
            var p=player.CenterPosition;
            float d=(p-lead.Feet).sqrMagnitude;
            if(d<60f*60f){
                float heard=AlienNoise.Movement(player)*mask-MathF.Sqrt(d);
                if(heard>score){sound=p;score=heard;}
            }
            float range=alarm ? 135f : AlienRules.NoticeRange;
            for(int i=0;i<Width && budget>0;i++){
                var h=animals[i];
                if(h==null || h.Health<=0 || h.Burrow>.75f)continue;
                var eye=h.Feet+Vector3.up*(AlienRules.Height(h.Kind)*.8f);
                var delta=p-eye;
                float square=delta.sqrMagnitude;
                if(square>=best || square>range*range)continue;
                if(!alarm && square>18f*18f && Vector3.Dot(h.Forward,delta)<.25f*delta.magnitude)continue;
                budget--;
                if(AlienTerrain.Blocked(eye,p,out _,out _))continue;
                visible=player;
                best=square;
                break;
            }
        }
        if(visible){
            trail.Known=true;
            trail.Point=visible.CenterPosition;
            trail.Player=visible.ReferenceId;
            trail.SearchUntil=now+30d;
            trail.Fortified=BaseAt(visible,now);
            if(trail.Fortified && trail.SiegeUntil==0)trail.SiegeUntil=now+120d;
        }else if(sound.HasValue && !(trail.Fortified && trail.Player>0)){
            if(!trail.Known)trail.SearchUntil=now+30d;
            trail.Point=sound.Value;
            trail.Known=true;
            trail.Player=0;
            trail.Fortified=false;
        }
    }

    private static Human Track(AlienHunter lead,double now,double alert,out Vector3? point,out Human witness)
    {
        point=null;
        witness=null;
        if(!trail.Started){
            trail.Home=lead.Feet;
            trail.Began=now;
            trail.Started=true;
        }
        if(trail.Ordered || BrokenPack(lead) ||
           trail.Fortified && trail.SiegeUntil>0 && now>=trail.SiegeUntil ||
           !trail.Known && now-trail.Began>=95d ||
           lead.BlockedLong(now) && !trail.Fortified)Leave(lead);
        if(trail.Leaving)return null;
        if(now>=nextLook || visible && (!listeners.Contains(visible) || visible.IsDead || visible.IsBeingDestroyed))
            Look(lead,now,alert>now);
        if(visible)return visible;
        if(!trail.Known)return null;
        // Continue an actual siege at the last exposed point, never follow
        // a sheltered crew member around the inside of their building.
        if(trail.Fortified && trail.Player>0)
            foreach(var player in listeners)
                if(player && player.ReferenceId==trail.Player && !player.IsDead &&
                    (player.CenterPosition-trail.Point).sqrMagnitude<=25f*25f && BaseAt(player,now)){
                    witness=player;
                    break;
                }
        if(!witness && now>=trail.SearchUntil){
            Leave(lead);
            return null;
        }
        point=trail.Point;
        return null;
    }
}
