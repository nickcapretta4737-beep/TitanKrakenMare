using UnityEngine;

namespace KrakenMare;

internal sealed partial class AlienHunter
{
    private Vector3 departure,exitCourse;
    private double fleeingSince,tryExit;
    private int turn;

    // Leave in view, use the ordinary bridge/footing rules on structures
    // and dig on real soil. Only retire a stranded live model off-camera.
    private bool Withdraw(double now,float dt,float sea,in AlienDirector.Hunt hunt)
    {
        StopCall();
        if(fleeingSince==0d){
            fleeingSince=now;
            departure=Feet;
            exitCourse=Flat(hunt.Away).normalized;
            if(exitCourse.sqrMagnitude<.1f)exitCourse=Forward;
            ResetRoute();
        }
        double elapsed=now-fleeingSince;
        if(elapsed>25d && !AlienDirector.ObserverNearby(Feet))return false;
        if(((Feet-departure).sqrMagnitude>=32f*32f || elapsed>=12d || Burrow>.8f) &&
           !OnBlackwaterShore() && AlienTerrain.CanBurrow(Feet,support)){
            Speed=0;
            Burrow=Mathf.MoveTowards(Burrow,1f,dt*DigRate);
            return Burrow<1f;
        }
        Burrow=Mathf.MoveTowards(Burrow,0f,dt*DigRate);
        Speed=0;
        if(Burrow>0f)return true;
        float pace=now<ShockUntil ? 1.9f : 5.8f;
        if(support){
            // Backtrack to the pack's bank instead of trying to dig through
            // a floor. The route planner rechecks the span on every stride.
            var home=Flat(hunt.Home-Feet).normalized;
            if(home.sqrMagnitude>.1f){
                Pursue(hunt.Home+Vector3.up*.9f,0,home,home,pace,dt,now,sea,false,false);
                return true;
            }
        }
        if(now<tryExit)return true;
        var course=hunt.Steer(this,exitCourse);
        if(Advance(course,pace*dt,sea,now,false)){
            Speed=pace;
            Face(course,dt);
            return true;
        }
        // Turn at a bank. Don't oscillate on the same edge at 20 Hz.
        float sign=(Serial&1)==0 ? 1f : -1f;
        exitCourse=Quaternion.Euler(0,sign*(turn++%3==2 ? 111f : 56f),0)*exitCourse;
        Face(exitCourse,dt);
        tryExit=now+.22d;
        return true;
    }
}
