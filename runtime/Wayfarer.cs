using System;
using Assets.Scripts;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Networking;
using Assets.Scripts.Networks;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Electrical;
using Assets.Scripts.Objects.Pipes;
using HarmonyLib;
using UnityEngine;

namespace KrakenMare;

// The computer chooses one physical dish. A closer build, a second board or
// a change of tracked job must never move the load to a different circuit.
[HarmonyPatch]
internal static class Wayfarer
{
    private sealed class Binding
    {
        internal readonly SatelliteDish Dish;
        internal readonly WayfarerState Link;
        internal Binding(SatelliteDish dish,WayfarerState link){ Dish=dish; Link=link; }
    }
    private static volatile Binding active;
    internal static void Reset()=>active=null;

    internal static bool Installed(SatelliteDish dish)=>dish && dish.ReferenceId>0 && !dish.IsCursor &&
        !dish.IsBeingDestroyed && dish.IsStructureCompleted && dish.GridController==GridController.World &&
        WorldManager.HasGravityAtHeight(dish.Position.y);

    internal static void Act(MissionState state,int action,Vector3 origin)
    {
        var link=state.Link;
        lock(link){
            if(state.StoryJob==0 || link.Complete)return;
            if(action==WayfarerState.Disconnect && link.Armed){
                Reset();
                link.Pause();
            }
            else if(action==WayfarerState.Connect && !link.Armed){
                SatelliteDish selected=null;
                float closest=WayfarerState.Range*WayfarerState.Range;
                foreach(var device in Device.AllDevices.Active()){
                    if(device is not SatelliteDish dish || !Installed(dish) || dish.IsBroken)continue;
                    float distance=(dish.Position-origin).sqrMagnitude;
                    if(!(distance<=closest) || distance==closest && selected && selected.ReferenceId<dish.ReferenceId)continue;
                    selected=dish;
                    closest=distance;
                }
                if(!selected){
                    link.Status=$"No intact dish found. Build or repair one within {WayfarerState.Range} m of this computer.";
                    return;
                }
                link.Bind(selected.ReferenceId);
            }
            else return;
            state.Serial++;
        }
        Poll(state);
    }

    private static string Blocked(SatelliteDish dish)
    {
        if(dish.IsBroken || dish.IsBeingDestroyed || !dish.IsStructureCompleted)return "Repair the linked dish.";
        if(!dish.OnOff)return "Switch the linked dish on.";
        if(!dish.CanRotate() || dish.Error!=0)return "Check dish power, wiring and available grid capacity.";
        if(dish.RotatableBehaviour==null || dish.RotatableBehaviour.IsMoving)return "Waiting for the dish to stop moving.";
        if(!WayfarerState.Aligned(dish.Horizontal*dish.MaximumHorizontal,dish.Vertical*dish.MaximumVertical))
            return "Aim both dials at the target to transmit.";
        if(dish.Setting is <=0 or >50000)return "Choose a valid transmit power on the dish.";
        // A scan can cost exactly the idle wattage on some settings.
        if(dish.InterrogatingContact is {Contacted:false})return "Waiting for trader contact to finish.";
        var scans=dish.DishScannedContacts?.ScannedContactData;
        if(scans!=null)
            for(int i=scans.Count-1;i>=0;i--)
                if(scans[i] is {CurrentTimeTillResolve:>0})return "Waiting for the dish to finish scanning.";
        return null;
    }

    internal static void Poll(MissionState state)
    {
        var link=state.Link;
        lock(link){
            if(!link.Armed || state.StoryJob==0){
                Reset();
                if(link.Pay())state.Serial++;
                return;
            }
            if(!Thing.TryFind<SatelliteDish>(link.DishId,out var dish) || !Installed(dish)){
                Reset();
                link.Watts=link.Horizontal=link.Vertical=0;
                link.Status="Linked dish unavailable. Pause and relink to use a replacement.";
                return;
            }
            link.Horizontal=(float)(dish.Horizontal*dish.MaximumHorizontal);
            link.Vertical=(float)(dish.Vertical*dish.MaximumVertical);
            if(active?.Dish!=dish || active.Link!=link)active=new Binding(dish,link);
            string reason=Blocked(dish);
            if(reason!=null || dish.PowerCableNetwork==null)link.Watts=0;
            link.Status=reason ?? (link.Watts>0 ? $"Transmitting from X {dish.Position.x:0}, Z {dish.Position.z:0}. Close this panel to keep working." :
                "Waiting for enough grid power. Check the cable or lower the setting.");
        }
    }

    // A grid solve reads GetUsedPower twice (calculate, then apply). Supply
    // the same extra demand to both reads. Outside the solve, UI/logic queries
    // cannot charge the ship. The solver handles providers, fuses and overloads.
    [ThreadStatic] private static Binding solving;
    [ThreadStatic] private static float watts,seconds;
    [ThreadStatic] private static int reads;

    [HarmonyPrefix,HarmonyPatch(typeof(CableNetwork),nameof(CableNetwork.OnPowerTick))]
    private static void Begin(CableNetwork __instance)
    {
        solving=null;
        var b=active;
        if(b==null || !b.Dish || !ReferenceEquals(__instance,b.Dish.PowerCableNetwork) ||
            !GameManager.RunSimulation || NetworkManager.IsClient || WorldManager.IsGamePaused ||
            GameManager.GameState!=GameState.Running || !Titan.IsWorld(WorldManager.CurrentWorldId) ||
            __instance.BeingDestroyed || !__instance.IsNetworkValid())return;
        lock(b.Link){
            if(active!=b || b.Link.DishId!=b.Dish.ReferenceId)return;
            b.Link.Watts=0;
            if(Blocked(b.Dish)!=null)return;
            seconds=GameManager.GameTickSpeedSeconds;
            watts=b.Link.Request(b.Dish.Setting,seconds);
            reads=0;
            if(watts>0)solving=b;
        }
    }

    [HarmonyPostfix,HarmonyPatch(typeof(SatelliteDish),nameof(SatelliteDish.GetUsedPower))]
    private static void Demand(SatelliteDish __instance,CableNetwork __0,ref float __result)
    {
        var b=solving;
        if(b==null || !ReferenceEquals(__instance,b.Dish) ||
            !ReferenceEquals(__0,__instance.PowerCableNetwork) || !(__result>0) || __result!=__instance.UsedPower)return;
        __result+=watts;
        reads++;
    }

    [HarmonyPostfix,HarmonyPatch(typeof(CableNetwork),nameof(CableNetwork.OnPowerTick))]
    private static void End(CableNetwork __instance)
    {
        var b=solving;
        solving=null;
        if(b==null || reads<2 || !(__instance.PotentialLoad>__instance.RequiredLoad) ||
            !(__instance.CurrentLoad>=watts) || !b.Dish || !ReferenceEquals(__instance,b.Dish.PowerCableNetwork))return;
        lock(b.Link){
            if(active==b && b.Link.DishId==b.Dish.ReferenceId)b.Link.Delivered(watts,seconds);
        }
    }
}
