global using UnityEngine;
global using Assets.Scripts.Objects;
global using Assets.Scripts.Objects.Pipes;

namespace Assets.Scripts.Networking {}

namespace UnityEngine {
    internal readonly record struct Vector3(float x,float y,float z){
        internal static Vector3 up=>new(0,1,0);
        internal static Vector3 forward=>new(0,0,1);
        internal float sqrMagnitude=>x*x+y*y+z*z;
        internal float magnitude=>MathF.Sqrt(sqrMagnitude);
        public static Vector3 operator+(Vector3 a,Vector3 b)=>new(a.x+b.x,a.y+b.y,a.z+b.z);
        public static Vector3 operator-(Vector3 a,Vector3 b)=>new(a.x-b.x,a.y-b.y,a.z-b.z);
        public static Vector3 operator*(Vector3 a,float b)=>new(a.x*b,a.y*b,a.z*b);
        public static Vector3 operator/(Vector3 a,float b)=>a*(1/b);
    }
    internal readonly record struct Quaternion(System.Numerics.Quaternion Value){
        internal static Quaternion AngleAxis(float degrees,Vector3 axis)=>
            new(System.Numerics.Quaternion.CreateFromAxisAngle(new(axis.x,axis.y,axis.z),degrees/Mathf.Rad2Deg));
        public static Vector3 operator*(Quaternion q,Vector3 p){
            var v=System.Numerics.Vector3.Transform(new System.Numerics.Vector3(p.x,p.y,p.z),q.Value);
            return new(v.X,v.Y,v.Z);
        }
    }
    internal sealed class Transform {
        internal Vector3 position;
        internal Vector3 TransformPoint(Vector3 point)=>point+position;
        internal Vector3 InverseTransformPoint(Vector3 point)=>point-position;
    }
    internal static class Mathf {
        internal const float Rad2Deg=180f/MathF.PI;
        internal static float Clamp01(float x)=>Math.Clamp(x,0f,1f);
        internal static float Clamp(float x,float min,float max)=>Math.Clamp(x,min,max);
        internal static float Sqrt(float x)=>MathF.Sqrt(x);
        internal static float Max(float x,float y)=>MathF.Max(x,y);
        internal static float Atan2(float y,float x)=>MathF.Atan2(y,x);
    }
}

namespace Assets.Scripts.Objects {
    internal class Thing {
        public static implicit operator bool(Thing t)=>t!=null;
        internal long ReferenceId;
        internal bool IsBeingDestroyed,IsBroken,IsCursor,IsBeingDragged;
        internal bool Powered=true, OnOff=true;
        internal string PrefabName;
        internal object ParentSlot;
        internal object GridController=KrakenMare.GridController.World;
    }
}

namespace Assets.Scripts.Objects.Pipes {
    internal sealed class Device:Thing {
        internal readonly Transform ThingTransform=new();
        internal bool IsStructureCompleted=true;
        internal int Ammo;
        internal static readonly Devices AllDevices=new();
        internal sealed class Devices:List<Device>{
            internal int Scans;
            internal IEnumerable<Device> Active(){Scans++;return this;}
        }
    }
}

namespace KrakenMare {
    internal static class AlienNoise
    {
        internal const int Gun=132;
        internal static void Report(Vector3 point,int range){}
        internal static void Machine(Device turret){}
    }
    internal enum GameState { Running, Paused }
    internal static class GameManager {
        internal static bool RunSimulation=true;
        internal static GameState GameState=GameState.Running;
    }
    internal static class WorldManager {
        internal static string CurrentWorldId="KrakenMare";
        internal static bool IsGamePaused;
        internal static bool HasGravityAtHeight(float y)=>y<700;
    }
    internal static class Titan { internal static bool IsWorld(string id)=>id=="KrakenMare"; }
    internal static class GridController { internal static readonly object World=new(); }
    internal static class NetworkManager { internal static bool IsClient; }
    internal static class OrbitalSimulation { internal static object System=new(); }
    internal static class ITrackable { internal static readonly List<Thing> Trackables=new(); }
    internal static class AlienTerrain {
        internal static bool Ground(Vector3 origin,float reach,float sea,out Vector3 foot,out Thing part){
            foot=origin-Vector3.up*.1f;
            part=null;
            return foot.y>sea;
        }
        internal static bool Blocked(Vector3 a,Vector3 b,out Thing wall,out Vector3 hit,bool includePeople){
            wall=null; hit=default;
            return false;
        }
    }
    internal sealed class Battery:Thing {
        internal float PowerStored;
        internal int Updates;
        internal void UpdateBatteryState()=>Updates++;
    }
    internal sealed class Beacon:Thing {
        internal object BatterySlot=new();
        internal Battery Battery=new();
        internal Vector3 CenterPosition,Velocity;
        internal readonly Bounds Bounds=new();
        internal Body ActiveRigidbody;
    }
    internal sealed class Body:Thing { internal bool isKinematic; internal Vector3 angularVelocity; }
    internal sealed class Bounds { internal Vector3 extents=new(.1f,.1f,.1f); }
    internal sealed class AlienHunter {
        internal int Kind,Health,Serial;
        internal Vector3 Feet, Forward=Vector3.forward;
        internal float Attack, Burrow, Speed, LeapPhase;
        internal bool Howling;
        internal double ShockUntil;
    }
    internal static partial class AlienDirector {
        internal static readonly AlienHunter[] animals=new AlienHunter[AlienRules.SnapshotSlots];
        internal static readonly List<(long id,AlienHunter target)> Shots=new();
        internal static object world=OrbitalSimulation.System;
        internal static void SentryStrike(AlienHunter h,Vector3 eye,Vector3 hit,long sentry=0)=>Shots.Add((sentry,h));
        internal static void WoundHunter(AlienHunter h,Vector3 hit,Vector3 ray,bool head,float scale)=>
            h.Health=AlienRules.Wound(h.Health,head,scale);
    }
    internal static class AlienTracers {
        internal static int Traces;
        internal static void Send(long id,Vector3 eye,Vector3[] points,int count)=>Traces++;
    }
    internal static class AlienLink {
        internal static int Arcs;
        internal static void Arc(Vector3 start,Vector3 end,bool heavy,long id)=>Arcs++;
    }
    internal static class GuardAmmo {
        internal static bool Spend(Device guard){
            if(guard.Ammo<=0)return false;
            guard.Ammo--;
            return true;
        }
    }
    // Place vertical panels at a known Z, optionally limited in height or
    // width. Test actual ray segments so the off-centre barrel matters.
    internal static class AlienWorldHit {
        internal record Panel(float Z,Thing Owner=null,float Top=float.PositiveInfinity,
            float Left=float.NegativeInfinity,float Right=float.PositiveInfinity);
        internal static readonly List<Panel> Panels=new();
        internal static int Rays;
        internal static Thing Trace(object shooter,Vector3 eye,Vector3 ray,ref float range,Thing emitter=null){
            Rays++;
            Thing target=null;
            foreach(var panel in Panels){
                if((emitter && panel.Owner==emitter) || ray.z==0)continue;
                float d=(panel.Z-eye.z)/ray.z;
                if(d<=0 || d>=range)continue;
                var p=eye+ray*d;
                if(p.x<panel.Left || p.x>panel.Right || p.y>panel.Top)continue;
                range=d;
                target=panel.Owner;
            }
            return target;
        }
    }
    internal static class AlienWaterHit {
        internal static float LiquidZ=float.PositiveInfinity;
        internal static bool Trace(Vector3 eye,Vector3 ray,float sea,float length,out Vector3 hit){
            hit=default;
            return eye.z<LiquidZ && eye.z+ray.z*length>LiquidZ;
        }
    }
    internal static partial class SentryKit {
        internal static (Vector3 muzzle,Vector3 bore,Vector3 bottom) TestPose(Device mount,Vector3 target){
            var tip=Pose(mount.ThingTransform,target,out var yaw,out var pitch);
            var low=new Vector3(Muzzle.x,Pivot.y-.129f,Muzzle.z);
            var bottom=mount.ThingTransform.TransformPoint(yaw*(Hinge+pitch*(low-Hinge)));
            return (tip,yaw*(pitch*new Vector3(1,0,0)),bottom);
        }
        internal const string StructureName="StructureKrakenArcSentry";
        internal const string GuardName="StructureKrakenGuard",StripName="StructureKrakenShockStrip";
        internal static bool Defense(string name)=>name is StructureName or GuardName or StripName;
        internal static Device Following;
        internal static void Follow(Device turret)=>Following=turret;
    }
}
