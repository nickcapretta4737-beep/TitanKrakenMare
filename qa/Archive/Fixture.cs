global using Assets.Scripts;
global using Assets.Scripts.Objects;
global using Assets.Scripts.Objects.Entities;
global using Assets.Scripts.Objects.Items;
global using Assets.Scripts.Objects.Pipes;
global using Assets.Scripts.Networking;
global using UnityEngine;
global using KrakenMare;

namespace UnityEngine
{
    internal abstract class Asset
    {
        public static implicit operator bool(Asset asset)=>asset is not null;
    }
    internal readonly record struct Vector3(float x,float y,float z)
    {
        internal float sqrMagnitude=>x*x+y*y+z*z;
        public static Vector3 operator -(Vector3 a,Vector3 b)=>new(a.x-b.x,a.y-b.y,a.z-b.z);
    }
    internal static class Mathf
    {
        internal const float Rad2Deg=180f/MathF.PI;
        internal static float Sqrt(float n)=>MathF.Sqrt(n);
        internal static float Atan2(float a,float b)=>MathF.Atan2(a,b);
        internal static int RoundToInt(float n)=>(int)MathF.Round(n);
    }
    internal enum EventType {Repaint}
    internal class Event {internal static readonly Event current=new();internal EventType type;}
    internal static class Cursor {internal static bool visible;}
    internal static class Screen {internal const int width=1920,height=1080;}
    internal record struct Rect(float x,float y,float width,float height);
    internal static class GUI {internal static void Box(Rect r,string s){}}
}
namespace HarmonyLib
{
    internal sealed class HarmonyPatch:Attribute
    {
        public HarmonyPatch(){}
        public HarmonyPatch(Type t,string name){}
    }
    internal sealed class HarmonyPostfix:Attribute {}
}
namespace Assets.Scripts
{
    internal static class GameManager {internal static bool RunSimulation=true;}
    internal static class CameraController {internal static bool CinematicMode;}
    internal static class GridController {internal static readonly object World=new();}
}
namespace Assets.Scripts.GridSystem {internal class GridStub{}}
namespace Assets.Scripts.Inventory
{
    internal static class InventoryManager {internal static Human ParentHuman;internal static bool ShowUi=true;}
}
namespace Assets.Scripts.Networking
{
    internal static class NetworkManager {internal static bool IsClient;}
    internal class RocketBinaryReader(Stream s):BinaryReader(s);
    internal class RocketBinaryWriter(Stream s):BinaryWriter(s)
    {
        public void WriteInt32(int n)=>Write(n);
        public void WriteString(string s)=>Write(s);
    }
    internal static class OnServer
    {
        internal enum Result {Success,Failed,Loose,WrongParent,WrongOccupant}
        internal static Result Mode;
        internal static Item Last;
        internal static int Calls;
        internal static T Create<T>(Item source,Slot hand) where T:Item
        {
            ++Calls;
            if(Mode==Result.Failed)return null;
            Last=new Item{PrefabName=source.PrefabName};
            if(Mode!=Result.Loose)hand.Put(Last);
            if(Mode==Result.WrongParent)Last.ParentSlot=null;
            if(Mode==Result.WrongOccupant)hand.Occupant=null;
            return Last as T;
        }
        internal static void Destroy(Thing t)
        {
            t.IsBeingDestroyed=true;
            if(t.ParentSlot?.Get()==t)t.ParentSlot.Put(null);
        }
    }
}
namespace Assets.Scripts.Objects
{
    internal class Thing:Asset
    {
        internal static readonly Dictionary<long,Thing> Index=new();
        internal Thing(){ReferenceId=Index.Count+1;Index[ReferenceId]=this;}
        internal long ReferenceId;
        internal bool IsCursor,IsBeingDragged,IsBeingDestroyed;
        internal string PrefabName;
        internal Slot ParentSlot;
        internal Human RootParentHuman=>ParentSlot?.Owner;
        internal static bool TryFind<T>(long id,out T found) where T:Thing
        {
            found=Index.GetValueOrDefault(id) as T;
            return found!=null;
        }
    }
    internal sealed class Slot(Human owner)
    {
        internal Human Owner=owner;
        internal Item Occupant;
        internal bool IsLocked;
        internal Item Get()=>Occupant;
        internal bool IsEmpty()=>Occupant==null;
        internal void Put(Item item){
            if(Occupant)Occupant.ParentSlot=null;
            Occupant=item;
            if(item)item.ParentSlot=this;
        }
        internal static bool AllowMove(Item item,Slot slot)=>item && slot.IsEmpty() && !slot.IsLocked;
    }
    internal static class Prefab
    {
        internal static bool Available=true;
        internal static T Find<T>(string id) where T:Item,new()=>Available?new T{PrefabName=id}:null;
    }
    internal class Device:Thing
    {
        internal class Pool:List<Device>{internal List<Device> Active()=>this;}
        internal static readonly Pool AllDevices=new();
        internal bool IsStructureCompleted=true, IsBroken,Powered=true,OnOff=true,HasOnOffState=true;
        internal int Error;
        internal object GridController=Assets.Scripts.GridController.World;
        internal Vector3 Position;
    }
}
namespace Assets.Scripts.Objects.Entities
{
    internal enum EntityState {Alive,Unconscious}
    internal sealed class Brain:Asset {internal bool IsOnline=true;}
    internal sealed class Human:Thing
    {
        internal static List<Human> AllHumans=new();
        internal bool IsDead,IsSleeping,IsLocalPlayer=true,Underwater;
        internal Brain OrganBrain=new();
        internal EntityState State;
        internal Vector3 CenterPosition;
        internal Slot LeftHandSlot,RightHandSlot,HelmetSlot;
        internal Human(){LeftHandSlot=new(this);RightHandSlot=new(this);HelmetSlot=new(this);}
    }
}
namespace Assets.Scripts.Objects.Items
{
    internal class Item:Thing {}
    internal class Stackable:Item
    {
        internal int Quantity;
        internal bool Fault,Partial;
        internal void SetQuantity(int n){
            if(Fault)throw new IOException("quantity rejected");
            if(Partial){Quantity=n+1;Partial=false;return;}
            Quantity=n;
        }
    }
    internal class Plant:Stackable {
        internal bool IsPlanted,IsDead;
        internal List<int> StackedGeneCollections=new();
    }
    internal class StackableLight:Stackable {internal float ActualLifetime;internal void Awake(){}}
}
namespace Assets.Scripts.Objects.Pipes
{
    internal class Centrifuge:Device {}
    internal class CombustionCentrifuge:Device {}
}
namespace KrakenMare
{
    internal static class LabBench {
        internal static bool IsReady(Vector3 origin,float range)=>Device.AllDevices.Any(d=>
            d.PrefabName=="StructureKrakenLab" && d.GridController==GridController.World && d.Powered &&
            d.OnOff && !d.IsBroken && d.IsStructureCompleted && d.Error==0 && (d.Position-origin).sqrMagnitude<=range*range);
    }
    internal sealed partial class MissionState {internal int StoryJob=6;}
    internal static class Titan {internal static double SurfaceTime;internal const int Rise=4;}
    internal static class Blackout {internal const string Heart="HiveHeart";}
    internal static class MissionControl {internal static MissionState State=new();}
    internal static class MissionBoard {internal static void ResetArchive(){}}
    internal static class Abyss
    {
        internal const string Core="Pelagos";
        internal static bool AtLab(Human h)=>h.Underwater;
        internal static bool HasEvidence(Human h)=>h.LeftHandSlot.Get()?.PrefabName==Core || h.RightHandSlot.Get()?.PrefabName==Core;
    }
    internal static class SitesPlan
    {
        internal static (float X,float Deck,float Z)[] Locations={(15,10,0),(114,17,50),(-70,20,-90)};
    }
    internal static class AlienArms {internal static bool Scoped;}
    internal static partial class AlienDirector
    {
        internal class Hunter {internal int Health;internal Vector3 Feet;}
        private static readonly Hunter[] animals=new Hunter[13];
    }
}
