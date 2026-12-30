using System.IO.Compression;
using UnityEngine;
namespace KrakenMare;
internal static class Titan {
    public const string World="KrakenMare", Deep="KrakenMareDeep";
    internal static bool IsWorld(string id)=>id==World || id==Deep;
    internal static int Rise=>WorldManager.CurrentWorldId==Deep?20:0;
}
internal static class Time { public static float unscaledTime; }
internal static class WorldManager {
    public static string CurrentWorldId=>WorldSetting.Current.Id;
    public static bool IsGamePaused;
    public static bool HasGravityAtHeight(float y)=>y<500;
}
internal enum GameState { Running, Paused, Loading }
internal static class GameManager {
    public static bool RunSimulation => !NetworkManager.IsClient;
    public static GameState GameState=GameState.Running;
}
internal static class NetworkManager { public static bool IsClient; }
internal class WorldSetting {
    public static WorldSetting Current=new();
    public string Id=Titan.World; public StartLocationData StartLocationData;
}
internal class StartLocationData {
    public string Id; public Vector3 Position;
    public Vector3 WorldPosition() => Position;
}
internal class Pin : StartLocationData { }
internal class Human:Entity { public StartLocationData StartLocation; }
internal class ThingSpawnData {
    public static List<long> PreSpawnedThingIds=[];
    public string PrefabId;
    public SpawnPositionData SpawnPositionData;
    public void Execute(Thing t, Human h) { }
}
internal enum SpawnPositionRule { Radial, Explicit }
internal class SpawnPositionData { public SpawnPositionRule SpawnPositionRule; public Vector3Reference Offset, Rotation; }
internal class Vector3Reference(Vector3 p) { public Vector3 Data=p; public Vector3 ToVector3()=>Data; }
internal class ThingSaveData {
    public long ReferenceId;
    public Vector3 WorldPosition; public Quaternion WorldRotation; public bool IsCustomName; public string PrefabName;
}
internal class DynamicThingSaveData:ThingSaveData {
    public int ParentReferenceId;
    public bool Dragged;
    public Vector3 Velocity,AngularVelocity;
}
internal class Thing {
    public static Dictionary<long,DynamicThing> Registry=[];
    public static bool TryFind(long id,out DynamicThing item)=>Registry.TryGetValue(id,out item);
    public long ReferenceId;
    public bool HasAuthority=true;
    public string PrefabName;
    public Vector3 Position=>CenterPosition;
    public bool IsCursor,IsBeingDestroyed;
    public GridController GridController=GridController.World;
    public bool Indestructable,Roof;
    public Assets.Scripts.Objects.ThingDamageState DamageState=new(null,100f);
    public bool IsBroken=>DamageState.Total>=DamageState.MaxDamage;
    public List<Slot> Slots=[];
    public bool HasOccupiedSlot=>Slots.Any(s=>s.Get()!=null);
    public Bounds Bounds;
    public Vector3 CenterPosition;
    public Transform transform=new();
    public static Thing Find(Part p)=>p.Object;
    public static implicit operator bool(Thing s)=>s is not null;
}
internal class DynamicThing:Thing {
    public bool DeleteOnDestroyed=true;
    public Human RootParentHuman;
    public object RegisteredCollector;
    public List<object> CurrentMachineInputTriggers;
    public bool IsForceKinematic,InterpolationReset;
    public Vector3 ThingTransformPosition=>CenterPosition;
    public Quaternion ThingTransformRotation=>ActiveRigidbody.rotation;
    public virtual void DeserializeSave(ThingSaveData d) {}
    public void OnDamageDestroyed() {}
    public void ResetInterpolation(Vector3 v,Vector3 omega) { InterpolationReset=v==Vector3.zero && omega==Vector3.zero; }
    public object ParentSlot; public bool IsBeingDragged,Joint,OnConveyor;
    public Thing RootParent;
    public Body ActiveRigidbody=new(); public bool Snapped,Cached;
    public void SnapTransform(Vector3 p,Quaternion q) { Snapped=true; CenterPosition=p; }
    public void CachePositionOnSpawn() { Cached=true; }
    public void OnFinishedLoad() {}
}
internal class Lander:DynamicThing {
    public override void DeserializeSave(ThingSaveData d) {}
}
internal class LanderCapsuleDoor:DynamicThing {}
internal class Container:DynamicThing {}
internal class PlayloadDeliveryContainer:DynamicThing {}
internal class PortableAtmospherics:DynamicThing {}
internal class DynamicGenerator:DynamicThing {}
internal class PortableGenerator:DynamicThing {}
internal class DynamicComposter:DynamicThing {}
internal class DynamicGasCanister:PortableAtmospherics {}
internal class Entity:DynamicThing {}
internal class Item:DynamicThing {}
internal class GasCanister:Item {}
internal class Organ:Item {}
internal class Plant:Item { public bool IsPlanted; }
internal interface IPlayerVehicle {}
internal class Shuttle:DynamicThing,IPlayerVehicle {}
internal class MissionState { public long Crate,Capsule; }
internal static class MissionControl { public static MissionState Host; }
internal static class ThreadedManager { public static bool IsThread; }
internal static class Sea { public static bool Open(Vector3 p)=>p.y<Titan.Rise+20; }
internal class WeatherEvent { public float WeatherDamageMultiplier; }
internal static class WeatherManager {
    public static WeatherEvent CurrentWeatherEvent;
    public static bool IsWeatherEventRunning=>CurrentWeatherEvent!=null;
    public static bool CurrentEventAffects(float height)=>IsWeatherEventRunning && height<500;
}
internal static class CycloneDamage {
    public static bool Covered(Thing item,Vector3 p)=>item.Roof;
}
internal class Slot {
    public DynamicThing Cargo;
    public DynamicThing Get()=>Cargo;
    public bool Locked;
    public Action AfterMove;
}
internal static class OnServer {
    public static void Destroy(DynamicThing item) {
        if (NetworkManager.IsClient || item.IsBeingDestroyed || item.ParentSlot!=null || item.HasOccupiedSlot)
            throw new InvalidOperationException("Unsafe cleanup");
        item.IsBeingDestroyed=true;
        Thing.Registry.Remove(item.ReferenceId);
        OcclusionManager.AllDynamicThings.Remove(item);
    }
    public static void MoveToWorld(DynamicThing item,Vector3 p,Quaternion q) {
        var slot=(Slot)item.ParentSlot;
        if (slot.Locked) return;
        item.ParentSlot=null;
        slot.Cargo=null;
        item.CenterPosition=p;
        item.ActiveRigidbody.rotation=q;
        slot.AfterMove?.Invoke();
    }
}
internal class LanderCapsule:DynamicThing {
    public LanderCapsule() { Slots=[new(),new()]; }
    public bool IsOpen=true,IsLocked;
    public Assets.Scripts.Objects.LanderMode LanderMode;
    public bool IsDescending {
        get=>LanderMode==Assets.Scripts.Objects.LanderMode.Descending;
        set=>LanderMode=value?Assets.Scripts.Objects.LanderMode.Descending:Assets.Scripts.Objects.LanderMode.AtRest;
    }
    public override void DeserializeSave(ThingSaveData d) {}
}
internal class Body {
    public static implicit operator bool(Body b)=>b is not null;
    public bool isKinematic,Awake;
    public void WakeUp(){ Awake=true; }
    public Vector3 position,velocity,angularVelocity;
    public bool detectCollisions=true;
    public Quaternion rotation=Quaternion.identity;
    public Collider[] Parts=[];
    public T[] GetComponentsInChildren<T>()=>Parts.OfType<T>().ToArray();
}
internal enum Layers { Terrain=9 }
internal class Collider {
    public bool enabled=true,isTrigger;
    public Body attachedRigidbody;
    public Bounds bounds;
    public Vector3 ClosestPoint(Vector3 from)=>bounds.min;
}
internal class BoxCollider:Collider {}
internal class CapsuleCollider:Collider {}
internal class SphereCollider:Collider {}
internal class MeshCollider:Collider { public bool convex; }
internal struct Hit { public Vector3 point; }
internal class Part { public Transform transform=new(); public Thing Object; }
internal class Transform { public Transform parent; public bool IsChildOf(Transform t)=> parent==t||t==this; }
internal class GridController { public static GridController World=new(); public RoomController RoomController=new(); }
internal class RoomController {
    public static bool Filled;
    public static bool IsRoomValid(object room) => Filled;
    public object GetRoom(Vector3 p) => null;
}
internal static class OcclusionManager {
    public static Things AllThings=new();
    public static Dynamics AllDynamicThings=new();
}
internal class Dynamics:List<DynamicThing> { public Dynamics Active()=>this; }
internal class Things:List<Thing> { public Things Active()=>this; }
internal static class Physics {
    public static bool Surface=true;
    public static bool Raycast(Vector3 start,Vector3 dir,out Hit hit,float distance,int mask,QueryTriggerInteraction mode) {
        hit=new Hit{ point=start+dir };
        return Surface && distance>=1 && mask==1<<(int)Layers.Terrain;
    }
    public static int AllLayers=-1;
    public static Part[] Parts=[];
    public static Part[] OverlapBox(Vector3 a,Vector3 b,Quaternion q,int i,QueryTriggerInteraction s)=>Parts;
}
internal enum QueryTriggerInteraction { Ignore }
internal static class Debug {
    internal static string ExpectedWarning;
    public static void LogWarning(string s) {
        if (ExpectedWarning==null || !s.Contains(ExpectedWarning)) throw new Exception(s);
        ExpectedWarning=null;
    }
}
internal static class VoxelConstants { public static Vector3 TerrainMeshOffset=Vector3.one*.499f; }
internal class Tree { public object Root=new(); }
internal static class VoxelTerrain {
    public static Tree ReadOnlyOctree=new();
    internal static Tree Octree = new();
    internal static readonly Dictionary<Vector3Int,float> Mutated = [];
    private static readonly Dictionary<int,(byte[] Bytes,Dictionary<int,int> End)> Tiles = [];
    public static float GetDensityWorldSpace(Vector3Int p) => Mutated.TryGetValue(p,out var d) ? d : Get(p) / 256f;
    internal static void Load(string path)
    {
        Tiles.Clear();
        foreach(int index in new[]{5,12,33,40}) {
            using var file = File.OpenRead(Path.Combine(path,$"Terrain{index}.dat"));
            using var gzip = new GZipStream(file, CompressionMode.Decompress);
            using var buffer = new MemoryStream();
            gzip.CopyTo(buffer);
            byte[] bytes = buffer.ToArray();
            var end = new Dictionary<int,int>();
            int Skip(int cursor,int level)
            {
                int start = cursor;
                switch (bytes[cursor++])
                {
                    case 0:
                        for (int i = 0; i < 8; i++) cursor = Skip(cursor,level-1);
                        break;
                    case 1: cursor += 2; break;
                    default: throw new InvalidDataException("Unknown node type.");
                }
                if(level>=4) end[start] = cursor;
                return cursor;
            }
            if(BitConverter.ToInt32(bytes) != 10 || Skip(4,10) != bytes.Length - 4)
                throw new InvalidDataException($"Bad terrain tile {index}.");
            Tiles[index]=(bytes,end);
        }
    }
    internal static byte Get(Vector3Int point)
    {
        int x = point.x + 2048, y = point.y, z = point.z + 2048;
        int Child(int bit) => (x >> bit & 1) | (y >> bit & 1) << 1 | (z >> bit & 1) << 2;
        var (bytes,end) = Tiles[8*Child(11)+Child(10)];
        int Skip(int node) {
            if(bytes[node]==1) return node+3;
            if(end.TryGetValue(node,out int after)) return after;
            int c=node+1;
            for(int i=0;i<8;i++) c=Skip(c);
            return end[node]=c;
        }
        int cursor = 4;
        for (int bit = 9; bytes[cursor] == 0; bit--)
        {
            cursor++;
            for(int i=Child(bit);i>0;i--) cursor=Skip(cursor);
        }
        return bytes[cursor+1];
    }
}
