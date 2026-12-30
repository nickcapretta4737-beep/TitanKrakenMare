using System;
using UnityEngine;

namespace KrakenMare;

internal sealed partial class Visuals
{
    private float charge, burst, channelGain;
    private Vector3 cellLight, cellEnd;
    private static readonly Color Scarlet = new(1f, .084f, .034f);
    private const int Channels = 1600;
    private Mesh plasma;
    private Material plasmaMat;
    private Color[] ionColor;
    private Vector3[] ionPosition;
    private Vector2[] ionUv;
    private int[] ionIndices;
    private int ionCount, channelKey;
    private readonly Vector2[] mainPath = new Vector2[129];
    private readonly Vector2[] limbPath = new Vector2[33];
    private readonly Vector2[] tendrilPath = new Vector2[17];
    private uint arcState;
    private Vector3 bearing, tangent;

    private void StormLight()
    {
        charge = Mathf.Clamp01(weather.Electric) * (1f - submerged);
        burst = channelGain = 0f;
        if (charge <= .001f) return;
        // Steady brick-red cloud bases remain visible between discharges,
        // and are the only source of sky illumination with reduced flashes.
        Color low = Color.Lerp(new Color(.37f, .098f, .105f), new Color(.64f, .168f, .092f), day);
        Color high = Color.Lerp(new Color(.142f, .038f, .073f), new Color(.255f, .079f, .096f), day);
        if (weather.Kind == 7)
        {
            // Scarlet snow light below, colder cloud shadows overhead.
            low = Color.Lerp(low, new Color(.71f, .232f, .205f), .46f * weather.Snow);
            high = Color.Lerp(high, new Color(.15f, .04f, .115f), .8f * weather.Snow);
        }
        horizon = Color.Lerp(horizon, low, .8f * charge);
        zenith = Color.Lerp(zenith, high, .82f * charge);
        glint = Color.Lerp(glint, new Color(.97f, .299f, .153f), charge * .76f);
        if (!Lightning.Latest(weather, out int index, out float age)) return;
        age += Mathf.Clamp((float)(visualTime - weather.Seconds), 0f, .13f);
        if (Titan.ReduceFlashes)
        {
            channelGain = charge * .38f * Smooth(0f, .85f, age) * (1f - Smooth(1.1f, 3.2f, age));
        }
        else
        {
            // One smooth pulse with a long cloud afterglow, no strobes.
            burst = charge * Smooth(0f, .21f, age) * (1f - Smooth(.26f, 1.72f, age));
            channelGain = charge * Smooth(.035f, .15f, age) * (1f - Smooth(.29f, .96f, age));
        }
        if (burst + channelGain < .0001f) return;
        int key = unchecked(weather.StormSeed ^ ((index + 1) * 747796405));
        if (!plasma) CreateChannels();
        if (ionCount == 0 || key != channelKey) TraceChannels(index, key);
    }

    private float CloudGlow(Vector3 ray)
    {
        if (burst <= .001f) return 0f;
        float a = Mathf.Max(0f, 1f - Vector3.Dot(ray, cellLight));
        float b = Mathf.Max(0f, 1f - Vector3.Dot(ray, cellEnd));
        return burst * (.86f / (1f + 34f * a) + .50f / (1f + 78f * b));
    }

    private void CreateChannels()
    {
        ionPosition = new Vector3[4 * Channels];
        ionColor = new Color[ionPosition.Length];
        ionUv = new Vector2[ionPosition.Length];
        ionIndices = new int[Channels * 6];
        for (int i = 0, j = 0; i < ionPosition.Length; i += 4)
        {
            ionUv[i] = Vector2.zero;
            ionUv[i + 1] = Vector2.right;
            ionUv[i + 2] = Vector2.up;
            ionUv[i + 3] = Vector2.one;
            ionIndices[j++] = i; ionIndices[j++] = i + 2; ionIndices[j++] = i + 1;
            ionIndices[j++] = i + 1; ionIndices[j++] = i + 2; ionIndices[j++] = i + 3;
        }
        // Resolve an incandescent filament inside a wider translucent,
        // saturated red sheath. No bloom or post-process dependency.
        const int size = 128;
        var texture = Own(new Texture2D(size, 2, TextureFormat.RGBA32, false), "lightning channel");
        var pixels = new Color32[size * 2];
        for (int i = 0; i < size; ++i)
        {
            float x = Mathf.Abs((i + .5f) * (2f / size) - 1f);
            float core = 1f - Smooth(.027f, .145f, x);
            float glow = .98f * Mathf.Exp(-4.2f * x) * (1f - Smooth(.76f, 1f, x));
            pixels[i] = pixels[i + size] = new Color(1f, .022f + .68f * core, .007f + .57f * core,
                Mathf.Max(core, glow));
        }
        texture.SetPixels32(pixels);
        texture.Apply(false, true);
        texture.wrapMode = TextureWrapMode.Clamp;
        texture.filterMode = FilterMode.Bilinear;
        plasmaMat = Paint("red arc channel", 2948, texture);
        plasma = MeshFor("branched red discharge", ionPosition, ionUv, ionIndices);
        ionCount = 0;
    }

    private float ArcRandom(float min, float max)
    {
        arcState = unchecked(1664525u * arcState + 1013904223u);
        return min + (max - min) * ((arcState >> 8) / 16777216f);
    }

    private Vector3 ArcRay(Vector2 p) => (bearing + tangent * p.x + Vector3.up * p.y).normalized;

    // Successive midpoint displacements keep small tendrils tied to their
    // parent's exact vertices. The seeded forks hold still as the camera pans.
    private void Path(Vector2[] line, Vector2 start, Vector2 end, float roughness)
    {
        int last = line.Length - 1;
        line[0] = start;
        line[last] = end;
        float jitter = (end - start).magnitude * roughness;
        for (int step = last; step > 1; step /= 2)
        {
            for (int i = 0; i < last; i += step)
            {
                Vector2 d = line[i + step] - line[i];
                Vector2 middle = (line[i] + line[i + step]) * .5f;
                middle += new Vector2(-d.y, d.x).normalized * ArcRandom(-jitter, jitter);
                middle.y = Mathf.Clamp(middle.y, .032f, 1.18f);
                line[i + step / 2] = middle;
            }
            jitter *= .54f;
        }
    }

    private void TraceChannels(int number, int key)
    {
        ionCount = 0;
        channelKey = key;
        arcState = unchecked((uint)key);
        float angle = weather.Bearing*Mathf.Deg2Rad + (number == 0 ? 0f : number * 2.39996f + ArcRandom(-.36f, .36f));
        bearing = new Vector3(Mathf.Sin(angle), 0f, Mathf.Cos(angle));
        tangent = new Vector3(bearing.z, 0f, -bearing.x);
        float sign = ArcRandom(-1f, 1f) > 0f ? 1f : -1f;
        bool crawling = number % 3 == 1;
        Vector2 from = new(sign * ArcRandom(.20f, .43f), ArcRandom(.47f, .73f));
        Vector2 to = new(-sign * ArcRandom(.12f, crawling ? .69f : .28f),
            crawling ? ArcRandom(.27f, .41f) : ArcRandom(.078f, .16f));
        Path(mainPath, from, to, .167f);
        cellLight = ArcRay(mainPath[32]);
        cellEnd = ArcRay(mainPath[93]);
        if (weather.Kind == 7)
        {
            // Long, opposing leaders share a junction with the main bolt.
            // They occupy the same mesh and share one smooth flash.
            for (int half = 0; half < 2; half++)
            {
                float dir = half == 0 ? -sign : sign;
                Vector2 start = mainPath[30 + half * 37];
                Vector2 tip = new(dir * ArcRandom(.72f, 1.52f), ArcRandom(.13f, .46f));
                Path(limbPath, start, tip, .138f);
                Ribbon(limbPath, .018f, .95f);
                for (int j = 0; j < 4; j++)
                {
                    Vector2 hub = limbPath[5 + 6 * j];
                    Vector2 end = hub + new Vector2(dir * ArcRandom(.10f, .35f), ArcRandom(-.26f, .19f));
                    end.y = Mathf.Max(.049f, end.y);
                    Path(tendrilPath, hub, end, .18f);
                    Ribbon(tendrilPath, .008f, .76f);
                }
            }
        }
        for (int i = 0; i < 8; ++i)
        {
            int n = i * 13 + (int)ArcRandom(10f, 22f);
            Vector2 hub = mainPath[n];
            float side = (i & 1) == 0 ? sign : -sign;
            Vector2 tip = hub + new Vector2(side * ArcRandom(.046f, .21f), ArcRandom(-.20f, .067f));
            tip.y = Mathf.Max(.05f, tip.y);
            Path(limbPath, hub, tip, .22f);
            for (int j = 0; j < 2; ++j)
            {
                Vector2 fork = limbPath[5 + 11 * j + (int)ArcRandom(0f, 9f)];
                Vector2 end = fork + new Vector2(side * ArcRandom(-.036f, .093f), ArcRandom(-.087f, .043f));
                end.y = Mathf.Max(.038f, end.y);
                Path(tendrilPath, fork, end, .23f);
                Ribbon(tendrilPath, .0065f, .64f);
            }
            Ribbon(limbPath, .0118f, .89f);
        }
        Ribbon(mainPath, .023f, 1f);
        plasma.vertices = ionPosition;
        plasma.colors = ionColor;
        plasma.SetTriangles(ionIndices, 0, ionCount * 6, 0, true);
    }

    private void Ribbon(Vector2[] line, float width, float gain)
    {
        int last = line.Length - 1;
        Vector3 prevLeft = default, prevRight = default;
        float prevGain = 0f;
        for (int k = 0; k <= last; ++k)
        {
            Vector3 position = ArcRay(line[k]);
            Vector3 axis = ArcRay(line[Math.Min(k + 1, last)]) - ArcRay(line[Math.Max(k - 1, 0)]);
            float t = k / (float)last;
            float fade = gain * (1f - Smooth(.68f, 1f, t)) * Smooth(0f, .036f, t + .019f);
            Vector3 offset = Vector3.Cross(axis, position).normalized * (width * (1f - .54f * t));
            if (k != 0 && ionCount < Channels)
            {
                int i = 4 * ionCount++;
                ionPosition[i] = prevLeft;
                ionPosition[i + 1] = prevRight;
                ionPosition[i + 2] = position - offset;
                ionPosition[i + 3] = position + offset;
                ionColor[i] = ionColor[i + 1] = new Color(1f, 1f, 1f, prevGain);
                ionColor[i + 2] = ionColor[i + 3] = new Color(1f, 1f, 1f, fade);
            }
            prevLeft = position - offset;
            prevRight = position + offset;
            prevGain = fade;
        }
    }

    private void DrawLightning()
    {
        if (channelGain < .001f || !plasma) return;
        plasmaMat.color = new Color(1f, 1f, 1f, channelGain * air);
        Submit(plasma, plasmaMat, Matrix4x4.TRS(eye, Quaternion.identity, Vector3.one * (clip * .84f)));
    }

    private double strikeTime = double.NegativeInfinity;
    private Vector3 terminal;
    private bool intercepted;
    private uint strikeKey;
    private Mesh grounded;
    private Material groundMat;
    private Light contactLight;
    private readonly Vector3[] leader = new Vector3[129];
    private readonly Vector3[] fork = new Vector3[33];

    // Destination and interception come from the host. Only the corona and
    // the intermediate path are visual, and neither selects gameplay victims.
    internal void Strike(Vector3 destination, bool rod)
    {
        if (!float.IsFinite(destination.sqrMagnitude) || !OrbitalSimulation.IsValid) return;
        terminal = destination;
        intercepted = rod;
        strikeTime = Titan.SurfaceTime;
        strikeKey = unchecked((uint)weather.StormSeed ^ (uint)destination.GetHashCode() ^ (uint)strikeTime);
    }

    private void Lead(Vector3[] nodes, Vector3 start, Vector3 end, float jitter)
    {
        int last = nodes.Length - 1;
        nodes[0] = start;
        nodes[last] = end;
        for (int span = last; span > 1; span /= 2)
        {
            for (int i = 0; i < last; i += span)
            {
                Vector3 middle = (nodes[i] + nodes[i + span]) * .5f;
                float offset = Mathf.Min(jitter, middle.y * .21f);
                middle.x += ArcRandom(-offset, offset);
                middle.z += ArcRandom(-offset, offset);
                nodes[i + span / 2] = middle;
            }
            jitter *= .58f;
        }
    }

    private void LeadRibbon(Vector3[] nodes, bool main)
    {
        Vector3 previousL = default, previousR = default;
        float previousAlpha = 0f;
        int last = nodes.Length - 1;
        for (int k = 0; k <= last; ++k)
        {
            Vector3 p = nodes[k];
            Vector3 ray = terminal + p - eye;
            Vector3 along = nodes[Math.Min(k + 1, last)] - nodes[Math.Max(k - 1, 0)];
            float d = ray.magnitude;
            float radius = Mathf.Min(.019f * d, .13f + d * .0044f) * (main ? 1f : .48f);
            Vector3 edge = Vector3.Cross(along, ray).normalized * radius;
            float t = k / (float)last;
            float opacity = main ? Smooth(0f, .24f, t) : .72f * (1f - Smooth(.44f, 1f, t));
            opacity *= Smooth(.35f, 2f, d);
            if (k != 0 && ionCount < Channels)
            {
                int i = ionCount++ * 4;
                ionPosition[i] = previousL;
                ionPosition[i + 1] = previousR;
                ionPosition[i + 2] = p - edge;
                ionPosition[i + 3] = p + edge;
                ionColor[i] = ionColor[i + 1] = new Color(1f, 1f, 1f, previousAlpha);
                ionColor[i + 2] = ionColor[i + 3] = new Color(1f, 1f, 1f, opacity);
            }
            previousL = p - edge;
            previousR = p + edge;
            previousAlpha = opacity;
        }
    }

    private void DrawGroundStrike()
    {
        float age = (float)(visualTime - strikeTime);
        if (!(age >= 0f && age < 2.4f) || submerged > .8f) return;
        float power = Titan.ReduceFlashes ?
            .37f * Smooth(0f, .65f, age) * (1f - Smooth(.76f, 2.4f, age)) :
            Smooth(0f, .12f, age) * (1f - Smooth(.25f, .99f, age));
        float distance = (terminal - eye).magnitude;
        power *= air * (1f - Smooth(72f, 420f, distance)) * (1f - submerged);
        if (power < .001f) return;
        if (!plasma) CreateChannels();
        if (!grounded)
        {
            grounded = MeshFor("grounded channel", ionPosition, ionUv, ionIndices);
            groundMat = Paint("grounded red bolt", 2990, plasmaMat.mainTexture);
        }
        // Reuse upload scratch after the cloud channel has been copied into its mesh.
        int skyCount = ionCount;
        ionCount = 0;
        arcState = strikeKey;
        Lead(leader, new Vector3(ArcRandom(-41f, 41f), 136f, ArcRandom(-41f, 41f)), Vector3.zero, 18f);
        for (int i = 0; i < 8; ++i)
        {
            Vector3 root = leader[28 + 12 * i];
            Vector3 tip = root + new Vector3(ArcRandom(-22f, 22f), -Mathf.Min(root.y * .76f, ArcRandom(8f, 34f)),
                ArcRandom(-22f, 22f));
            Lead(fork, root, tip, 4.8f);
            LeadRibbon(fork, false);
        }
        LeadRibbon(leader, true);
        grounded.vertices = ionPosition;
        grounded.colors = ionColor;
        grounded.SetTriangles(ionIndices, 0, ionCount * 6, 0, true);
        ionCount = skyCount;
        groundMat.color = new Color(1f, 1f, 1f, power);
        Submit(grounded, groundMat, Matrix4x4.Translate(terminal));
        if (!Titan.ReduceFlashes && distance < 52f)
        {
            if (!contactLight)
            {
                var node = Own(new GameObject(), "discharge light");
                contactLight = node.AddComponent<Light>();
                contactLight.shadows = LightShadows.None;
                contactLight.type = LightType.Point;
                contactLight.color = new Color(1f, .11f, .043f);
            }
            contactLight.cullingMask = viewing.cullingMask;
            contactLight.transform.position = terminal + Vector3.up * .60f;
            contactLight.range = intercepted ? 13f : 9f;
            contactLight.intensity = Mathf.Min(1f, power) * 2.45f * Smooth(.2f, 3f, distance);
            contactLight.enabled = true;
        }
    }
}
