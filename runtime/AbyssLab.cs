using System;
using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Networking;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Entities;
using Assets.Scripts.Objects.Items;
using TerrainSystem;
using UnityEngine;
using Part=KrakenMare.SitesPlan.Part;

namespace KrakenMare;

internal static partial class Abyss
{
    internal const int X=200, Z=440;
    private const int Deck=12;
    private const string Archive="PELAGOS / Flight recorder";
    private static readonly (int x,int z)[] Berths={(X,Z),(232,Z),(168,Z),(X,472),(X,408)};
    private static bool attempted;

    internal static int LabX=>MissionControl.State?.Expedition is {LabPlaced:true} s ? s.LabX : X;
    internal static int LabZ=>MissionControl.State?.Expedition is {LabPlaced:true} s ? s.LabZ : Z;
    private static Vector3 ArchivePosition=>new(LabX+.5f,Deck+1,LabZ+3.5f);

    internal static bool AtLab(Human h)=>h && !h.IsDead && (attempted || MissionControl.State?.Expedition is {LabPlaced:true})
        && (h.CenterPosition-ArchivePosition).sqrMagnitude<36f && Sea.Open(h.CenterPosition);

    internal static bool HasEvidence(Human h)=>h && !h.IsDead && Carries(h,4);

    private static bool Carries(Thing owner,int depth)
    {
        if(owner.Slots==null)return false;
        foreach(var slot in owner.Slots){
            var item=slot.Get();
            if(!item || item.IsBeingDestroyed || item.IsCursor || item.ParentSlot!=slot)continue;
            if(item.PrefabName==Core || depth>0 && Carries(item,depth-1))return true;
        }
        return false;
    }

    // Both maps share the bottom of this basin. The five footprints were
    // sampled from the shipping octrees. Leave the south and west walls torn
    // open so the room solver cannot turn the dive into a dry sealed room.
    private static List<Part> Layout()
    {
        var parts=new List<Part>(32);
        for(int i=-2;i<=2;i+=2)
        for(int k=-2;k<=2;k+=2){
            if(i==-2 && k==-2)continue;
            if(i!=0 && k!=0 || i==0 && k==-2){
                parts.Add(new("StructureFrame",i,-5,k,"Gray",stage:0));
                parts.Add(new("StructureFrame",i,-3,k,"Gray",stage:0));
            }
            parts.Add(new("StructureFrame",i,-1,k,k<0?"Orange":"Blue",stage:k<0?1:2));
        }
        const string wall="StructureWallIron", glass="StructureReinforcedWallPaddedWindowThin";
        for(int i=-2;i<=2;i+=2){
            parts.Add(new(i==0?wall:glass,i,1,3,"White"));
            parts.Add(new(i==0?glass:wall,3,1,i,"Blue",90,stage:i<0?0:-1));
            parts.Add(new(wall,i,2,2,"White",pitch:90,stage:i<0?0:-1));
        }
        parts.Add(new(wall,2,2,0,"White",pitch:90));
        parts.Add(new(wall,-3,1,2,"Orange",270));
        parts.Add(new(wall,-3,1,0,"Orange",270,stage:0));
        parts.Add(new("StructureConsole",-2,1,2.5f,"Gray",180,"P3 / Acoustic array",stage:0));
        parts.Add(new("StructureFrame",2,3,2,"Yellow",stage:0));
        parts.Add(new(SitesPlan.Locker,-.5f,0,2.5f,"Orange",180,Archive));
        return parts;
    }

    // One operation on the authoritative simulation. Site movement only
    // happens during first placement in old worlds, never after salvage.
    private static void PlaceLab()
    {
        var s=MissionControl.Host?.Expedition;
        if(attempted || s==null || s.LabPlaced || NetworkManager.IsClient || !GameManager.RunSimulation ||
           GridController.World?.RoomController==null || VoxelTerrain.Octree?.Root==null ||
           VoxelTerrain.ReadOnlyOctree==null || GameManager.GameState!=GameState.Running)return;
        attempted=true;
        var blocked=new bool[Berths.Length];
        foreach(Thing thing in OcclusionManager.AllThings.Active()){
            if(!thing || thing.IsCursor || thing.IsBeingDestroyed || thing is DynamicThing {ParentSlot:not null})continue;
            var p=thing.CenterPosition;
            if(p.y<5 || p.y>19)continue;
            for(int i=0;i<Berths.Length;i++){
                var b=Berths[i];
                if(Mathf.Abs(p.x-b.x-1)>6 || Mathf.Abs(p.z-b.z-1)>6)continue;
                // A previous session may have saved the structure just before
                // the ledger. Preserve that locker even if it is now empty.
                if(thing.PrefabName==SitesPlan.Locker && thing.CustomName==Archive){
                    s.LabPlaced=true; s.LabX=b.x; s.LabZ=b.z;
                    MissionControl.Commit();
                    return;
                }
                blocked[i]=true;
            }
        }
        for(int i=0;i<Berths.Length;i++){
            if(blocked[i])continue;
            var b=Berths[i];
            var origin=new Vector3(b.x+1,Deck,b.z+1);
            if(!Vacant(origin))continue;
            Construct(origin);
            s.LabX=b.x; s.LabZ=b.z; s.LabPlaced=true;
            MissionControl.Commit();
            return;
        }
        Debug.LogWarning("Titan left occupied Pelagos anchorages untouched.");
    }

    private static bool Vacant(Vector3 origin)
    {
        var world=GridController.World;
        for(int x=-4;x<=4;x+=2)
        for(int z=-4;z<=4;z+=2)
        for(int y=-5;y<=5;y+=2){
            var p=origin+new Vector3(x,y,z);
            if(y>=-1 && VoxelTerrain.GetDensityWorldSpace(Vector3Int.RoundToInt(p))>=.5f)return false;
            var grid=new WorldGrid(p);
            if(world.GetCell(grid)?.AllStructures.Count is >0 || Cell.IsInCrewModule(grid,out _) ||
               RoomController.IsRoomValid(world.RoomController.GetRoom(grid)))return false;
        }
        return true;
    }

    private static void Construct(Vector3 origin)
    {
        var built=new List<Structure>(32);
        Item disk=null;
        try{
            var plan=Layout();
            var recorder=Prefab.Find<Item>(Core);
            if(!recorder)throw new InvalidOperationException("Missing Pelagos recorder.");
            foreach(var part in plan){
                var piece=Sites.PlacePart(part,Prefab.Find<Structure>(part.Id),origin,built);
                if(part.Id!=SitesPlan.Locker)continue;
                var slot=piece.GetNextFreeSlot(recorder)??throw new InvalidOperationException("No archive slot.");
                disk=OnServer.Create<Item>(recorder,slot);
                if(!disk || disk.ParentSlot!=slot || disk.ReferenceId<=0)
                    throw new InvalidOperationException("Unable to seat Pelagos recorder.");
            }
        }catch{
            if(disk && !disk.IsBeingDestroyed)OnServer.Destroy(disk);
            for(int i=built.Count-1;i>=0;i--){
                var p=built[i];
                if(!p || p.IsBeingDestroyed)continue;
                p.DestroyChildrenOnDead=true;
                OnServer.Destroy(p);
            }
            throw;
        }
    }

    // Surface seams form a ring outside the lab and its alternate berths.
    // Registration occurs in the usual worker before the native overlap pass.
    private static readonly (int x,int z,string ore)[] Seams={
        (148,397,"Cobalt"),(253,391,"Gold"),(263,466,"Silver"),
        (212,505,"Cobalt"),(150,482,"Gold"),(122,441,"Uranium")
    };

    internal static void Seed(Vector3Int origin)
    {
        if(origin.y!=0 || origin.x<96 || origin.x>256 || origin.z<384 || origin.z>480)return;
        foreach(var seam in Seams){
            if((seam.x&~31)!=origin.x || (seam.z&~31)!=origin.z)continue;
            var data=DataCollection.Get<VeinGenerationData>("KrakenAsteroid"+seam.ore);
            if(data==null)continue;
            var root=Crust(seam.x,seam.z);
            if(root.y<2 || AsteroidOres.HasRoot(root) || AsteroidOres.SavedNode(root))continue;
            var points=new List<Minable>(12);
            for(int dx=-2;dx<=2;dx++)
            for(int dz=-1;dz<=1;dz++){
                if(dx*dx+dz*dz>4)continue;
                var p=Crust(root.x+dx,root.z+dz);
                if(p.y<2 || AsteroidOres.SavedNode(p))continue;
                points.Add(new((byte)(127+dx),(byte)(127+p.y-root.y),(byte)(127+dz),0,true));
            }
            if(points.Count>0)Vein.Register(AsteroidOres.CreateVein(data,root,points.ToArray()));
        }
    }

    private static Vector3Int Crust(int x,int z)
    {
        var p=new Vector3Int(x,12,z);
        while(p.y>=2 && VoxelTerrain.GetReadonlyDensityWorldSpace(p)<128)p.y--;
        return p;
    }
}
