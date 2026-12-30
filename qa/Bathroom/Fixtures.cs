using Assets.Scripts.Atmospherics;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.Objects.Pipes;
using Assets.Scripts.GridSystem;

namespace HarmonyLib
{
    class HarmonyPatch:Attribute {public HarmonyPatch(){} public HarmonyPatch(Type t,string method){}}
    class HarmonyPostfix:Attribute {}
}
namespace UnityEngine {static class Debug{public static void LogWarning(string s)=>Console.WriteLine(s);}}
namespace KrakenMare
{
    static class Titan {public static bool IsWorld(string id)=>id=="KrakenMare";}
    static class AuroraUniform {public const string Id="UniformKrakenAurora";}
}
class DifficultySetting
{
    public static readonly DifficultySetting Current=new();
    public bool Sanitation=true;
}
static class WorldManager
{
    public static bool IsGamePaused;
    public static string CurrentWorldId="KrakenMare";
}
namespace Objects.Structures
{
    static class StructureToilet
    {
        public const float MINIMUM_USE_RATIO=.25f;
        public static readonly Quantity MolesUsed=new(50);
    }
}
namespace Assets.Scripts
{
    static class GameManager
    {
        public static GameState GameState=GameState.Running;
        public static bool RunSimulation=true;
    }
    static class ThreadedManager {public static bool IsThread;}
    static class AtmosphericsController{public static void HandleMainThreadEvents(){}}
}
namespace Assets.Scripts.GridSystem {enum GameState{Running,Paused}}
namespace Assets.Scripts.Networking {static class NetworkManager{public static bool IsClient;}}
namespace Assets.Scripts.Objects
{
    class Thing
    {
        public static implicit operator bool(Thing item)=>item!=null;
        public long ReferenceId=1;
        public Slot ParentSlot;
        public List<Slot> Slots=new();
        public bool IsBeingDestroyed,IsBeingDragged,IsCursor,IsBroken,IsOpen;
        public string PrefabName="";
        public Atmosphere InternalAtmosphere;
    }
    class Slot
    {
        public Thing Parent,Item;
        public Slot(Thing owner,Thing item)
        {
            Parent=owner;
            Item=item;
            item.ParentSlot=this;
            owner.Slots.Add(this);
        }
        public Thing Get()=>Item;
        public T Get<T>() where T:Thing=>Item as T;
    }
}
namespace Assets.Scripts.Objects.Pipes {static class Pipe {public enum ContentType{Liquid,Gas}}}
namespace Assets.Scripts.Objects.Items
{
    class GasCanister : Thing
    {
        public Pipe.ContentType CanisterContentType=Pipe.ContentType.Liquid;
        public double MaxPressure=10000;
    }
    class Stomach:Thing
    {
        public float GetWasteRatio()=>(float)(InternalAtmosphere.GasMixture.PollutedWater.Quantity.ToDouble()*.018/5);
    }
}
namespace Assets.Scripts.Objects.Entities
{
    enum EntityState{Alive,Dead}
    class Brain:Thing {public bool IsOnline=true;}
    class Human:Thing
    {
        public Brain OrganBrain=new();
        public Stomach OrganStomach=new();
        public bool IsLocalPlayer,IsSleeping;
        public ulong OwnerClientId=12;
        public EntityState State=EntityState.Alive;
        public Slot UniformSlot;
        public float SanitationRatio;
        public void UpdateSanitationRatio()=>SanitationRatio=OrganStomach.GetWasteRatio();
    }
}
namespace Assets.Scripts.Atmospherics
{
    static class AtmosphericsManager{public static void PlantLifeTick(){}}
    static class AtmosphereHelper
    {
        public enum AtmosphereMode{Thing,World}
        public static bool CanWriteAccess=>ThreadedManager.IsThread;
    }
    static class Chemistry {public enum GasType{Water,PollutedWater}}
    readonly record struct Quantity(double Value)
    {
        public double ToDouble()=>Value;
        public static Quantity operator +(Quantity a,Quantity b)=>new(a.Value+b.Value);
        public static bool operator >=(Quantity a,Quantity b)=>a.Value>=b.Value;
        public static bool operator <=(Quantity a,Quantity b)=>a.Value<=b.Value;
        public static bool operator >(Quantity a,Quantity b)=>a.Value>b.Value;
        public static bool operator <(Quantity a,Quantity b)=>a.Value<b.Value;
    }
    readonly record struct VolumeLitres(double Litres){public double ToDouble()=>Litres;}
    static class MoleQuantity{public static Quantity Zero=>new(0);}
    readonly record struct Mole(Chemistry.GasType Type,Quantity Quantity,Quantity Energy)
    {
        public bool IsValid=>Quantity.ToDouble()>=0;
    }
    static class IdealGas
    {
        public static double Pressure(double gas,double temperature,VolumeLitres space)=>gas*8.314*temperature/space.ToDouble();
    }
    // Approximate fixture values. The production code uses the game's volume,
    // pressure and temperature functions and its own combined thermal energy.
    record struct GasMixture(Mole Water,Mole PollutedWater,double Gas=0,double OtherLiquid=0)
    {
        public bool IsValid=>true;
        public double GetTotalMolesGasses=>Gas;
        public Quantity GetTotalMolesLiquids=>Water.Quantity+PollutedWater.Quantity+new Quantity(OtherLiquid);
        public VolumeLitres VolumeLiquids=>new(GetTotalMolesLiquids.ToDouble()*.018);
        public double Temperature=>300;
        public Mole Remove(Chemistry.GasType type,Quantity cost)
        {
            if(!AtmosphereHelper.CanWriteAccess || type!=Chemistry.GasType.Water)throw new Exception("wrong thread or input");
            double n=Water.Quantity.ToDouble(),e=Water.Energy.ToDouble(),q=cost.ToDouble(),heat=e*q/n;
            Water=new(type,new(n-q),new(e-heat));
            return new(type,cost,new(heat));
        }
        public Mole RemoveAll(Chemistry.GasType type)
        {
            if(!AtmosphereHelper.CanWriteAccess || type!=Chemistry.GasType.PollutedWater)throw new Exception("wrong thread or waste");
            var m=PollutedWater;PollutedWater=default;return m;
        }
        public void Add(Mole m)
        {
            if(!AtmosphereHelper.CanWriteAccess || m.Type!=Chemistry.GasType.PollutedWater)throw new Exception("wrong thread or output");
            PollutedWater=new(m.Type,PollutedWater.Quantity+m.Quantity,PollutedWater.Energy+m.Energy);
        }
    }
    class Atmosphere
    {
        public Thing Thing;
        public GasMixture GasMixture;
        public AtmosphereHelper.AtmosphereMode Mode=AtmosphereHelper.AtmosphereMode.Thing;
        public bool BeingDestroyed=false,IsAwaitingEvent;
        public VolumeLitres Volume=new(16);
        public double PressureGassesAndLiquids=101;
        public static VolumeLitres GetMinimumGasVolume(AtmosphereHelper.AtmosphereMode mode)=>new(.25);
    }
}
