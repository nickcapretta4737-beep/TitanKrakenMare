using Assets.Scripts.GridSystem;
using Assets.Scripts.Networks;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Pipes;
using UnityEngine;

namespace HarmonyLib {
    public sealed class HarmonyPatch:Attribute {
        public HarmonyPatch(){}
        public HarmonyPatch(Type type,string name){}
    }
    public sealed class HarmonyPrefix:Attribute {}
    public sealed class HarmonyPostfix:Attribute {}
}
namespace UnityEngine {
    public static class Time {public static float unscaledTime;}
    public record struct Vector3(float x,float y,float z) {
        public float sqrMagnitude=>x*x+y*y+z*z;
        public static Vector3 operator -(Vector3 a,Vector3 b)=>new(a.x-b.x,a.y-b.y,a.z-b.z);
    }
}
namespace Assets.Scripts.GridSystem {
    public enum GameState {Running,Loading}
    public class GridController {public static readonly GridController World=new();}
}
namespace Assets.Scripts {
    public static class GameManager {
        public static bool RunSimulation=true;
        public static GameState GameState=GameState.Running;
        public static float GameTickSpeedSeconds=.5f;
    }
    public static class WorldManager {
        public static string CurrentWorldId="Titan";
        public static bool IsGamePaused;
        public static bool HasGravityAtHeight(float height)=>height<1500;
    }
}
namespace Assets.Scripts.Networking {
    public static class NetworkManager {public static bool IsClient;}
    public class RocketBinaryReader(Stream s):BinaryReader(s){}
    public class RocketBinaryWriter(Stream s):BinaryWriter(s){
        public void WriteInt32(int i)=>Write(i);
        public void WriteInt64(long i)=>Write(i);
        public void WriteBoolean(bool b)=>Write(b);
        public void WriteString(string text)=>Write(text);
    }
}
namespace Assets.Scripts.Networks {
    public class CableNetwork {
        public bool Valid=true,BeingDestroyed;
        public float PotentialLoad,RequiredLoad,CurrentLoad;
        public bool IsNetworkValid()=>Valid;
        public void OnPowerTick(){}
    }
}
namespace Assets.Scripts.Objects {
    public class Thing {
        public long ReferenceId;
        public Vector3 Position;
        public GridController GridController=GridController.World;
        public bool IsCursor,IsBeingDestroyed,IsBroken;
        public static implicit operator bool(Thing thing)=>thing!=null;
        public static bool TryFind<T>(long id,out T found) where T:Thing {
            found=Device.AllDevices.OfType<T>().FirstOrDefault(t=>t.ReferenceId==id);
            return found!=null;
        }
    }
}
namespace Assets.Scripts.Objects.Pipes {
    public class Device:Thing {
        public class Pool:List<Device>{public int Searches;public IEnumerable<Device> Active(){Searches++;return this;}}
        public static readonly Pool AllDevices=new();
        public bool IsStructureCompleted=true,OnOff=true,Powered=true;
        public int Error;
        public CableNetwork PowerCableNetwork=new();
        public float UsedPower=50;
    }
}
namespace Assets.Scripts.Objects.Electrical {
    public class SatelliteDish:Device {
        public class Rotator {public bool IsMoving;}
        public class Contact {public bool Contacted;public float CurrentTimeTillResolve;}
        public class Scans {public List<Contact> ScannedContactData=new();}
        public readonly Rotator RotatableBehaviour=new();
        public readonly Scans DishScannedContacts=new();
        public Contact InterrogatingContact;
        public int Setting=7500;
        public double Horizontal=120d/360,MaximumHorizontal=360,Vertical=40d/90,MaximumVertical=90;
        public bool CanRotate()=>Powered && OnOff && IsStructureCompleted;
        public float GetUsedPower(CableNetwork network)=>UsedPower;
    }
}
namespace KrakenMare {
    internal static class Titan {internal static bool IsWorld(string id)=>id=="Titan";}
    internal static class MissionControl {internal const int AssignmentCount=300;}
    internal sealed class MissionState {
        internal int StoryJob,Serial;
        internal readonly WayfarerState Link=new();
    }
    internal static class MissionLedger {
        internal static int Crew=1,Credits,Payments;
        internal static int Award(int amount,int assignment){
            if(Crew>0){Credits+=amount; Payments++;}
            return Crew;
        }
    }
}
