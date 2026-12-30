using System;
using System.IO;
using System.Collections.Generic;
using UnityEngine;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Items;
using KrakenMare;
namespace UnityEngine {
    public struct Vector3(float x,float y,float z){
        public float x=x,y=y,z=z;
        public float sqrMagnitude=>x*x+y*y+z*z;
        public static Vector3 up=>new(0,1,0);
        public static Vector3 down=>new(0,-1,0);
        public static Vector3 right=>new(1,0,0);
        public static Vector3 forward=>new(0,0,1);
        public static Vector3 operator+(Vector3 a,Vector3 b)=>new(a.x+b.x,a.y+b.y,a.z+b.z);
        public static Vector3 operator-(Vector3 a,Vector3 b)=>new(a.x-b.x,a.y-b.y,a.z-b.z);
        public static Vector3 operator*(Vector3 a,float s)=>new(a.x*s,a.y*s,a.z*s);
        public Vector3 normalized=>this*(1/MathF.Sqrt(sqrMagnitude));
        public void Normalize()=>this=normalized;
    }
    public struct Vector2(float x,float y){
        public float x=x,y=y;
        public float sqrMagnitude=>x*x+y*y;
        public float magnitude=>MathF.Sqrt(sqrMagnitude);
    }
    public struct Quaternion(float yaw){
        float a=yaw;
        public static Quaternion identity=>default;
        public static Quaternion Euler(float x,float y,float z)=>new(y/Mathf.Rad2Deg);
        public static Vector3 operator*(Quaternion q,Vector3 v)=>new(MathF.Sin(q.a),0,MathF.Cos(q.a));
    }
    public static class Mathf{
        public const float PI=MathF.PI,Rad2Deg=180/PI;
        public static int RoundToInt(float x)=>(int)MathF.Round(x);
        public static int CeilToInt(float x)=>(int)MathF.Ceiling(x);
        public static float Sin(float x)=>MathF.Sin(x);
        public static float Cos(float x)=>MathF.Cos(x);
        public static float Atan2(float x,float y)=>MathF.Atan2(x,y);
    }
    public enum QueryTriggerInteraction{ Ignore }
    public class RayHit {
        public Vector3 point,normal=Vector3.up;
        public RayHit collider=>this;
        public RayHit gameObject=>this;
        public int layer=0;
    }
    public class Physics {
        public static bool blocked,miss;
        public const int AllLayers=-1;
        public static bool Raycast(Vector3 p,Vector3 d,out RayHit h,float length,int mask,QueryTriggerInteraction t){
            h=new(){point=new(p.x,0,p.z)};
            return !miss && p.y<=length;
        }
        public static bool CheckSphere(Vector3 p,float r,int m,QueryTriggerInteraction t)=>blocked;
    }
    public class Debug{public static int warnings;public static void LogWarning(string s)=>warnings++;}
}
namespace Assets.Scripts {
    class WorldManager{public const int Seed=714;}
    class OrbitalSimulation{public static object System=new();}
    class GameManager{public static bool RunSimulation=true; public static object GetColorSwatch(string s)=>new();}
    enum Layers{Terrain}
}
namespace Assets.Scripts.GridSystem {class GridController{public static object World=new();}}
namespace Assets.Scripts.Inventory {class InventoryManager{public static Item ParentHuman=new();}}
namespace Assets.Scripts.Networking {
    class NetworkManager{public static bool IsClient;}
    class RocketBinaryWriter{public void WriteInt32(int i){}public void WriteInt64(long i){}public void WriteBoolean(bool b){}}
    class RocketBinaryReader{public int ReadInt32()=>0;public long ReadInt64()=>0;public bool ReadBoolean()=>false;}
}
namespace Assets.Scripts.Objects {
    class Thing{
        public static Item last;
        public static bool TryFind<T>(long id,out T t) where T:Thing {t=last as T;return last!=null && last.ReferenceId==id;}
        public static implicit operator bool(Thing t)=>t!=null;
        public bool IsCursor,IsBeingDragged,IsBeingDestroyed,IsBroken,HasOccupiedSlot;
        public long ReferenceId;
        public Vector3 Position,Velocity,up=Vector3.up;
        public Thing ThingTransform=>this;
        public string PrefabName;
        public object GridController=Assets.Scripts.GridSystem.GridController.World;
        public Slot ParentSlot;
        public List<Slot> Slots=new();
    }
    class DynamicThing:Thing{}
    class Slot{public Item cargo;public Item Get()=>cargo;public DynamicThing Parent;}
    class ITrackable{public static List<Thing> Trackables=new();}
}
namespace Assets.Scripts.Objects.Items {
    class Item:DynamicThing{
        public void RenameThing(string s){if(OnServer.mode==3)throw new Exception();}
        public void SetCustomColor(object o){}
    }
    class Beacon:Item{public Beacon InteractOnOff=>this;public bool Powered=true,OnOff;}
}
class OnServer{
    public static int mode,created;
    public static T Create<T>(string id,Vector3 p,Quaternion q) where T:Item,new(){
        if(mode==1)throw new Exception();
        if(mode==2)return null;
        T t=new(){ReferenceId=1000+created++,Position=p,PrefabName=id};Thing.last=t;return t;
    }
    public static void Interact(Beacon b,int state)=>b.OnOff=false;
}
namespace KrakenMare{
    static class Blackout {public static Vector3? Signal;}
    static class MissionBoard{public const string SurveyId="beacon",ChipId="chip";}
    static class SurveyDishView{public const float FootClearance=.139f*4.2f,ChipOffset=.18f*4.2f+.24f;}
    static class Titan{public static double SurfaceTime;}
    static class Front{public static string Compass(int n)=>"E";}
    static class AlienTerrain{
        public static bool blocked;
        public static bool Dry(Vector3 p,float sea)=>p.y>sea;
        public static bool Ground(Vector3 p,float reach,float sea,out Vector3 ground,out Thing support){
            support=null;ground=new(p.x,0,p.z);return p.y<=reach && sea<0;
        }
        public static bool SpawnSite(Vector3 f,int k,Vector3 a,float sea,bool b)=>!blocked;
        public static bool RetractedBetween(Vector3 f,Vector3 a)=>false;
    }
    static class MissionControl{
        public const int FirstReserveSlot=7,ReserveJob=51;
        public static int ResumeReserve(MissionState state)=>FirstReserveSlot;
        public static MissionState Host;public const int LastWatch=8,AssignmentCount=300;
        public static (string Name,int Pay,FieldSurvey Site)[] Jobs=new (string,int,FieldSurvey)[380];
        public static bool ValidPhase(int j,int s)=>j>=0&&j<Jobs.Length&&s>=0&&s<=5;
        public static int SlotCount(MissionState s)=>3;
        public static void MarkHeldOffers(MissionState s){}
    }
    sealed partial class MissionState{
        public int Serial,Stage,Job,Scanned,CountA,CountB,Debrief,Seed;
        public long Crate,Scanner,Chip,CargoPadId,WelcomeParcel,Capsule,Rider;
        public Vector3 Point,Anchor;
        public bool Supplied,ManifestReady,Recording;
        public string Note="",Surface="";
        public double Start;
    }
    class AlienHunter(int k,int i,Vector3 feet,Vector3 facing,double prev,int rank){
        public int Health=100;public double AlertUntil;public Vector3 Feet=feet;
    }
    static partial class AlienDirector{
        internal static bool AssaultReserved;
        const int Width=AlienRules.Capacity,Count=AlienRules.SnapshotSlots;
        public static AlienHunter[] animals=new AlienHunter[Count];
        public static int activeWindow=-1;
        static object world=Assets.Scripts.OrbitalSimulation.System;
        static int lastWindow;
        static double previous,nextHunt,replication;
        static Vector3[] sites=new Vector3[Width],positions=new Vector3[Count],directions=new Vector3[Count];
        static int NextSerial()=>1;
        static void GatherListeners(float sea){}
        public static bool defender=true;
        static bool Closest(Vector3 v,float range)=>defender && range>30;
        static void Warn(Exception ex)=>throw ex;
    }
}
