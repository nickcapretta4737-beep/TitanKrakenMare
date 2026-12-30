using Assets.Scripts;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Items;
using HarmonyLib;

namespace KrakenMare;

[HarmonyPatch]
internal static class SurveyDish
{
    // Only supply power at the point of manufacture or purchase. Loading
    // a save, picking the unit up or fitting a used cell never refills it.
    [HarmonyPostfix,HarmonyPatch(typeof(DynamicThing),nameof(DynamicThing.ItemManufactured))]
    private static void Printed(DynamicThing __0)
    {
        if(GameManager.RunSimulation && __0 is Beacon beacon && beacon &&
            beacon.PrefabName==MissionBoard.SurveyId && Titan.IsWorld(WorldManager.CurrentWorldId))
            FitCell(beacon);
    }

    internal static bool FitCell(Beacon beacon)
    {
        var slot=beacon.BatterySlot;
        if(slot==null)return false;
        if(!slot.IsEmpty())return beacon.Battery && !beacon.Battery.IsEmpty;
        var cell=OnServer.Create<BatteryCell>("ItemBatteryCell",slot);
        if(!cell)return false;
        if(cell.ParentSlot!=slot || slot.Get()!=cell)
        {
            OnServer.Destroy(cell);
            return false;
        }
        cell.PowerStored=cell.PowerMaximum;
        return true;
    }

    private static bool AtSite(MissionState job,Beacon beacon) =>
        job is {Stage:1,Chip:0} && MissionControl.Jobs[job.Job].Site is {} site &&
        site.InRange(site.Offset(beacon.Position));

    private static string StartProblem(Beacon beacon)
    {
        if(beacon.ParentSlot!=null || beacon.IsBeingDragged)return "Place the beacon on dry ground first.";
        if(beacon.IsBroken)return "Repair the survey beacon first.";
        if(!beacon.Battery || beacon.Battery.IsBroken || beacon.Battery.IsEmpty)return "Fit a charged battery.";
        var host=MissionControl.State;
        if(host==null)return "Accept a survey at the mission computer.";
        bool found=AtSite(host,beacon);
        if(!found)
            foreach(var task in host.Parked)
                if(AtSite(task,beacon)){found=true;break;}
        if(!found)found=Blackout.AtHive(host,beacon.Position);
        if(!found)return "Place the beacon in an active survey area.";
        if(GameManager.RunSimulation && (!Titan.Read(out var front) ||
            !FieldSurvey.Grounded(beacon,front.SeaLevel)))return "Set the beacon upright on dry ground.";
        return null;
    }

    // Check the real panel interaction on the server as well as the local
    // prompt. A running unit can always be switched off.
    [HarmonyPrefix,HarmonyPatch(typeof(Thing),nameof(Thing.InteractWith))]
    private static bool Start(Thing __instance,Interactable __0,ref Thing.DelayedActionInstance __result)
    {
        if(__instance is not Beacon beacon || beacon.PrefabName!=MissionBoard.SurveyId ||
            __0?.Action!=InteractableType.OnOff || beacon.OnOff || StartProblem(beacon) is not {} reason)
            return true;
        __result=new Thing.DelayedActionInstance{ActionMessage="Start Scan"}.Fail(reason);
        return false;
    }

    // Several contracts can record at once, with a separate instrument at each site.
    internal static bool Running(Beacon item)
    {
        var s=MissionControl.State;
        return s!=null && item && (s.Scanning(item.ReferenceId) || s.Blackout.Recording && s.Blackout.Scanner==item.ReferenceId) && !item.IsBeingDestroyed && !item.IsBeingDragged &&
            item.ParentSlot==null && item.OnOff && item.Powered && !item.IsBroken;
    }

    // Keep the native switch, battery check and network interaction on the
    // physical button. These two labels are for the cursor and slot menus.
    [HarmonyPostfix,HarmonyPatch(typeof(Thing),nameof(Thing.GetContextualName))]
    private static void Label(Thing __instance,Interactable __0,ref string __result)
    {
        if(__0?.Action==InteractableType.OnOff && __instance is Beacon b && b.PrefabName==MissionBoard.SurveyId)
            __result=b.OnOff?"Pause Scan":"Start Scan";
    }

    [HarmonyPostfix,HarmonyPatch(typeof(Interactable),nameof(Interactable.DisplayName),MethodType.Getter)]
    private static void Button(Interactable __instance,ref string __result)
    {
        if(__instance.Action==InteractableType.OnOff && __instance.Parent is Beacon b && b.PrefabName==MissionBoard.SurveyId)
            __result=b.OnOff?"Pause Scan":"Start Scan";
    }
}
