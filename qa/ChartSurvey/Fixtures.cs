using Assets.Scripts.Networking;
using Assets.Scripts.Serialization;
using KrakenMare;

namespace UnityEngine
{
    internal static class Time {internal static float unscaledTime;}
    internal static class Debug {internal static void LogWarning(string text)=>Console.WriteLine(text);}
    internal readonly record struct V(float x,float y,float z);
}
namespace HarmonyLib
{
    internal class HarmonyPatch:Attribute
    {
        public HarmonyPatch(){}
        public HarmonyPatch(Type t,string name){}
    }
    internal class HarmonyPostfix:Attribute{}
    internal class HarmonyPriority:Attribute {public HarmonyPriority(int value){}}
    internal class Priority { public const int Last=0; }
}
namespace Assets.Scripts
{
    internal class WorldSetting
    {
        internal string Id=WorldManager.CurrentWorldId;
        internal void SpawnOnNewWorld(){}
    }
    internal sealed class OrbitalSimulation
    {
        internal static OrbitalSimulation System=new();
        internal void DeserializeSave(){}
    }
    internal static class GameManager { internal static bool RunSimulation=true; }
    internal static class WorldManager
    {
        internal static int Seed=123;
        internal static string CurrentWorldId="Standard";
        internal static bool HasGravityAtHeight(float y)=>y<1500;
    }
}
namespace Assets.Scripts.GridSystem
{
    internal class GridController { internal static GridController World=new(); }
}
namespace Assets.Scripts.Objects
{
    internal class Cell {internal static bool IsInCrewModule(bool value,out int i){i=0;return value;}}
    internal class LanderCapsule {internal bool IsDescending;}
    internal record Slot(object Parent);
}
namespace Assets.Scripts.Objects.Entities
{
    using Assets.Scripts.GridSystem;
    internal enum EntityState {Alive,Down}
    internal record Brain(bool IsOnline);
    internal class Human
    {
        internal static List<Human> AllHumans=new();
        internal bool IsLocalPlayer,IsBeingDestroyed,IsDead,IsCursor,IsSleeping,Cell;
        internal long ReferenceId=5;
        internal ulong OwnerClientId=1;
        internal EntityState State;
        internal Brain OrganBrain=new(true);
        internal GridController GridController=GridController.World;
        internal UnityEngine.V Position;
        internal Slot ParentSlot;
        public static bool operator !(Human h)=>h is null;
    }
}
namespace Assets.Scripts.Objects.Items
{
    internal sealed class BrainSaveData:ThingSaveData{}
}
namespace Assets.Scripts.Objects.Electrical {}
namespace Assets.Scripts.Serialization
{
    internal class ThingSaveData {internal string PrefabName;internal LogicStackData LogicStack;}
    internal class HumanSaveData:ThingSaveData{}
    internal class LogicStackData {internal List<LogicStackItemData> Registers;}
    internal class LogicStackItemData {internal int Index;internal double Value;}
    internal class XmlSaveLoad
    {
        internal class WorldData
        {
            internal WorldSetting WorldSetting=new();
            internal List<ThingSaveData> Things=new();
            internal List<ThingSaveData> GetThings()=>Things;
        }
        internal void GetWorldData(){}
    }
}
namespace Assets.Scripts.Networking
{
    internal enum NetworkRole { Server,Client }
    internal enum ClientState { Ready,Joining }
    internal sealed class Client(long id)
    {
        internal readonly long Id=id;
        internal ClientState state;
        internal bool IsHost;
        internal readonly List<ChartDiscovery> Messages=new();
        internal static Client Find(long id)=>NetworkBase.Clients.Find(c=>c.Id==id);
    }
    internal static class NetworkManager
    {
        private static long _hostId=4321;
        internal static long Host=>_hostId;
        internal static NetworkRole NetworkRole;
        internal static bool IsClient=>NetworkRole==NetworkRole.Client;
    }
    internal static class NetworkBase { internal static List<Client> Clients=new(); }
    public sealed class RocketBinaryReader(Stream s):BinaryReader(s);
    public sealed class RocketBinaryWriter(Stream s):BinaryWriter(s)
    {
        public void WriteInt32(int value)=>Write(value);
        public void WriteInt64(long value)=>Write(value);
        public void WriteByte(byte value)=>Write(value);
        public void WriteBoolean(bool value)=>Write(value);
        public void WriteUInt64(ulong value)=>Write(value);
    }
}
namespace LaunchPadBooster
{
    internal class Mod {
        internal Mod(string name,string version){}
        internal Mod Networking=>this;
        internal void RegisterMessage<T>(){}
    }
}
namespace LaunchPadBooster.Networking
{
    public interface INetworkMessage{
        void Serialize(RocketBinaryWriter w);
        void Deserialize(RocketBinaryReader r);
    }
    internal static class Wire
    {
        internal static ChartJoin Request;
        internal static T Copy<T>(this T value) where T:INetworkMessage,new(){
            using var s=new MemoryStream();
            value.Serialize(new RocketBinaryWriter(s));
            if(s.Length>500)throw new Exception("Packet too large.");
            s.Position=0;
            var copy=new T();
            copy.Deserialize(new RocketBinaryReader(s));
            if(s.Position!=s.Length)throw new Exception("Packet trailing bytes.");
            return copy;
        }
        internal static void SendToHost(this ChartJoin msg)=>Request=msg.Copy();
        internal static void SendToClient(this ChartDiscovery msg,Client c)=>c.Messages.Add(msg.Copy());
    }
}
namespace KrakenMare
{
    internal static class Titan {
        internal const string Id="test", Deep="deep";
        internal static bool IsWorld(string s)=>s=="Standard" || s==Deep;
    }
    internal static class Rod {internal const string StructureName="Rod";}
    internal static class LightningRodStormBudget {internal const int MaximumSnapshotLength=65536;}
    internal class LightningImpacts {internal string Capture()=>null;}
    internal static partial class ChartSurvey
    {
        internal static void SaveTest(XmlSaveLoad.WorldData data)=>Save(data);
        internal static void LoadTest(XmlSaveLoad.WorldData data)=>Load(data);
        internal static void FreshTest()=>Fresh();
        internal static int Total=>population;
    }
}
