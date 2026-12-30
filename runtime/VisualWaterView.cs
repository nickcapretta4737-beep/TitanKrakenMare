using System;
using UnityEngine;

namespace KrakenMare;

internal sealed partial class Visuals
{
    // Frame constants shared by all surface vertices. Keep the two additions in
    // their original order when both lights are present at twilight.
    private readonly struct WaterHighlights
    {
        private readonly Vector3 sun;
        private readonly Color glint, saturnLight, horizon, saturated, pale;
        private readonly float direct, solarLane, silverLight, inverseWidth, invSolarBearing;

        internal WaterHighlights(Vector3 sun, Color glint, Color saturnLight, Color horizon,
            float saturnTransmission, float day, float mist, float energy)
        {
            this.sun = sun;
            this.glint = glint;
            this.saturnLight = saturnLight;
            this.horizon = horizon;
            direct = Smooth(-.08f, .16f, sun.y) * (1f - .89f * mist);
            solarLane = Smooth(-.12f, .14f, sun.y) * (1f - Smooth(.48f, .94f, sun.y)) * (1f - mist);
            silverLight = saturnTransmission * (1f - day);
            inverseWidth = 1f / (.003f + .025f * energy);
            invSolarBearing = solarLane == 0f ? 0f : 1f / Mathf.Sqrt(sun.x * sun.x + sun.z * sun.z + .0001f);
            saturated = glint * (1.33f * direct);
            pale = saturnLight * (.38f * saturnTransmission * (1f - day));
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        internal Color Shade(float rx, float ry, float rz, float fresnel, float breeze, ref Color baseColor, out float alpha)
        {
            // The compact solar lobe still tints the flecks at night.
            float solarDistance = Mathf.Max(0f, 1f - (rx * sun.x + ry * sun.y + rz * sun.z));
            float solar = 1f / (1f + inverseWidth * solarDistance);
            Color highlight = direct == 0f ? default : saturated * (solar * solar * (.32f + .68f * fresnel));
            if (silverLight != 0f)
            {
                float planetaryDistance = Mathf.Max(0f, 1f - (ry * Saturn.y + rz * Saturn.z));
                float planetary = 1f / (1f + 125f * planetaryDistance);
                highlight += pale * (planetary * planetary);
            }
            baseColor += highlight;

            float lane = 0f, silver = 0f;
            // Smooth is exactly zero behind each light and outside its
            // narrow reflection lane. Avoid evaluating both ramps there.
            float bearing = solarLane != 0f ? (rx * sun.x + rz * sun.z) * invSolarBearing : 0f;
            bool sunward = bearing > 0f && ry < .92f;
            bool saturnward = silverLight != 0f && rz > 0f && ry < .77f;
            if (sunward || saturnward)
            {
                float horizontal = 1f / Mathf.Sqrt(.0001f + rx * rx + rz * rz);
                Color track = default;
                if (sunward && bearing * horizontal > .938f)
                {
                    lane = solarLane * Smooth(.938f, 1f, bearing * horizontal) * Smooth(.92f, .21f, ry);
                    track = glint * (.114f * lane);
                }
                if (saturnward && rz * horizontal > .95f)
                {
                    silver = silverLight * Smooth(.95f, 1f, rz * horizontal) * Smooth(.77f, .16f, ry);
                    track += saturnLight * (.17f * silver);
                }
                if (lane != 0f || silver != 0f) baseColor += track;
            }
            alpha = Mathf.Min(.90f, .14f + .39f * solar * direct + .08f * breeze + .46f * lane + .71f * silver);
            Color shimmer = Color.Lerp(horizon, glint, solar + lane);
            return silver == 0f ? shimmer : Color.Lerp(shimmer, saturnLight, silver * 1.7f);
        }
    }

    private const int Half = 81, Stride = 2 * Half + 1;
    // The regularly spaced core of the mesh ends at +/- 61 m. Each
    // two-metre world cell covers 1, 2 or 4 mesh intervals on each axis.
    private const int Cells = 61, Radius = Cells / 2, EdgeLoops = Half - 58;
    private readonly bool[] distantDry = new bool[(Stride - 1) * (Stride - 1)];
    private readonly int[] boundaries = new int[Cells + 1 + EdgeLoops * 2];
    private const int SurveySide = 257, SurveySpacing = 16;
    private readonly int[] offshore = new int[SurveySide * SurveySide];
    private readonly float[] coord = new float[Stride];
    private Vector3 origin;

    private void BuildWaterGrid()
    {
        // Every 2 m room boundary in the near field is an exact vertex.
        // Use one continuous grid through the progressively coarser outer sea.
        for (int i = 0; i <= Half; ++i)
        {
            float d = i <= 26 ? i * .5f : i <= 42 ? i - 13f :
                i <= 58 ? 29f + (i - 42) * 2f : 61f * Mathf.Pow(1.215f, i - 58);
            coord[Half + i] = d;
            coord[Half - i] = -d;
        }
        for (int i = 0; i < boundaries.Length; ++i)
            boundaries[i] = i < EdgeLoops ? i : i > EdgeLoops + Cells ? Stride - boundaries.Length + i :
                LowerBound((i - EdgeLoops) * 2f - Cells);
        // Summed-area table of the fixed 4096 m basin, used only beyond
        // the near mask. A large offshore triangle can cover a channel
        // even with every corner on land, or cover a wholly dry valley.
        for (int j = 1; j < SurveySide; ++j)
        {
            int total = 0;
            for (int i = 1; i < SurveySide; ++i)
            {
                if (SeaBasin.Source(i*SurveySpacing - 2056, j*SurveySpacing - 2056)) ++total;
                offshore[j*SurveySide + i] = total + offshore[(j-1)*SurveySide + i];
            }
        }
    }

    private int LowerBound(float x)
    {
        int lo = 0, hi = Stride - 1;
        while (lo < hi)
        {
            int mid = (lo + hi) >> 1;
            if (coord[mid] < x - .001f) lo = mid + 1;
            else hi = mid;
        }
        return lo;
    }

    private bool CoversChannel(float left, float right, float bottom, float top)
    {
        int a = Mathf.Clamp(Mathf.FloorToInt((left + 2037f)/SurveySpacing), 0, SurveySide-1);
        int b = Mathf.Clamp(Mathf.CeilToInt((right + 2059f)/SurveySpacing), 0, SurveySide-1);
        int c = Mathf.Clamp(Mathf.FloorToInt((bottom + 2037f)/SurveySpacing), 0, SurveySide-1) * SurveySide;
        int d = Mathf.Clamp(Mathf.CeilToInt((top + 2059f)/SurveySpacing), 0, SurveySide-1) * SurveySide;
        return offshore[d+b] - offshore[d+a] - offshore[c+b] + offshore[c+a] > 0;
    }

    private void RefreshDistant()
    {
        // Several distant triangles span an entire headland. Test their
        // corners and the margins of the tidal strip as well as the middle,
        // letting the opaque terrain clip the parts that fall under land.
        Array.Clear(distantDry, 0, distantDry.Length);
        for (int j = 0; j < boundaries.Length - 1; ++j)
        for (int i = 0; i < boundaries.Length - 1; ++i)
        {
            if (i >= EdgeLoops && i < EdgeLoops + Cells && j >= EdgeLoops && j < EdgeLoops + Cells) continue;
            int x0 = boundaries[i], x1 = boundaries[i+1], z0 = boundaries[j], z1 = boundaries[j+1];
            float left = origin.x + coord[x0], right = origin.x + coord[x1];
            float bottom = origin.z + coord[z0], top = origin.z + coord[z1];
            float x = (left + right) * .5f, z = (bottom + top) * .5f;
            if (CoversChannel(left,right,bottom,top) || SeaBasin.Source(x,z) ||
                SeaBasin.Source(left,bottom) || SeaBasin.Source(right,bottom) ||
                SeaBasin.Source(left,top) || SeaBasin.Source(right,top) ||
                SeaBasin.Source(x,bottom-11f) || SeaBasin.Source(x,top+11f) ||
                SeaBasin.Source(left-11f,z) || SeaBasin.Source(right+11f,z)) continue;
            for (int row = z0; row < z1; row++)
            for (int col = x0; col < x1; col++) distantDry[row * (Stride-1) + col] = true;
        }
    }

    // Group wet quads into 6x6 tiles. Every vertex of an intersecting tile
    // keeps its original wave, shading and triangle diagonal. Neighbours share
    // one packed vertex at the edge, even when their tile enters the view.
    private const int TileSide = 6, TileCount = (Stride - 1) / TileSide;
    private struct WaterTile
    {
        internal int Start, End, FirstColumn;
        internal float Left, Right, Near, Far;
        internal bool Visible;

        internal bool Outside(Vector4 plane)
        {
            // Allow for the -0.88 m wetting front, +0.15 m wave crests and
            // nearby spray at the edges of the camera. Use local metres.
            return plane.w + (plane.x < 0f ? Left : Right) * plane.x +
                (plane.z < 0f ? Near : Far) * plane.z + 2f * Math.Abs(plane.y) < -.01f;
        }
    }

    private readonly WaterTile[] waterTiles = new WaterTile[TileCount * TileCount];
    private readonly bool[] previousDry = new bool[(Stride-1)*(Stride-1)];
    private readonly int[] wetQuads = new int[(Stride-1)*(Stride-1)];
    private readonly int[] vertexMap = new int[Stride*Stride], waterVertices = new int[Stride*Stride];
    private readonly int[] waterIndices = new int[(Stride-1)*(Stride-1)*6];
    private int waterTileCount, waterVertexCount, waterIndexCount;
    private int firstWaveColumn, waveColumnLimit;
    private bool initializedTiles, rebuildWater;
    private Matrix4x4 lastWaterView;

    private bool CacheWaterMask(bool[] mask)
    {
        if (initializedTiles && mask.AsSpan().SequenceEqual(previousDry)) return waterTileCount > 0;
        Array.Copy(mask, previousDry, mask.Length);
        initializedTiles = rebuildWater = true;
        waterTileCount = 0;
        int count = 0;
        for (int z = 0; z < Stride-1; z += TileSide)
        for (int x = 0; x < Stride-1; x += TileSide)
        {
            int start = count;
            for (int j = z; j < z+TileSide; ++j)
            for (int i = x; i < x+TileSide; ++i)
                if (!mask[j*(Stride-1)+i]) wetQuads[count++] = j*Stride+i;
            if (start == count) continue;
            waterTiles[waterTileCount++] = new WaterTile {
                Start = start, End = count, FirstColumn = x, Left = coord[x]-2f, Right = coord[x+TileSide]+2f,
                Near = coord[z]-2f, Far = coord[z+TileSide]+2f
            };
        }
        return count > 0;
    }

    private int PackCorner(int vertex)
    {
        int mapped = vertexMap[vertex];
        if (mapped != 0) return mapped - 1;
        waterVertices[waterVertexCount] = vertex;
        vertexMap[vertex] = waterVertexCount + 1;
        return waterVertexCount++;
    }

    // The complete clip matrix includes the water origin, camera roll and
    // zoom. Exact equality allows a stationary camera to reuse the tile set.
    // A changed wet mask always repacks, even if the camera hasn't moved.
    private bool SelectWater(Matrix4x4 clipFromWater)
    {
        if (!rebuildWater && clipFromWater.Equals(lastWaterView)) return false;
        lastWaterView=clipFromWater;
        Vector4 w = clipFromWater.GetRow(3), x = clipFromWater.GetRow(0),
            y = clipFromWater.GetRow(1), z = clipFromWater.GetRow(2);
        Vector4 left = w+x, right = w-x, bottom = w+y, top = w-y, near = w+z, far = w-z;
        for (int i = 0; i < waterTileCount; ++i)
        {
            ref WaterTile tile = ref waterTiles[i];
            bool visible = !(tile.Outside(left) || tile.Outside(right) ||
                tile.Outside(bottom) || tile.Outside(top) || tile.Outside(near) || tile.Outside(far));
            if (visible == tile.Visible) continue;
            tile.Visible = visible;
            rebuildWater = true;
        }
        if (!rebuildWater) return false;
        rebuildWater = false;
        Array.Clear(vertexMap, 0, vertexMap.Length);
        waterVertexCount = waterIndexCount = 0;
        firstWaveColumn = Stride;
        waveColumnLimit = 0;
        for (int i = 0; i < waterTileCount; ++i)
        {
            ref WaterTile tile = ref waterTiles[i];
            if (!tile.Visible) continue;
            // Include the shared rightmost vertex of the tile. All seven
            // wave trains reuse this span until visible geometry changes.
            firstWaveColumn = Math.Min(firstWaveColumn, tile.FirstColumn);
            waveColumnLimit = Math.Max(waveColumnLimit, tile.FirstColumn + TileSide + 1);
            for (int j = tile.Start; j < tile.End; ++j)
            {
                int a = wetQuads[j], b = a+Stride;
                int tl = PackCorner(a), bl = PackCorner(b), tr = PackCorner(a+1), br = PackCorner(b+1);
                int p = waterIndexCount;
                waterIndices[p] = tl; waterIndices[p+1] = bl; waterIndices[p+2] = tr;
                waterIndices[p+3] = bl; waterIndices[p+4] = br; waterIndices[p+5] = tr;
                waterIndexCount += 6;
            }
        }
        return true;
    }
}
