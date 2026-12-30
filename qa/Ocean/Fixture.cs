using Assets.Scripts.Util;
using System.Reflection;
using Assets.Scripts;
using Assets.Scripts.Atmospherics;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Networking;
using TerrainSystem;
using UnityEngine;
namespace KrakenMare;
internal record struct Front(double Seconds,float SeaLevel);
internal static class Titan { public static bool IsWorld(string id)=>true; public static int Rise; public static Front front; public static bool Read(out Front f){f=front;return true;} }
internal class WorldManager { public static bool IsGamePaused; }
internal static partial class Sea {
 public static bool SurfaceConnected(float x,float z,float l)=>false; public static bool Open(Vector3 p)=>false;
 public static int Shafts;
 public static bool? OpenShaft(GridController c, Grid3 cell,Vector3 p,float level) { Shafts++;return cell.x==10; }
}
internal static class LiquidSolver {public static VolumeLitres RenderThreshold(Atmosphere cell)=>new(.01);} internal class VoxelTerrain {
 public static VoxelTerrain ReadOnlyOctree=new();
 public static VoxelTerrain Octree=new(); public object Root=new();
 public VoxelTerrain MasterTree=>ReadOnlyOctree;
 public object[] Octrees=[new()];
 public int MaxDepth=>10;
 public Vector3Int? Missing;
 public Node Leaf=new(){IsModified=true};
 public bool OutsideBounds(Vector3Int p)=>(uint)p.x>=1024 || (uint)p.y>=1024 || (uint)p.z>=1024;
 public NodeInfo Get(Vector3Int point,out Node node,out Vector3Int local){
    local=point;
    node=point==Missing ? null : Leaf;
    return node==null ? NodeInfo.Invalid : new NodeInfo(node.Density,node.NodeType,1);
 }
 public NodeInfo Get(PartnerNode partner,Vector3Int point,sbyte depth)=>new(Leaf.Density,Leaf.NodeType,depth);
 public static float DensityToFloat(byte value)=>value/256f;
 public static void ApplyVoxelWorldEffects(Vector3 p){}
}
internal class RoomController { public static RoomController World=>GridController.World.RoomController; public void RemoveRoomLookup(WorldGrid wg){} public HashSet<Grid3> rooms=[]; public object GetRoom(WorldGrid w)=>GetRoom(w.Value); public object GetRoom(Grid3 g)=>rooms.Contains(g)?this:null; }
internal class Cell { public static bool IsInCrewModule(WorldGrid grid,out object o){o=null;return false;} public bool IsOpenAir(Grid3 g,bool allowCrewModules)=>true;}
internal class GridController {
 public static GridController World=new(); public RoomController RoomController=new();
 public const int CARDINAL_NEIGHBOUR_COUNT=6;
 public static int Rings,Checks;
 public HashSet<Grid3> Open=[];
 public HashSet<Grid3> Dam=[];
 public bool CanContainAtmos(WorldGrid grid,bool allowCrewModules){Checks++;return Open.Contains(grid.Value);}
 public Cell GetCell(Grid3 g)=>null;
 public bool IsVoxelFaceOpen(Grid3 a,Grid3 b,Grid3 f,Span<Vector3> rays)=>!Dam.Contains(f);
 public static void PopulateGridNeighbours(Span<Grid3> buf,ref int count,Grid3 grid) {
    Rings++;
    buf[count++]=grid+Grid3.North;buf[count++]=grid+Grid3.East;buf[count++]=grid+Grid3.South;buf[count++]=grid+Grid3.West;
    buf[count++]=grid+Grid3.Up;buf[count++]=grid+Grid3.Down;
 }
}
internal class Atmosphere {
 public WorldGrid WorldGrid=>new WorldGrid(Grid); public Grid3 Grid; public VolumeLitres TotalVolumeLiquids=>GasMixture.VolumeLiquids; public LiquidRenderState LiquidRenderState; public AtmosphereHelper.AtmosphereMode Mode=AtmosphereHelper.AtmosphereMode.World;
 public bool BeingDestroyed,IsAwaitingEvent;
 public object Room;
 public GridController ParentGridController=GridController.World;
 public VolumeLitres Volume=new(8000);
 public double LiquidWorldVolumeScale=>GasMixture.InWorldLiquidVolumeMultiplier();
 public GasMixture GasMixture=GasMixtureHelper.Create();
 public void UpdateCache(){} public void ResetLiquidFlowFlags(){} public bool IsLive()=>true;
 public static VolumeLitres GetMinimumGasVolume(AtmosphereHelper.AtmosphereMode m)=>new(1);
 public double Litres=>GasMixture.VolumeLiquids.ToDouble()*LiquidWorldVolumeScale;
 public Atmosphere(){var n=new MoleQuantity(300);GasMixture.Add(new Mole(Chemistry.GasType.Nitrogen,n,IdealGas.Energy(new TemperatureKelvin(94),Mole.SpecificHeat(Chemistry.GasType.Nitrogen),n)));}
}
internal class AtmosphericsController {
 public static AtmosphericsController World=new(); public Dictionary<Grid3,Atmosphere> cells=[];
 public void DoAtmosphereMixJobs(){}
 public Atmosphere GetAtmosphereLocal(WorldGrid g,bool b)=>cells[g.Value];
 public Atmosphere CloneGlobalAtmosphere(WorldGrid g,bool allowCrewModules)=>cells[g.Value];
}
internal static class PlanetaryAtmosphereSimulation { public static bool IsInSpaceAtmosphere(Grid3 g)=>false; public static double displaced; public static void GiveToGlobal(GasMixture mix)=>displaced+=mix.GetTotalMolesGasses.ToDouble(); }
internal static class Debug { public static void LogWarning(string s)=>throw new Exception(s); }



