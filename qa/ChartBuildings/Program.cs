using System.Diagnostics;
using System.Reflection;
using Assets.Scripts;
using Assets.Scripts.Objects;
using KrakenMare;
using UnityEngine;

static void Check(bool test,string text)
{
    if(!test)throw new Exception(text);
}
var pool=GridController.AllStructuresPool;
var register=typeof(ChartBuildings).GetMethod("Registered",BindingFlags.NonPublic|BindingFlags.Static).CreateDelegate<Action>();
var remove=typeof(ChartBuildings).GetMethod("Removed",BindingFlags.NonPublic|BindingFlags.Static).CreateDelegate<Action>();
void Tick(bool open=true,float dt=.3f)
{
    int before=pool.Reads;
    Time.unscaledTime+=dt;
    ChartBuildings.Tick(open);
    Check(pool.Reads-before<=256,"Object budget exceeded");
}
var marks=ChartBuildings.Marks;
foreach(var world in new[]{"KrakenMare","KrakenMareDeep"}){
    ChartBuildings.Reset();
    pool.Items.Clear();
    ChartSurvey.Clear();
    WorldManager.CurrentWorldId=world;
    GridController.World=new();
    pool.Items.AddRange([
        new(0,0),new(7.99f,1){IsBroken=true},new(-.00001f,0),new Objects.Electrical.LandingPadCenter(),new(16,0),
        new(5,5){IsCursor=true},new(4,4){ReferenceId=0},new(3,4){IsBeingDestroyed=true},
        new(4,4){GridController=new()},new(4,4,1560),new(4,4,900),new(float.NaN,0),
        new(0,0,-1),new(0,float.PositiveInfinity),null,new(-2048,-2048),
        new(-2048.001f,-2048),new(2048,2047),new(2047.99f,2047.99f),new(0,2048)
    ]);
    int scans=pool.Scans,revision=ChartBuildings.Revision;
    for(int i=0;i<100;i++){register();Tick(false);}
    Check(scans==pool.Scans,"Closed map scanned the grid");
    Tick();
    Check(marks.Count==0 && ChartBuildings.Revision==revision,"Unexplored structures leaked");
    ChartSurvey.Reveal(128,128);
    Tick();
    Check(marks.Count==2 && marks.Single(m=>m.X==4).Count==2 && marks.Single(m=>m.X==12).Count==1,
        "Clustering, live placement or ruins");
    Check(ChartBuildings.Revision==revision+1,"Newly visible data must invalidate");
    Check(marks.Single(m=>m.X==12).Label=="Trading pad","Native pad type");
    Check(ChartBuildings.At(8,0,out var pad) && pad.Label=="Trading pad" &&
        !ChartBuildings.At(-.00001f,0,out _),"Pointer crosses bin and fog boundaries");
    revision=ChartBuildings.Revision;
    ChartSurvey.Reveal(9,9);
    Tick();
    Check(ChartBuildings.Revision==revision,"Empty reveal invalidated");
    ChartSurvey.Reveal(127,128);ChartSurvey.Reveal(0,0);ChartSurvey.Reveal(255,255);
    Tick();
    Check(marks.Count==5 && marks.Any(m=>m.X==-4 && m.Z==4) &&
        marks.Any(m=>m.X==-2044 && m.Z==-2044 && m.Count==1) &&
        marks.Any(m=>m.X==2044 && m.Z==2044 && m.Count==1),"Map borders");
    Check(pool.Scans==scans+1,"Exploration re-enumerated the pool");
    Check(ChartBuildings.At(-.00001f,0,out var west) && west.X==-4 &&
        ChartBuildings.At(2047.99f,2047.99f,out _) && !ChartBuildings.At(2048,2047.99f,out _),
        "Pointer matches outermost revealed cells");
    revision=ChartBuildings.Revision;
    pool.Items.Reverse();register();Tick();
    Check(ChartBuildings.Revision==revision,"Order changed visible revision");
    remove();
    pool.Items[pool.Items.FindIndex(p=>p!=null && p.CenterPosition.x==8)]=new(3,3){PrefabName=Blackout.Silo};
    register();Tick();
    Check(marks.Count==4 && marks.Single(m=>m.X==4).Label=="Blackout silo","Same-count replacement");
    ChartSurvey.Clear();Tick();
    Check(marks.Count==0,"Reset exploration retained visible buildings");
    ChartSurvey.Reveal(128,128);
    pool.Items.Clear();
    for(int i=0;i<10000;i++)pool.Items.Add(new(i%16,i/16%16));
    register();Tick();
    Check(marks.Count==1,"Partial snapshot published");
    Tick(false);
    int reads=pool.Reads;
    for(int i=0;i<50;i++)Tick(false);
    Check(pool.Reads==reads,"Closed map kept iterating");
    Tick();
    pool.Items[1000]=null;remove();
    for(int i=0;i<90;i++)Tick(true,.009f);
    Check(marks.Sum(m=>m.Count)==9999,"Concurrent demolition");
    scans=pool.Scans;
    int calls=10000;
    long baseline=GC.GetAllocatedBytesForCurrentThread();
    long started=Stopwatch.GetTimestamp();
    for(int i=0;i<calls;i++)Tick(true,.001f);
    var elapsed=Stopwatch.GetElapsedTime(started);
    long bytes=GC.GetAllocatedBytesForCurrentThread()-baseline;
    Check(scans==pool.Scans,"Idle map rescanned");
    Check(bytes==0,"Unexpected steady allocations");
    Console.WriteLine($"PASS {world} footprint, visibility, bounds, rebuilds, 256 reads/tick, 10k idle ticks at {elapsed.TotalMilliseconds:F2} ms total and {bytes} managed bytes in fixture.");
    ChartBuildings.Reset();
    Check(marks.Count==0,"World change retained buildings");
}

namespace UnityEngine
{
    public struct Vector3(float x,float y,float z)
    {
        public float x=x,y=y,z=z;
    }
    public static class Time {public static float unscaledTime;}
    public static class Debug {public static void LogWarning(string s)=>throw new Exception(s);}
}
namespace Assets.Scripts
{
    public static class WorldManager
    {
        public static string CurrentWorldId="";
        public static bool HasGravityAtHeight(float y)=>y<800;
    }
    public class GridController
    {
        public static GridController World=new();
        public static Util.DensePool<Structure> AllStructuresPool=new();
        public void Register(){}
        public void Deregister(){}
    }
}
namespace Assets.Scripts.Objects
{
    public class Structure(float x,float z,float y=25)
    {
        public Vector3 CenterPosition=new(x,y,z);
        public bool IsBeingDestroyed,IsCursor,IsBroken;
        public long ReferenceId=1;
        public string PrefabName="StructureFrame";
        public GridController GridController=GridController.World;
        public static implicit operator bool(Structure s)=>s!=null;
    }
}
namespace Assets.Scripts.Util
{
    public class DensePool<T>
    {
        public List<T> Items=new();
        public int ActiveCount=>Items.Count;
        public int Reads,Scans;
        public readonly struct Ref(int index)
        {
            public T GetFrom(DensePool<T> pool){pool.Reads++;return pool.Items[index];}
        }
        public void Populate(Span<Ref> buf,ref int count)
        {
            Scans++;
            for(int i=0;i<ActiveCount;i++)buf[count++]=new(i);
        }
    }
}
namespace Objects.Electrical
{
    public class LandingPadCenter():Structure(8,3){}
}
namespace HarmonyLib
{
    public class HarmonyPatch:Attribute
    {
        public HarmonyPatch(){}
        public HarmonyPatch(Type type,string name){}
    }
    public class HarmonyPostfix:Attribute {}
}
namespace KrakenMare
{
    internal static class Titan {internal static bool IsWorld(string s)=>s is "KrakenMare" or "KrakenMareDeep";}
    internal static class Blackout {internal const string Silo="Blackout",Sensor="Sensor";}
    internal static class SentryKit {internal const string GuardName="Guard",StructureName="Arc";}
    internal static class ChartSurvey
    {
        private static readonly HashSet<(int,int)> cells=new();
        public static int Revision;
        public static void Reveal(int x,int z){cells.Add((x,z));Revision++;}
        public static void Clear(){cells.Clear();Revision++;}
        public static bool Revealed(int x,int z)=>cells.Contains((x,z));
    }
}
