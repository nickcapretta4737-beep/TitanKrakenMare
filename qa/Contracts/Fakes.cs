namespace UnityEngine {
public struct Vector3(float a,float b,float c){public float x=a,y=b,z=c; public float sqrMagnitude=>x*x+y*y+z*z;}
public struct Vector2(float x,float y){public float sqrMagnitude=>x*x+y*y;}
public static class Debug { public static void LogWarning(string m)=>throw new Exception(m); }
}
namespace Assets.Scripts {
public static class WorldManager {public static int Seed=>7;}
public class OrbitalSimulation {public static OrbitalSimulation System=new(); public int DayLengthSeconds=1200;}
}
namespace Assets.Scripts.Networking {
public class RocketBinaryReader(Stream s):BinaryReader(s){
public UnityEngine.Vector3 ReadVector3()=>new(ReadSingle(),ReadSingle(),ReadSingle());
}
public class RocketBinaryWriter(Stream s):BinaryWriter(s){
public void WriteInt32(int i)=>Write(i);
public void WriteInt64(long i)=>Write(i);
public void WriteBoolean(bool b)=>Write(b);
public void WriteString(string text)=>Write(text);
public void WriteVector3(UnityEngine.Vector3 p){Write(p.x);Write(p.y);Write(p.z);}
}
}
namespace KrakenMare {
internal static class BlackwaterMission{
    internal enum Crew{Robot}
    internal static Crew Local;
    internal static Crew Needs=>Local;
    internal static string Status=>"Habitat check";
    internal const string Home="home", Computer="computer", Harvest="harvest";
    internal sealed class Objective {internal bool Triggered,Completed;}
    private static readonly Dictionary<string,Objective> objectives=new();
    internal static Objective Find(string id)=>objectives.GetValueOrDefault(id);
    internal static void Reset(){
        objectives[Home]=new();
        objectives[Computer]=new();
        objectives[Harvest]=new();
    }
}
internal sealed class Item(string id){
    public static implicit operator bool(Item item)=>item!=null;
    internal string PrefabName=id;
    internal bool IsCursor,IsBeingDestroyed;
    internal int GetQuantity=1;
}
internal static class OcclusionManager {
    internal sealed class Things:List<object> {internal IEnumerable<object> Active()=>this;}
    internal static readonly Things AllThings=new();
}
// Keep the actual Award routine and leave shares outstanding, as with an
// unequipped credit card. Tests can verify both the total and each share.
internal static partial class MissionLedger {
    private static readonly SortedDictionary<ulong,bool> crew=new();
    internal static readonly Dictionary<ulong,int> pending=new();
    internal static int Settlements;
    internal static void SetCrew(int size){
        crew.Clear();
        for(int i=1;i<=size;i++)crew.Add((ulong)i,true);
    }
    private static void Online(){}
    internal static int CountReady()=>crew.Count;
    internal static void Settle()=>Settlements++;
}
internal static class Titan {public static double SurfaceTime;}
internal static class WaterProduction {public static bool Low; public static bool BelowReserve()=>Low; public static void Tick(){} public static void Reset(){}}
}
