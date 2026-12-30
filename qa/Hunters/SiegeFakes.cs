using UnityEngine;
namespace KrakenMare;

// Small stand-ins for the game's network, wound and detached-save APIs.
internal static class Titan
{
    internal const string Deep="deep";
    internal static int Rise=>WorldManager.CurrentWorldId==Deep?20:0;
    internal static bool IsWorld(string name)=>name is "surface" or Deep;
    internal static double SurfaceTime=1600;
}
internal static class Application { internal static bool isBatchMode; }
internal static class GameManager { internal static bool RunSimulation=true,IsBatchMode; }
internal static class NetworkManager { internal static bool IsClient,IsServer=true; }
internal class Client { internal bool IsHost; internal ClientState state; }
internal enum ClientState { Ready }
internal static class NetworkBase { internal static Client[] Clients={new()}; }
internal interface INetworkMessage {}
public class RocketBinaryWriter(Stream s) : BinaryWriter(s)
{
    internal void WriteBoolean(bool b)=>Write(b);
    internal void WriteInt32(int n)=>Write(n);
    internal void WriteInt64(long n)=>Write(n);
    internal void WriteVector3(Vector3 v){Write(v.x);Write(v.y);Write(v.z);}
}
public class RocketBinaryReader(Stream s) : BinaryReader(s)
{
    internal Vector3 ReadVector3()=>new(ReadSingle(),ReadSingle(),ReadSingle());
}
internal static partial class AlienLink
{
    private static readonly object inbox=new();
    internal const long host=10;
    private static int seed=WorldManager.Seed;
    private static bool deep,registered=true;
    internal static BlackwaterHowlVictory Sent;
    internal static readonly List<(int Slot,AlienHunter Hunter)> Removals=new();
    internal static void Send(int slot,AlienHunter h)=>Removals.Add((slot,h));
    internal static void SendToClient(this BlackwaterHowlVictory source,Client client)
    {
        using var stream=new MemoryStream();
        source.Serialize(new RocketBinaryWriter(stream));
        stream.Position=0;
        Sent=new();
        Sent.Deserialize(new RocketBinaryReader(stream));
        if(stream.Position!=stream.Length)throw new Exception("Unread victory packet data");
    }
}
internal class Slot {
    internal Stackable Item;
    internal bool IsLocked;
    internal Stackable Get()=>Item;
    internal bool IsEmpty()=>Item==null;
    internal static bool AllowMove(Stackable t,Slot hand)=>hand.IsEmpty() && !hand.IsLocked;
}
internal class Stackable {
    internal string PrefabName="ItemOther";
    internal int Quantity,MaxQuantity=AlienRules.OrganicStackLimit;
    internal bool IsBeingDragged,IsBeingDestroyed;
    internal Action DuringSetQuantity;
    internal void SetQuantity(int count){
        if(count<0 || count>MaxQuantity)throw new InvalidOperationException("Invalid stack quantity");
        // Count only new units when an existing hand stack is topped up.
        OnServer.Drops+=count-Quantity;
        Quantity=count;
        var callback=DuringSetQuantity;
        DuringSetQuantity=null;
        callback?.Invoke();
    }
    public static implicit operator bool(Stackable t)=>t!=null;
}
internal static class Prefab
{
    internal static bool Missing;
    internal static T Find<T>(string name) where T:class,new()=>
        Missing || name!=AlienRules.Organics ? null : new Stackable{PrefabName=name} as T;
}
internal static class OnServer
{
    internal static int Drops,Attempts;
    internal static bool Fail;
    internal static Action DuringCreate;
    internal static Vector3 LastPosition;
    internal static Stackable LastCreated;
    internal static T Create<T>(string id,Vector3 p,Quaternion q) where T:class,new()=>
        CreateOrStack(new Stackable(),0,p,q) ? (LastCreated=new Stackable{PrefabName=id}) as T : null;
    internal static void MoveToSlot(Stackable t,Slot slot)=>slot.Item=t;
    internal static bool CreateOrStack(Stackable item,int count,Vector3 p,Quaternion q)
    {
        Attempts++;
        var callback=DuringCreate;
        DuringCreate=null;
        callback?.Invoke();
        if(Fail)return false;
        LastPosition=p;
        Drops+=count;
        return true;
    }
}
internal static class Debug { internal static void LogWarning(string message)=>throw new Exception(message); }

internal class ThingSaveData { internal string LogicStack,PrefabName; internal long ReferenceId; }
internal class HumanSaveData:ThingSaveData {}
internal class OrbitalSimulation
{
    internal static OrbitalSimulation System=new();
    internal static double CalculateTimeScale(OrbitalSimulation simulation)=>1;
}
internal class WorldSetting
{
    internal static WorldSetting Current=new();
    internal string Id=WorldManager.CurrentWorldId;
    internal WorldSetting CelestialConstants,TimeOffset;
    internal double GetTotalSeconds()=>0;
}
internal class XmlSaveLoad
{
    internal class WorldData
    {
        internal WorldSetting WorldSetting=WorldSetting.Current;
        internal WorldData CelestialData,AccumulatedTime,SimulationTime;
        internal uint DaysPast;
        internal double Value;
        internal HumanSaveData Carrier=new(){ReferenceId=81};
        internal ThingSaveData[] GetThings()=>[Carrier];
    }
}
internal static class LightningRodPersistence
{
    internal static string Encode(string text)=>text;
    internal static string Decode(string text)=>text;
}
internal static partial class AlienDirector
{
    internal static void Warn(Exception ex)=>throw ex;
    private static OrbitalSimulation world=OrbitalSimulation.System;
    private static readonly Dictionary<long,int> hitsTaken=new(){{81,3}};
    private static double previous=1600,surfaceAge=1600,nextHunt=1780;
    private static int lastWindow=1;
    private static bool ambientAlive,Withdrawing;
    private static double peaceUntil;
    private static AssaultRecord raid=new();
    private static bool AssaultActive=>raid.Phase==AssaultRecord.Stage.Fighting;
    private static bool AssaultReserved=>raid.Phase!=AssaultRecord.Stage.Waiting;
    private static void AssaultDeath(AlienHunter h)=>raid.Hit(Array.IndexOf(animals,h));
    private static void SaveTracking(BinaryWriter w,double now)=>w.Write(Withdrawing);
    private static void ReadTracking(BinaryReader r,double now)=>Withdrawing=r.ReadBoolean();
    private static void OrderRetreat()=>Withdrawing=true;
    private static readonly int[] seenWound=new int[Count];
    private static readonly double[] received=new double[Count];
    private static readonly AlienVisuals[] models=new AlienVisuals[Count];
}
internal class AlienVisuals
{
    internal bool Disposed;
    internal void Dispose()=>Disposed=true;
}
internal static class AlienCalls
{
    internal static int LastCleared=-1;
    internal static void Clear(int slot)=>LastCleared=slot;
}
