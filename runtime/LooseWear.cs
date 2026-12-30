using System;

namespace KrakenMare;

// Fraction of an item's maximum durability lost per exposed five-second
// sample. These are gameplay rates. Sample the actual shower footprint,
// precipitation ramps and squall lull instead of a map-wide warning flag.
internal static class LooseWear
{
    internal const int Period = 5;
    // Total damage in every channel counts, including damage before the
    // storm or before reloading a save. Never repair a worse existing hit.
    internal const float CategoryFiveLimit = .80f;

    internal static float Fraction(in Front f, float x, float z)
    {
        if (f.InCategoryFive)
        {
            // A full exposure costs about 55% of an ordinary item's life.
            // The two bands of a squall have a genuine calm between them.
            if (f.Wind <= 2.5f) return 0f;
            double exposure = f.Kind == 3 && f.StormAge >= 185 ? .76 : .55;
            return (float)(exposure * Period / (f.StormAge + f.Remaining));
        }
        // Same 12 m/s threshold and peak rate as the cyclone's ten-second
        // equipment survey, sampled at the position of this loose object.
        if (f.InCyclone)
        {
            float speed = f.WindAt(x,z).Speed;
            return speed <= 12f ? 0f : .01f * Math.Min(1f,(speed * speed - 144f) / 256f);
        }
        float snow = .003f * f.Snow;
        if (f.Mode != 2) return snow; // Only a manually forced snowfall.
        float rainOrDust = Math.Max(f.Rain, f.Dust);
        float amount = f.Kind switch
        {
            1 => .006f * rainOrDust,
            2 => .001f * f.Haze,
            3 => (f.StormAge < 185 ? .005f : .008f) * f.Rain,
            4 => .008f * f.Electric,
            5 => snow,
            6 => .007f * f.Dust,
            7 => .021f * f.Electric,
            8 => .005f * f.RainAt(x, z),
            9 => .007f * rainOrDust,
            10 => (float)(Period / (f.StormAge + f.Remaining)),
            _ => 0f
        };
        // Native snow can replace rain during an existing front. It never
        // applies a second hit in the same sample.
        return Math.Max(snow, amount);
    }
}
