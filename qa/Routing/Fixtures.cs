using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Entities;
using UnityEngine;

namespace UnityEngine
{
    internal struct Vector3(float x,float y,float z)
    {
        internal float x=x,y=y,z=z;
        internal static Vector3 zero=>default;
        internal static Vector3 up=>new(0,1,0);
        internal static Vector3 forward=>new(0,0,1);
        internal static Vector3 right=>new(1,0,0);
        internal static Vector3 left=>-right;
        internal static Vector3 back=>-forward;
        internal float sqrMagnitude=>x*x+y*y+z*z;
        internal float magnitude=>MathF.Sqrt(sqrMagnitude);
        internal Vector3 normalized=>magnitude>1e-5f ? this/magnitude : zero;
        internal static Vector3 Lerp(Vector3 a,Vector3 b,float t)=>a+(b-a)*Mathf.Clamp01(t);
        internal static float Dot(Vector3 a,Vector3 b)=>a.x*b.x+a.y*b.y+a.z*b.z;
        internal static float Distance(Vector3 a,Vector3 b)=>(a-b).magnitude;
        internal static Vector3 ClampMagnitude(Vector3 a,float limit)=>a.magnitude>limit ? a.normalized*limit : a;
        internal static Vector3 MoveTowards(Vector3 a,Vector3 b,float distance)=>a+ClampMagnitude(b-a,distance);
        internal static Vector3 RotateTowards(Vector3 a,Vector3 b,float angle,float speed)
        {
            float theta=MathF.Atan2(a.z*b.x-a.x*b.z,Dot(a,b));
            return Quaternion.Euler(0,Math.Clamp(theta,-angle,angle)*180f/MathF.PI,0)*a;
        }
        public static Vector3 operator+(Vector3 a,Vector3 b)=>new(a.x+b.x,a.y+b.y,a.z+b.z);
        public static Vector3 operator-(Vector3 a,Vector3 b)=>a+-b;
        public static Vector3 operator-(Vector3 a)=>a*(-1);
        public static Vector3 operator*(Vector3 a,float f)=>new(a.x*f,a.y*f,a.z*f);
        public static Vector3 operator/(Vector3 a,float f)=>a*(1f/f);
        public override string ToString()=>$"({x:F2},{y:F2},{z:F2})";
    }
    internal readonly struct Quaternion(float angle)
    {
        private readonly float yaw=angle;
        internal static Quaternion Euler(float x,float y,float z)=>new(y*MathF.PI/180f);
        public static Vector3 operator*(Quaternion q,Vector3 a)
        {
            var (s,c)=MathF.SinCos(q.yaw);
            return new(a.x*c+a.z*s,a.y,a.z*c-a.x*s);
        }
    }
    internal static class Mathf
    {
        internal const float PI=MathF.PI;
        internal static float Sin(float a)=>MathF.Sin(a);
        internal static float Cos(float a)=>MathF.Cos(a);
        internal static float Sign(float a)=>a<0 ? -1 : 1;
        internal static float Min(float a,float b)=>Math.Min(a,b);
        internal static float Max(float a,float b)=>Math.Max(a,b);
        internal static int Min(int a,int b)=>Math.Min(a,b);
        internal static int Max(int a,int b)=>Math.Max(a,b);
        internal static float Abs(float a)=>Math.Abs(a);
        internal static int CeilToInt(float a)=>(int)MathF.Ceiling(a);
        internal static int RoundToInt(float a)=>(int)MathF.Round(a);
        internal static int FloorToInt(float a)=>(int)MathF.Floor(a);
        internal static float Lerp(float a,float b,float t)=>a+(b-a)*Clamp01(t);
        internal static float Clamp01(float t)=>Math.Clamp(t,0f,1f);
        internal static float Clamp(float a,float lo,float hi)=>Math.Clamp(a,lo,hi);
        internal static float MoveTowards(float x,float goal,float step)=>x+Math.Clamp(goal-x,-step,step);
        internal static float SmoothStep(float a,float b,float t)
        {
            t=Clamp01(t);
            return Lerp(a,b,t*t*(3f-2f*t));
        }
    }
    internal class Transform
    {
        internal Vector3 forward=Vector3.forward;
        public static implicit operator bool(Transform value)=>value!=null;
    }
    internal class Collider(Structure part)
    {
        internal Structure Part=part;
        internal readonly GameObject gameObject=new();
        internal Bounds bounds=>new(Part.CenterPosition);
        internal T GetComponentInParent<T>() where T:class=>Part as T;
        public static implicit operator bool(Collider c)=>c!=null;
    }
    internal enum QueryTriggerInteraction { Ignore }
    internal static class Physics
    {
        internal static Collider[] Spray=[];
        internal const int DefaultRaycastLayers=-5;
        internal static int OverlapSphereNonAlloc(Vector3 center,float radius,Collider[] hits,int mask,QueryTriggerInteraction triggers)
        {
            if(Spray.Length==0)return KrakenMare.AlienTerrain.Nearby(center,radius,hits);
            int count=0;
            foreach(var c in Spray)
                if(count<hits.Length && Vector3.Distance(center,c.Part.CenterPosition)<=radius)hits[count++]=c;
            return count;
        }
    }
}
namespace Assets.Scripts { internal enum Layers { Terrain=8 } }
namespace Assets.Scripts.Objects.Structures { internal class Floor():Structure("StructureFloor"); }
namespace Objects.Structures { internal class Frame():Structure("StructureFrame"); }
namespace Assets.Scripts.GridSystem
{
    internal readonly record struct WorldGrid(Vector3 Position);
    internal sealed class GridController
    {
        internal static readonly GridController World=new();
        internal readonly RoomController RoomController=new();
        internal Cell GetCell(WorldGrid p)=>null;
    }
    internal class Cell { internal Structure[] AllStructures=[]; }
    internal sealed class RoomController
    {
        internal bool GetRoom(WorldGrid p)=>false;
        internal static bool IsRoomValid(bool room)=>room;
    }
}
namespace Assets.Scripts.Objects
{
    internal enum ChangeDamageType { Increment }
    internal enum DamageUpdateType { Brute }
    internal sealed class DamageState
    {
        internal float MaxDamage=100f, Total;
        internal void Damage(ChangeDamageType change,float delta,DamageUpdateType type)=>Total+=delta;
    }
    internal class Thing
    {
        internal static Thing Find(Collider c)=>c.Part;
    }
    internal class Structure(string name) : Thing
    {
        private static long ids;
        internal readonly long ReferenceId=++ids;
        internal Vector3 CenterPosition;
        internal bool IsStructureCompleted=true;
        internal readonly string PrefabName=name;
        internal readonly DamageState DamageState=new();
        public static implicit operator bool(Structure value)=>value!=null;
    }
}
namespace Objects.Pipes
{
    internal sealed class AccessBridge():Structure("StructureAccessBridge");
}
namespace Assets.Scripts.Objects.Entities
{
    internal sealed class Human
    {
        internal long ReferenceId=1;
        internal Vector3 CenterPosition, Forward=Vector3.forward;
        internal Transform CharacterRotationY;
        internal bool IsDead, IsBeingDestroyed;
        internal bool HasAuthority=true, IsRagdoll, IsBeingDragged;
        internal int Wounds;
        internal object TargetLadder;
        internal float Invulnerability;
        public static implicit operator bool(Human value)=>value!=null;
    }
}
namespace KrakenMare
{
    internal static class Titan { internal const int Rise=0; internal static double SurfaceTime; }
    internal static class SitesPlan
    {
        internal readonly record struct Site(int X,int Deck,int Z);
        internal static readonly Site[] Locations=[default,new(7,25,71)];
    }
    internal static class SitesHeadquarters { internal static readonly SitesPlan.Site Legacy=new(-95,25,269); }
    internal static class BlackwaterMission { internal const string Address="X 7, Z 71"; }
    internal static partial class AlienDirector
    {
        private const int Count=AlienRules.SnapshotSlots;
        private const float DefendRange=35f;
        private static readonly AlienHunter[] animals=new AlienHunter[Count];
        private static readonly Vector3[] positions=new Vector3[Count], directions=new Vector3[Count];
        private static readonly List<Human> listeners=[new()];
        internal static Human Player=>listeners[0];
        internal static bool Answered, AtBase;
        internal static int Claws;
        internal static AlienHunter Start(Vector3 p,int rank,int kind)
        {
            Array.Clear(animals);
            ResetTracking();
            AssaultActive=true;
            packKills=0;
            Signal=null;
            Player.CenterPosition=new(0,3.9f,8);
            AtBase=true;
            Claws=0;
            ResetSiege();
            return Add(p,rank,kind);
        }
        internal static AlienHunter Add(Vector3 p,int rank,int kind)=>
            animals[rank]=new(kind,NextSerial(),p,Vector3.forward,0d,rank){Burrow=0};
        private static void ResetSiege()=>Answered=false;
        internal static bool SkyAnswered=>false;
        internal static void AnswerSky(AlienHunter h,Vector3 direction,double now){}
        private static bool BaseAt(Human player,double now)=>AtBase;
        private static Vector3? SignalNear(Vector3 p)=>Signal;
        internal static Human Closest(Vector3 p,float range)=>(p-Player.CenterPosition).magnitude<=range ? Player : null;
        internal static bool ObserverNearby(Vector3 p)=>true;
        internal static bool Available(Human player,float sea)=>player && !player.IsDead && !player.IsBeingDestroyed && player.CenterPosition.y>sea;
        internal static void Claw(Human player,int kind){ Claws++; player.Wounds++; }
        internal static void StartedHowl(){}
        internal static void Answer(AlienHunter h,Vector3 dir,float sea,double now,int retries)=>Answered=true;
    }
}
