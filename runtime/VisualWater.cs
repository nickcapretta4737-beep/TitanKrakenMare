using System;
using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.GridSystem;
using TerrainSystem;
using UnityEngine;
using UnityEngine.Rendering;

namespace KrakenMare;

internal sealed partial class Visuals
{
    private Mesh water, flecks, mirror;
    private Material waterMat, fleckMat, waterDepth, mirrorMat;
    private RenderTexture reflectedView;
    private Vector2[] mirrorUv;
    private Color32[] mirrorTint;
    private Matrix4x4 reflectionProjection;
    private bool reflectView;
    // Scale the optical path from a submerged camera without changing how
    // much daylight reaches a given depth or where the waterline appears.
    private const float DiveVisibilityScale = 2f;
    private float diveDepth, diveRange, diveLight;
    private bool wetWaves, liquidColumn, loggedDive;
    private Color transmitted, internalLight;
    private Mesh meniscus;
    private readonly Vector3[] nearCorners = new Vector3[4];
    private Vector3[] boundary;
    private Color32[] boundaryTint;
    private const int BoundaryX = 44, BoundaryY = 36;

    private void SampleDive()
    {
        float difference = weather.SeaLevel - eye.y;
        liquidColumn = submerged > 0f || (difference <= 0f && difference > -.42f &&
            Sea.Open(new Vector3(eye.x, weather.SeaLevel - .045f, eye.z)));
        diveDepth = submerged > 0f ? difference : 0f;
        diveLight = Mathf.Exp(-.112f * diveDepth);
        // The depth filter, distant scatter and underwater sky share this range.
        diveRange = (1.20f * DiveVisibilityScale) * (3.6f + 18f * diveLight);
        if (submerged == 0f) return;
        // A rapidly darkening blue-green scattering volume with a muted
        // bronze up-light. The palette is independent of the storm colour.
        liquid = Color.Lerp(new Color(.012f,.029f,.046f), new Color(.049f,.199f,.225f),
            diveLight * (.35f + .65f * day));
        transmitted = Color.Lerp(new Color(.23f,.321f,.384f), new Color(.88f,.837f,.62f),
            day * (1f - .34f * mist));
        internalLight = Color.Lerp(new Color(.067f,.127f,.164f), new Color(.165f,.432f,.444f), day);
    }

    private void DrawUnderwater()
    {
        // Only replace the distant sky. An opaque sphere at diveRange
        // would slice through ridges, especially at wide aspect ratios
        // where the depth texture measures much less than the ray length.
        used = 0;
        accumulated = 0f;
        saturnTransmission = 0f;
        for (int i = 0; i < skyDirections.Length; ++i)
        {
            float up = skyDirections[i].y;
            Color scatter = WaterScatter(up);
            skyTint[i] = Tint(scatter, 1f);
        }
        sky.colors = skyTint;
        Submit(sky, skyMat, Matrix4x4.TRS(eye, Quaternion.identity, Vector3.one * (clip * .97f)));
        if (!loggedDive)
        {
            loggedDive = true;
            Debug.Log($"Kraken Mare submerged camera at {eye}, depth {diveDepth:F2} m, visibility {diveRange:F1} m.");
        }
    }

    // At grazing angles the background, fogged seabed and underside of
    // the waves all converge on the same colour, including at night.
    private Color WaterScatter(float up) => liquid * (1f + .32f * up) +
        internalLight * (diveLight * .19f * Smooth(.04f,.92f,up));

    // Snell's window on the actual moving triangle surface. For a ray
    // leaving liquid of effective index 1.29 the transmitted ray ceases
    // to exist past the critical angle. Only reflected light remains.
    private Color Interface(float x, float y, float z, float dx, float dz, float distance,
        out float totalReflection, out float crest)
    {
        const float index = 1.29f;
        float inverse = 1f / Mathf.Sqrt(1f + dx * dx + dz * dz);
        float incidence = Mathf.Clamp01((y - x * dx - z * dz) * inverse);
        float k = 1f - index * index * (1f - incidence * incidence);
        float window = Smooth(-.042f, .059f, k);
        totalReflection = 1f - window;
        crest = (1f - Smooth(0f, .154f, Mathf.Abs(k))) * diveLight;
        float path = Mathf.Exp((-.078f / DiveVisibilityScale) * distance);
        Color reflected = internalLight * (.34f + .32f * incidence + .15f * dx - .10f * dz);
        Color light = reflected;
        if (window > 0f)
        {
            float offset = (Mathf.Sqrt(Mathf.Max(0f,k)) - index * incidence) * inverse;
            float tx = index * x - offset * dx, ty = index * y + offset, tz = index * z - offset * dz;
            float dot = Mathf.Max(0f, tx * sun.x + ty * sun.y + tz * sun.z);
            float caustic = 1f / (1f + 89f * (1f - Mathf.Min(1f, dot)));
            Color beam = transmitted * (.67f + .28f * Mathf.Clamp01(ty) + .35f * caustic * day);
            light = Color.Lerp(reflected, beam, .93f * window);
        }
        light += internalLight * (.47f * crest);
        return Color.Lerp(liquid, light, path * (.54f + .46f * diveLight));
    }

    // These grains belong to the liquid. They drift with the slow
    // current and have no dependency on rain, snow or the surface wind.
    private void DrawSediment()
    {
        if (!flurry) BuildFlurries();
        Vector3 right = viewing.transform.right, up = viewing.transform.up, forward = viewing.transform.forward;
        Color c = Tint(Color.Lerp(new Color(.23f,.34f,.41f), new Color(.73f,.85f,.742f), diveLight), 1f);
        float t = time * .128f;
        int count = 0;
        for (int i = 0; i < 410; ++i)
        {
            ref Crystal grain = ref crystals[i];
            Vector3 p = grain.Start - eye;
            p.x = Mathf.Repeat(p.x + t * .51f + .21f * Mathf.Cos(t + grain.Phase) + 5f, 10f) - 5f;
            p.z = Mathf.Repeat(p.z + t * .17f + .22f * Mathf.Sin(t + grain.Phase) + 5f, 10f) - 5f;
            p.y = Mathf.Repeat(p.y - t * grain.Fall * .24f + 5f, 10f) - 5f;
            float d2 = p.sqrMagnitude;
            if (d2 < .19f || d2 > 25f || p.y > diveDepth - .09f || Vector3.Dot(p, forward) < .1f) continue;
            float r = .28f * grain.Radius;
            int a = count++ * 4;
            Vector3 x = right * r, y = up * (.81f * r);
            iceQuads[a] = p - x - y;
            iceQuads[a+1] = p + x - y;
            iceQuads[a+2] = p - x + y;
            iceQuads[a+3] = p + x + y;
            c.a = .49f * Smooth(.19f,.86f,d2) * (1f - Smooth(4f,25f,d2));
            iceColors[a] = iceColors[a+1] = iceColors[a+2] = iceColors[a+3] = c;
        }
        if (count == 0) return;
        flurry.SetVertices(iceQuads, 0, iceQuads.Length, MeshUpdateFlags.DontRecalculateBounds);
        flurry.SetColors(iceColors, 0, iceColors.Length, MeshUpdateFlags.DontRecalculateBounds);
        flurry.SetTriangles(iceIndices, 0, count * 6, 0, false);
        Submit(flurry, crystalPaint, Matrix4x4.Translate(eye));
    }

    // Fill only the strip removed by near-plane clipping when the camera
    // enters or leaves the liquid. Its horizon follows camera pitch and roll.
    private void DrawWaterline()
    {
        if (!liquidColumn) return;
        float distance = Mathf.Max(.115f, viewing.nearClipPlane * 1.12f);
        float height = eye.y - weather.SeaLevel;
        if (Mathf.Abs(height) > 2.4f * distance) return;
        if (!meniscus)
        {
            int n = (BoundaryX+1)*(BoundaryY+1);
            boundary = new Vector3[n];
            boundaryTint = new Color32[n];
            meniscus = MeshFor("liquid interface", boundary, new Vector2[n], Grid(BoundaryX, BoundaryY));
        }
        viewing.CalculateFrustumCorners(new Rect(0,0,1,1), distance, Camera.MonoOrStereoscopicEye.Mono, nearCorners);
        Quaternion orientation = viewing.transform.rotation;
        Color dark = Tint(new Color(.043f,.126f,.153f), 1f);
        Color rim = Tint(Color.Lerp(new Color(.183f,.287f,.36f), new Color(.786f,.784f,.594f), day), 1f);
        for (int j = 0, k = 0; j <= BoundaryY; ++j)
        {
            float v = j / (float)BoundaryY;
            Vector3 left = Vector3.LerpUnclamped(nearCorners[0],nearCorners[1],v);
            Vector3 right = Vector3.LerpUnclamped(nearCorners[3],nearCorners[2],v);
            for (int i=0; i<=BoundaryX; ++i, ++k)
            {
                Vector3 p = orientation * Vector3.LerpUnclamped(left,right,i/(float)BoundaryX);
                boundary[k] = p;
                float delta = (p.y + height) / distance;
                float edge = 1f - Smooth(0f,.046f,Mathf.Abs(delta));
                float opacity = submerged == 0f ? .82f * (1f - Smooth(-.17f,.01f,delta)) :
                    .64f * Smooth(-.014f,.22f,delta);
                Color tone = Color.Lerp(submerged == 0f ? dark : rim, rim, edge);
                tone.a = Mathf.Max(opacity, .84f * edge) * (1f - Smooth(.12f,1.33f,Mathf.Abs(height / distance)));
                boundaryTint[k] = tone;
            }
        }
        meniscus.SetVertices(boundary, 0, boundary.Length, MeshUpdateFlags.DontRecalculateBounds);
        meniscus.colors32 = boundaryTint;
        Submit(meniscus, skyMat, Matrix4x4.Translate(eye));
    }
    private Vector3[] surface, visibleSurface;
    private Vector2[] seaUv, glimmerUv;
    private Color[] seaTint, glimmerTint;
    private bool hasWater, maskChanged, showMirror, showFlecks;
    private bool surfaceChanged, mirrorChanged, flecksChanged;
    private Bounds waterBounds;
    private bool[] dry;
    private const float Travel = .47f, Rise = .84f;
    private struct Reach
    {
        internal bool Wet;
        internal int X, Z;
        internal double Start;
    }
    private Reach[] basin = new Reach[Cells * Cells], previous = new Reach[Cells * Cells];
    private readonly int[] front = new int[Cells * Cells];
    private readonly byte[] skirts = new byte[Cells * Cells];
    private readonly bool[] sealedCell = new bool[Cells * Cells];
    private readonly double[] arriving = new double[Stride * Stride];
    private Vector3 previousAnchor, distantAnchor;
    private bool hasBasin, advancing;
    private double lastFlood;
    private readonly Dictionary<Vector2Int, float> roofs = new();
    private Vector3 lastViewer;
    private double lastWave = double.NegativeInfinity;
    private float lastMask = float.NegativeInfinity;

    // Real gravity and deep-water dispersion. Separating x from z lets all
    // the vertices on a row share the trig work and the analytic derivatives.
    private sealed class Train
    {
        private readonly float kx, kz, omega, amplitude;
        private readonly Vector2[] xt = new Vector2[Stride], zt = new Vector2[Stride];
        private float cachedZ = float.NaN;
        internal Train(float length, float direction, float radius)
        {
            float k = (2f * Mathf.PI) / length;
            kx = k * Mathf.Cos(direction);
            kz = k * Mathf.Sin(direction);
            omega = Mathf.Sqrt(1.354293f * k);
            amplitude = radius;
        }

        internal void Phase(float[] axis, Vector3 center, double seconds, int firstColumn, int columnLimit)
        {
            // Time shifts only the X term. A turn or tide change can reuse
            // all 163 pairs of Z samples until the grid actually moves.
            if (cachedZ != center.z)
            {
                cachedZ = center.z;
                for (int i = 0; i < Stride; ++i)
                {
                    float b = (center.z + axis[i]) * kz;
                    zt[i] = new Vector2(Mathf.Cos(b), Mathf.Sin(b));
                }
            }
            float phase = (float)((seconds * omega) % (2d * Math.PI));
            for (int i = firstColumn; i < columnLimit; ++i)
            {
                float a = (center.x + axis[i]) * kx - phase;
                xt[i] = new Vector2(amplitude * Mathf.Sin(a), amplitude * Mathf.Cos(a));
            }
        }

        internal float Displacement(int x, int z)
        {
            Vector2 a = xt[x], b = zt[z];
            return a.x * b.x + a.y * b.y;
        }

        internal void Add(int x, int z, ref float h, ref float dx, ref float dz)
        {
            Vector2 a = xt[x], b = zt[z];
            h += a.x * b.x + a.y * b.y;
            float slope = a.y * b.x - a.x * b.y;
            dx += kx * slope;
            dz += kz * slope;
        }
    }

    private readonly Train swell = new(13.9f, .95f, .063f);
    private readonly Train windWave = new(6.1f, .69f, .036f);
    private readonly Train crossSea = new(3.7f, 1.81f, .023f);
    private readonly Train chop = new(2.08f, .36f, .014f);
    private readonly Train reflection = new(1.32f, 1.33f, .009f);
    private readonly Train shear = new(63.3f, .24f, .133f);
    private readonly Train current = new(39.7f, 1.99f, .077f);

    private void BuildWater()
    {
        BuildWaterGrid();
        hasBasin = advancing = initializedTiles = false;
        surface = new Vector3[Stride * Stride];
        visibleSurface = new Vector3[surface.Length];
        seaUv = new Vector2[surface.Length];
        glimmerUv = new Vector2[surface.Length];
        seaTint = new Color[surface.Length];
        glimmerTint = new Color[surface.Length];
        mirrorUv = new Vector2[surface.Length];
        mirrorTint = new Color32[surface.Length];
        for (int z = 0, k = 0; z < Stride; ++z)
        for (int x = 0; x < Stride; ++x, ++k) surface[k] = new Vector3(coord[x], 0f, coord[z]);
        dry = new bool[(Stride-1)*(Stride-1)];
        water = Own(new Mesh(), "Kraken Mare liquid surface");
        flecks = Own(new Mesh(), "crossing capillary waves");
        mirror = Own(new Mesh(), "reflected sky");
        water.MarkDynamic();
        flecks.MarkDynamic();
        mirror.MarkDynamic();
        waterBounds = new Bounds(Vector3.zero, new Vector3(coord[Stride-1]*2f, 2f, coord[Stride-1]*2f));

        const int sz = 256;
        var ripples = new Color32[sz * sz];
        var highlights = new Color32[sz * sz];
        for (int i = 0; i < ripples.Length; ++i)
        {
            float u = i % sz / (float)sz, v = (i / sz) / (float)sz;
            float curl = Noise(u, v, 4) - .5f;
            float v1 = v + .068f * curl;
            float bands = .34f * Noise(u + .028f * curl, v1 * 4f, 8)
                + .36f * Noise(u - v, v1 * 4f, 16)
                + .20f * Noise(u + v, v1 * 3f, 32)
                + .10f * Noise(u + v, v * 2f, 64);
            float value = .64f + .36f * Smooth(.25f, .7f, bands);
            float spark = Smooth(.53f, .88f, bands);
            ripples[i] = new Color(value, value, value, 1f);
            highlights[i] = new Color(1f, 1f, 1f, spark * spark);
        }
        waterMat = Paint("methane mirror", 2984, Tile("etched wavelets", sz, ripples));
        fleckMat = Paint("broken sky reflections", 2985, Tile("short wave ridges", sz, highlights));
        reflectedView = Own(new RenderTexture(960, 540, 0, RenderTextureFormat.ARGB32)
        {
            filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp
        }, "reflected landscape");
        mirrorMat = Paint("reflected landscape", 2985, reflectedView);
        // Sprites/Default supplies the visible waves but leaves ZWrite off.
        // A depth-only draw of the identical mesh seals the underside against
        // later transparent effects, without modifying terrain depth on land.
        Shader depth = Shader.Find("Hidden/Internal-Colored");
        if (depth && depth.isSupported && depth.FindPropertyIndex("_ZWrite") >= 0 &&
            depth.FindPropertyIndex("_SrcBlend") >= 0 && depth.FindPropertyIndex("_DstBlend") >= 0)
        {
            waterDepth = Own(new Material(depth), "liquid depth");
            waterDepth.SetInt("_SrcBlend", (int)BlendMode.Zero);
            waterDepth.SetInt("_DstBlend", (int)BlendMode.One);
            waterDepth.SetInt("_ZWrite", 1);
            waterDepth.SetInt("_ZTest", (int)CompareFunction.LessEqual);
            waterDepth.SetInt("_Cull", (int)CullMode.Off);
        }
        lastWave = double.NegativeInfinity;
        lastMask = float.NegativeInfinity;
    }

    private void RefreshCuts()
    {
        // Offshore coverage reads only the immutable SeaBasin source map.
        // The near mask below still follows changing terrain, rooms and floods.
        if (!hasBasin || origin.x != distantAnchor.x || origin.z != distantAnchor.z)
        {
            RefreshDistant();
            distantAnchor = origin;
        }
        Array.Clear(sealedCell, 0, sealedCell.Length);
        roofs.Clear();
        var rooms = RoomController.World?.RoomLookup;
        if (rooms != null)
        {
            foreach (var pair in rooms)
            {
                Grid3 cell = pair.Key;
                float x = cell.x * .1f - origin.x, z = cell.z * .1f - origin.z;
                if (Mathf.Abs(x) > 60f || Mathf.Abs(z) > 60f || !RoomController.IsRoomValid(pair.Value)) continue;
                if (Mathf.Abs(x) <= 24f && Mathf.Abs(z) <= 24f)
                {
                    Vector2Int key = new(cell.x, cell.z);
                    float height = cell.y * .1f + 1f;
                    if (!roofs.TryGetValue(key, out float oldHeight) || height > oldHeight) roofs[key] = height;
                }
                if (Mathf.Abs(cell.y * .1f - weather.SeaLevel) > 1.15f) continue;
                sealedCell[(Radius + Mathf.RoundToInt(z * .5f)) * Cells + Radius + Mathf.RoundToInt(x * .5f)] = true;
            }
        }

        // Preserve reach times in world space when the grid recenters.
        // A newly observed tile is already at rest. Only an actual change
        // from a sealed/dry column starts the advancing wave.
        (previous, basin) = (basin, previous);
        int sx = Mathf.RoundToInt((origin.x - previousAnchor.x) * .5f);
        int sz = Mathf.RoundToInt((origin.z - previousAnchor.z) * .5f);
        int tail = 0;
        Array.Clear(skirts, 0, skirts.Length);
        for (int j = 0, k = 0; j < Cells; ++j)
        for (int i = 0; i < Cells; ++i, ++k)
        {
            float wx = origin.x + 2 * (i - Radius), wz = origin.z + 2 * (j - Radius);
            if (sealedCell[k] || !Sea.SurfaceConnected(wx,wz,origin.y)) { basin[k] = default; continue; }
            bool known = hasBasin && (uint)(i+sx) < Cells && (uint)(j+sz) < Cells;
            Reach reach = known ? previous[(j+sz)*Cells+i+sx] : default;
            if (!known || reach.Wet && visualTime - reach.Start > Rise + Travel)
                reach = new Reach { Wet = true, Start = double.NegativeInfinity };
            if (reach.Wet) front[tail++] = k;
            else reach = new Reach { Wet = true, Start = double.PositiveInfinity };
            basin[k] = reach;
        }
        // Propagate only over the simulation's connected columns. A basin
        // filled via a submerged tunnel instead wells up from below.
        for (int head = 0; head < tail; ++head)
        {
            int k = front[head], i = k % Cells;
            if (i > 0) Advance(k, k-1, -1, 0, ref tail);
            if (i+1 < Cells) Advance(k, k+1, 1, 0, ref tail);
            if (k >= Cells) Advance(k, k-Cells, 0, -1, ref tail);
            if (k+Cells < basin.Length) Advance(k, k+Cells, 0, 1, ref tail);
        }
        advancing = false;
        tail = 0;
        for (int k = 0; k < basin.Length; k++)
        {
            if (!basin[k].Wet) continue;
            if (double.IsPositiveInfinity(basin[k].Start)) basin[k].Start = visualTime;
            if (double.IsFinite(basin[k].Start)) advancing = true;
            front[tail++] = k;
        }
        if (VoxelTerrain.ReadOnlyOctree != null && VoxelTerrain.Octree?.Root != null)
        {
            for (int head = 0; head < tail; ++head)
            {
                int k = front[head], i = k % Cells;
                int step = skirts[k] + 1;
                if (step > 6) continue;
                if (i > 0) Beach(k-1, step, ref tail);
                if (i+1 < Cells) Beach(k+1, step, ref tail);
                if (k >= Cells) Beach(k-Cells, step, ref tail);
                if (k+Cells < basin.Length) Beach(k+Cells, step, ref tail);
            }
        }
        previousAnchor = origin;
        hasBasin = true;
        lastMask = Time.unscaledTime;
        ApplyCuts();
    }

    private void Advance(int from, int to, int x, int z, ref int tail)
    {
        if (!basin[to].Wet || !double.IsPositiveInfinity(basin[to].Start)) return;
        basin[to].X = x; basin[to].Z = z;
        basin[to].Start = Math.Min(visualTime + 4.7, Math.Max(visualTime, basin[from].Start + Travel));
        front[tail++] = to;
    }

    private void Beach(int k, int step, ref int tail)
    {
        if (basin[k].Wet || sealedCell[k] || skirts[k] != 0) return;
        skirts[k] = byte.MaxValue;
        // Only extend the tide onto intact shoals. A hole in the original
        // land is never a shore merely because its elevation is low.
        Vector3 p = new(origin.x + 2*(k%Cells-Radius), 20f + Titan.Rise, origin.z + 2*(k/Cells-Radius));
        var q = Vector3Int.FloorToInt(p - VoxelConstants.TerrainMeshOffset);
        int bound = VoxelConstants.Offset;
        if (q.x < -bound || q.z < -bound || q.x >= bound || q.z >= bound ||
            VoxelTerrain.GetReadonlyDensityWorldSpace(q) < 127 ||
            VoxelTerrain.GetDensityWorldSpace(q) < .5f ||
            VoxelTerrain.GetReadonlyDensityWorldSpace(q + Vector3Int.up * 3) > 180) return;
        skirts[k] = (byte)step;
        front[tail++] = k;
    }

    private void ApplyCuts()
    {
        Array.Copy(distantDry, dry, dry.Length);
        if (advancing) Array.Fill(arriving, double.PositiveInfinity);
        for (int j = 0, k = 0; j < Cells; ++j)
        for (int i = 0; i < Cells; ++i, ++k)
        {
            int x0 = boundaries[i+EdgeLoops], x1 = boundaries[i+EdgeLoops+1];
            int z0 = boundaries[j+EdgeLoops], z1 = boundaries[j+EdgeLoops+1];
            Reach reach = basin[k];
            bool beach = skirts[k] > 0 && skirts[k] != byte.MaxValue;
            if (!reach.Wet && !beach || reach.Wet && reach.Start > visualTime)
            {
                for (int row = z0; row < z1; ++row)
                for (int col = x0; col < x1; ++col) dry[row*(Stride-1) + col] = true;
                continue;
            }
            if (!advancing) continue;
            for (int row = z0; row <= z1; ++row)
            for (int col = x0; col <= x1; ++col)
            {
                float x = coord[col] - 2*(i-Radius), z = coord[row] - 2*(j-Radius);
                double start = beach ? double.NegativeInfinity :
                    reach.Start + .5f * Travel * (1f + reach.X * x + reach.Z * z);
                int vertex = row * Stride + col;
                arriving[vertex] = Math.Min(arriving[vertex], start);
            }
        }
        hasWater = CacheWaterMask(dry);
        maskChanged |= advancing;
        lastFlood = visualTime;
    }

    private void DrawWater()
    {
        // WorldGrid coordinates may be offset from the global origin. Snap
        // to an actual cell centre so the mesh cannot cut across a sealed room.
        bool move = !double.IsFinite(lastWave) || Mathf.Abs(eye.x - origin.x) > 4f || Mathf.Abs(eye.z - origin.z) > 4f;
        if (move)
        {
            Grid3 cell = new WorldGrid(eye).Value;
            origin = new Vector3(cell.x * .1f, 0f, cell.z * .1f);
        }
        origin.y = weather.SeaLevel;
        if (move || Time.unscaledTime - lastMask > .35f) RefreshCuts();
        else if (advancing && visualTime - lastFlood > .082) ApplyCuts();
        Matrix4x4 projection = viewing.projectionMatrix * viewing.worldToCameraMatrix;
        Matrix4x4 pose = Matrix4x4.Translate(origin);
        if (hasWater && SelectWater(projection * pose))
        {
            surfaceChanged = mirrorChanged = flecksChanged = true;
            maskChanged = true;
        }
        if (!hasWater || waterIndexCount == 0)
        {
            // Even a distant channel outside the view used to trigger
            // full wave updates, a camera copy and four surface draws.
            lastWave = visualTime;
            return;
        }
        bool reflect = submerged > 0f || (eye.y > origin.y + .04f && eye.y < 153f && mist < .98f);
        bool turned = reflect && ((Vector3)(reflectionProjection.GetRow(2) - projection.GetRow(2))).sqrMagnitude > .000004f;
        if (maskChanged || move || turned || reflect != reflectView || wetWaves != (submerged > 0f) ||
            (eye.y < 165f) != (lastViewer.y < 165f) ||
            Math.Abs(visualTime - lastWave) >= 1d / 30d ||
            (lastViewer - eye).sqrMagnitude > .09f)
        {
            wetWaves = submerged > 0f;
            reflectView = reflect;
            reflectionProjection = projection;
            UpdateWaves();
            maskChanged=false;
            lastWave = visualTime;
            lastViewer = eye;
        }
        // Capture only the world and the sky already submitted to this
        // camera. No recursive cameras, HUD, hands or water in the sample.
        if (showMirror)
        {
            scene.Blit(BuiltinRenderTextureType.CameraTarget, reflectedView);
            scene.SetRenderTarget(BuiltinRenderTextureType.CameraTarget);
        }
        Submit(water, waterMat, pose);
        if (showMirror) Submit(mirror, mirrorMat, pose);
        if (showFlecks && eye.y < 165f) Submit(flecks, fleckMat, pose);
        if (waterDepth && air > .995f && (wetWaves || eye.y > origin.y))
            Submit(water, waterDepth, pose);
    }

    private void UpdateWaves()
    {
        swell.Phase(coord, origin, visualTime, firstWaveColumn, waveColumnLimit);
        windWave.Phase(coord, origin, visualTime, firstWaveColumn, waveColumnLimit);
        crossSea.Phase(coord, origin, visualTime, firstWaveColumn, waveColumnLimit);
        chop.Phase(coord, origin, visualTime, firstWaveColumn, waveColumnLimit);
        reflection.Phase(coord, origin, visualTime, firstWaveColumn, waveColumnLimit);
        shear.Phase(coord, origin, visualTime, firstWaveColumn, waveColumnLimit);
        current.Phase(coord, origin, visualTime, firstWaveColumn, waveColumnLimit);
        float energy = .17f + .61f * breeze + .22f * rain;
        float reflectStrength = Smooth(.04f, .83f, eye.y - origin.y) * (1f - Smooth(.34f, .98f, mist))
            * (1f - .44f * breeze) * (1f - Smooth(96f, 153f, eye.y));
        float range = Visibility();
        var lights = new WaterHighlights(sun, glint, saturnLight, horizon, saturnTransmission, day, mist, energy);
        Vector3 local = eye - origin;
        float low = liquidColumn ? 1f - Smooth(.095f,.39f,Mathf.Abs(local.y)) : 0f;
        Color dark = liquid * 1.16f, skyColor = horizon * .96f;
        Color transition = Color.Lerp(horizon, liquid, submerged) * 1.16f;
        Matrix4x4 m = reflectionProjection;
        float scroll = (float)(visualTime % 1000d);
        showMirror = showFlecks = false;
        for (int k = 0; k < waterVertexCount; ++k)
        {
            int vertex = waterVertices[k], i = vertex % Stride, j = vertex / Stride;
            float x = coord[i], z = coord[j];
            float sx = x - local.x, sz = z - local.z;
            float radius2 = sx * sx + sz * sz;
            float amp = energy * (1f - Smooth(500f, 12000f, radius2));
            if (low > 0f) amp *= 1f - low * (1f - Smooth(.15f,2.25f,radius2));
            float h = 0f, dx = 0f, dz = 0f;
            if (amp > 0f)
            {
                if (radius2 < 950f)
                {
                    chop.Add(i, j, ref h, ref dx, ref dz);
                    reflection.Add(i, j, ref h, ref dx, ref dz);
                    float resolve = 1f - Smooth(121f, 950f, radius2);
                    h *= resolve; dx *= resolve; dz *= resolve;
                }
                crossSea.Add(i, j, ref h, ref dx, ref dz);
                windWave.Add(i, j, ref h, ref dx, ref dz);
                swell.Add(i, j, ref h, ref dx, ref dz);
                h *= amp; dx *= amp; dz *= amp;
            }
            // Newly wetted corners curl up and settle into the common
            // wave field. All visual passes share this deformed surface.
            if (advancing && double.IsFinite(arriving[vertex]))
            {
                float age = (float)(visualTime - arriving[vertex]);
                float rise = Smooth(-.15f, Rise, age);
                h = h * rise - .88f * (1f - rise) + .055f * Smooth(.37f,.74f,age) * (1f - Smooth(.74f,1.14f,age));
            }
            // SplashSurface still samples wave heights on the original grid.
            surface[vertex].y = h;
            visibleSurface[k] = surface[vertex];
            float sy = h - local.y;
            float distance = Mathf.Sqrt(radius2 + sy * sy + .0001f);
            float inverse = 1f / distance;
            sx *= inverse; sy *= inverse; sz *= inverse;
            // Reflect the eye ray off the analytical normal. A wide, broken
            // highlight from the sun and a narrower one from Saturn follow
            // the viewer, while the moving waves stay fixed to world space.
            float twice = 2f * (sy - sx * dx - sz * dz) / (1f + dx * dx + dz * dz);
            float rx = sx + twice * dx, ry = sy - twice, rz = sz + twice * dz;
            // The underside uses transmitted light. Skip the surface highlights
            // and lightning cloud samples that it would immediately overwrite.
            Color baseColor;
            float attenuation, reflected = 0f, fresnel = 0f;
            if (wetWaves)
            {
                baseColor = Interface(sx, sy, sz, dx, dz, distance, out reflected, out float crest);
                attenuation = Smooth(.16f * diveRange, 1.28f * diveRange, distance);
                glimmerTint[k] = Tint(transmitted, (.21f + .62f * crest) * (1f - attenuation) * diveLight);
            }
            else
            {
                float r = Mathf.Clamp01(1f - Mathf.Abs(.5f * twice));
                fresnel = .027f + .92f * r * r * r * r * r;
                baseColor = Color.LerpUnclamped(dark, skyColor, fresnel * .74f);
                Color shimmer = lights.Shade(rx, ry, rz, fresnel, breeze, ref baseColor, out float alpha);
                if (burst > .001f)
                    baseColor += Scarlet * (CloudGlow(new Vector3(rx, ry, rz)) * (.22f + .38f * fresnel));
                attenuation = Smooth(.025f, 1f, distance / range);
                glimmerTint[k] = Tint(shimmer, alpha * (1f - attenuation) * air);
            }
            Color distant = wetWaves ? WaterScatter(sy) : transition;
            seaTint[k] = Tint(Color.LerpUnclamped(baseColor * 1.13f, distant, attenuation), air);
            if (reflectView)
            {
                // Bend the distant sky by the interleaved gravity waves.
                // At grazing incidence use a finite shore distance so
                // dark reflected headlands begin near their waterline.
                float localShore = wetWaves ? 0f :
                    Mathf.Min(.68f, distance * .0058f) * (1f - Smooth(.055f, .23f, ry));
                float u = rx + sx * localShore;
                float v = ry + sy * localShore;
                float w = rz + sz * localShore;
                float depth = m.m30 * u + m.m31 * v + m.m32 * w;
                float scale = .5f / Mathf.Max(.04f, depth);
                float xScreen = (m.m00 * u + m.m01 * v + m.m02 * w) * scale;
                float yScreen = (m.m10 * u + m.m11 * v + m.m12 * w) * scale;
                float edge = Mathf.Max(Mathf.Abs(xScreen), Mathf.Abs(yScreen));
                float weight = wetWaves ? .71f * reflected : reflectStrength * (.054f + .50f * fresnel);
                float strength = weight * (1f - attenuation) *
                    Smooth(.08f,.34f,depth) * Smooth(.5f,.37f,edge);
                mirrorUv[k] = new Vector2(.5f + xScreen, .5f + yScreen);
                mirrorTint[k] = new Color32(173, 185, 204, (byte)(255f * strength));
                showMirror |= mirrorTint[k].a != 0;
            }
            showFlecks |= glimmerTint[k].a > 0f;
            float wx = x + origin.x, wz = z + origin.z;
            // Refract the two short-wave patterns around different broad
            // currents. Straight UVs alias into radial streaks offshore.
            float a = shear.Displacement(i, j), b = current.Displacement(i, j);
            seaUv[k] = new Vector2(.061f * wx - .031f * wz - .016f * scroll + .39f * h + a + b,
                .031f * wx + .061f * wz - .032f * scroll + .47f * h + .5f * a - b);
            glimmerUv[k] = new Vector2(.101f * wx + .022f * wz - .036f * scroll + .27f * h - b,
                .079f * wz - .041f * wx - .052f * scroll - .31f * h + b - a);
        }
        UploadWater(water, seaUv, seaTint, ref surfaceChanged);
        if (showMirror) UploadWater(mirror, mirrorUv, null, ref mirrorChanged);
        if (showFlecks && eye.y < 165f) UploadWater(flecks, glimmerUv, glimmerTint, ref flecksChanged);
    }

    // Each pass can independently become fully transparent. Keep its indices
    // dirty until the next visible frame, including after the camera turns.
    private void UploadWater(Mesh mesh, Vector2[] uv, Color[] tint, ref bool changed)
    {
        const MeshUpdateFlags flags = MeshUpdateFlags.DontRecalculateBounds;
        if (changed) mesh.Clear();
        mesh.SetVertices(visibleSurface, 0, waterVertexCount, flags);
        mesh.SetUVs(0, uv, 0, waterVertexCount, flags);
        if (tint == null) mesh.SetColors(mirrorTint, 0, waterVertexCount, flags);
        else mesh.SetColors(tint, 0, waterVertexCount, flags);
        if (!changed) return;
        mesh.SetTriangles(waterIndices, 0, waterIndexCount, 0, false);
        mesh.bounds = waterBounds;
        changed = false;
    }
}
