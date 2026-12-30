global using Assets.Scripts.Objects;
global using Assets.Scripts.Objects.Items;
global using Assets.Scripts.Objects.Electrical;
global using Assets.Scripts.Objects.Entities;
global using Assets.Scripts.Networks;
global using Objects.Electrical;
global using KrakenMare;
namespace Assets.Scripts { static class GameManager { public static bool RunSimulation=true; } }
namespace Assets.Scripts.Genetics { class GeneCollection {} }
namespace Assets.Scripts.Networking { static class NetworkManager { public static bool IsClient; } }
namespace Assets.Scripts.Objects.Motherboards { enum LogicType { DispenseSlot } }
namespace Assets.Scripts.Networks { class CableNetwork { public List<object> DataDeviceList=new(); } }
namespace Assets.Scripts.Objects {
    class Slot {
        public int SlotIndex=2;
        public bool IsLocked;
        public Thing Parent;
        public DynamicThing Contents;
        public DynamicThing Get()=>Contents;
    }
    class Thing {
        static long id;
        public static implicit operator bool(Thing t)=>t!=null;
        public long ReferenceId=++id;
        public bool IsBeingDragged, IsBeingDestroyed, IsCursor, IsBroken, HasOccupiedSlot, IsLocked;
        public bool Powered=true, OnOff=true, IsStructureCompleted=true, Authorized=true;
        public bool IsAuthorized(Human buyer)=>Authorized;
        public int GridController;
        public List<Slot> Slots=new();
        public CableNetwork DataCableNetwork;
        public Slot Store(Item item) {
            var s=new Slot{Parent=this, Contents=item}; Slots.Add(s); item.ParentSlot=s; return s;
        }
    }
    class DynamicThing:Thing { public Slot ParentSlot; }
    interface IQuantity { float GetQuantity{get;} float GetMaxQuantity{get;} }
    class Item:DynamicThing,IQuantity {
        public float GetQuantity {get;set;}
        public float GetMaxQuantity=>100;
        public string PrefabName;
        public Action OnResize;
        public void SetQuantity(float n) { GetQuantity=n; var f=OnResize; OnResize=null; f?.Invoke(); }
    }
}
namespace Assets.Scripts.Objects.Entities { class Human:DynamicThing { public bool IsDead,IsUnresponsive; } }
namespace Assets.Scripts.Objects.Items {
    class Ingot:Item { }
    class Stackable:Item { public void SetQuantity(int n)=>base.SetQuantity(n); }
    class Plant:Stackable {
        public bool IsPlanted, IsDead;
        public List<Genetics.GeneCollection> StackedGeneCollections=new();
    }
}
namespace Assets.Scripts.Objects.Electrical {
    class VendingMachine:Thing {
        public int RequestedHash, Dispensing=-1;
        public static int StartIndex=2;
        public bool IsSlotTradable(Slot slot)=>true;
        public int GetLogicValue(Motherboards.LogicType t)=>Dispensing;
    }
}
namespace Objects.Electrical {
    class LandingPadDataPowerConnection:Thing { public Pad LandingPadCenter; }
    class Pad:Thing {
        public Pad LandingPadNetwork=>this;
        public List<Thing> StructureList=new();
    }
}
namespace UnityEngine {
    struct Vector3 { }
    struct Quaternion { public static Quaternion identity=>default; }
    static class Debug { public static void LogWarning(string message)=>Console.WriteLine(message); }
}
static class OnServer {
    public static Action<Item> Released;
    public static Item Failure;
    public static void MoveToWorld(Item i,UnityEngine.Vector3 p,UnityEngine.Quaternion q){
        i.ParentSlot.Contents=null; i.ParentSlot=null; Released?.Invoke(i);
    }
    public static void MoveToSlot(Item i,Slot s){i.ParentSlot=s;s.Contents=i;}
    public static Action<Item> BeforeRemoval;
    public static void Destroy(Item i){
        BeforeRemoval?.Invoke(i);
        i.IsBeingDestroyed=true;
        if(i==Failure)throw new Exception("destruction callback");
    }
}
namespace KrakenMare {
    class MissionState {
        public long Crate,WelcomeParcel;
        public int CountA,CountB;
        public string Note;
    }
    static class MissionControl { public class Contract {
        public int QtyA=6,QtyB=5;
        public string A="potatoes", B="iron", IdA="potato", IdB="iron";
    } }
    static class MissionLanding {
        public static Pad Deck=new();
        public static bool Clear=true;
        public static Pad CargoPad(MissionState s)=>Deck;
        public static bool OnTradingPad(MissionState s)=>true;
        public static bool TrySurplusSites(MissionState s,int count,List<UnityEngine.Vector3> sites){
            sites.Clear(); while(count-->0)sites.Add(default); return Clear;
        }
    }
}
