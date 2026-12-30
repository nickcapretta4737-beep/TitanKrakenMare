using System;
using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Inventory;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Electrical;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.Objects.Pipes;
using Assets.Scripts.UI;
using Assets.Scripts.Util;
using TerrainSystem;
using UnityEngine;
using static KrakenMare.HelmetScannerRules;

namespace KrakenMare;

// Local-only helmet display. The native T-ray renderer traverses every
// network on the map. Use its instanced material with a bounded local set.
internal static partial class HelmetScanner
{
    private struct Hit
    {
        internal Structure Part;
        internal Vector3 Position;
        internal Layer Kind;
        internal Mesh Surface;
        internal Matrix4x4 Matrix;
    }
    private sealed class Buffer
    {
        internal readonly Hit[] Hits=new Hit[Capacity];
        internal readonly HashSet<long> Ids=new();
        internal int Count,Lines;
        internal void Clear(){
            Array.Clear(Hits,0,Count);
            Ids.Clear();
            Count=Lines=0;
        }
    }
    private static Buffer shown=new(),building=new();
    private static (int x,int y,int z)[] cells;
    private static int cursor;
    private static Vector3 origin;
    private static float next,helpUntil;
    private static CameraController oreCamera;
    private static Thing helmet;
    private static Lens mode;
    private static bool repair,visible,obstructed;
    private static bool Alive(Structure p)=>p && !p.IsCursor && !p.IsBeingDestroyed &&
        p.ReferenceId>0 && p.GridController==GridController.World;

    private static Layer Detect(Structure p)
    {
        Layer type=p switch {
            Cable or CableRuptured or CableFuse=>Layer.Wire,
            Pipe=>Layer.Pipe,
            Chute=>Layer.Chute,
            _=>Layer.Hidden
        };
        bool broken=p is CableRuptured || p is Pipe pipe && pipe.IsBurst!=0 || p.IsBroken ||
            p.PrefabName?.EndsWith("Burnt",StringComparison.Ordinal)==true ||
            p.DamageState is {MaxDamage:>0} d && d.Total>=d.MaxDamage;
        return Classify(mode,repair,type,broken,p.DamageState is {Total:>0});
    }

    private static void ClearScan()
    {
        shown.Clear();
        building.Clear();
        cursor=0;
        next=0;
    }
    private static void ReadNearby(Vector3 eye)
    {
        if(Time.unscaledTime<next)return;
        next=Time.unscaledTime+.032f;
        cells??=Sweep();
        if(cursor==0)origin=eye;
        int end=Math.Min(cursor+CellsPerSlice,cells.Length);
        for(;cursor<end && building.Count<Capacity;cursor++){
            var (x,y,z)=cells[cursor];
            var grid=new WorldGrid(origin+new Vector3(x,y,z));
            if(grid.OutOfBounds())continue;
            var cell=GridController.World.GetCell(grid);
            if(cell==null)continue;
            foreach(var p in cell.AllStructures){
                if(!Alive(p))continue;
                var pos=p.Position;
                if((pos-origin).sqrMagnitude>Radius*Radius)continue;
                Layer kind=Detect(p);
                if(kind==Layer.Hidden || kind<Layer.Damage && building.Lines>=Capacity-Repairs ||
                   !building.Ids.Add(p.ReferenceId))continue;
                if(kind<Layer.Damage)++building.Lines;
                ref var hit=ref building.Hits[building.Count++];
                hit=new Hit{Part=p,Position=pos,Kind=kind};
                var filter=p.Renderers is {Count:>0} ? p.Renderers[0]?.MeshFilter : null;
                if(filter){
                    var mesh=p is Pipe pipe && pipe.IsBurst!=0 && pipe.BurstMesh ? pipe.BurstMesh : filter.sharedMesh;
                    if(mesh && mesh.subMeshCount>0){
                        hit.Surface=mesh;
                        var matrix=p.GetBatchMatrix();
                        hit.Matrix=matrix.m33==0 ? filter.transform.localToWorldMatrix : matrix;
                    }
                }
                if(building.Count==Capacity)break;
            }
        }
        if(cursor<cells.Length && building.Count<Capacity)return;
        (shown,building)=(building,shown);
        building.Clear();
        rebuild=true;
        cursor=0;
    }

    // Only release an ore camera we enabled ourselves. Ordinary sensor
    // glasses control their own FX flag every frame and take precedence.
    private static void ReleaseOre()
    {
        var old=oreCamera;
        oreCamera=null;
        if(old && old.IsSensorLensesFxActive &&
           InventoryManager.ParentHuman?.GlassesSlot?.Get() is not SensorLenses)old.IsSensorLensesFxActive=false;
    }

    internal static void Reset()
    {
        visible=repair=obstructed=false;
        mode=Lens.Clear;
        helmet=null;
        material=null;
        meshIndex.Clear();
        lookedUp=false;
        helpUntil=0;
        ClearScan();
        ReleaseOre();
    }

    internal static void Tick(bool holding)
    {
        visible=false;
        var human=InventoryManager.ParentHuman;
        var worn=human && !human.IsDead && !human.IsBeingDestroyed ? human.HelmetSlot?.Get() : null;
        if(!worn || worn.PrefabName!=ExpeditionGear.Helmet || worn.IsBeingDestroyed || worn.IsBroken){
            if(!ReferenceEquals(helmet,null))Reset();
            return;
        }
        if(helmet!=worn){
            Reset();
            helmet=worn;
            helpUntil=Time.unscaledTime+10;
        }
        if(holding || !Application.isFocused || !InventoryManager.Instance || !InventoryManager.ShowUi ||
           !human.IsLocalPlayer || human.IsSleeping || human.IsUnresponsive || human.IsRagdoll ||
           !CameraController.Instance || CameraController.CinematicMode || CameraController.IsThirdPerson ||
           !CameraController.CurrentCamera || GridController.World==null || human.GridController!=GridController.World ||
           Cursor.visible || KeyManager.InputState!=KeyInputState.Game || !InventoryManager.EnablePlayerKeys ||
           InventoryManager.CurrentMode!=InventoryManager.Mode.Normal || InventoryManager.Instance.InGameMenuOpen ||
           ConsoleWindow.IsOpen || Stationpedia.IsOpen || InputWindowBase.IsInputWindow || AlienArms.Scoped){
            if(shown.Count>0 || cursor>0)ClearScan();
            if(oreCamera)ReleaseOre();
            return;
        }
        bool u=Input.GetKeyDown(KeyCode.U),y=Input.GetKeyDown(KeyCode.Y);
        if(u || y){
            if(u)mode=Next(mode);
            if(y)repair=!repair;
            helpUntil=Time.unscaledTime+6;
            ClearScan();
        }
        visible=true;
        obstructed=mode==Lens.Ore && human.GlassesSlot?.Get() is SensorLenses;
        if(oreCamera && (mode!=Lens.Ore || obstructed || oreCamera!=CameraController.Instance))ReleaseOre();
        if(mode==Lens.Ore && !obstructed){
            if(!CameraController.Instance.IsSensorLensesFxActive){
                oreCamera=CameraController.Instance;
                oreCamera.IsSensorLensesFxActive=true;
            }
            VoxelTerrain.Read?.RenderVisualisers();
        }
        // Consumed and cleared by OrbitalSimulation.Draw each frame.
        if(mode==Lens.Orbits)SPUCelestialScanner.ShowVisualization=true;
        if(!LocalScan(mode,repair))return;
        var camera=CameraController.CurrentCamera;
        ReadNearby(camera.transform.position);
        DrawParts(camera);
    }
}
