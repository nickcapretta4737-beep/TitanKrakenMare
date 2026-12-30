using System;
using System.Collections.Generic;
using Assets.Scripts.Objects;
using UnityEngine;

namespace KrakenMare;

internal sealed partial class AlienHunter
{
    // A probe never moves the hunter. A planned edge and a live stride have
    // the same footing, headroom, wall and climb requirements.
    private struct Contact
    {
        internal Vector3 Point, Edge;
        internal Structure Floor, Face;
    }

    private bool Traverse(Vector3 start,Structure floor,Vector3 course,float length,float sea,
        bool allowClimb,out Contact hit)
    {
        hit=default;
        var p=start;
        var under=floor;
        float chest=AlienRules.Height(Kind)*.53f;
        // Even on a slow host a 45 degree tread cannot exceed the step-up
        // limit. Trace parallel to the slope, not horizontally into the riser.
        int slices=Mathf.Max(1,Mathf.CeilToInt(length/.4f));
        for(int i=0;i<slices;i++){
            var next=p+course*(length/slices);
            var from=p+Vector3.up*chest;
            if(AlienTerrain.Step(next,Kind,sea,out var point,out var part) &&
               AlienTerrain.Connected(p,under,point,part,sea) &&
               (!AlienTerrain.Blocked(from,point+Vector3.up*chest,out var obstruction,out _) ||
                (!obstruction && !part && point.y>p.y+.02f))){
                p=point;
                under=part;
                continue;
            }
            if(!allowClimb || !AlienTerrain.Blocked(from,from+course*(length/slices+(Giant?1f:.34f)),
                    out var wall,out var contact) || !wall)return false;

            // Only a continuous approach to a solid face can become a climb.
            // Keep the actual supporting ledge and recheck it during the pull.
            var edge=new Vector3(contact.x,start.y,contact.z);
            var beyond=edge+course*.46f;
            if(!AlienTerrain.Ground(beyond+Vector3.up*2.95f,2.4f,sea,out var landing,out var deck) ||
               !deck || !AlienTerrain.ClearBody(landing,Kind,deck) ||
               !AlienTerrain.ClimbPath(start,floor,edge,wall,landing,deck,sea))return false;
            float top=landing.y+.4f;
            Vector3 corner=new(start.x,top,start.z);
            if(AlienTerrain.Blocked(start+Vector3.up*chest,corner,out _,out _) ||
               AlienTerrain.Blocked(corner,new Vector3(landing.x,top,landing.z),out _,out _))return false;
            hit=new Contact{Point=landing,Floor=deck,Face=wall,Edge=edge};
            return true;
        }
        hit=new Contact{Point=p,Floor=under};
        return true;
    }

    private bool Advance(Vector3 course,float step,float sea,double now,bool direct)
    {
        if(!Traverse(Feet,support,course,step,sea,direct,out var next))return false;
        if(!next.Face){
            Feet=next.Point;
            support=next.Floor;
        }else{
            climbFrom=Feet;
            climbEdge=next.Edge;
            climbFace=next.Face;
            climbTo=next.Point;
            ledge=next.Floor;
            climbTime=now;
        }
        return true;
    }

    private Route route;
    private double checkProgress;
    private Vector3 trackedGoal;
    private float closestApproach;
    private long trackedPlayer;

    // Track height as well as horizontal distance. A lap around a pillar or
    // a shuffle along the bank must not continually reset the pursuit timer.
    private static float Remaining(Vector3 p,Vector3 goal)
    {
        var delta=goal-p;
        delta.y-=.9f;
        return delta.magnitude+.8f*Mathf.Abs(delta.y);
    }

    private void ResetRoute()
    {
        checkProgress=0;
        route?.Clear();
    }

    private bool Pursue(Vector3 body,long owner,Vector3 course,Vector3 direct,float pace,
        float dt,double now,float sea,bool siege,bool canLeap)
    {
        float remaining=Remaining(Feet,body);
        if(checkProgress==0 || trackedPlayer!=owner ||
           (trackedGoal-body).sqrMagnitude>12.25f && route?.StillCrossing(body)!=true){
            ResetRoute();
            trackedGoal=body;
            trackedPlayer=owner;
            checkProgress=now+1.15d;
            closestApproach=remaining;
        }
        if(remaining<closestApproach-.65f){
            checkProgress=now+1.15d;
            closestApproach=remaining;
        }

        if(route==null || route.Idle){
            float step=pace*dt;
            // A pack lane is optional. A narrow entrance takes priority.
            if(now<checkProgress && Flat(body-Feet).sqrMagnitude>.16f &&
               (Advance(course,step,sea,now,true) ||
                ((course-direct).sqrMagnitude>.001f && Advance(course=direct,step,sea,now,true)))){
                Face(course,dt);
                Speed=pace;
                blockedSince=0;
                StopCall();
                return true;
            }
            route??=new Route();
            route.Start(Feet,support,body,sea);
        }
        Speed=0;
        if(blockedSince==0)blockedSince=now;
        if(route.WaitUntil>now)return false;
        if(route.WaitUntil>0)route.Start(Feet,support,body,sea);
        if(route.Searching){
            route.Search(this,sea,now);
            if(route.Searching){
                Face(direct,dt);
                return !Howling;
            }
            if(route.WaitUntil>0){
                if(canLeap && Kind==AlienRules.Burrower && TryLeap(body,now,sea,siege)){
                    ResetRoute();
                    return true;
                }
                return false;
            }
        }
        StopCall();
        // Commit to the selected detour, even across a run that temporarily
        // takes us farther from the player. Follow short edges at a controlled
        // gait, without applying the pack's lateral offset to each waypoint.
        float speed=Mathf.Min(pace,6.8f);
        float budget=speed*dt;
        while(budget>.001f && !route.Idle){
            var waypoint=route.Next;
            var offset=Flat(waypoint-Feet);
            float distance=offset.magnitude;
            if(distance<.025f){
                if(Mathf.Abs(waypoint.y-Feet.y)>.48f){route.Invalidate(now);return false;}
                route.Pop();
                continue;
            }
            var forward=offset/distance;
            float stride=Mathf.Min(budget,distance);
            if(!Advance(forward,stride,sea,now,true)){
                route.Invalidate(now);
                return false;
            }
            Face(forward,dt);
            Speed=speed;
            progress=now;
            blockedSince=0;
            checkProgress=now+1.15d;
            budget-=stride;
            if(ledge){
                // A real climb lands just beyond the face. Its lip can have
                // shifted since planning, so replan from the actual landing.
                route.Clear();
                break;
            }
            if(distance<=stride+.001f){
                if(Mathf.Abs(waypoint.y-Feet.y)>.48f){route.Invalidate(now);return false;}
                route.Pop();
            }
        }
        return true;
    }

    // Incremental best-first search on real, sampled surfaces. A node records
    // the floor and height so a catwalk and the beach below it stay distinct.
    // Only blocked hunters allocate a workspace. Reuse it on later searches.
    private sealed class Route
    {
        private const int Limit=420, Expansions=128;
        private const float Grid=.72f;
        private struct Node
        {
            internal Vector3 Point;
            internal Structure Part;
            internal int Parent;
            internal float Cost,Score;
            internal bool Via;
        }
        private readonly Node[] nodes=new Node[Limit];
        private readonly Vector3[] waypoints=new Vector3[Expansions+1];
        private readonly HashSet<(int,int,int)> visited=new(Limit);
        private int count,left,best,expanded;
        private float closest;
        private Vector3 goal,hint,exit,origin;
        private long span;
        private bool guided,retryUnguided;
        internal bool Searching {get;private set;}
        internal double WaitUntil {get;private set;}
        internal bool Idle=>left==0 && !Searching && WaitUntil==0;
        internal Vector3 Next=>waypoints[left-1];
        internal void Pop()=>left--;

        // Strafing along the far bank should not restart a multi-tick search
        // or send a hunter already committed to the span into its side.
        internal bool StillCrossing(Vector3 body)=>span!=0 && (Searching || left>0) &&
            Vector3.Dot(body-exit,exit-hint)>=-6f;

        internal void Clear()
        {
            Array.Clear(nodes,0,count);
            visited.Clear();
            left=count=expanded=best=0;
            span=0;
            WaitUntil=0;
            Searching=false;
        }

        internal void Invalidate(double now)
        {
            Clear();
            WaitUntil=now+.25d;
        }

        internal void Start(Vector3 start,Structure part,Vector3 body,float sea)
        {
            Clear();
            goal=body;
            span=retryUnguided ? 0 : AlienTerrain.BridgeHint(start,body,sea,part,out hint,out exit);
            retryUnguided=false;
            guided=span!=0 || AlienTerrain.ApproachHint(start,body,sea,out hint);
            origin=start;
            if(span!=0){
                // Snap just the lateral grid axis to the deck centreline.
                // Large hunters have little room between the open doors.
                if(Mathf.Abs(exit.x-hint.x)<.1f)
                    origin.x=hint.x+Grid*Mathf.RoundToInt((start.x-hint.x)/Grid);
                else
                    origin.z=hint.z+Grid*Mathf.RoundToInt((start.z-hint.z)/Grid);
            }
            closest=Remaining(start,goal);
            nodes[count++]=new Node{Point=start,Part=part,Parent=-1,Via=span!=0 && part && part.ReferenceId==span};
            visited.Add(Key(start));
            Searching=true;
        }

        private (int,int,int) Key(Vector3 p)
        {
            var d=p-origin;
            return (Mathf.RoundToInt(d.x/Grid),Mathf.RoundToInt(d.z/Grid),Mathf.RoundToInt(d.y/.65f));
        }

        private void Finish(double now,int crossed=0)
        {
            // Do not follow a dead end which offers only sideways movement.
            // A verified crossing can end farther away on the correct bank.
            if(crossed>0 || best>0 && closest<Remaining(nodes[0].Point,goal)-.65f)
                for(int i=crossed>0 ? crossed : best;i>0;i=nodes[i].Parent)waypoints[left++]=nodes[i].Point;
            Searching=false;
            Array.Clear(nodes,0,count);
            count=0;
            // An inaccessible bridge should not permanently mask a staircase.
            retryUnguided=span!=0 && crossed==0;
            if(left==0)WaitUntil=now+(retryUnguided ? .25d : 2.5d);
        }

        internal void Search(AlienHunter hunter,float sea,double now)
        {
            // Fixed physics budget per host simulation step, including when
            // the whole pack is stranded. No navigation bake or world scan.
            for(int budget=0;budget<3;budget++){
                int current=-1;
                float score=float.PositiveInfinity;
                for(int j=0;j<count;j++)
                    if(nodes[j].Score<score){current=j;score=nodes[j].Score;}
                if(current<0 || expanded++>=Expansions){Finish(now);return;}
                Node parent=nodes[current];
                nodes[current].Score=float.PositiveInfinity;
                if(parent.Part && !AlienTerrain.Footing(parent.Part))continue;
                for(int x=-1;x<=1;x++)
                for(int z=-1;z<=1;z++){
                    if(x==0 && z==0)continue;
                    var offset=new Vector3(x*Grid,0,z*Grid);
                    if(current==0)offset+=origin-parent.Point;
                    if(visited.Contains(Key(parent.Point+offset)))continue;
                    if(!hunter.Traverse(parent.Point,parent.Part,offset.normalized,offset.magnitude,sea,true,out var edge) ||
                       !visited.Add(Key(edge.Point)))continue;
                    var p=edge.Point;
                    float distance=Remaining(p,goal);
                    float cost=parent.Cost+(p-parent.Point).magnitude+(edge.Face?1f:0f);
                    float toEntry=guided ? Flat(p-hint).magnitude : 0f;
                    bool onSpan=span!=0 && edge.Floor && edge.Floor.ReferenceId==span;
                    bool via=parent.Via || toEntry<1.2f && (span==0 || onSpan);
                    // Hints bias the frontier toward an offset stair foot or
                    // accessible deck edge. They never bypass a footing check.
                    float estimate=span!=0 ? (via ? (p-exit).magnitude : (p-hint).magnitude+6f)
                        : via ? distance : toEntry+.82f*Remaining(hint,goal)+.18f*distance;
                    float priority=cost*.48f+estimate-(edge.Floor?1.15f:0f);
                    nodes[count]=new Node{Point=p,Part=edge.Floor,Parent=current,
                        Cost=cost,Score=priority,Via=via};
                    if(distance<closest){closest=distance;best=count;}
                    count++;
                    // Carry the route all the way off the telescoping bays.
                    // Steering toward an off-axis player halfway over a narrow
                    // bridge would push the pack into the edge again.
                    if(span!=0 && via && !onSpan && (p-exit).sqrMagnitude<3.24f &&
                       Vector3.Dot(p-exit,exit-hint)>0){
                        Finish(now,count-1);
                        return;
                    }
                    if(count==Limit || closest<1.55f || span==0 && closest<Remaining(nodes[0].Point,goal)-4f){
                        Finish(now);
                        return;
                    }
                }
            }
        }
    }
}
