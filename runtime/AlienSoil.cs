using System;
using Assets.Scripts;
using UnityEngine;
using UnityEngine.Rendering;

namespace KrakenMare;

internal sealed partial class AlienVisuals
{
    // Claws rake alternating fans of soil. The heavier chips return under
    // Titan gravity while the fine material diffuses low over the ground.
    // One reusable mesh per animal, no physical rubble or terrain writes.
    private const int Scoops=7,Grains=11,SoilCount=Scoops*Grains;
    private struct SoilBurst
    {
        internal double Time;
        internal Vector3 Origin,Across,Along,Normal;
        internal float Amount;
        internal int Seed;
    }
    private readonly SoilBurst[] scoops=new SoilBurst[Scoops];
    private int scoopNumber;
    private float priorDepth=-1f;
    private double dustUntil;
    private Mesh earth;
    private Material grit;
    private Vector3[] dirt;
    private Color[] tones;

    private void PrepareSoil()
    {
        var shader=RodVisuals.FindShader("Sprites/Default");
        if(!shader)return;
        const int side=48;
        Color32[] pixels=new Color32[side*side*2];
        for(int y=0;y<side;y++)
        for(int x=0;x<side;x++){
            float a=(x+.5f)*2f/side-1f,b=(y+.5f)*2f/side-1f;
            float wave=Mathf.Sin(a*12f+b*3f)*Mathf.Sin(b*9f-a*3f);
            float fall=Mathf.Clamp01(1f-a*a-b*b+wave*.09f);
            int k=side*y*2+x;
            pixels[k]=new Color(1,1,1,fall*fall);
            float rock=Mathf.Abs(a+.23f*b)+Mathf.Abs(b-.09f*a)*.76f;
            float facet=b>.33f*a ? 1f : .53f;
            pixels[k+side]=new Color(facet,facet,facet,1f-Mathf.InverseLerp(.63f,.74f,rock));
        }
        var mask=Own(new Texture2D(2*side,side,TextureFormat.RGBA32,true),"tholin dust and flakes");
        mask.wrapMode=TextureWrapMode.Clamp;
        mask.SetPixels32(pixels);
        mask.Apply(true,true);
        grit=Own(new Material(shader),"burrow spoil");
        grit.mainTexture=mask;
        if(grit.HasProperty("_Color"))grit.SetColor("_Color",Color.white);
        if(grit.HasProperty("_RendererColor"))grit.SetColor("_RendererColor",Color.white);
        if(grit.HasProperty("_Flip"))grit.SetVector("_Flip",Vector4.one);
        dirt=new Vector3[4*SoilCount];
        tones=new Color[dirt.Length];
        var uv=new Vector2[dirt.Length];
        var indices=new int[6*SoilCount];
        for(int j=0;j<SoilCount;j++){
            int v=j*4,b=j*6;
            float u=j%Grains<4 ? 0f : .5f;
            uv[v]=new Vector2(u,0);uv[v+1]=new Vector2(u+.5f,0);
            uv[v+2]=new Vector2(u+.5f,1);uv[v+3]=new Vector2(u,1);
            indices[b]=v;indices[b+1]=v+1;indices[b+2]=v+2;
            indices[b+3]=v;indices[b+4]=v+2;indices[b+5]=v+3;
        }
        earth=Own(new Mesh(),"burrow spray");
        earth.MarkDynamic();earth.vertices=dirt;earth.uv=uv;earth.triangles=indices;
    }

    private void Rake(Vector3 feet,Vector3 facing,float depth,double now,bool emerging,int stroke)
    {
        int pass=scoopNumber++;
        Vector3 side=Vector3.Cross(Vector3.up,facing)*(((stroke&1)==0)^emerging ? 1f : -1f);
        Vector3 spot=feet+(facing*(.48f-.65f*depth)+side*(kind==2 ? .42f : .3f))*size;
        Vector3 normal=Vector3.up;
        int terrain=LayerMask.NameToLayer("Terrain");
        if(terrain>=0 && Physics.Raycast(spot+Vector3.up*(.8f*size),Vector3.down,out var hit,1.6f*size,
            1<<terrain,QueryTriggerInteraction.Ignore)){
            spot=hit.point;
            normal=hit.normal;
        }
        scoops[pass%Scoops]=new SoilBurst{
            Time=now,Origin=spot+.04f*normal,Across=side,Normal=normal,
            Along=facing*(emerging ? .52f : -.74f),Seed=pass*Grains,
            Amount=(kind==2 ? 1.16f : .87f)*(.55f+.45f*Mathf.Sin(Mathf.PI*depth))
        };
        dustUntil=now+1.9;
    }

    internal void Soil(Vector3 feet,Vector3 facing,float depth,float death,double now,float distanceSquared)
    {
        if(kind==AlienRules.Flyer || disposed || Application.isBatchMode)return;
        float old=priorDepth;priorDepth=depth;
        if(distanceSquared>95f*95f)return;
        if(old>=0f && old!=depth && death<=0f){
            bool emerging=depth<old;
            // Use the claws' phase, including their brief acceleration as
            // the animal breaks the crust. Crossing a stroke emits once.
            int first=Mathf.FloorToInt(Scoop(Mathf.Min(old,depth))/Mathf.PI+.5f);
            int end=Mathf.FloorToInt(Scoop(Mathf.Max(old,depth))/Mathf.PI+.5f);
            for(int i=first;i<end;i++)Rake(feet,facing,depth,now,emerging,i);
        }
        if(now>=dustUntil)return;
        var camera=CameraController.CurrentCamera;
        if(!camera || !camera.isActiveAndEnabled)return;
        int layer=(camera.cullingMask&1)!=0 ? 0 : LayerMask.NameToLayer("Terrain");
        if(layer<0)return;
        if(!earth)PrepareSoil();
        if(!earth)return;
        Array.Clear(dirt,0,dirt.Length);
        var right=camera.transform.right;
        var up=camera.transform.up;
        float light=RenderSettings.sun ? Mathf.Clamp01(.24f-RenderSettings.sun.transform.forward.y) : .58f;
        Color soil=Color.Lerp(new Color(.118f,.085f,.077f),new Color(.61f,.358f,.198f),light);
        int index=0;
        foreach(var toss in scoops){
            float t=(float)(now-toss.Time);
            if(toss.Amount<=0f || t<0 || t>1.9f){index+=Grains*4;continue;}
            for(int j=0;j<Grains;j++,index+=4){
                int id=toss.Seed+j;
                float a=Mathf.Repeat(id*.61803f,.999f),b=Mathf.Repeat(id*.34314f+.12f,1f);
                bool fine=j<4;
                float lift=(.53f+.57f*b)*toss.Amount;
                float phase=fine ? t/(.86f+.9f*b) : t*.6771465f/lift;
                if(phase>=1f)continue;
                Vector3 outflow=toss.Across*(.38f+.74f*b)+toss.Along*(a*2.6f-.62f);
                Vector3 p=toss.Origin-feet+Vector3.ProjectOnPlane(outflow,toss.Normal)*size*
                    (fine ? .65f*t : t)+toss.Normal*(fine ? .21f*t : t*(lift-.6771465f*t));
                float radius=(fine ? .13f+.51f*phase : .044f+.041f*a)*toss.Amount*size;
                float turn=a*Tau+(fine?.38f:6.4f)*t;
                float s=Mathf.Sin(turn),c=Mathf.Cos(turn);
                Vector3 x=(right*c+up*s)*radius,y=(up*c-right*s)*radius*(fine ? .81f : .69f);
                dirt[index]=p-x-y;dirt[index+1]=p+x-y;dirt[index+2]=p+x+y;dirt[index+3]=p-x+y;
                Color tint=soil*(fine ? 1.15f : .56f+.55f*b);
                tint.a=(fine?.47f:1f)*(1f-Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(fine?.22f:.80f,1f,phase)));
                tones[index]=tones[index+1]=tones[index+2]=tones[index+3]=tint;
            }
        }
        earth.SetVertices(dirt);earth.SetColors(tones);
        Graphics.DrawMesh(earth,Matrix4x4.Translate(feet),grit,layer,camera,0,null,ShadowCastingMode.Off,false);
    }
}
