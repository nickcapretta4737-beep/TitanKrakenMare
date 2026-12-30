using System;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Pipes;
using UnityEngine;

namespace KrakenMare;

internal static partial class AlienDirector
{
    internal static float WiredRange=>32f+8f*Research.Level(18);
    internal static float GuardRange=>12f+3f*Research.Level(18);
    internal static bool InGuardSector(Device turret,Vector3 aim)
    {
        var local=turret.ThingTransform.InverseTransformPoint(aim);
        // The placement preview points along local +X. Limit traverse to
        // +/-45 degrees, while still allowing elevation to track fliers.
        return local.x>0f && Math.Abs(local.z)<=local.x;
    }
    internal static Vector3 SentryAim(AlienHunter h,bool head) => head
        ? AlienVisuals.Head(h.Kind,h.Feet,h.Forward,h.Burrow,h.Attack)
        : AlienVisuals.Body(h.Kind,h.Feet,h.Forward,h.Burrow,h.Attack);

    // Rank the small, fixed pack before testing visibility. A nearby active
    // strike takes precedence over a caller. Finish a wounded hunter or keep
    // the current lock when the threats are otherwise comparable.
    private static float SentryPriority(AlienHunter h,float distance,AlienHunter tracked)
    {
        float urgency=h.Attack>0 || h.LeapPhase>0 ? 48f : h.Howling ? 35f : h.Speed>5f ? 7f : 0f;
        return urgency+(h.Health<=AlienRules.ShotDamage ? 6f : 0f)+(h==tracked ? 3f : 0f)-distance;
    }

    internal static AlienHunter SentryTarget(Vector3 eye,float sea,out Vector3 hit,Device turret=null,
        AlienHunter tracked=null,Thing emitter=null)
    {
        hit=default;
        if(!(eye.y>sea))return null;
        bool guard=turret && turret.PrefabName==SentryKit.GuardName;
        float range=guard ? GuardRange : turret ? WiredRange : 25f;
        if(turret)emitter=turret;
        Span<(int slot,float score)> ordered=stackalloc (int,float)[animals.Length];
        int count=0;
        for(int i=0;i<animals.Length;i++)
        {
            var h=animals[i];
            if(h==null || h.Health<=0 || !(h.Burrow<=.25f) || !(h.Feet.y>sea))continue;
            // Allow for head reach and elevation in the broad test. Check
            // the actual aim point against the exact range before tracing.
            float d2=(h.Feet-eye).sqrMagnitude;
            float broad=range+AlienRules.PoseRadius(h.Kind);
            if(!(d2<=broad*broad))continue;
            float score=SentryPriority(h,MathF.Sqrt(d2),tracked);
            int j=count++;
            while(j>0 && ordered[j-1].score<score){ordered[j]=ordered[j-1];j--;}
            ordered[j]=(i,score);
        }

        for(int i=0;i<count;i++)
        {
            var h=animals[ordered[i].slot];
            for(int point=0;point<2;point++)
            {
                var aim=SentryAim(h,point==1);
                if(guard && !InGuardSector(turret,aim))continue;
                if(!(aim.y>sea && (aim-eye).sqrMagnitude<=range*range) || !ClearPath(eye,aim))continue;
                if(turret)
                {
                    // The muzzle projects forward and sideways from the
                    // pivot. Test both segments for people, deck and water.
                    var muzzle=SentryKit.Aim(turret,aim);
                    if(!(muzzle.y>sea) || !ClearPath(eye,muzzle) || !ClearPath(muzzle,aim))continue;
                }
                hit=aim;
                return h;
            }
        }
        return null;

        bool ClearPath(Vector3 start,Vector3 end)
        {
            Vector3 delta=end-start;
            float length=delta.magnitude, clear=length;
            if(!(length>.001f) || !float.IsFinite(length))return false;
            var ray=delta/length;
            AlienWorldHit.Trace(null,start,ray,ref clear,emitter);
            return clear>=length && !AlienWaterHit.Trace(start,ray,sea,length,out _);
        }
    }
}
