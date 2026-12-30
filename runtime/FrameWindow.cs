using System;

namespace KrakenMare;

// Accumulate stopwatch ticks across camera passes before averaging over frames.
// These are times for submitting work on the CPU. GPU execution is asynchronous.
internal struct SurfaceCosts
{
    internal long Setup, Sky, Snow, Water, Effects;
    internal long Total=>Setup+Sky+Snow+Water+Effects;
    internal void Record(long start,long sky,long snow,long water,long effects,long end)
    {
        Setup+=sky-start;
        Sky+=snow-sky;
        Snow+=water-snow;
        Water+=effects-water;
        Effects+=end-effects;
    }
    internal void Add(in SurfaceCosts frame)
    {
        Setup+=frame.Setup;
        Sky+=frame.Sky;
        Snow+=frame.Snow;
        Water+=frame.Water;
        Effects+=frame.Effects;
    }
}

// Count once per rendered game frame. Keep a bounded sample even if a frame
// limiter is absent. Average FPS is frames / wall time, not mean(1 / dt).
internal sealed class FrameWindow
{
    private readonly double[] samples=new double[4096];
    private double elapsed, update, surface;
    private SurfaceCosts parts;
    internal SurfaceCosts Parts=>parts;
    private int count;
    internal int Count=>count;
    internal double Fps=>count/elapsed;
    internal double AverageMs=>1000*elapsed/count;
    internal double UpdateMs=>1000*update/count;
    internal double SurfaceMs=>1000*surface/count;
    internal double P95Ms=>samples[(count*95+99)/100-1]*1000;
    internal double WorstMs=>samples[count-1]*1000;

    internal bool Add(double seconds,double updateSeconds,double surfaceSeconds,SurfaceCosts costs=default)
    {
        if(!(seconds>0) || !double.IsFinite(seconds))return false;
        samples[count++]=seconds;
        elapsed+=seconds;
        update+=updateSeconds;
        surface+=surfaceSeconds;
        parts.Add(costs);
        if(elapsed<10 && count<samples.Length)return false;
        Array.Sort(samples,0,count);
        return true;
    }

    internal void Clear()
    {
        count=0;
        parts=default;
        elapsed=update=surface=0;
    }
}
