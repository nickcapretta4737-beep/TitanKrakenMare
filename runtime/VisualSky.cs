using System;
using UnityEngine;

namespace KrakenMare;

internal sealed partial class Visuals
{
    private const int SkyColumns = 128, SkyRows = 44;
    private const int HorizonRow = 12, SkyStride = SkyColumns + 1;
    private const int DeckStart = HorizonRow * SkyStride;
    private const int DiscBands = 64, DiscArcs = 72;
    // Art-directed angular scale, retaining the gas giant's oblateness.
    private const float SaturnRadius = .08118f;
    private static readonly Vector3 Saturn = new(0f, .25881905f, .96592583f);
    private static readonly Vector3 SaturnNorth = new(0f, .96592583f, -.25881905f);
    private Mesh sky, cirrus, banks, planet, rings, halo;
    private Material skyMat, cirrusMat, banksMat, planetMat, ringsMat, haloMat;
    private Vector3[] skyDirections, discNormal;
    private Vector2[] upperProjection, lowerProjection, skyUv;
    private Vector2 upperShift, lowerShift;
    private Color[] skyTint, upperTint, lowerTint, discTint, ringTint, sunTint;
    private readonly Plane[] skyPlanes = new Plane[6];
    private LightingSample skySample, saturnSample;
    private float lastBurst, lastCharge, lastSnow, lastDust;
    private float[] discAlbedo, discAlpha;
    private Vector3[] ringPos;
    private float[] ringAlpha, ringAlbedo;
    private float saturnTransmission;

    // The dome and Saturn are fixed in world directions. Colour changes
    // slowly with the orbit, independently of camera and texture motion.
    // Bound both the elapsed forecast time and the changes in lighting.
    private struct LightingSample
    {
        private Vector3 direction;
        private double at;
        private float daylight, transmission, haze;

        internal bool Refresh(double now, Vector3 sun, float day, float opacity, float mist, bool force)
        {
            if (!force && now >= at && now - at < .09 && (direction - sun).sqrMagnitude < .000001f &&
                Mathf.Abs(daylight - day) < .002f && Mathf.Abs(transmission - opacity) < .002f &&
                Mathf.Abs(haze - mist) < .002f) return false;
            at = now;
            direction = sun;
            daylight = day;
            transmission = opacity;
            haze = mist;
            return true;
        }
    }

    // A periodic, warped octave field for the cloud decks and the two
    // short-wave spectra. Every octave joins at the tile boundaries.
    private static float RandomAt(int x, int y, int mask)
    {
        unchecked
        {
            uint n = (uint)(x & mask) * 1597334677u ^ (uint)(y & mask) * 3812015801u ^ 273401597u;
            n ^= n >> 16; n *= 2246822519u; n ^= n >> 13; n *= 3266489917u; n ^= n >> 16;
            return (n & 65535u) * (1f / 65535f);
        }
    }

    private static float Noise(float u, float v, int period)
    {
        float x = u * period, y = v * period;
        int i = (int)Math.Floor(x), j = (int)Math.Floor(y), m = period - 1;
        float a = x - i, b = y - j;
        a *= a * (3f - 2f * a);
        b *= b * (3f - 2f * b);
        float p = RandomAt(i, j, m), q = RandomAt(i + 1, j, m);
        float r = RandomAt(i, j + 1, m), s = RandomAt(i + 1, j + 1, m);
        return (p + a * (q - p)) * (1f - b) + (r + a * (s - r)) * b;
    }

    private Texture2D Tile(string name, int size, Color32[] pixels)
    {
        var result = Own(new Texture2D(size, size, TextureFormat.RGBA32, true), name);
        result.wrapMode = TextureWrapMode.Repeat;
        result.anisoLevel = 4;
        result.filterMode = FilterMode.Trilinear;
        result.SetPixels32(pixels);
        result.Apply(true, true);
        return result;
    }

    // Smoothly join overlapping vapour plumes, keeping the optical
    // thickness of each lobe. Wrap the stamps before sampling turbulence
    // so a drifting bank remains continuous across the texture boundary.
    private static void Plume(float[] height, float x, float z, float rx, float rz, float thickness)
    {
        const int size = CloudMapSize;
        x *= size; z *= size; rx *= size; rz *= size;
        int endX = (int)Math.Ceiling(x + rx), endZ = (int)Math.Ceiling(z + rz);
        for (int j = (int)Math.Floor(z - rz); j <= endZ; ++j)
        {
            float v = (j - z) / rz;
            float radius = 1f - v*v;
            int row = (j & (size-1)) * size;
            for (int i = (int)Math.Floor(x - rx); i <= endX; ++i)
            {
                float u = (i - x) / rx;
                float section = radius - u*u;
                if (section <= 0f) continue;
                float h = thickness * (float)Math.Sqrt(section);
                int k = row + (i & (size-1));
                float join = Math.Max(0f, .16f - Math.Abs(h-height[k]));
                height[k] = Math.Max(height[k], h) + 1.5625f * join * join;
            }
        }
    }

    private static float[] Billows()
    {
        const int size = CloudMapSize;
        var field = new float[size * size];
        // Clusters of broad banks and their smaller windward towers.
        // A continuous distribution of radii avoids a cellular grid.
        var random = new System.Random(7319);
        float R() => (float)random.NextDouble();
        for (int p = 0; p < 24; ++p)
        {
            float x = R(), z = R();
            float radius = .032f + .066f*R();
            float dense = .42f + .55f*R();
            Plume(field, x, z, 1.28f*radius, .82f*radius, dense);
            for (int lobe = 0; lobe < 17; ++lobe)
            {
                float angle = R() * 6.2831853f;
                float reach = radius * (.5f + .79f * R());
                float u = x + 1.24f * reach * (float)Math.Cos(angle);
                float v = z + .79f * reach * (float)Math.Sin(angle);
                float r = (.18f + .46f * R()) * radius;
                float cloud = dense * (.46f + .62f*R());
                Plume(field, u, v, 1.09f*r, r, cloud);
                for (int q = 0; q < 4; ++q)
                {
                    float w = r * (.21f + .36f*R());
                    Plume(field, u + r*(2f*R()-1f), v + r*(2f*R()-1f), w, w, cloud * (.34f + .36f*R()));
                }
            }
        }
        return field;
    }

    private static float Relief(float[] map, float u, float v)
    {
        const int size = CloudMapSize, mask = size-1;
        float x = u*size, z = v*size;
        int i = (int)Math.Floor(x), j = (int)Math.Floor(z);
        x -= i; z -= j;
        int a = i & mask, b = (i+1) & mask, r = (j & mask)*size, s = ((j+1) & mask)*size;
        return (1f-z)*(map[r+a]*(1f-x)+map[r+b]*x) + z*(map[s+a]*(1f-x)+map[s+b]*x);
    }

    private static Color32[] CloudPixels(bool high)
    {
        const int size = CloudMapSize, mask = size-1;
        var pixels = new Color32[size*size];
        var shape = high ? null : Billows();
        var depth = high ? null : new float[pixels.Length];
        for (int i = 0; i < pixels.Length; ++i)
        {
            float u = (i % size + .5f) / size, v = (i / size + .5f) / size;
            float a = Noise(u+.21f, v-.63f, 4) - .5f;
            float b = Noise(u-.25f, v+.41f, 8) - .5f;
            if (high)
            {
                // High, thin streaks curl away from the lower deck. Use
                // integer-frequency shears so all filaments wrap cleanly.
                float x = u + .12f*a;
                float y = v + .13f*a + .032f*b;
                float veil = Noise(x+.37f,y-.15f,4);
                float shear = y + .011f * (Noise(x, y, 16) - .5f) + .004f * (Noise(x, y, 32) - .5f);
                float wisp = .44f * Noise(x,shear*4f,8) + .31f * Noise(x+y,shear*6f,16)
                    + .17f * Noise(x-y,shear*5f,32) + .08f * Noise(x+y,shear*2f,64);
                float alpha = Smooth(.28f,.80f,veil) * Smooth(.18f,.86f,wisp);
                pixels[i] = new Color(.92f + .08f*wisp,.959f + .04f*wisp,1f,alpha);
                continue;
            }
            // Perturb a smooth optical thickness field rather than
            // thresholding a fractal. Coarse rolls carry fine wisps.
            float x0 = u + .068f*a + .029f*b, z0 = v + .062f*b - .029f*a;
            float c = Noise(x0+z0, z0, 16)-.5f;
            float d = Noise(x0, z0-x0, 32)-.5f;
            float e = Noise(x0-z0, z0+x0,64)-.5f;
            float f = Noise(x0,z0,128)-.5f;
            float fine = Noise(x0+z0, z0, 128)-.5f;
            float x1 = x0+.019f*c+.011f*d+.006f*e+.004f*f;
            float z1 = z0-.017f*d+.012f*c-.006f*e+.004f*fine;
            float h = Relief(shape,x1,z1);
            float edge = Relief(shape,x1+.01f*c,z1-.014f*d);
            float vapour = .141f*c+.113f*d+.101f*e+.068f*f+.038f*fine;
            depth[i] = Math.Max(0f,.71f*h+.29f*edge+vapour);
        }
        if (high) return pixels;
        // Integrate light through the nearby windward billows once, at
        // creation. Direct solar glow and weather tint remain dynamic.
        for (int j = 0, k = 0; j < size; ++j)
        for (int i = 0; i < size; ++i, ++k)
        {
            float h = depth[k];
            float near = depth[((j+2)&mask)*size+((i-3)&mask)];
            float mid = depth[((j+5)&mask)*size+((i-8)&mask)];
            float far = depth[((j+10)&mask)*size+((i-18)&mask)];
            float back = depth[((j-3)&mask)*size+((i+4)&mask)];
            float screen = .46f*near + .36f*mid + .18f*far;
            float edge = Smooth(-.105f,.30f,.64f*h+.36f*back-screen);
            float opacity = Smooth(.026f,.57f,h);
            float light = .73f - .24f*Smooth(.21f,1f,h) + .34f*edge + .096f*(1f-opacity);
            pixels[k] = new Color(light, .932f*light+.028f, .825f*light+.101f, opacity);
        }
        return pixels;
    }

    private Texture2D BuildStratus(bool high)
    {
        const int size = CloudMapSize;
        var pixels = CloudPixels(high);
        var map=high ? iceOpacity : poolOpacity;
        for (int i = 0; i < pixels.Length; ++i) map[i] = pixels[i].a;
        return Tile(high ? "polar ice cirrus" : "hydrocarbon cloud banks", size, pixels);
    }

    private static int[] Grid(int width, int height)
    {
        var tri = new int[width * height * 6];
        for (int z = 0, k = 0; z < height; ++z)
        for (int x = 0; x < width; ++x)
        {
            int a = x + z * (width + 1), b = a + width + 1;
            tri[k++] = a; tri[k++] = b; tri[k++] = a + 1;
            tri[k++] = b; tri[k++] = b + 1; tri[k++] = a + 1;
        }
        return tri;
    }

    private void BuildSky()
    {
        int n = SkyStride * (SkyRows + 1);
        skyDirections = new Vector3[n];
        skyTint = new Color[n];
        // The cloud fade is exactly zero through the horizon row. Retain
        // that row for interpolation, omit the invisible lower hemisphere.
        int m = n - DeckStart;
        upperProjection = new Vector2[m];
        lowerProjection = new Vector2[m];
        skyUv = new Vector2[m];
        upperTint = new Color[m];
        lowerTint = new Color[m];
        skySample = saturnSample = default;
        upperShift = lowerShift = new Vector2(float.NaN, float.NaN);
        for (int row = 0, k = 0; row <= SkyRows; ++row)
        {
            // Increase resolution near the horizon at the existing vertex
            // budget, without the abrupt changes of slope of a tangent map.
            float angle = row < HorizonRow ? .5f*Mathf.PI*(row-HorizonRow)/HorizonRow :
                .5f*Mathf.PI*Mathf.Pow((row-HorizonRow)/(float)(SkyRows-HorizonRow),1.22f);
            float y = Mathf.Sin(angle), radius = Mathf.Cos(angle);
            float reach = SkyReach(y);
            for (int col = 0; col <= SkyColumns; ++col, ++k)
            {
                float az = col * (2f * Mathf.PI / SkyColumns);
                Vector3 d = skyDirections[k] = new Vector3(Mathf.Sin(az) * radius, y, Mathf.Cos(az) * radius);
                if (k < DeckStart) continue;
                upperProjection[k-DeckStart] = DeckUv(true,d.x*reach,d.z*reach);
                lowerProjection[k-DeckStart] = DeckUv(false,d.x*reach,d.z*reach);
            }
        }
        sky = MeshFor("tholin sky", skyDirections, new Vector2[n], Grid(SkyColumns, SkyRows));
        var rays = new Vector3[m];
        Array.Copy(skyDirections, DeckStart, rays, 0, m);
        int[] grid = Grid(SkyColumns, SkyRows-HorizonRow);
        cirrus = MeshFor("upper stratosphere", rays, skyUv, grid);
        banks = MeshFor("polar banks", rays, skyUv, grid);
        skyMat = Paint("photochemical haze", 2941);
        cirrusMat = Paint("high wisps", 2946, BuildStratus(true));
        banksMat = Paint("drifting methane", 2947, BuildStratus(false));
        BuildSaturn();

        // A very small solar aureole lies within the far broader, diffuse
        // scattering lobe. The native sun still drives lighting and physics.
        var disk = new Vector3[6 * 49];
        sunTint = new Color[disk.Length];
        float[] radii = { 0f, .00049f, .0011f, .005f, .021f, .088f };
        for (int r = 0, k = 0; r < radii.Length; ++r)
        for (int a = 0; a <= 48; ++a, ++k)
        {
            float theta = a * (2f * Mathf.PI / 48f);
            disk[k] = new Vector3(Mathf.Cos(theta), Mathf.Sin(theta), 0f) * radii[r];
        }
        halo = MeshFor("solar aureole", disk, new Vector2[disk.Length], Grid(48, 5));
        haloMat = Paint("occluded sun", 2942);
    }

    private void BuildSaturn()
    {
        // Oblate spheroid with normal and illumination at each latitude.
        const float polar = .902f;
        int count = (DiscBands + 1) * (DiscArcs + 1);
        var disc = new Vector3[count];
        discTint = new Color[count];
        discNormal = new Vector3[count];
        discAlbedo = new float[count];
        discAlpha = new float[count];
        for (int j = 0, k = 0; j <= DiscBands; ++j)
        for (int i = 0; i <= DiscArcs; ++i, ++k)
        {
            float a = Mathf.PI * (i / (float)DiscArcs - .5f);
            float b = Mathf.PI * (j / (float)DiscBands - .5f);
            float x = Mathf.Sin(a) * Mathf.Cos(b), z = Mathf.Cos(a) * Mathf.Cos(b), y = Mathf.Sin(b);
            disc[k] = new Vector3(x, polar * y, 0f);
            // The belts and limb are fixed in the disc mesh. Only the
            // lighting and transmission need to follow the orbit each frame.
            Vector3 normal = discNormal[k] = new Vector3(x, y / polar, -z).normalized;
            float lat = normal.y;
            float belts = .98f + .032f * Mathf.Sin(33f * lat) + .035f * Mathf.Cos(67f * lat)
                + .012f * Mathf.Cos(113f * lat) - .18f * Smooth(.60f, .96f, Mathf.Abs(lat));
            discAlbedo[k] = belts * (.77f + .23f * -normal.z);
            discAlpha[k] = Smooth(.005f, .17f, -normal.z);
        }
        planet = MeshFor("Saturn", disc, new Vector2[count], Grid(DiscArcs, DiscBands));
        planetMat = Paint("Saturn bands", 2943);
        // Preserve a low ring angle while opening it enough to resolve
        // the inner dark band and the Cassini division through the haze.
        const int steps = 128, bands = 54;
        int n = (bands + 1) * (steps + 1);
        ringPos = new Vector3[n];
        ringAlpha = new float[n];
        ringAlbedo = new float[n];
        ringTint = new Color[n];
        var projected = new Vector3[n];
        for (int j = 0, k = 0; j <= bands; ++j)
        {
            float r = 1.14f + 1.2f * j / bands;
            float dust = r < 1.23f ? .07f : r < 1.49f ? .29f : r < 1.94f ? .95f :
                r < 2.02f ? .045f : r < 2.22f ? .66f : r < 2.27f ? .46f : r > 2.30f && r < 2.33f ? .23f : .0f;
            float albedo = .86f + .055f * Mathf.Sin(158f * r) + .064f * Mathf.Sin(77f * r);
            for (int i = 0; i <= steps; ++i, ++k)
            {
                float theta = i * (2f * Mathf.PI / steps);
                float x = r * Mathf.Cos(theta), z = r * Mathf.Sin(theta);
                ringPos[k] = new Vector3(x, 0f, z);
                projected[k] = new Vector3(x, .099f * z, 0f);
                ringAlbedo[k] = albedo;
                ringAlpha[k] = (Mathf.Abs(x) < 1f && z > 0f) ? 0f : dust;
            }
        }
        rings = MeshFor("equatorial ring plane", projected, new Vector2[n], Grid(steps, bands));
        ringsMat = Paint("ring ice", 2944);
    }

    private void ShadeSky(float visibleAir)
    {
        float dusk = Smooth(-.23f, -.02f, sun.y) * (1f - Smooth(.025f, .31f, sun.y)) * (1f-weather.Night.Depth);
        float aureole = Smooth(-.20f, .10f, sun.y) * (1f - .76f * mist) * (1f-weather.Night.Depth);
        Color light = glint * (.34f * aureole);
        Color upper = Color.Lerp(Color.Lerp(zenith, horizon, .93f), new Color(.98f,.87f,.72f), day*(1f-mist)*.69f);
        Color lower = Color.Lerp(Color.Lerp(zenith, horizon, .83f), new Color(1f,.838f,.651f), day*(1f-.91f*mist)*.67f*(1f-charge));
        float high = visibleAir * DeckOpacity(true), low = visibleAir * DeckOpacity(false);
        // Each latitude shares the same gradient and cloud opacity. Both
        // decks see the same solar direction and lightning as the dome.
        for (int row = 0; row < skyDirections.Length; row += SkyStride)
        {
            float y = skyDirections[row].y;
            Color baseTint = Color.Lerp(horizon, zenith, Smooth(-.022f, .94f, Mathf.Sqrt(Mathf.Max(0f, y))));
            float fade = DeckFade(y);
            for (int i = row; i < row + SkyStride; ++i)
            {
                Vector3 d = skyDirections[i];
                float dot = Vector3.Dot(sun, d);
                float falloff = 1f / (1.0f + (1f - dot) * 9.3f);
                Color gradient = baseTint + light * (falloff * (.42f + .58f * falloff));
                gradient += new Color(.23f, .084f, .004f) * (dusk * falloff);
                float flash = burst > 0f ? CloudGlow(d) : 0f;
                if (flash > 0f) gradient += Scarlet * (.59f * flash);
                skyTint[i] = Tint(gradient, air);
                if (i < DeckStart) continue;
                float glancing = Mathf.Max(0f, dot);
                glancing *= glancing;
                float glare = .35f * day * glancing * glancing;
                Color ice = upper + glint * glare, pool = lower + glint * (glare * .54f);
                if (flash > 0f)
                {
                    ice += Scarlet * (.65f * flash);
                    pool += Scarlet * (.91f * flash);
                }
                upperTint[i-DeckStart] = Tint(ice, high * fade);
                lowerTint[i-DeckStart] = Tint(pool, low * fade);
            }
        }
        sky.colors = skyTint;
        cirrus.colors = upperTint;
        banks.colors = lowerTint;
        lastBurst = burst;
        lastCharge = charge;
        lastSnow = snow;
        lastDust = dust;
    }

    private void DrawSky()
    {
        GeometryUtility.CalculateFrustumPlanes(viewing, skyPlanes);
        float visibleAir = air * (1f - submerged);
        bool changed = burst > 0f || lastBurst > 0f || charge != lastCharge || snow != lastSnow || dust != lastDust;
        if (skySample.Refresh(visualTime, sun, day, visibleAir, mist, changed)) ShadeSky(visibleAir);
        Submit(sky, skyMat, Matrix4x4.TRS(eye, Quaternion.identity, Vector3.one * (clip * .970f)));
        saturnTransmission = 0f;
        if (visibleAir < .001f) return;
        float distance = clip * .94f;
        Vector3 centre = eye + sun * distance;
        if (sun.y > -.05f && GeometryUtility.TestPlanesAABB(skyPlanes, new Bounds(centre, Vector3.one * (.18f * distance))))
        {
            float glow = visibleAir * Smooth(-.05f, .115f, sun.y) * (1f - .86f * mist) * (1f-weather.Night.Depth);
            Color gold = Tint(new Color(1f, .945f, .70f), 1f);
            for (int i = 0; i < sunTint.Length; i += 49)
            {
                float gain = (i / 49) switch { 0 => .93f, 1 => .89f, 2 => .68f, 3 => .45f, 4 => .17f, _ => 0f };
                gold.a = gain * glow;
                for (int j = i; j < i+49; ++j) sunTint[j] = gold;
            }
            halo.colors = sunTint;
            Submit(halo, haloMat, Matrix4x4.TRS(centre, Quaternion.LookRotation(sun), Vector3.one * distance));
        }
        DrawSaturn(visibleAir);
        DrawDeck(true, cirrus, cirrusMat, upperProjection, ref upperShift);
        DrawDeck(false, banks, banksMat, lowerProjection, ref lowerShift);
    }

    private void DrawDeck(bool upper, Mesh deck, Material paint, Vector2[] projection, ref Vector2 previous)
    {
        Vector2 uv = DeckOffset(upper);
        if (!uv.Equals(previous))
        {
            for (int i = 0; i < projection.Length; ++i) skyUv[i] = uv + projection[i];
            deck.uv = skyUv;
            previous = uv;
        }
        Submit(deck, paint, Matrix4x4.TRS(eye, Quaternion.identity, Vector3.one * (clip * (upper ? .89f : .87f))));
    }

    private void DrawSaturn(float visibility)
    {
        // A brief clearing in an otherwise nearly opaque sky. Atmospheric
        // transmission is an artistic allowance, with an actual night side
        // and the same changing solar direction as the terrain.
        float thinning = .58f + .26f * Mathf.Cos(time * .0142f) + .16f * Mathf.Cos(time * .0416f);
        saturnTransmission = visibility * (.27f + .49f * thinning) *
            (1f - Smooth(.09f, .82f, mist)) * (1f - .87f * rain);
        if (saturnTransmission < .002f) return;
        // Keep the reflection available to the sea even with the disc
        // offscreen. The outer ring reaches 2.34 equatorial radii.
        float distance = clip * .92f, radius = SaturnRadius * distance;
        Vector3 centre = eye + Saturn * distance;
        if (!GeometryUtility.TestPlanesAABB(skyPlanes, new Bounds(centre, Vector3.one * (4.7f * radius)))) return;
        if (saturnSample.Refresh(visualTime, sun, day, saturnTransmission, mist, false)) ShadeSaturn();
        var matrix = Matrix4x4.TRS(centre, Quaternion.LookRotation(Saturn, Vector3.up), Vector3.one * radius);
        Submit(planet, planetMat, matrix);
        Submit(rings, ringsMat, matrix);
    }

    private void ShadeSaturn()
    {
        Vector3 light = new(sun.x, Vector3.Dot(SaturnNorth, sun), Vector3.Dot(Saturn, sun));
        for (int k = 0; k < discTint.Length; ++k)
        {
            float sunlit = Mathf.Sqrt(Mathf.Max(0f, .033f + Vector3.Dot(discNormal[k], light)));
            Color c = Color.Lerp(new Color(.068f, .083f, .11f), saturnLight * discAlbedo[k], sunlit);
            discTint[k] = Tint(c, saturnTransmission * discAlpha[k]);
        }
        for (int k = 0; k < ringTint.Length; ++k)
        {
            Vector3 p = ringPos[k];
            float behind = Mathf.Min(0f, Vector3.Dot(p, light));
            float shadow = Smooth(.88f, 1.05f, p.sqrMagnitude - behind * behind);
            Color c = saturnLight * (ringAlbedo[k] * (.26f + .74f * shadow));
            ringTint[k] = Tint(c, Mathf.Clamp01(1.23f * saturnTransmission * ringAlpha[k]));
        }
        planet.colors = discTint;
        rings.colors = ringTint;
    }
}
