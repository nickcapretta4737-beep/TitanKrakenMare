using System;
using Assets.Scripts;
using Assets.Scripts.Networking;
using Assets.Scripts.Objects.Pipes;
using UnityEngine;

namespace KrakenMare;

internal static partial class AlienDirector
{
    private static readonly Vector3[] guardHit = new Vector3[1];

    internal static void GuardStrike(AlienHunter h,Vector3 muzzle,Vector3 hit,long id)
    {
        if(!GameManager.RunSimulation || NetworkManager.IsClient || h==null || h.Health<=0)return;
        AlienNoise.Report(muzzle,AlienNoise.Gun);
        var delta=hit-muzzle;
        WoundHunter(h,hit,delta/delta.magnitude,false,1f+.2f*Research.Level(20));
        guardHit[0]=hit;
        AlienTracers.Send(id,muzzle,guardHit,1);
    }

    // One short motion sample per hunter slot. A 13 m/s runner can cross
    // the entire 94 cm deep plate between two 5 Hz sentry updates.
    internal struct StripContact
    {
        private int serial;
        private Vector3 last;
        private double sample;
        private bool inside;

        internal bool Enter(int hunter,Vector3 point,double now,out Vector3 crossing)
        {
            var delta=point-last;
            bool known=serial==hunter && hunter>0 && now>=sample;
            bool swept=known && now-sample<=.4 && delta.sqrMagnitude<=25f;
            bool onPlate=Math.Abs(point.x)<=1f && Math.Abs(point.z)<=.47f && point.y>=-.06f && point.y<=.33f;
            bool entered=!known || !inside;
            crossing=point;
            if(entered && !onPlate && swept)
            {
                float enter=0f,exit=1f;
                if(Clip(last.x,delta.x,-1,1,ref enter,ref exit) &&
                   Clip(last.z,delta.z,-.47f,.47f,ref enter,ref exit) &&
                   Clip(last.y,delta.y,-.06f,.33f,ref enter,ref exit))
                {
                    crossing=last+delta*((enter+exit)*.5f);
                    onPlate=true;
                }
            }
            inside=Math.Abs(point.x)<=1.08f && Math.Abs(point.z)<=.55f && point.y>=-.1f && point.y<=.4f &&
                (onPlate || known && inside);
            serial=hunter;
            last=point;
            sample=now;
            return entered && onPlate;
        }

        private static bool Clip(float start,float delta,float lo,float hi,ref float enter,ref float exit)
        {
            if(Math.Abs(delta)<.0001f)return start>=lo && start<=hi;
            float a=(lo-start)/delta,b=(hi-start)/delta;
            enter=Math.Max(enter,Math.Min(a,b));
            exit=Math.Min(exit,Math.Max(a,b));
            return enter<=exit;
        }
    }

    internal static void ShockCrossings(Device strip,StripContact[] contacts,float sea,double now)
    {
        if(!GameManager.RunSimulation || NetworkManager.IsClient)return;
        var root=strip.ThingTransform;
        var center=root.TransformPoint(new Vector3(0,-1f,0));
        if(!(center.y+.09f>sea) || !WorldManager.HasGravityAtHeight(center.y))
        {
            Array.Clear(contacts,0,contacts.Length);
            return;
        }
        for(int i=0;i<animals.Length;i++)
        {
            var h=animals[i];
            if(h==null || h.Health<=0 || h.Kind==AlienRules.Flyer || h.LeapPhase>0 ||
               h.Burrow>.25f || !(h.Feet.y>sea) || !((h.Feet-center).sqrMagnitude<=36f))
            {
                contacts[i]=default;
                continue;
            }
            var point=root.InverseTransformPoint(h.Feet)+Vector3.up;
            if(!contacts[i].Enter(h.Serial,point,now,out var crossing) || now<h.ShockUntil)continue;
            var source=root.TransformPoint(new Vector3(crossing.x,-.885f,crossing.z));
            var hit=h.Feet+Vector3.up*.43f;
            var ray=hit-source;
            float length=ray.magnitude,clear=length;
            if(!(length>.001f))continue;
            AlienWorldHit.Trace(null,source,ray/length,ref clear,strip);
            if(clear<length || AlienWaterHit.Trace(source,ray/length,sea,length,out _))continue;
            // No repeated damage for standing on the strip, and overlapping
            // plates cannot stack the slow or repeatedly wound the same rush.
            h.ShockUntil=now+2d;
            WoundHunter(h,hit,ray/length,false,.4f);
            AlienLink.Arc(source,hit,false,strip.ReferenceId);
        }
    }
}
