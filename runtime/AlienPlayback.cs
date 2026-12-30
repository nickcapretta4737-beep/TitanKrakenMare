using System;
using UnityEngine;

namespace KrakenMare;

internal static partial class AlienDirector
{
    private static readonly Motion[] playback=new Motion[Count];

    // There is one roaming pack. All its blocked hunters can still hold
    // their ground, but only one raises its head and sounds the warning.
    // Keep the gap even when the caller dies or a route briefly reopens.
    internal static PackVoice Summons;
    internal struct PackVoice
    {
        private const double Interval=14d;
        private int speaker;
        private double began,next;
        private bool played;

        internal void Update(AlienHunter[] pack,double now)
        {
            int first=0;
            bool keep=false;
            for(int i=0;i<AlienRules.PackWidth;i++){
                var h=pack[i];
                if(h==null || !h.Howling || h.Health<=0 || h.Death>0f || h.Attack>0f || h.LeapPhase>0f)continue;
                if(first==0)first=h.Serial;
                if(h.Serial==speaker){keep=true;break;}
            }
            if(!keep)speaker=0;
            if(first==0 || now<next)return;
            if(!keep)speaker=first;
            began=now;
            next=now+Interval;
            played=false;
        }

        // Animation and hit tests use a clock wrapped at 4096 seconds.
        internal readonly float Phase(float time,int serial,float pitch)
        {
            if(speaker==0 || serial!=speaker)return 4f;
            float age=time-(float)(began%4096d);
            if(age<0f)age+=4096f;
            return age*pitch;
        }

        internal readonly bool CanPlay(int serial)=>speaker!=0 && speaker==serial && !played;
        internal void Played()=>played=true;
    }

    // Hold one short interval of motion for smooth rendering between server
    // updates. Distance and stride travel together, even across phase zero.
    private struct Motion
    {
        internal struct Key
        {
            internal Vector3 Position,Facing;
            internal float Speed,Gait,Burrow,Attack,Death,LeapPhase;
            internal bool Howling;
        }
        private Key from,to;
        private double mark,period;

        // A survey can place hunters after the AI tick. Restored hunters can
        // also wait for a crew member before taking their first step.
        internal Key Sample(AlienHunter h,double now)
        {
            if(period==0)Update(h,now);
            return At(now);
        }

        internal void Update(AlienHunter h,double now)
        {
            bool snap=period==0 || now-mark>.35d || now<mark || (h.Feet-to.Position).sqrMagnitude>16f;
            from=snap ? default : At(now);
            to=new Key {Position=h.Feet,Facing=h.Forward,Speed=h.Speed,Gait=h.Gait,
                Burrow=h.Burrow,Attack=h.Attack,Death=h.Death,Howling=h.Howling,LeapPhase=h.LeapPhase};
            if(snap)from=to;
            // The host wraps whole strides at 4096. Keep the fractional
            // phase travelling forward over the wrap on uneven updates.
            if(from.Gait>to.Gait+2048f)from.Gait-=4096f;
            if(from.Attack>to.Attack)from.Attack=0;
            if(to.LeapPhase>0f && from.LeapPhase>to.LeapPhase)from.LeapPhase=0f;
            period=snap ? .05 : Math.Max(.025,Math.Min(.15,now-mark));
            mark=now;
        }

        internal Key At(double now)
        {
            float t=period>0 ? Mathf.Clamp01((float)((now-mark)/period)) : 1f;
            if(t>=1f)return to;
            // Avoid a vertical flip when the target crosses behind a creature.
            float turn=Vector3.SignedAngle(from.Facing,to.Facing,Vector3.up);
            // On the touchdown packet, complete the extension instead of
            // playing a whole jump backwards between the last two positions.
            float leap=from.LeapPhase>0f && to.LeapPhase==0f && t<1f
                ? Mathf.Lerp(from.LeapPhase,1f,t) : Mathf.Lerp(from.LeapPhase,to.LeapPhase,t);
            return new Key{
                Position=Vector3.Lerp(from.Position,to.Position,t),
                Facing=Quaternion.AngleAxis(turn*t,Vector3.up)*from.Facing,
                Speed=Mathf.Lerp(from.Speed,to.Speed,t),
                Gait=Mathf.Lerp(from.Gait,to.Gait,t),
                Howling=to.Howling,
                LeapPhase=leap,
                Attack=Mathf.Lerp(from.Attack,to.Attack,t),
                Burrow=Mathf.Lerp(from.Burrow,to.Burrow,t),
                Death=Mathf.Lerp(from.Death,to.Death,t)
            };
        }
    }
}
