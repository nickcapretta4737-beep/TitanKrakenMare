using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Networking;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Electrical;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.Objects.Pipes;
using Objects;
using UnityEngine;

namespace KrakenMare;

// One host snapshot per manual check-in. The terminal authorizes the check,
// while the crew's other surface outposts can contribute to the objective.
internal static class StationGoals
{
    internal static bool Check(string type,int quantity,Vector3 terminal,out int actual)
    {
        actual=0;
        if(quantity<=0 || !GameManager.RunSimulation || NetworkManager.IsClient ||
           !Titan.IsWorld(WorldManager.CurrentWorldId) || GridController.World==null ||
           !WorldManager.HasGravityAtHeight(terminal.y))return false;
        if(type is "potato" or "soy" or "wheat" or "grass" or "harvest" or "seed" or "species" or "tray" or "crops"){
            actual=CountCrops(type);
        }else{
            foreach(var thing in OcclusionManager.AllThings.Active()){
                if(type=="charged"){
                    if(thing is BatteryCell cell && cell && !cell.IsCursor && !cell.IsBeingDestroyed &&
                        !cell.IsBroken && cell.PowerRatio>=.90f && Surface(cell.RootParent))actual++;
                }else if(thing is Device device && Matches(type,device))actual++;
            }
        }
        return actual>=quantity;
    }

    private static bool Surface(Thing thing)=>thing && !thing.IsCursor && !thing.IsBeingDestroyed &&
        thing.GridController==GridController.World && WorldManager.HasGravityAtHeight(thing.Position.y);

    internal static bool Planted(Plant plant)=>plant && !plant.IsCursor && !plant.IsBeingDestroyed &&
        !plant.IsDead && plant.IsPlanted && plant.ParentSlot?.Parent is Thing planter &&
        ReferenceEquals(plant.ParentTray,planter) && plant.ParentSlot.Get()==plant &&
        Surface(planter) && !planter.IsBroken;

    private static int CountCrops(string type)
    {
        int count=0;
        var species=type=="species" ? new HashSet<string>() : null;
        foreach(var plant in Plant.AllPlants){
            if(!Planted(plant))continue;
            bool credit=type switch{
                "potato"=>plant.PrefabName=="ItemPotato",
                "soy"=>plant.PrefabName=="ItemSoybean",
                "wheat"=>plant.PrefabName=="ItemWheat",
                "grass"=>plant.PrefabName=="ItemPlantSwitchGrass",
                "harvest"=>plant.IsMature && plant.HarvestQuantity>0,
                "seed"=>plant.IsSeeding && plant.SeedQuantity>0,
                "species"=>species.Add(plant.PrefabName),
                "tray"=>plant.ParentSlot.Parent is Structure tray && tray.IsStructureCompleted &&
                    (tray is HydroponicTray || tray is HydroponicsTrayDevice smart && Online(smart)),
                _=>type=="crops"
            };
            if(credit)count++;
        }
        return count;
    }

    private static bool Online(Device device)=>device.Powered && (!device.HasOnOffState || device.OnOff) && device.Error==0;

    // Generators are sources. They need valid output cabling rather than
    // the Powered flag that Stationeers uses for electrically driven machines.
    internal static bool Matches(string type,Device device)
    {
        if(type=="turbine")return device is WindTurbineGenerator turbine && TurbineIssue(turbine)==null;
        if(!Surface(device) || !device.IsStructureCompleted || device.IsBroken || device.Error!=0)return false;
        return type switch{
            "miner"=>device is DeepMiner miner && miner.OnOff && miner.Powered && miner.CanMine() && miner.Rpm>0,
            "weather"=>device is WeatherStation && device.PrefabName=="StructureWeatherStation" &&
                Online(device) && device.GridController.RoomController?.GetRoom(device.GridPosition)==null,
            "growlight"=>device is GrowLight && Online(device),
            "solar"=>device is SolarPanel panel && panel.PowerCableNetwork is {BeingDestroyed:false} network &&
                network.IsNetworkValid() && panel.GenerationRate>0,
            "battery"=>device is Battery b && b.PowerRatio>=.5f && (!b.HasOnOffState || b.OnOff),
            "autolathe"=>device is Autolathe && Online(device),
            "electronics"=>device is ElectronicsPrinter && Online(device),
            "furnace"=>device is ArcFurnace && Online(device),
            "recycler"=>device is Recycler && Online(device),
            "centrifuge"=>device is Centrifuge or CombustionCentrifuge && Online(device),
            "computer"=>device is Computer && device.PrefabName=="StructureComputer" && Online(device),
            "sensor"=>device is GasSensor && Online(device),
            "ac"=>device is AirConditioner && Online(device),
            "security"=>device is SecurityPrinter && Online(device),
            _=>false
        };
    }

    // The first grid repair explains why an otherwise complete rotor fails
    // the same electrical check used by later station projects.
    internal static string TurbineIssue(WindTurbineGenerator turbine)
    {
        if(!Surface(turbine) || !turbine.IsStructureCompleted || turbine.IsBroken || turbine.Error!=0)
            return "Finish construction and repair any faults.";
        if(turbine.PowerCableNetwork is not {BeingDestroyed:false} net || !net.IsNetworkValid())
            return "Connect the output cable to a working circuit.";
        if(!(turbine.CalculateGenerationRate()>0))
            return "Check the rotor's wind exposure and try again when the wind picks up.";
        // The derelict turbines have isolated cable stubs. Require a useful
        // circuit even if a connected station battery is already full.
        if(net.CurrentLoad>0 || net.BatteryList.Exists(static b=>
            b && b.IsStructureCompleted && !b.IsBeingDestroyed && !b.IsBroken))return null;
        return "Switch on a load or connect a station battery.";
    }
}
