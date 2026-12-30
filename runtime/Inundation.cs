using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;
using Assets.Scripts;
using Assets.Scripts.Atmospherics;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Networking;
using Assets.Scripts.Util;
using HarmonyLib;
using TerrainSystem;
using UnityEngine;

namespace KrakenMare;

// Breaches are local changes. Seed them from actual terrain/room events,
// then propagate along open submerged faces on the atmosphere worker.
// A disconnected shaft is never a source, even at the very bottom of the map.
[HarmonyPatch]
internal sealed class Inundation
{
    private static volatile Inundation current;
    private readonly GridController world;
    private readonly int noticeCeiling;
    private readonly ConcurrentDictionary<Grid3,byte> notices=new();
    private int queued;
    private readonly HashSet<Grid3> candidates=new();
    private readonly HashSet<Grid3> wet=new();
    private readonly List<Grid3> wave=new();
    private readonly HashSet<Grid3> roots=new();
    // Only cells removed from a real room may hold a physical sea flood.
    // Shorelines and dug channels use the connected ocean surface, even
    // when the tide carries it beyond the original basin mask.
    private readonly HashSet<Grid3> opened=new();
    private readonly List<Grid3> physical=new();
    private readonly Dictionary<Grid3,double> arrival=new();
    private readonly Dictionary<Grid3,double> retry=new();
    private readonly List<Grid3> expired=new();
    private readonly HashSet<Grid3> reached=new();
    private enum Supply : byte { Blocked, Channel, Shaft }
    private readonly Dictionary<Grid3,Supply> supply=new();
    private bool missingTerrain;
    // Publish both sets together. A connected breach has a real rising
    // liquid surface, unlike the virtual reservoir underneath a pier.
    private sealed class FloodView
    {
        internal readonly HashSet<Grid3> Reached,Physical;
        internal FloodView(HashSet<Grid3> reached,List<Grid3> physical)
        {
            Reached=new(reached);
            Physical=new(physical);
        }
        internal bool Contains(Grid3 grid)=>Reached.Contains(grid);
    }
    private volatile FloodView visible=new(new(),new());
    private double recheck, lastStep;
    private float level;
    private int pump;
    private bool warned;
    private Inundation(GridController grid)
    {
        world=grid;
        // Front peaks at 20.90 m on the standard map. Include a 1 m
        // cell half-height and the full 2 m neighbour ring. Above 24 m
        // even the ring's lowest face is dry. Keep the deep map limit.
        noticeCeiling=Titan.Rise==0 ? 240 : 420;
    }

    internal static void Reset()=>current=null;
    internal static bool Wet(Grid3 grid)
    {
        var model=current;
        return model!=null && ReferenceEquals(model.world,GridController.World) && model.visible.Contains(grid);
    }
    internal static bool PhysicalFlood(Grid3 grid)
    {
        var model=current;
        if(model==null || !ReferenceEquals(model.world,GridController.World))return false;
        return model.visible.Physical.Contains(grid);
    }
    internal static void Notice(Grid3 grid) => Notice(grid,false);
    private static void Notice(Grid3 grid,bool breach)
    {
        var model=current;
        if(model==null||grid.y>model.noticeCeiling||grid.y<=0||(!breach && model.visible.Contains(grid)))return;
        // Admission is bounded without taking every dictionary lock for
        // Count on each room evaluation. Prefer explicit breaches.
        if(Volatile.Read(ref model.queued)>=(breach ? 4096 : 2048))return;
        if(model.notices.TryAdd(grid,breach?(byte)1:(byte)0))Interlocked.Increment(ref model.queued);
        else if(breach)model.notices.TryUpdate(grid,1,0);
    }

    [HarmonyPostfix,HarmonyPatch(typeof(VoxelTerrain),nameof(VoxelTerrain.ApplyVoxelWorldEffects))]
    private static void Earthworks(Vector3 __0)
    {
        if(__0.y>44 || !Titan.Read(out _))return;
        // Excavation and wind infill change connectivity. Only Unseal can
        // identify a former room, including one breached by digging.
        Notice(new WorldGrid(__0).Value);
    }

    [HarmonyPostfix,HarmonyPatch(typeof(Rooms.RoomEvaluator),nameof(Rooms.RoomEvaluator.CheckGrid),typeof(Grid3))]
    private static void SealChanged(Grid3 __0)
    {
        if(current is {} model && __0.y<=model.noticeCeiling && __0.y>0 && Titan.Read(out _))Notice(__0);
    }
    [HarmonyPrefix,HarmonyPatch(typeof(RoomController),nameof(RoomController.RemoveRoomLookup),typeof(WorldGrid))]
    private static void Unseal(RoomController __instance,WorldGrid __0)
    {
        if(current is {} model && __0.Value.y<=model.noticeCeiling && __instance==RoomController.World && Titan.Read(out _) &&
           __instance.GetRoom(__0)!=null)Notice(__0.Value,true);
    }

    // Reuse the game's two existing visits. Remove old deposits before the
    // liquid solver can spread them, then catch late device leaks before the
    // server decides whether to retain and replicate the cell.
    [HarmonyPostfix,HarmonyPatch(typeof(Atmosphere),nameof(Atmosphere.ResetLiquidFlowFlags))]
    private static void BeforeMix(Atmosphere __instance) => ClearFilm(__instance);

    [HarmonyPrefix,HarmonyPatch(typeof(Atmosphere),nameof(Atmosphere.IsLive))]
    private static void AfterDevices(Atmosphere __instance) => ClearFilm(__instance);

    private static void ClearFilm(Atmosphere cell)
    {
        if(cell.Mode!=AtmosphereHelper.AtmosphereMode.World ||
           (cell.GasMixture.LiquidMethane.Quantity<=MoleQuantity.Zero &&
            cell.GasMixture.LiquidHydrogen.Quantity<=MoleQuantity.Zero))return;
        if(!Titan.Read(out Front f) || !GameManager.RunSimulation || NetworkManager.IsClient ||
           GameManager.GameState!=GameState.Running || WorldManager.IsGamePaused || !AtmosphereHelper.CanWriteAccess ||
           cell.BeingDestroyed || cell.IsAwaitingEvent || cell.Room!=null)return;
        var world=GridController.World;
        if(world?.RoomController==null || cell.ParentGridController!=world ||
           PlanetaryAtmosphereSimulation.IsInSpaceAtmosphere(cell.Grid) ||
           Cell.IsInCrewModule(cell.WorldGrid,out _) || world.RoomController.GetRoom(cell.Grid)!=null)return;
        var grid=cell.Grid;
        var model=current;
        // A low altitude alone is never evidence of a flood. The old rule
        // protected every coastal cell intersecting the upper 2 m of tide.
        if(grid.y*.1f-1 < f.SeaLevel && model!=null && ReferenceEquals(world,model.world) &&
           (model.visible.Physical.Contains(grid) ||
            (model.notices.TryGetValue(grid,out byte cause) && cause==1)))return;
        // Exposed film dissipates into the outdoor reservoir. Boiling a
        // legacy puddle into one local cell could produce a pressure spike.
        cell.GasMixture.LiquidMethane.Clear();
        cell.GasMixture.LiquidHydrogen.Clear();
        cell.UpdateCache();
        if(cell.TotalVolumeLiquids<=LiquidSolver.RenderThreshold(cell))
            cell.LiquidRenderState=LiquidRenderState.None;
    }

    [HarmonyPostfix,HarmonyPatch(typeof(AtmosphericsController),nameof(AtmosphericsController.DoAtmosphereMixJobs))]
    private static void AfterMix(AtmosphericsController __instance)
    {
        if(!Titan.Read(out Front f)||__instance!=AtmosphericsController.World||GameManager.GameState!=GameState.Running||
           WorldManager.IsGamePaused || !AtmosphereHelper.CanWriteAccess || GridController.World?.RoomController==null ||
           VoxelTerrain.Octree?.Root==null || VoxelTerrain.ReadOnlyOctree==null)return;
        var model=current;
        if(model==null||!ReferenceEquals(model.world,GridController.World))
            current=model=new Inundation(GridController.World);
        try{model.Run(__instance,f);}
        catch(Exception e){if(!model.warned){model.warned=true;Debug.LogWarning("Kraken Mare channel update failed. "+e);}}
    }

    private bool? Eligible(Grid3 cell)
    {
        if(cell.y<=0 || cell.y*.1f-1>=level || world.RoomController.GetRoom(cell)!=null)return false;
        var w=new WorldGrid(cell);
        if(Cell.IsInCrewModule(w,out _) || !world.CanContainAtmos(w,allowCrewModules:false))return false;
        Vector3 p=cell.ToVector3();
        float centre=p.y;
        p.y=Mathf.Min(centre+.78f,level-.03f);
        var air=Sea.AirAt(p);
        if(air==false && centre<level)air=Sea.AirAt(new Vector3(p.x,centre,p.z));
        if(air==false && centre-.70f<level)air=Sea.AirAt(new Vector3(p.x,centre-.70f,p.z));
        return air;
    }

    private bool Passage(Grid3 a,Grid3 b,Span<Vector3> samples)
    {
        Grid3 face=a.Middle(b);
        return world.GetCell(a)?.IsOpenAir(face,allowCrewModules:false)!=false &&
            world.GetCell(b)?.IsOpenAir(face,allowCrewModules:false)!=false &&
            world.IsVoxelFaceOpen(a,b,face,samples);
    }

    private void Run(AtmosphericsController air,Front f)
    {
        double now=f.Seconds;
        if(now==lastStep)return;
        lastStep=now;
        // IsEmpty may acquire every dictionary lock to confirm an idle queue.
        bool dirty=Volatile.Read(ref queued)>0;
        if(dirty || (now>=recheck && (candidates.Count>0||retry.Count>0))){
            level=f.SeaLevel;
            // The initial ring catches the adjacent sides of a freshly cut
            // voxel. Subsequent rings advance only from a proven ocean path.
            Span<Grid3> around=stackalloc Grid3[GridController.CARDINAL_NEIGHBOUR_COUNT];
            int batch=0;
            if(dirty)foreach(var entry in notices){
                var point=entry.Key;
                if(!notices.TryRemove(point,out byte cause)) continue;
                Interlocked.Decrement(ref queued);
                if(cause==1)opened.Add(point);
                if(retry.Count<2048)retry[point]=now+5;
                candidates.Add(point);
                if(++batch>=96)break;
            }
            expired.Clear();
            foreach(var entry in retry){
                var point=entry.Key;
                if(entry.Value<now){expired.Add(point);continue;}
                candidates.Add(point);
                int n=0; GridController.PopulateGridNeighbours(around,ref n,point);
                for(int i=0;i<n;i++)candidates.Add(around[i]);
            }
            // One last evaluation retires dry room markers even if the
            // previous pass already dropped the grid from the wet frontier.
            foreach(var point in expired){retry.Remove(point);candidates.Add(point);}
            Rebuild(now);
            recheck=now+.65;
        }
        if(physical.Count==0 || !GameManager.RunSimulation || NetworkManager.IsClient)return;
        // Only the authoritative solver creates physical liquid. Keep the
        // released atmosphere and return it to the planetary reservoir.
        var displaced=GasMixtureHelper.Create();
        int steps=Math.Min(72,physical.Count);
        try{
            for(int i=0;i<steps;i++){
                if(pump>=physical.Count)pump=0;
                var node=physical[pump++];
                if(Eligible(node)==true)Pour(air,node,ref displaced);
            }
        }finally{
            if(displaced.GetTotalMolesGasses>MoleQuantity.Zero)PlanetaryAtmosphereSimulation.GiveToGlobal(displaced);
        }
    }

    // The same cell can be tested from six neighbours as well as from
    // the candidate list. Reuse its terrain and vertical shaft probes for
    // this solver pass only. Each individual face still needs a passage test.
    private Supply Probe(Grid3 grid)
    {
        if(supply.TryGetValue(grid,out var known))return known;
        var eligible=Eligible(grid);
        var result=Supply.Blocked;
        if(eligible==true){
            var shaft=Sea.OpenShaft(world,grid,grid.ToVector3(),level);
            if(shaft.HasValue)result=shaft.Value ? Supply.Shaft : Supply.Channel;
            else missingTerrain=true;
        }else if(!eligible.HasValue)missingTerrain=true;
        supply.Add(grid,result);
        return result;
    }

    private void Rebuild(double now)
    {
        // A topology change invalidates *all* previous supply paths. Leave
        // the native liquid behind a new dam, and stop replenishing it.
        missingTerrain=false;
        supply.Clear();wave.Clear();wet.Clear();roots.Clear();physical.Clear();
        Span<Grid3> neighbors=stackalloc Grid3[GridController.CARDINAL_NEIGHBOUR_COUNT];
        Span<Vector3> rays=stackalloc Vector3[4];
        foreach(var g in candidates){
            var source=Probe(g);
            if(source==Supply.Blocked)continue;
            if(source==Supply.Shaft){
                if(opened.Contains(g))roots.Add(g);
                continue;
            }
            int n=0; GridController.PopulateGridNeighbours(neighbors,ref n,g);
            for(int i=0;i<n;i++){
                Grid3 side=neighbors[i];
                if(Probe(side)!=Supply.Shaft || !Passage(g,side,rays))continue;
                roots.Add(g);
                break;
            }
        }
        foreach(var root in roots){
            if(wave.Count>=4096)break;
            wet.Add(root);wave.Add(root);
            if(!arrival.ContainsKey(root))arrival[root]=now;
        }
        reached.Clear();
        for(int q=0;q<wave.Count && q<4096;q++){
            var from=wave[q];
            if(arrival[from]>now)continue;
            reached.Add(from);
            if(opened.Contains(from))physical.Add(from);
            int n=0; GridController.PopulateGridNeighbours(neighbors,ref n,from);
            for(int j=0;j<n && wave.Count<4096;j++){
                var to=neighbors[j];
                if(wet.Contains(to)|| Probe(to)!=Supply.Channel ||
                   !Passage(from,to,rays))continue;
                wet.Add(to); wave.Add(to);
                if(!arrival.ContainsKey(to))arrival[to]=now+(to.y<from.y?.24:.56);
            }
        }
        // A long breached room can take more than the five-second terrain
        // retry window to fill. Keep contiguous former-room markers ahead of
        // the moving front, within the same 4096-cell limit. These are only
        // candidates. The next real step still checks walls, terrain and
        // travel time before a cell can enter the published flood view.
        if(wave.Count>reached.Count && opened.Count>physical.Count){
            for(int q=0;q<wave.Count && wave.Count<4096;q++){
                var from=wave[q];
                if(reached.Contains(from))continue;
                int n=0; GridController.PopulateGridNeighbours(neighbors,ref n,from);
                for(int j=0;j<n && wave.Count<4096;j++){
                    var to=neighbors[j];
                    if(!opened.Contains(to) || !wet.Add(to))continue;
                    arrival.Remove(to);
                    wave.Add(to);
                }
            }
        }
        foreach(var old in candidates)if(!wet.Contains(old)){
            arrival.Remove(old);
            // A temporary gap can cut off an entire previously supplied room.
            // Retain its markers for the usual bounded retry window.
            if(missingTerrain && visible.Contains(old) && retry.Count<2048)retry[old]=now+5;
            if(!retry.ContainsKey(old))opened.Remove(old);
        }
        candidates.Clear();
        foreach(var node in wave)candidates.Add(node);
        // Readers on the main thread always see an immutable snapshot.
        if(!visible.Reached.SetEquals(reached) || !visible.Physical.SetEquals(physical))
            visible=new FloodView(reached,physical);
    }

    private static bool Saturated(Atmosphere cell)=> cell!=null &&
       (cell.Mode!=AtmosphereHelper.AtmosphereMode.World || cell.BeingDestroyed || cell.IsAwaitingEvent);
    private void Pour(AtmosphericsController owner, Grid3 grid,ref GasMixture displaced)
    {
        var wg=new WorldGrid(grid);
        var cell=owner.GetAtmosphereLocal(wg,false);
        if(cell==null){
            if(AtmosphereHelper.GetWorldVolume(grid.ToVector3()).ToDouble()<4)return;
            cell=owner.CloneGlobalAtmosphere(wg,allowCrewModules:false);
        }
        if(cell==null || Saturated(cell) || cell.Room!=null || cell.ParentGridController!=world)return;
        double capacity=cell.Volume.ToDouble();
        double head=Math.Max(capacity*.035,Atmosphere.GetMinimumGasVolume(cell.Mode).ToDouble()+.05);
        double fraction=Math.Clamp((level-grid.y*.1+1)*.5,0,1);
        double limit=Math.Min(capacity-head,capacity*fraction);
        var mix=cell.GasMixture;
        double before=mix.VolumeLiquids.ToDouble()*cell.LiquidWorldVolumeScale;
        if(!(limit>before+.005))return;
        // Handle mixed existing liquids by measuring the actual world volume
        // after addition. No global reservoir can replace a player's contents.
        double target=Math.Min(limit,before+capacity*.085);
        double scale=MoleHelper.GetInWorldVolumeMultiplier(Chemistry.GasType.LiquidMethane);
        if(!(scale>0))return;
        double dose=(target-before)/scale;
        for(int i=0;i<5;i++){
            var trial=mix;
            trial.Add(Liquid.Sample(dose));
            double after=trial.VolumeLiquids.ToDouble()*trial.InWorldLiquidVolumeMultiplier();
            if(!(after>before) || !double.IsFinite(after))return;
            if(after>limit+.0001){dose*=.985*(limit-before)/(after-before);continue;}
            double ratio=Math.Clamp((capacity-after)/(capacity-before),0,1);
            var exhaust=trial.Remove(trial.GetTotalMolesGasses*(1-ratio),AtmosphereHelper.MatterState.Gas);
            if(!trial.IsValid)return;
            cell.GasMixture=trial;
            cell.UpdateCache();
            displaced.Add(exhaust);
            return;
        }
    }
}
