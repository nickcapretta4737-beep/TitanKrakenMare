using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.Atmospherics;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Items;
using Trading;

namespace KrakenMare;

// Only store deliveries receive propellant. Preparing a saved or re-equipped
// pack must never replace its tank or refill it.
internal static class AuroraSupply
{
    private const string Canister="ItemGasCanisterEmpty";

    internal static bool Fit(DynamicThing cargo,ColorSwatch green,List<DynamicThing> made)
    {
        if(cargo is not Jetpack pack || pack.PrefabName!=AuroraDrive.Id)return false;
        var slot=pack.PropellentSlot;
        if(slot==null || slot.Parent!=pack || !slot.IsEmpty())return false;
        var tank=OnServer.Create<GasCanister>(Canister,slot);
        if(!tank)return false;
        // Native creation may leave a loose item if the move failed.
        made.Add(tank);
        if(!Verify(pack,made))return false;
        tank.SetCustomColor(green);
        // GasAction queues a native atmosphere event, so the amount cannot
        // be read synchronously during the final inventory check.
        return GameManager.RunSimulation && new GasAction
        {
            Type=Chemistry.GasType.Nitrogen,Moles=150f,Celsius=20f
        }.Execute(tank,null);
    }

    internal static bool Verify(DynamicThing cargo,List<DynamicThing> made)
    {
        if(cargo is not Jetpack pack || pack.PrefabName!=AuroraDrive.Id)return false;
        var slot=pack.PropellentSlot;
        var tank=slot?.Get<GasCanister>();
        return tank && !tank.IsBeingDestroyed && tank.PrefabName==Canister && tank.InternalAtmosphere!=null &&
            slot.Parent==pack && tank.ParentSlot==slot && made.Contains(tank);
    }
}
