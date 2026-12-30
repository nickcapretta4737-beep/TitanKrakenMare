using System;
using System.Collections.Generic;
using System.Reflection;
using Assets.Scripts;
using Assets.Scripts.Atmospherics;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Networking;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.Objects.Pipes;
using HarmonyLib;

namespace KrakenMare;

// Count production at the machine, independently of what is left in storage.
// Methane, dirty water and moving a starting supply between tanks earn no credit.
[HarmonyPatch]
internal static class WaterProduction
{
    private const double Target=2.0;
    private static readonly object Gate=new();
    private static volatile int session;
    private static int sequence;
    private static double litres;

    private static bool Host => GameManager.RunSimulation && !NetworkManager.IsClient &&
        Titan.IsWorld(WorldManager.CurrentWorldId) && GridController.World!=null;
    private static double LitresPerMole => Mole.MolarVolume(Chemistry.GasType.Water).ToDouble();

    // Save in litres of liquid equivalent. Invalidate measurements in flight
    // when switching contracts or restoring a different world.
    internal static double Progress
    {
        get { lock(Gate)return litres; }
        set
        {
            lock(Gate)
            {
                session=0;
                litres=double.IsFinite(value) ? Math.Min(Target,Math.Max(0,value)) : 0;
            }
        }
    }

    internal static void Reset() => Progress=0;
    internal static void Pause() { lock(Gate) session=0; }

    // The mission controller arms the meter only during the active objective.
    // No periodic world scan is needed, even if the crew has several outposts.
    internal static void Tick()
    {
        if(!Host || !TitanModes.Story)return;
        lock(Gate)
            if(session==0 && litres<Target)session=++sequence;
    }

    [HarmonyTargetMethods]
    private static IEnumerable<MethodBase> Machines()
    {
        yield return AccessTools.DeclaredMethod(typeof(IceCrusher),nameof(IceCrusher.OnAtmosphericTick));
        yield return AccessTools.DeclaredMethod(typeof(WaterPurifier),nameof(WaterPurifier.OnAtmosphericTick));
        yield return AccessTools.DeclaredMethod(typeof(H2CombustorMachine),nameof(H2CombustorMachine.OnAtmosphericTick));
        yield return AccessTools.DeclaredMethod(typeof(CombustorMachine),nameof(CombustorMachine.OnAtmosphericTick));
    }

    private struct Sample
    {
        internal int Session;
        internal Atmosphere Inlet,OtherInlet,Chamber,Outlet;
        internal double Before;

        // Use the same physical volumes on both sides of this one machine
        // tick. A shared inlet or return loop must be counted exactly once.
        private static double Water(Atmosphere a) => a==null ? 0 : a.BeingDestroyed ? double.NaN :
            a.GasMixture.Water.Quantity.ToDouble()+a.GasMixture.Steam.Quantity.ToDouble();

        internal double Moles => Water(Outlet) + Water(Chamber) +
            (Inlet==Outlet ? 0 : Water(Inlet)) +
            (OtherInlet==Outlet || OtherInlet==Inlet ? 0 : Water(OtherInlet));
    }

    [HarmonyPrefix]
    private static void Before(DeviceInputOutput __instance,out Sample __state)
    {
        __state=default;
        int current=session;
        if(current==0 || !Host || !__instance || __instance.IsCursor || __instance.IsBeingDestroyed ||
           !__instance.OnOff || !__instance.Powered || __instance.IsBroken || !__instance.IsStructureCompleted ||
           __instance.GridController!=GridController.World || !WorldManager.HasGravityAtHeight(__instance.Position.y))
            return;

        if(__instance is IceCrusher)
        {
            // The crusher has no water inlet. Its second outlet is the
            // one-way liquid discharge from ice smelted in its own chamber.
            __state.Outlet=__instance.OutputNetwork2?.Atmosphere;
        }
        else
        {
            // A purifier passes ordinary water through unchanged. A combustor
            // discharges the previous batch before burning the next one.
            // Balance all ports so only converted or synthesised H2O counts.
            __state.Inlet=__instance.InputNetwork?.Atmosphere;
            __state.Outlet=__instance.OutputNetwork?.Atmosphere;
            if(__instance is not WaterPurifier)
            {
                __state.Chamber=__instance.InternalAtmosphere;
                __state.OtherInlet=__instance.InputNetwork2?.Atmosphere;
                if(__state.Chamber==null)return;
            }
            if(__state.Inlet==null && __state.OtherInlet==null)return;
        }
        if(__state.Outlet==null)return;
        __state.Before=__state.Moles;
        __state.Session=current;
    }

    [HarmonyPostfix]
    private static void After(Sample __state)
    {
        if(__state.Session==0)return;
        double added=(__state.Moles-__state.Before)*LitresPerMole;
        if(!double.IsFinite(added) || added<1e-9)return;
        lock(Gate)
        {
            if(session!=__state.Session)return;
            litres+=added;
            if(litres>=Target-1e-8)
            {
                litres=Target;
                session=0;
            }
        }
    }

    // On demand only. A tank or pipe run can have many visible components
    // referencing the same atmosphere. Count liquid water in each volume once.
    private static double Stored()
    {
        var seen=new HashSet<Atmosphere>();
        double total=0;
        foreach(var thing in OcclusionManager.AllThings.Active())
        {
            if(thing is not (Pipe or Tank or DynamicGasCanister or GasCanister or WaterBottle) ||
               !thing || thing.IsCursor || thing.IsBeingDestroyed || thing.IsBroken)continue;
            var root=thing.RootParent;
            if(!root || root.IsCursor || root.IsBeingDestroyed || root.GridController!=GridController.World ||
               !WorldManager.HasGravityAtHeight(root.Position.y))continue;
            double quantity;
            if(thing is WaterBottle bottle)
                quantity=bottle.GetCurrentMoleCount().ToDouble();
            else
            {
                var volume=thing is Pipe pipe ? pipe.PipeNetwork?.Atmosphere : thing.InternalAtmosphere;
                if(volume==null || volume.BeingDestroyed || !seen.Add(volume))continue;
                quantity=volume.GasMixture.Water.Quantity.ToDouble();
            }
            if(!double.IsFinite(quantity) || quantity<=0)continue;
            total+=quantity*LitresPerMole;
            if(total>=Target-1e-8)return Target;
        }
        return total;
    }

    internal static bool BelowReserve() => Host && Stored()<Target;

    internal static bool Check(out string status)
    {
        status="Check in on Titan.";
        if(!Host)return false;
        double made=Progress,stored=Stored();
        // Round down so 1.999 L never appears to satisfy a 2 L threshold.
        status=$"Water made {Math.Floor(made*100)/100:F2}/2 L   •   Liquid stored {Math.Floor(stored*100)/100:F2}/2 L";
        return made>=Target && stored>=Target;
    }
}
