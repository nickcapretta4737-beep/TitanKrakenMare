using System;
using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.Atmospherics;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Networking;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Entities;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.Objects.Pipes;
using HarmonyLib;
using Objects.Structures;
using UnityEngine;
using Gas = Assets.Scripts.Atmospherics.Chemistry.GasType;

namespace KrakenMare;

// One wearer, one flush in flight. Never enqueue independent additions and
// removals from cached main-thread readings. A canister could move between
// events or another sanitation item could already have emptied the stomach.
[HarmonyPatch]
internal static class AuroraBathroom
{
    private sealed class Request
    {
        internal Human Human;
        internal long Id;
        internal ulong Client;
        internal Stomach Organ;
        internal GasCanister Clean,Dirty;
        internal Slot In,Out;
        internal Action<string> Reply;
        internal string Result;
    }

    private static readonly Queue<Request> pending=new();
    private static volatile bool busy;
    internal static void Reset()
    {
        lock(pending){pending.Clear();busy=false;}
    }
    private static bool Host=>GameManager.RunSimulation && !NetworkManager.IsClient &&
        GameManager.GameState==GameState.Running && !WorldManager.IsGamePaused && Titan.IsWorld(WorldManager.CurrentWorldId);

    private static bool Fitted(GasCanister tank,Slot slot)=>tank && tank.ReferenceId>0 &&
        tank.ParentSlot==slot && slot.Get()==tank && !tank.IsCursor && !tank.IsBeingDestroyed &&
        !tank.IsBeingDragged && !tank.IsBroken && tank.CanisterContentType==Pipe.ContentType.Liquid;

    private static string Check(Request r)
    {
        var h=r.Human;
        if(!Host || !h || h.ReferenceId!=r.Id || h.OwnerClientId!=r.Client || h.IsBeingDestroyed ||
           h.State!=EntityState.Alive || h.IsSleeping || h.IsCursor ||
           (!h.IsLocalPlayer && (!h.OrganBrain || !h.OrganBrain.IsOnline)))return "Flush unavailable.";
        if(!r.Organ || h.OrganStomach!=r.Organ || r.Organ.IsBeingDestroyed ||
           !DifficultySetting.Current.Sanitation)return "Sanitation unavailable.";
        var uniform=h.UniformSlot?.Get();
        if(!uniform || uniform.PrefabName!=AuroraUniform.Id || uniform.IsBeingDestroyed ||
           uniform.IsBroken || uniform.ParentSlot!=h.UniformSlot || uniform.IsBeingDragged ||
           uniform.Slots is not {Count:>=2} || r.In?.Parent!=uniform || r.Out?.Parent!=uniform ||
           uniform.Slots[^2]!=r.In || uniform.Slots[^1]!=r.Out || r.In==r.Out)return "Equip the Aurora uniform.";
        if(!Fitted(r.Clean,r.In))return "Fit a clean water canister.";
        if(!Fitted(r.Dirty,r.Out))return "Fit a waste canister.";
        if(r.Clean.IsOpen || r.Dirty.IsOpen)return "Close both canister valves.";
        return null;
    }

    internal static string Use(Human human,Slot clean,Slot dirty,Action<string> reply)
    {
        if(!Host || !human || human.ReferenceId<=0)return "Flush unavailable.";
        lock(pending){
            foreach(var p in pending)
                if(p.Id==human.ReferenceId)return "Flush already requested.";
            var r=new Request{Human=human,Id=human.ReferenceId,Client=human.OwnerClientId,Organ=human.OrganStomach,
                In=clean,Out=dirty,Clean=clean?.Get<GasCanister>(),Dirty=dirty?.Get<GasCanister>(),Reply=reply};
            var reason=Check(r);
            if(reason!=null)return reason;
            pending.Enqueue(r);
            busy=true;
            return null;
        }
    }

    // Run after native sanitation actions have drained their queues, before
    // atmosphere workers cache the three resulting mixtures for the clients.
    [HarmonyPostfix,HarmonyPatch(typeof(AtmosphericsController),nameof(AtmosphericsController.HandleMainThreadEvents))]
    private static void FlushQueued()
    {
        if(!busy || !AtmosphereHelper.CanWriteAccess)return;
        lock(pending)foreach(var r in pending){
            if(r.Result!=null)continue;
            try{r.Result=Check(r)??Transfer(r);}
            catch(Exception ex){
                r.Result="Flush unavailable. Check the canisters.";
                Debug.LogWarning("Titan Aurora flush failed. "+ex.Message);
            }
        }
    }

    // PlantLifeTick follows the game's SwitchToMainThread, including on
    // dedicated hosts. Do not make a network or UI call on a worker.
    [HarmonyPostfix,HarmonyPatch(typeof(AtmosphericsManager),nameof(AtmosphericsManager.PlantLifeTick))]
    private static void SendResults()
    {
        if(!busy || ThreadedManager.IsThread)return;
        while(true){
            Request r;
            lock(pending){
                if(pending.Count==0){busy=false;return;}
                if(pending.Peek().Result==null)return;
                r=pending.Dequeue();
            }
            try{
                if(Host && r.Human && r.Human.ReferenceId==r.Id && r.Human.OwnerClientId==r.Client)
                    r.Reply?.Invoke(r.Result);
            }catch(Exception ex){Debug.LogWarning("Titan Aurora status unavailable. "+ex.Message);}
        }
    }

    private static bool Ready(Atmosphere cell,Thing owner)=>cell!=null &&
        cell.Mode==AtmosphereHelper.AtmosphereMode.Thing && cell.Thing==owner &&
        !cell.BeingDestroyed && !cell.IsAwaitingEvent && cell.GasMixture.IsValid;

    private static string Transfer(Request r)
    {
        var supply=r.Clean.InternalAtmosphere;
        var waste=r.Dirty.InternalAtmosphere;
        var stomach=r.Organ.InternalAtmosphere;
        if(!Ready(supply,r.Clean) || !Ready(waste,r.Dirty) || !Ready(stomach,r.Organ))
            return "Canisters busy. Try again.";
        if(!(r.Organ.GetWasteRatio()>StructureToilet.MINIMUM_USE_RATIO))return "Wait until waste exceeds 25%.";
        if(!(supply.PressureGassesAndLiquids<r.Clean.MaxPressure && waste.PressureGassesAndLiquids<r.Dirty.MaxPressure))
            return "Canister pressure too high.";

        // GasMixture and Mole are value types. Stage the exchange locally,
        // including the native toilet's conversion of the flush water and
        // the body's waste to polluted water at their combined energy.
        var fresh=supply.GasMixture;
        var body=stomach.GasMixture;
        var used=waste.GasMixture;
        if(fresh.GetTotalMolesLiquids.ToDouble()!=fresh.Water.Quantity.ToDouble())
            return "Clean canister needs pure liquid water.";
        if(used.GetTotalMolesLiquids.ToDouble()!=used.PollutedWater.Quantity.ToDouble())
            return "Use an empty or polluted water canister for waste.";
        var cost=StructureToilet.MolesUsed;
        if(!(fresh.Water.Quantity>=cost))return "Need 50 mol of clean water.";
        var water=fresh.Remove(Gas.Water,cost);
        var sewage=body.RemoveAll(Gas.PollutedWater);
        if(!water.IsValid || !sewage.IsValid || water.Quantity.ToDouble()!=cost.ToDouble() ||
           !(sewage.Quantity>MoleQuantity.Zero))return "No waste ready to flush.";
        var total=water.Quantity+sewage.Quantity;
        var energy=water.Energy+sewage.Energy;
        if(!double.IsFinite(total.ToDouble()) || !double.IsFinite(energy.ToDouble()))return "Invalid water supply.";
        used.Add(new Mole(Gas.PollutedWater,total,energy));
        double capacity=waste.Volume.ToDouble();
        double space=capacity-used.VolumeLiquids.ToDouble();
        // Stay below the native liquid pressure offset threshold. Account for
        // vapour already in the tank being compressed as the liquid arrives.
        if(!double.IsFinite(space) || space<=Atmosphere.GetMinimumGasVolume(waste.Mode).ToDouble()+.01 ||
           space<capacity*.02)return "Empty the waste canister.";
        var pressure=IdealGas.Pressure(used.GetTotalMolesGasses,used.Temperature,new VolumeLitres(space));
        if(!(pressure<r.Dirty.MaxPressure))return "Waste canister pressure too high.";

        var reason=Check(r);
        if(reason!=null)return reason;
        if(r.Clean.InternalAtmosphere!=supply || r.Dirty.InternalAtmosphere!=waste ||
           r.Organ.InternalAtmosphere!=stomach || supply.IsAwaitingEvent || waste.IsAwaitingEvent || stomach.IsAwaitingEvent)
            return "Canisters busy. Try again.";
        supply.GasMixture=fresh;
        stomach.GasMixture=body;
        waste.GasMixture=used;
        r.Human.UpdateSanitationRatio();
        return "Flushed into waste canister.";
    }
}
