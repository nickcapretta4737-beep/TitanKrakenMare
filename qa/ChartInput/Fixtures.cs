namespace NaniteConstruction
{
    internal static class NanitePlanner { internal static bool BlocksPlayerInput {get;set;} }
    internal static class NaniteHubPanel { internal static bool ModalOverlayOpen {get;set;} }
}
namespace UnityEngine
{
    public enum EventType { KeyDown,KeyUp,Repaint,Layout,Used }
    public enum KeyCode { None,M,A,F6,F8,F10,Backslash,Semicolon,Comma,Period,Quote,Keypad0,Keypad2,Keypad3 }
    public class Event
    {
        public EventType type,rawType;
        public KeyCode keyCode=KeyCode.M;
        public bool shift,alt,control,command;
    }
    public enum CursorLockMode { None,Locked,Confined }
    public static class Cursor
    {
        public static bool visible;
        public static CursorLockMode lockState=CursorLockMode.Locked;
    }
    public static class GUIUtility {public static int keyboardControl;}
    public static class GUI {public static string GetNameOfFocusedControl()=>"";}
    public static class Input {public static string compositionString="";}
    public static class Application {public static bool isFocused=true;}
    public static class Time {public static float unscaledTime;public static int frameCount;}
    public class Object {public static implicit operator bool(Object obj)=>obj!=null;}
    public class GameObject: Object
    {
        public object component;
        public T GetComponent<T>() where T:class=>component as T;
        public T GetComponentInParent<T>() where T:class=>component as T;
        public bool TryGetComponent<T>(out T found) where T:class=>(found=component as T)!=null;
    }
}
namespace UnityEngine.EventSystems
{
    public class EventSystem:UnityEngine.Object
    {
        public static EventSystem current=new();
        public GameObject currentSelectedGameObject;
    }
}
namespace UnityEngine.UI {public class InputField:UnityEngine.Object {public bool isFocused;}}
namespace TMPro {public class TMP_InputField:UnityEngine.Object {public bool isFocused;}}
namespace Assets.Scripts
{
    public enum KeyInputState { Game,Typing }
    public record KeyItem(UnityEngine.KeyCode Key);
    public static class KeyManager {
        public static KeyInputState InputState;
        public static bool IsMenuInputAllowed=true;
        public static List<KeyItem> AllKeys=new();
    }
}
namespace Assets.Scripts.Inventory
{
    public static class InventoryManager {public static bool EnablePlayerKeys=true;}
}
namespace Assets.Scripts.UI {}
namespace Assets.Scripts.Util {}
