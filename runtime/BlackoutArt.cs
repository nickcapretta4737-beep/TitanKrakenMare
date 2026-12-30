using System;
using UnityEngine;
using static KrakenMare.RodVisuals;
using Stage=KrakenMare.SentryKitMesh.Stage;
using B=KrakenMare.RodVisuals.ModelBuilder<KrakenMare.BlackoutArt.Paint>;
using static KrakenMare.BlackoutArt.Paint;

namespace KrakenMare;

// At most one mesh per construction stage plus the two moving door panels.
// These immutable assets are shared by construction ghosts, placed instances
// and replays. All motion acts on instances, never on a prefab or material.
internal static partial class BlackoutArt
{
    internal enum Paint { Basalt,Metal,Bone,Heat,Blue,Signal,Husk,Pearl }
    internal static Shader Fallback;
    private static Material[] palette;
    private static B NewModel()
    {
        if(palette!=null && palette[0])return new B(palette);
        Shader shader=FindShader("Standard") ?? Fallback ?? FindShader("Legacy Shaders/Diffuse") ?? FindShader("Unlit/Color");
        if(!shader)throw new InvalidOperationException("No compatible Blackout shader.");
        Material Coat(string id,byte r,byte g,byte b,float metal=.32f,float sheen=.36f,float light=0){
            var mat=Material(shader,"Blackout / "+id,new Color32(r,g,b,255),metal,sheen);
            if(light>0 && mat.HasProperty("_EmissionColor")){
                mat.EnableKeyword("_EMISSION");mat.SetColor("_EmissionColor",mat.color*light);
            }
            return mat;
        }
        palette=new[]{
            Coat("Basalt",30,37,40),Coat("Galvanized",105,129,140,.62f),Coat("Chalk",227,222,193),
            Coat("Rescue orange",227,85,21),Coat("Instruments",35,208,250,.25f,.4f,1.25f),
            Coat("Beacon",255,117,23,.12f,.2f,1.6f),Coat("Vesicles",60,42,60,.18f,.63f),
            Coat("Marrow",147,255,61,.03f,.42f,1.15f)
        };
        return new B(palette);
    }
    internal const string Left="Bay port",Right="Bay starboard";
    internal static GameObject Device(Transform parent,bool silo,Stage stage)
    {
        var b=NewModel();
        b.Box(new(0,-.91f,0),new(silo?1.9f:1.24f,.18f,silo?1.22f:1.05f),Basalt);
        if(stage==Stage.Wreck){
            for(int i=-2;i<=2;i++){
                b.Box(new(i*.21f,-.74f,0),new(.165f,.16f,.83f),i%2==0?Metal:Heat,Quaternion.Euler(i*9,i*11,-14));
                b.Beam(new(i*.21f,-.76f,0),new(i*.27f,-.38f,-i*.19f),.034f,Basalt);
            }
        }else{
            if(silo)Housing(b,stage);else Pickup(b,stage);
            if(stage!=Stage.Frame){
                b.Box(new(0,-.81f,.59f),new(.35f,.27f,.16f),Metal);
                b.Box(new(0,-.775f,.67f),new(.26f,.143f,.05f),Basalt);
            }
            if(stage==Stage.Ready){
                b.Box(SentryKit.Switch,new(.194f,.087f,.037f),Blue);
                var plug=SentryKit.CableContact(.5f);
                b.Tube(plug+Vector3.back*.11f,plug,.045f,.04f,12,Heat);
            }
        }
        string name=(silo?"Blackout / ":"Seismic / ")+stage;
        var go=AddRenderer(parent,name,b.Build(name),true);
        if(silo && stage==Stage.Ready)for(int s=-1;s<=1;s+=2){
            var cap=NewModel();
            cap.Box(new(.365f*s,4.792f,-.08f),new(.724f,.117f,1.475f),Metal);
            cap.Box(new(.359f*s,4.865f,-.08f),new(.593f,.036f,1.34f),Basalt);
            cap.Box(new(.055f*s,4.89f,-.08f),new(.09f,.046f,1.424f),Heat);
            for(int i=-3;i<=3;i++){
                cap.Box(new(.245f*s,4.893f,i*.18f-.08f),new(.164f,.027f,.086f),Bone,Quaternion.Euler(0,s*21,0));
                cap.Box(new(.499f*s,4.883f,i*.18f-.08f),new(.096f,.034f,.122f),Metal);
            }
            // Each actuator rod slides into the stationary barrels at the edge.
            for(int side=-1;side<=1;side+=2)
                cap.Tube(new(.27f*s,4.76f,.76f*side-.08f),new(.87f*s,4.76f,.76f*side-.08f),.031f,.031f,12,Bone);
            AddRenderer(go.transform,s<0?Left:Right,cap.Build("Door"),true);
        }
        return go;
    }
    private static void Housing(B b,Stage stage)
    {
        Vector3 Axis(float y)=>new(0,y,-.08f);
        b.Tube(Axis(-.83f),Axis(-.53f),.82f,.69f,16,Metal);
        for(int i=0;i<4;i++){
            float x=(i%2==0?1:-1)*.617f,z=(i<2?1:-1)*.617f;
            b.Box(new(x,1.97f,z-.08f),new(.112f,5.46f,.112f),Metal);
            b.Box(new(x,-.57f,z-.08f),new(.226f,.51f,.226f),Basalt);
            b.Box(new(x,4.34f,z-.08f),new(.19f,.58f,.19f),Heat);
            for(int j=0;j<4;j++){
                var a=new Vector3(x,j*1.11f-.33f,z-.08f);
                var c=new Vector3(-x,j*1.11f+.78f,z-.08f);
                if(i%2==0)b.Beam(a,c,.036f,Metal);
                else b.Beam(a,new(x,c.y,-z-.08f),.036f,Metal);
            }
        }
        for(int s=-1;s<=1;s+=2){
            b.Box(new(.82f*s,4.57f,-.08f),new(.26f,.22f,1.65f),Basalt);
            b.Box(new(.83f*s,4.694f,-.08f),new(.23f,.032f,1.6f),Heat);
        }
        if(stage==Stage.Frame)return;
        b.Ring(Axis(-.52f),Axis(4.54f),.597f,.51f,32,Basalt);
        for(int i=0;i<5;i++){
            float lo=-.48f+i;
            b.Ring(Axis(lo),Axis(lo+.862f),.62f,.59f,24,i is 1 or 3?Bone:Metal);
            b.Ring(Axis(lo+.865f),Axis(lo+.932f),.65f,.59f,24,i==4?Heat:Basalt);
        }
        b.Ring(Axis(4.465f),Axis(4.717f),.747f,.50f,24,Basalt);
        b.Ring(Axis(4.53f),Axis(4.615f),.759f,.745f,24,Heat);
        for(int s=-1;s<=1;s+=2){
            b.Tube(new(.73f*s,-.73f,.25f),new(.73f*s,3.59f,.25f),.064f,.064f,12,Heat);
            b.Box(new(.79f*s,2.1f,-.16f),new(.202f,3.43f,.44f),Basalt);
            for(int j=0;j<14;j++)b.Box(new(.90f*s,.608f+j*.225f,-.16f),new(.071f,.106f,.405f),Metal,Quaternion.Euler(0,0,s*15));
            for(int side=-1;side<=1;side+=2){
                b.Tube(new(.686f*s,4.76f,.76f*side-.08f),new(.945f*s,4.76f,.76f*side-.08f),.071f,.071f,12,Metal);
                if(stage==Stage.Ready)b.Box(new(.806f*s,4.515f,.827f*side-.08f),new(.16f,.092f,.024f),Signal);
            }
        }
        if(stage!=Stage.Ready)return;
        b.Box(new(0,.119f,.624f),new(.665f,.61f,.137f),Basalt);
        b.Box(new(0,.193f,.704f),new(.52f,.23f,.026f),Metal);
        for(int i=-2;i<=2;i++){
            b.Box(new(i*.093f,.189f,.723f),new(.044f,.136f,.017f),i==2?Heat:Blue);
            b.Box(new(i*.098f,-.028f,.704f),new(.081f,.035f,.028f),Bone);
        }
    }
    private static void Pickup(B b,Stage stage)
    {
        b.Tube(new(0,-.83f,-.08f),new(0,-.63f,-.08f),.42f,.35f,16,Metal);
        for(int i=0;i<3;i++){
            var p=Quaternion.Euler(0,i*120f,0)*Vector3.forward;
            b.Beam(p*.478f+new Vector3(0,-.813f,-.08f),p*.17f+new Vector3(0,-.1f,-.08f),.048f,Heat);
        }
        if(stage==Stage.Frame)return;
        b.Tube(new(0,-.645f,-.08f),new(0,.094f,-.08f),.225f,.195f,20,Basalt);
        for(int i=0;i<5;i++){
            Vector3 a=new(0,-.57f+.121f*i,-.08f);
            b.Tube(a,a+Vector3.up*.081f,.239f,.24f,20,i==2?Heat:Bone);
        }
        b.Tube(new(0,.094f,-.08f),new(0,.177f,-.08f),.297f,.26f,20,Metal);
        if(stage==Stage.Ready){
            b.Ring(new(0,.175f,-.08f),new(0,.189f,-.08f),.211f,.163f,22,Blue);
            b.Tube(new(0,.161f,-.08f),new(0,.221f,-.08f),.108f,.082f,16,Basalt);
        }
    }

    internal static void Case(Transform parent,bool silo)
    {
        var b=NewModel();
        b.Box(Vector3.zero,new(.31f,.166f,.215f),Basalt);
        b.Box(new(0,.055f,0),new(.318f,.045f,.226f),silo?Heat:Blue);
        for(int s=-1;s<=1;s+=2)b.Box(new(.113f*s,0,0),new(.028f,.181f,.237f),Metal);
        b.Box(new(0,.091f,0),new(.145f,.027f,.036f),Bone);
        AddRenderer(parent,"Operation Blackout",b.Build("Kit case"),false);
    }
    private static void PearlShape(B b,Vector3 p,float r,Paint colour)
    {
        for(int i=-3;i<3;i++){
            float t=i*Mathf.PI/6,u=(i+1)*Mathf.PI/6;
            b.Tube(p+Vector3.up*(r*Mathf.Sin(t)),p+Vector3.up*(r*Mathf.Sin(u)),
                Mathf.Max(.001f,Mathf.Cos(t))*r,Mathf.Max(.001f,Mathf.Cos(u))*r,14,colour);
        }
    }
    internal static void Artifact(Transform parent)
    {
        var b=NewModel();
        PearlShape(b,Vector3.zero,.075f,Pearl);
        for(int i=0;i<8;i++){
            var p=Quaternion.Euler(0,45*i,0)*Vector3.forward;
            b.Tube(Vector3.down*.1f,p*.076f,.039f,.018f,8,Husk);
            b.Tube(p*.076f,p*.018f+Vector3.up*.084f,.018f,.002f,8,Husk);
        }
        AddRenderer(parent,"Hive heart",b.Build("Hive heart"),true);
    }
    internal static Sprite Icon(string id,bool kit)
    {
        const int size=64;
        var px=new Color32[size*size];
        void Bar(int x,int y,int w,int h,Color32 c)=>FillIconFace(px,size,c,new(x,y),new(x+w,y),new(x+w,y+h),new(x,y+h));
        var d=new Color32(28,39,47,255);var shell=new Color32(214,219,202,255);
        var tint=id==Blackout.Silo?new Color32(247,108,37,255):new Color32(56,215,239,255);
        if(kit){Bar(3,8,58,46,d);Bar(3,40,58,8,tint);Bar(7,7,5,49,shell);Bar(52,7,5,49,shell);}
        if(id==Blackout.Heart){
            FillIconFace(px,size,new(82,48,71,255),new(6,39),new(30,8),new(57,36),new(43,57),new(14,49));
            FillIconFace(px,size,new(166,252,75,255),new(16,37),new(31,16),new(45,37),new(37,48),new(25,44));
        }else{
            int h=id==Blackout.Silo?36:23;
            Bar(14,11,36,6,shell);Bar(20,17,24,h,d);Bar(23,17,18,h,shell);
            for(int i=20;i<17+h;i+=8)Bar(22,i,20,3,d);
            Bar(16,h+15,32,5,tint);
            Bar(20,17,5,h,tint);
        }
        return CreateIcon(px,size,id);
    }
}


