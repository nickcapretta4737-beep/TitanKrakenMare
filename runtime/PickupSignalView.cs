using System;
using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.Objects;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering;
using Object=UnityEngine.Object;

namespace KrakenMare;

// The canister is a normal hand item. Its signal is drawn separately so
// neither the smoke nor the tall beam changes pickup, storage or physics.
[HarmonyPatch]
internal sealed class PickupSignalView : MonoBehaviour
{
    private enum Finish { Grip, Orange, White, Steel, Glass }
    private static readonly Vector3 Size=new(.094f,.212f,.094f);
    private static RodVisuals.Model shell;
    private static Sprite icon;
    private static Material signal;
    private static Texture2D atlas;
    private static readonly HashSet<PickupSignalView> plumes=new();
    private static bool drawing;
    private Item owner;
    private const int Puffs=42, Quads=Puffs+4;
    private const float Rate=8f;
    private Mesh mesh;
    private Vector3[] vertices,births;
    private int[] indices,stamps;
    private Vector2[] uv;
    private Color[] colours;
    private int used;

    [HarmonyPrefix,HarmonyPatch(typeof(Thing),nameof(Thing.Awake))]
    private static void FreshRenderers(Thing __instance)
    {
        if(__instance.PrefabName==PickupSignal.Id)Rod.ClearRenderers(__instance);
    }

    // Native CachePrefabBounds measures renderers. The dedicated server
    // needs the same dimensions even when no graphics resources exist.
    [HarmonyPostfix,HarmonyPatch(typeof(Thing),nameof(Thing.CachePrefabBounds))]
    private static void Fit(Thing __instance)
    {
        if(__instance.PrefabName!=PickupSignal.Id)return;
        __instance.Bounds=new Bounds(Vector3.zero,Size);
        __instance.SurfaceArea=2f*(Size.x*Size.y+Size.x*Size.z+Size.y*Size.z)*__instance.SurfaceAreaScale;
    }

    internal static void Configure(Item prefab)
    {
        // Replace the disk's thin physical shape on the private clone only.
        var solid=prefab.GetComponent<BoxCollider>();
        if(!solid || solid.isTrigger)solid=prefab.gameObject.AddComponent<BoxCollider>();
        foreach(var old in prefab.GetComponentsInChildren<Collider>(true))
            if(old!=solid && !old.isTrigger && !old.CompareTag("UIHelper"))Object.DestroyImmediate(old);
        solid.center=Vector3.zero;
        solid.size=Size;
        solid.enabled=true;
        Fit(prefab);

        // Use the native cylindrical grip. Its mirrored hand transform is
        // still applied by Item.SetHandPosition on equip and after swaps.
        var flare=Prefab.Find<Item>("ItemRoadFlare");
        if(flare)
        {
            var s=flare.Bounds.size;
            var axis=s.y>=s.x && s.y>=s.z ? Vector3.up : s.z>s.x ? Vector3.forward : Vector3.right;
            var pose=Quaternion.Euler(flare.LocalRotationInHand);
            prefab.GripType=flare.GripType;
            prefab.LocalOffSetInHand=flare.LocalOffSetInHand+pose*flare.Bounds.center;
            prefab.LocalRotationInHand=(pose*Quaternion.FromToRotation(Vector3.up,axis)).eulerAngles;
        }
        if(GameManager.IsBatchMode || Application.isBatchMode ||
            SystemInfo.graphicsDeviceType==GraphicsDeviceType.Null)return;
        drawing=true;
        if(!prefab.TryGetComponent<PickupSignalView>(out _))prefab.gameObject.AddComponent<PickupSignalView>();
        if(!icon)icon=Icon();
        prefab.Thumbnail=icon;
        prefab.Thumbnails=Array.Empty<Sprite>();
        shell??=Body();
        if(shell==null)return;
        Rod.ClearRenderers(prefab);
        var filter=prefab.GetComponent<MeshFilter>() ?? prefab.gameObject.AddComponent<MeshFilter>();
        var renderer=prefab.GetComponent<MeshRenderer>() ?? prefab.gameObject.AddComponent<MeshRenderer>();
        foreach(var old in prefab.GetComponentsInChildren<MeshRenderer>(true))
        {
            if(old==renderer || old.CompareTag("UIHelper") || old.CompareTag("ExcludeFromBounds"))continue;
            Object.DestroyImmediate(old);
        }
        filter.sharedMesh=shell.Mesh;
        renderer.sharedMaterials=shell.Materials;
        renderer.enabled=true;
    }

    private static RodVisuals.Model Body()
    {
        var shader=RodVisuals.FindShader("Standard") ?? RodVisuals.FindShader("Legacy Shaders/Diffuse");
        if(!shader)return null;
        var paint=new[]{
            RodVisuals.Material(shader,"Signal rubber",new Color32(25,34,41,255),.11f,.21f),
            RodVisuals.Material(shader,"Signal enamel",new Color32(255,81,10,255),.22f,.52f),
            RodVisuals.Material(shader,"Signal markings",new Color32(248,235,203,255),.08f,.34f),
            RodVisuals.Material(shader,"Signal latch",new Color32(116,143,154,255),.72f,.45f),
            RodVisuals.Material(shader,"Signal lens",new Color32(59,231,234,255),.28f,.72f)
        };
        var b=new RodVisuals.ModelBuilder<Finish>(paint);
        void Band(float y,float top,float r,float end,Finish finish)=>
            b.Tube(Vector3.up*y,Vector3.up*top,r,end,20,finish);
        Band(-.106f,-.095f,.040f,.046f,Finish.Grip);
        Band(-.095f,-.082f,.046f,.046f,Finish.Grip);
        Band(-.082f,.058f,.041f,.041f,Finish.Orange);
        Band(-.079f,-.073f,.042f,.042f,Finish.Steel);
        Band(-.061f,-.052f,.042f,.042f,Finish.White);
        Band(.034f,.041f,.042f,.042f,Finish.White);
        Band(.054f,.062f,.046f,.046f,Finish.Grip);
        Band(.062f,.080f,.041f,.035f,Finish.Steel);
        Band(.080f,.091f,.035f,.030f,Finish.Grip);
        Band(.091f,.099f,.019f,.016f,Finish.Glass);
        b.Ring(Vector3.up*.091f,Vector3.up*.102f,.024f,.019f,16,Finish.Steel);
        for(int i=0;i<12;i++)
        {
            Quaternion turn=Quaternion.Euler(0,30*i,0);
            b.Box(turn*new Vector3(0,.068f,.039f),new(.008f,.011f,.004f),Finish.Grip,turn);
            if(i%3!=0)continue;
            b.Box(turn*new Vector3(0,-.009f,.040f),new(.034f,.069f,.005f),Finish.Grip,turn);
            b.Box(turn*new Vector3(0,-.031f,.043f),new(.020f,.004f,.002f),Finish.Glass,turn);
            for(int row=0;row<2;row++)
                for(int side=-1;side<=1;side+=2)
                    b.Box(turn*new Vector3(side*.006f,.010f-row*.016f,.043f),
                        new(.017f,.005f,.002f),Finish.White,turn*Quaternion.Euler(0,0,-side*36));
        }
        // Spring clip and pull ring sit clear of the optical window.
        b.Box(new(-.039f,.033f,.014f),new(.008f,.108f,.012f),Finish.Steel,Quaternion.Euler(0,0,-4));
        b.Box(new(-.028f,.086f,.014f),new(.027f,.008f,.012f),Finish.Steel);
        b.Ring(new(.029f,.087f,-.003f),new(.029f,.087f,.003f),.017f,.013f,16,Finish.White);
        return b.Build("Titan / pickup smoke canister");
    }

    private static Sprite Icon()
    {
        const int size=96;
        var pixels=new Color32[size*size];
        Color32 edge=new(13,19,24,255),steel=new(139,162,164,255),hot=new(255,109,22,255),
            light=new(255,241,193,255),blue=new(58,239,245,255);
        void Face(Color32 tint,params Vector2Int[] points)
        {
            for(int i=0;i<points.Length;i++)points[i]+=new Vector2Int((points[i].y-46)/4,0);
            RodVisuals.FillIconFace(pixels,size,tint,points);
        }
        void Bar(Color32 tint,int x,int y,int w,int h)=>
            Face(tint,new(x,y),new(x+w,y),new(x+w,y+h),new(x,y+h));
        Face(edge,new(29,10),new(66,10),new(66,71),new(58,83),new(38,83),new(29,71));
        Bar(new(165,48,10,255),31,17,33,50);
        Bar(hot,31,17,26,50);
        Bar(light,33,18,3,46);
        Bar(light,31,23,32,4);Bar(light,31,58,32,4);
        Bar(edge,38,29,19,27);
        for(int y=36;y<=45;y+=9)Face(light,new(40,y),new(47,y+5),new(55,y),new(55,y+4),new(47,y+10),new(40,y+4));
        Bar(blue,42,31,11,2);Bar(steel,28,41,4,34);
        Bar(steel,32,70,29,4);Bar(blue,41,79,14,4);
        Bar(steel,57,75,12,3);Bar(steel,57,84,12,3);Bar(steel,66,76,3,11);Bar(steel,57,76,3,11);
        return RodVisuals.CreateIcon(pixels,size,"Titan / pickup signal");
    }

    // One shared atlas. The left half is a soft, irregular optical density
    // field. The right half holds a cyan beam with a narrow white core.
    private static bool PrepareSignal()
    {
        var shader=RodVisuals.FindShader("Sprites/Default");
        if(!shader)return false;
        const int side=128;
        var pixels=new Color32[side*side*2];
        for(int y=0;y<side;y++)for(int x=0;x<side;x++)
        {
            float u=(x+.5f)/side,v=(y+.5f)/side;
            float a=2f*u-1f,b=2f*v-1f,r=Mathf.Sqrt(a*a+b*b);
            float n=.56f*Mathf.PerlinNoise(3.7f*u+7,3.7f*v)+.28f*Mathf.PerlinNoise(9*u,9*v+2)+
                .12f*Mathf.PerlinNoise(21*u,21*v)+.04f*Mathf.PerlinNoise(49*u,49*v);
            float density=Mathf.SmoothStep(0,1,(.72f-r+(.85f*n-.29f))/.45f)*
                Mathf.SmoothStep(0,1,(.98f-r)*5f)*(.38f+.72f*n);
            pixels[y*side*2+x]=new Color(.76f+.24f*n,.42f+.58f*n,.6f+.4f*n,density);
            float core=Mathf.Exp(-a*a*110f);
            pixels[y*side*2+x+side]=new Color(.08f+.90f*core,.85f+.15f*core,1f,
                core+.29f*Mathf.Exp(-a*a*12f)+.075f*Mathf.Exp(-a*a*4f));
        }
        atlas=new Texture2D(side*2,side,TextureFormat.RGBA32,false)
            {name="Pickup smoke and laser",wrapMode=TextureWrapMode.Clamp,filterMode=FilterMode.Bilinear};
        atlas.SetPixels32(pixels);
        atlas.Apply(false,true);
        signal=new Material(shader){name="Titan pickup signal",mainTexture=atlas,
            renderQueue=3013,hideFlags=HideFlags.HideAndDontSave};
        if(signal.HasProperty("_Flip"))signal.SetVector("_Flip",Vector4.one);
        return true;
    }

    private void Allocate()
    {
        vertices=new Vector3[Quads*4];colours=new Color[vertices.Length];
        uv=new Vector2[vertices.Length];indices=new int[Quads*6];
        births=new Vector3[Puffs];stamps=new int[Puffs];
        for(int i=0;i<Quads;i++)
        {
            int v=4*i,t=6*i;
            indices[t]=v;indices[t+1]=v+1;indices[t+2]=v+2;
            indices[t+3]=v;indices[t+4]=v+2;indices[t+5]=v+3;
        }
        mesh=new Mesh{name="Titan / pickup plume",hideFlags=HideFlags.HideAndDontSave};
        mesh.MarkDynamic();
        plumes.Add(this);
    }

    private void Quad(Vector3 low,Vector3 high,Vector3 side,Color bottom,Color top,bool beam)
    {
        int v=used;used+=4;
        vertices[v]=low-side;vertices[v+1]=low+side;
        vertices[v+2]=high+side;vertices[v+3]=high-side;
        float u=beam?.5f:0f;
        uv[v]=new(u+.003f,0);uv[v+1]=new(u+.497f,0);
        uv[v+2]=new(u+.497f,1);uv[v+3]=new(u+.003f,1);
        colours[v]=colours[v+1]=bottom;
        colours[v+2]=colours[v+3]=top;
    }

    private void Awake()=>owner=GetComponent<Item>();
    private void OnDestroy()
    {
        plumes.Remove(this);
        if(mesh)Object.Destroy(mesh);
    }

    private void LateUpdate()
    {
        if(!drawing || !owner || owner.IsCursor || owner.IsBeingDestroyed || owner.ReferenceId<=0 ||
            owner.ParentSlot!=null || !PickupSignal.Active(owner,out float left) ||
            !(left>0f) || !Titan.Read(out var front))return;
        var camera=CameraController.CurrentCamera;
        if(!camera || !camera.isActiveAndEnabled)camera=Camera.main;
        if(!camera || camera.orthographic)return;
        Vector3 port=transform.TransformPoint(Vector3.up*.099f);
        port.y=Mathf.Max(port.y,owner.CenterPosition.y+.034f);
        var eye=camera.transform;
        float distance=Vector3.Distance(eye.position,port);
        if(!(distance<420f))return;
        int layer=(camera.cullingMask&1)!=0 ? 0 : LayerMask.NameToLayer("Terrain");
        if(layer<0)return;
        if(!signal && !PrepareSignal()){drawing=false;return;}
        if(!mesh)Allocate();
        float age=Mathf.Clamp(PickupSignal.Duration-left,0,PickupSignal.Duration);
        float fade=Mathf.SmoothStep(0,1,left/8f)*Mathf.SmoothStep(0,1,(420f-distance)/80f);
        used=0;
        var wind=front.WindAt(port.x,port.z);
        Vector3 drift=new Vector3(wind.X,0,wind.Z)*Mathf.Min(9f,.5f+wind.Speed*.73f);
        float seed=(owner.ReferenceId&255)*.113f;
        int last=Mathf.FloorToInt(age*Rate);
        Vector3 right=eye.right,up=eye.up;
        // Use emission age rather than a local simulation. A joining client
        // sees the full plume, and individual puffs stay behind a moving item.
        for(int j=0;j<Puffs;j++)
        {
            int k=last-(eye.position.y>port.y+5f ? j : Puffs-1-j);
            if(k<0)continue;
            int i=k%Puffs;
            if(stamps[i]!=k+1){births[i]=port;stamps[i]=k+1;}
            float t=(age*Rate-k)/Puffs,phase=k*2.39996f+seed;
            float curl=t*6f+phase;
            Vector3 p=births[i]+Vector3.up*(t*(8f+5f*t))+drift*(t*t);
            p+=new Vector3(Mathf.Cos(curl),.29f*Mathf.Sin(curl*2f),Mathf.Sin(curl))*
                (t*(1.12f+.27f*Mathf.Sin(phase)));
            float radius=(.085f+3.02f*t)*(.98f+.15f*Mathf.Cos(phase));
            float angle=phase+t*(1.8f+Mathf.Sin(phase)*4.8f);
            Vector3 x=right*(Mathf.Cos(angle)*radius),y=up*(Mathf.Sin(angle)*radius);
            Vector3 side=x+y,vertical=(up*Mathf.Cos(angle)-right*Mathf.Sin(angle))*radius;
            var colour=new Color(1.38f-.32f*t,.31f+.16f*t+.08f*Mathf.Sin(phase),.026f+.055f*t,
                .75f*fade*Mathf.SmoothStep(0,1,(1f-t)*3.1f));
            Quad(p-vertical,p+vertical,side,colour,colour,false);
        }

        Vector3 beamSide=Vector3.Cross(Vector3.up,eye.position-port);
        beamSide=(beamSide.sqrMagnitude>.00001f ? beamSide.normalized : right)*(.083f+distance*.006f);
        float pulse=.92f+.08f*Mathf.Sin(age*4f);
        Color line=new(1,1,1,pulse*fade),soft=new(1,1,1,.37f*fade);
        Vector3 tip=port+Vector3.up*55f,mid=port+Vector3.up*10f;
        Quad(port,mid,beamSide,soft,line,true);
        Quad(mid,tip,beamSide,line,line,true);
        Quad(tip,tip+Vector3.up*10f,beamSide,line,new Color(1,1,1,0),true);
        Vector3 ping=port+Vector3.up*(1f+Mathf.Repeat(age*12f,51f));
        Quad(ping,ping+Vector3.up*1.6f,beamSide*1.8f,new Color(1,1,1,0),line,true);
        mesh.Clear();
        mesh.SetVertices(vertices,0,used);
        mesh.SetUVs(0,uv,0,used);
        mesh.SetColors(colours,0,used);
        mesh.SetTriangles(indices,0,used/4*6,0,true);
        Graphics.DrawMesh(mesh,Matrix4x4.identity,signal,layer,camera,0,null,ShadowCastingMode.Off,false);
    }

    internal static void Release()
    {
        drawing=false;
        foreach(var view in plumes)if(view && view.mesh)Object.Destroy(view.mesh);
        plumes.Clear();
        if(shell!=null)
        {
            if(shell.Mesh)Object.Destroy(shell.Mesh);
            foreach(var m in shell.Materials)if(m)Object.Destroy(m);
        }
        if(icon){var pixels=icon.texture;Object.Destroy(icon);if(pixels)Object.Destroy(pixels);}
        if(signal)Object.Destroy(signal);
        if(atlas)Object.Destroy(atlas);
        shell=null;icon=null;signal=null;atlas=null;
    }
}
