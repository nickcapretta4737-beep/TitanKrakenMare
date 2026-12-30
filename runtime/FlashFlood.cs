using System;
using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.Atmospherics;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Entities;
using Assets.Scripts.Objects.Pipes;
using Assets.Scripts.Util;
using TerrainSystem;
using TerrainSystem.Lods;
using UnityEngine;
using UnityEngine.Rendering;

namespace KrakenMare;

// A short, local catchment on top of the live voxel field. No terrain
// edits, atmosphere cells or stored water survive the flood envelope.
internal static class FlashFlood
{
    // A source can contribute at most six cells downstream. One more
    // neighbour determines its descent and one widens the channel bank.
    internal const int Margin = 8;
    internal struct Column
    {
        internal float Bed, Head, Groove;
        internal bool Roof;
    }

    private static float Grain(int x, int z, int seed)
    {
        unchecked
        {
            uint h = (uint)(x * 73856093 ^ z * 19349663 ^ seed);
            h = (h ^ (h >> 16)) * 0x7feb352du;
            h = (h ^ (h >> 15)) * 0x846ca68bu;
            return ((h ^ (h >> 16)) & 65535u) * (1f / 65535f) - .5f;
        }
    }

    private static float S(float x)
    {
        x = Mathf.Clamp01(x);
        return x*x*(3f - 2f*x);
    }

    private static float Relief(float x, float z, int seed)
    {
        int a = Mathf.FloorToInt(x), b = Mathf.FloorToInt(z);
        float u = S(x-a), v = S(z-b);
        return Mathf.Lerp(Mathf.Lerp(Grain(a,b,seed), Grain(a+1,b,seed), u),
            Mathf.Lerp(Grain(a,b+1,seed), Grain(a+1,b+1,seed), u), v);
    }

    internal static Column Sample(int x, int z, int seed)
    {
        int bound = VoxelConstants.Offset;
        if (x < -bound || z < -bound || x >= bound || z >= bound) return default;
        // Both Titan maps have single-valued, sub-512 m surface terrain.
        // Find the 50% density crossing in the same coordinates as Landing.
        int lo = 0, hi = 512;
        while (hi-lo > 1)
        {
            int y = (lo+hi)>>1;
            if (VoxelTerrain.GetDensityWorldSpace(new Vector3Int(x,y,z)) >= .5f) lo = y;
            else hi = y;
        }
        float a = VoxelTerrain.GetDensityWorldSpace(new Vector3Int(x,lo,z));
        float b = VoxelTerrain.GetDensityWorldSpace(new Vector3Int(x,hi,z));
        if (a < .5f || b >= .5f) return default;
        float h = lo + VoxelConstants.TerrainMeshOffset.y + (a-.5f)/(a-b);
        // Centimetre-scale rills in loose sediment give even the level
        // landing benches drainage paths. Never move the actual ground.
        float fine = Relief(.21f*x+.071f*z, .21f*z-.071f*x, seed ^ 241);
        float braid = Relief(.072f*x+.33f*fine, .076f*z-.16f*fine, seed);
        float groove = 1f-S((Mathf.Abs(braid+.24f*fine)-.014f)*10.8f);
        return new Column { Bed = h, Head = h-.092f*groove+.029f*fine, Groove = groove };
    }

    internal sealed class Patch
    {
        internal readonly Column[] Ground;
        internal readonly float[] Depth;
        internal readonly Vector2[] Current;
        private readonly int[] outlets, offsets;
        private readonly float[] flux;
        private readonly int width;

        internal Patch(int side)
        {
            width = side;
            Ground = new Column[side*side];
            Depth = new float[Ground.Length];
            Current = new Vector2[Ground.Length];
            outlets = new int[Ground.Length];
            flux = new float[Ground.Length];
            offsets = new[] { -1, 1, -side, side, -side-1, -side+1, side-1, side+1 };
        }

        internal void Drain(Front f)
        {
            Array.Fill(outlets,-1);
            Array.Clear(flux,0,flux.Length);
            Array.Clear(Depth,0,Depth.Length);
            for (int j=1; j<width-1; ++j)
            for (int i=1; i<width-1; ++i)
            {
                int k = i+j*width;
                Column p = Ground[k];
                if (p.Bed <= f.SeaLevel) continue;
                float grade = 0f;
                int best = -1;
                for (int n=0; n<8; ++n)
                {
                    int t = k+offsets[n];
                    Column next = Ground[t];
                    if (next.Bed <= 0f || next.Bed > p.Bed+.012f) continue;
                    float drop = (p.Head-next.Head)*(n<4 ? 1f : .70710678f);
                    if (drop <= grade) continue;
                    grade = drop;
                    best = t;
                }
                outlets[k] = best;
                Current[k] = best < 0 ? Vector2.zero :
                    new Vector2(best%width-i,best/width-j).normalized * (.18f+Mathf.Min(.88f,grade*2f));
            }
            // Count the upstream contributions in a fixed world order.
            // A small loss per metre prevents a lone slope becoming a lake.
            for (int k=0; k<Ground.Length; ++k)
            {
                int to=k;
                float weight=1f;
                for (int step=0; step<Margin-2; ++step)
                {
                    to = outlets[to];
                    if (to<0) break;
                    flux[to] += weight;
                    weight *= .9f;
                }
            }
            float stage = Mathf.Clamp01(f.Flood);
            for (int j=2; j<width-2; ++j)
            for (int i=2; i<width-2; ++i)
            {
                int k = i+j*width;
                Column p = Ground[k];
                if (p.Bed <= f.SeaLevel+.02f) continue;
                float bank = 0f, hollow = .25f, inflow = flux[k];
                for (int n=0; n<4; ++n)
                {
                    int step = offsets[n];
                    float rim = Ground[k+step].Head-p.Head;
                    hollow = Mathf.Min(hollow,rim);
                    bank = Mathf.Max(bank,Mathf.Min(rim,Ground[k-step].Head-p.Head));
                    float adjacent = flux[k+step] * S(1f+rim*6f);
                    inflow = Mathf.Max(inflow, .54f*adjacent);
                }
                float channel = S((inflow-3.6f)/10f);
                float basin = S(bank*5f)*.56f + S(hollow*9f)*.82f;
                float supply = Mathf.Clamp01(channel + basin + p.Groove*(.69f-.54f*Current[k].magnitude));
                // The shallow margins drain first. A depression can hold
                // up to 22 cm while the high banks dry out on the falling limb.
                float filled = stage*(.058f+.115f*supply) - .10f*(1f-supply);
                Depth[k] = Mathf.Clamp(filled+stage*Mathf.Clamp(hollow,0f,.047f),0f,.22f)
                    * S((p.Bed-f.SeaLevel-.02f)*4f);
            }
        }
    }

    // CatchRain already checks room, open sky, gravity and pipe capacity.
    // Use a private stencil on the atmosphere worker, never a camera mesh,
    // physics query or player-dependent snapshot. Adjacent drains reuse taps.
    private struct Tap { internal Column Ground; internal double At; }
    [ThreadStatic] private static Dictionary<Vector2Int,Tap> taps;
    [ThreadStatic] private static Patch intake;
    [ThreadStatic] private static WeakReference<GridController> lastWorld;
    [ThreadStatic] private static int lastSeed;
    internal static float ExtraIntake(Vector3 p, Front f)
    {
        if (!(f.Flood > .001f) || p.y <= f.SeaLevel || p.y > 360f ||
            VoxelTerrain.Octree?.Root == null || VoxelTerrain.ReadOnlyOctree == null) return 0f;
        const int size=2*Margin+2;
        var world=GridController.World;
        if (world?.RoomController == null) return 0f;
        taps ??= new Dictionary<Vector2Int,Tap>(512);
        intake ??= new Patch(size);
        if (lastWorld==null || !lastWorld.TryGetTarget(out var previous) || !ReferenceEquals(world,previous)
            || lastSeed!=f.FloodSeed || taps.Count>8192)
        {
            lastWorld = new WeakReference<GridController>(world);
            lastSeed = f.FloodSeed;
            taps.Clear();
        }
        Vector3 local = p-VoxelConstants.TerrainMeshOffset;
        int x = Mathf.FloorToInt(local.x), z = Mathf.FloorToInt(local.z);
        Column Read(int px,int pz)
        {
            Vector2Int key = new(px,pz);
            if (!taps.TryGetValue(key,out Tap tap) || Math.Abs(f.Seconds-tap.At)>4d)
            {
                tap.Ground=Sample(key.x,key.y,f.FloodSeed);
                tap.At=f.Seconds;
                taps[key]=tap;
            }
            return tap.Ground;
        }
        float tx=local.x-x, tz=local.z-z;
        float Blend(float h0,float h1,float h2,float h3) =>
            Mathf.Lerp(Mathf.Lerp(h0,h1,tx),Mathf.Lerp(h2,h3,tx),tz);
        // Roof collectors and elevated grilles get ordinary rain only.
        float gap=p.y-Blend(Read(x,z).Bed, Read(x+1,z).Bed, Read(x,z+1).Bed, Read(x+1,z+1).Bed);
        if (gap < -.2f || gap >= 1.35f) return 0f;
        for (int j=0,k=0;j<size;++j)
        for (int i=0;i<size;++i,++k)
            intake.Ground[k]=Read(x+i-Margin,z+j-Margin);
        intake.Drain(f);
        int a=Margin*(size+1), b=a+size;
        var water=intake.Depth;
        float depth=Blend(water[a],water[a+1],water[b],water[b+1]);
        return .25f*S(depth/.143f)*S((1.35f-gap)/.95f);
    }
}

internal sealed partial class Visuals
{
    private const int RunRadius = 26, RunSide = 2*RunRadius+1;
    private const int BasinRadius = RunRadius+FlashFlood.Margin, BasinSide = BasinRadius*2+1;
    private struct SurveyPoint
    {
        internal int X, Z;
        internal double Expires;
        internal FlashFlood.Column Sample;
    }
    private sealed class Runoff
    {
        internal readonly FlashFlood.Patch Basin = new(BasinSide);
        internal readonly SurveyPoint[] Cache = new SurveyPoint[128*128];
        internal readonly Vector3[] Position = new Vector3[RunSide*RunSide];
        internal readonly Vector2[] UV = new Vector2[RunSide*RunSide];
        internal readonly Color32[] Color = new Color32[RunSide*RunSide];
        internal readonly int[] Faces = new int[(RunSide-1)*(RunSide-1)*6];
        internal readonly bool[] Clear = new bool[RunSide*RunSide];
        internal Mesh Mesh, Streaks;
        internal readonly Vector3[] Races = new Vector3[4*384];
        internal readonly Color32[] RaceTint = new Color32[4*384];
        internal readonly int[] RaceFaces = new int[6*384];
        internal Material Film;
        internal double Next, Last;
        internal int Seed, Count, RacesUsed;
        internal bool Pending;
    }
    private Runoff runoff;
    private bool floodUnavailable;

    private Runoff BuildRunoff()
    {
        const int size=128;
        var r = new Runoff();
        var pixels = new Color32[size*size];
        for (int k=0;k<pixels.Length;++k)
        {
            float u=(k%size+.5f)/size, v=(k/size+.5f)/size;
            float shift=.08f*Noise(u,v,4)+.024f*Noise(u,v,16);
            float ripple=.63f*Noise(u,v*3f+shift,16) + .37f*Noise(u+v,v*2f+shift,32);
            float line=1f-Smooth(.012f,.083f,Mathf.Abs(ripple-.45f));
            float shade=.61f+.20f*ripple+.19f*line;
            pixels[k]=new Color(shade,shade,Mathf.Min(1f,shade+.04f),1f);
        }
        r.Film=Paint("flash flood ripples",2991,Tile("runoff capillary waves",size,pixels));
        r.Mesh=MeshFor("ephemeral methane channels",r.Position,r.UV,r.Faces);
        // Use the existing soft rain streak from the left third of the
        // drop atlas for glimmers travelling down the actual drainage path.
        var uv=new Vector2[r.Races.Length];
        for (int a=0,k=0;a<uv.Length;a+=4)
        {
            uv[a]=Vector2.zero;
            uv[a+1]=new Vector2(.33f,0f);
            uv[a+2]=Vector2.up;
            uv[a+3]=new Vector2(.33f,1f);
            r.RaceFaces[k++]=a; r.RaceFaces[k++]=a+2; r.RaceFaces[k++]=a+1;
            r.RaceFaces[k++]=a+2; r.RaceFaces[k++]=a+3; r.RaceFaces[k++]=a+1;
        }
        r.Streaks=MeshFor("flowing silver wakes",r.Races,uv,r.RaceFaces);
        return r;
    }

    private static bool CoveredRunoff(Vector3 p)
    {
        var cell=new WorldGrid(p+Vector3.up*.21f);
        if (RoomController.IsRoomValid(GridController.World.RoomController.GetRoom(cell)) ||
            Cell.IsInCrewModule(cell,out _)) return true;
        // Topmost obstruction, including cave roofs and unsealed structures.
        // The dry cutout is visual only. No physics is used on the worker.
        if (!Physics.Raycast(p+Vector3.up*128f,Vector3.down,out RaycastHit roof,127.94f,
            Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)) return false;
        if (roof.collider.gameObject.layer==(int)Layers.Terrain) return true;
        return Thing.TryFind(roof.collider,out Thing owner) && owner && !owner.IsCursor &&
            !owner.IsBeingDestroyed && owner is Structure && owner is not FloorDrain;
    }

    private void SurveyRunoff(Runoff r,int cx,int cz)
    {
        // Fill from the observer out, staggering terrain and roof samples.
        // Recentring normally costs just the newly exposed strip.
        int budget=112;
        Vector3 offset=VoxelConstants.TerrainMeshOffset;
        r.Pending=false;
        for (int radius=0;radius<=BasinRadius;++radius)
        for (int j=-radius;j<=radius;++j)
        for (int i=-radius;i<=radius;i+=Math.Abs(j)==radius ? 1 : radius*2)
        {
            int x=cx+i,z=cz+j;
            int k=(BasinRadius+j)*BasinSide+BasinRadius+i;
            ref SurveyPoint pt=ref r.Cache[(z&127)*128+(x&127)];
            bool known=pt.Expires>0d && pt.X==x && pt.Z==z;
            if (!known || pt.Expires<=weather.Seconds)
            {
                if (budget>0)
                {
                    --budget;
                    pt.Sample=FlashFlood.Sample(x,z,weather.FloodSeed);
                    if (pt.Sample.Bed>weather.SeaLevel-.55f)
                        pt.Sample.Roof=CoveredRunoff(new Vector3(x+offset.x,pt.Sample.Bed,z+offset.z));
                    pt.X=x; pt.Z=z;
                    pt.Expires=weather.Seconds+3.75d+RandomAt(x,z,4095);
                    known=true;
                }
                else r.Pending=true;
            }
            r.Basin.Ground[k]=known ? pt.Sample : default;
        }
    }

    private void ShapeRunoff(Runoff r,int cx,int cz)
    {
        r.Basin.Drain(weather);
        TerrainCurvature.Refresh();
        Vector3 offset=VoxelConstants.TerrainMeshOffset;
        var bed=r.Basin.Ground;
        var depths=r.Basin.Depth;
        float t=(float)(visualTime%4096d);
        float pulse=(float)(visualTime%16d)/16f;
        var dark=Color.Lerp(new Color(.066f,.081f,.119f),new Color(.135f,.173f,.183f),day);
        var bright=Color.Lerp(horizon,glint,.25f+.45f*burst);
        for (int j=0,k=0;j<RunSide;++j)
        for (int i=0;i<RunSide;++i,++k)
        {
            int a=(j+FlashFlood.Margin)*BasinSide+i+FlashFlood.Margin;
            Vector3 p=new(cx+i-RunRadius+offset.x,bed[a].Bed,cz+j-RunRadius+offset.z);
            float h=depths[a];
            r.Clear[k]=!bed[a].Roof && p.y>weather.SeaLevel+.015f;
            Vector3 q=TerrainCurvature.Curve(p,eye);
            // Lower the dry banks into the actual ground. The opaque terrain
            // clips the tapering edges and any fresh cuts through the bed.
            q.y+=h+.007f-.058f*(1f-Smooth(0f,.018f,h));
            r.Position[k]=q;
            Vector2 flow=r.Basin.Current[a];
            r.UV[k]=new Vector2(.21f*p.x+.054f*p.z-pulse, .19f*p.z-.054f*p.x);
            float fade=1f-Smooth(17f,25f,(q-eye).magnitude);
            if (!r.Clear[k] || h<.001f || fade<=0f) { r.Color[k]=default; continue; }
            float bank=Smooth(.003f,.075f,h);
            float capillary=Mathf.Sin(2.63f*p.x-1.47f*p.z-t*2.1f);
            float crest=Mathf.Sin(3.81f*p.y+t*1.88f+.55f*capillary);
            float streak=Smooth(.51f,.99f,crest)*(.22f+flow.magnitude*.57f);
            float fresnel=1f-Mathf.Clamp01(Mathf.Abs(eye.y-q.y)/Mathf.Max(.05f,(q-eye).magnitude));
            Color reflection=Color.Lerp(dark,bright,.10f+.51f*fresnel*fresnel+.32f*streak);
            if (burst>.001f) reflection+=Scarlet*(burst*.33f);
            float strength=fade*air*(.51f+.46f*bank)*Smooth(0f,.019f,h);
            r.Color[k]=Tint(reflection,strength);
        }
        int count=0;
        for (int j=0;j<RunSide-1;++j)
        for (int i=0;i<RunSide-1;++i)
        {
            int a=j*RunSide+i, b=a+1,c=a+RunSide,d=c+1;
            void Face(int x,int y,int z)
            {
                if (!r.Clear[x] || !r.Clear[y] || !r.Clear[z] ||
                    (r.Color[x].a|r.Color[y].a|r.Color[z].a)==0) return;
                float u=r.Position[x].y, v=r.Position[y].y, w=r.Position[z].y;
                if (Mathf.Abs(u-v)>.92f || Mathf.Abs(v-w)>.92f || Mathf.Abs(w-u)>.92f) return;
                r.Faces[count++]=x; r.Faces[count++]=y; r.Faces[count++]=z;
            }
            // Keep diagonal tributaries connected across a one-metre cell.
            if (r.Color[a].a+r.Color[d].a > r.Color[b].a+r.Color[c].a)
            { Face(a,c,d); Face(a,d,b); }
            else { Face(a,c,b); Face(c,d,b); }
        }
        r.Count=count;
        r.RacesUsed=0;
        if (count==0) return;
        r.Mesh.SetVertices(r.Position,0,r.Position.Length,MeshUpdateFlags.DontRecalculateBounds);
        r.Mesh.uv=r.UV;
        r.Mesh.colors32=r.Color;
        r.Mesh.SetTriangles(r.Faces,0,count,0,false);
        r.Mesh.bounds=new Bounds(eye,Vector3.one*88f);
        DriftRunoff(r,cx,cz,t);
    }

    private void DriftRunoff(Runoff r,int cx,int cz,float t)
    {
        Color glow=Color.Lerp(new Color(.52f,.64f,.81f),new Color(1f,.92f,.73f),day);
        int count=0;
        for (int j=1;j<RunSide-1;++j)
        for (int i=1;i<RunSide-1 && count<r.Races.Length;++i)
        {
            int k=j*RunSide+i;
            if (r.Color[k].a<120) continue;
            int a=(j+FlashFlood.Margin)*BasinSide+i+FlashFlood.Margin;
            Vector2 current=r.Basin.Current[a];
            float speed=current.magnitude;
            if (speed<.01f) continue;
            int dx=Math.Sign(current.x), dz=Math.Sign(current.y);
            int b=k+dx+dz*RunSide;
            if (r.Color[b].a<120 || (dx!=0 && dz!=0 && (!r.Clear[k+dx] || !r.Clear[k+dz*RunSide]))) continue;
            Vector3 path=r.Position[b]-r.Position[k];
            if (path.y<-.73f || path.y>.11f) continue;
            float noise=RandomAt(cx+i,cz+j,4095);
            float u=Mathf.Repeat(noise+t*(.37f+.72f*speed),1f);
            float gleam=Smooth(0f,.24f,u)*Smooth(0f,.24f,1f-u);
            Vector3 p=r.Position[k]+path*u+Vector3.up*.006f;
            Vector3 width=new Vector3(-path.z,0f,path.x)*(.024f+.048f*noise);
            Vector3 trail=path*(.084f+.12f*speed);
            r.Races[count]=p-width-trail; r.Races[count+1]=p+width-trail;
            r.Races[count+2]=p-width+trail; r.Races[count+3]=p+width+trail;
            float strength=gleam*(.14f+.26f*speed)*Mathf.Min(r.Color[k].a,r.Color[b].a)/255f;
            r.RaceTint[count]=r.RaceTint[count+1]=r.RaceTint[count+2]=r.RaceTint[count+3]=Tint(glow,strength);
            count+=4;
        }
        if (count==0) return;
        r.RacesUsed=count/4;
        r.Streaks.SetVertices(r.Races,0,r.Races.Length,MeshUpdateFlags.DontRecalculateBounds);
        r.Streaks.colors32=r.RaceTint;
        r.Streaks.SetTriangles(r.RaceFaces,0,r.RacesUsed*6,0,false);
        r.Streaks.bounds=r.Mesh.bounds;
    }

    partial void DrawFlashFlood()
    {
        if (floodUnavailable || weather.Flood<=.001f || submerged>0f || eye.y>360f ||
            GridController.World?.RoomController==null || VoxelTerrain.Octree?.Root==null ||
            VoxelTerrain.ReadOnlyOctree==null) return;
        try
        {
            var r=runoff??=BuildRunoff();
            if (r.Seed!=weather.FloodSeed || visualTime<r.Last || visualTime-r.Last>5d)
            {
                Array.Clear(r.Cache,0,r.Cache.Length);
                r.Seed=weather.FloodSeed;
                r.Next=0d;
                r.Count=0;
                r.RacesUsed=0;
            }
            r.Last=visualTime;
            if (r.Pending || visualTime>=r.Next)
            {
                Vector3 local=eye-VoxelConstants.TerrainMeshOffset;
                int x=Mathf.RoundToInt(local.x),z=Mathf.RoundToInt(local.z);
                SurveyRunoff(r,x,z);
                if (visualTime>=r.Next)
                {
                    ShapeRunoff(r,x,z);
                    r.Next=visualTime+.11d;
                }
            }
            if (r.Count>0) Submit(r.Mesh,r.Film,Matrix4x4.identity);
            if (r.RacesUsed>0) Submit(r.Streaks,wet,Matrix4x4.identity);
        }
        catch (Exception error)
        {
            floodUnavailable=true;
            Debug.LogWarning("Kraken Mare surface runoff unavailable. "+error.Message);
        }
    }
}
