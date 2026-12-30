global using Assets.Scripts;
global using Assets.Scripts.Objects;
global using Assets.Scripts.Objects.Entities;
global using Assets.Scripts.Objects.Items;
global using Assets.Scripts.Networking;
global using KrakenMare;
global using UnityEngine;
namespace UnityEngine {
 public struct Vector3 {public float x,z,sqrMagnitude;}
 struct Quaternion { public static Quaternion identity=>default; }
 static class Mathf {public static int Max(int a,int b)=>Math.Max(a,b);public static int CeilToInt(float a)=>(int)Math.Ceiling(a);}
 static class Time {public static float unscaledTime;}
 static class Debug {public static void LogWarning(string s)=>Console.WriteLine(s);public static void LogError(string s)=>throw new Exception(s);}
}
namespace LaunchPadBooster.Networking {
 public interface INetworkMessage {}
 public class RocketBinaryWriter { public void WriteInt32(int n){}public void WriteInt64(long n){}public void WriteString(string s){}public void WriteBoolean(bool b){}public void WriteVector3(Vector3 p){} }
 public class RocketBinaryReader {public int ReadInt32()=>0;public long ReadInt64()=>0;public string ReadString()=>"";public bool ReadBoolean()=>false;public Vector3 ReadVector3()=>default;}
 static class Msg { public static void SendToClient(this StoreTraffic t,Client c){} }
}
namespace Assets.Scripts {
 static class GameManager { public static bool RunSimulation=true;public static ColorSwatch GetColorSwatch(string name)=>name is "ColorGreen" or "ColorBlack" or "ColorBlue" or "ColorOrange" ? new(name) : null; }
 static class WorldManager { public const int Seed=12; }
 class CreditCard:Item {
  public const int MAX_CURRENCY=100000;
  public bool Throws;
  float amount;
  public float Currency {get=>amount; set{amount=value;if(Throws){Throws=false;throw new Exception("simulated UI callback");}}}
 }
}
namespace Assets.Scripts.Networking {
 static class NetworkManager {public static bool IsClient;public static NetworkRole NetworkRole;}
 enum NetworkRole {Solo,Server}
 static class NetworkBase {public static List<Client> Clients=new();}
 enum ClientState {Ready,Offline}
 class Client {public bool IsHost;public ulong ClientId;public ClientState state;}
}
namespace Assets.Scripts.Objects {
 record ColorSwatch(string Name);
 class Slot {
  public DynamicThing Parent,content;
  public bool IsEmpty()=>content==null;
  public DynamicThing Get()=>content;
  public T Get<T>() where T:class=>content as T;
  public static bool AllowMove(DynamicThing t,Slot s)=>true;
 }
 class DynamicThing {
  static long id;
  public long ReferenceId=++id;
  public bool IsBeingDestroyed,IsBeingDragged,IsCursor,DestroyChildrenOnDead,HasOccupiedSlot;
  public string PrefabName;
  public int PrefabHash=>PrefabName.GetHashCode();
  public Slot ParentSlot;
  public List<Slot> Slots=new();
  public DynamicThing RootParent=>ParentSlot?.Parent?.RootParent??this;
  public static implicit operator bool(DynamicThing t)=>t!=null;
  public ColorSwatch paint;
  public void RenameThing(string n){}public void SetCustomColor(ColorSwatch o)=>paint=o;
 }
 class Item:DynamicThing {public int GetQuantity;public bool CanPickup=true;}
 static class Prefab { public static T Find<T>(string n) where T:DynamicThing,new()=>new T{PrefabName=n}; }
}
namespace Assets.Scripts.Objects.Clothing {
 class Uniform:Item {
  public Uniform(){for(int i=0;i<5;i++)Slots.Add(new Slot{Parent=this});}
 }
}
namespace Assets.Scripts.Objects.Items {
 class Beacon:Item{}
 class Jetpack:Item {
  public Slot PropellentSlot;
  public Jetpack(){PropellentSlot=new Slot{Parent=this};Slots.Add(PropellentSlot);}
 }
 class GasCanister:Item {public object InternalAtmosphere=new();}
}
namespace Assets.Scripts.Atmospherics {
 static class Chemistry {public enum GasType {None,Nitrogen,Water}}
}
namespace Trading {
 class GasAction {
  public Assets.Scripts.Atmospherics.Chemistry.GasType Type;
  public float Moles,Celsius,Litres;
  public static bool Reject;
  public static List<(GasCanister Tank,GasAction Fill)> queued=new();
  public bool Execute(GasCanister tank,object player){
   if(Reject)return false;
   if(GameManager.RunSimulation && tank.InternalAtmosphere!=null)queued.Add((tank,this));
   return true;
  }
 }
}
namespace Assets.Scripts.Objects.Entities {class Human:DynamicThing {public ulong OwnerClientId=77;public bool Unconscious,IsDead;public Human OrganBrain=>this;public bool IsOnline=true;}}
static class OnServer {
 public static List<DynamicThing> created=new();
 public static bool RejectTank,LooseTank;
 public static T Create<T>(string name,Slot slot) where T:DynamicThing,new(){
  if(RejectTank)return null;
  var t=new T{PrefabName=name};created.Add(t);
  if(!LooseTank){slot.content=t;t.ParentSlot=slot;}
  return t;
 }
 public static T Create<T>(T p,Vector3 v,Quaternion q) where T:DynamicThing,new(){ var t=new T();created.Add(t);for(int i=0;i<10;i++)t.Slots.Add(new Slot{Parent=t});return t; }
 public static void Destroy(DynamicThing t)=>t.IsBeingDestroyed=true;
}
namespace KrakenMare {
 static class ChartSurvey {public static bool DeepUnlocked;public static void UnlockDeep()=>DeepUnlocked=true;}
 static class Blackout {public const string SiloKit="ItemKrakenBlackoutSiloKit", SensorKit="ItemKrakenSeismicSensorKit";}
 static class Abyss {
    public const string Suit="ItemKrakenDiveSuit", Helmet="ItemKrakenDiveHelmet", Sub="ItemKrakenDiverSub";
    public static bool Fit(DynamicThing cargo,ColorSwatch green,List<DynamicThing> made)=>true;
    public static bool Verify(DynamicThing cargo,List<DynamicThing> made)=>true;
 }
 static class AuroraDrive {public const string Id="ItemKrakenAuroraJetpack";}
 static class AuroraUniform {public const string Id="UniformKrakenAurora";}
 static class MissionControl {public static MissionState State;public const int ApproachSeconds=22,DepartureSeconds=14;public static Vector3 Guidance(Vector3 v)=>v;public static Vector3 Hatch(MissionState s)=>s.Point;}
 class MissionState {public int Stage;public double Start;public string Surface;public Vector3 Point;public bool ManifestReady;}
 static class Titan { public static double SurfaceTime; }
 static class MissionLanding {public static bool Clear=true; public static bool TryFind(Vector3 v,out Vector3 p,out string site){p=v;site="Pad";return true;}public static bool StillClear(Vector3 p,string s,out Vector3 m){m=p;return Clear;}}
 static class MissionLedger {public static CreditCard equipped;public static CreditCard PaymentCard(Human h)=>equipped;}
 static class MissionLink {public static MissionIntent last;public static void Send(MissionIntent m)=>last=m;public static void Reply(Client c, StoreReceipt r)=>TitanStore.Receive(r);public static void Receive(StoreTraffic t,long s){}}
 class MissionIntent {public const int Purchase=8;public long Order,Card,Board;public string[] Offers;public int[] Counts;public int Action,Seed,Quote;}
 class StoreReceipt {public const int Inbound=1,Rejected=0,Delivered=2;public int Result;public string Message;public long Order;}
 static class AlienArms {
  public const string Sniper="Sniper",RifleAmmo="RifleAmmo",ArcPistol="p",ArcCarbine="r",ArcCell="cell";
  public const int ArcCellLimit=5;
  public static bool FailChild;
  public static bool PackArcCells(DynamicThing root,int count,List<DynamicThing> made){
   if(root.PrefabName!=ArcCell || count is <1 or >ArcCellLimit)return false;
   for(int i=1;i<ArcCellLimit;i++)root.Slots.Add(new Slot{Parent=root});
   for(int i=1;i<count;i++){
    var child=new Item{PrefabName=ArcCell};
    OnServer.created.Add(child);made.Add(child);
    if(FailChild && i==2)return false;
    child.ParentSlot=root.Slots[i-1];
    child.ParentSlot.content=child;
   }
   return true;
  }
  public static bool VerifyArcCells(DynamicThing root,int count)=>
   root.PrefabName==ArcCell && root.Slots.Count(s=>s.Get()!=null)==count-1 &&
   root.Slots.All(s=>s.Get()==null || s.Get().PrefabName==ArcCell);
 }
 static class ExpeditionGear {public const string Suit="Suit",Helmet="Helmet",Battery="Battery";public static void Prepare(DynamicThing t){}}
 static class SentryKit {public const string KitName="Kit",GuardKit="ItemKrakenGuardKit",StripKit="ItemKrakenShockStripKit";}
 static class GuardAmmo {public const string Id="ItemKrakenGuardRounds";public const int Batch=25;}
 static class MissionBoard {public const string SurveyId="Survey";}
 static class PickupSignal {public const string Id="Pickup";}
 static class SurveyDish {public static bool FitCell(Beacon b)=>true;}
 static class TradeCatalog {
  public record Offer(string Id,string Name,string PrefabName,int Cost,float Quantity=1){public Item Prefab=new(){PrefabName=PrefabName};}
  public static Offer imported=new("Metal","Metal","Metal",50,7);
  public static Offer Find(string id)=>id==imported.Id?imported:null;
  public static void Reset(){}
  public static int StackSize(Offer o)=>o.Id=="Metal"?10:o.PrefabName==GuardAmmo.Id?100:o.Quantity==10?50:1;
  public static bool SetUnits(Offer o,DynamicThing d,int c){
   if(o.PrefabName==AlienArms.ArcCell)return false;
   ((Item)d).GetQuantity=c;return true;
  }
  public static Action callback;
  public static bool TryCreate(Offer o,Slot s,out DynamicThing d,List<DynamicThing> made){
   d=o.PrefabName==AuroraDrive.Id?new Jetpack():o.PrefabName==AuroraUniform.Id?new Assets.Scripts.Objects.Clothing.Uniform():new Item();
   d.PrefabName=o.PrefabName;d.ParentSlot=s;s.content=d;made.Add(d);OnServer.created.Add(d);callback?.Invoke();return true;
  }
 }
}
