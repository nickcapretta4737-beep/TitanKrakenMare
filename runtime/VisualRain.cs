using System;
using Assets.Scripts.GridSystem;
using UnityEngine;
using UnityEngine.Rendering;

namespace KrakenMare;

internal sealed partial class Visuals
{
    private const int MaxDrops = 1024;
    private const float RingLifetime = .52f;
    private readonly System.Random droplets = new(91827);
    private struct Drop
    {
        internal Vector3 Position, Velocity;
        internal float Width, Age, Lifetime;
        internal bool Impact;
    }
    private readonly Drop[] falling = new Drop[MaxDrops];
    private int used;
    private float accumulated;
    private double lastRain = double.NegativeInfinity;
    private Vector3 lastEye;
    private Mesh precipitation;
    private Material wet;
    private Vector3[] dropVertex;
    private Color[] dropTint;
    private Vector2[] dropUv;
    private int[] dropIndex;

    private void BuildRain()
    {
        dropVertex = new Vector3[MaxDrops * 4];
        dropUv = new Vector2[MaxDrops * 4];
        dropTint = new Color[MaxDrops * 4];
        dropIndex = new int[MaxDrops * 6];
        for (int i = 0, t = 0; i < dropVertex.Length; i += 4)
        {
            dropIndex[t++] = i; dropIndex[t++] = i + 2; dropIndex[t++] = i + 1;
            dropIndex[t++] = i + 2; dropIndex[t++] = i + 3; dropIndex[t++] = i + 1;
        }
        const int size = 96;
        Color32[] pixels = new Color32[size * size];
        for (int k = 0; k < pixels.Length; ++k)
        {
            float x = (k % size + .5f) / size, y = (k / size + .5f) / size;
            float alpha;
            if (x < .33f)
            {
                float w = Mathf.Abs(x - .165f) * 6f;
                float strength = (1f - Smooth(0f, .82f, w)) * Smooth(0f, .25f, y) * (1f - Smooth(.27f, 1f, y));
                alpha = Mathf.Sqrt(strength);
            }
            else
            {
                float u = (x - .666667f) * 3f, v = y * 2f - 1f;
                float r = Mathf.Sqrt(u * u + v * v);
                float edge = 1f - Smooth(.006f, .078f, Mathf.Abs(r - .82f));
                float echo = 1f - Smooth(.0f, .068f, Mathf.Abs(r - .56f));
                alpha = edge * (.56f + .58f * v * v) + .47f * echo;
            }
            pixels[k] = new Color(1f, 1f, 1f, alpha);
        }
        var tex = Tile("raindrops and ripples", size, pixels);
        tex.wrapMode = TextureWrapMode.Clamp;
        precipitation = MeshFor("methane drizzle", dropVertex, dropUv, dropIndex);
        wet = Paint("liquid streaks", 2995, tex);
        precipitation.bounds = new Bounds(Vector3.zero, Vector3.one * 60f);
        lastRain = double.NegativeInfinity;
        used = 0;
        accumulated = 0f;
    }

    private float RandomRange(float a, float b) => a + (b - a) * (float)droplets.NextDouble();

    private void Emit()
    {
        // Methane drops hang in Titan's dense air. Trace each drop's entire
        // slanted path before emission to keep eaves and walls rainproof.
        Vector3 velocity = surfaceWind*RandomRange(.68f,.90f) - Vector3.up*RandomRange(1.34f,2.31f);
        // In a gale the old lead placed most of the capped drop pool well
        // beyond the visible rain. Keep more of each trace near the viewer.
        float ageToEye = Mathf.Lerp(1.22f,.73f,breeze);
        Vector3 start = eye + new Vector3(RandomRange(-8.5f, 8.5f), RandomRange(-.45f, 2.3f), RandomRange(-8.5f, 8.5f))
            - velocity * ageToEye;
        float speed = velocity.magnitude;
        Vector3 direction = velocity / speed;
        // Start the cast well upwind of the visible segment. Discard
        // sheltered paths entirely, including under terrain overhangs.
        const float lead = 52f;
        float lifetime = Mathf.Lerp(3.15f,2.16f,breeze);
        float surfaceTime = (weather.SeaLevel - start.y) / velocity.y;
        if (surfaceTime <= 0f) return;
        if (Physics.Raycast(start - direction * lead, direction, out RaycastHit hit, lead + speed * lifetime,
            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            lifetime = (hit.distance - lead - .027f) / speed;
        if (lifetime <= .02f) return;
        bool splash = surfaceTime < lifetime;
        falling[used++] = new Drop
        {
            Position = start, Velocity = velocity, Width = RandomRange(.007f, .016f)*(weather.Kind==9 ? 1.5f : 1f),
            Age = 0f, Lifetime = splash ? surfaceTime : lifetime, Impact = splash
        };
    }

    private bool SurfaceAt(ref Vector3 p)
    {
        // Same two triangles as the visible water mesh, so the rings don't
        // float over a trough or appear in the cut-out of a sealed room.
        float x = p.x - origin.x, z = p.z - origin.z;
        int i = LowerBound(x) - 1, j = LowerBound(z) - 1;
        if (i < 0 || j < 0 || i >= Stride - 1 || j >= Stride - 1 || dry[j * (Stride - 1) + i]) return false;
        float tx = (x - coord[i]) / (coord[i + 1] - coord[i]);
        float tz = (z - coord[j]) / (coord[j + 1] - coord[j]);
        int a = j * Stride + i, b = a + Stride;
        float height = tx + tz < 1f ?
            (1f - tx - tz) * surface[a].y + tx * surface[a + 1].y + tz * surface[b].y :
            (tx + tz - 1f) * surface[b + 1].y + (1f - tx) * surface[b].y + (1f - tz) * surface[a + 1].y;
        p.y = origin.y + height + .007f;
        return true;
    }

    private void DrawRain()
    {
        float dt = (float)(visualTime - lastRain);
        lastRain = visualTime;
        if (dt < 0f || dt > 1f || (lastEye - eye).sqrMagnitude > 196f) used = 0;
        lastEye = eye;
        if (submerged > .05f || eye.y > 360f || rain < .002f)
        {
            used = 0;
            accumulated = 0f;
            return;
        }
        dt = Mathf.Clamp(dt, 0f, .12f);
        // Preserve the hard ten-ray budget, including after a hitch.
        accumulated = Mathf.Min(10f, accumulated + dt * ((weather.Kind==9 ? 448f : 328f) * rain));
        while (used < MaxDrops && accumulated >= 1f)
        {
            Emit();
            --accumulated;
        }
        int count = 0;
        Color shade = Color.Lerp(new Color(.56f, .66f, .81f), new Color(1f, .944f, .831f), day);
        float shutter=Mathf.Lerp(.025f,.017f,breeze);
        Vector3 forward=viewing.transform.forward;
        for (int i = used - 1; i >= 0; --i)
        {
            ref Drop drop = ref falling[i];
            drop.Age += dt;
            float delta = drop.Age - drop.Lifetime;
            if (delta > (drop.Impact ? RingLifetime : 0f))
            {
                falling[i] = falling[--used];
                continue;
            }
            bool splash = delta > 0f;
            Vector3 p = drop.Position + drop.Velocity * Mathf.Min(drop.Age, drop.Lifetime);
            if (splash && !SurfaceAt(ref p)) continue;
            if (roofs.Count > 0)
            {
                Grid3 grid = new WorldGrid(p).Value;
                if (roofs.TryGetValue(new Vector2Int(grid.x, grid.z), out float top) && p.y < top + .03f) continue;
            }
            p -= eye;
            float dist = p.sqrMagnitude;
            if (dist < .06f || dist > 196f || Vector3.Dot(forward,p)<-.5f) continue;
            Vector3 right, up;
            float opacity;
            if (splash)
            {
                float life = delta / RingLifetime;
                float radius = .026f + .235f * Mathf.Sqrt(life);
                right = Vector3.right * radius;
                up = Vector3.forward * radius;
                opacity = .64f * (1f - life);
            }
            else
            {
                up = drop.Velocity * -shutter;
                p += up;
                right = Vector3.Cross(up, p).normalized * drop.Width;
                opacity = .75f * Smooth(0f, .18f, drop.Age) * Smooth(0f, .11f, -delta);
            }
            opacity *= Smooth(.06f, .82f, dist) * (1f - Smooth(77f, 190f, dist));
            int a = 4 * count++;
            dropVertex[a] = p - right - up;
            dropVertex[a + 1] = p + right - up;
            dropVertex[a + 2] = p - right + up;
            dropVertex[a + 3] = p + right + up;
            float u0 = splash ? .33333f : 0f, u1 = splash ? 1f : .33f;
            dropUv[a] = new Vector2(u0, 0f);
            dropUv[a + 1] = new Vector2(u1, 0f);
            dropUv[a + 2] = new Vector2(u0, 1f);
            dropUv[a + 3] = new Vector2(u1, 1f);
            dropTint[a] = dropTint[a + 1] = dropTint[a + 2] = dropTint[a + 3] = Tint(shade, opacity);
        }
        if (count == 0) return;
        precipitation.SetVertices(dropVertex, 0, dropVertex.Length, MeshUpdateFlags.DontRecalculateBounds);
        precipitation.colors = dropTint;
        precipitation.uv = dropUv;
        precipitation.SetTriangles(dropIndex, 0, count * 6, 0, false);
        Submit(precipitation, wet, Matrix4x4.Translate(eye));
    }
}
