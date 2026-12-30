using System;
using Assets.Scripts;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Pipes;
using UnityEngine;
using UnityEngine.Rendering;
using Object=UnityEngine.Object;
using B=KrakenMare.RodVisuals.ModelBuilder<KrakenMare.BlackoutArt.Paint>;
using static KrakenMare.RodVisuals;
using static KrakenMare.BlackoutArt.Paint;
using static KrakenMare.BlackoutState;

namespace KrakenMare;

// Only the simulation changes nest state. Client effects follow the same
// launch epoch after reconnect and can never damage terrain or players.
internal static partial class Blackout
{
    private static GameObject root,liveNest,ruin,missile,flame;
    private static Transform left,right;
    private static Light beacon;
    private static ParticleSystem exhaust;
    private static double bindAt,visualStart;
    private static long linked;
    private static int sector=-1;
    private static float door;
    private static string hud;
    private static double hudAt;

    internal static void Reset()
    {
        Signal=null;
        busy=false;lastTick=-1;
        hud=null;hudAt=0;
        ClearView();
    }
    private static void ClearView()
    {
        Slide(0);
        if(root)Object.Destroy(root);
        root=liveNest=ruin=missile=flame=null;
        beacon=null;exhaust=null;
        linked=0;left=right=null;
        bindAt=0;sector=-1;visualStart=-1;
    }
    private static void Slide(float slide)
    {
        if(door==slide)return;
        door=slide;
        if(left)left.localPosition=Vector3.left*slide;
        if(right)right.localPosition=Vector3.right*slide;
    }

    private static void Bind(BlackoutState b,double now)
    {
        if(linked==b.Tower && left && right)return;
        if(now<bindAt && bindAt-now<1)return;
        bindAt=now+.5;
        Slide(0);
        if(!Thing.TryFind<Device>(b.Tower,out var d) || !Built(d,Silo) || d.BuildStates.Count<3)return;
        linked=b.Tower;
        var display=d.BuildStates[2].Visualizer.transform;
        left=display.Find(BlackoutArt.Left);
        right=display.Find(BlackoutArt.Right);
    }

    internal static Vector3 Path(Vector3 start,Vector3 finish,float age)
    {
        // A short vertical rise followed by a broad, readable curve above
        // the terrain. The launch camera stays entirely in the player's hands.
        float u=Mathf.Clamp01((age-3f)/(FlightTime-3));
        float f=u*u*(3-2*u);
        return Vector3.Lerp(start,finish,f)+Vector3.up*(Mathf.Sin(u*Mathf.PI)*165f);
    }
    private static void LightAt(Vector3 p,Color tint,float strength,float range)
    {
        beacon.transform.position=p;
        beacon.color=tint;
        beacon.range=range;
        beacon.intensity=strength*(Titan.ReduceFlashes?.38f:1);
        beacon.enabled=strength>0;
    }
    internal static void Render(MissionState state,double now)
    {
        var b=state.Blackout;
        if(b.Stage<Hive){if(root)ClearView();return;}
        if(sector!=b.Sector || !root){
            ClearView();
            root=new GameObject("Blackout / local scene");
            sector=b.Sector;
            liveNest=BlackoutArt.Nest(root.transform,false);
            ruin=BlackoutArt.Nest(root.transform,true);
            liveNest.transform.position=ruin.transform.position=b.Nest;
            bool alive=b.Stage<Inspect;
            liveNest.SetActive(alive);
            ruin.SetActive(!alive);
        }
        if(b.Stage<Hold)return;
        bool fired=b.Launch>=0;
        float age=fired?(float)(now-b.Launch):-1;
        bool struck=b.Stage>=Inspect || age>=FlightTime;
        if(struck && liveNest.activeSelf){
            liveNest.SetActive(false);ruin.SetActive(true);
        }
        if(b.Stage==Done || age>FlightTime+7){
            if(beacon && beacon.enabled)beacon.enabled=false;
            if(missile && missile.activeSelf)missile.SetActive(false);
            return;
        }
        if(!beacon){
            var node=new GameObject("Silo hazard");
            node.transform.SetParent(root.transform,false);
            beacon=node.AddComponent<Light>();
            beacon.type=LightType.Point;
            beacon.shadows=LightShadows.None;
            beacon.enabled=false;
        }
        if(!fired){
            if(b.Seconds>0 || b.Stage==BlackoutState.Fire){
                float blink=Titan.ReduceFlashes?1f:1f+.48f*Mathf.Sin((float)(now%1)*6.283185f);
                LightAt(b.Base+Vector3.up*5.2f,new(1f,.19f,.045f),blink*2f,4.5f);
            }
            return;
        }
        if(!missile){
            missile=BlackoutArt.Missile(root.transform,out flame);
            exhaust=BlackoutArt.Cloud(root.transform);
        }
        if(age<6.5f){
            Bind(b,now);
            Slide(.534f*(Mathf.SmoothStep(0,1,(age-.38f)/1.55f)-Mathf.SmoothStep(0,1,(age-4)/2.2f)));
        }else Slide(0);
        if(struck){
            if(missile.activeSelf)missile.SetActive(false);
            float t=age-FlightTime;
            if(visualStart!=b.Launch+FlightTime){
                visualStart=b.Launch+FlightTime;
                if(t<2 && exhaust)BlackoutArt.Puff(exhaust,b.Nest,84,18);
            }
            LightAt(b.Nest+Vector3.up*3,new(1f,.52f,.14f),10*Mathf.Exp(-t*1.6f),33);
            return;
        }

        var start=b.Base+Vector3.up*1.5f;
        var p=Path(start,b.Nest,age);
        missile.transform.position=p;
        var tangent=Path(start,b.Nest,age+.02f)-Path(start,b.Nest,age-.02f);
        missile.transform.rotation=tangent.sqrMagnitude<.0001f ? Quaternion.identity :
            Quaternion.FromToRotation(Vector3.up,tangent.normalized);
        if(!missile.activeSelf)missile.SetActive(true);
        bool burning=age>=2.35f;
        if(flame.activeSelf!=burning)flame.SetActive(burning);
        if(!burning){
            LightAt(b.Base+Vector3.up*5.33f,new(1,.25f,.025f),2.8f,5);
            return;
        }
        if(visualStart!=b.Launch){
            visualStart=b.Launch;
            if(age<5 && exhaust)BlackoutArt.Puff(exhaust,b.Base+Vector3.up*4.95f,46,5);
        }
        var plume=flame.transform;
        float stretch=Titan.ReduceFlashes?1f:1f+.08f*Mathf.Sin(37*age);
        plume.localScale=new(1,stretch*2.4f,1);
        LightAt(plume.position,new(.42f,.81f,1),4*stretch,15);
    }
}

internal static partial class BlackoutArt
{
    private static Model nest,crater,round,jet;
    private static Material mist;
    internal static GameObject Nest(Transform parent,bool burned)
    {
        var model=burned?crater:nest;
        if(model==null || !model.Mesh){
            var b=NewModel();
            b.Tube(new(0,-1.65f,0),new(0,.19f,0),5.12f,4.29f,19,Basalt);
            b.Ring(new(0,.15f,0),new(0,.49f,0),3.55f,2.5f,18,burned?Basalt:Husk);
            // Curved ribs frame a light-emitting membrane. After impact the
            // same ribs lie broken around a carbonised lip.
            for(int i=0;i<17;i++){
                var outward=Quaternion.Euler(0,i*360f/17,0)*Vector3.forward;
                float h=2.3f+1.4f*Mathf.Sin(i*2.83f);
                Vector3 a=outward*3.18f+Vector3.down*.42f;
                Vector3 elbow=outward*(burned?3.7f:3.23f)+Vector3.up*(burned?.41f:h*.58f);
                Vector3 tip=outward*(burned?4.6f:2.48f)+Vector3.up*(burned?.53f:h);
                b.Tube(a,elbow,.46f,.246f,9,burned?Basalt:Husk);
                b.Tube(elbow,tip,.267f,.012f,9,burned?Basalt:Bone);
                if(!burned && i%2==0)PearlShape(b,outward*2.32f+Vector3.up*.42f,.37f,Pearl);
            }
            if(!burned){
                PearlShape(b,new(0,.55f,0),1.26f,Husk);
                for(int i=0;i<6;i++){
                    var p=Quaternion.Euler(0,i*60,0)*Vector3.forward;
                    b.Tube(p*1.89f+Vector3.up*.18f,p*.25f+Vector3.up*1.78f,.115f,.075f,8,Pearl);
                }
            }else PearlShape(b,new(0,.49f,0),.32f,Pearl);
            model=b.Build(burned?"Extinguished hive":"Echo chamber");
            if(burned)crater=model;else nest=model;
        }
        return AddRenderer(parent,burned?"Ground zero":"The hive",model,true);
    }
    internal static GameObject Missile(Transform parent,out GameObject flame)
    {
        if(round==null || !round.Mesh){
            var b=NewModel();
            b.Tube(Vector3.down*1.86f,Vector3.up*1.05f,.316f,.289f,24,Bone);
            b.Tube(Vector3.up*1.05f,Vector3.up*1.48f,.293f,.21f,24,Heat);
            b.Tube(Vector3.up*1.48f,Vector3.up*1.96f,.216f,.03f,24,Basalt);
            for(int i=0;i<3;i++){
                var p=Vector3.up*(.63f-1.16f*i);
                b.Tube(p,p+Vector3.up*.19f,.32f,.323f,24,Basalt);
            }
            for(int i=0;i<4;i++){
                var rotation=Quaternion.Euler(0,i*90f,0);
                b.Box(rotation*new Vector3(0,-1.473f,.354f),new(.059f,.648f,.159f),Heat,rotation);
                b.Box(rotation*new Vector3(0,.283f,.306f),new(.107f,.43f,.048f),Blue,rotation);
            }
            round=b.Build("Blackout");
            b=NewModel();
            b.Tube(Vector3.zero,Vector3.down*2.29f,.317f,.014f,16,Blue);
            b.Tube(Vector3.zero,Vector3.down*.95f,.34f,.188f,16,Signal);
            jet=b.Build("Ion tail");
        }
        var go=AddRenderer(parent,"Blackout flight",round,true);
        flame=AddRenderer(go.transform,"Burn",jet,false);
        flame.transform.localPosition=Vector3.down*1.86f;
        return go;
    }
    internal static ParticleSystem Cloud(Transform parent)
    {
        if(!mist){
            var shader=FindShader("Sprites/Default");
            if(!shader)return null;
            const int size=32;
            var tex=new Texture2D(size,size,TextureFormat.RGBA32,false);
            var px=new Color32[size*size];
            for(int i=0;i<px.Length;i++){
                float x=i%size/15.5f-1,y=i/size/15.5f-1;
                float a=Mathf.Clamp01(1-x*x-y*y);
                px[i]=new Color(1,1,1,a*a);
            }
            tex.SetPixels32(px);tex.Apply(false,true);
            mist=new Material(shader){name="Blackout vapour",mainTexture=tex};
        }
        var go=new GameObject("Blackout dust");
        go.transform.SetParent(parent,false);
        go.transform.rotation=Quaternion.Euler(-90,0,0);
        var ps=go.AddComponent<ParticleSystem>();
        ps.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
        var main=ps.main;
        main.playOnAwake=false;main.loop=false;main.maxParticles=90;
        main.simulationSpace=ParticleSystemSimulationSpace.World;
        main.startLifetime=new ParticleSystem.MinMaxCurve(1.8f,4f);
        main.startSpeed=new ParticleSystem.MinMaxCurve(2f,6f);
        main.startColor=new ParticleSystem.MinMaxGradient(new Color(.46f,.41f,.38f,.73f),new Color(.87f,.77f,.68f,.47f));
        var emission=ps.emission;emission.enabled=false;
        var shape=ps.shape;shape.shapeType=ParticleSystemShapeType.Cone;shape.angle=82;shape.radius=.55f;
        var growth=ps.sizeOverLifetime;growth.enabled=true;
        growth.size=new ParticleSystem.MinMaxCurve(1f,AnimationCurve.Linear(0,.19f,1,1));
        var fade=ps.colorOverLifetime;fade.enabled=true;
        var g=new Gradient();
        g.SetKeys(new[]{new GradientColorKey(Color.white,0),new GradientColorKey(Color.white,1)},
            new[]{new GradientAlphaKey(1,0),new GradientAlphaKey(0,1)});
        fade.color=new ParticleSystem.MinMaxGradient(g);
        var display=go.GetComponent<ParticleSystemRenderer>();
        display.sharedMaterial=mist;display.shadowCastingMode=ShadowCastingMode.Off;display.receiveShadows=false;
        return ps;
    }
    internal static void Puff(ParticleSystem ps,Vector3 point,int count,float size)
    {
        ps.transform.position=point;
        var main=ps.main;main.startSize=new ParticleSystem.MinMaxCurve(size*.55f,size);
        ps.Play();ps.Emit(count);
    }
}
