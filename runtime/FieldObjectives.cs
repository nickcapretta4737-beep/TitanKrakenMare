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

// Check only on the host's explicit terminal action. Each check uses live
// hardware or a crop still in its grower and never consumes player supplies.
internal static class FieldObjectives
{
    internal static bool Check(int job,Vector3 terminal,out string status)
    {
        status="Check in at a powered mission computer on Titan.";
        if(!GameManager.RunSimulation || NetworkManager.IsClient || !Titan.IsWorld(WorldManager.CurrentWorldId) ||
           GridController.World==null || !WorldManager.HasGravityAtHeight(terminal.y))return false;
        switch(job){
            case 2:return Weather(terminal,out status);
            case 12:return Grid(terminal,out status);
            case 13:return Mine(out status);
            case 14:return Crops(false,out status);
            case 15:return Crops(true,out status);
            case MissionControl.ReserveJob:return Reserve(terminal,out status);
            default:return false;
        }
    }

    private static bool Weather(Vector3 terminal,out string status)
    {
        foreach(var thing in OcclusionManager.AllThings.Active()){
            if(thing is WeatherStation station && StationGoals.Matches("weather",station) &&
               (station.Position-terminal).sqrMagnitude<=100f*100f){
                status="Outdoor Weather Station online.";
                return true;
            }
        }
        status="Power a working outdoor Weather Station within 100 m of this computer.";
        return false;
    }

    private static bool Reserve(Vector3 terminal,out string status)
    {
        bool nearby=false;
        float best=-1f;
        foreach(var thing in OcclusionManager.AllThings.Active()){
            // Rocket batteries also use Battery. An isolated station bank still stores charge.
            if(thing is not Battery bank || !bank || bank.IsCursor || bank.IsBeingDestroyed ||
               bank.GridController!=GridController.World || bank.PrefabName is not ("StructureBattery" or "StructureBatteryLarge") ||
               !((bank.Position-terminal).sqrMagnitude<=100f*100f))continue;
            nearby=true;
            if(!bank.IsStructureCompleted || bank.IsBroken || bank.Error!=0 || !(bank.PowerMaximum>0f))continue;
            float charge=bank.PowerRatio;
            if(charge is not (>=0f and <=1f) || charge<=best)continue;
            best=charge;
            if(best>=.9f)break;
        }
        string reserve=best>=0f ? $"{(int)(best*100f)}% / 90%" :
            nearby ? "needs construction or repair" : "missing within 100 m";
        status=$"Station Battery {reserve}";
        return best>=.9f;
    }

    private static bool Grid(Vector3 terminal,out string status)
    {
        // Match the briefing's deck lookup for worlds created before the
        // move to the shoreline. Both terrain IDs can have the original HQ.
        var old=SitesHeadquarters.Legacy;
        var shore=SitesPlan.Locations[1];
        string address=BlackwaterMission.Address;
        Vector3 centre=address==$"X {old.X}, Z {old.Z}"
            ? new Vector3(old.X,old.Deck+Titan.Rise,old.Z)
            : new Vector3(shore.X,shore.Deck+Titan.Rise,shore.Z);
        int active=0;
        string issue=null;
        float nearest=float.PositiveInfinity;
        foreach(var thing in OcclusionManager.AllThings.Active()){
            if(thing is not WindTurbineGenerator wind || !wind || wind.IsCursor || wind.IsBeingDestroyed ||
               wind.GridController!=GridController.World)continue;
            var p=wind.Position;
            float distance=(p-terminal).sqrMagnitude;
            if(Mathf.Min((p-centre).sqrMagnitude,distance)>100f*100f)continue;
            string fault=StationGoals.TurbineIssue(wind);
            if(fault==null){
                if(++active==2)break;
            }else if(distance<nearest){
                issue=$"Turbine at X {p.x:0}, Z {p.z:0}. {fault}";
                nearest=distance;
            }
        }
        status=active==2 ? "Both turbines are generating power." :
            $"Wind {active}/2    •    "+(issue ?? "Build within 100 m of HQ or this computer. Wire each turbine to a load or station battery.");
        return active==2;
    }

    private static bool Mine(out string status)
    {
        // The drill must be in a cobalt basin. Dirty ore can be hauled home for processing.
        bool running=false,cobalt=false,centrifuge=false;
        foreach(var thing in OcclusionManager.AllThings.Active()){
            if(!cobalt && thing is DeepMiner miner && StationGoals.Matches("miner",miner)){
                running=true;
                cobalt=TitanBasins.At(miner.Position)?.ReagentAction?.Cobalt>0;
            }else if(!centrifuge && thing is Device device && device is Centrifuge or CombustionCentrifuge){
                centrifuge=StationGoals.Matches("centrifuge",device);
            }
            if(cobalt && centrifuge)break;
        }
        if(cobalt)status=centrifuge ? "Cobalt drill running and Centrifuge online." :
            "Cobalt drill running. Power and switch on a Centrifuge anywhere on Titan.";
        else{
            string drill=running ? "Wrong basin." : "Run a Deep Miner.";
            string mill=centrifuge ? "" : " Start a Centrifuge.";
            status=$"{drill} Try the HQ shore at X 16 Z 24.{mill}";
        }
        return cobalt && centrifuge;
    }

    private static bool Crops(bool wheat,out string status)
    {
        bool potato=false,soy=false,planted=false,grain=false,seed=false;
        status="Plant wheat and let it go to seed. Check in before harvesting either the grain or seed.";
        foreach(var plant in Plant.AllPlants){
            if(!StationGoals.Planted(plant))continue;
            if(wheat){
                if(plant.PrefabName!="ItemWheat")continue;
                planted=true;
                bool hasGrain=plant.IsMature && plant.HarvestQuantity>0;
                bool hasSeed=plant.IsSeeding && plant.SeedQuantity>0;
                grain|=hasGrain;
                seed|=hasSeed;
                if(!hasGrain || !hasSeed)continue;
                status="Living wheat has both grain and seed ready for harvest.";
                return true;
            }
            if(plant.PrefabName=="ItemPotato")potato=true;
            if(plant.PrefabName=="ItemSoybean")soy=true;
            if(potato && soy)break;
        }
        if(wheat){
            if(planted)status=(grain,seed) switch {
                (true,true)=>"Grain and seed are on separate plants. Check when one wheat plant has both.",
                (true,false)=>"Grain ready. Leave the wheat planted until seed is ready too.",
                (false,true)=>"Seed ready. Check when the same wheat plant also has grain.",
                _=>"Wheat is growing. Wait for grain and seed on the same plant before harvesting."
            };
            return false;
        }
        status=$"Living crops on Titan    •    Potato {(potato?1:0)}/1    •    Soybean {(soy?1:0)}/1. Keep both planted during check-in.";
        return potato && soy;
    }
}
