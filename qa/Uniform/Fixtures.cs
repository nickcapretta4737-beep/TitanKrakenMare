using Assets.Scripts;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Networking;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Entities;
using KrakenMare;
using System.Reflection;
using System.Reflection.Emit;

// These stand-ins expose only inventory, status, time and transport. The
// actual isolation checks, skill hooks and request processing come from
// AuroraUniform.cs and AuroraFlush.cs. Fluid conversion has a separate suite.
namespace UnityEngine
{
    public static class Debug
    {
        public static int Warnings;
        public static void LogWarning(string message)=>Warnings++;
    }
    public static class Time { public static float unscaledTime; }
    public static class Mathf { public static float Max(float a,float b)=>Math.Max(a,b); }
    public static class Animator { public static int StringToHash(string key)=>StringComparer.Ordinal.GetHashCode(key); }
    public readonly record struct Vector3(float x,float y,float z);
}
namespace Assets.Scripts.GridSystem { public enum GameState { Loading, Running } }
namespace Assets.Scripts.UI { public class StatusUpdates { public static string HygieneToolTip()=>""; } }
namespace UI
{
    public static class AlertMessage
    {
        public static readonly List<string> Messages=new();
        public static void Show(string text,float time)=>Messages.Add(text);
    }
}
namespace Assets.Scripts
{
    public enum ClientState { Loading,Ready }
    public sealed class Client
    {
        public static readonly Dictionary<long,Client> Clients=new();
        public static Client Find(long sender)=>Clients.GetValueOrDefault(sender);
        public ulong ClientId;
        public bool IsHost;
        public ClientState state;
    }
    public static class GameManager
    {
        public static bool RunSimulation,IsMainThread;
        public static GameState GameState;
    }
    public static class WorldManager
    {
        public static int Seed;
        public static string CurrentWorldId;
        public static bool IsGamePaused;
    }
}
namespace Assets.Scripts.Inventory { public static class InventoryManager { public static Human ParentHuman; } }
namespace Assets.Scripts.Objects
{
    public enum InteractableType { Slot1=1, Button1=100, Button2 }
    public class Interactable
    {
        public Thing Parent;
        public InteractableType Action;
        public bool CanKeyInteract;
        public string StringKey,KeyMap,ActionName;
        public int StringHash;
        public void PlayerInteractWith(){}
    }
    public class Slot
    {
        public enum Class { None, CreditCard,AccessCard,LiquidCanister }
        public Class Type;
        public string StringKey;
        public int StringHash;
        public int[] SpecificTypePrefabHashes;
        public bool RealWorldScale,HidesOccupant,IsInteractable,IsSwappable,AllowDragging;
        public UnityEngine.Vector3 Size;
        public Thing Parent,Occupant;
        public InteractableType Action;
        public Thing Get()=>Occupant;
        public void Put(Thing child)
        {
            if(Occupant!=null)Occupant.ParentSlot=null;
            Occupant=child;
            if(child!=null)child.ParentSlot=this;
        }
    }
    public class Thing
    {
        public sealed class DelayedActionInstance
        {
            public string ActionMessage,ExtendedMessage;
            public bool Success;
            public DelayedActionInstance Succeed(){Success=true;return this;}
        }
        public DelayedActionInstance InteractWith()=>null;
        public static readonly Dictionary<long,Thing> Registry=new();
        public static bool TryFind<T>(long referenceId,out T found) where T:Thing
        {
            found=Registry.GetValueOrDefault(referenceId) as T;
            return found!=null;
        }
        public static implicit operator bool(Thing child)=>child!=null && !child.Destroyed;
        public bool Destroyed,IsBroken,IsCursor,IsBeingDestroyed;
        public long ReferenceId;
        public ulong OwnerClientId;
        public string PrefabName;
        public Slot ParentSlot;
        public readonly List<Slot> Slots=new();
        public readonly List<Interactable> Interactables=new();
    }
    public class Item:Thing { }
}
namespace Assets.Scripts.Objects.Clothing { public class Uniform:Item { } }
namespace Assets.Scripts.Objects.Entities
{
    public enum EntityState { Alive,Unconscious,Dead }
    public class Human:Thing
    {
        public Slot UniformSlot=new();
        public bool IsDead,IsArtificial,IsLocalPlayer,IsSleeping,IsUnresponsive;
        public EntityState State;
        public int HygieneWrites;
        private float hygiene;
        public float Hygiene {get=>hygiene;set{hygiene=value;HygieneWrites++;}}
    }
}
namespace Assets.Scripts.Networking
{
    public static class NetworkManager {public static bool IsServer,IsClient;}
    public class RocketBinaryWriter(Stream output):BinaryWriter(output,System.Text.Encoding.UTF8,true)
    {
        public void WriteInt32(int n)=>Write(n);
        public void WriteInt64(long n)=>Write(n);
        public void WriteString(string s)=>Write(s);
        public void WriteBoolean(bool b)=>Write(b);
    }
    public class RocketBinaryReader(Stream input):BinaryReader(input);
}
namespace LaunchPadBooster.Networking
{
    public interface INetworkMessage
    {
        void Serialize(RocketBinaryWriter writer);
        void Deserialize(RocketBinaryReader reader);
        void Process(long sender);
    }
    public static class Wire
    {
        public static readonly List<AuroraFlush> Requests=new();
        public static readonly List<(Client client,AuroraFlush reply)> Replies=new();
        public static AuroraFlush Copy(this AuroraFlush packet)
        {
            using var stream=new MemoryStream();
            using(var output=new RocketBinaryWriter(stream))packet.Serialize(output);
            stream.Position=0;
            using var input=new RocketBinaryReader(stream);
            var copy=new AuroraFlush();
            copy.Deserialize(input);
            if(stream.Position!=stream.Length)throw new InvalidDataException("Trailing bytes");
            return copy;
        }
        public static void SendToHost(this AuroraFlush packet)=>Requests.Add(packet.Copy());
        public static void SendToClient(this AuroraFlush packet,Client target)=>Replies.Add((target,packet.Copy()));
    }
}
namespace KrakenMare
{
    internal static class Titan
    {
        internal const string Deep="KrakenMareDeep";
        internal static bool IsWorld(string world)=>world is Deep or "KrakenMare";
    }
    internal static class AlienLink
    {
        internal static long Host;
        internal static bool Trusted(long sender,int seed,bool deep)=>
            sender==Host && seed==WorldManager.Seed && deep==(WorldManager.CurrentWorldId==Titan.Deep);
    }
    internal static class AuroraBathroom
    {
        internal static int Calls;
        internal static string Failure;
        internal static Human User;
        internal static Slot Clean,Dirty;
        internal static Action<string> Finish;
        internal static void Reset(){Calls=0; User=null; Clean=Dirty=null; Failure=null; Finish=null;}
        internal static string Use(Human user,Slot clean,Slot dirty,Action<string> result)
        {
            Calls++;User=user;Clean=clean;Dirty=dirty;Finish=result;
            return Failure;
        }
    }
}

// Unity's Harmony build expects Mono internals that do not exist on
// CoreCLR. Execute the real transpiler's instructions in a DynamicMethod.
namespace HarmonyLib
{
    public class HarmonyPrefix:Attribute { }
    public class HarmonyPostfix:Attribute { }
    public class HarmonyTranspiler:Attribute { }
    public class HarmonyPatch:Attribute
    {
        public HarmonyPatch(){}
        public HarmonyPatch(Type t,string name,params Type[] args){}
    }
    public static class AccessTools
    {
        public static MethodInfo Method(Type t,string name,Type[] types=null)=>
            t.GetMethods(BindingFlags.Static|BindingFlags.NonPublic|BindingFlags.Public)
                .Single(m=>m.Name==name && (types==null || m.GetParameters().Select(p=>p.ParameterType).SequenceEqual(types)));
    }
    public class CodeInstruction(OpCode opcode,object operand=null)
    {
        public readonly OpCode opcode=opcode;
        public readonly object operand=operand;
        public bool Calls(MethodInfo m)=>this.opcode==OpCodes.Call && Equals(this.operand,m);
    }
}
