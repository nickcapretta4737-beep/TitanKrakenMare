using System;
using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Entities;
using Assets.Scripts.Util;
using HarmonyLib;
using TerrainSystem;
using UnityEngine;

namespace KrakenMare;

// Only the machine that owns the body applies wind. Gravity, collision
// response and network position updates continue through native physics.
[HarmonyPatch]
internal static class CycloneWind
{
    private const float Capture = .5f, ThrowUp = 45f, ThrowOut = 26f;
    private const double InwardSeconds = 1.15d, CarrySeconds = 5.5d;
    private sealed class Exposure
    {
        internal Vector3 Position, Flow, Heading;
        internal double CheckAt, ReleasedUntil, LastLift = -100, Launched = -100;
        internal bool Covered;
        internal double CapturedAt = -100, WindUntil = -100;
        internal float BaseY, Pull;
        internal void FreePilot()
        {
            CapturedAt=Launched=WindUntil=-100;
            Pull=0f;
        }
    }

    private static readonly Dictionary<long,Exposure> samples = new();
    private static double scanAt = -1;
    private static int seed;
    private static bool warned;

    internal static void Reset()
    {
        samples.Clear();
        scanAt = -1;
        warned = false;
    }

    private static bool Free(DynamicThing thing) =>
        thing && thing.HasAuthority && thing is Human or Item or DraggableThing &&
        thing is not (Lander or IPlayerVehicle) && thing.ParentSlot==null &&
        thing.GridController==GridController.World && !thing.IsBeingDestroyed && !thing.IsCursor &&
        !thing.IsForceKinematic && !thing.IsBeingDragged && !thing.Joint && !thing.OnConveyor &&
        (thing is not Human h || (!h.IsDead && !h.IsSleeping && h.TargetLadder==null &&
            (h.IsLocalPlayer || h.OrganBrain?.IsOnline==true)));

    private static void Warn(Exception error)
    {
        if(warned)return;
        warned=true;
        Debug.LogWarning("Kraken Mare skipped a cyclone physics sample. "+error.Message);
    }

    // Some dropped inventory no longer ticks once it comes to rest. Only wake
    // free, exposed objects in the moving swath, never parked ships or storage.
    internal static void WakeLoose(in Front f)
    {
        if(!f.InCyclone){
            if(scanAt>=0 || samples.Count>0)Reset();
            return;
        }
        if(seed!=f.StormSeed || f.Seconds+1.1<scanAt){
            Reset();
            seed=f.StormSeed;
        }
        if(f.Seconds<scanAt || f.Wind<=12f || ThreadedManager.IsThread)return;
        scanAt=f.Seconds+1d;
        try {
            foreach(var thing in OcclusionManager.AllDynamicThings.Active()){
                if(!thing || thing is Human || thing.ParentSlot!=null)continue;
                var body=thing.ActiveRigidbody;
                if(!body || body.isKinematic || !body.IsSleeping())continue;
                if(Flow(thing,body.worldCenterOfMass,f,out _,out _,out _,waking:true))
                    body.WakeUp();
            }
        }catch(Exception error){Warn(error);}
    }

    private static bool Flow(DynamicThing thing,Vector3 p,in Front f,out Exposure entry,out Vector3 flow,out float speed,
        bool waking=false)
    {
        entry=null;
        flow=Vector3.zero;
        speed=0f;
        if(!f.InCyclone || f.Wind<5f || ThreadedManager.IsThread || !float.IsFinite(p.sqrMagnitude) ||
           p.y<=f.SeaLevel || p.y>=f.SeaLevel+Front.FunnelHeight)return false;
        // Beyond the outer edge in Front.WindAt only the 0.30 m/s breeze
        // remains. Avoid the full wind and shelter calculation across the map.
        float dx=p.x-f.EyeX, dz=p.z-f.EyeZ;
        if(dx*dx+dz*dz>=Front.CycloneReach*Front.CycloneReach)return false;
        var wind=f.WindAt(p.x,p.z);
        speed=wind.Speed;
        // All callers require free, locally owned bodies. Resting debris
        // needs stronger wind, so test its threshold before any shelter rays.
        if(speed<5f || (waking && speed<=12f) || !WorldManager.HasGravityAtHeight(p.y) ||
           thing.ReferenceId<=0 || !Free(thing))return false;
        flow=new Vector3(wind.X,0f,wind.Z);
        long id=thing.ReferenceId;
        if(!samples.TryGetValue(id,out entry))samples[id]=entry=new Exposure();
        if(f.Seconds>=entry.CheckAt || f.Seconds<entry.CheckAt-.4 ||
           (p-entry.Position).sqrMagnitude>1f || Vector3.Dot(entry.Flow,flow)<.96f){
            entry.Position=p;
            entry.Flow=flow;
            entry.CheckAt=f.Seconds+(thing is Human ? .10 : .32);
            entry.Covered=true;
            entry.Covered=CycloneDamage.Sheltered(thing,p,-flow);
        }
        return !entry.Covered;
    }

    private static bool Carrying(Human h)
    {
        if (ThreadedManager.IsThread || !Titan.Read(out Front f) || !f.InCyclone || seed!=f.StormSeed ||
            WorldManager.IsGamePaused || !h || !samples.TryGetValue(h.ReferenceId,out var state) ||
            state.Covered || state.Pull<.12f || f.Seconds>state.WindUntil) return false;
        return Free(h) && h.PlayableAreaState!=PlayableAreaRule.Invalid &&
            h.CenterPosition.y>f.SeaLevel && h.CenterPosition.y<f.SeaLevel+Front.FunnelHeight;
    }

    // DynamicThing clamps speed on every physics step, even for a body
    // launched by an external force. Include the converging updraft.
    [HarmonyPostfix,HarmonyPatch(typeof(Human),nameof(Human.MaxMovementSpeed),MethodType.Getter)]
    private static void ThrowLimit(Human __instance,ref float __result)
    {
        if(Carrying(__instance)) __result=Mathf.Max(__result,54f);
    }

    // Both jetpack modes call this method. Keep fuel, exhaust and controls
    // native, but cut effective thrust progressively inside the updraft.
    [HarmonyPrefix,HarmonyPatch(typeof(MovementController),"HandleJetpack",typeof(float),typeof(bool))]
    private static bool Flight(MovementController __instance,ref float __0)
    {
        var pilot=__instance.parentEntity;
        if(HunterSnare.Grounding(pilot)){
            if(pilot.TryGetJetpack(out var pack) && pack)pack.CurrentEmission=0;
            return false;
        }
        if(Carrying(pilot))__0*=Mathf.Lerp(1f,.08f,samples[pilot.ReferenceId].Pull);
        return true;
    }

    // Automatic braking would cancel the incoming spiral before launch.
    [HarmonyPrefix,HarmonyPatch(typeof(MovementController),"StabilizeJetpack")]
    private static bool Stabilize(MovementController __instance) =>
        !HunterSnare.Grounding(__instance.parentEntity) && !Carrying(__instance.parentEntity);

    [HarmonyPrefix,HarmonyPatch(typeof(MovementController),"LockToGround",typeof(bool))]
    private static bool Ground(MovementController __instance)
    {
        if(!Titan.Read(out Front f) || !f.InCyclone || WorldManager.IsGamePaused)return true;
        try {
            Human h=__instance.parentEntity;
            if(!h)return true;
            if(Carrying(h))return false;
            var p=h.CenterPosition;
            return f.FunnelAt(p.x,p.y,p.z,out _)<Capture || !Flow(h,p,f,out var state,out _,out _) ||
                f.Seconds<state.ReleasedUntil;
        }catch(Exception error){Warn(error);return true;}
    }

    private static void Push(Rigidbody body,DynamicThing thing,Vector3 force,ForceMode mode)
    {
        body.AddForce(force,mode);
        if(thing is Entity { IsRagdoll:true } entity)
            foreach(var part in entity.RagdollParts){
                var limb=part.Rigidbody;
                if(limb && limb!=body && !limb.isKinematic)limb.AddForce(force,mode);
            }
    }

    private static void ThrowPlayer(Human h,Rigidbody body,Vector3 p,Vector3 v,in Front f,Exposure state,
        Vector3 lateral,float edge)
    {
        if(edge<=0f || h.PlayableAreaState==PlayableAreaRule.Invalid){
            state.FreePilot();
            return;
        }
        if(f.Seconds>=state.Launched && f.Seconds<state.Launched+CarrySeconds){
            // Maintain the throw against drag. A wall can stop the lateral
            // component without cancelling the updraft. Shelter is sampled
            // in Flow on every step after a metre of motion.
            if(p.y-state.BaseY>=210f || (f.Seconds>state.Launched+.35 && v.y<2f)){
                state.FreePilot();
                return;
            }
            state.WindUntil=f.Seconds+.25d;
            state.Pull=edge;
            float up=Mathf.Clamp((ThrowUp-v.y)*8f,0f,48f);
            float outflow=Mathf.Clamp((ThrowOut-Vector3.Dot(v,state.Heading))*6f,0f,30f);
            Push(body,h,(Vector3.up*up+state.Heading*outflow)*edge,ForceMode.Acceleration);
            return;
        }

        float power=f.FunnelAt(p.x,p.y,p.z,out var offset,out float pull);
        if(f.Seconds>=state.ReleasedUntil && pull>.001f){
            Vector3 radial=new(offset.X,0f,offset.Z);
            float distance=radial.magnitude;
            radial=distance>.1f ? radial/distance : new Vector3(f.FromX,0f,f.FromZ);
            Vector3 tangent=new(-radial.z,0f,radial.x);
            if(state.CapturedAt<0d && power>=Capture){
                state.CapturedAt=f.Seconds;
                state.BaseY=p.y;
            }
            bool caught=state.CapturedAt>=0d;
            state.Pull=(caught?1f:pull)*edge;
            state.WindUntil=f.Seconds+.25d;
            double held=f.Seconds-state.CapturedAt;
            float throat=.6f*Front.FunnelWidth((p.y-f.SeaLevel)/Front.FunnelHeight);
            // Enter the narrower rotating column before being ejected. A
            // fast moving storm or a collision must not trap the pilot.
            if(caught && held>=InwardSeconds && (distance<=throat || held>=2.6d)){
                // Release along a tangent with outward momentum. Pick once
                // so the moving eye cannot steer the same pilot back in.
                Vector3 heading=radial*.8f+tangent*.6f;
                if(Mathf.Abs(p.x)>VoxelConstants.Offset-240f && p.x*heading.x>0f)heading.x*=-1f;
                if(Mathf.Abs(p.z)>VoxelConstants.Offset-240f && p.z*heading.z>0f)heading.z*=-1f;
                state.Heading=heading;
                state.Launched=f.Seconds;
                state.CapturedAt=-100;
                state.ReleasedUntil=f.Seconds+12d;
                Vector3 exit=heading*ThrowOut+Vector3.up*ThrowUp;
                Push(body,h,(exit-v)*edge,ForceMode.VelocityChange);
                return;
            }

            // Start lifting in the spray. In the core, follow the bent axis
            // with enough inward velocity to overcome the passing storm.
            float spin=Mathf.Min(1f,distance/12f);
            var ahead=f.EyeAt(f.StormAge+.25d);
            Vector3 drift=Vector3.ClampMagnitude(new Vector3(ahead.X-f.EyeX,0f,ahead.Z-f.EyeZ)*4f,14f);
            Vector3 target=drift+(-radial*32f+tangent*17f)*spin+Vector3.up*(caught?35f:24f);
            Vector3 draw=Vector3.ClampMagnitude((target-v)*6f,88f);
            Push(body,h,(draw*state.Pull+lateral*(.42f*(1f-pull)*edge)),ForceMode.Acceleration);
            return;
        }
        state.FreePilot();
        // Ordinary crosswinds outside the column should not snatch a person
        // hundreds of metres before the visible tornado reaches them.
        if(f.Seconds>=state.ReleasedUntil && edge>0f)
            Push(body,h,lateral*(.42f*edge),ForceMode.Acceleration);
    }

    internal static void Apply(DynamicThing thing,Rigidbody body,Vector3 p,in Front f)
    {
        try {
            if(!Flow(thing,p,f,out var state,out var flow,out float speed)){
                if(thing is Human && !ThreadedManager.IsThread && samples.TryGetValue(thing.ReferenceId,out state))
                    state.FreePilot();
                return;
            }
            bool player=thing is Human;
            if(player && speed<=12f && body.IsSleeping())return;
            Vector3 v=body.velocity;
            float drag=player ? 1f : Mathf.Clamp(Mathf.Sqrt(32f/Mathf.Max(body.mass,.2f)),.28f,1.32f);
            float strength=Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(5f,18f,speed));
            Vector3 target=flow*(speed*.73f);
            Vector3 lateral=Vector3.ClampMagnitude((target-new Vector3(v.x,0f,v.z))*(.80f*drag),10f)*strength;
            // Fade forces at the playable boundary before momentum can take a
            // body outside the map. Keep the native out-of-bounds correction.
            float margin=VoxelConstants.Offset-Mathf.Max(Mathf.Abs(p.x),Mathf.Abs(p.z));
            float edge=Mathf.Clamp01((margin-42f)/90f);
            if(thing is Human human){
                ThrowPlayer(human,body,p,v,f,state,lateral,edge);
                return;
            }
            float lift=Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(13f,19f,speed));
            float vertical=0f;
            if(lift>0f && edge>0f && f.Seconds>=state.ReleasedUntil){
                if(f.Seconds-state.LastLift>3d)state.BaseY=p.y;
                state.LastLift=f.Seconds;
                float gained=p.y-state.BaseY;
                // Sustained entrainment, then momentum and Titan gravity. No
                // snapping to height and no hovering at a fixed flight ceiling.
                if(gained>=205f || p.y>=435f)state.ReleasedUntil=f.Seconds+65;
                else {
                    float up=(19f+1.4f*Mathf.Sin((float)f.StormAge*.81f))*lift;
                    vertical=Mathf.Clamp((up-v.y)*1.14f,-3f,10.5f)*drag*lift;
                }
            }
            if(f.Seconds<state.ReleasedUntil){
                // Air spills outward at the cloud base. Limit the fall whilst
                // the body is still in the circulating column.
                lateral+=new Vector3(flow.z,0,-flow.x)*2.5f*strength;
                if(v.y< -11f)vertical=Mathf.Min(3f,(-11f-v.y)*.48f)*strength;
            }
            if(edge<=0f)return;
            Vector3 a=(lateral+Vector3.up*vertical)*edge;
            Push(body,thing,a,ForceMode.Acceleration);
            if(thing is not Entity { IsRagdoll:true })
                body.AddTorque((Vector3.up*2.4f+flow-.7f*body.angularVelocity)*strength*edge,ForceMode.Acceleration);
        }catch(Exception error){Warn(error);}
    }
}
