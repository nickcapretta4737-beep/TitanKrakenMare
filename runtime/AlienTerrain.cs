using System;
using System.Reflection;
using System.Runtime.CompilerServices;
using Assets.Scripts;
using Assets.Scripts.Atmospherics;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Electrical;
using Assets.Scripts.Objects.Entities;
using Assets.Scripts.Objects.Pipes;
using Assets.Scripts.Objects.Structures;
using Objects.Rockets;
using Objects.Structures;
using TerrainSystem;
using UnityEngine;
using AccessBridge = Objects.Pipes.AccessBridge;

namespace KrakenMare;

// Small, bounded, main-thread queries. No navmesh bake, terrain writes,
// replicated physics props or scans of the whole station are required.
internal static partial class AlienTerrain
{
    private static readonly RaycastHit[] hits = new RaycastHit[48];
    private static readonly Collider[] space = new Collider[32];
    internal static bool Sound(Structure part) => part && !part.IsCursor && !part.IsBeingDestroyed &&
        part.GridController == GridController.World && !part.IsBroken && part.CurrentBuildStateIndex >= 0 &&
        part is not Door { IsOpen: true };

    // Plated frames can bear weight and seal a room before final cladding.
    private static bool Solid(Structure part) => Sound(part) &&
        (part.IsStructureCompleted || part.CurrentBuildState is {BlockAir:true});

    // A pipe, wire or handrail spanning a missing bay can still block a
    // hunter or take claw damage. It cannot substitute for a walking surface.
    internal static bool Footing(Structure part,Collider hit=null) => Solid(part) &&
        part is not (Cable or Pipe or Ladder) && part.PrefabName!="StructureRailing" &&
        (part is not AccessBridge bridge || bridge.IsStructureCompleted && Deck(bridge).Supports(bridge,hit));

    // The fixed landing, both doors and all three telescoping panels belong to
    // one Structure. Cache their identities, never the changing extension state.
    private sealed class BridgeDeck
    {
        private static readonly FieldInfo Platform=typeof(AccessBridge).GetField("platformAnimComponent",
            BindingFlags.Instance|BindingFlags.NonPublic);
        private readonly GenericAssignableAnimComponent actuator;
        private readonly Transform landing,first,second,third;

        internal BridgeDeck(AccessBridge bridge)
        {
            actuator=Platform?.GetValue(bridge) as GenericAssignableAnimComponent;
            landing=bridge.transform.Find("Rotation/BuildState02");
            if(!landing)return;
            first=landing.Find("Platform01");
            if(first)second=first.Find("Platform02");
            if(second)third=second.Find("Platform03");
        }

        internal bool Supports(AccessBridge bridge,Collider hit)
        {
            if(hit)
            {
                var surface=hit.transform;
                if(surface==landing)return true;
                if(surface!=first && surface!=second && surface!=third)return false;
            }
            // Open changes immediately. The platform takes longer than either
            // the door or the button pulse, and a logic write skips the pulse.
            return bridge.IsOpen && actuator && actuator.CurrentState==BinaryAnimState.On;
        }

        internal bool Ends(out Vector3 fixedEnd,out Vector3 movingEnd)
        {
            fixedEnd=movingEnd=default;
            if(!landing || !third)return false;
            // The outer platform is parented to both moving inner bays.
            // Its live position works with the bridge installed either way.
            fixedEnd=landing.position;
            movingEnd=third.position;
            return (movingEnd-fixedEnd).sqrMagnitude>5.9f*5.9f &&
                Mathf.Abs(movingEnd.y-fixedEnd.y)<.1f;
        }

        // The folded panels no longer have colliders over the gap. Test the
        // route against the three bays where they extend from the fixed end.
        internal bool Crosses(Vector3 from,Vector3 to)
        {
            if(!landing)return true;
            return CrossesSpan(landing.InverseTransformPoint(from),landing.InverseTransformPoint(to));
        }
    }

    // Clip the entire segment against the folded deck's local bounds. A
    // quarter-metre sample can miss a diagonal corner or the last toe hold.
    internal static bool CrossesSpan(Vector3 a,Vector3 b)
    {
        float entry=0f,exit=1f;
        bool Clip(float start,float delta,float low,float high)
        {
            if(delta==0f)return start>=low && start<=high;
            float t0=(low-start)/delta,t1=(high-start)/delta;
            entry=Mathf.Max(entry,Mathf.Min(t0,t1));
            exit=Mathf.Min(exit,Mathf.Max(t0,t1));
            return entry<=exit;
        }
        return Clip(a.z,b.z-a.z,.92f,7.08f) && Clip(a.x,b.x-a.x,-1.16f,1.16f) &&
            Clip(a.y,b.y-a.y,-2.1f,2.1f);
    }

    private static readonly ConditionalWeakTable<AccessBridge,BridgeDeck> decks=new();
    private static BridgeDeck Deck(AccessBridge bridge)=>decks.GetValue(bridge,static b=>new BridgeDeck(b));

    internal static bool Folded(Structure part,Vector3 from,Vector3 to) =>
        part is AccessBridge bridge && (!bridge || !Footing(bridge) && Deck(bridge).Crosses(from,to));

    internal static bool Vulnerable(Structure part) => Solid(part) &&
        part is not IRocketInternals { RocketNetwork: not null } && !part.Indestructable &&
        part.DamageState is { Indestructable:false, Defend:false, MaxDamage: > 0f } d &&
        float.IsFinite(d.MaxDamage) && d.Total < d.MaxDamage;

    private static Structure Part(Collider c) => (Thing.Find(c) ?? c.GetComponentInParent<Thing>()) as Structure;

    internal static bool Dry(Vector3 feet,float sea)
    {
        if (!float.IsFinite(feet.sqrMagnitude) || feet.y <= sea + .04f ||
            Mathf.Max(Mathf.Abs(feet.x),Mathf.Abs(feet.z)) >= VoxelConstants.Offset - 3) return false;
        var p = feet + Vector3.up * .08f;
        var cell = new WorldGrid(p);
        if (Cell.IsInCrewModule(cell,out _) || Inundation.Wet(cell.Value)) return false;
        return !AtmosphereHelper.IsSubmerged(p,AtmosphericsController.World?.GetAtmosphereLocal(cell,allowCrewModules:false),
            onlyWhenLiquidRendered:false);
    }

    // The first solid along the actual line of attack wins. A wall behind
    // an alien does not absorb a shot, and a closed window in front does.
    internal static bool Blocked(Vector3 from,Vector3 to,out Structure blocker,out Vector3 point,
        Human shooter=null,bool includePeople=false)
    {
        blocker=null;
        point=to;
        var delta=to-from;
        float range=delta.magnitude;
        if(range<.001f)return false;
        var dir=delta/range;
        float closest=range;
        int count=Physics.RaycastNonAlloc(from,dir,hits,range,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
        if(count==hits.Length){Array.Clear(hits,0,count);return true;}
        bool stopped=false;
        for(int i=0;i<count;i++){
            var hit=hits[i];
            if(!hit.collider || hit.distance>=closest)continue;
            Structure part=null;
            if(hit.collider.gameObject.layer!=(int)Layers.Terrain){
                var thing=Thing.Find(hit.collider) ?? hit.collider.GetComponentInParent<Thing>();
                if(thing is Structure structure && Sound(structure))part=structure;
                else if(!includePeople || thing is not Human other || other==shooter)continue;
            }
            stopped=true;
            closest=hit.distance;
            blocker=part;
            point=hit.point;
        }
        Array.Clear(hits,0,count);
        if(RockBefore(from,dir,closest,out var surface)){
            point=surface;
            blocker=null;
            return true;
        }
        return stopped;
    }

    // Dedicated hosts may have an octree without a terrain collider. Use
    // the same surface and tolerances for sight, movement and weapon hits.
    internal static bool RockBefore(Vector3 from,Vector3 dir,float closest,out Vector3 surface)
    {
        surface=default;
        if(VoxelTerrain.Instance && VoxelTerrain.Octree?.Root!=null &&
            VoxelTerrain.Instance.OctreeRaycast(from,dir,out Vector3? rock) && rock.HasValue){
            surface=rock.Value+VoxelConstants.TerrainMeshOffset;
            float along=Vector3.Dot(surface-from,dir);
            return along>.02f && along<closest-.03f;
        }
        return false;
    }

    internal static bool Ground(Vector3 origin,float reach,float sea,out Vector3 feet,out Structure support,
        bool deckOnly=false)
    {
        feet=default;
        support=null;
        if(origin.y<=sea || Mathf.Max(Mathf.Abs(origin.x),Mathf.Abs(origin.z))>=VoxelConstants.Offset-3f)return false;
        int count=Physics.RaycastNonAlloc(origin,Vector3.down,hits,reach,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
        if(count==hits.Length){Array.Clear(hits,0,count);return false;}
        float closest=reach, slope=0f;
        bool terrainHit=false;
        for(int i=0;i<count;i++){
            var hit=hits[i];
            if(!hit.collider || hit.distance>=closest)continue;
            Structure part=null;
            if(hit.collider.gameObject.layer==(int)Layers.Terrain)terrainHit=true;
            else {
                part=Part(hit.collider);
                if(!Footing(part,hit.collider))continue;
            }
            closest=hit.distance;
            slope=hit.normal.y;
            feet=hit.point;
            support=part;
        }
        Array.Clear(hits,0,count);
        if(deckOnly && !support)return false;
        if(!deckOnly && !terrainHit && VoxelTerrain.Instance && VoxelTerrain.Octree?.Root!=null &&
            VoxelTerrain.Instance.OctreeRaycast(origin,Vector3.down,out Vector3? hitRock) && hitRock.HasValue &&
            SurfaceHeight(hitRock.Value,out float y)){
            if(y<=origin.y && origin.y-y<closest){
                feet=new Vector3(origin.x,y,origin.z);
                support=null;
                slope=1f;
            }
        }
        return slope>.48f && Dry(feet,sea);
    }

    // OctreeRaycast returns the first voxel above 90% density, often below
    // the visible shoreline. Recover the 50% crossing used by the landers.
    private static bool SurfaceHeight(Vector3 hit,out float y)
    {
        y=0f;
        var v=Vector3Int.FloorToInt(hit);
        float lower=VoxelTerrain.GetDensityWorldSpace(v);
        for(int i=0;i<5 && v.y<VoxelConstants.Size-1 && lower>=.5f;i++){
            float upper=VoxelTerrain.GetDensityWorldSpace(v+Vector3Int.up);
            if(upper<.5f){
                y=v.y+VoxelConstants.TerrainMeshOffset.y+(lower-.5f)/(lower-upper);
                return true;
            }
            v+=Vector3Int.up;
            lower=upper;
        }
        return false;
    }

    internal static bool SpawnSite(Vector3 feet,int kind,Vector3 target,float sea,bool roaming)
    {
        if(!CanBurrow(feet,null) || !ClearBody(feet,kind,null))return false;
        var world=GridController.World;
        var head=new WorldGrid(feet+Vector3.up*AlienRules.Height(kind));
        if(world.GetCell(head)?.AllStructures.Count>0 || Cell.IsInCrewModule(head,out _) ||
           RoomController.IsRoomValid(world.RoomController.GetRoom(head)))return false;
        // A distant terrain hit can disagree with the ground immediately
        // underfoot. Require the same support check as the first AI step
        // before consuming a hunt on a site that would instantly despawn.
        if(!Ground(feet+Vector3.up*.45f,3.6f,sea,out var footing,out var support) ||
           support || Mathf.Abs(footing.y-feet.y)>.25f)return false;
        // A roaming animal can be seen on the far bank. It stays there
        // until it finds a walkable path, even if provoked by a shot.
        if(roaming)return true;

        // Prefer the player's bank over another island that happens to be
        // nearby. Probe the approach every ~4 m, following the relief. Stop
        // short of the target itself so a shelter need not have bare soil.
        var delta=target-feet;
        delta.y=0f;
        int steps=Mathf.CeilToInt(delta.magnitude/4f);
        float last=feet.y;
        for(int i=1;i<steps;i++){
            Vector3 p=feet+delta*((float)i/steps);
            p.y=last+4.5f;
            if(!Ground(p,9f,sea,out var step,out _))return false;
            last=step.y;
        }
        return true;
    }

    internal static bool ClearBody(Vector3 feet,int kind,Structure support)
    {
        if(RoomController.IsRoomValid(GridController.World.RoomController.GetRoom(feet+Vector3.up*.5f)))return false;
        float size=AlienRules.Size(kind);
        float radius=.32f*size;
        // Bare frames meet composite grating at a 13 cm lip.
        int count=Physics.OverlapCapsuleNonAlloc(feet+Vector3.up*(radius+.16f*size),
            feet+Vector3.up*(AlienRules.Height(kind)-radius),radius,space,Physics.DefaultRaycastLayers,
            QueryTriggerInteraction.Ignore);
        bool clear=count<space.Length;
        for(int i=0;i<count && clear;i++){
            var c=space[i];
            if(!c || c.gameObject.layer==(int)Layers.Terrain)continue;
            var part=Part(c);
            if(part!=support && Sound(part))clear=false;
            // The doors can still block the fixed landing even though the
            // hunter and the door share the same parent structure.
            else if(part==support && part is AccessBridge bridge && !Deck(bridge).Supports(bridge,c))clear=false;
        }
        Array.Clear(space,0,count);
        return clear;
    }

    internal static bool Step(Vector3 next,int kind,float sea,out Vector3 point,out Structure part)
    {
        if(Ground(next+Vector3.up*.56f,1.98f,sea,out point,out part))
            return ClearBody(point,kind,part);
        // On a headless host without the local terrain mesh, the octree
        // returns metre-spaced voxels even on gentle slopes.
        return Ground(next+Vector3.up*1.12f,.61f,sea,out point,out part) && !part &&
            point.y-next.y<=1.05f && ClearBody(point,kind,null);
    }

    // Check the actual line the feet follow. Keep ordinary land AI on its
    // existing short strides. A deck-to-deck step must stay on built surfaces
    // throughout, even when soil is visible through a hole below the deck.
    internal static bool Connected(Vector3 start,Structure source,Vector3 end,Structure dest,float sea)
    {
        if(Folded(source,start,end) || (source!=dest && Folded(dest,start,end)))return false;
        if(!source && !dest)return true;
        Vector3 run=end-start;
        if(Mathf.Abs(run.y)>.58f)return false;
        run.y=0f;
        float length=run.magnitude;
        if(length<.001f)return true;
        if(length>1.2f)return false;
        int steps=Mathf.CeilToInt(length/.16f);
        bool deckOnly=source && dest;
        Vector3 side=new Vector3(-run.z,0,run.x)*(.15f/length);
        Vector3 previous=start;
        Structure last=source;
        for(int i=1;i<=steps;i++){
            Vector3 p=end;
            Structure part=dest;
            if(i<steps){
                var sample=Vector3.Lerp(start,end,(float)i/steps);
                if(!Ground(sample+Vector3.up*.6f,1.2f,sea,out p,out part,deckOnly))return false;
            }
            if(Mathf.Abs(p.y-previous.y)>.58f)return false;
            // Reject corner-to-corner crossings between diagonally touching
            // panels. Only probe both sides when switching supports.
            if(part!=last && !WideEnough((p+previous)*.5f,side,sea,deckOnly))return false;
            previous=p;
            last=part;
        }
        return true;
    }

    private static bool WideEnough(Vector3 p,Vector3 side,float sea,bool deckOnly)
    {
        p.y+=.44f;
        return Ground(p-side,.88f,sea,out _,out _,deckOnly) &&
               Ground(p+side,.88f,sea,out _,out _,deckOnly);
    }

    // A climb has two supported runs meeting at a solid vertical face.
    // Recheck both while the hunter pulls up so removing a panel, damaging
    // the wall or flooding the approach invalidates the climb immediately.
    internal static bool ClimbPath(Vector3 start,Structure source,Vector3 edge,Structure face,
        Vector3 end,Structure dest,float sea)
    {
        if(!Footing(face) || !Footing(dest) || end.y-start.y<.52f)return false;
        Vector3 run=end-start;
        run.y=0f;
        Vector3 forward=run.normalized;
        Vector3 side=new Vector3(-forward.z,0,forward.x)*.15f;
        Vector3 toe=Vector3.MoveTowards(edge,start,.06f);
        Vector3 lip=edge+forward*.06f;
        lip.y=end.y;
        if(!Ground(start+Vector3.up*.24f,.48f,sea,out _,out var basePart,source) || basePart!=source ||
           !Ground(end+Vector3.up*.18f,.36f,sea,out _,out var topPart,true) || topPart!=dest ||
           !Ground(toe+Vector3.up*.38f,.76f,sea,out var low,out var foot,source) ||
           !Ground(lip+Vector3.up*.21f,.42f,sea,out var high,out var rim,true))return false;
        // Set the width probes back from the face for oblique approaches.
        return WideEnough(Vector3.MoveTowards(low,start,.15f),side,sea,source) &&
            WideEnough(Vector3.MoveTowards(high,end,.15f),side,sea,true) &&
            Connected(start,source,low,foot,sea) && Connected(high,rim,end,dest,sea);
    }

    internal static bool CanBurrow(Vector3 feet,Structure support)
    {
        if(support || !VoxelTerrain.Instance || VoxelTerrain.ReadOnlyOctree==null)return false;
        var cell=new WorldGrid(feet+Vector3.up*.5f);
        if(RoomController.IsRoomValid(GridController.World.RoomController.GetRoom(cell)) ||
           GridController.World.GetCell(cell)?.AllStructures.Count>0)return false;
        // The octree addresses a world position by flooring all three axes.
        var below=Vector3Int.FloorToInt(feet-Vector3.up);
        if(below.y<1)return false;
        return VoxelTerrain.GetDensityWorldSpace(below)>.5f && VoxelTerrain.GetDensityWorldSpace(below-Vector3Int.up)>.5f;
    }
}
