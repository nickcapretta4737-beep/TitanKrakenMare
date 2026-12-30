using System;
using Assets.Scripts;
using Assets.Scripts.Networking;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Weapons;
using LaunchPadBooster.Networking;
using UnityEngine;
using UnityEngine.Rendering;
using Object=UnityEngine.Object;
using Stopwatch=System.Diagnostics.Stopwatch;

namespace KrakenMare;

// One short-lived host event per trigger pull. Only the impact positions
// travel over the wire. Clients never repeat a hit test or apply damage.
public sealed class BlackwaterTrace : INetworkMessage
{
    internal const int MaxCount=9;
    internal long Sequence,Gun;
    internal double Seconds;
    internal int Seed;
    internal bool Deep;
    internal Vector3 Origin;
    internal Vector3[] Points;

    internal bool Valid()
    {
        if(Points==null || Points.Length is <1 or >MaxCount || !double.IsFinite(Seconds) ||
            !(Origin.sqrMagnitude<5e7f))return false;
        foreach(var hit in Points)if(!((hit-Origin).sqrMagnitude<4e8f))return false;
        return true;
    }
    public void Serialize(RocketBinaryWriter w)
    {
        w.WriteInt64(Sequence);
        w.WriteInt64(BitConverter.DoubleToInt64Bits(Seconds));
        w.WriteInt32(Seed);w.WriteBoolean(Deep);w.WriteInt64(Gun);
        w.WriteVector3(Origin);w.WriteByte((byte)Points.Length);
        foreach(var hit in Points)w.WriteVector3(hit);
    }
    public void Deserialize(RocketBinaryReader r)
    {
        Sequence=r.ReadInt64();
        Seconds=BitConverter.Int64BitsToDouble(r.ReadInt64());
        Seed=r.ReadInt32();Deep=r.ReadBoolean();Gun=r.ReadInt64();
        Origin=r.ReadVector3();
        int count=r.ReadByte();
        if(count is <1 or >MaxCount){Points=null;return;}
        Points=new Vector3[count];
        for(int i=0;i<count;i++)Points[i]=r.ReadVector3();
    }
    public void Process(long sender)=>AlienLink.ReceiveTrace(this,sender);
}

internal static class AlienTracers
{
    private const int Capacity=24, Quads=Capacity*BlackwaterTrace.MaxCount*5;
    private static readonly (BlackwaterTrace Shot,Vector3 Start,long Time)[] shots=
        new (BlackwaterTrace,Vector3,long)[Capacity];
    private static int cursor,used;
    private static bool active;
    private static Mesh mesh;
    private static Material material;
    private static Vector3[] vertices;
    private static Color[] colours;
    private static int[] triangles;

    internal static void Send(long gun,Vector3 origin,Vector3[] impacts,int count)
    {
        if(!GameManager.RunSimulation || NetworkManager.IsClient || impacts==null ||
            count is <1 or >BlackwaterTrace.MaxCount || impacts.Length<count)return;
        try
        {
            var shot=new BlackwaterTrace{Gun=gun,Origin=origin,Seed=WorldManager.Seed,
                Deep=WorldManager.CurrentWorldId==Titan.Deep,Seconds=Titan.SurfaceTime,Points=new Vector3[count]};
            // The next round can immediately overwrite the combat scratch array.
            Array.Copy(impacts,shot.Points,count);
            if(shot.Valid())AlienLink.SendTrace(shot);
        }
        catch(Exception ex){AlienDirector.Warn(ex);}
    }

    internal static void Emit(BlackwaterTrace shot)
    {
        // Capture once. Turning, recoil and a subsequent hand swap must not
        // drag the tail of an already fired round across the screen.
        Vector3 start=shot.Origin;
        try
        {
            if(shot.Gun>0 && Thing.TryFind<Thing>(shot.Gun,out var source) &&
                source && !source.IsBeingDestroyed)
            {
                if(source.PrefabName==SentryKit.GuardName)
                    SentryKit.Track(shot.Gun,shot.Origin,shot.Points[0]);
                else if(source is ProjectileLauncher gun && gun.RootParentHuman)
                {
                    var muzzle=gun.MuzzleFlashTransform ? gun.MuzzleFlashTransform.position : gun.MuzzleInWorld();
                    if((muzzle-shot.Origin).sqrMagnitude<4f)start=muzzle;
                }
            }
        }
        catch(Exception ex){AlienDirector.Warn(ex);}
        shots[cursor]=(shot,start,Stopwatch.GetTimestamp());
        cursor=(cursor+1)%Capacity;
        active=true;
    }

    internal static void Reset()
    {
        active=false;
        cursor=used=0;
        Array.Clear(shots,0,shots.Length);
        if(mesh)Object.Destroy(mesh);
        if(material)Object.Destroy(material);
        mesh=null;material=null;
        vertices=null;colours=null;triangles=null;
    }

    private static bool Prepare()
    {
        // Sprites/Default uses vertex colour, no depth writes and LEqual
        // depth testing so a wall between the observer and trail hides it.
        var shader=RodVisuals.FindShader("Sprites/Default");
        if(!shader)return false;
        material=new Material(shader){name="Blackwater tracers",hideFlags=HideFlags.HideAndDontSave,
            mainTexture=Texture2D.whiteTexture,renderQueue=3009};
        if(material.HasProperty("_Flip"))material.SetVector("_Flip",Vector4.one);
        vertices=new Vector3[Quads*4];
        colours=new Color[vertices.Length];
        triangles=new int[Quads*6];
        for(int i=0;i<Quads;i++)
        {
            int v=i*4,t=i*6;
            triangles[t]=v;triangles[t+1]=v+1;triangles[t+2]=v+2;
            triangles[t+3]=v;triangles[t+4]=v+2;triangles[t+5]=v+3;
        }
        mesh=new Mesh{name="Blackwater tracer paths",hideFlags=HideFlags.HideAndDontSave};
        mesh.MarkDynamic();
        return true;
    }

    private static void Strip(Vector3 tail,Vector3 tip,Vector3 narrow,Vector3 wide,Color tint,float opacity)
    {
        int i=used;
        used+=4;
        vertices[i]=tail-narrow;vertices[i+1]=tail+narrow;
        vertices[i+2]=tip+wide;vertices[i+3]=tip-wide;
        tint.a=0;
        colours[i]=colours[i+1]=tint;
        tint.a=opacity;
        colours[i+2]=colours[i+3]=tint;
    }

    private static void Streak(Transform viewer,float pixel,Vector3 origin,Vector3 start,Vector3 hit,
        float age,bool pellet,int index)
    {
        Vector3 ray=hit-start;
        float length=ray.magnitude;
        // At point blank the actual muzzle can already be beyond the
        // surface hit by the eye ray. Never animate a round backwards.
        if(!(length>.06f) || Vector3.Dot(ray,hit-origin)<=0f)return;
        Vector3 direction=ray/length;
        float travel=pellet ? Mathf.Min(.079f,.043f+length*.0012f)+index*.0011f :
            Mathf.Min(.128f,.052f+length*.00054f);
        float phase=age/travel;
        if(phase>=1.23f)return;
        float fade=1f-Mathf.SmoothStep(0f,1f,(phase-.88f)/.35f);
        float lead=Mathf.Min(length-.012f,length*phase+Mathf.Min(.16f*length,pellet?.75f:1.4f));
        float trail=Mathf.Min(lead,Mathf.Min(length*.42f,pellet?2.2f:16f)*fade);
        if(trail<.006f)return;
        Vector3 head=start+direction*lead,tail=head-direction*trail;
        Vector3 toEye=viewer.position-head;
        float distance=toEye.magnitude;
        if(distance>550f)return;
        Vector3 side=Vector3.Cross(direction,toEye);
        side=side.sqrMagnitude>.000001f ? side.normalized : viewer.right;

        // Keep the core fine at the muzzle and legible at range, including
        // through a scope. The trailing edge tapers continuously to zero.
        float scale=Mathf.Clamp(pixel*distance,.0006f,.085f);
        float radius=Mathf.Clamp(pellet?.0028f:.004f,(pellet?.48f:.77f)*scale,1.65f*scale);
        Vector3 width=side*radius;
        Color glow=pellet ? new Color(1.25f,.22f,.025f) : new Color(1.35f,.50f,.07f);
        Color core=pellet ? new Color(1.5f,.88f,.48f) : new Color(1.5f,1.34f,.89f);
        Strip(tail,head,width*.7f,width*4.9f,glow,.16f*fade);
        Strip(tail,head,width*.45f,width*2.1f,glow,.59f*fade);
        Strip(tail,head,width*.26f,width,core,fade);
        // A small feathered tip remains visible when looking down the shot.
        Vector3 across=viewer.right*(radius*1.65f),up=viewer.up*(radius*1.65f);
        Strip(head-across,head,Vector3.zero,up,core,fade);
        Strip(head+across,head,Vector3.zero,up,core,fade);
    }

    internal static void Draw()
    {
        if(!active)return;
        var camera=CameraController.CurrentCamera;
        if(!camera || !camera.isActiveAndEnabled)camera=Camera.main;
        if(!camera || camera.orthographic)return;
        int layer=(camera.cullingMask&1)!=0 ? 0 : LayerMask.NameToLayer("Terrain");
        if(layer<0)return;
        float pixel=2f*Mathf.Tan(camera.fieldOfView*.5f*Mathf.Deg2Rad)/Mathf.Max(1,camera.pixelHeight);
        long now=Stopwatch.GetTimestamp();
        used=0;
        active=false;
        for(int i=0;i<Capacity;i++)
        {
            var (shot,start,time)=shots[i];
            if(shot==null)continue;
            float age=(float)((now-time)/(double)Stopwatch.Frequency);
            if(age<0 || age>.16f){shots[i]=default;continue;}
            active=true;
            if(!mesh && !Prepare())return;
            for(int j=0;j<shot.Points.Length;j++)
                Streak(camera.transform,pixel,shot.Origin,start,shot.Points[j],age,shot.Points.Length>1,j);
        }
        if(used==0)return;
        mesh.Clear();
        mesh.SetVertices(vertices,0,used);
        mesh.SetColors(colours,0,used);
        mesh.SetTriangles(triangles,0,used/4*6,0,true);
        Graphics.DrawMesh(mesh,Matrix4x4.identity,material,layer,camera,0,null,ShadowCastingMode.Off,false);
    }
}
