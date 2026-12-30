using System;
using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Networking;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Entities;
using UnityEngine;

namespace KrakenMare;

internal sealed partial class AlienHunter
{
    // A single Rifthawk per siege. Only the host picks a victim and resolves
    // hits. Clients receive the grip and a bounded, cosmetic projectile.
    internal long Held;
    internal Vector3 AcidPoint,AcidVelocity;
    internal int AcidId;
    private Human grip;
    private Vector3 mark;
    private double windup,release,bite,acidEnd,resetDive;
    private bool dive;
    private float fall;

    internal Vector3 ChestPoint=>Chest;
    internal Vector3 Talons=>Feet+Forward*.65f-Vector3.up*.25f;

    private bool FlyTo(Vector3 destination,float speed,float dt)
    {
        var next=Vector3.MoveTowards(Feet,destination,speed*dt);
        var lift=Vector3.up*1.45f;
        if(AlienTerrain.Blocked(Feet+lift,next+lift,out _,out _) ||
           AlienTerrain.Blocked(Feet+Vector3.up*.18f,next+Vector3.up*.18f,out _,out _) ||
           !AlienTerrain.ClearBody(next,Kind,null))return false;
        Speed=(next-Feet).magnitude/dt;
        Feet=next;
        return true;
    }

    private void Glide(Vector3 to,float speed,float dt)
    {
        if(FlyTo(to,speed,dt))return;
        if(FlyTo(Feet+Vector3.up,5f,dt))return;
        var tangent=new Vector3(-Forward.z,0,Forward.x);
        if(!FlyTo(Feet+tangent,4f,dt))FlyTo(Feet-tangent,4f,dt);
    }

    private void Spit(double now)
    {
        var origin=AlienVisuals.Mouth(Kind,Feet,Forward,.45f);
        if(AlienTerrain.Blocked(Chest,origin,out _,out _))return;
        Vector3 delta=mark-origin;
        float duration=Mathf.Clamp(delta.magnitude/19f,.25f,1.6f);
        AcidVelocity=delta/duration;
        AcidPoint=origin;
        AcidId=AcidId==int.MaxValue ? 1 : Math.Abs(AcidId)+1;
        acidEnd=now+duration;
    }

    private void AcidTick(double now,float dt)
    {
        if(AcidId<=0)return;
        var next=now>=acidEnd ? mark : AcidPoint+AcidVelocity*dt;
        bool hit=AlienTerrain.Blocked(AcidPoint,next,out var surface,out var point);
        if(!hit && now<acidEnd){AcidPoint=next;return;}
        var incoming=AcidVelocity.normalized;
        AcidPoint=hit ? point : next;
        AcidId=-AcidId;
        AcidVelocity=Vector3.zero;
        AlienDirector.SplashAcid(AcidPoint-incoming*.08f,surface);
    }

    private bool Fall(double now,float dt,float sea)
    {
        Held=0;
        grip=null;
        if(now-Died>=AlienRules.BodyLifetime)return false;
        // Delay the harvestable final pose until contact. Recheck support
        // after a saved death and after a platform is dismantled.
        fall=Mathf.Min(fall+dt*10f,18f);
        float step=fall*dt;
        if(AlienTerrain.Blocked(Feet+Vector3.up*.18f,Feet-Vector3.up*(step+.04f),out _,out var p)){
            Feet=p;
            fall=0;
            Death=Mathf.Clamp01((float)(now-Died)*1.45f+.001f);
        }else if(Feet.y<=sea+.04f){
            Feet.y=sea+.04f;
            Death=1f;
        }else{
            Feet.y=Mathf.Max(sea+.04f,Feet.y-step);
            Death=Mathf.Min(.86f,Mathf.Clamp01((float)(now-Died)*1.45f+.001f));
        }
        return true;
    }

    internal bool Flight(double now,float dt,float sea,Human target)
    {
        AcidTick(now,dt);
        if(Health<=0)return Fall(now,dt,sea);
        Speed=0;
        Burrow=0;
        // A broken siege or a failed assault sends the flier up and away.
        // Finish an already airborne acid shot, but release any captive.
        if(!AlienDirector.AssaultActive && (AlienDirector.Withdrawing || now-Born>120d)){
            Held=0;grip=null;Attack=0;
            if(resetFlight==0)resetFlight=now+12d;
            Glide(Feet+Forward*14f+Vector3.up*8f,17f,dt);
            return now<resetFlight;
        }
        if(Held!=0){
            if(!grip || !AlienDirector.GrabAllowed(grip,sea) || now>=release ||
               (grip.CenterPosition-Talons).sqrMagnitude>6.25f ||
               AlienTerrain.Blocked(Chest,grip.CenterPosition,out _,out _)){
                grip=null;
                Held=0;
                Attack=0;
                resetDive=now+2d;
                ready=now+3d;
                return true;
            }
            // Lift vertically. A ceiling or a blocked player ends the lift.
            if(!AlienTerrain.Blocked(grip.CenterPosition,grip.CenterPosition+Vector3.up*1.4f,out _,out _))
                FlyTo(Feet+Vector3.up,2.4f,dt);
            Attack=.45f;
            if(now>=bite){
                bite=now+1.1d;
                AlienDirector.Claw(grip,Kind);
            }
            return true;
        }
        if(windup>0){
            Attack=Mathf.Clamp01((float)(now-windup)/1.2f);
            if(!struck && Attack>=.45f){
                struck=true;
                Spit(now);
            }
            if(Attack>=1f){
                Attack=0;
                windup=0;
                dive=true;
                ready=now+1.4d;
                resetDive=now+7d;
            }
            return true;
        }
        if(!target){
            if(!AlienDirector.AssaultActive)return now-lastSeen<25d;
            // The assault owns the rescue timer. Keep the hawk over the
            // site while the last defender is down or behind cover.
            Attack=0;
            Circle(AlienDirector.AssaultPoint,now,dt);
            return true;
        }
        lastSeen=now;
        var body=target.CenterPosition;
        var flat=Flat(body-Feet);
        if(flat.sqrMagnitude>.04f)Face(flat.normalized,dt);
        if(dive && now>=resetDive){dive=false;ready=now+.5d;}
        if(dive && now>=ready && AlienDirector.GrabAllowed(target,sea) &&
           !AlienTerrain.Blocked(Chest,body,out _,out _)){
            if((body-Talons).sqrMagnitude<1.05f){
                Held=target.ReferenceId;
                grip=target;
                bite=now+.2d;
                release=now+2.5d;
                dive=false;
                Attack=.45f;
                return true;
            }
            Attack=.28f;
            Glide(body-Forward*.65f+Vector3.up*.25f,14f,dt);
            return true;
        }
        Attack=0;
        if((Chest-body).sqrMagnitude>22f*22f){
            Glide(body+Vector3.up*7f,15f,dt);
        }else if(now>=ready && !dive && Feet.y>=body.y+3f){
            windup=now;
            struck=false;
            mark=body;
        }else{
            // Bank away after a strike and regain altitude before the next
            // pass. A shielded target draws fire onto the intervening wall.
            Circle(body,now,dt);
        }
        return true;
    }
    private void Circle(Vector3 center,double now,float dt)
    {
        float turn=(float)((now-Born)*.47d);
        var perch=center+new Vector3(Mathf.Sin(turn)*13f,8f,Mathf.Cos(turn)*13f);
        Glide(perch,9f,dt);
    }
    private double resetFlight;
}

internal static partial class AlienDirector
{
    private static readonly Collider[] sprayHits=new Collider[128];
    private static readonly HashSet<Structure> splashed=new();
    private static int paintedSpit;
    internal static bool GrabAllowed(Human h,float sea)=>Available(h,sea) &&
        !h.IsRagdoll && !h.IsBeingDragged && h.TargetLadder==null && h.Invulnerability<=0f &&
        !RoomController.IsRoomValid(GridController.World.RoomController.GetRoom(new WorldGrid(h.CenterPosition)));

    // The owning movement controller applies a short, breakable spring.
    // Never parent the player to a visual, disable controls or teleport.
    internal static void GripForce(Human h,Rigidbody body,float sea)
    {
        var bird=animals[AlienRules.FlyerSlot];
        if(bird==null || bird.Health<=0 || bird.Held==0 || bird.Held!=h.ReferenceId ||
           !h.HasAuthority || !GrabAllowed(h,sea) ||
           NetworkManager.IsClient && previous-received[AlienRules.FlyerSlot]>.45d)return;
        var delta=bird.Talons-h.CenterPosition;
        if(delta.sqrMagnitude>6.25f || AlienTerrain.Blocked(h.CenterPosition,bird.ChestPoint,out _,out _))return;
        var wanted=Vector3.ClampMagnitude(delta*8f+Vector3.up*2.4f,5f);
        body.AddForce(Vector3.ClampMagnitude(wanted-body.velocity,28f*Time.fixedDeltaTime),ForceMode.VelocityChange);
    }

    internal static void SplashAcid(Vector3 origin,Structure direct)
    {
        if(!GameManager.RunSimulation || NetworkManager.IsClient)return;
        const float radius=3.5f;
        foreach(var h in listeners){
            if(!h || h.IsDead || (h.CenterPosition-origin).sqrMagnitude>radius*radius ||
               AlienTerrain.Blocked(origin,h.CenterPosition,out _,out _))continue;
            Claw(h,AlienRules.Flyer);
        }
        int count=Physics.OverlapSphereNonAlloc(origin,radius,sprayHits,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
        try{
            Corrode(direct);
            for(int i=0;i<count;i++){
                var c=sprayHits[i];
                if(!c || c.gameObject.layer==(int)Layers.Terrain ||
                   (Thing.Find(c) ?? c.GetComponentInParent<Thing>()) is not Structure part ||
                   !AlienTerrain.Vulnerable(part) || splashed.Contains(part))continue;
                var point=c.bounds.ClosestPoint(origin);
                if((point-origin).sqrMagnitude>radius*radius ||
                   AlienTerrain.Blocked(origin,point,out var wall,out _) && wall!=part)continue;
                Corrode(part);
            }
        }finally{
            Array.Clear(sprayHits,0,count);
            splashed.Clear();
        }
    }

    private static void Corrode(Structure part)
    {
        if(!AlienTerrain.Vulnerable(part) || !splashed.Add(part))return;
        var state=part.DamageState;
        state.Damage(ChangeDamageType.Increment,state.MaxDamage*.06f,DamageUpdateType.Brute);
    }
}
