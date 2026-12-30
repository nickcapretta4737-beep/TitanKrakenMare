using System;
using Assets.Scripts;
using Assets.Scripts.Atmospherics;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Networking;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Electrical;
using Assets.Scripts.Objects.Entities;
using CharacterCustomisation;
using HarmonyLib;
using Trading;
using UnityEngine;

namespace KrakenMare;

// WorldObjectiveState owns saving, joining and the standard objective panel.
// The server samples actual rooms, even when the crew disables native hints.
[HarmonyPatch]
internal static class BlackwaterMission
{
    internal const string Home = "KrakenRestoreBlackwater", Computer = "KrakenMissionComputer", Harvest = "KrakenCarbonHarvest";
    private static double lastCheck = -1;
    private static bool warned;
    private static readonly string ShoreAddress = $"X {SitesPlan.Locations[1].X}, Z {SitesPlan.Locations[1].Z}";
    private static readonly string OldAddress = $"X {SitesHeadquarters.Legacy.X}, Z {SitesHeadquarters.Legacy.Z}";
    internal static string Address
    {
        get
        {
            // Both terrain IDs have saves from before the move. Look at
            // the actual approach deck, never relocate or respawn a part.
            var world = GridController.World;
            var old = SitesHeadquarters.Legacy;
            var shore = SitesPlan.Locations[1];
            if (world == null || Deck(shore.X, shore.Deck, shore.Z)) return ShoreAddress;
            return Deck(old.X, old.Deck, old.Z) ? OldAddress : ShoreAddress;

            bool Deck(int x, int deck, int z)
            {
                for (int offset = -10; offset <= 6; offset += 4)
                {
                    var grid = new WorldGrid(new Vector3(x, deck + Titan.Rise - 1, z + offset));
                    var cell = world.GetCell(grid);
                    if (cell == null) continue;
                    foreach (var part in cell.AllStructures)
                        if (part && !part.IsCursor && part.PrefabName == "StructureFrame") return true;
                }
                return false;
            }
        }
    }
    [Flags] internal enum Crew { Waiting=0, Human=1, Zrilian=2, Both=3, Robot=4 }
    internal static Crew Needs {get;private set;}
    internal static string Status { get; private set; } = "Seal a room on Titan.";
    internal static Crew Local => MissionControl.State is { Shelter: not Crew.Waiting } state ? state.Shelter :
        Species(Assets.Scripts.Inventory.InventoryManager.ParentHuman);
    internal static string Title => Local switch {
        Crew.Robot=>"Charging bay", Crew.Both=>"Separate quarters", Crew.Zrilian=>"Methane quarters", _=>"Breathing room"
    };
    internal static string Brief => Local switch {
        Crew.Robot=>"Seal a service room and run a battery charger inside. Robots need power and a dry floor. No breathing gas required.",
        Crew.Both=>"Seal separate rooms for humans and Zrilians. Keep oxygen and methane apart.\nHumans need 16 kPa oxygen at -10 to 50 °C. Zrilians need 16 kPa methane at -20 to 80 °C. Supply at least 20 kPa total in each room.",
        Crew.Zrilian=>"Seal a room. Supply at least 20 kPa total pressure with 16 kPa of gaseous volatiles (methane). Keep it between -20 and 80 °C and remove toxins.",
        _=>"Seal a room. Supply at least 20 kPa total pressure with 16 kPa of oxygen. Keep it between -10 and 50 °C and remove toxins. Pure oxygen works."
    };
    internal static string Direction => Local switch {
        Crew.Robot=>"Power a charger in a sealed room",
        Crew.Both=>"Seal separate oxygen and methane rooms",
        Crew.Zrilian=>"Seal a room and supply 16 kPa of methane",
        _=>"Seal a room and supply 16 kPa of oxygen"
    };
    private static Crew Species(Human h) => !h ? Crew.Waiting : h.SpeciesClass switch {
        SpeciesClass.Human=>Crew.Human, SpeciesClass.Zrilian=>Crew.Zrilian, SpeciesClass.Robot=>Crew.Robot, _=>Crew.Waiting
    };
    private static Crew Present()
    {
        Crew needs=Crew.Waiting;
        foreach(var h in Human.AllHumans)
        {
            if(!h || h.IsDead || h.IsCursor || h.IsBeingDestroyed || h.GridController!=GridController.World ||
               (!h.IsLocalPlayer && h.OrganBrain?.IsOnline!=true) || !WorldManager.HasGravityAtHeight(h.Position.y) ||
               h.Position.y>=1500 || Cell.IsInCrewModule(h.WorldGrid,out _))continue;
            needs|=Species(h);
        }
        // A robot can share either habitat. A robot-only crew builds a service bay.
        return (needs & Crew.Both)!=0 ? needs & Crew.Both : needs;
    }

    // Only the full atmospheric check below may mark this objective complete.
    // Native hints can run before the room cache has been populated.
    private sealed class CrewRoom : RoomCondition
    {
        public override bool Evaluate<T>(T value) => false;
    }

    // The starter crate already contains a board. Only the host's validated
    // terminal check-in completes this objective, never an inventory lookup.
    private sealed class BoardCheckIn : ThingPrefabCondition
    {
        public override bool Evaluate<T>(T value) => false;
    }

    internal static WorldObjectiveState Find(string id)
    {
        foreach (var entry in WorldObjectiveState.CurrentWorldObjectives)
            if (entry?.WorldObjective?.Id == id) return entry;
        return null;
    }

    // The native chain only knows about shelter, terminal and harvest.
    // Wait for the grid and weather checks before enabling greenhouse hints.
    private sealed class HarvestStart : ObjectiveCompleteCondition
    {
        public override bool Evaluate<T>(T t) =>
            MissionControl.Host is { Job: 1, Stage: 1 } && base.Evaluate(t);
    }

    [HarmonyPostfix, HarmonyPatch(typeof(HelperHintsManager), nameof(HelperHintsManager.Initialize))]
    private static void Bind()
    {
        Reset();
        if (!GameManager.RunSimulation || !Titan.IsWorld(WorldManager.CurrentWorldId)) return;
        var terminal = Find(Computer)?.WorldObjective?.Conditions;
        if (terminal?.Count==1 && terminal[0] is ThingPrefabCondition board)
            terminal[0] = new BoardCheckIn { PrefabName=board.PrefabName, PrefabNameHash=board.PrefabNameHash };
        var trigger = Find(Harvest)?.WorldObjective?.TriggerConditions?.Conditions;
        if (trigger?.Count == 1 && trigger[0] is ObjectiveCompleteCondition pc && pc.ObjectiveId == Computer)
            trigger[0] = new HarvestStart { ObjectiveId=pc.ObjectiveId, ObjectiveIdHash=pc.ObjectiveIdHash };
        var conditions = Find(Home)?.WorldObjective?.Conditions;
        if (conditions == null || conditions.Count != 1 || conditions[0] is not RoomCondition room) return;
        conditions[0] = new CrewRoom
        {
            MinSize = room.MinSize, Conditions = room.Conditions, ConditionCollections = room.ConditionCollections
        };
    }

    internal static void Reset()
    {
        lastCheck = -1;
        warned = false;
        Needs=Crew.Waiting;
        Status = "Seal a room on Titan.";
    }

    // GameTick calls this on the host main thread after RoomEvaluator and
    // CacheRoomData jobs finish. LateUpdate can overlap a room split/merge.
    [HarmonyPostfix, HarmonyPatch(typeof(AtmosphericsManager),nameof(AtmosphericsManager.PlantLifeTick))]
    private static void AfterAtmospherics()
    {
        if (!GameManager.RunSimulation || NetworkManager.IsClient || WorldManager.IsGamePaused ||
            GameManager.GameState != GameState.Running || !TitanModes.Story) return;
        try { Tick(Titan.SurfaceTime); }
        catch (Exception ex)
        {
            // A transient invalid room must not turn off progression for the save.
            Status = "Updating room readings…";
            if (!warned) Debug.LogWarning("Blackwater will retry the habitat check. " + ex.Message);
            warned = true;
        }
    }

    internal static void Tick(double now)
    {
        if (now >= lastCheck && now - lastCheck < 1) return;
        lastCheck = now;
        var task = Find(Home);
        var controller = RoomController.World;
        if (task == null || task.Completed || controller == null) return;

        Needs=Present();
        if(Needs==Crew.Waiting){ Status="Waiting for crew on Titan.";return; }
        if(Needs==Crew.Robot)
        {
            Status="Power a battery charger inside a dry, sealed room.";
            foreach(var thing in OcclusionManager.AllThings.Active())
            {
                if(thing is not BatteryCellCharger charger || !charger || charger.IsCursor ||
                   charger.IsBeingDestroyed || charger.GridController!=GridController.World ||
                   !charger.IsStructureCompleted || !charger.Powered || charger.IsBroken || charger.Error!=0 ||
                   charger.HasOnOffState && !charger.OnOff)continue;
                var grid=new WorldGrid(charger.CenterPosition);
                var service=controller.GetRoom(grid);
                if(!RoomController.IsRoomValid(service) || !service.IsValid() ||
                   !WorldManager.HasGravityAtHeight(charger.Position.y) || charger.Position.y>=1500 ||
                   Cell.IsInCrewModule(grid,out _) || service.GasMixture.VolumeLiquids.ToDouble()>.01)continue;
                Complete(task);
                break;
            }
            return;
        }
        // Read the game's cached aggregate for each sealed room once a second.
        // A one-cell shelter, a repaired part of HQ and a distant outpost all
        // qualify. No appliance search or per-frame walk of every world cell.
        Reading human=default,zrilian=default;
        int hr=-1,zr=-1;
        Crew remaining=Needs;
        foreach (Room room in controller.Rooms)
        {
            if (!RoomController.IsRoomValid(room) || !room.IsValid() || !(room.Volume.ToDouble() > 0)) continue;
            var cell = room.Grids[0];
            float y = cell.Value.ToVector3().y;
            if (y >= 1500f || !WorldManager.HasGravityAtHeight(y) || Cell.IsInCrewModule(cell, out _)) continue;
            if((remaining&Crew.Human)!=0) Assess(room,Crew.Human,ref human,ref hr);
            if((remaining&Crew.Zrilian)!=0) Assess(room,Crew.Zrilian,ref zrilian,ref zr);
            if(remaining==Crew.Waiting){ Complete(task);return; }
        }
        bool z=remaining==Crew.Zrilian;
        string advice=(z?zr:hr)<0 ? $"Seal a room for {(z?"methane":"oxygen")}. HQ at {Address}." :
            (z?zrilian:human).Advice();
        Status=Needs==Crew.Both ? (remaining==Crew.Both?"Two rooms needed. ":z?"Human room ready. ":"Zrilian room ready. ")+advice : advice;

        void Assess(Room room,Crew kind,ref Reading best,ref int rank)
        {
            var sample=new Reading(room,kind==Crew.Zrilian);
            if(!sample.Valid)return;
            if(sample.Habitable)remaining&=~kind;
            else if(sample.Rank>rank)
            {
                rank=sample.Rank;
                best=sample;
            }
        }
    }

    private static void Complete(WorldObjectiveState task)
    {
        Status="Shelter secure. Set up the mission computer.";
        task.Triggered=true;
        task.Completed=true;
    }

    // Use the gas partial pressures and temperature limits from each lung type.
    private readonly struct Reading
    {
        private readonly double pressure, temperature, breathable, toxins, nitrous;
        private readonly bool flooded,zrilian;
        private static readonly double Low = Chemistry.Limits.PressureMinimumSafe.ToDouble();
        private static readonly double High = Chemistry.Limits.PressureMaximumSafe.ToDouble();
        private static readonly double Required = Chemistry.MinimumOxygenPartialPressure.ToDouble();
        private static readonly double ToxicLimit = Entity.ToxicPartialPressureForDamage.ToDouble();
        private double StunLimit => (zrilian ? Human.SafeN2OPartialPressureZrilian : Human.SafeN2OPartialPressureHuman).ToDouble();
        private int Min => zrilian ? -20 : -10;
        private int Max => zrilian ? 80 : 50;

        internal Reading(Room room,bool zrilian)
        {
            this.zrilian=zrilian;
            // Room.CacheRoomData reports pressure over gross room volume.
            // Match the smaller gas space used for breathing in a wet room.
            double gross = room.Volume.ToDouble();
            double liquid = room.GasMixture.VolumeLiquids.ToDouble();
            if (liquid > 0) liquid *= room.GasMixture.InWorldLiquidVolumeMultiplier();
            double free = gross - liquid;
            flooded = !(free > room.Grids.Count * Atmosphere.GetMinimumGasVolume(AtmosphereHelper.AtmosphereMode.World).ToDouble());
            double scale = flooded ? 1 : gross / free;
            pressure = room.Pressure.ToDouble() * scale;
            temperature = room.Temperature.ToDouble() - 273.15;
            double methane=room.PartialPressure(Chemistry.GasType.Methane).ToDouble();
            breathable=(zrilian ? methane : room.PartialPressure(Chemistry.GasType.Oxygen).ToDouble())*scale;
            toxins = ((zrilian ? 0 : methane)
                   + room.PartialPressure(Chemistry.GasType.Pollutant).ToDouble()
                   + room.PartialPressure(Chemistry.GasType.Hydrazine).ToDouble()
                   + room.PartialPressure(Chemistry.GasType.Silanol).ToDouble()
                   + room.PartialPressure(Chemistry.GasType.HydrochloricAcid).ToDouble()) * scale;
            nitrous = room.PartialPressure(Chemistry.GasType.NitrousOxide).ToDouble() * scale;
        }

        internal bool Valid => double.IsFinite(pressure + temperature + breathable + toxins + nitrous) &&
            pressure >= 0 && breathable >= 0 && toxins >= 0 && nitrous >= 0 && breathable <= pressure + .01;
        private bool Warm => temperature>=Min && temperature<=Max;
        private bool Pressurized => pressure >= Low && pressure <= High;
        internal bool Habitable => !flooded && Pressurized && Warm && breathable >= Required &&
            toxins <= ToxicLimit && nitrous <= StunLimit;
        internal int Rank => flooded ? 0 : 1 + (breathable >= Required ? 8 : breathable > 0 ? 4 : 0) +
            (Warm ? 2 : 0) + (Pressurized ? 1 : 0);

        internal string Advice()
        {
            if (flooded) return "Drain the flooded room or seal another shelter.";
            if (pressure > High) return $"Vent the room. Pressure {pressure:F1} kPa exceeds {High:F1}.";
            if (breathable < Required) return $"Add {(zrilian?"methane":"oxygen")}. Partial pressure {breathable:F1} / {Required:F0} kPa.";
            if (!Pressurized) return $"Raise room pressure. {pressure:F1} / {Low:F0} kPa.";
            if (!Warm) return $"{(temperature < Min ? "Heat" : "Cool")} the room. {temperature:F1} °C outside {Min} to {Max} °C.";
            if (toxins > ToxicLimit) return $"Filter toxic gases. {toxins:F2} kPa exceeds {ToxicLimit:F1}.";
            return $"Scrub nitrous oxide. {nitrous:F2} kPa exceeds {StunLimit:F1}.";
        }
    }
}
