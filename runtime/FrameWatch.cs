using UnityEngine;
using Assets.Scripts;
using Assets.Scripts.Inventory;
using Assets.Scripts.Objects;
using Stopwatch=System.Diagnostics.Stopwatch;

namespace KrakenMare;

// Short, local samples at landing and around a cyclone. No HUD, frame limiter,
// GPU readback or changes to graphics preferences. Omit pauses, unfocused
// windows and frames where the Titan surface camera wasn't used.
internal static class FrameWatch
{
    private static readonly FrameWindow window=new();
    private static long last, updateTicks, warmup;
    private static SurfaceCosts frame;
    private static int reports;
    private static bool enabled, landed;
    private const int Windows=3;
    private enum Sample { None, Before, Approach, Arrival, Middle, Departure, Near, After }
    private static Sample sample;
    private static int seed, completed, idle, passes, totalPasses;
    internal static long Start()=>enabled ? Stopwatch.GetTimestamp() : 0;
    internal static void Surface(long start,long sky,long snow,long water,long effects)
    {
        if(start==0)return;
        frame.Record(start,sky,snow,water,effects,Stopwatch.GetTimestamp());
        passes++;
    }

    internal static void Reset()
    {
        reports=0;
        sample=Sample.None;
        seed=completed=idle=passes=totalPasses=0;
        enabled=landed=false;
        last=updateTicks=0;
        frame=default;
        warmup=Stopwatch.Frequency*5;
        window.Clear();
    }

    private static float EyeDistance(in Front f)
    {
        var camera=CameraController.CurrentCamera;
        if(!camera)return float.PositiveInfinity;
        var p=camera.transform.position;
        return new Vector2(p.x-f.EyeX,p.z-f.EyeZ).magnitude;
    }

    // Sky retains the outgoing cyclone for 26 s after the forecast switches.
    // Compare clear weather on each side, visual approach, and active wind.
    // Also capture a close pass even if it falls between scheduled windows.
    private static Sample Phase(in Front f)
    {
        if(f.Kind!=11 && f.Sky.Kind!=11)return Sample.None;
        int eventSeed=f.Kind==11 ? f.StormSeed : f.Sky.Seed;
        if(seed!=eventSeed){
            seed=eventSeed;
            completed=0;
            sample=Sample.None;
            window.Clear();
            totalPasses=0;
        }
        if(f.Kind!=11)
            return f.Sky.Age>=f.Sky.Length+30 && f.Sky.Age<f.Sky.Length+90 ? Sample.After : Sample.None;
        if(f.Until>Front.HorizonLead)
            return f.Until<=Front.HorizonLead+60 ? Sample.Before : Sample.None;
        if(!f.InCyclone)return Sample.Approach;
        if(!Done(Sample.Near) && (sample==Sample.Near || EyeDistance(f)<180f))return Sample.Near;
        double fraction=f.StormAge/f.CycloneDuration;
        return fraction<.49 ? Sample.Arrival : fraction<.80 ? Sample.Middle : Sample.Departure;
    }

    private static bool Done(Sample stage)=>(completed & (1<<(int)stage))!=0;

    private static void Report(in Front f)
    {
        string label, extra="";
        if(reports<Windows)label=$"{++reports}/{Windows}";
        else {
            completed|=1<<(int)sample;
            label=$"cyclone {sample}";
            extra=$"  surface passes {totalPasses}";
            if(f.InCyclone){
                float distance=EyeDistance(f);
                if(float.IsFinite(distance))extra+=$"  eye at end {distance:F0} m";
            }
        }
        double ms=1000d/Stopwatch.Frequency/window.Count;
        var parts=window.Parts;
        Debug.Log($"Titan performance {label}  {window.Count} frames at {window.Fps:F1} FPS  "+
            $"mean {window.AverageMs:F2} ms  p95 {window.P95Ms:F2} ms  worst {window.WorstMs:F2} ms  "+
            $"Titan CPU per frame (LateUpdate {window.UpdateMs:F2} ms, surface setup {window.SurfaceMs:F2} ms)  "+
            $"{Screen.width}x{Screen.height}  {Screen.currentResolution.refreshRateRatio.value:F1} Hz  "+
            $"VSync {QualitySettings.vSyncCount}  target {Application.targetFrameRate}{extra}  "+
            $"build {Titan.Version}  weather {f.Kind}/{f.Mode}  "+
            $"setup {parts.Setup*ms:F3}  sky {parts.Sky*ms:F3}  snow {parts.Snow*ms:F3}  "+
            $"water {parts.Water*ms:F3}  effects {parts.Effects*ms:F3} ms");
        window.Clear();
        totalPasses=0;
        enabled=reports<Windows;
    }

    internal static void Begin(bool playing)
    {
        if(idle>0){idle--;return;}
        if(!landed){
            if(!playing)return;
            var human=InventoryManager.ParentHuman;
            if(!MissionRadio.OnTitan(human) || human.ParentSlot?.Parent is LanderCapsule pod &&
               (pod.IsDescending || !pod.IsOpen))return;
            landed=true;
        }
        enabled=playing && Application.isFocused;
        Front f=default;
        if(enabled && reports>=Windows){
            var stage=Titan.Read(out f) ? Phase(f) : Sample.None;
            if(stage!=sample){
                // Never mix different weather phases in a single sample.
                sample=stage;
                window.Clear();
                totalPasses=0;
                last=0;
            }
            enabled=stage!=Sample.None && !Done(stage);
            if(!enabled)idle=30;
        }
        if(!enabled){
            last=updateTicks=0;
            frame=default;
            passes=0;
            return;
        }
        long now=Stopwatch.GetTimestamp();
        if(last!=0 && frame.Total>0){
            long delta=now-last;
            double hz=Stopwatch.Frequency;
            if(warmup>0)warmup-=delta;
            else {
                totalPasses+=passes;
                if(window.Add(delta/hz,updateTicks/hz,frame.Total/hz,frame)){
                    if(reports<Windows)Titan.Read(out f);
                    Report(f);
                }
            }
        }
        last=now;
        passes=0;
        updateTicks=0;
        frame=default;
    }
    internal static void Updated()
    {
        if(enabled)updateTicks=Stopwatch.GetTimestamp()-last;
    }
}
