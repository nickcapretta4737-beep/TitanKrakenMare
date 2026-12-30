using UnityEngine;
namespace KrakenMare;

// Exercise the production grid and tile compaction with CPU projection matrices.
// These checks count geometry. They do not estimate frame times on the GPU.
internal sealed partial class Visuals
{
    private static void Check(bool valid, string message)
    {
        if (!valid) throw new Exception(message);
    }

    private static Matrix4x4 CameraView(Vector3 eye, float yaw, float pitch, float fov,
        float roll=0f, float far=1100f, float aspect=16f/9f)
    {
        const float rad = MathF.PI/180f, near = .1f;
        float c = MathF.Cos(yaw*rad), s = MathF.Sin(yaw*rad);
        float a = MathF.Cos(pitch*rad), b = MathF.Sin(pitch*rad);
        float u = MathF.Cos(roll*rad), v = MathF.Sin(roll*rad);
        Vector3 forward = new(s*a, b, c*a), right = new(c, 0f, -s), up = new(-s*b, a, -c*b);
        float y = 1f/MathF.Tan(fov*rad*.5f);
        Vector4 Row(Vector3 r) => new(r.x, r.y, r.z, -Vector3.Dot(eye,r));
        Matrix4x4 m = new();
        m.SetRow(0, Row((u*right+v*up)*(y/aspect)));
        m.SetRow(1, Row((u*up-v*right)*y));
        m.SetRow(2, Row(forward*((far+near)/(far-near))) - new Vector4(0,0,0,2f*near*far/(far-near)));
        m.SetRow(3, Row(forward));
        return m;
    }

    private int CheckView(Matrix4x4 m, bool[] dry)
    {
        SelectWater(m);
        var used = new bool[Stride*Stride];
        var drawn = new bool[dry.Length];
        int GridIndex(int i)
        {
            int packed = waterIndices[i];
            Check((uint)packed < waterVertexCount, "Index out of packed vertex range");
            int column = waterVertices[packed] % Stride;
            Check(0 <= firstWaveColumn && firstWaveColumn <= column && column < waveColumnLimit &&
                waveColumnLimit <= Stride, "Visible vertex would read an uncomputed wave phase");
            used[packed] = true;
            return waterVertices[packed];
        }
        for (int i=0; i<waterIndexCount; i+=6)
        {
            int a = GridIndex(i), b = a+Stride;
            int q = a-a/Stride;
            Check(a%Stride < Stride-1 && GridIndex(i+1)==b && GridIndex(i+2)==a+1 &&
                GridIndex(i+3)==b && GridIndex(i+4)==b+1 && GridIndex(i+5)==a+1,
                "Triangle order or diagonal changed");
            Check(!dry[q] && !drawn[q], "Dry or duplicate quad");
            drawn[q] = true;
        }
        Check(used.Count(f=>f)==waterVertexCount &&
            waterVertices.Take(waterVertexCount).Distinct().Count()==waterVertexCount,
            "Unused or repeated vertex");
        // Independently project the eight corners of each skipped quad's
        // wave envelope. A single clip plane must exclude all eight corners.
        for (int q=0; q<dry.Length; q++)
        {
            if (dry[q] || drawn[q]) continue;
            int x = q%(Stride-1), z = q/(Stride-1), outside = 63;
            for (int corner=0; corner<8; corner++)
            {
                var v = m*new Vector4(coord[x+(corner&1)], corner<4 ? -.88f : .16f,
                    coord[z+((corner>>1)&1)], 1f);
                outside &= (v.x < -v.w ? 1 : 0) | (v.x > v.w ? 2 : 0) |
                    (v.y < -v.w ? 4 : 0) | (v.y > v.w ? 8 : 0) |
                    (v.z < -v.w ? 16 : 0) | (v.z > v.w ? 32 : 0);
            }
            Check(outside!=0, "Potentially visible water removed");
        }
        CacheWaterMask(dry);
        Check(!SelectWater(m), "Stable view rebuilt geometry");
        return waterVertexCount;
    }

    internal void CheckWaterViews()
    {
        CheckHighlights();
        BuildWaterGrid();
        bool[] mask = new bool[distantDry.Length];
        CacheWaterMask(mask);
        Check(CheckView(new Matrix4x4(),mask)==Stride*Stride, "Full grid coverage");
        Check(CheckView(CameraView(new(0,8,0),0,83,60),mask)==0, "Upward view should skip sea");
        // Same eye and direction, different projection during sight transitions.
        int Ready(float zoom) => CheckView(CameraView(new(0,8,0),0,-12,
            360f/MathF.PI*MathF.Atan(MathF.Tan(MathF.PI/6)/zoom)),mask);
        int hip=Ready(1),iron=Ready(1.35f),glass=Ready(5);
        Check(hip>iron && iron>glass && glass>0 && Ready(1)==hip,"Water tiles follow zoom in and out");
        var still=CameraView(new(0,8,0),0,-12,60);
        SelectWater(still);
        const int samples=12000;
        for(int i=0;i<500;++i)SelectWater(still);
        long allocated=GC.GetAllocatedBytesForCurrentThread();
        long begin=System.Diagnostics.Stopwatch.GetTimestamp();
        for(int i=0;i<samples;++i)Check(!SelectWater(still),"Stationary view changed");
        double cost=System.Diagnostics.Stopwatch.GetElapsedTime(begin).TotalMicroseconds/samples;
        long bytes=GC.GetAllocatedBytesForCurrentThread()-allocated;
        Console.WriteLine($"Stationary ocean tile selection, {samples} calls, {cost:F3} us/call, {bytes} bytes allocated.");
        foreach (float pitch in new[] {-87f,-23f,0f,17f,84f})
        foreach (float fov in new[] {8f,60f,97f})
        {
            CheckView(CameraView(new(3.95f,.08f,-3f),59,pitch,fov,34,2000,2.3f),mask);
            CheckView(CameraView(new(-3f,-25f,1f),133,pitch,fov,-16,80,.8f),mask);
        }
        var down = CameraView(new(0,8,0),0,-90,60);
        Array.Fill(mask,true);
        Check(!CacheWaterMask(mask) && CheckView(down,mask)==0, "Sealed view");
        mask[Half*(Stride-1)+Half] = false;
        Check(CacheWaterMask(mask) && CheckView(down,mask)==4, "Opening one wet quad");
        Check(waveColumnLimit-firstWaveColumn == TileSide+1, "A single wet tile should need one column span");
        Console.WriteLine($"One wet tile uses {7*(waveColumnLimit-firstWaveColumn)}/{7*Stride} X phase pairs.");
        // Undisturbed source columns at the three authored start benches.
        // Exclude runtime beach extensions, player construction and rooms.
        foreach (var start in new Vector3[] {new(0,8,0), new(-736,72,-532), new(720,46,704)})
        {
            origin = start;
            RefreshDistant();
            Array.Copy(distantDry, mask, mask.Length);
            for (int z=0; z<Cells; ++z)
            for (int x=0; x<Cells; ++x)
            {
                bool dry = !SeaBasin.Source(origin.x+2*(x-Radius),origin.z+2*(z-Radius));
                for (int j=boundaries[z+EdgeLoops]; j<boundaries[z+EdgeLoops+1]; j++)
                for (int i=boundaries[x+EdgeLoops]; i<boundaries[x+EdgeLoops+1]; i++)
                    mask[j*(Stride-1)+i] = dry;
            }
            CacheWaterMask(mask);
            int wet = CheckView(new Matrix4x4(),mask), total = 0, quads = 0, columns = 0;
            for (int yaw=0; yaw<360; yaw+=45)
            {
                total += CheckView(CameraView(new(0,start.y,0),yaw,0,60),mask);
                quads += waterIndexCount/6;
                if (waterVertexCount != 0) columns += waveColumnLimit-firstWaveColumn;
            }
            Check(wet>0 && total<wet*5, "Limited geometry reduction in start views");
            Console.WriteLine($"Water at ({start.x},{start.z}), mean of 8 level headings: " +
                $"{total/8f:F0}/{wet} wet vertices shaded, {quads/8f:F0}/{mask.Count(v=>!v)} quads, " +
                $"{total/8f/(Stride*Stride):P1} of original uploaded vertex count per pass, " +
                $"{columns*7/8f:F0}/{7*Stride} X phase pairs.");
        }
    }
}
