global using System;
global using System.Collections.Generic;
namespace Assets.Scripts.Atmospherics {}
namespace Assets.Scripts.GridSystem {}
namespace Assets.Scripts.Objects.Electrical {}
namespace Assets.Scripts.Objects.Structures {}
namespace Objects.Electrical {}
namespace Objects.Rockets {}
namespace Objects.Structures {}
namespace TerrainSystem {}
namespace Trading.Waypoints {}
namespace UnityEngine {}

record struct Vector3(float x, float y, float z)
{
    public static Vector3 one => new(1,1,1);
    public static Vector3 operator *(Vector3 a,float k) => new(a.x*k,a.y*k,a.z*k);
    public static Vector3 operator +(Vector3 a,Vector3 b) => new(a.x+b.x,a.y+b.y,a.z+b.z);
    public static Vector3 operator -(Vector3 a,Vector3 b) => a+b*(-1);
    public static float Dot(Vector3 a,Vector3 b) => a.x*b.x+a.y*b.y+a.z*b.z;
}
record struct Vector3Int(int x,int y,int z);
struct Quaternion
{
    public bool Turn;
    public static Vector3 operator *(Quaternion q, Vector3 v) => q.Turn ? new(-v.z,v.y,v.x) : v;
}
class Pose
{
    public Vector3 right=new(1,0,0),up=new(0,1,0),forward=new(0,0,1);
}
static class Mathf { public static float Abs(float n)=>MathF.Abs(n); }
record struct Grid3(int x,int y,int z)
{
    public static Grid3 East=new(20,0,0), Up=new(0,20,0), North=new(0,0,20);
    public Vector3 ToVector3() => new(x/10f,y/10f,z/10f);
}
record struct WorldGrid(Grid3 Value)
{
    static int Center(float p) => (int)MathF.Floor(p/2)*20+10;
    public WorldGrid(Vector3 p): this(new Grid3(Center(p.x), Center(p.y), Center(p.z))) {}
    public WorldGrid(int x,int y,int z): this(new Grid3(x,y,z)) {}
}
class GridController
{
    public static GridController World=new();
    public Dictionary<Grid3,Frame> Frames=new();
    public Dictionary<Grid3,Structure[]> Faces=new();
    public T Get<T>(WorldGrid grid) where T:Structure => Frames.GetValueOrDefault(grid.Value) as T;
    public Structure[] GetFaceStructures(Grid3 face) => Faces.GetValueOrDefault(face) ?? [];
    public Grid3 WorldToLocalGrid(Vector3 p,float size,float offset)
    {
        int Snap(float n) => (int)MathF.Round((MathF.Floor(n/size)*size+offset)*10);
        return new(Snap(p.x),Snap(p.y),Snap(p.z));
    }
}
class SmallGrid { public const float SmallGridSize=.5f,SmallGridOffset=.25f; }
class Bounds { public Grid3[] _gridsSmall; }
class Thing
{
    public long ReferenceId=1;
    public DamageState DamageState=new();
    public static implicit operator bool(Thing t) => t!=null;
}
class Structure:Thing
{
    public bool IsCursor,IsBeingDestroyed,CanAirPass,Indestructable,IsBroken;
    public Vector3 Position,CenterPosition,ThingTransformPosition;
    public Quaternion ThingTransformRotation;
    public int CurrentBuildStateIndex;
    public Pose ThingTransform=new();
    public string PrefabName;
}
class Cable:Structure
{
    public enum Type {normal,heavy,superHeavy}
    public Type CableType;
    public bool IsStraight,RupturedPrefab=true;
    public int StraightUnitLength;
    public object CableNetwork=new();
    public Bounds GridBounds;
}
class Frame:Structure {}
class LandingPadTaxiTile:Structure {}
class LandingPadTaxiThreshold:Structure {}
class LandingPadCenter:Structure {}
class Waypoint:Structure {}
class Door:Structure {public bool IsOpen;}
class LaunchMount:Structure {}
class Tree { public object Root=new(); }
static class VoxelTerrain
{
    public static Tree Octree=new(),ReadOnlyOctree=new();
    public static Dictionary<Vector3Int,float> Samples=new();
    public static float GetDensityWorldSpace(Vector3Int p)=>Samples.GetValueOrDefault(p);
}
class VoxelConstants { public const int Offset=2048, Size=4096; }
class WorldManager { public static bool HasGravityAtHeight(float h)=>h<1500; }
class Cell { public static bool Cabin; public static bool IsInCrewModule(WorldGrid g,out object ignored){ignored=null;return Cabin;} }
class PlanetaryAtmosphereSimulation {public static bool Space;public static bool IsInSpaceAtmosphere(WorldGrid g)=>Space;}
enum ChangeDamageType { Increment }
enum DamageUpdateType { Brute }
class DamageState
{
    public bool Indestructable;
    public float MaxDamage=100,Brute,Other;
    public float Total=>Brute+Other;
    public int Calls;
    public void Damage(ChangeDamageType mode,float value,DamageUpdateType channel)
    {
        if(!(value>0 && Total+value<MaxDamage)) throw new Exception("Attempted repair or breakage");
        Calls++;
        Brute+=value;
    }
}
static partial class Impact
{
    public static int step;
    public static Dictionary<long,(int Step,float Fraction)> wear=new();
}
