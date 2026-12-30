using System;
using System.Text;
using Assets.Scripts;
using Assets.Scripts.Networking;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Motherboards;
using Assets.Scripts.Objects.Electrical;
using Assets.Scripts.GridSystem;
using BepInEx;
using HarmonyLib;
using UnityEngine;
using Weather;
using Objects;

namespace KrakenMare;

[BepInPlugin(Id, "Titan — Kraken Mare", Version)]
[DefaultExecutionOrder(100)]
public sealed class Titan : BaseUnityPlugin
{
    public const string Id = "local.krakenmare.titan";
    internal const string Version = "0.5.35";
    public const string World = "KrakenMare";
    public const string Deep = "KrakenMareDeep";
    internal static bool IsWorld(string id) => id == World || id == Deep;
    internal static int Rise => WorldManager.CurrentWorldId == Deep ? 20 : 0;
    private sealed class Reading { internal readonly Front Value; internal Reading(Front f){ Value=f; } }
    private static volatile Reading current;
    internal static bool Read(out Front f){
        var v = current;
        f = v?.Value ?? default;
        return v!=null && Titan.IsWorld(WorldManager.CurrentWorldId);
    }
    internal static bool ReduceFlashes {get;private set;}
    private Rod rod;
    private Drain drain;
    private Asteroids asteroids;
    private VeinInstruments veinInstruments;
    private SurveyMap surveyMap;
    private SurveyNetwork surveyNetwork;
    private MissionRadio radio;
    private float radioGain = .80f;
    private bool radioText = true, badRadio, badControl, badScreen;
    private RedStorm red;
    private Harmony hooks;
    private Visuals visuals;
    private Sites sites;
    internal static double SurfaceTime {get;private set;}
    private ForecastNetwork forecast;
    private int fieldSeed, fieldRise, fieldDay;
    private bool fieldSnow, badInfill, badDamage, badEquinox, badExposure;
    private double next;
    private bool badView, badSites;
    private void Awake(){
        try {
            hooks = new Harmony(Id);
            hooks.PatchAll(typeof(Titan).Assembly);
            sites = new Sites();
            ReduceFlashes=Config.Bind("Display","ReduceFlashes",false,"Keep the red sky and dim the lightning without light pulses.").Value;
            Logger.LogInfo("Kraken Mare ready. Surface hooks restricted to Titan.");
        }catch(Exception ex){Logger.LogError(ex);}
        try{forecast=new ForecastNetwork();}catch(Exception ex){Logger.LogError(ex);}
        try{MissionBoard.Install();}catch(Exception ex){Logger.LogError(ex);}
        try{MissionLink.Register();}catch(Exception ex){Logger.LogError(ex);}
        try{ChartSurvey.Register();}catch(Exception ex){Logger.LogError(ex);}
        try{AlienLink.Register();}catch(Exception ex){Logger.LogError(ex);}
        try{AlienArms.Install();}catch(Exception ex){Logger.LogError(ex);}
        try{ExpeditionGear.Install();}catch(Exception ex){Logger.LogError(ex);}
        try{ArcSentry.Install();}catch(Exception ex){Logger.LogError(ex);}
        try{SentryKit.Install();}catch(Exception ex){Logger.LogError(ex);}
        try{Abyss.Install();}catch(Exception ex){Logger.LogError(ex);}
        try{Blackout.Install();}catch(Exception ex){Logger.LogError(ex);}
        try{LabBench.Install();}catch(Exception ex){Logger.LogError(ex);}
        try{HunterSnare.Register();}catch(Exception ex){Logger.LogError(ex);}
        try{
            radioGain=Config.Bind("Radio","Volume",.8f,"Volume of Mercer’s transmissions on Titan, from 0 to 1.").Value;
            radioText=Config.Bind("Radio","ShowDirections",true,"Show short on-screen directions with radio calls.").Value;
        }catch(Exception ex){Logger.LogError(ex);}
        try{drain=new Drain();}catch(Exception ex){Logger.LogError(ex);}
        try{asteroids=new Asteroids();}catch(Exception ex){Logger.LogError(ex);}
        try{veinInstruments=new VeinInstruments();}catch(Exception ex){Logger.LogError(ex);}
        try{surveyMap=new SurveyMap();}catch(Exception ex){Logger.LogError(ex);}
        try{surveyNetwork=new SurveyNetwork();}catch(Exception ex){Logger.LogError(ex);}
        WorldManager.OnGameDataLoaded += AvoidOverlap;
        try{rod=new Rod();}catch(Exception ex){Logger.LogError(ex);}
    }
    private bool noOverlap;
    // If the separate lightning add-on is enabled, let its storm schedule run
    // everywhere else. Two independent strike rolls would double the damage.
    private void AvoidOverlap(){
        if (noOverlap || hooks==null)return;
        try{
            foreach(var assembly in AppDomain.CurrentDomain.GetAssemblies()){
                if(assembly.IsDynamic)continue;
                var type=assembly.GetType("LightningStorms.StormCycle",false);
                if(type==null)continue;
                var check=AccessTools.DeclaredMethod(type,"Supports",new[]{typeof(string),typeof(double)});
                if(check?.ReturnType!=typeof(bool))continue;
                hooks.Patch(check,postfix:new HarmonyMethod(typeof(Titan),nameof(ExcludeTitan)));
                noOverlap=true;
                break;
            }
        }catch(Exception ex){Logger.LogWarning("Kraken storm compatibility check failed. "+ex);}
    }
    private static void ExcludeTitan(string __0,ref bool __result){if(Titan.IsWorld(__0))__result=false;}
    private void ClearWeather(){
        SecurityPrinterCost.Restore();
        FrameWatch.Reset();
        var view=visuals;
        visuals=null;
        try{view?.Dispose();}catch(Exception ex){Logger.LogWarning(ex);}
        current=null;
        next=SurfaceTime=0;
        PickupSignal.Reset();
        forecast?.Reset();
        radio?.Dispose();
        radio=null;
        TitanListener.Reset();
        badRadio=badControl=badScreen=false;
        MissionControl.Reset();
        MissionBoard.DisposeChart();
        FieldBook.Dispose();
        ChartSurvey.Reset();
        AuroraUniform.Reset();
        Abyss.Reset();
        HelmetScanner.Reset();
        BlackwaterMission.Reset();
        Rescue.Reset();
        AlienDirector.Reset();
        ArcSentry.Reset();
        AlienArms.ResetReloads();
        AlienArms.ResetMotion();
        AlienSplash.Reset();
        WindInfill.Reset();
        CycloneWind.Reset();
        CycloneDamage.Reset();
        StormCold.Reset();
        EquinoxWear.Reset();
        Inundation.Reset();
        Landing.Reset();
        AsteroidView.ClearWorld();
        red?.Dispose();
        red=null;
        badView=badSites=badInfill=badDamage=badEquinox=badExposure=false;
    }
    private void LateUpdate(){
        drain?.Tick();
        surveyNetwork?.Tick();
        var state=GameManager.GameState;
        if ((state!=GameState.Running && state!=GameState.Paused) || !Titan.IsWorld(WorldManager.CurrentWorldId)){
            if(current!=null) ClearWeather();
            return;
        }
        if(!OrbitalSimulation.IsValid) return;
        double raw=OrbitalSimulation.System.TotalRealTimeSeconds;
        if(!double.IsFinite(raw)||raw<0)return;
        int seed=WorldManager.Seed, rise=Rise;
        int daySeconds=OrbitalSimulation.System.DayLengthSeconds;
        if(daySeconds<=0)daySeconds=1200;
        bool nativeSnow=WeatherManager.WeatherState == WeatherState.Snow;
        if(current!=null && fieldRise!=rise)ClearWeather();
        if(current==null){
            SecurityPrinterCost.Apply();
            FrameWatch.Reset();
        }
        bool holding=state==GameState.Paused || WorldManager.IsGamePaused;
        FrameWatch.Begin(!holding && !GameManager.IsBatchMode);
        try{
            ChartSurvey.Tick(holding);
            if(!GameManager.IsBatchMode && !Application.isBatchMode)ChartBuildings.Tick(MissionBoard.MapOpen);
        }catch(Exception ex){AlienDirector.Warn(ex);}
        double now=forecast==null ? raw : forecast.Sample(raw,ref seed,ref nativeSnow,ref daySeconds);
        SurfaceTime=now;
        if(current==null || now>=next || now<next-.11 || seed!=fieldSeed || fieldSnow!=nativeSnow || daySeconds!=fieldDay){
            fieldDay=daySeconds;
            fieldSeed=seed;
            fieldRise=rise;
            fieldSnow=nativeSnow;
            current=new Reading(new Front(now,seed,nativeSnow,rise,daySeconds,ForecastNetwork.NightAge(now)));
            next=now+.1;
        }
        Front f=current.Value;
        if(!Application.isBatchMode && !GameManager.IsBatchMode)StormSound.Tick(f,holding);
        if(!holding && GameManager.RunSimulation)PickupSignal.Tick(now);
        if(!holding)try{AuroraUniform.Receive();}catch(Exception ex){AlienDirector.Warn(ex);}
        TitanListener.Refresh();
        try{Rescue.Tick(holding);}catch(Exception ex){Rescue.Warn(ex);}
        if(!holding)try{AlienArms.TickReloads();}catch(Exception ex){AlienDirector.Warn(ex);}
        try{AlienDirector.Tick(now,daySeconds,f.SeaLevel,holding);}catch(Exception ex){AlienDirector.Warn(ex);}
        if(!holding)try{AlienGrinder.Tick();}catch(Exception ex){AlienDirector.Warn(ex);}
        if (!badControl && !holding)
            try{MissionControl.Tick(f);}catch(Exception ex){badControl=true; Logger.LogError(ex);}
        try{Abyss.Tick(f,holding);}catch(Exception ex){AlienDirector.Warn(ex);}
        if(!Application.isBatchMode && !GameManager.IsBatchMode && MissionControl.State is {} expedition)
            try{Blackout.Render(expedition,now);}catch(Exception ex){AlienDirector.Warn(ex);}
        if (!badRadio && !Application.isBatchMode && !GameManager.IsBatchMode && (radioGain>0 || radioText))
            try{(radio??=new MissionRadio(radioGain,radioText)).Tick(f,holding);}
            catch(Exception ex){badRadio=true;Logger.LogError(ex);radio?.Dispose();radio=null;}
        if(GameManager.RunSimulation && !NetworkManager.IsClient && state==GameState.Running && !WorldManager.IsGamePaused){
            Landing.Tick();
            try{ArmouredSeal.Tick(now,daySeconds);}catch(Exception ex){AlienDirector.Warn(ex);}
            try{ArcSentry.Tick(f.Seconds,f.SeaLevel);}catch(Exception ex){AlienDirector.Warn(ex);}
            if(!badInfill)try{WindInfill.Tick(f);}catch(Exception ex){badInfill=true; Logger.LogError(ex);}
            if(!badEquinox)try{EquinoxWear.Tick(f);}catch(Exception ex){badEquinox=true; Logger.LogError(ex);}
            if(!badDamage)try{CycloneDamage.Tick(f);}catch(Exception ex){badDamage=true; Logger.LogError(ex);}
            if(!badExposure)try{StormCold.Exposure(f);}catch(Exception ex){badExposure=true; Logger.LogError(ex);}
        }
        if(state==GameState.Running && !WorldManager.IsGamePaused)CycloneWind.WakeLoose(f);
        if (!badSites && GameManager.RunSimulation && !NetworkManager.IsClient && state==GameState.Running && !WorldManager.IsGamePaused)
            try{sites?.Tick(f);}catch(Exception ex){badSites=true; Logger.LogError(ex);}
        if(!badView && !Application.isBatchMode && !GameManager.IsBatchMode)
            try{(visuals??=new Visuals()).Tick(f);}catch(Exception ex){badView=true; Logger.LogError(ex); visuals?.Dispose(); visuals=null;}
        if(!Application.isBatchMode && !GameManager.IsBatchMode)
            try{
                if(!holding){AlienArms.TickMotion();AlienLink.ShowImpacts();}
                HelmetScanner.Tick(holding);
                AlienSplash.Tick(holding,visuals);
            }catch(Exception ex){AlienDirector.Warn(ex);}
        if(state==GameState.Running && !WorldManager.IsGamePaused) (red??=new RedStorm()).Tick(f,visuals);
        FrameWatch.Updated();
    }
    private void OnGUI(){
        if(current==null) return;
        AlienArms.Show();
        HunterSnare.Show();
        AuroraHud.Show();
        Abyss.Show();
        Expeditions.Show();
        Blackout.Show();
        HelmetScanner.Show();
        radio?.Show();
        Rescue.Show();
        if(!badScreen)
            try{MissionBoard.Show();}catch(Exception ex){badScreen=true;Logger.LogError(ex);}
    }
    private void OnDestroy(){
        WorldManager.OnGameDataLoaded-=AvoidOverlap;
        surveyNetwork?.Dispose();
        surveyMap?.Dispose();
        veinInstruments?.Dispose();
        asteroids?.Dispose();
        ClearWeather();
        MissionBoard.Dispose();
        Blackout.Dispose();
        LabBench.Dispose();
        Abyss.Dispose();
        AlienArms.Dispose();
        ExpeditionGear.Dispose();
        ArcSentry.Dispose();
        SentryKit.Dispose();
        AlienCalls.Dispose();
        FieldAudio.Dispose();
        forecast?.Dispose();
        drain?.Dispose();
        rod?.Dispose();
        sites?.Dispose();
        hooks?.UnpatchSelf();
    }
}

[HarmonyPatch]
internal static class Instruments
{
    // If a native event overlaps Category 5, only the capped Titan
    // damage path should run. Keep the native weather visuals and timing.
    [HarmonyPrefix,HarmonyPatch(typeof(WeatherManager),nameof(WeatherManager.DamageDynamicItems))]
    private static bool NativeWear() => !Titan.Read(out var weather) || !weather.InCategoryFive;

    [HarmonyPrefix,HarmonyPatch(typeof(Assets.Scripts.Networks.SolarRadiators),nameof(Assets.Scripts.Networks.SolarRadiators.DamageSolarRadiators))]
    private static bool NativePanelWear() => NativeWear();

    private static bool Signal(LogicType field) => field is LogicType.Mode or LogicType.Time or LogicType.Output or
        LogicType.NextWeatherEventTime or LogicType.NextWeatherHash or LogicType.Horizontal or LogicType.Vertical;
    private static bool InField(WeatherStation sensor)=>sensor && sensor.PrefabName=="StructureWeatherStation" &&
        Titan.IsWorld(WorldManager.CurrentWorldId) && WorldManager.HasGravityAtHeight(sensor.Position.y);
    [HarmonyPostfix, HarmonyPatch(typeof(WeatherStation),nameof(WeatherStation.CanLogicRead),typeof(LogicType))]
    private static void Allow(WeatherStation __instance, LogicType __0, ref bool __result){
        if (Signal(__0) && InField(__instance)) __result=true;
    }
    private static readonly int[] Types={0,Animator.StringToHash("KrakenRain"),Animator.StringToHash("KrakenInversion"),Animator.StringToHash("KrakenSquall"),Animator.StringToHash("KrakenRedLightning"),Animator.StringToHash("KrakenMethaneSnow"),Animator.StringToHash("KrakenDust"),Animator.StringToHash("KrakenSuperstorm"),
        Animator.StringToHash("KrakenShower"),Animator.StringToHash("KrakenMegastorm"),
        Animator.StringToHash("KrakenEquinox"),Animator.StringToHash("KrakenCyclone")};
    [HarmonyPostfix, HarmonyPatch(typeof(WeatherStation),nameof(WeatherStation.GetLogicValue),typeof(LogicType))]
    private static void ReadField(WeatherStation __instance,LogicType __0, ref double __result){
        if(!Signal(__0)||!InField(__instance)||!Titan.Read(out Front f))return;
        __result=__0 switch {
            LogicType.Mode => f.Mode, LogicType.Time => f.Mode==2 ? f.Remaining : f.Until,
            LogicType.NextWeatherEventTime => f.Until,
            LogicType.NextWeatherHash=>Types[f.Kind], LogicType.Output=>f.Mode>0?1:0,
            LogicType.Horizontal=>f.WindAt(__instance.Position.x,__instance.Position.z).Speed, LogicType.Vertical=>f.SeaLevel, _=>__result
        };
    }
    [HarmonyPostfix,HarmonyPatch(typeof(WeatherStation),nameof(WeatherStation.GetExtendedText),new Type[]{})]
    private static void Forecast(WeatherStation __instance,StringBuilder __result){
        if(__result!=null && InField(__instance) && Titan.Read(out Front f)){
            int direction=f.BearingAt(__instance.Position.x,__instance.Position.z);
            __result.Append("\n<color=#FFB466>CAT ").Append(f.Category).Append("  /  ").Append(f.Name).Append(f.Mode==2?" ends in ":" in ")
                .Append((int)Math.Ceiling(f.Mode==2?f.Remaining:f.Until)).Append(" s</color>\n")
                .Append(f.InCyclone?"Funnel ":"From ").Append(Front.Compass(direction)).Append(" ").Append(direction).Append("°")
                .Append(f.Dust>.1f && (f.Kind is 1 or 9) ? "  •  Dust outflow" : "")
                .Append("\n").Append(f.WindAt(__instance.Position.x,__instance.Position.z).Speed.ToString("F1")).Append(" m/s   •   Sea ").Append(f.SeaLevel.ToString("F2")).Append(" m");
            if(f.InCyclone){
                double hours=Front.CycloneHours*f.Remaining/f.CycloneDuration;
                float dx=f.EyeX-__instance.Position.x, dz=f.EyeZ-__instance.Position.z;
                __result.Append("\n").Append(hours.ToString("F2")).Append(" game h left  •  Funnel ")
                    .Append((int)Math.Sqrt(dx*dx+dz*dz)).Append(" m away");
            }
        }
    }

    [HarmonyPostfix, HarmonyPatch(typeof(SolarPanel),nameof(SolarPanel.PowerGenerated))]
    private static void Attenuate(SolarPanel __instance, ref float __result){
        if(Titan.Read(out Front f) && WorldManager.HasGravityAtHeight(__instance.Position.y))
            __result*=f.Transmission*(1f+.20f*Research.Level(16));
    }
    [HarmonyPrefix,HarmonyPatch(typeof(WindTurbineGenerator),nameof(WindTurbineGenerator.CalculateGenerationRate))]
    private static bool AdjustWind(WindTurbineGenerator __instance, ref float __result){
        if(!Titan.Read(out Front f) || !WorldManager.HasGravityAtHeight(__instance.Position.y)) return true;
        __result=0;
        if (!__instance || __instance.IsBeingDestroyed || __instance.IsCursor || __instance.IsBroken ||
            !__instance.IsStructureCompleted || f.Wind<.1f || RoomController.World==null) return false;
        Vector3 p=__instance.Position+Vector3.up*1.5f;
        if (RoomController.IsRoomValid(RoomController.World.GetRoom(p)) || (p.y<f.SeaLevel && Sea.Open(p))) return false;
        // Densely packed air, engineered turbine curve. Brief high output during a squall.
        float local=f.WindAt(p.x,p.z).Speed;
        __result=Front.TurbineOutput(local,__instance.MAXPowerOutput,__instance.MaxPowerOutputStorm,
            f.Mode==2 ? f.Category : 0)*(1f+.05f*Research.Level(14));
        return false;
    }
}





