using System;
using Assets.Scripts.Objects;
using UnityEngine;
using AccessBridge = Objects.Pipes.AccessBridge;

namespace KrakenMare;

internal static partial class AlienTerrain
{
    private static readonly Collider[] crossings=new Collider[512];

    // Only queried when a takeoff and landing have passed footing checks.
    // Consider both orientations even when all moving panels have folded.
    internal static bool RetractedBetween(Vector3 a,Vector3 b)
    {
        int n=Physics.OverlapSphereNonAlloc((a+b)*.5f,7.5f+(a-b).magnitude*.5f,
            crossings,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
        bool blocked=n==crossings.Length;
        for(int i=0;i<n && !blocked;i++){
            if(!crossings[i] || Part(crossings[i]) is not AccessBridge bridge || !bridge.IsStructureCompleted)continue;
            var deck=Deck(bridge);
            blocked=(!Sound(bridge) || !deck.Supports(bridge,null)) && deck.Crosses(a,b);
        }
        Array.Clear(crossings,0,n);
        return blocked;
    }
}

internal sealed partial class AlienHunter
{
    private Vector3 bank,launch,landing;
    private Structure destination;
    private double leapTime,retry;
    private float travel;
    internal float LeapPhase;
    internal Vector3 SavePoint=>LeapPhase>0f ? launch : support is AccessBridge ? bank :
        ledge ? climbFrom : Feet;

    private bool RegainFooting(float sea,bool bankOnly=false)
    {
        StopCall();
        Speed=LeapPhase=Attack=0;
        ledge=climbFace=destination=strikePart=null;
        victim=null;
        swing=0;
        // If an occupied bridge folds, recover on the last supported side.
        // No search ahead that could send a stranded animal across the gap.
        bankOnly|=support is AccessBridge;
        if(AlienTerrain.Ground(bank+Vector3.up*.5f,4f,sea,out var p,out var part) &&
           (!bankOnly || part is not AccessBridge) &&
           AlienTerrain.ClearBody(p,Kind,part)){
            Feet=p;
            support=part;
            return true;
        }
        return !bankOnly && AlienTerrain.Ground(Feet+Vector3.up*.6f,18f,sea,out Feet,out support) &&
            AlienTerrain.ClearBody(Feet,Kind,support);
    }

    private Vector3 Arc(float t)
    {
        var p=Vector3.Lerp(launch,landing,t);
        float height=1.48f+.53f*Mathf.Abs(landing.y-launch.y);
        p.y+=4f*height*t*(1f-t);
        return p;
    }

    // Count the clear span between solid lips. The foot centres stand a
    // little back on each side, so three missing 2 m bays remain reachable.
    private bool WithinSpan(Vector3 dir,float length,float sea,Structure part)
    {
        const float limit=6f;
        if(length<=limit)return true;
        float lip=SupportedLip(Feet,support,dir,sea)+SupportedLip(landing,part,-dir,sea);
        return length-lip<=limit+.01f;
    }

    private static float SupportedLip(Vector3 start,Structure floor,Vector3 dir,float sea)
    {
        float lo=0,hi=.92f;
        for(int i=0;i<9;i++){
            float run=(hi+lo)*.5f;
            if(AlienTerrain.Ground(start+dir*run+Vector3.up*.24f,.48f,sea,out var hit,out var support) &&
               AlienTerrain.Connected(start,floor,hit,support,sea))lo=run;
            else hi=run;
        }
        return lo;
    }

    private bool ClearArc(Vector3 a,Vector3 b)
    {
        var offset=Vector3.up*.4f;
        return !AlienTerrain.Blocked(a+offset,b+offset,out _,out _) &&
            AlienTerrain.ClearBody(b,Kind,null);
    }

    private bool TryLeap(Vector3 body,double now,float sea,bool siege)
    {
        if(now<retry || support is AccessBridge)return false;
        retry=now+.8d;
        Vector3 delta=Flat(body-Feet);
        if(delta.sqrMagnitude<.25f)return false;
        // An ordinary gap can separate a hunter and a player well outside
        // any building. Don't turn every failed turn on solid soil into a leap.
        if(!siege && AlienTerrain.Ground(Feet+delta.normalized*.84f+Vector3.up*.56f,
            1.98f,sea,out _,out _))return false;
        float reach=Mathf.Min(6.9f,delta.magnitude+.45f);
        launch=Feet;
        for(int side=0;side<3;side++){
            var dir=Quaternion.Euler(0,side==0?0:side==1?17:-17,0)*delta.normalized;
            for(float run=reach;run>=.9f;run-=.48f){
                Vector3 above=Feet+dir*run+Vector3.up*6.05f;
                if(!AlienTerrain.Ground(above,9f,sea,out landing,out var part) ||
                   part is AccessBridge || landing.y>Feet.y+6f || part && part==support ||
                   !AlienTerrain.ClearBody(landing,Kind,part) ||
                   !WithinSpan(dir,run,sea,part))continue;
                if(AlienTerrain.RetractedBetween(Feet,landing))break;
                bool valid=true;
                Vector3 prev=Feet;
                for(int n=1;n<=14;n++){
                    var p=Arc(n/14f);
                    if(!ClearArc(prev,p)){valid=false;break;}
                    prev=p;
                }
                if(!valid)continue;
                destination=part;
                travel=.68f+run*.08f+Mathf.Abs(landing.y-Feet.y)*.055f;
                leapTime=now;
                LeapPhase=.001f;
                Speed=0;
                Forward=dir;
                return true;
            }
        }
        return false;
    }

    private bool ContinueLeap(double now,float sea)
    {
        float phase=Mathf.Clamp01((float)(now-leapTime)/travel);
        var p=Arc(phase);
        if(!AlienTerrain.Ground(landing+Vector3.up*.24f,.48f,sea,out var floor,out var part) ||
           part!=destination || !AlienTerrain.ClearBody(floor,Kind,part) ||
           !ClearArc(Feet,p) || AlienTerrain.RetractedBetween(launch,landing)){
            bank=launch;
            retry=now+1d;
            return RegainFooting(sea,true);
        }
        Feet=p;
        LeapPhase=phase;
        if(phase>=1f){
            Feet=bank=floor;
            support=part;
            destination=null;
            LeapPhase=0;
            retry=now+2d;
            progress=now;
            blockedSince=0;
        }
        return true;
    }
}
