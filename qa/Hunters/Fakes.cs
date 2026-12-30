namespace UnityEngine {
    internal struct Vector3(float x,float y,float z){
        internal float x=x,y=y,z=z;
        internal static Vector3 up=>new(0,1,0);
        internal float sqrMagnitude=>x*x+y*y+z*z;
        internal float magnitude=>MathF.Sqrt(sqrMagnitude);
        internal Vector3 normalized=>this*(1/magnitude);
        internal static Vector3 Lerp(Vector3 a,Vector3 b,float t)=>a+(b-a)*t;
        internal static float Dot(Vector3 a,Vector3 b)=>a.x*b.x+a.y*b.y+a.z*b.z;
        internal static float SignedAngle(Vector3 a,Vector3 b,Vector3 normal)=>0;
        public static Vector3 operator+(Vector3 a,Vector3 b)=>new(a.x+b.x,a.y+b.y,a.z+b.z);
        public static Vector3 operator-(Vector3 a,Vector3 b)=>a+-b;
        public static Vector3 operator-(Vector3 a)=>a*(-1);
        public static Vector3 operator*(Vector3 a,float f)=>new(a.x*f,a.y*f,a.z*f);
    }
    internal struct Quaternion{
        internal static Quaternion identity=>default;
        internal static Quaternion AngleAxis(float degrees,Vector3 axis)=>default;
        internal static Quaternion Euler(float x,float y,float z)=>default;
        public static Vector3 operator*(Quaternion q,Vector3 a)=>a;
    }
    internal static class Mathf{
        internal static float Min(float x,float y)=>Math.Min(x,y);
        internal static float Max(float x,float y)=>Math.Max(x,y);
        internal static float Abs(float x)=>Math.Abs(x);
        internal static float Lerp(float a,float b,float t)=>a+(b-a)*t;
        internal static float Clamp01(float x)=>Math.Clamp(x,0,1);
        internal static float MoveTowards(float x,float goal,float step)=>x+Math.Clamp(goal-x,-step,step);
    }
}
namespace KrakenMare{
    using UnityEngine;
    internal class Structure {public static implicit operator bool(Structure a)=>a!=null;}
    internal class AccessBridge:Structure {}
    internal class Human {
        internal Slot LeftHandSlot,RightHandSlot;
        internal long ReferenceId=10;
        internal bool IsDead;
        public static implicit operator bool(Human h)=>h!=null;
    }
    internal static class WorldManager{internal static int Seed=2026;internal static string CurrentWorldId="surface";}
    internal static class BlackwaterMission{
        internal static int Reads;
        internal static bool Legacy;
        internal static string Address { get { Reads++;return Legacy?"X -95, Z 269":"X 7, Z 71"; } }
    }
    internal static partial class AlienDirector{
        private const int Count=AlienRules.SnapshotSlots;
        private static readonly AlienHunter[] animals=new AlienHunter[Count];
        private static readonly Vector3[] positions=new Vector3[Count],directions=new Vector3[Count];
        private static int serial;
        private static int NextSerial()=>++serial;
        private static bool answered;
        private static double replication;
        private static bool Closest(Vector3 site,float clearance)=>false;
    }
    internal sealed partial class AlienHunter(int kind,int serial,Vector3 feet,Vector3 facing,double start=0,int slot=0){
        internal int Kind=kind,Serial=serial,Health=100,Rank=slot,Wounds;
        internal byte CorpseState;
        internal int AcidId;
        internal bool Roaming;
        internal double Born=start,Died;
        internal Vector3 Feet=feet,Forward=facing,Blood,Normal;
        internal float Gait,Burrow,Speed,Attack,Death;
        internal double AlertUntil;
        private double blockedSince,swing;
        internal double hideUntil,hideAgain,lastSeen;
        internal bool Cover(double now,bool idle=false,bool watched=false,bool charging=false)=>
            TakeCover(now,.05f,idle,watched,charging,40f);
        private Vector3 climbFrom;
        private Structure ledge,support,climbFace,strikePart;
        private Human victim;
        private Vector3 Chest=>Feet+Vector3.up;
        private static Vector3 Flat(Vector3 a)=>new(a.x,0,a.z);
        private void Face(Vector3 d,float dt){}
        internal void Call(Human target,double now,bool siege=true)=>Perimeter(target,20,Forward,true,siege,0,now,.05f);
        internal bool Jump()=>TryLeap(new Vector3(0,0,10),40,0,false);
        internal bool Fly(double now)=>ContinueLeap(now,0);
    }
    internal static partial class AlienTerrain{
        internal static bool blocked;
        internal static float gap=6f;
        internal static bool Ground(Vector3 a,float range,float sea,out Vector3 hit,out Structure part){
            hit=new(a.x,0,a.z); part=null;
            return a.z<=0 || a.z>=gap;
        }
        internal static bool ClearBody(Vector3 a,int kind,Structure support)=>true;
        internal static bool CanBurrow(Vector3 feet,Structure support)=>!support;
        internal static bool SpawnSite(Vector3 site,int kind,Vector3 feet,float sea,bool roam)=>true;
        internal static bool RetractedBetween(Vector3 a,Vector3 b)=>blocked;
        internal static bool Blocked(Vector3 a,Vector3 b,out Structure wall,out Vector3 point){
            wall=null;point=b;return false;
        }
        internal static bool Step(Vector3 a,int kind,float sea,out Vector3 p,out Structure part){
            p=a;part=null;return false;
        }
        internal static bool Connected(Vector3 a,Structure first,Vector3 b,Structure last,float sea)=>true;
    }
}
