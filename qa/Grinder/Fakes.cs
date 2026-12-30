namespace KrakenMare;

internal readonly record struct Vector3(float x,float y,float z)
{
    internal float sqrMagnitude=>x*x+y*y+z*z;
    internal Vector3 normalized=>this*(1/MathF.Sqrt(sqrMagnitude));
    internal static Vector3 up=>new(0,1,0);
    public static Vector3 operator+(Vector3 a,Vector3 b)=>new(a.x+b.x,a.y+b.y,a.z+b.z);
    public static Vector3 operator-(Vector3 a,Vector3 b)=>new(a.x-b.x,a.y-b.y,a.z-b.z);
    public static Vector3 operator*(Vector3 a,float d)=>new(a.x*d,a.y*d,a.z*d);
}
internal static class Mathf
{
    internal static float Min(float a,float b)=>Math.Min(a,b);
    internal static float Clamp(float a,float l,float h)=>Math.Clamp(a,l,h);
}
public interface INetworkMessage {}
public class RocketBinaryWriter(Stream stream) : BinaryWriter(stream)
{
    internal void WriteBoolean(bool b)=>Write(b);
    internal void WriteInt32(int n)=>Write(n);
    internal void WriteInt64(long n)=>Write(n);
    internal void WriteVector3(Vector3 p){Write(p.x);Write(p.y);Write(p.z);}
}
public class RocketBinaryReader(Stream stream) : BinaryReader(stream)
{
    internal Vector3 ReadVector3()=>new(ReadSingle(),ReadSingle(),ReadSingle());
}
internal enum ClientState { Ready, Loading }
internal enum EntityState { Alive }
internal enum GameState { Running }
internal enum NetworkRole { Server, Client }
internal static class Time {internal static double timeAsDouble;}
internal static class WorldManager {internal static int Seed=123;internal static string CurrentWorldId="Titan";internal static bool IsGamePaused;}
internal static class Titan {internal const string Deep="Deep"; internal static bool IsWorld(string s)=>s=="Titan"||s==Deep;}
internal static class CursorManager {internal static float MaxInteractDistance=4;}
internal static class GridController {internal static object World=new();}
internal static class GameManager {internal static GameState GameState;internal static bool RunSimulation=true;}
internal static class NetworkManager {internal static NetworkRole NetworkRole;}
internal class Client
{
    internal static Client Peer=new();
    internal bool IsHost;
    internal long ClientId=51;
    internal ClientState state;
    internal static Client Find(long sender)=>sender==Peer.ClientId?Peer:null;
}
internal class Thing
{
    internal static AngleGrinder Active;
    internal long ReferenceId;
    internal bool IsBroken,IsBeingDestroyed,IsCursor;
    internal Slot ParentSlot;
    public static implicit operator bool(Thing item)=>item!=null;
    internal static T Find<T>(long id) where T:Thing=>id==Active.ReferenceId?Active as T:null;
}
internal class Slot {internal Thing Item;internal Thing Get()=>Item;}
internal class Bone:Thing {internal Vector3 position;}
internal class Brain {internal bool IsOnline=true;}
internal class Human:Thing
{
    internal long OwnerClientId=51;
    internal bool IsDead,IsRagdoll,IsSleeping,IsUnresponsive;
    internal EntityState State;
    internal object GridController=KrakenMare.GridController.World;
    internal Slot LeftHandSlot=new(),RightHandSlot=new();
    internal Brain OrganBrain=new();
    internal Vector3 CenterPosition;
    internal Bone HeadBone=new();
}
internal class Cell:Thing {internal float PowerStored=300;}
internal class AngleGrinder:Thing
{
    internal Human RootParentHuman=new();
    internal Slot BatterySlot=new();
    internal Cell Battery=new();
    internal bool IsOperable=true;
    internal float Speed=1,Used;
    internal int Sounds,FinishedDeconstructingSoundHash=75;
    internal float getToolSpeed()=>Speed;
    internal void OnUseItem(float amount,object target)=>Used+=amount;
    internal void PlayNetworkSound(int id){if(id!=FinishedDeconstructingSoundHash)throw new Exception();Sounds++;}
}
internal class AlienHunter(int serial,float z)
{
    internal Vector3 Feet=new(0,0,z);
    internal int Serial=serial,Health,CorpseState=1;
    internal float Death=1,Burrow;
    internal int Kind;
    internal Vector3 LimbOffset;
    internal bool Howling;
    internal Vector3 Forward;
    internal float Speed,Attack,Gait,LeapPhase;
}
internal static class AlienVisuals
{
    // Deterministic disc in the target plane. Geometry fixtures
    // for the production skinned mesh live in the shared surface checks.
    internal static float DeadHit(AlienHunter h,Vector3 eye,Vector3 ray)
    {
        Vector3 limb=h.Feet+h.LimbOffset;
        float t=(limb.z-eye.z)/ray.z;
        return (eye+ray*t-limb).sqrMagnitude<.16f?t:float.PositiveInfinity;
    }
    internal static float Trace(int kind,Vector3 feet,Vector3 f,float s,float b,float a,float g,double now,
        Vector3 eye,Vector3 ray,object model,out bool head,bool call,float leap,int serial)
    {
        head=false;
        return DeadHit(new(serial,feet.z){Feet=feet},eye,ray);
    }
}
internal static class AlienWorldHit
{
    internal static float Wall;
    internal static void Trace(Human h,Vector3 eye,Vector3 ray,ref float clear)=>clear=Math.Min(clear,Wall);
}
internal static class AlienWaterHit
{
    internal static bool Wet;
    internal static bool Trace(Vector3 eye,Vector3 ray,float sea,float distance,out float t){t=1;return Wet;}
}
internal static partial class AlienDirector
{
    internal static AlienHunter[] animals;
    internal static int Awards;
    private static double previous;
    internal static bool Allow=true;
    private record struct Front(float SeaLevel);
    private static bool ShotReady(out Front front){front=new(-1);return true;}
    internal static void Warn(Exception error)=>throw error;
    internal static bool Harvest(int serial,Human user)
    {
        if(!Allow || serial!=animals[0].Serial || user!=Thing.Active.RootParentHuman)return false;
        Awards++;
        return true;
    }
}
