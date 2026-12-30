global using Assets.Scripts;
global using Assets.Scripts.Objects;
global using Assets.Scripts.Inventory;
global using Assets.Scripts.Objects.Entities;
global using Assets.Scripts.Objects.Weapons;

namespace HarmonyLib
{
    class HarmonyPatch:Attribute { public HarmonyPatch(Type t,string n){} }
    class HarmonyPostfix:Attribute {}
}
namespace Assets.Scripts.Serialization {}
namespace Assets.Scripts
{
    static class Time{internal static double timeAsDouble;}
    static class Settings{internal static bool SoundOn=true;}
    static class Application{internal static bool isBatchMode;}
    static class GameManager{internal static bool RunSimulation=true, IsBatchMode;}
    class CameraController:UnityEngine.Object
    {
        public static CameraController CurrentCamera=new();
        internal Transform transform=new();
    }
    static class MovementController{public const int ControlModeHash=1;}
    class Animator:UnityEngine.Object{
        internal bool enabled=true;
        internal int GetInteger(int hash)=>0;
    }
}
namespace Assets.Scripts.Inventory
{
    sealed class Slot
    {
        internal Transform Location;
        internal Thing Content;
        internal Thing Get()=>Content;
        internal bool IsEmpty()=>!Content;
        internal Slot Other;
    }
    static class InventoryManager{internal static Slot ActiveHandSlot;}
}
namespace Assets.Scripts.Objects
{
    class Thing:UnityEngine.Object
    {
        internal long ReferenceId;
        internal string PrefabName;
        internal bool IsBeingDestroyed;
    }
    enum InteractableType{Activate}
    class Interactable{internal InteractableType Action;internal int State;}
}
namespace Assets.Scripts.Objects.Entities
{
    class Human:Thing
    {
        internal bool IsLocalPlayer=true,IsUnresponsive,IsRagdoll,IsSleeping,IsOccluded,Grounded=true;
        internal Transform HeadBone=new(),AimIk=new(null,"Aim",Vector3.forward*10);
        internal Quaternion EntityRotation=Quaternion.identity;
        internal Vector3 CenterPosition;
        internal Animator Animator=new();
        internal Slot LeftHandSlot=new(), RightHandSlot=new();
        public bool IkShouldUseCameraLook()=>IsLocalPlayer;
    }
}
namespace Assets.Scripts.Objects.Weapons
{
    sealed class ProjectileLauncher:Thing
    {
        internal Vector3 LocalOffSetInHand,LocalRotationInHand;
        internal Transform transform;
        internal Human RootParentHuman;
        internal Slot ParentSlot;
        internal Slot[] Slots={new(){Content=new(){ReferenceId=1}}};
        internal void OnEnterInventory(){}
        internal void OnInteractableUpdated(){}
    }
}

namespace KrakenMare
{
    static class SpentCases
    {
        internal static void Schedule(ProjectileLauncher gun){}
        internal static void Draw(){}
        internal static void Clear(){}
    }
    internal static partial class AlienArms
    {
        class Timer{internal double NextRequest,ReloadUntil;}
        static readonly System.Runtime.CompilerServices.ConditionalWeakTable<ProjectileLauncher,Timer> timers=new();
        const string Pistol="Pistol",Smg="SMG",Shotgun="Shotgun",Sniper="Sniper",ArcPistol="ArcPistol",ArcCarbine="ArcCarbine";
        static bool Electric(string id)=>id is ArcPistol or ArcCarbine;
        static bool HasSupport(ProjectileLauncher gun)=>gun.PrefabName is not (Shotgun or Sniper) || gun.ParentSlot.Other.IsEmpty();
        static double ReloadTime(ProjectileLauncher gun)=>gun.PrefabName is Shotgun or Sniper ? 1.85 : 1.15;
        static bool Weapon(ProjectileLauncher gun)=>gun;
        static bool OnTitan=>true;
        static Slot OppositeHand(Slot slot)=>slot.Other;
        static Thing Loaded(ProjectileLauncher gun)=>gun.Slots[0].Get();
        static int reloadSound;
        static void PlayReloadSound(ProjectileLauncher gun,bool empty)=>reloadSound++;
        static class Scope{
            internal static float iron;
            internal static float IronSight(ProjectileLauncher gun)=>iron;
            internal static void Update(){}
            internal static void Reset()=>iron=0;
        }
    }
}
