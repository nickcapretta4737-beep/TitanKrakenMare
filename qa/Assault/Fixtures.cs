global using UnityEngine;
global using Assets.Scripts;
global using Assets.Scripts.GridSystem;
global using Assets.Scripts.Objects;
global using Assets.Scripts.Objects.Entities;
global using Assets.Scripts.Objects.Items;

namespace UnityEngine
{
    internal readonly record struct Vector3(float x,float y,float z)
    {
        internal static Vector3 up=>new(0,1,0);
        internal static Vector3 forward=>new(0,0,1);
        internal float sqrMagnitude=>x*x+y*y+z*z;
        public static Vector3 operator+(Vector3 a,Vector3 b)=>new(a.x+b.x,a.y+b.y,a.z+b.z);
        public static Vector3 operator-(Vector3 a)=>new(-a.x,-a.y,-a.z);
        public static Vector3 operator-(Vector3 a,Vector3 b)=>a+-b;
        public static Vector3 operator*(Vector3 a,float scale)=>new(a.x*scale,a.y*scale,a.z*scale);
    }
    internal readonly record struct Quaternion(float theta)
    {
        internal static Quaternion Euler(float x,float y,float z)=>new(y*MathF.PI/180f);
        public static Vector3 operator*(Quaternion q,Vector3 p)
        {
            var (s,c)=MathF.SinCos(q.theta);
            return new(c*p.x+s*p.z,p.y,c*p.z-s*p.x);
        }
    }
    internal static class Mathf
    {
        internal static int FloorToInt(float a)=>(int)MathF.Floor(a);
        internal static float Abs(float a)=>MathF.Abs(a);
    }
}
namespace Assets.Scripts
{
    internal static class WorldManager { internal static int Seed=808; }
}
namespace Assets.Scripts.GridSystem
{
    internal readonly record struct WorldGrid(Vector3 Position);
    internal sealed class GridController
    {
        internal static GridController World=new();
        internal readonly RoomController RoomController=new();
        internal readonly Dictionary<WorldGrid,Cell> Cells=[];
        internal Cell GetCell(WorldGrid g)=>Cells.GetValueOrDefault(g);
    }
    internal sealed class Cell(params Structure[] parts) { internal readonly Structure[] AllStructures=parts; }
    internal sealed class RoomController
    {
        internal bool Sealed=true;
        internal bool GetRoom(WorldGrid p)=>Sealed;
        internal static bool IsRoomValid(bool room)=>room;
    }
}
namespace Assets.Scripts.Objects
{
    internal class Thing
    {
        internal bool IsBeingDestroyed,IsCursor;
        public static implicit operator bool(Thing obj)=>obj!=null;
    }
    internal sealed class Structure:Thing { internal bool IsStructureCompleted=true; }
}
namespace Assets.Scripts.Objects.Items
{
    internal sealed class CreditCard:Thing
    {
        internal const int MAX_CURRENCY=100000;
        internal float Currency;
    }
}
namespace Assets.Scripts.Objects.Entities
{
    internal enum EntityState { Alive, Unconscious }
    internal sealed class Brain { internal bool IsOnline=true; }
    internal sealed class Human:Thing
    {
        internal static readonly List<Human> AllHumans=[];
        internal Vector3 CenterPosition=new(10,3,12);
        internal GridController GridController=GridController.World;
        internal Brain OrganBrain=new();
        internal long ReferenceId;
        internal ulong OwnerClientId;
        internal bool IsDead,IsLocalPlayer;
        internal EntityState State;
        internal CreditCard Card=new();
    }
}
namespace KrakenMare
{
    internal static class MissionLedger {internal static CreditCard PaymentCard(Human player)=>player.Card;}
    internal enum HuntNotice { AssaultLost, AssaultWon, AssaultWarning, AssaultStarted }
    internal static class AlienLink
    {
        internal static readonly List<(HuntNotice Event,Vector3 Site,double Seconds)> Sent=[];
        internal static void Advise(HuntNotice what,Vector3 p,double seconds=0)=>Sent.Add((what,p,seconds));
    }
    // A flat beach. Sealed and exposed bases, flooded approaches and blocked
    // airspace are controlled independently of the raid phase.
    internal static class AlienTerrain
    {
        internal static bool SkyBlocked,Flooded;
        internal static bool Footing(Structure part)=>part && !part.IsBeingDestroyed;
        internal static bool Ground(Vector3 p,float reach,float sea,out Vector3 feet,out Structure floor)
        {
            feet=new(p.x,3,p.z);
            floor=null;
            return !Flooded && p.y>3 && p.y<=3+reach && 3>sea;
        }
        internal static bool SpawnSite(Vector3 p,int kind,Vector3 target,float sea,bool roaming)=>p.y>sea;
        internal static bool ClearBody(Vector3 p,int kind,Structure support)=>true;
        internal static bool Blocked(Vector3 a,Vector3 b,out Structure wall,out Vector3 hit)
        {wall=null;hit=default;return SkyBlocked;}
    }
    internal sealed class AlienHunter
    {
        internal int Kind,Health;
        internal float Burrow;
        internal double AlertUntil;
        internal AlienHunter(int kind,int id,Vector3 p,Vector3 facing,double now,int rank){
            Kind=kind;Health=AlienRules.Health(kind);
        }
    }
    internal static partial class AlienDirector
    {
        private const int Width=AlienRules.Capacity, Count=AlienRules.SnapshotSlots;
        private static readonly AlienHunter[] animals=new AlienHunter[Count];
        private static readonly Vector3[] positions=new Vector3[Count],directions=new Vector3[Count],sites=new Vector3[Width];
        private static readonly List<Human> listeners=[];
        private static double nextHunt,surfaceAge,waitForCrew,replication;
        private static bool answered,SkyAnswered,survey,retreat;
        private static int serial;
        private static int NextSerial()=>++serial;
        private static void ResetSiege()=>answered=SkyAnswered=false;
        private static void ResetTracking(){}
        private static bool SurveyActive()=>survey;
        private static bool CrewLanded()=>Human.AllHumans.Count>0;
        private static void OrderRetreat()=>retreat=true;
        private static void GatherListeners(float sea)
        {
            listeners.Clear();
            foreach(var h in Human.AllHumans)
                if(h && !h.IsDead && h.CenterPosition.y>sea && h.OrganBrain.IsOnline)listeners.Add(h);
        }
        private static Human Closest(Vector3 p,float radius)=>
            listeners.FirstOrDefault(h=>(p-h.CenterPosition).sqrMagnitude<=radius*radius);
    }
}
