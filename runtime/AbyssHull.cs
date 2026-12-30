using System;
using Assets.Scripts;
using Assets.Scripts.Objects.Items;
using UnityEngine;
using UnityEngine.Rendering;
using Object=UnityEngine.Object;

namespace KrakenMare;

internal static partial class AbyssView
{
    private enum Coat {Rubber,Enamel,Ceramic,Brass,Port}
    private static RodVisuals.Model hull;

    internal static void Fit(Jetpack pack)
    {
        if(GameManager.IsBatchMode || Application.isBatchMode || SystemInfo.graphicsDeviceType==GraphicsDeviceType.Null)return;
        try{
            var mesh=pack.GetComponent<MeshFilter>();
            var body=pack.GetComponent<MeshRenderer>();
            if(!mesh || !body)return;
            if(hull==null){
                var shader=RodVisuals.FindShader("Standard")??RodVisuals.FindShader("Legacy Shaders/Diffuse");
                if(!shader)return;
                hull=Build(shader);
            }
            pack.CustomColor??=GameManager.GetColorSwatch(pack.PaintableMaterial)??GameManager.GetColorSwatch("ColorWhite");
            if(pack.CustomColor!=null)pack.PaintableMaterial=null;
            mesh.sharedMesh=hull.Mesh;
            body.sharedMaterials=hull.Materials;
        }catch(Exception e){Debug.LogWarning("Manta housing unavailable. "+e.Message);}
    }

    private static RodVisuals.Model Build(Shader shader)
    {
        var palette=new[]{
            RodVisuals.Material(shader,"Manta seals",new Color(.055f,.099f,.139f),.37f,.34f),
            RodVisuals.Material(shader,"Manta resin",new Color(1f,.46f,.047f),.21f,.62f),
            RodVisuals.Material(shader,"Manta ceramic",new Color(.85f,.876f,.88f),.3f,.43f),
            RodVisuals.Material(shader,"Manta hub",new Color(.63f,.35f,.11f),.64f,.48f),
            RodVisuals.Material(shader,"Manta sonar",new Color(.047f,.94f,.94f),.3f,.7f)
        };
        var glow=palette[(int)Coat.Port];
        if(glow.HasProperty("_EmissionColor")){
            glow.EnableKeyword("_EMISSION");
            glow.SetColor("_EmissionColor",new Color(.04f,.84f,.85f));
        }
        var b=new RodVisuals.ModelBuilder<Coat>(palette);
        // Backpack coordinates use +Z aft. A rigid spine rests on the
        // shoulder harness. Lateral outriggers carry shrouded axial fans.
        b.Box(new(0,.015f,.124f),new(.35f,.46f,.135f),Coat.Rubber);
        b.Tube(new(0,-.274f,.231f),new(0,.294f,.231f),.153f,.174f,20,Coat.Enamel);
        b.Tube(new(0,.294f,.231f),new(0,.348f,.231f),.174f,.087f,20,Coat.Ceramic);
        b.Tube(new(0,-.316f,.231f),new(0,-.274f,.231f),.064f,.153f,20,Coat.Ceramic);
        foreach(int s in new[]{-1,1}){
            var hub=new Vector3(s*.365f,.01f,.19f);
            b.Box(new(s*.18f,.04f,.21f),new(.214f,.133f,.084f),Coat.Ceramic);
            b.Tube(new(s*.142f,-.236f,.267f),new(s*.142f,.239f,.267f),.057f,.057f,14,Coat.Ceramic);
            foreach(int end in new[]{-1,1}){
                float y=.17f*end;
                b.Tube(new(s*.142f,y,.267f),new(s*.142f,y+.036f,.267f),.061f,.061f,14,Coat.Rubber);
                b.Beam(new(s*.11f,end*.259f,.24f),hub+new Vector3(0,end*.146f,0),.021f,Coat.Rubber);
            }
            void Ring(float z,float length,float outside,float inside,Coat coat)=>
                b.Ring(hub+Vector3.forward*z,hub+Vector3.forward*(z+length),outside,inside,28,coat);
            Ring(-.158f,.325f,.164f,.142f,Coat.Enamel);
            Ring(-.167f,.034f,.169f,.141f,Coat.Rubber);
            Ring(.144f,.034f,.169f,.141f,Coat.Rubber);
            Ring(.178f,.006f,.157f,.151f,Coat.Port);
            b.Tube(hub+Vector3.back*.1f,hub+Vector3.forward*.15f,.043f,.029f,16,Coat.Brass);
            for(int i=0;i<7;i++){
                var q=Quaternion.Euler(0,0,i*360f/7);
                b.Box(hub+q*new Vector3(.087f,0,.052f),new(.113f,.061f,.012f),Coat.Rubber,
                    q*Quaternion.Euler(s*27,0,0));
            }
        }
        b.Tube(new(0,.094f,.336f),new(0,.094f,.418f),.117f,.095f,24,Coat.Rubber);
        b.Ring(new(0,.094f,.417f),new(0,.094f,.43f),.09f,.073f,24,Coat.Brass);
        b.Tube(new(0,.094f,.418f),new(0,.094f,.444f),.071f,.03f,24,Coat.Port);
        for(int i=0;i<5;i++)b.Box(new(0,-.08f-i*.024f,.389f),new(.105f,.012f,.02f),Coat.Rubber);
        return b.Build("Manta One / diver delivery vehicle");
    }

    internal static void Dispose()
    {
        if(hull!=null){
            if(hull.Mesh)Object.Destroy(hull.Mesh);
            foreach(var m in hull.Materials)if(m)Object.Destroy(m);
            hull=null;
        }
        AbyssShoal.Dispose();
    }
}
