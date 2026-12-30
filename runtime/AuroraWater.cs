using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.Atmospherics;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Clothing;
using Assets.Scripts.Objects.Items;
using Trading;

namespace KrakenMare;

// This is a purchase bundle, not the starting contents of the prefab.
// Equipping a uniform or loading a save must never create or refill a tank.
internal static class AuroraWater
{
    private const string Tank="ItemLiquidCanisterEmpty";

    internal static bool Fit(DynamicThing cargo,List<DynamicThing> made)
    {
        if(!GameManager.RunSimulation || cargo is not Uniform suit || !suit ||
           suit.PrefabName!=AuroraUniform.Id || suit.Slots.Count<2)return false;
        var clean=suit.Slots[suit.Slots.Count-2];
        var dirty=suit.Slots[suit.Slots.Count-1];
        if(clean==null || dirty==null || clean.Parent!=suit || dirty.Parent!=suit ||
           clean==dirty || !clean.IsEmpty() || !dirty.IsEmpty())return false;
        var water=OnServer.Create<GasCanister>(Tank,clean);
        if(!water)return false;
        made.Add(water);
        var waste=OnServer.Create<GasCanister>(Tank,dirty);
        if(!waste)return false;
        made.Add(waste);
        if(!Verify(cargo,made))return false;
        var blue=GameManager.GetColorSwatch("ColorBlue");
        var orange=GameManager.GetColorSwatch("ColorOrange");
        if(blue!=null)water.SetCustomColor(blue);
        if(orange!=null)waste.SetCustomColor(orange);
        return new GasAction{Type=Chemistry.GasType.Water,Litres=12f,Celsius=20f}.Execute(water,null);
    }

    internal static bool Verify(DynamicThing cargo,List<DynamicThing> made)
    {
        if(cargo is not Uniform suit || !suit || suit.PrefabName!=AuroraUniform.Id || suit.Slots.Count<2)return false;
        // Each purchase appends both canisters immediately after the uniform.
        // Check their identities as well as containment in case an inventory
        // callback exchanged the clean and waste canisters during packing.
        int index=made.IndexOf(cargo);
        if(index<0 || index+2>=made.Count)return false;
        for(int i=0;i<2;i++){
            var slot=suit.Slots[suit.Slots.Count-2+i];
            var can=slot?.Get<GasCanister>();
            if(!can || can!=made[index+1+i] || can.PrefabName!=Tank || can.InternalAtmosphere==null ||
               can.IsBeingDestroyed || can.ParentSlot!=slot || slot.Parent!=suit)return false;
        }
        return true;
    }
}
