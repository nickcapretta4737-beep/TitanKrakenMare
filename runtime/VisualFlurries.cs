using UnityEngine;
using UnityEngine.Rendering;

namespace KrakenMare;

internal sealed partial class Visuals
{
    private const int CrystalCount = 3328;
    private struct Crystal
    {
        internal Vector3 Start;
        internal float Fall, Drag, Phase, Radius;
    }
    private Crystal[] crystals;
    private Mesh flurry;
    private Material crystalPaint;
    private Vector3[] iceQuads;
    private Color32[] iceColors;
    private int[] iceIndices;

    private void BuildFlurries()
    {
        var stable = new System.Random(370471);
        float Range(float a,float b)=>a+(b-a)*(float)stable.NextDouble();
        crystals = new Crystal[CrystalCount];
        iceQuads = new Vector3[4 * CrystalCount];
        iceColors = new Color32[iceQuads.Length];
        iceIndices = new int[6 * CrystalCount];
        Vector2[] uv = new Vector2[iceQuads.Length];
        for (int i = 0, j = 0; i < crystals.Length; ++i)
        {
            crystals[i] = new Crystal
            {
                Start = new Vector3(Range(-13f, 13f), Range(-7f, 7f), Range(-13f, 13f)),
                Fall = Range(.31f, .87f), Drag = Range(.49f, .83f),
                Phase = Range(0f, 6.2831853f), Radius = Range(.009f, .032f)
            };
            int a = i * 4;
            uv[a] = Vector2.zero;
            uv[a + 1] = Vector2.right;
            uv[a + 2] = Vector2.up;
            uv[a + 3] = Vector2.one;
            iceIndices[j++] = a;
            iceIndices[j++] = a + 2;
            iceIndices[j++] = a + 1;
            iceIndices[j++] = a + 2;
            iceIndices[j++] = a + 3;
            iceIndices[j++] = a + 1;
        }
        const int size = 48;
        Color32[] pixels = new Color32[size * size];
        for (int k = 0; k < pixels.Length; ++k)
        {
            float x = (k % size + .5f) / size * 2f - 1f, y = (k / size + .5f) / size * 2f - 1f;
            float a = Mathf.Atan2(y, x);
            float r = Mathf.Sqrt(x*x + y*y) * (1.02f + .10f * Mathf.Cos(5f*a) + .09f * Mathf.Sin(3f*a));
            float alpha = 1f - Smooth(.34f, .83f, r);
            pixels[k] = new Color(1f, 1f, 1f, alpha);
        }
        Texture2D ice = Tile("suspended methane crystals", size, pixels);
        ice.wrapMode = TextureWrapMode.Clamp;
        flurry = MeshFor("polar flurry", iceQuads, uv, iceIndices);
        flurry.bounds = new Bounds(Vector3.zero, Vector3.one * 36f);
        crystalPaint = Paint("drifting crystals", 2996, ice);
    }

    private void DrawFlurries()
    {
        bool grit = dust > snow;
        float density = Mathf.Clamp01(Mathf.Max(snow, dust * .91f));
        if (density < .002f || submerged > .01f || eye.y > 350f) return;
        if (!flurry) BuildFlurries();
        float now = Time.unscaledTime;
        if (now >= nextCanopy) { ReadShelter(); nextCanopy = now + 1.1f; }
        // Evaluate advection from the shared clock even for a mid-storm join.
        // The same streaks occupy the same space regardless of frame rate.
        float driftSpeed=weather.Kind switch {7=>20f,6=>19f,10=>9f,5=>14f,_=>15f};
        float carried=(float)(weather.StormAge+visualTime-weather.Seconds)*driftSpeed;
        Vector3 heading=new(-weather.FromX,0,-weather.FromZ);
        Vector3 right = viewing.transform.right;
        Vector3 forward = viewing.transform.forward;
        // Project the flow into the screen plane. Keep a full flake face
        // even when the viewer turns to look straight into the wind.
        Vector3 driftAxis=Vector3.ProjectOnPlane(heading-Vector3.up*(grit?.04f:.12f),forward);
        float crosswind=driftAxis.magnitude;
        Vector3 along=crosswind>.08f?driftAxis/crosswind:right;
        Vector3 across=Vector3.Cross(forward,along);
        Color tone = grit ? Color.Lerp(new Color(.46f,.27f,.16f), new Color(.99f,.59f,.241f), day)
            : Color.Lerp(new Color(.69f,.79f,.948f), new Color(1f,.987f,.956f), day);
        Color rgba = Tint(tone, 1f);
        float strength=Smooth(0f,.23f,density);
        int total = Mathf.CeilToInt(density * CrystalCount), count = 0;
        for (int i = 0; i < total; ++i)
        {
            ref Crystal crystal = ref crystals[i];
            float phase = crystal.Phase + time * (.87f + crystal.Fall);
            float sway = Mathf.Sin(phase);
            float turn = Mathf.Cos(phase * 1.23f);
            float drift = carried * crystal.Drag;
            Vector3 p = crystal.Start - eye;
            p.x = Mathf.Repeat(p.x + heading.x*drift + .44f * sway + 13f, 26f) - 13f;
            p.y = Mathf.Repeat(p.y - time * crystal.Fall * (grit ? .25f : 1f) + .26f * turn + 7f, 14f) - 7f;
            p.z = Mathf.Repeat(p.z + heading.z * drift + .51f * turn + 13f, 26f) - 13f;
            float dist = p.sqrMagnitude;
            if (dist < .15f || dist > 169f || Vector3.Dot(p, forward) <= .05f) continue;
            Vector3 wp = p + eye;
            if (wp.y < weather.SeaLevel + .08f || Sheltered(wp, dist)) continue;
            float visibility = Smooth(.15f, 1.04f, dist) * (1f - Smooth(79f, 169f, dist))
                * (1f - Smooth(5.3f, 7f, Mathf.Abs(p.y)));
            // Mix fine crystals with broad, translucent ribbons of spindrift
            // in the same mesh and stay within the existing particle budget.
            bool spray=i%11==0;
            float radius=crystal.Radius*(grit?.74f:1.22f)*(spray?3.15f:1f);
            float tilt=sway*(grit?.16f:.46f);
            float length=1f+crosswind*breeze*crystal.Drag*(grit?2.9f:1.28f);
            Vector3 dx=(along+across*tilt)*(radius*length);
            Vector3 dy=(across-along*tilt)*(radius*(.85f+.14f*turn));
            int a = count++ * 4;
            iceQuads[a] = p - dx - dy;
            iceQuads[a + 1] = p + dx - dy;
            iceQuads[a + 2] = p - dx + dy;
            iceQuads[a + 3] = p + dx + dy;
            rgba.a=visibility*strength*(spray?.17f:grit?.70f:.84f+.14f*turn);
            iceColors[a] = iceColors[a+1] = iceColors[a+2] = iceColors[a+3] = rgba;
        }
        if (count == 0) return;
        flurry.SetVertices(iceQuads, 0, iceQuads.Length, MeshUpdateFlags.DontRecalculateBounds);
        flurry.SetColors(iceColors, 0, iceColors.Length, MeshUpdateFlags.DontRecalculateBounds);
        flurry.SetTriangles(iceIndices, 0, count * 6, 0, false);
        Submit(flurry, crystalPaint, Matrix4x4.Translate(eye));
    }
}
