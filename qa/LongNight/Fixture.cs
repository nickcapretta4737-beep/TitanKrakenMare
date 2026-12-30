// Host and client clocks, detached crew identities, and a loopback wire.
namespace UnityEngine
{
    internal readonly record struct Vector3(float x,float y,float z)
    {
        internal float sqrMagnitude=>x*x+y*y+z*z;
    }
    internal static class Debug
    {
        public static void LogWarning(string text)=>throw new Exception(text);
    }
}
namespace Assets.Scripts
{
    internal sealed class OrbitalSimulation
    {
        internal static OrbitalSimulation System=new();
    }
    internal enum GameState {Running,Paused}
    internal static class GameManager
    {
        internal static bool RunSimulation=true;
        internal static GameState GameState=GameState.Running;
    }
    internal static class WorldManager
    {
        internal const int Seed=308;
        internal const string CurrentWorldId="Titan";
        internal static bool HasGravityAtHeight(float y)=>y<1500;
        internal static bool IsGamePaused=false;
    }
}
namespace Assets.Scripts.GridSystem
{
    internal sealed class GridController
    {
        internal static GridController World=new();
    }
}
namespace Assets.Scripts.Objects
{
    internal static class Cell
    {
        internal static bool IsInCrewModule(bool inside,out int unused){unused=0;return inside;}
    }
}
namespace Assets.Scripts.Objects.Entities
{
    using Assets.Scripts.GridSystem;
    internal enum EntityState {Alive,Downed}
    internal record Brain(bool IsOnline);
    internal sealed class Human(long id,ulong account)
    {
        internal static readonly List<Human> AllHumans=new();
        internal long ReferenceId=id;
        internal ulong OwnerClientId=account;
        internal Brain OrganBrain=new(true);
        internal GridController GridController=GridController.World;
        internal EntityState State=EntityState.Alive;
        internal bool IsDead=false,IsBeingDestroyed=false,IsCursor=false,IsLocalPlayer=false,Cell=false;
        internal UnityEngine.Vector3 Position=new(0,30,0);
        public static bool operator !(Human h)=>h is null;
    }
}
namespace Assets.Scripts.Networking
{
    internal enum NetworkRole { Server,Client }
    internal enum ClientState {Ready}
    internal sealed class Client
    {
        internal ClientState state=ClientState.Ready;
        internal bool IsHost=false;
    }
    internal static class NetworkManager
    {
        private static long _hostId=123;
        internal static long Host=>_hostId;
        internal static NetworkRole NetworkRole=NetworkRole.Server;
    }
    internal static class NetworkBase
    {
        internal static List<Client> Clients=new(){new Client()};
    }
    public sealed class RocketBinaryReader(Stream s):BinaryReader(s);
    public sealed class RocketBinaryWriter(Stream s):BinaryWriter(s)
    {
        public void WriteInt64(long x)=>Write(x);
        public void WriteInt32(int x)=>Write(x);
    }
}
namespace LaunchPadBooster
{
    internal sealed class Mod
    {
        internal Mod(string name,string version){}
        internal Mod Networking=>this;
        internal void RegisterMessage<T>(){}
    }
}
namespace LaunchPadBooster.Networking
{
    public interface INetworkMessage {}
    internal static class Loop
    {
        internal static KrakenMare.ForecastMessage Latest;
        internal static void SendToClient(this KrakenMare.ForecastMessage f,Assets.Scripts.Networking.Client c)=>Latest=f;
    }
}
namespace KrakenMare
{
    internal static class WeatherRelay
    {
        internal static bool Live,Remote;
    }
    internal static class Titan
    {
        internal const string Id="Titan",Deep="Deep";
        internal static bool IsWorld(string id)=>id==Id || id==Deep;
        internal static Front Current;
        internal static bool Read(out Front f){f=Current;return true;}
    }
}
