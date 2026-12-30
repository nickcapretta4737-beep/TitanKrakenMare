using System;
using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.Atmospherics;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Entities;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.Objects.Pipes;
using Assets.Scripts.Util;
using HarmonyLib;
using TerrainSystem;
using UnityEngine;

namespace KrakenMare;

// The native liquid grid handles the moving front inside breached ground.
// Keep the undisturbed ocean as a reservoir, never millions of active cells.
[HarmonyPatch]
internal static partial class Sea
{
    internal static double SeaPressure(double depth)
    {
        double p=PlanetaryAtmosphereSimulation.GlobalPressure.ToDouble();
        return Liquid.Head(depth,double.IsFinite(p) && p>0 ? p : 146.7);
    }
    internal static bool TryColumn(Vector3 p,out float depth,out double pressureKPa)
    {
        depth=0; pressureKPa=0;
        if(!Titan.Read(out Front f) || p.y>=f.SeaLevel || !Open(p))return false;
        depth=f.SeaLevel-p.y;
        pressureKPa=SeaPressure(depth);
        return true;
    }
    internal static bool Open(Vector3 p)
    {
        if(!Titan.Read(out Front f) || p.y>=f.SeaLevel || p.y<0 || VoxelTerrain.Octree?.Root==null ||
            VoxelTerrain.ReadOnlyOctree==null) return false;
        var grid=new WorldGrid(p);
        var world=GridController.World;
        if(world?.RoomController==null || world.RoomController.GetRoom(grid)!=null ||
           Cell.IsInCrewModule(grid,out _) || !world.CanContainAtmos(grid,allowCrewModules:false)) return false;
        var shaft=OpenShaft(world,grid.Value,p,f.SeaLevel);
        if(!shaft.HasValue)return false;
        if(shaft.Value || Inundation.Wet(grid.Value))return true;
        // Trace around overhangs, rig supports and habitat floors. Require a
        // submerged, physically connected path to a natural marine column.
        bool near=Lateral(world,grid.Value,f.SeaLevel);
        if(!near)return false;
        if(SeaBasin.Source(p.x,p.z))return true;
        Inundation.Notice(grid.Value);
        return false; // Wait for the actual fill front in a newly cut channel.
    }

    internal static bool SurfaceConnected(float x,float z,float level){
        if(SeaBasin.Source(x,z))return true;
        return Inundation.Wet(new WorldGrid(new Vector3(x,level-.02f,z)).Value);
    }

    internal static bool? OpenShaft(GridController world, Grid3 cell, Vector3 p,float level){
        if(!SeaBasin.Source(p.x,p.z))return false;
        var air=AirAt(new Vector3(p.x,level,p.z));
        return air==true ? ClearTo(world,cell,level) : air;
    }

    [ThreadStatic] private static HashSet<Grid3> seen;
    [ThreadStatic] private static List<Grid3> frontier;
    [ThreadStatic] private static Dictionary<Grid3,bool> origins;
    [ThreadStatic] private static int frame;
    [ThreadStatic] private static int budget;
    [ThreadStatic] private static WeakReference<GridController> owner;
    private static bool Lateral(GridController world,Grid3 start,float level)
    {
        int current=GameManager.FixedUpdateFrame;
        if(owner==null || !owner.TryGetTarget(out var previous) || !ReferenceEquals(previous,world) ||
           unchecked((uint)(current-frame))>=3){
            (owner??=new WeakReference<GridController>(world)).SetTarget(world);
            (origins??=new Dictionary<Grid3,bool>()).Clear();
            frame=current; budget=2048;
        }
        if(origins.TryGetValue(start,out bool found))return found;
        (seen??=new HashSet<Grid3>()).Clear();
        (frontier??=new List<Grid3>(128)).Clear();
        seen.Add(start);frontier.Add(start);
        Span<Vector3> probes=stackalloc Vector3[4];
        Span<Grid3> next=stackalloc Grid3[GridController.CARDINAL_NEIGHBOUR_COUNT];
        for(int i=0;i<frontier.Count && i<96 && budget>0;i++,budget--){
            Grid3 from=frontier[i];
            int count=0;
            GridController.PopulateGridNeighbours(next,ref count,from);
            for(int j=0;j<count;j++){
                Grid3 to=next[j];
                if(seen.Contains(to) || to.y<=0 || to.y*.1f-1f>=level ||
                    world.RoomController.GetRoom(to)!=null)continue;
                Grid3 face=from.Middle(to);
                Cell cell=world.GetCell(to);
                if(Cell.IsInCrewModule(cell,out _)||cell?.IsOpenAir(allowCrewModules:false)==false||
                    cell?.IsOpenAir(face,allowCrewModules:false)==false||
                    world.GetCell(from)?.IsOpenAir(face,allowCrewModules:false)==false||
                    !world.IsVoxelFaceOpen(from,to,face,probes))continue;
                var shaft=OpenShaft(world,to,to.ToVector3(),level);
                if(!shaft.HasValue)continue;
                if(shaft.Value||Inundation.Wet(to)){
                    Vector3 here=from.ToVector3();
                    if(!SeaBasin.Source(here.x,here.z))Inundation.Notice(from);
                    return origins[start]=true;
                }
                seen.Add(to);frontier.Add(to);
            }
        }
        if(origins.Count<4096)origins[start]=false;
        return false;
    }

    private static bool ClearTo(GridController world, Grid3 from, float height)
    {
        Span<Vector3> probes=stackalloc Vector3[4];
        for(;from.ToVector3().y+1f<height;from+=Grid3.Up){
            Grid3 to=from+Grid3.Up;
            if(world.RoomController.GetRoom(to)!=null)return false;
            Grid3 face=from.Middle(to);
            Cell cell=world.GetCell(to);
            if(Cell.IsInCrewModule(cell,out _)||cell?.IsOpenAir(allowCrewModules:false)==false ||
                cell?.IsOpenAir(face,allowCrewModules:false)==false ||
                world.GetCell(from)?.IsOpenAir(face,allowCrewModules:false)==false ||
                !world.IsVoxelFaceOpen(from,to,face,probes))return false;
        }
        return true;
    }

    private static bool CanRun => GameManager.RunSimulation && !WorldManager.IsGamePaused &&
        GameManager.GameState==GameState.Running && AtmosphereHelper.CanWriteAccess;
    [HarmonyPrefix,HarmonyPatch(typeof(FloorDrain),nameof(FloorDrain.OnAtmosphericTick))]
    private static bool Intake(FloorDrain __instance)
    {
        if(Drain.IsEmitter(__instance))return true;
        if(!Titan.Read(out Front f)||!CanRun || __instance.Position.y>=f.SeaLevel ||
           !__instance.HasOpenGrid || !Open(__instance.Position))return true;
        // One liquid-only check valve. The native gas equalisation would
        // otherwise connect a submerged pipe to the nitrogen above the lake.
        Liquid.Feed(__instance.PipeNetwork?.Atmosphere, .45, f.SeaLevel-__instance.Position.y,SeaPressure(0));
        return false;
    }
    [HarmonyPostfix,HarmonyPatch(typeof(FloorDrain),"DrainFlatNeighborsToPipe")]
    private static void CatchRain(FloorDrain __instance,Atmosphere __0, ref VolumeLitres __1)
    {
        if(!Titan.Read(out Front f) || (f.Rain<=.01f && f.Snow<=.01f && f.SnowCover<=.01f && f.Flood<=.001f) || !CanRun || __0==null || __0.Room!=null ||
           __1.ToDouble()<=0 || __0.ParentGridController!=GridController.World) return;
        Vector3 p=__instance.Position;
        if(p.y<f.SeaLevel||!WorldManager.HasGravityAtHeight(p.y)||GridController.World?.RoomController==null||
           Cell.IsInCrewModule(__instance.WorldGrid,out _) ||
           !ClearTo(GridController.World,__instance.WorldGrid.Value,p.y+32))return;
        double scale=MoleHelper.GetInWorldVolumeMultiplier(Chemistry.GasType.LiquidMethane);
        if(!(scale>0))return;
        // Snow crystals melt at ground temperature. An open inlet can catch
        // the shower, and then the waning runoff close to the ground.
        double runoff=f.Snow<.01f && VoxelTerrain.Instance &&
            VoxelTerrain.Instance.OctreeRaycast(p,Vector3.down,out Vector3? ground) &&
            ground.HasValue && Mathf.Abs(p.y-ground.Value.y)<2 ? .004*f.SnowCover : 0;
        double rainfall=(f.Kind==9 ? .11 : .043)*f.RainAt(p.x,p.z);
        double amount=Math.Min(rainfall+.015*f.Snow+runoff+FlashFlood.ExtraIntake(p,f),__1.ToDouble()/scale);
        if(!(amount>0))return;
        double moved=Liquid.Feed(__instance.PipeNetwork?.Atmosphere, amount, 0,SeaPressure(0));
        if(moved>0)__1=new VolumeLitres(Math.Max(0,__1.ToDouble()-moved*scale));
    }
    // Read the owning pilot's native commands, including manual flight with
    // stabilization off. Never set body velocity, jet output or fuel use.
    private static Vector3 PilotDragVelocity(Human pilot, Rigidbody body, Vector3 velocity)
    {
        var control=pilot.MovementController;
        if(pilot.State!=EntityState.Alive || pilot.IsRagdoll || !control || !control.enabled ||
           control.controllingBody!=body || control.ControlMode is not (MovementController.Mode.JetpackGravity or MovementController.Mode.Jetpack) ||
           !pilot.TryGetJetpack(out var pack) || !pack || !pack.JetPackActivate || !pack.AnyEmissions || pack.IsBroken ||
           !(pack.JetPackPower>0f && pack.OutputSetting>0f) || !pack.HasPropellent) return velocity;
        var facing=pilot.CharacterRotationY;
        return facing ? JetpackOcean.DragVelocity(velocity,facing.forward,facing.right,
            (Jetpack.Emission)pack.CurrentEmission,pack.GetHeightEfficiency()) : velocity;
    }

    [HarmonyPostfix,HarmonyPatch(typeof(DynamicThing),nameof(DynamicThing.PhysicsUpdate),new Type[]{})]
    private static void Drag(DynamicThing __instance)
    {
        if(!Titan.Read(out Front f) || __instance is not (Human or Item or DraggableThing) ||
           __instance is Lander or Human { IsDead:true } || __instance.ParentSlot!=null ||
           __instance.IsBeingDragged || __instance.IsForceKinematic || WorldManager.IsGamePaused ||
           __instance.IsBeingDestroyed || __instance.IsCursor || !__instance.HasAuthority ||
           __instance.GridController!=GridController.World)return;
        Rigidbody body=__instance.ActiveRigidbody;
        bool player=__instance is Human;
        // WakeLoose checks resting gear once per second. A grounded pilot
        // still needs the updraft test on every physics step.
        if(!body || body.isKinematic || (body.IsSleeping() && !(player && f.InCyclone)))return;
        var p=player ? __instance.CenterPosition : body.worldCenterOfMass;
        if(__instance is Human flyer)HunterSnare.Pull(flyer,body);
        if(f.InCyclone && p.y>=f.SeaLevel){
            CycloneWind.Apply(__instance, body, p, f);
            return;
        }
        if(player && body.IsSleeping())return;
        if(p.y<f.SeaLevel && Open(p)){
            // Partial displacement and viscous drag instead of snapping to
            // the surface. Terminal fall is ~0.22 m/s in the open sea.
            float depth=Mathf.Clamp01((f.SeaLevel-p.y)*(player ? 2f : 5f));
            var v=body.velocity;
            if(__instance is Human pilot)v=PilotDragVelocity(pilot,body,v);
            var a=new Vector3(-1.45f*v.x,SlowSink.Vertical(v.y,WorldManager.WorldGravity),-1.45f*v.z);
            body.AddForce(depth*Vector3.ClampMagnitude(a,18),ForceMode.Acceleration);
            if(!player)body.AddTorque(-1.4f*depth*body.angularVelocity,ForceMode.Acceleration);
        }else if(player && f.Wind>5 && p.y>=f.SeaLevel && WorldManager.HasGravityAtHeight(p.y) &&
            RoomController.World!=null && !RoomController.IsRoomValid(RoomController.World.GetRoom(p)) &&
            !Cell.IsInCrewModule(new WorldGrid(p),out _)){
            var wind=f.WindAt(p.x,p.z);
            Vector3 flow=new(wind.X,0,wind.Z);
            float target=(wind.Speed-5f)*.27f;
            float gust=Mathf.Clamp((target-Vector3.Dot(flow,body.velocity))*.60f,0,1.55f);
            float down=f.Downburst>0f && ClearTo(GridController.World,new WorldGrid(p).Value,p.y+24f) ?
                f.Downburst*2.4f : 0f;
            body.AddForce(flow*gust-Vector3.up*down,ForceMode.Acceleration);
        }
    }
}

