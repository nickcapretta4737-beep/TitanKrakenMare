using System;
using Assets.Scripts;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Pipes;
using Assets.Scripts.Objects.Weapons;
using UnityEngine;
using UnityEngine.Rendering;
using Object=UnityEngine.Object;

namespace KrakenMare;

// All visible discharges share one transient mesh. Depth testing is native.
// No colliders, point lights, saved entities or replicated particle streams.
internal static class AlienArcEffects
{
    private const int Capacity=8, Links=5, Segments=64, Forks=6, Quads=Capacity*Links*(Segments+Forks*(8+4));
    private const float LinkDelay=.014f;
    private static readonly (BlackwaterArc Shot,double Time,ProjectileLauncher Gun)[] shots=
        new (BlackwaterArc,double,ProjectileLauncher)[Capacity];
    private static readonly Vector3[] channel=new Vector3[Segments+1], branch=new Vector3[9], twig=new Vector3[5];
    private static int cursor,count;
    private static bool active;
    private static Mesh mesh;
    private static Material paint;
    private static Texture2D glow;
    private static Vector2[] uv;
    private static Vector3[] vertices;
    private static Color[] colours;
    private static int[] triangles;

    internal static void Emit(BlackwaterArc path)
    {
        if(path==null || path.Count is <1 or >Links || !float.IsFinite(path.Origin.sqrMagnitude))return;
        for(int i=0;i<path.Count;i++)if(!float.IsFinite(path.Points[i].sqrMagnitude))return;
        // The same event carries arcs from held guns, wired sentries and traps.
        // Only a held launcher can replace the start point with an animated muzzle.
        ProjectileLauncher gun=null;
        if(path.Gun>0 && Thing.TryFind<Thing>(path.Gun,out var emitter) && emitter){
            if(emitter is Device && emitter.PrefabName==SentryKit.StructureName)
                SentryKit.Track(path.Gun,path.Origin,path.Points[0]);
            else if(emitter is ProjectileLauncher launcher &&
                launcher.PrefabName is AlienArms.ArcPistol or AlienArms.ArcCarbine)gun=launcher;
        }
        shots[cursor]=(path,Time.timeAsDouble,gun);
        cursor=(cursor+1)%Capacity;
        active=true;
    }

    internal static void Reset()
    {
        active=false;
        Array.Clear(shots,0,Capacity);
        if(mesh)Object.Destroy(mesh);
        if(paint)Object.Destroy(paint);
        if(glow)Object.Destroy(glow);
        mesh=null;paint=null;glow=null;
        vertices=null;colours=null;triangles=null;uv=null;cursor=0;
    }

    private static bool Prepare()
    {
        var shader=RodVisuals.FindShader("Sprites/Default");
        if(!shader)return false;
        // The two bands share a white-hot filament. A saturated corona
        // fades to transparency, so the halo also works without bloom.
        const int size=128;
        var pixels=new Color32[size*4];
        for(int i=0;i<size;i++){
            float x=Mathf.Abs(2f*(i+.5f)/size-1f);
            float core=1f-Mathf.SmoothStep(0,1,(x-.052f)/.13f);
            float alpha=Mathf.Max(core,Mathf.Exp(-4.35f*x)*(1f-Mathf.SmoothStep(0,1,(x-.68f)/.32f)));
            pixels[i]=pixels[i+size]=new Color(.025f+.975f*core,.78f+.22f*core,1,alpha);
            pixels[i+2*size]=pixels[i+3*size]=new Color(.54f+.46f*core,.14f+.86f*core,1,alpha);
        }
        glow=new Texture2D(size,4,TextureFormat.RGBA32,false){
            name="Titan arc channels",hideFlags=HideFlags.HideAndDontSave,
            wrapMode=TextureWrapMode.Clamp,filterMode=FilterMode.Bilinear};
        glow.SetPixels32(pixels);
        glow.Apply(false,true);
        paint=new Material(shader){name="Blackwater ion trails",hideFlags=HideFlags.HideAndDontSave,
            mainTexture=glow,renderQueue=3010};
        if(paint.HasProperty("_Color"))paint.SetColor("_Color",Color.white);
        if(paint.HasProperty("_RendererColor"))paint.SetColor("_RendererColor",Color.white);
        if(paint.HasProperty("_Flip"))paint.SetVector("_Flip",Vector4.one);
        vertices=new Vector3[Quads*4];
        uv=new Vector2[vertices.Length];
        colours=new Color[Quads*4];
        triangles=new int[Quads*6];
        for(int i=0;i<Quads;i++){
            int v=4*i,k=6*i;
            triangles[k]=v;triangles[k+1]=v+1;triangles[k+2]=v+2;
            triangles[k+3]=v;triangles[k+4]=v+2;triangles[k+5]=v+3;
        }
        mesh=new Mesh{name="Blackwater discharge",hideFlags=HideFlags.HideAndDontSave};
        mesh.MarkDynamic();
        return true;
    }

    // Midpoint displacement holds the large bends still between strokes.
    // Only the fine leaders change, without touching the simulation RNG.
    private static float Noise(ref uint seed)
    {
        seed=unchecked(seed*1664525u+1013904223u);
        return (seed>>8)*(1f/8388608f)-1f;
    }

    private static void Path(Vector3[] points,int end,Vector3 from,Vector3 to,Vector3 side,Vector3 up,
        float spread,uint seed,uint stroke)
    {
        points[0]=from;
        points[end]=to;
        for(int step=end;step>1;step/=2){
            if(step==4)seed^=unchecked(0x9e3779b9u*stroke);
            for(int i=0;i<end;i+=step){
                var bend=side*Noise(ref seed)+up*Noise(ref seed);
                points[i+step/2]=(points[i]+points[i+step])*.5f+bend*spread;
            }
            spread*=.64f;
        }
    }

    private static float Lifetime(bool heavy)=>heavy?.196f:.152f;

    // A bright return travels back from the contact point. The heavier
    // discharge carries a second stroke along the same ionized channel.
    private static float Intensity(float time,float along,bool heavy)
    {
        if(Titan.ReduceFlashes)
            return .57f*(1f-Mathf.SmoothStep(0,1,time/Lifetime(heavy)));
        float delay=(1f-along)*.028f;
        float leader=1f-Mathf.SmoothStep(0,1,(time-.016f)/.042f);
        float pulse=Mathf.Clamp01(1f-Mathf.Abs(time-.065f-delay)/.024f);
        if(heavy)pulse=Mathf.Max(pulse,.84f*Mathf.Clamp01(1f-Mathf.Abs(time-.123f-delay)/.021f));
        float tail=1f-Mathf.SmoothStep(0,1,(time/Lifetime(heavy)-.70f)/.30f);
        return (.24f+.76f*Mathf.Max(leader,pulse))*tail;
    }

    // A continuous camera-facing strip follows the local tangent. Taper
    // the fingers and cap angular width at the shooter's own muzzle.
    private static void Ribbon(Vector3[] points,int end,Vector3 eye,Vector3 fallback,
        bool heavy,float time,float width,float power,bool fork)
    {
        float row=heavy?.75f:.25f;
        Vector3 edge=fallback, offset=default;
        Color last=Color.white;
        for(int i=0;i<=end;i++){
            float u=(float)i/end;
            var p=points[i];
            var ray=eye-p;
            var tangent=points[Math.Min(i+1,end)]-points[Math.Max(0,i-1)];
            var perpendicular=Vector3.Cross(tangent,ray);
            if(perpendicular.sqrMagnitude>.0000001f){
                perpendicular.Normalize();
                edge=Vector3.Dot(perpendicular,edge)<0 ? -perpendicular : perpendicular;
            }
            float distance=ray.magnitude;
            float radius=Mathf.Min(.031f*distance,(heavy?.138f:.102f)+.0045f*distance);
            var next=edge*(radius*width*(fork?1f-.83f*u:1f-.22f*u));
            float alpha=power*(fork ? 1f-u*u : Intensity(time,u,heavy));
            var colour=new Color(1,1,1,alpha);
            if(i!=0){
                int n=count;
                count+=4;
                vertices[n]=points[i-1]-offset;vertices[n+1]=points[i-1]+offset;
                vertices[n+2]=p+next;vertices[n+3]=p-next;
                colours[n]=colours[n+1]=last;
                colours[n+2]=colours[n+3]=colour;
                uv[n]=uv[n+3]=new Vector2(0,row);
                uv[n+1]=uv[n+2]=new Vector2(1,row);
            }
            last=colour;
            offset=next;
        }
    }

    private static void Bolt(Vector3 eye,Vector3 from,Vector3 to,bool heavy,float time,uint seed)
    {
        float distance=Vector3.Distance(from,to);
        if(!(distance>.01f))return;
        Vector3 forward=(to-from)/distance;
        var side=Vector3.Cross(forward,Mathf.Abs(forward.y)>.94f?Vector3.forward:Vector3.up).normalized;
        var up=Vector3.Cross(side,forward);
        int end=distance<2f ? 8 : distance<6f ? 16 : distance<15f ? 32 : Segments;
        float spread=Mathf.Min(heavy?1.12f:.79f,distance*(heavy?.089f:.071f));
        uint stroke=Titan.ReduceFlashes ? 0u : heavy && time>.12f ? 2u : time>.062f ? 1u : 0u;
        Path(channel,end,from,to,side,up,spread,seed,stroke);

        // All forks start at real channel vertices. None are extra hit
        // points. Draw the white-hot centre over their roots last.
        int forks=Mathf.Clamp(Mathf.CeilToInt(distance*.39f),1,heavy?Forks:4);
        float sign=Noise(ref seed)<0 ? -1 : 1;
        for(int i=0;i<forks;i++,sign=-sign){
            float u=(i+1f+.32f*Noise(ref seed))/(forks+1);
            int root=Mathf.Clamp(Mathf.RoundToInt(u*end),1,end-1);
            float reach=Mathf.Min(heavy?2.35f:1.55f,distance*Mathf.Min(.22f,.67f*(1f-u)));
            var across=side*(sign*(.61f+.28f*Noise(ref seed)))+up*(.71f*Noise(ref seed));
            var tip=channel[root]+(forward*(.72f+.22f*Noise(ref seed))+across)*reach;
            Path(branch,8,channel[root],tip,side,up,reach*.23f,seed,stroke);
            float power=Intensity(time,(float)root/end,heavy);
            if(reach>.26f){
                int split=3+(i&1);
                var spur=branch[split]+(forward*.25f+across*.15f+up*(.44f*Noise(ref seed)))*reach;
                Path(twig,4,branch[split],spur,side,up,reach*.079f,seed,stroke);
                Ribbon(twig,4,eye,side,heavy,time,.26f,power*.69f,true);
            }
            Ribbon(branch,8,eye,side,heavy,time,.50f,power*.88f,true);
        }
        Ribbon(channel,end,eye,side,heavy,time,1f,1f,false);
    }

    internal static void Draw()
    {
        if(!active)return;
        var camera=CameraController.CurrentCamera;
        if(!camera || !camera.isActiveAndEnabled)camera=Camera.main;
        int layer=!camera?-1:(camera.cullingMask&1)!=0?0:LayerMask.NameToLayer("Terrain");
        var eye=camera?camera.transform.position:Vector3.zero;
        count=0;
        active=false;
        double now=Time.timeAsDouble;
        for(int i=0;i<Capacity;i++){
            var (path,start,gun)=shots[i];
            if(path==null)continue;
            float age=(float)(now-start);
            float lifetime=Lifetime(path.Heavy);
            if(age<0 || age>=lifetime+(path.Count-1)*LinkDelay){shots[i]=default;continue;}
            active=true;
            if(layer<0 || camera.orthographic || (eye-path.Origin).sqrMagnitude>225f*225f)continue;
            if(!mesh && !Prepare())return;
            var point=path.Origin;
            if(gun && !gun.IsBeingDestroyed && gun.RootParentHuman && (gun.Position-point).sqrMagnitude<9f){
                var muzzle=gun.MuzzleFlashTransform?gun.MuzzleFlashTransform.position:gun.MuzzleInWorld();
                if((muzzle-point).sqrMagnitude<9f)point=muzzle;
            }
            uint seed=unchecked((uint)(path.Seed^path.Origin.GetHashCode()^(int)path.Gun));
            for(int link=0;link<path.Count;link++){
                float time=age-link*LinkDelay;
                if(time<0f)break;
                seed=unchecked(747796405u*seed+(uint)path.Points[link].GetHashCode());
                if(time<lifetime)Bolt(eye,point,path.Points[link],path.Heavy,time,seed);
                point=path.Points[link];
            }
        }
        if(count==0)return;
        mesh.Clear();
        mesh.SetVertices(vertices,0,count);
        mesh.SetColors(colours,0,count);
        mesh.SetUVs(0,uv,0,count);
        mesh.SetTriangles(triangles,0,count/4*6,0,true);
        Graphics.DrawMesh(mesh,Matrix4x4.identity,paint,layer,camera,0,null,ShadowCastingMode.Off,false);
    }
}
