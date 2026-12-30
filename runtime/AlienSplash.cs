using System;
using Assets.Scripts;
using Assets.Scripts.Networking;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace KrakenMare;

// Reuse the most recent camera's actual water triangles, including their
// shoreline cutouts. A local pool keeps the height measured by the shot.
internal sealed partial class Visuals
{
    internal bool SplashSurface(ref Vector3 p)
    {
        if(!ready || failed || !hasWater || !double.IsFinite(lastWave))return true;
        float x=p.x-origin.x,z=p.z-origin.z;
        int i=LowerBound(x)-1,j=LowerBound(z)-1;
        if(i<0 || j<0 || dry[j*(Stride-1)+i])return false;
        float u=Mathf.InverseLerp(coord[i],coord[i+1],x);
        float v=Mathf.InverseLerp(coord[j],coord[j+1],z);
        int a=j*Stride+i,b=a+Stride;
        float r=surface[a+1].y,t=surface[b].y;
        p.y=origin.y+(u+v<=1f
            ? surface[a].y*(1f-u-v)+r*u+t*v
            : surface[b+1].y*(u+v-1f)+r*(1f-v)+t*(1f-u));
        return true;
    }

    internal void SplashLight(ref Color foam,ref Color glimmer,ref Vector3 drift)
    {
        if(!ready || failed)return;
        // Muted blue in Saturn's light, honey-coloured near the daytime sun.
        Color shade=Color.Lerp(new Color(.43f,.54f,.69f),horizon,.33f);
        Color lit=Color.Lerp(new Color(.97f,.963f,.925f),horizon,.33f);
        Color spray=Color.Lerp(shade,lit,day)*(1f-.14f*mist);
        spray=Color.Lerp(spray,internalLight,.48f*submerged);
        spray+=Scarlet*(.24f*burst);
        foam=Tint(spray,1f);
        glimmer=Tint(spray*1.17f+saturnLight*.09f,1f);
        drift=Vector3.ClampMagnitude(surfaceWind,20f)*.047f;
    }
}

// One dynamic transparent mesh per camera, regardless of the number of
// impacts. No particle objects, physics bodies, liquid cells or saved state.
internal static class AlienSplash
{
    private const int Capacity=12, Edges=24, Jets=8, Drops=18;
    private const int Quads=Capacity*(2*Edges+Jets+Drops+1);
    private const float Gravity=1.354293f, Life=1.62f;
    private struct Burst
    {
        internal Vector3 Hit, Travel;
        internal float Age, Scale;
        internal bool Live, Ocean;
    }
    private struct Bead
    {
        internal Vector3 Launch;
        internal float Size, Drag;
    }
    private static readonly Burst[] bursts=new Burst[Capacity];
    private static readonly Bead[] beads=new Bead[Capacity*(Jets+Drops)];
    private static readonly Vector3[] ring=new Vector3[Edges];
    private static int cursor, count;
    private static bool active;
    private static Vector3[] vertices;
    private static Color[] colours;
    private static Vector2[] uv;
    private static int[] triangles;
    private static Mesh mesh;
    private static Texture2D atlas;
    private static Material paint;

    internal static void Emit(Vector3 hit,Vector3 direction)
    {
        if(Application.isBatchMode || GameManager.IsBatchMode || !float.IsFinite(hit.sqrMagnitude) ||
           !float.IsFinite(direction.sqrMagnitude) || !Titan.Read(out var front))return;
        var view=CameraController.CurrentCamera;
        if(view && view.isActiveAndEnabled && (view.transform.position-hit).sqrMagnitude>190f*190f)return;
        int slot=cursor;
        cursor=(cursor+1)%Capacity;
        active=true;
        direction.Normalize();
        // Only remote hits need tolerance for the tide moving in transit.
        bool ocean=hit.y==front.SeaLevel || (NetworkManager.IsClient &&
            Mathf.Abs(hit.y-front.SeaLevel)<.01f && Sea.SurfaceConnected(hit.x,hit.z,front.SeaLevel));
        var travel=new Vector3(direction.x,0f,direction.z);
        bursts[slot]=new Burst{
            Hit=hit, Travel=travel, Age=-1f, Live=true, Ocean=ocean,
            Scale=(ocean ? 1f : .66f)*(.87f+.21f*Mathf.Abs(direction.y))
        };
        uint seed=unchecked((uint)(hit.GetHashCode()+slot*7919))|1u;
        float RandomUnit()
        {
            seed^=seed<<13;seed^=seed>>17;seed^=seed<<5;
            return (seed&65535u)/65536f;
        }
        float spin=RandomUnit()*2f*Mathf.PI;
        for(int i=0;i<Jets+Drops;i++){
            bool jet=i<Jets;
            float angle=spin+i*2.39996f+RandomUnit()*.4f;
            var radial=new Vector3(Mathf.Cos(angle),0f,Mathf.Sin(angle));
            float outward=jet ? 1.2f+1.7f*RandomUnit() : .45f+1.58f*RandomUnit();
            var launch=radial*outward+travel*(jet ? 1.55f : .67f);
            launch.y=jet ? 2.8f+4.4f*RandomUnit() : .63f+1.89f*RandomUnit();
            beads[slot*(Jets+Drops)+i]=new Bead{
                Launch=launch*bursts[slot].Scale,
                Size=(jet ? .038f+.058f*RandomUnit() : .011f+.021f*RandomUnit())*bursts[slot].Scale,
                Drag=jet ? 7.6f : 1.65f+1.8f*RandomUnit()
            };
        }
    }

    // Four little masks share one draw: a dark trough beside a bright
    // wavelet, refracting beads, tapered fans and the soft central spray.
    private static bool Prepare()
    {
        var shader=RodVisuals.FindShader("Sprites/Default");
        if(!shader)return false;
        const int size=128;
        var texels=new Color32[size*size];
        for(int y=0;y<size;y++)
        for(int x=0;x<size;x++){
            float u=((x%64)+.5f)/32f-1f,v=((y%64)+.5f)/32f-1f;
            float radius=u*u+v*v, brightness=1f, alpha;
            if(y<64 && x<64){
                float crest=Mathf.Exp(-23f*(v-.21f)*(v-.21f));
                float trough=Mathf.Exp(-12f*(v+.28f)*(v+.28f));
                alpha=crest+.67f*trough;
                brightness=1f-.91f*trough;
            }else if(y<64){
                alpha=Mathf.Clamp01((.92f-radius)*4.5f);
                brightness=.58f+.36f*radius+.52f*Mathf.Exp(-12f*((u+.24f)*(u+.24f)+(v-.33f)*(v-.33f)));
            }else{
                float grain=Mathf.PerlinNoise(5f+4f*u,2f+6f*v);
                float width=x<64 ? .49f+.27f*v : .86f;
                float edge=Mathf.Clamp01(1f-u*u/(width*width)-v*v);
                alpha=edge*(.28f+.94f*grain);
            }
            texels[x+y*size]=new Color(brightness,brightness,brightness,alpha);
        }
        atlas=new Texture2D(size,size,TextureFormat.RGBA32,true){
            name="Kraken Mare splash",hideFlags=HideFlags.HideAndDontSave,
            wrapMode=TextureWrapMode.Clamp,filterMode=FilterMode.Trilinear
        };
        atlas.SetPixels32(texels);
        atlas.Apply(true,true);
        paint=new Material(shader){name="Methane spray",hideFlags=HideFlags.HideAndDontSave,
            mainTexture=atlas,renderQueue=2987};
        if(paint.HasProperty("_Color"))paint.SetColor("_Color",Color.white);
        if(paint.HasProperty("_RendererColor"))paint.SetColor("_RendererColor",Color.white);
        if(paint.HasProperty("_Flip"))paint.SetVector("_Flip",Vector4.one);
        for(int i=0;i<Edges;i++){
            float a=(i*2f*Mathf.PI)/Edges;
            ring[i]=new Vector3(Mathf.Cos(a),0,Mathf.Sin(a));
        }
        vertices=new Vector3[Quads*4];
        colours=new Color[vertices.Length];
        uv=new Vector2[vertices.Length];
        triangles=new int[Quads*6];
        for(int i=0;i<Quads;i++){
            int k=6*i,n=4*i;
            triangles[k]=n;triangles[k+1]=n+1;triangles[k+2]=n+2;
            triangles[k+3]=n;triangles[k+4]=n+2;triangles[k+5]=n+3;
        }
        mesh=new Mesh{name="Kraken Mare water impacts",hideFlags=HideFlags.HideAndDontSave};
        mesh.MarkDynamic();
        return true;
    }

    private static void Quad(int tile,Vector3 a,Vector3 b,Vector3 c,Vector3 d,Color tint,float alpha)
    {
        int n=count;
        count+=4;
        vertices[n]=a;vertices[n+1]=b;vertices[n+2]=c;vertices[n+3]=d;
        tint.a=alpha;
        colours[n]=colours[n+1]=colours[n+2]=colours[n+3]=tint;
        float u=(tile&1)*.5f+.012f,v=(tile>>1)*.5f+.012f;
        uv[n]=new Vector2(u,v);uv[n+1]=new Vector2(u+.476f,v);
        uv[n+2]=new Vector2(u+.476f,v+.476f);uv[n+3]=new Vector2(u,v+.476f);
    }

    private static void Ripple(Visuals water,Vector3 centre,float t,float scale,Color tint,float alpha)
    {
        if(t<0 || t>=1.44f)return;
        float radius=(.068f+1.12f*t/(1f+.38f*t))*scale;
        float width=(.052f+.041f*t)*scale;
        float opacity=alpha*(1f-Mathf.SmoothStep(0f,1f,t/1.44f));
        Vector3 inner=default,outer=default;
        bool last=false;
        for(int i=0;i<=Edges;i++){
            Vector3 ray=ring[i%Edges];
            Vector3 a=centre+ray*(radius-width),b=centre+ray*(radius+width);
            bool wet=water==null || (water.SplashSurface(ref a) && water.SplashSurface(ref b));
            a.y+=.018f;b.y+=.018f;
            if(wet && last)Quad(0,inner,a,b,outer,tint,opacity*(.83f+.16f*ray.x));
            last=wet;inner=a;outer=b;
        }
    }

    private static void Spray(int slot,Vector3 centre,Transform view,Color foam,Color glint,Vector3 wind)
    {
        ref var hit=ref bursts[slot];
        float t=hit.Age;
        var sight=view.forward;
        if(t<.52f){
            float puff=1f-Mathf.Exp(-9f*(t+.025f));
            Vector3 spot=centre+hit.Travel*(.19f*puff)+Vector3.up*(.17f*hit.Scale*puff);
            Vector3 x=view.right*((.1f+.42f*puff)*hit.Scale),y=view.up*(.31f*hit.Scale*puff);
            Quad(3,spot-x-y,spot+x-y,spot+x+y,spot-x+y,foam,.78f*(1f-t/.52f));
        }
        for(int i=t<.48f ? 0 : Jets;i<Jets+Drops;i++){
            ref var bead=ref beads[slot*(Jets+Drops)+i];
            bool jet=i<Jets;
            // Analytic linear drag, with Titan's gravity acting throughout.
            float age=t+(jet ? .018f : .006f);
            float decay=Mathf.Exp(-age*bead.Drag);
            float flight=(1f-decay)/bead.Drag;
            Vector3 terminal=wind-Vector3.up*(Gravity/bead.Drag);
            Vector3 path=bead.Launch*flight+terminal*(age-flight);
            if(path.y<=0f)continue;
            Vector3 velocity=jet ? path : Vector3.Lerp(terminal,bead.Launch,decay);
            Vector3 edge=Vector3.Cross(sight,velocity);
            float speed=edge.magnitude;
            Vector3 x=(speed>.0001f ? edge/speed : view.right)*bead.Size;
            if(jet){
                Vector3 end=centre+path;
                Quad(2,centre-x,centre+x,end+1.6f*x,end-1.6f*x,foam,.94f*(1f-t/.48f));
            }else{
                Vector3 p=centre+path;
                Vector3 y=Vector3.Cross(x.normalized,sight)*(bead.Size+.019f*speed);
                float fade=1f-Mathf.InverseLerp(.91f,Life,t);
                Quad(1,p-x-y,p+x-y,p+x+y,p-x+y,glint,fade);
            }
        }
    }

    internal static void Tick(bool paused)=>Tick(paused,null);

    internal static void Tick(bool paused,Visuals visuals)
    {
        if(!active)return;
        float dt=paused ? 0f : Time.unscaledDeltaTime;
        var camera=CameraController.CurrentCamera;
        if(!camera || !camera.isActiveAndEnabled)camera=Camera.main;
        int layer=!camera ? -1 : (camera.cullingMask&1)!=0 ? 0 : LayerMask.NameToLayer("Terrain");
        bool draw=layer>=0 && (camera.cullingMask&(1<<layer))!=0 && !camera.orthographic;
        Color foam=new(.63f,.68f,.74f),glimmer=new(.82f,.84f,.81f);
        var wind=Vector3.zero;
        visuals?.SplashLight(ref foam,ref glimmer,ref wind);
        count=0;
        active=false;
        for(int i=0;i<Capacity;i++){
            ref var hit=ref bursts[i];
            if(!hit.Live)continue;
            hit.Age=hit.Age<0f ? 0f : hit.Age+dt;
            if(hit.Age>=Life){hit.Live=false;continue;}
            active=true;
            if(!draw || (camera.transform.position-hit.Hit).sqrMagnitude>190f*190f)continue;
            if(!mesh && !Prepare())return;
            var water=hit.Ocean ? visuals : null;
            var centre=hit.Hit;
            if(water!=null && !water.SplashSurface(ref centre))water=null;
            Ripple(water,centre,hit.Age,hit.Scale,glimmer,.9f);
            Ripple(water,centre,hit.Age-.17f,hit.Scale*.88f,foam,.65f);
            Spray(i,centre,camera.transform,foam,glimmer,hit.Ocean ? wind : Vector3.zero);
        }
        if(count==0)return;
        mesh.Clear();
        mesh.SetVertices(vertices,0,count);
        mesh.SetColors(colours,0,count);
        mesh.SetUVs(0,uv,0,count);
        mesh.SetTriangles(triangles,0,count/4*6,0,true);
        Graphics.DrawMesh(mesh,Matrix4x4.identity,paint,layer,camera,0,null,ShadowCastingMode.Off,false);
    }

    internal static void Reset()
    {
        active=false;
        cursor=count=0;
        Array.Clear(bursts,0,bursts.Length);
        if(mesh)Object.Destroy(mesh);
        if(paint)Object.Destroy(paint);
        if(atlas)Object.Destroy(atlas);
        mesh=null;paint=null;atlas=null;
        vertices=null;colours=null;uv=null;triangles=null;
    }
}
