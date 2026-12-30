using System;
using System.Reflection;
using Assets.Scripts;
using UnityEngine;
using UnityEngine.EventSystems;

namespace KrakenMare;

internal static class GuideBinding
{
    private static readonly KeyCode[] candidates={KeyCode.F6,KeyCode.F8,KeyCode.F10,KeyCode.Backslash,
        KeyCode.Semicolon,KeyCode.Comma,KeyCode.Period,KeyCode.Quote,KeyCode.Keypad0,KeyCode.Keypad2,KeyCode.Keypad3};
    internal static KeyCode Choose()
    {
        var keys=KeyManager.AllKeys;
        if(keys==null)return KeyCode.None;
        foreach(var key in candidates){
            bool assigned=false;
            foreach(var item in keys)
                if(item!=null && item.Key==key){assigned=true;break;}
            if(!assigned)return key;
        }
        return KeyCode.None;
    }
}

internal static class ChartShortcut
{
    private static ShortcutPress map;
    internal static void Reset() => map.Reset();
    internal static bool Toggle(Event evt, bool open) => map.Toggle(evt,open,KeyCode.M);
}

internal struct ShortcutPress
{
    private bool held, eligible;

    internal void Reset() => held = eligible = false;

    // Match a complete gameplay key press. A field can lose focus or a popup
    // can close before key-up. Leave both events alone for the field to use.
    internal bool Toggle(Event evt, bool open, KeyCode key)
    {
        if ((evt.type != EventType.KeyDown && evt.type != EventType.KeyUp) || evt.keyCode != key)
            return false;
        bool plain = !evt.alt && !evt.control && !evt.command;
        if (evt.type == EventType.KeyDown)
        {
            eligible = (!held || eligible) && !open && plain && FreeToOpen();
            held = true;
            return false;
        }
        bool allowed = eligible;
        Reset();
        return plain && (open || allowed && FreeToOpen());
    }

    private static bool FreeToOpen()=>!Cursor.visible && Cursor.lockState==CursorLockMode.Locked && FreeForClick();

    internal static bool FreeForClick()
    {
        if (!Application.isFocused ||
            GUIUtility.keyboardControl != 0 || !string.IsNullOrEmpty(Input.compositionString)) return false;
        var system = EventSystem.current;
        var selection = system ? system.currentSelectedGameObject : null;
        if (selection && (selection.GetComponentInParent<TMPro.TMP_InputField>() ||
                          selection.GetComponentInParent<UnityEngine.UI.InputField>())) return false;
        return !Swarm.OwnsInput();
    }

    // The optional swarm planner also uses M in its locked-cursor tool mode.
    // It leaves Stationeers in Game input. Bind its two flags on first use.
    private static class Swarm
    {
        private static readonly Func<bool> Planner = Bind("NanitePlanner", "BlocksPlayerInput");
        private static readonly Func<bool> Tablet = Bind("NaniteHubPanel", "ModalOverlayOpen");

        private static Func<bool> Bind(string type, string name)
        {
            try
            {
                foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
                {
                    if (assembly.IsDynamic) continue;
                    var getter = assembly.GetType("NaniteConstruction." + type, false)?
                        .GetProperty(name, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)?
                        .GetGetMethod(true);
                    if (getter != null) return Delegate.CreateDelegate(typeof(Func<bool>), getter, false) as Func<bool>;
                }
            }
            catch (Exception) { /* Other versions can omit the integration. */ }
            return null;
        }

        internal static bool OwnsInput()
        {
            try { return Planner?.Invoke() == true || Tablet?.Invoke() == true; }
            catch (Exception) { return false; }
        }
    }
}
