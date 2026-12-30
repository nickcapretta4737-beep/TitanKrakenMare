// Offline stand-ins for native damage, inventory, saves and LaunchPad transport.
// Rescue and bandage logic compile directly from runtime. Rendering is omitted.
global using Assets.Scripts;
global using Assets.Scripts.GridSystem;
global using Assets.Scripts.Inventory;
global using Assets.Scripts.Networking;
global using Assets.Scripts.Objects;
global using Assets.Scripts.Objects.Entities;
global using Assets.Scripts.Objects.Items;
global using Assets.Scripts.Serialization;
global using LaunchPadBooster.Networking;
global using UnityEngine;

namespace HarmonyLib {
 enum MethodType { Setter }
 class HarmonyPatch:Attribute {
  public HarmonyPatch(){}
  public HarmonyPatch(Type type,string name,MethodType method=default){}
 }
 class HarmonyPrefix:Attribute {}
 class HarmonyPostfix:Attribute {}
}
namespace UnityEngine {
 static class Time { public static float deltaTime; public static double timeAsDouble; }
 static class Application { public static bool isBatchMode; }
 static class Debug { public static void LogWarning(string message)=>throw new Exception(message); }
 static class Mathf {
  public static int CeilToInt(float v)=>(int)MathF.Ceiling(v);
  public static float Min(float a,float b)=>MathF.Min(a,b);
  public static int Max(int a,int b)=>Math.Max(a,b);
 }
 record struct Vector3(float x) {
  public float magnitude=>Math.Abs(x);
  public static Vector3 operator -(Vector3 a,Vector3 b)=>new(a.x-b.x);
  public static Vector3 operator /(Vector3 a,float b)=>new(a.x/b);
 }
 class Transform {
  public Vector3 position;
  public static implicit operator bool(Transform t)=>t!=null;
 }
}
namespace Assets.Scripts.GridSystem { enum GameState { Running,Paused } }
namespace Assets.Scripts {
 static class GameManager {
  public static bool RunSimulation=true,IsMainThread=true,IsBatchMode;
  public static GameState GameState=GameState.Running;
 }
 static class WorldManager {
  public static string CurrentWorldId="KrakenMare";
  public static bool IsGamePaused;
  public const int Seed=42;
  public static void ClearWorld(){}
 }
 static class OrbitalSimulation { public static void DeserializeSave(){} }
 static class Defines {
  public static class Sounds {public const int HemDroidRepairKitHash=1,HemDroidRepairKitFinishedHash=2,InjectorUse=3;}
 }
}
namespace Assets.Scripts.Util {
 static class AudioEvent {public static void Create(Thing thing,int sound){}}
}
namespace Assets.Scripts.Inventory {
 class InventoryManager { public static Human ParentHuman; public static Slot ActiveHandSlot; public float LastCompletedRatio; }
 static class CursorManager { public const float MaxInteractDistance=2; }
}
namespace Assets.Scripts.Objects {
 enum DamageUpdateType { Brute,Stun,Burn,Toxic,Hydration,Starvation,Radiation,Decay,Oxygen }
 enum ChangeDamageType { Set,Decrement }
 class DamageState {
  public bool Defend;
  public float MaxDamage=100,Brute,Stun,Burn,Toxic,Hydration,Starvation,Radiation,Decay,Oxygen;
  public float Total=>Math.Clamp(Brute+Burn+Toxic+Hydration+Starvation+Radiation+Decay+Oxygen,0,MaxDamage);
  public void Damage(ChangeDamageType change,float amount,DamageUpdateType type){
   if(Defend)return;
   var field=GetType().GetField(type.ToString());
   field.SetValue(this,change==ChangeDamageType.Set?amount:Math.Max(0,(float)field.GetValue(this)-amount));
  }
  public void HealAll(float amount){Brute=Stun=Burn=Toxic=Hydration=Starvation=Radiation=Decay=Oxygen=0;}
 }
 class Thing {
  public static readonly Dictionary<long,Thing> Registry=new();
  public long ReferenceId;
  public bool IsBeingDestroyed,IsCursor;
  public DamageState DamageState=new();
  public bool IsBroken=>DamageState.Total>=DamageState.MaxDamage;
  public static T Find<T>(long id) where T:Thing=>Registry.GetValueOrDefault(id) as T;
  public static implicit operator bool(Thing t)=>t!=null;
  public void OnDamageDestroyed(){}
  public class DelayedActionInstance(float duration) {
   public readonly float Duration=duration;
   public string ActionMessage,ExtendedMessage;
   public int ActionSoundHash,ActionCompleteSoundHash;
   public bool Success;
   public DelayedActionInstance Succeed(){Success=true;return this;}
   public DelayedActionInstance Fail()=>this;
  }
 }
 class Slot { public Thing Item;public Thing Get()=>Item; public enum Class { None,Tool } }
 enum MachineTier { TierOne,TierTwo }
 enum CastingAnimation { None }
 class DynamicThing:Thing {
  public string PrefabName;
  public MachineTier RecipeTier;
  public Slot.Class SlotType;
  public CastingAnimation CastAnimation;
  public Reagents.ReagentMixture CreatedReagentMixture;
  public static void ItemManufactured(){}
 }
 class Item:DynamicThing {
  public Slot ParentSlot;
  public object PaintableMaterial;
  public bool DeleteOnDestroyed,AllowSelfUse;
  public void OnUseSecondary(){}
 }
 class DuctTape:Item { public const int DuctTapeUsingHash=20,DuctTapeFinishedHash=21; }
 class Attack(Slot active,Slot other,Vector3 point,Thing target,float ratio,object context,bool alt,bool off) {
  public Thing SourceItem=>ActiveHand.Get();
  public Slot ActiveHand=active;
  public Thing DestinationThing=target;
  public float CompletedRatio=ratio;
  public object Context=>(other,point,context,alt,off);
 }
 static class OnServer { public static void Destroy(Thing item)=>item.IsBeingDestroyed=true; }
}
namespace Assets.Scripts.Objects.Entities {
 enum EntityState { Alive,Unconscious,Dead }
 class Entity:Thing { public EntityState State; public bool IsDead=>State==EntityState.Dead; }
 class Human:Entity {
  public static List<Human> AllHumans=new();
  public Brain OrganBrain;
  public List<Organ> Organs=new();
  public bool IsLocalPlayer,IsSleeping,IsRagdoll,IsArtificial;
  public float Oxygenation;
  public ulong OwnerClientId;
  public Vector3 CenterPosition;
  public Transform HeadBone;
  public List<Slot> Slots=[new(),new()];
  public Slot LeftHandSlot=>Slots[0];
  public Slot RightHandSlot=>Slots[1];
  public void DragInto(){}public void AttackWith(){}public void DisplayUnconsciousPrompt(){}
 }
 class Organ:Thing {public Entity ParentEntity;}
 class Brain:Organ {public bool IsOnline=true;public void SerializeSave(){}}
}
namespace Assets.Scripts.Objects.Items {
 class HealthInjector:Thing { public Human RootParentHuman;public Slot ParentSlot; }
 class Stackable:Item {
  public int MaxQuantity,Quantity;
  public bool DecrementQuantity(){
   if(--Quantity==0 && DeleteOnDestroyed)IsBeingDestroyed=true;
   return Quantity>0;
  }
 }
}
namespace Reagents {
 record Recipe(double silicon);
 record ReagentMixture(Recipe Cost);
}
namespace Assets.Scripts.Objects.Electrical {
 class ToolManufactory { public void PopulateDynamicThingsDict(){} }
}
namespace Assets.Scripts.Serialization {
 class ThingSaveData {}
 class BrainSaveData:ThingSaveData {public long ReferenceId,ParentReferenceId;public string LogicStack;}
 class XmlSaveLoad {
  public class Settings { public string Id=WorldManager.CurrentWorldId; }
  public class WorldData {
   public Settings WorldSetting=new();
   public List<ThingSaveData> Things=new();
   public List<ThingSaveData> GetThings()=>Things;
  }
 }
}
namespace Assets.Scripts.Networking {
 static class NetworkManager {public static bool IsClient;public static bool IsServer=>!IsClient;}
 enum ClientState { Ready,Offline }
 class Client {
  public ulong ClientId=20;
  public bool IsHost;
  public ClientState state;
  public static Client Find(long id)=>NetworkBase.Clients.Find(c=>c.ClientId==(ulong)id);
 }
 static class NetworkBase { public static List<Client> Clients=[new()]; }
 class AttackWithMessage {
  public long TargetId,AttackParentId;
  public int ActiveHandSlotId,OffHandSlotId;
  public void Process(){}
 }
}
namespace LaunchPadBooster.Networking {
 public interface INetworkMessage {}
 public class RocketBinaryWriter:BinaryWriter {
  public RocketBinaryWriter(Stream stream):base(stream){}
  public void WriteInt32(int n)=>Write(n);
  public void WriteInt64(long n)=>Write(n);
  public void WriteBoolean(bool b)=>Write(b);
 }
 public class RocketBinaryReader:BinaryReader {
  public RocketBinaryReader(Stream stream):base(stream){}
 }
 static class Transport {
  public static readonly List<KrakenMare.RescuePulse> Sent=new();
  public static void SendToClient(this KrakenMare.RescuePulse p,Client client)=>Sent.Add(p);
  public static void SendToHost(this KrakenMare.RescueRequest p)=>p.Process(20);
  public static void SendToHost(this KrakenMare.BandageRequest p)=>p.Process(20);
 }
}
namespace KrakenMare {
    static class Expeditions {internal static int Known; internal static bool Knows(int i)=>(Known&(1<<i))!=0;}
    static class ExpeditionState {internal const int Tissue=3,Physiology=0;}
 static class Titan {
  public const string Deep="KrakenMareDeep";
  public static bool IsWorld(string id)=>id is Deep or "KrakenMare";
 }
 static class AlienLink {
  public static bool Trusted(long sender,int seed,bool deep)=>sender==1 && seed==42 && !deep;
 }
 static class AlienWorldHit {
  public static Thing Trace(Human medic,Vector3 eye,Vector3 direction,ref float limit)=>null;
 }
 static class LightningRodPersistence {
  public static string Encode(string s)=>s;
  public static string Decode(string s)=>s;
 }
}
