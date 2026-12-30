global using UnityEngine;
global using UnityEngine.UI;
global using Assets.Scripts;
global using Assets.Scripts.Inventory;
global using Assets.Scripts.Objects.Weapons;
using Q=System.Numerics.Quaternion;

// Controlled client with one hand, a second observer camera and a HUD.
namespace UnityEngine
{
    class Object
    {
        bool destroyed;
        public static implicit operator bool(Object o)=>o!=null && !o.destroyed;
        internal static void Destroy(Object o)=>o.destroyed=true;
    }
    class Parts:Object
    {
        internal Object[] parts=[];
        internal T[] GetComponentsInChildren<T>(bool includeInactive)=>parts.OfType<T>().ToArray();
    }
    class GameObject:Parts
    {
        internal int lookups;
        internal T GetComponent<T>() where T:class {lookups++;return parts.FirstOrDefault() as T;}
    }
    class Renderer:Object { internal bool forceRenderingOff; }
    readonly record struct Quaternion(Q Value)
    {
        internal static Quaternion Euler(float x,float y,float z)=>
            new(Q.CreateFromYawPitchRoll(y*Mathf.Deg2Rad,x*Mathf.Deg2Rad,z*Mathf.Deg2Rad));
        public static Quaternion operator *(Quaternion a,Quaternion b)=>new(a.Value*b.Value);
    }
    readonly record struct Vector3(float x,float y,float z);
    readonly record struct Ray(Vector3 direction);
    class Transform {
        internal Quaternion localRotation=Quaternion.Euler(11,25,2);
        internal Vector3 forward=>new(0,0,1);
    }
    class Camera:Object
    {
        internal bool orthographic,isActiveAndEnabled=true;
        internal float fieldOfView;
        internal readonly Transform transform=new();
        internal Ray ViewportPointToRay(Vector3 uv){
            float half=MathF.Tan(fieldOfView*MathF.PI/360);
            float x=(uv.x*2-1)*half*Screen.width/Screen.height,y=(uv.y*2-1)*half;
            float z=1/MathF.Sqrt(1+x*x+y*y);
            return new(new(x*z,y*z,z));
        }
        internal static event Action<Camera> onPreCull,onPostRender;
        internal static int Listeners=>(onPreCull?.GetInvocationList().Length??0)+(onPostRender?.GetInvocationList().Length??0);
        internal void Begin()=>onPreCull?.Invoke(this);
        internal void End()=>onPostRender?.Invoke(this);
    }
    static class Mathf
    {
        internal const float PI=MathF.PI,Rad2Deg=180f/MathF.PI,Deg2Rad=MathF.PI/180f;
        internal static float Sin(float f)=>MathF.Sin(f);
        internal static float Round(float f)=>MathF.Round(f);
        internal static float Max(float a,float b)=>MathF.Max(a,b);
        internal static float Clamp01(float f)=>Math.Clamp(f,0f,1f);
        internal static float Atan(float f)=>MathF.Atan(f);
        internal static float Tan(float f)=>MathF.Tan(f);
        internal static float Sqrt(float f)=>MathF.Sqrt(f);
        internal static float Min(float a,float b)=>MathF.Min(a,b);
        internal static bool Approximately(float a,float b)=>MathF.Abs(a-b)<1e-5f;
        internal static float InverseLerp(float a,float b,float t)=>Math.Clamp((t-a)/(b-a),0,1);
        internal static float SmoothStep(float a,float b,float t){
            t=Math.Clamp(t,0,1);
            return a+(b-a)*t*t*(3-2*t);
        }
    }
    static class Time {internal static double timeAsDouble;}
    static class Cursor {internal static bool visible;}
    static class Screen {internal static int width=2560,height=1440;}
    static class Application {internal static bool isFocused=true;}
    enum EventType { Layout, Repaint }
    class Event {internal static Event current=new();internal EventType type;}
    readonly record struct Rect(float x,float y,float width,float height);
    readonly record struct Color32(byte r,byte g,byte b,byte a);
    readonly record struct Color(float r,float g,float b,float a) {
        internal static readonly Color black=new(0,0,0,1),white=new(1,1,1,1),original=new(1,0,1,1);
    }
    enum TextureFormat {RGBA32}
    enum HideFlags {HideAndDontSave}
    enum TextureWrapMode {Clamp}
    class Texture2D(int w,int h,TextureFormat format,bool mip):Object
    {
        internal static readonly Texture2D whiteTexture=new(1,1,TextureFormat.RGBA32,false);
        internal string name;
        internal HideFlags hideFlags;
        internal TextureWrapMode wrapMode;
        internal Color32[] pixels;
        internal void SetPixels32(Color32[] data){
            if(w!=h || data.Length!=w*h || format!=TextureFormat.RGBA32 || mip)throw new Exception("Invalid mask");
            pixels=data;
        }
        internal void Apply(bool update,bool release){}
    }
    static class GUI
    {
        internal static Color color=Color.original;
        internal static List<(Rect area,Texture2D texture)> calls=new();
        internal static void DrawTexture(Rect r,Texture2D t)=>calls.Add((r,t));
    }
}
namespace UnityEngine.UI {
    class Graphic:UnityEngine.Object {internal bool enabled=true;}
    class Image:Graphic {}
}
namespace Assets.Scripts
{
    enum GameState {Running,Disconnected}
    static class WorldManager {internal static bool IsGamePaused;}
    static class GameManager {internal static bool IsBatchMode;internal static GameState GameState;}
    enum KeyInputState { Game }
    static class KeyManager
    {
        internal static KeyInputState InputState;
        internal static bool press;
        internal static bool GetMouseDown(string key){bool hit=press;press=false;return hit && key=="Secondary";}
    }
    class CameraController:UnityEngine.Object
    {
        internal static CameraController Instance=new();
        internal static Camera CurrentCamera;
        internal static bool CinematicMode,IsThirdPerson;
        internal static float CameraSensitivity;
        internal Camera[] ControlledCameras;
    }
}
namespace Assets.Scripts.GridSystem {}
namespace Assets.Scripts.Util {static class ConsoleWindow {internal static bool IsOpen;}}
namespace Assets.Scripts.UI
{
    static class Stationpedia {internal static bool IsOpen;}
    static class InputWindowBase {internal static bool IsInputWindow;}
}
namespace Assets.Scripts.Inventory
{
    class Slot
    {
        internal ProjectileLauncher held;
        internal T Get<T>() where T:class=>held as T;
    }
    class InventoryManager:UnityEngine.Object
    {
        internal enum Mode {Normal,Inventory}
        internal static Mode CurrentMode;
        internal static InventoryManager Instance;
        internal static bool EnablePlayerKeys=true;
        internal static Slot ActiveHandSlot;
        internal bool InGameMenuOpen;
        internal GameObject UiCursor=new();
    }
}
namespace Assets.Scripts.Objects.Weapons
{
    class Cosmetics {internal Renderer BodyRenderer=new();}
    class Human:UnityEngine.Object
    {
        internal bool IsLocalPlayer=true,IsUnresponsive,IsSleeping,IsRagdoll;
        internal Cosmetics CosmeticsBehaviour=new();
    }
    class ProjectileLauncher:Parts
    {
        internal Human RootParentHuman=new();
        internal bool IsBeingDestroyed,IsBroken,Supported=true;
        internal string PrefabName="Sniper";
    }
}
namespace KrakenMare
{
    enum Firearm {Sidearm,SMG,Pump,Rifle,Arc,Storm}
    internal static partial class AlienArms
    {
        const string Sniper="Sniper";
        static bool OnTitan=true;
        static bool HasSupport(ProjectileLauncher gun)=>gun.Supported;
        static bool Weapon(ProjectileLauncher gun)=>gun && gun.PrefabName is Sniper or "Pistol" or "SMG" or "Shotgun" or "ArcPistol" or "ArcCarbine";
    }
}
