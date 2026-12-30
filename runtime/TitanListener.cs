using Assets.Scripts;
using Assets.Scripts.Inventory;
using Assets.Scripts.UI.HelperHints;
using HarmonyLib;
using UnityEngine;

namespace KrakenMare;

// A choice on this receiver is deliberately separate from the crew's
// campaign. Never dismiss a shared objective, advance the ship or send an
// intent when a single player wants to be left alone.
[HarmonyPatch]
internal static class TitanListener
{
    private static ulong account;
    private static string worldId, key;
    private static int seed;
    private static float until;
    internal static bool Quiet { get; private set; }

    internal static void Reset()
    {
        worldId=key=null;
        Quiet=false;
        until=0;
    }

    internal static void Refresh()
    {
        if (GameManager.IsBatchMode || Application.isBatchMode) return;
        var human=InventoryManager.ParentHuman;
        if (!human || !human.IsLocalPlayer) return;
        string id=Assets.Scripts.Objects.World.CurrentId;
        if (key!=null && account==human.OwnerClientId && id==worldId && seed==WorldManager.Seed) return;
        account=human.OwnerClientId;
        seed=WorldManager.Seed;
        worldId=id;
        string session=string.IsNullOrEmpty(id)?WorldManager.CurrentWorldId+"."+seed:id;
        key=Titan.Id+".stormsOnly."+session+"."+account;
        Quiet=PlayerPrefs.GetInt(key,0)==1;
        until=0;
    }

    internal static void SetQuiet(bool value)
    {
        Refresh();
        if (key==null || !TitanModes.Story || Quiet==value) return;
        Quiet=value;
        PlayerPrefs.SetInt(key,value ? 1 : 0);
        PlayerPrefs.Save();
        until=Time.unscaledTime+3.5f;
    }

    // Only displayed following a deliberate change. No periodic reminders.
    internal static void Feedback()
    {
        if (Time.unscaledTime>=until) return;
        string text=Quiet?"Staying on Titan    /    Storm updates only":"Story resumed    /    Crew channel open";
        float w=Mathf.Min(430f,Screen.width*.90f);
        GUI.Box(new Rect((Screen.width-w)*.5f,Screen.height*.17f,w,35f),text);
    }

    private static bool Hidden(HelperHintViewModel hint) =>
        Quiet && Titan.IsWorld(WorldManager.CurrentWorldId) &&
        (hint.Id is BlackwaterMission.Home or BlackwaterMission.Computer or BlackwaterMission.Harvest);

    // Active is read both by the native text builder and its dirty check.
    // Keep evaluating objectives for the host and leave all other hints alone.
    [HarmonyPostfix,HarmonyPatch(typeof(HelperHintViewModel),nameof(HelperHintViewModel.Active),MethodType.Getter)]
    private static void HideHint(HelperHintViewModel __instance,ref bool __result)
    {
        if (__result && Hidden(__instance)) __result=false;
    }

    [HarmonyPrefix,HarmonyPatch(typeof(HelperHintViewModel),"PlaySounds")]
    private static bool AllowHintSound(HelperHintViewModel __instance) => !Hidden(__instance);
}
