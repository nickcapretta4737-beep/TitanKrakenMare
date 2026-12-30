namespace KrakenMare;
static class AlienNoise {
    public const int Gun=132;
    public static int Reports;
    public static void Report(Vector3 point,int range){if(range==Gun)Reports++;}
}
enum GameState { Running }
enum EntityState { Alive }
static class GameManager { public static bool RunSimulation=true; public static GameState GameState; }
static class NetworkManager { public static bool IsClient; }
static class Time { public static double timeAsDouble; public static int frameCount; }
static class WorldManager { public static bool IsGamePaused; public static string CurrentWorldId="KrakenMare"; }
static class OrbitalSimulation { public static object System=new(); }
struct Front { public float SeaLevel; }
static class Titan {
    public static bool IsWorld(string id) => id is "KrakenMare" or "KrakenMareDeep";
    public static bool Ready;
    public static bool Read(out Front front){front=default;return Ready;}
}
struct Vector3 {
    public float x,y,z;
    public static Vector3 right=>new(){x=1};
    public static Vector3 up=>new(){y=1};
    public Vector3 normalized=>this*(1/MathF.Sqrt(sqrMagnitude));
    public float sqrMagnitude=>x*x+y*y+z*z;
    public static Vector3 Cross(Vector3 a,Vector3 b)=>new(){x=a.y*b.z-a.z*b.y,y=a.z*b.x-a.x*b.z,z=a.x*b.y-a.y*b.x};
    public static Vector3 operator*(Vector3 a,float k)=>new(){x=a.x*k,y=a.y*k,z=a.z*k};
    public static Vector3 operator*(float k,Vector3 a)=>a*k;
    public static Vector3 operator+(Vector3 a,Vector3 b)=>new(){x=a.x+b.x,y=a.y+b.y,z=a.z+b.z};
    public static Vector3 operator-(Vector3 a,Vector3 b)=>a+b*(-1);
}
static class Mathf {
    public const float Infinity=float.PositiveInfinity,Deg2Rad=MathF.PI/180;
    public static float Cos(float x)=>MathF.Cos(x);
    public static float Sin(float x)=>MathF.Sin(x);
    public static float Abs(float x)=>MathF.Abs(x);
    public static float Sqrt(float x)=>MathF.Sqrt(x);
    public static int RoundToInt(float x)=>(int)MathF.Round(x);
    public static int Clamp(int x,int a,int b)=>Math.Clamp(x,a,b);
    public static int Min(int a,int b)=>Math.Min(a,b);
}
struct Quaternion {public static Quaternion identity=>default;}
class Slot {
    public enum Class { None, Battery }
    public Class Type;
    public Thing Parent;
    public Item item;
    public bool IsLocked;
    public Item Get()=>item;
    public T Get<T>() where T:Item=>item as T;
    public bool IsEmpty()=>!item;
    public void PlaySlotEnterUiSound(){}
    public static bool AllowMove(DynamicThing item,Slot s)=>!s.IsLocked && !s.item && !OnServer.Fail;
    public static bool AllowSwap(Slot s,Item i)=>!s.IsLocked;
    public static bool AllowSwap(Slot s,Slot d)=>!s.IsLocked && !d.IsLocked;
}
class Thing {
    static Dictionary<long,Thing> all=new();
    public static Thing Find(long id)=>all.GetValueOrDefault(id);
    public long ReferenceId;
    public Thing(){ReferenceId=all.Count+1;all.Add(ReferenceId,this);}
    public static implicit operator bool(Thing t)=>t!=null;
    public bool IsBeingDestroyed,IsBroken,IsBeingDragged;
    public bool HasOccupiedSlot=>Slots.Exists(s=>!s.IsEmpty());
    public Vector3 position;
    public string PrefabName;
    public Slot ParentSlot;
    public Human RootParentHuman=>this as Human ?? ParentSlot?.Parent.RootParentHuman;
    public List<Slot> Slots=new();
    public Slot Add(Item item=null){var slot=new Slot{Parent=this};Slots.Add(slot);if(item)OnServer.MoveToSlot(item,slot);return slot;}
}
static class Debug {public static void LogWarning(string message){}}
class DynamicThing:Thing { public Vector3 CenterPosition; }
static class SentryKit {public const string GuardName="StructureKrakenGuard";}
class Device:Thing {
    public bool IsCursor;
    public bool IsStructureCompleted=true, Powered=true, OnOff=true;
}
class Item:DynamicThing {}
class Stackable:Item {
    public int Quantity;
    public Stackable DamageState=>this;
    public void Copy(Stackable other){}
    public (bool IsSet,int Index) CustomColor;
    public int RemoveQuantity(int n){int k=Math.Min(n,Quantity);Quantity-=k;if(Quantity<=0)OnServer.Destroy(this);return k;}
    public void SetQuantity(int q)=>Quantity=Math.Min(50,q);
    public bool DecrementQuantity(){RemoveQuantity(1);return Quantity>0;}
}
class BatteryCell:Item {
    public BatteryCell(){for(int i=0;i<4;i++)Add().Type=Slot.Class.Battery;}
    public void UpdateBatteryState(){}
    public float PowerStored, PowerMaximum=180000;
    public float PowerRatio=>PowerStored/PowerMaximum;
    public byte CurrentPowerPercentage;
}
class ProjectileLauncher:Item {
    public bool SupressFire; public float CooldownSeconds=.32f;
    public ProjectileLauncher(){Add();}
}
class Human:Thing {
    public EntityState State;
    public bool IsLocalPlayer=true,IsDead,IsSleeping,IsRagdoll;
    public Thing HeadBone;
    public Vector3 CenterPosition;
    public Slot LeftHandSlot,RightHandSlot;
    public Item Bag=new();
    public Human(){LeftHandSlot=Add(); RightHandSlot=Add();Add(Bag);}
}
static class OnServer {
    public static bool Fail;
    public static T Create<T>(string name,Vector3 p,Quaternion q) where T:Item,new()=>new(){PrefabName=name};
    public static void SetCustomColor(Item i,int n){}
    public static int RejectMove;
    public static void MoveToWorld(DynamicThing i){if(i.ParentSlot!=null)i.ParentSlot.item=null;i.ParentSlot=null;}
    public static void MoveToSlot(DynamicThing i,Slot s){
        if(RejectMove>0 && --RejectMove==0)return;
        MoveToWorld(i);s.item=(Item)i;i.ParentSlot=s;
    }
    public static void SwapSlots(Slot a,Slot b){var i=a.Get();MoveToWorld(i);MoveToSlot(b.Get(),a);MoveToSlot(i,b);}
    public static void Destroy(Item i){i.IsBeingDestroyed=true;MoveToWorld(i);}
}
static class AlienLink {
    public static void Splash(Vector3 p,Vector3 r){}
    public static void Arc(Vector3 o,Vector3 p,bool h,long i){}
}
static class AlienTracers {
    public static int Points;
    public static void Send(long id,Vector3 o,Vector3[] e,int n)=>Points=n;
}
class AlienHunter {}
internal static partial class AlienDirector {
    public static object world=OrbitalSimulation.System;
    public static int Damage;
    public static float Range;
    public static bool Head;
    static AlienHunter animal=new();
    static ContactPoint FindImpact(Human h,Vector3 o,Vector3 d,float r,float s)=>
        new(){Hunter=animal,Head=Head,Distance=Range,Ray=d};
    static void WoundHunter(AlienHunter h,Vector3 p,Vector3 d,bool head,float power,long shooter)=>Damage+=500-AlienRules.Wound(500,head,power);
    static void DamageTarget(Thing t,Human h,Vector3 p,float m){}
    static void ChainArc(long id,bool heavy,Vector3 o,Vector3 p,Vector3 dir,AlienHunter h,bool head,float sea,long shooter)=>WoundHunter(h,p,dir,head,ArcPower(heavy),shooter);
    static void Warn(Exception e)=>throw e;
}
internal static partial class AlienArms {
    static Item Pack(Human h)=>h.Bag;
    static double nextAuto;
    struct FlashStub {public void Forget(){}}
    static FlashStub Flash(ProjectileLauncher gun)=>default;
}
