using System;
using Assets.Scripts;
using Assets.Scripts.Atmospherics;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Networking;
using Assets.Scripts.Objects.Clothing;
using Assets.Scripts.Objects.Entities;
using Assets.Scripts.Objects.Items;
using HarmonyLib;
using UnityEngine;
using Weather;

namespace KrakenMare;

[HarmonyPatch]
internal static class StormCold
{
    private static double previous=double.NaN;
    internal static void Reset() => previous=double.NaN;

    // Additional suit power only. Use the same local rain and wind samples
    // as the visuals. Forced snow takes the larger load, never a second bill.
    private static float ExposureLoad(in Front f,Vector3 p,float speed)
    {
        float ice=Math.Max(1.10f*f.Snow,.68f*f.Night.Depth);
        if(f.Mode!=2)return ice;
        float wet=f.RainAt(p.x,p.z);
        float amount=f.Kind switch {
            1=>.75f*Math.Max(wet,f.Dust),
            2=>.60f*f.Cold,
            3=>(f.StormAge<185?.85f:1.25f)*wet,
            4=>.95f*f.Electric,
            5=>ice,
            6=>.90f*f.Dust,
            7=>1.80f*f.Electric,
            8=>.60f*wet/Front.ShowerPeak,
            9=>1.35f*Math.Max(wet,f.Dust),
            10=>.70f*Mathf.InverseLerp(.6f,10f,speed)+.75f*f.Downburst,
            11=>1.55f*Math.Max(wet,Mathf.InverseLerp(2f,20f,speed)),
            _=>0f
        };
        return Math.Max(ice,amount);
    }

    // Never bill unloaded time or stack this on top of direct funnel hits.
    // The native suit's OnOff controls A/C. Both suit families draw from a
    // powered battery slot even when the wearer turns that switch off.
    internal static void Exposure(Front f)
    {
        if(!GameManager.RunSimulation || NetworkManager.IsClient || GameManager.GameState!=GameState.Running ||
           WorldManager.IsGamePaused || GridController.World==null){Reset();return;}
        double elapsed=f.Seconds-previous;
        if (elapsed>=0 && elapsed<1) return;
        previous=f.Seconds;
        if (!(elapsed>=1 && elapsed<=2) || (f.Mode!=2 && f.Snow<=0 && !f.Night.Active)) return;
        foreach (var h in Human.AllHumans)
        {
            if (!h || h.IsCursor || h.IsBeingDestroyed || h.IsDead || h.IsSleeping || h.IsUnresponsive ||
                h.Invulnerability>0 || h.ParentSlot!=null || h.GridController!=GridController.World ||
                (!h.IsLocalPlayer && h.OrganBrain?.IsOnline!=true))continue;
            var worn=h.SuitSlot?.Get();
            if(!worn || worn is not ISuit suit || worn.IsBroken || worn.IsBeingDestroyed || !worn.Powered)continue;
            var battery=suit.BatterySlot?.Get<BatteryCell>();
            if(!battery || battery.IsBroken || battery.IsBeingDestroyed || !(battery.PowerMaximum>0f) ||
               !float.IsFinite(battery.PowerMaximum) || !float.IsFinite(battery.PowerStored) ||
               battery.PowerRatio<=.15f)continue;
            var p=h.CenterPosition;
            if (!float.IsFinite(p.sqrMagnitude) || p.y<=f.SeaLevel || !WorldManager.HasGravityAtHeight(p.y) ||
                f.InCyclone && f.FunnelAt(p.x,p.y,p.z,out _)>=.5f)continue;
            var wind=f.WindAt(p.x,p.z);
            float load=ExposureLoad(f,p,wind.Speed);
            if (!(load>0) || CycloneDamage.Sheltered(h,p,new Vector3(-wind.X,0,-wind.Z))) continue;
            float watts=load*Math.Min(180f,.0012f*battery.PowerMaximum);
            battery.PowerStored=Math.Max(.15f*battery.PowerMaximum,battery.PowerStored-watts*(float)elapsed);
        }
    }

    // The stock global methane freeze threshold includes a 2 K margin,
    // reaching 83.5275 K. Limit only the additional storm cooling. At night
    // interpolate the smaller available drop over the entire weather envelope.
    internal static double Cooled(double source, float strength)
    {
        const double floor = 83.75;
        if (!(strength > 0) || !double.IsFinite(source) || source <= floor) return source;
        double drop = Math.Min(8d, source - floor);
        return source - drop * Math.Min(1d, strength);
    }

    // The one-argument overload already delegates here. Each invocation
    // starts from the native solar curve, weather and planetary heat balance.
    // Rooms, local cells and stored gas retain their own thermal energy.
    [HarmonyPostfix, HarmonyPatch(typeof(GlobalGasMix), nameof(GlobalGasMix.GetGlobalGasMixTemperature),
        typeof(GlobalAtmosphereData), typeof(float), typeof(float))]
    private static void Outside(GlobalAtmosphereData __0, ref TemperatureKelvin __result)
    {
        if (!Titan.Read(out var f) || !(f.Cold > 0) || __0 == null ||
            !ReferenceEquals(__0, WorldSetting.Current?.Data?.GlobalAtmosphereData)) return;
        __result = new TemperatureKelvin(Cooled(__result.ToDouble(), f.Cold));
    }

    // The climate display has a separate calculation. AggregateTemperature
    // is rebuilt every tick, but WeatherOffset is only set during native events.
    [HarmonyPostfix, HarmonyPatch(typeof(PlanetaryAtmosphereSimulation),
        nameof(PlanetaryAtmosphereSimulation.CacheTemperatureCurveOffsets))]
    private static void Climate()
    {
        if (!Titan.Read(out var f)) return;
        if (!WeatherManager.IsWeatherEventRunning || WeatherManager.CurrentWeatherEvent == null)
            PlanetaryAtmosphereSimulation.WeatherOffset = TemperatureKelvin.Zero;
        if (!(f.Cold > 0)) return;
        var original = PlanetaryAtmosphereSimulation.AggregateTemperature;
        double source = original.ToDouble();
        double cooled = Cooled(source, f.Cold);
        if (!(cooled < source)) return;
        var outside = new TemperatureKelvin(cooled);
        PlanetaryAtmosphereSimulation.WeatherOffset += outside - original;
        PlanetaryAtmosphereSimulation.AggregateTemperature = outside;
    }
}
