using System;
using UnityEngine;

namespace KrakenMare;

// Only active while an ordinary hunting party is listening. Native digging
// can run on a worker. No world queries, Unity objects or per-voxel allocation
// in Report. Multiple edits at one cut become a single short-lived sound.
internal static partial class AlienNoise
{
    internal const int Drill=53, Gun=132, Blast=200;
    private static readonly (Vector3 Point,int Range)[] events=new (Vector3,int)[24];
    private static volatile bool listening;
    internal static bool Active=>listening;
    private static int count;
    private static Vector3 focus;
    private static double sentryExpiry;
    private static Vector3 obstacle;
    private static float obstacleDistance;

    internal static void Reset()
    {
        lock(events){
            listening=false;
            count=0;
        }
        sentryExpiry=0;
        obstacleDistance=float.MaxValue;
    }

    internal static void Report(Vector3 point,int range)
    {
        if(!listening || !float.IsFinite(point.sqrMagnitude))return;
        lock(events){
            if(!listening || (point-focus).sqrMagnitude>(range+35f)*(range+35f))return;
            int replace=-1,quietest=range;
            for(int i=0;i<count;i++){
                var e=events[i];
                if((e.Point-point).sqrMagnitude<=9f){
                    if(range>=e.Range)events[i]=(point,range);
                    return;
                }
                if(e.Range<quietest){replace=i;quietest=e.Range;}
            }
            if(count<events.Length)events[count++]=(point,range);
            else if(replace>=0)events[replace]=(point,range);
        }
    }

    // Hearing locates a sound, never the identity or current position of
    // the source. A single event cannot refresh the search on every tick.
    internal static Vector3? Listen(Vector3 ear,float masking,out float score)
    {
        score=0f;
        Vector3? point=null;
        lock(events){
            listening=true;
            focus=ear;
            for(int i=0;i<count;i++){
                var e=events[i];
                float range=e.Range*(e.Range>=Gun ? 1f : masking);
                float value=range-(ear-e.Point).magnitude;
                if(value<=score)continue;
                point=e.Point;
                score=value;
            }
            count=0;
        }
        return point;
    }

    // Reuse the defence scan. Mantises take a detour around the closest
    // powered sentry, then commit when within striking distance.
    internal static void Sentry(Vector3 point,double now)
    {
        float d=(point-focus).sqrMagnitude;
        if(d>55f*55f || now<sentryExpiry && d>=obstacleDistance)return;
        obstacleDistance=d;
        obstacle=point;
        sentryExpiry=now+.85d;
    }

    internal static Vector3 Flank(Vector3 feet,Vector3 heading,float range,float side,double now)
    {
        if(now>=sentryExpiry || range<10f)return heading;
        var delta=obstacle-feet;
        delta.y=0f;
        float ahead=Vector3.Dot(delta,heading);
        if(ahead<0f || ahead>Math.Min(38f,range+4f))return heading;
        Vector3 across=new(-heading.z,0f,heading.x);
        float cross=Vector3.Dot(delta,across);
        if(Math.Abs(cross)>13f)return heading;
        float turn=Math.Abs(cross)<2f ? side : -Mathf.Sign(cross);
        return (heading+across*(turn*(1.05f-Math.Abs(cross)*.06f))).normalized;
    }
}
