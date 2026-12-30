using System;
using System.Collections.Generic;
using System.Reflection;
using Assets.Scripts;
using Assets.Scripts.GridSystem;
using TerrainSystem.Lods;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace KrakenMare;

internal sealed partial class Visuals
{
    // The native terrain pool owns the terrain and switches meshes as
    // mining or LOD changes occur. Keep a read-only view of that pool and
    // use private copies for the snow, never changing a game mesh/material.
    private static readonly FieldInfo LodPool = typeof(LodMeshRenderer).GetField("AllRenderers",
        BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
    private static readonly FieldInfo LodSurface = typeof(LodMeshRenderer).GetField("_meshRenderer",
        BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
    private sealed class Deposit
    {
        internal Mesh Terrain, Ice;
        internal Vector3[] Bed, Vertices, Normals;
        internal Color32[] Tints;
        internal float[] Threshold;
        internal float LastSeen, Next, Depth;
        internal Vector3 Observer, Location;
        internal bool HasCover;
    }
    private readonly Dictionary<int, Deposit> deposits = new();
    private readonly Dictionary<int, MeshRenderer> lodViews = new();
    private readonly List<int> oldDeposits = new();
    private readonly Dictionary<Vector2Int, float> protectedGround = new();
    private readonly Dictionary<Vector2Int, float> canopy = new();
    private readonly List<Vector3> groundPoints = new(1024), groundNormals = new(1024);
    private readonly List<int> groundFaces = new(1024), groundMap = new(1024);
    private readonly Dictionary<Vector3, int> welded = new(256);
    private float nextCleanup, nextCanopy;
    private Material icePaint;
    private bool snowFailed, loggedSnow;

    private Material IcePaint()
    {
        const int size = 384;
        var pixels = new Color32[size * size];
        for (int i = 0; i < pixels.Length; ++i)
        {
            float u = i % size / (float)size, v = i / size / (float)size;
            float x = u + .042f * Noise(u, v, 8);
            float z = v + .084f * Noise(u, v, 4) + .018f * Noise(v, u, 16);
            float streak = Noise(x, 5f * z, 16);
            float crust = .41f * Noise(x, z, 8) + .23f * Noise(x - z, z, 16) +
                .18f * Noise(x, z, 32) + .11f * streak + .07f * Noise(x, z, 128);
            float grain = RandomAt(i % size, i / size, 511);
            float glints = Smooth(.973f, 1f, grain);
            float light = .737f + .14f * crust + .073f * streak + .065f * grain + .165f * glints;
            float opacity = .28f + .70f * Smooth(.285f, .535f, crust + .043f * grain);
            pixels[i] = new Color(light, light, light + .029f, opacity);
        }
        return Paint("wind-polished methane frost", 2982, Tile("snow grain and sastrugi", size, pixels));
    }

    private Deposit FormDeposit(Mesh source, Vector3 location)
    {
        var patch = new Deposit { Terrain = source, Location = location, LastSeen = Time.unscaledTime, Depth = -10f };
        source.GetVertices(groundPoints);
        source.GetNormals(groundNormals);
        if (groundPoints.Count != groundNormals.Count) return patch;
        // Native marching cubes produces three private vertices per face.
        // Weld the coincident ones to keep wind drifts continuous, and
        // sample light, shelter and curvature only once per shared corner.
        welded.Clear();
        groundMap.Clear();
        bool land = false;
        float rise = Titan.Rise;
        for (int i = 0; i < groundPoints.Count; i++)
        {
            Vector3 p = groundPoints[i] + location;
            Vector3 n = groundNormals[i];
            if (p.y > 19.5f + rise && n.y > .24f) land = true;
            if (!welded.TryGetValue(p, out int index))
            {
                index = welded.Count;
                welded.Add(p, index);
                groundPoints[index] = p;
                groundNormals[index] = n;
            }
            else groundNormals[index] += n;
            groundMap.Add(index);
        }
        if (!land) return patch;
        source.GetTriangles(groundFaces, 0);
        for (int i = 0; i < groundFaces.Count; i++) groundFaces[i] = groundMap[groundFaces[i]];
        Vector3[] points = patch.Bed = new Vector3[welded.Count];
        Vector3[] normals = patch.Normals = new Vector3[welded.Count];
        patch.Threshold = new float[points.Length];
        patch.Vertices = new Vector3[points.Length];
        patch.Tints = new Color32[points.Length];
        Vector2[] uv = new Vector2[points.Length];
        for (int i = 0; i < points.Length; i++)
        {
            Vector3 p = points[i] = groundPoints[i], n = normals[i] = groundNormals[i].normalized;
            float lee = Noise(.0017f * p.x, .0031f * p.z, 32);
            float scour = Noise(.0039f * (p.x + p.z), .0082f * p.z, 64);
            float high = Smooth(22f, 63f, p.y - rise);
            // Collect first in the lee of the wind, last on the steep or
            // scoured faces. Reversing SnowCover reveals those faces again.
            patch.Threshold[i] = .12f + .34f * lee + .27f * scour + .13f * n.x
                + .74f * (1f - n.y) - .16f * high;
            uv[i] = new Vector2(p.x * .132f + .032f * p.z + .33f * lee,
                p.z * .155f - .032f * p.x + .085f * p.y + .19f * scour);
        }
        patch.Ice = new Mesh { name = "Kraken Mare methane deposit", hideFlags = HideFlags.HideAndDontSave,
            indexFormat = source.indexFormat };
        patch.Ice.MarkDynamic();
        patch.Ice.vertices = points;
        patch.Ice.uv = uv;
        patch.Ice.SetTriangles(groundFaces, 0);
        return patch;
    }

    private void ReadShelter()
    {
        protectedGround.Clear();
        canopy.Clear();
        var rooms = RoomController.World?.RoomLookup;
        if (rooms == null) return;
        foreach (var pair in rooms)
        {
            if (!RoomController.IsRoomValid(pair.Value)) continue;
            Grid3 cell = pair.Key;
            var key = new Vector2Int(cell.x, cell.z);
            float top = cell.y * .1f + 1.05f;
            if (!protectedGround.TryGetValue(key, out float h) || h < top) protectedGround[key] = top;
        }
    }

    private bool Sheltered(Vector3 p, float distance2)
    {
        if (protectedGround.Count != 0)
        {
            Grid3 cell = new WorldGrid(p).Value;
            if (protectedGround.TryGetValue(new Vector2Int(cell.x, cell.z), out float h) && p.y < h) return true;
        }
        if (distance2 > 24f * 24f) return false;
        // One vertical visibility check per column, shared across all LOD
        // triangles. This catches natural overhangs, open sheds and eaves.
        Vector2Int k = new(Mathf.RoundToInt(p.x), Mathf.RoundToInt(p.z));
        if (!canopy.TryGetValue(k, out float roof))
        {
            Vector3 top = new(k.x, p.y + 60f, k.y);
            roof = Physics.Raycast(top, Vector3.down, out RaycastHit hit, 64f, Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore) ? hit.point.y : -100f;
            canopy[k] = roof;
        }
        return roof > p.y + 1.05f;
    }

    private void UpdateDeposit(Deposit patch, float now, float near)
    {
        patch.Observer = eye;
        patch.Next = now + (near < 80f ? .18f : near < 240f ? .41f : .79f)
            + .005f * (patch.Terrain.GetInstanceID() & 31);
        patch.Depth = blanket;
        patch.HasCover = false;
        float intensity = Smooth(0f, .22f, blanket) * .97f * air;
        float range = Visibility();
        float haze = .42f + .14f * mist;
        Color shadow = Color.Lerp(new Color(.192f,.236f,.333f), new Color(.625f,.648f,.719f), day);
        Color light = Color.Lerp(new Color(.411f,.496f,.633f), new Color(.996f,.958f,.875f), day);
        light = Color.Lerp(light, new Color(.98f,.406f,.352f), .5f * charge);
        Vector3 key = Vector3.Lerp(Saturn, sun, day).normalized;
        for (int i = 0; i < patch.Bed.Length; ++i)
        {
            Vector3 p = patch.Bed[i], n = patch.Normals[i];
            Vector3 q = TerrainCurvature.Curve(p, eye);
            Vector3 delta = q - eye;
            float d2 = delta.sqrMagnitude;
            float build = Smooth(-.335f, .21f, blanket - patch.Threshold[i]);
            // Coarser terrain combines ledges with steeper faces. Ease the
            // upper slope threshold across the detail fade, never the cutoff
            // for cliff walls. Shared vertices use the same distance curve.
            float distance = Mathf.Sqrt(d2);
            float distant = Smooth(70f, 230f, distance);
            float slope = Smooth(.26f, .81f - .13f * distant, n.y);
            float shore = Smooth(weather.SeaLevel + .11f, weather.SeaLevel + .84f, p.y);
            float amount = intensity * slope * build * shore;
            if (amount > .001f && Sheltered(p, d2)) amount = 0f;
            q.y += amount * (.012f + .047f * blanket);
            // Bias along the sightline on the far LODs. At a grazing angle
            // vertical lift alone can lose the depth test against a ridge.
            q -= delta * (.000045f * distant * amount);
            patch.Vertices[i] = q;
            if (amount <= .001f) { patch.Tints[i] = default; continue; }
            patch.HasCover = true;
            float fog = Smooth(.04f, 1.14f, distance / range);
            float diffuse = Mathf.Clamp01(.07f + .31f * n.y + .62f * Vector3.Dot(n, key));
            Color tone = Color.Lerp(shadow, light, diffuse) * (.79f + .20f * n.y + .05f * build);
            // Apply haze once through the frost colour. Fading alpha as
            // well showed bare rock through a full blanket in storms.
            tone = Color.Lerp(tone, horizon, fog * haze);
            patch.Tints[i] = Tint(tone, amount);
        }
        if (!patch.HasCover) return;
        patch.Ice.SetVertices(patch.Vertices, 0, patch.Vertices.Length, MeshUpdateFlags.DontRecalculateBounds);
        patch.Ice.colors32 = patch.Tints;
    }

    private void DrawSnowCover()
    {
        if (snowFailed) return;
        if (blanket <= .003f)
        {
            if (deposits.Count != 0) ClearSnow();
            return;
        }
        if (submerged > .3f || !viewing) return;
        try
        {
            if (!icePaint) icePaint = IcePaint();
            if (LodPool?.GetValue(null) is not List<LodMeshRenderer> pool) return;
            float now = Time.unscaledTime;
            if (now >= nextCanopy) { ReadShelter(); nextCanopy = now + 1.1f; }
            TerrainCurvature.Refresh();
            float lowestShore = 19.4f + Titan.Rise;
            int budget = deposits.Count == 0 ? 100000 : 24000;
            int visible = 0;
            for (int k = 0; k < pool.Count; ++k)
            {
                LodMeshRenderer tile = pool[k];
                if (!tile || !tile.isActiveAndEnabled) continue;
                // Orbital rocks use the same pool as surface terrain.
                if (tile.CacheObject != null && tile.CacheObject.Key.y >= 1024) continue;
                int id = tile.GetInstanceID();
                if (!lodViews.TryGetValue(id, out MeshRenderer view) || !view)
                    lodViews[id] = view = (LodSurface?.GetValue(tile) as MeshRenderer) ?? tile.GetComponent<MeshRenderer>();
                if (!view || !view.enabled || view.forceRenderingOff) continue;
                Bounds bounds = view.bounds;
                // The frustum already includes the camera's far plane. A
                // radial cap cuts through distant peaks and the screen corners.
                if (bounds.max.y < lowestShore || !GeometryUtility.TestPlanesAABB(skyPlanes, bounds)) continue;
                float near = Mathf.Sqrt(bounds.SqrDistance(eye));
                Mesh source = tile.CurrentMesh;
                if (!source || source.vertexCount == 0 || !source.isReadable) continue;
                Vector3 location = tile.transform.position;
                if (!deposits.TryGetValue(id, out Deposit patch) || patch.Terrain != source ||
                    patch.Location != location)
                {
                    if (budget <= 0 && near > 44f) continue;
                    if (patch?.Ice) Object.Destroy(patch.Ice);
                    deposits[id] = patch = FormDeposit(source, location);
                    budget -= source.vertexCount;
                }
                patch.LastSeen = now;
                if (!patch.Ice) continue;
                // The original three-metre movement threshold would force
                // every distant tile to re-upload repeatedly during jetpack
                // travel. Still refresh immediately on a new mesh or storm.
                float move = Mathf.Clamp(near * .035f, 3f, 40f);
                if (now >= patch.Next || Mathf.Abs(patch.Depth - blanket) > (near < 240f ? .009f : .025f) ||
                    (patch.Observer - eye).sqrMagnitude > move * move)
                    UpdateDeposit(patch, now, near);
                if (!patch.HasCover) continue;
                Submit(patch.Ice, icePaint, Matrix4x4.identity);
                ++visible;
            }
            if (!loggedSnow && visible > 0)
            {
                loggedSnow = true;
                Debug.Log($"Kraken Mare snow on {visible} terrain meshes. Cover {blanket:F2}, snow {snow:F2}.");
            }
            if (now < nextCleanup) return;
            nextCleanup = now + 3f;
            oldDeposits.Clear();
            foreach (var pair in deposits)
                if (now - pair.Value.LastSeen > 10f || !pair.Value.Terrain) oldDeposits.Add(pair.Key);
            foreach (int id in oldDeposits)
            {
                if (deposits[id].Ice) Object.Destroy(deposits[id].Ice);
                deposits.Remove(id);
            }
        }
        catch (Exception error)
        {
            snowFailed = true;
            ClearSnow();
            Debug.LogWarning("Kraken Mare snow cover unavailable. " + error);
        }
    }

    private void ClearSnow()
    {
        foreach (Deposit patch in deposits.Values) if (patch.Ice) Object.Destroy(patch.Ice);
        deposits.Clear();
        lodViews.Clear();
        protectedGround.Clear();
        canopy.Clear();
        nextCanopy = nextCleanup = 0f;
        loggedSnow = false;
    }
}
