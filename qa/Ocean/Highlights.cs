using UnityEngine;
namespace KrakenMare;

internal sealed partial class Visuals
{
    // Stand-ins for VisualSky and Visuals, which require Unity's live scene.
    private static readonly Vector3 Saturn = new(0f, .25881905f, .96592583f);
    private static int smoothCalls;
    private static float Smooth(float a, float b, float value)
    {
        ++smoothCalls;
        float t = Mathf.Clamp01((value - a) / (b - a));
        return t * t * (3f - 2f * t);
    }

    private static void CheckHighlights()
    {
        Color horizon = new(.16f,.24f,.5f), glint = new(.9f,.75f,.6f), saturnLight = new(.644f,.536f,.415f);
        System.Random rng = new(533);
        int count = 0, priorRamps = 0, actualRamps = 0;
        foreach (float angle in new[] {0f, 1.7f, 3.14f})
        foreach (float y in new[] {-1f,-.13f,-.12f,-.10f,-.08f,0f,.14f,.48f,.94f,1f})
        foreach (float day in new[] {0f,.35f,1f})
        foreach (float transmission in new[] {0f,.00001f,.79f})
        foreach (float mist in new[] {0f,.63f,1f})
        {
            float radius = MathF.Sqrt(1f-y*y);
            Vector3 sun = new(radius*MathF.Sin(angle),y,radius*MathF.Cos(angle));
            float breeze = rng.NextSingle(), energy = .17f + .61f * breeze + .22f * rng.NextSingle();
            WaterHighlights lights = new(sun,glint,saturnLight,horizon,transmission,day,mist,energy);
            float invSolarBearing = 1f / Mathf.Sqrt(sun.x * sun.x + sun.z * sun.z + .0001f);
            float solarLane = Smooth(-.12f, .14f, sun.y) * (1f - Smooth(.48f, .94f, sun.y)) * (1f - mist);
            float direct = Smooth(-.08f, .16f, sun.y) * (1f - .89f * mist);
            float inverseWidth = 1f / (.003f + .025f * energy);
            Color saturated = glint * (1.33f * direct);
            Color pale = saturnLight * (.38f * transmission * (1f - day));
            float silverLight = transmission * (1f - day);
            for (int i=0; i<512; ++i)
            {
                Vector3 ray = i switch
                {
                    0 => sun,
                    1 => Saturn,
                    2 => new(0f, .77f, MathF.Sqrt(1f-.77f*.77f)),
                    3 => new(0f, .92f, MathF.Sqrt(1f-.92f*.92f)),
                    4 => new(0f, MathF.BitDecrement(.77f), MathF.Sqrt(1f-.77f*.77f)),
                    5 => new(0f, MathF.BitDecrement(.92f), MathF.Sqrt(1f-.92f*.92f)),
                    _ => new Vector3(rng.NextSingle()-.5f, rng.NextSingle()-.5f, rng.NextSingle()-.5f).normalized
                };
                float rx = ray.x, ry = ray.y, rz = ray.z, fresnel = rng.NextSingle();
                Color expected = new(.07f,.15f,.19f), actual = expected;
                // The previous shader evaluated two ramps for each enabled light.
                priorRamps += (solarLane != 0f ? 2 : 0) + (silverLight != 0f ? 2 : 0);
                int start = smoothCalls;
                Color shimmer = lights.Shade(rx,ry,rz,fresnel,breeze,ref actual,out float alpha);
                actualRamps += smoothCalls - start;

                // Original continuous evaluation, including both zero-light paths.
                float solarDistance = Mathf.Max(0f, 1f - (rx * sun.x + ry * sun.y + rz * sun.z));
                float planetaryDistance = Mathf.Max(0f, 1f - (ry * Saturn.y + rz * Saturn.z));
                float solar = 1f / (1f + inverseWidth * solarDistance);
                float planetary = 1f / (1f + 125f * planetaryDistance);
                float contrast = .32f + .68f * fresnel;
                expected += saturated * (solar * solar * contrast) + pale * (planetary * planetary);
                float horizontal = 1f / Mathf.Sqrt(.0001f + rx * rx + rz * rz);
                float alignment = (rx * sun.x + rz * sun.z) * invSolarBearing * horizontal;
                float lane = solarLane * Smooth(.938f, 1f, alignment) * Smooth(.92f, .21f, ry);
                float silver = silverLight * Smooth(.95f, 1f, rz * horizontal) * Smooth(.77f, .16f, ry);
                expected += glint * (.114f * lane) + saturnLight * (.17f * silver);
                Color tint = Color.Lerp(Color.Lerp(horizon, glint, solar + lane), saturnLight, silver * 1.7f);
                float opacity = Mathf.Min(.90f, .14f + .39f * solar * direct + .08f * breeze + .46f * lane + .71f * silver);
                Check(actual.Equals(expected) && shimmer.Equals(tint) && alpha == opacity,"Ocean highlight mismatch");
                ++count;
            }
        }
        Console.WriteLine($"Matched all {count} ocean highlight samples, including dark, daylight and twilight.");
        Check(actualRamps>0 && actualRamps<priorRamps/4, "Off-axis reflection ramps still evaluated");
        Console.WriteLine($"Reflection ramps evaluated {actualRamps}/{priorRamps} across all sampled rays.");
    }
}
