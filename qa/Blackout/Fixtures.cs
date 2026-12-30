using Assets.Scripts.GridSystem;
using Assets.Scripts.Inventory;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Entities;
using Assets.Scripts.Objects.Items;
using UnityEngine;

namespace UnityEngine
{
    public struct Vector3(float x,float y,float z)
    {
        public float x=x,y=y,z=z;
        public static Vector3 up=>new(0,1,0);
        public static Vector3 right=>new(1,0,0);
        public float sqrMagnitude=>x*x+y*y+z*z;
        public void Normalize(){}
        public static Vector3 operator +(Vector3 a,Vector3 b)=>new(a.x+b.x,a.y+b.y,a.z+b.z);
        public static Vector3 operator -(Vector3 a,Vector3 b)=>new(a.x-b.x,a.y-b.y,a.z-b.z);
        public static Vector3 operator *(Vector3 a,float f)=>new(a.x*f,a.y*f,a.z*f);
    }
    public struct Quaternion
    {
        public static Quaternion identity=>default;
        public static Quaternion Euler(float x,float y,float z)=>default;
        public static Vector3 operator *(Quaternion q,Vector3 v)=>v;
    }
    public enum QueryTriggerInteraction {Ignore}
    public static class Physics
    {
        public const int DefaultRaycastLayers=0;
        public static bool Blocked;
        public static bool SphereCast(Vector3 p,float r,Vector3 d,out int hit,float reach,int mask,QueryTriggerInteraction query){hit=0;return Blocked;}
    }
}
namespace Assets.Scripts
{
    public static class GameManager {public static bool RunSimulation=true;}
    public static class WorldManager {public static int Seed=16;public static bool HasGravityAtHeight(float y)=>true;}
    public static class OrbitalSimulation {public static object System=new();}
    public static class ITrackable {public static readonly List<Thing> Trackables=new();}
    public static class OnServer
    {
        public static int Hearts;
        public static T Create<T>(string name,Vector3 p,Quaternion q) where T:Item,new(){Hearts++;return new T{PrefabName=name};}
        public static void Destroy(Thing t)=>t.IsBeingDestroyed=true;
        public static void MoveToSlot(Item i,Slot h)=>h.Contents=i;
        public static void Interact(object target,int i){}
    }
}
namespace Assets.Scripts.GridSystem {public class GridController{public static GridController World=new();}}
namespace Assets.Scripts.Networking
{
    public static class NetworkManager {public static bool IsClient;}
    public class RocketBinaryWriter(Stream s):BinaryWriter(s)
    {
        public void WriteVector3(Vector3 p){Write(p.x);Write(p.y);Write(p.z);}
        public void WriteInt32(int i)=>Write(i);
        public void WriteInt64(long i)=>Write(i);
        public void WriteString(string v)=>Write(v);
        public void WriteBoolean(bool b)=>Write(b);
    }
    public class RocketBinaryReader(Stream s):BinaryReader(s)
    {
        public Vector3 ReadVector3()=>new(ReadSingle(),ReadSingle(),ReadSingle());
    }
}
namespace Assets.Scripts.Inventory
{
    public class Slot
    {
        public Item Contents;
        public bool IsLocked;
        public bool IsEmpty()=>Contents==null;
        public Item Get()=>Contents;
        public static bool AllowMove(Item i,Slot s)=>s.IsEmpty();
    }
}
namespace Assets.Scripts.Objects
{
    public class Thing
    {
        public static Dictionary<long,Thing> Registry=new();
        public static implicit operator bool(Thing t)=>t!=null;
        public static bool TryFind<T>(long id,out T d)where T:Thing{d=Registry.GetValueOrDefault(id) as T;return d!=null;}
        public Vector3 Position;
        public long ReferenceId=1;
        public bool IsCursor,IsBeingDestroyed,IsBeingDragged,IsBroken,Powered=true,OnOff=true;
        public string PrefabName="";
        public GridController GridController=GridController.World;
        public Slot ParentSlot;
    }
}
namespace Assets.Scripts.Objects.Items
{
    public class Item:Thing {}
    public class Stackable:Item {public int Quantity;public void SetQuantity(int amount)=>Quantity=amount;}
    public class Beacon:Item {public object InteractOnOff;}
}
namespace Assets.Scripts.Objects.Entities
{
    public enum EntityState {Alive,Down}
    public class Brain:Thing {public bool IsOnline=true;}
    public class Human:Thing
    {
        public static List<Human> AllHumans=new();
        public EntityState State;
        public bool IsSleeping,IsLocalPlayer;
        public Brain OrganBrain=new();
        public Slot LeftHandSlot=new(),RightHandSlot=new();
    }
}
namespace Assets.Scripts.Objects.Pipes
{
    public class Device:Thing
    {
        public class RegistryList:List<Device>
        {
            public int Scans;
            public List<Device> Active(){Scans++;return this;}
        }
        public static RegistryList AllDevices=new();
        public bool IsStructureCompleted=true;
    }
}
namespace TerrainSystem {public static class VoxelConstants {public const float Size=640;}}
namespace KrakenMare
{
    internal sealed partial class MissionState
    {
        public int Job,StoryJob,Scanned;
        public Vector3 Anchor;
        public ExpeditionState Expedition=new();
        public bool Scanning(long id)=>false;
    }
    internal class ExpeditionState{public bool CaseSolved;}
    internal static class MissionControl {public const int LastWatch=8; public static MissionState Host;}
    internal static class MissionBoard {public const string SurveyId="Survey";}
    internal static class MissionLedger {public static int Credits;public static int Award(int credits,int n){Credits+=credits;return 1;}}
    internal static class WeatherRelay {public static bool Live;public static bool Check(out string note){note="relay";return Live;}}
    internal static class FieldSurvey {public static bool Grounded(Beacon b,float sea)=>true;}
    internal static class AlienTerrain
    {
        public static bool Dry(Vector3 p,float sea)=>true;
        public static bool Ground(Vector3 p,float reach,float sea,out Vector3 hit,out bool support)
        {hit=new(p.x,0,p.z);support=false;return true;}
    }
    internal class Front{public float SeaLevel;}
    internal static class Titan {public static bool Read(out Front f){f=new();return true;}}
    internal static partial class Blackout
    {
        internal const string Sensor="Sensor",Silo="Silo",Heart="Heart";
    }
    internal class AlienHunter
    {
        public double AlertUntil;
        public AlienHunter(int kind,int id,Vector3 point,Vector3 facing,double now,int rank){}
    }
    internal static class AlienRules
    {
        internal const int FlyerSlot=12,Stalker=0;
        internal static int Rank(int slot)=>0;
        internal static double Interval(int seed,int w)=>50;
    }
    internal static partial class AlienDirector
    {
        internal static int activeWindow=5,lastWindow;
        internal static int Spawned;
        private static object world=Assets.Scripts.OrbitalSimulation.System;
        private const int Width=6;
        private static bool AssaultReserved;
        private static AlienHunter[] animals=new AlienHunter[12];
        private static Vector3[] sites=new Vector3[5],positions=new Vector3[12],directions=new Vector3[12];
        private static double previous,nextHunt,replication;
        private static void GatherListeners(float sea){}
        private static int LiveRoom()=>6;
        private static int WaveSites(MissionState s,float sea,int n)=>1;
        private static int NextSerial()=>++Spawned;
        private static void Warn(Exception e)=>throw e;
        internal static void Reset(){Array.Clear(animals);Spawned=0;}
    }
}
