namespace KrakenMare;

internal readonly record struct Vector3Int(int x,int y,int z)
{
    public static Vector3Int operator+(Vector3Int a,Vector3Int b)=>new(a.x+b.x,a.y+b.y,a.z+b.z);
}
internal enum GameState { Running, Paused }
internal enum RoomChangeSource { VoxelAdd }
[Flags] internal enum VoxelNodeType { None=0,Macro=1,Dirt=2,Crust=4,Iron=8 }
internal class Collider {}
internal class GridController
{
    internal static GridController World=new();
    internal object RoomController=new();
}
internal class WorldSetting
{
    internal static WorldSetting Current=new();
    internal object StartConditionData=new();
}
internal static class Stopwatch
{
    internal const long Frequency=1000000;
    internal static long GetTimestamp()=>0; // No machine-dependent timeouts.
}
internal static class GameManager
{
    internal static bool RunSimulation=true,IsBatchMode;
    internal static GameState GameState;
}
internal static class WorldManager {internal static bool IsGamePaused;}
internal static class NetworkManager {internal static bool IsClient;}
internal static class Titan
{
    internal static Front Current;
    internal static bool Available=true;
    internal static bool Read(out Front f){f=Current;return Available;}
}
internal static class WindSoilClient {internal static void Reset(){}}
internal static class Debug {internal static void LogWarning(string s)=>throw new Exception(s);}
internal static class VoxelConstants {internal static Vector3Int OriginOffsetInt=>new(2048,0,2048);}
internal sealed class Node
{
    internal Node[] Children;
    internal Node Parent;
    internal int Depth=12;
    internal bool IsModified=true;
    internal byte Density;
    internal VoxelNodeType NodeType;
}
internal sealed class VoxelOctree
{
    internal int MaxDepth=12;
    internal Node Root=new();
    internal readonly Dictionary<Vector3Int,Node> Leaves=new();
    internal Node Get(Vector3Int key,out Node leaf,int depth)=>leaf=Leaves[key];
}
internal static class VoxelTerrain
{
    internal static VoxelOctree Octree=new(),ReadOnlyOctree=new();
    internal static readonly List<(Vector3Int Point,bool Dirty)> Writes=new();
    internal static Node GetNodeInfoWorldSpace(Vector3Int point)=>Octree.Leaves[point+VoxelConstants.OriginOffsetInt];
    internal static void SetDensityWorldSpace(Vector3Int p,float density,RoomChangeSource source,bool dirty,bool notify,VoxelNodeType material)
    {
        if(!notify || source!=RoomChangeSource.VoxelAdd)throw new Exception("Native write path changed");
        Writes.Add((p,dirty));
        var leaf=GetNodeInfoWorldSpace(p);
        leaf.Density=(byte)MathF.Round(density*255);
        leaf.NodeType=material;
    }
}
internal static class Vein
{
    internal static Vector3Int? Mineral;
    internal static object GetVeinAtPosition(Vector3Int p)=>p==Mineral?new object():null;
}

internal sealed partial class WindInfill
{
    // Replace only the expensive mine and shelter survey. Drive production
    // Tick and Advance with preselected samples and real weather timings.
    private static readonly Queue<Sample> surveyed=new();
    private IEnumerator<Step> Refill(int direction)
    {
        while(true){
            if(surveyed.Count==0 || credit<1d){yield return Step.Wait;continue;}
            if(AddMissingSoil(surveyed.Dequeue())){
                credit-=1d;
                yield return Step.Added;
            }else yield return Step.Scan;
        }
    }
}
