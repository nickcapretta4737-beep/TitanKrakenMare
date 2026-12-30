using UnityEngine;
using static KrakenMare.RodVisuals;
using Stage = KrakenMare.SentryKitMesh.Stage;

namespace KrakenMare;

internal static partial class SentryKitVisuals
{
    // Both field devices use the Arc Sentry's shared material palette.
    // Fixed collision/interaction plates remain separate from the yaw drive.
    internal static GameObject FieldModel(Transform root, Stage stage, bool strip)
    {
        var model = new ModelBuilder<Finish>(Palette());
        if (strip) Grid(model, stage);
        else Pedestal(model, stage);
        string name = (strip ? "Shock strip " : "Field guard ") + stage;
        var stand = AddRenderer(root, name, model.Build(name), true);
        if (!strip && stage == Stage.Ready)
        {
            var body = new ModelBuilder<Finish>(Palette());
            Receiver(body);
            var head = AddRenderer(stand.transform, SentryKit.Head, body.Build("Guard bearing"), true);
            var tube = new ModelBuilder<Finish>(Palette());
            Rifle(tube);
            AddRenderer(head.transform, SentryKit.Barrels, tube.Build("Guard barrel"), true);
        }
        return stand;
    }

    internal static Mesh GuardPreview()
    {
        var model = new ModelBuilder<Finish>(Palette());
        Pedestal(model, Stage.Ready);
        Receiver(model);
        Rifle(model);
        return model.Build("Guard preview").Mesh;
    }

    private static void Grid(ModelBuilder<Finish> b, Stage stage)
    {
        bool wired = stage == Stage.Ready;
        b.Box(new(0,-.977f,0),new(1.99f,.046f,.94f),Finish.Carbon);
        if (stage == Stage.Wreck)
        {
            for (int i=-3;i<=3;i++)
                b.Box(new(i*.25f,-.937f,.02f*i),new(.10f,.053f,.65f),
                    i%2==0 ? Finish.Steel : Finish.Carbon,Quaternion.Euler(i,3*i,0));
            return;
        }
        foreach (int side in new[]{-1,1})
        {
            b.Box(new(side*.925f,-.933f,0),new(.135f,.044f,.92f),Finish.Steel);
            b.Box(new(0,-.938f,side*.41f),new(1.71f,.04f,.077f),Finish.Copper);
            for(int i=-2;i<=2;i++)
                b.Box(new(side*.925f,-.907f,.166f*i),new(.112f,.012f,.078f),
                    Finish.Carbon,Quaternion.Euler(0,-25,0));
        }
        if(stage==Stage.Frame)return;
        b.Box(new(0,-.953f,.55f),new(.86f,.095f,.16f),Finish.Steel);
        for(int i=-6;i<=6;i++)
        {
            float x=.13f*i;
            b.Box(new(x,-.935f,0),new(.087f,.048f,.72f),i%2==0?Finish.Steel:Finish.Copper);
            if(wired)
                b.Box(new(x,-.909f,0),new(.024f,.009f,.55f),i%2==0?Finish.Lens:Finish.Carbon);
        }
        if(!wired)return;
        b.Box(SentryKit.StripSwitch,new(.19f,.049f,.125f),Finish.Cyan);
        var plug=SentryKit.CableContact(.5f);
        b.Tube(plug+Vector3.back*.14f,plug,.049f,.044f,12,Finish.Copper);
    }

    private static void Pedestal(ModelBuilder<Finish> b, Stage stage)
    {
        b.Box(new(0,-.916f,0),new(1.33f,.168f,1.04f),Finish.Carbon);
        if(stage==Stage.Wreck)
        {
            b.Box(new(.035f,-.737f,0),new(.81f,.147f,.42f),Finish.Steel,Quaternion.Euler(4,20,-6));
            b.Beam(new(0,-.72f,.13f),new(.66f,-.84f,.4f),.055f,Finish.Carbon);
            return;
        }
        for(int z=-1;z<=1;z+=2)
        {
            b.Box(new(0,-.816f,.44f*z),new(1.32f,.038f,.11f),Finish.Copper);
            for(int x=-1;x<=1;x+=2)
            {
                var anchor=new Vector3(.545f*x,-.81f,.44f*z);
                b.Tube(anchor,anchor+Vector3.up*.045f,.054f,.054f,6,Finish.Steel);
                b.Beam(anchor,new(.23f*x,-.59f,.205f*z),.044f,Finish.Steel);
            }
        }
        b.Tube(new(0,-.84f,0),new(0,-.59f,0),.425f,.34f,12,Finish.Steel);
        if(stage==Stage.Frame)return;
        b.Box(new(0,-.845f,.59f),new(.34f,.31f,.18f),Finish.Carbon);
        b.Box(new(0,-.54f,0),new(.731f,.193f,.647f),Finish.Carbon);
        b.Tube(new(0,-.448f,0),new(0,-.412f,0),.305f,.305f,24,Finish.Copper);
        for (int i=0;i<4;i++)
        {
            float x=-.24f+.16f*i;
            b.Box(new(x,-.525f,.345f),new(.146f,.183f,.048f),Finish.Steel);
            b.Box(new(x,-.505f,.372f),new(.121f,.132f,.013f),Finish.Carbon);
            b.Box(new(x,-.592f,.373f),new(.109f,.014f,.013f),Finish.Copper);
        }
        if(stage!=Stage.Ready)
        {
            b.Box(new(0,-.275f,0),new(.51f,.29f,.48f),Finish.Steel);
            return;
        }
        b.Box(SentryKit.Switch,new(.20f,.10f,.06f),Finish.Cyan);
        var plug=SentryKit.CableContact(.5f);
        b.Tube(plug+Vector3.back*.10f,plug,.035f,.035f,12,Finish.Copper);
        // The bronze chevron marks the centreline of the firing sector.
        for(int side=-1;side<=1;side+=2)
            b.Beam(new(.47f,-.811f,.165f*side),new(.63f,-.811f,0),.024f,Finish.Copper);
    }

    private static void Receiver(ModelBuilder<Finish> b)
    {
        Trunnion(b);
        b.Box(new(-.065f,-.26f,0),new(.666f,.301f,.528f),Finish.Steel);
        b.Box(new(-.114f,-.092f,0),new(.59f,.073f,.50f),Finish.Ceramic);
        for(int i=-1;i<=1;i+=2)
        {
            b.Box(new(-.081f,-.223f,i*.271f),new(.565f,.184f,.04f),Finish.Copper);
            for(int slot=0;slot<5;slot++)
                b.Box(new(-.296f+slot*.046f,-.215f,i*.296f),new(.021f,.132f,.012f),
                    Finish.Carbon,Quaternion.Euler(0,0,-13));
        }
        b.Tube(new(.191f,-.142f,-.107f),new(.324f,-.142f,-.107f),.073f,.061f,12,Finish.Carbon);
        b.Tube(new(.321f,-.142f,-.107f),new(.33f,-.142f,-.107f),.047f,.045f,12,Finish.Lens);
    }

    private static void Rifle(ModelBuilder<Finish> b)
    {
        Vector3 Axis(float x)=>new(x,SentryKit.Muzzle.y,SentryKit.Muzzle.z);
        b.Tube(Axis(.38f),Axis(.86f),.081f,.047f,16,Finish.Carbon);
        for(int i=0;i<5;i++)
            b.Ring(Axis(.46f+.058f*i),Axis(.489f+.058f*i),.092f,.063f,16,Finish.Steel);
        b.Ring(Axis(.809f),Axis(.934f),.081f,.034f,16,Finish.Copper);
        b.Ring(Axis(.934f),SentryKit.Muzzle,.077f,.034f,16,Finish.Carbon);
    }

    internal static void FieldKit(Transform parent,bool strip)
    {
        var b=new ModelBuilder<Finish>(Palette());
        b.Box(Vector3.zero,new(.358f,.14f,.222f),Finish.Carbon);
        b.Box(new(0,.051f,0),new(.362f,.044f,.226f),strip?Finish.Body:Finish.Copper);
        for(int i=-1;i<=1;i+=2)
            b.Box(new(.14f*i,0,0),new(.027f,.154f,.232f),Finish.Steel);
        if(strip)
            for(int i=-2;i<=2;i++)b.Box(new(.038f*i,.076f,0),new(.015f,.005f,.13f),Finish.Lens);
        else
            b.Ring(new(0,.072f,0),new(0,.08f,0),.076f,.059f,16,Finish.Ceramic);
        AddRenderer(parent,"Field case",b.Build("Field case"),false);
    }

    internal static Sprite FieldIcon(bool strip,bool kit)
    {
        const int size=64;
        var pixels=new Color32[size*size];
        void Box(int x,int y,int w,int h,Color32 c)=>
            FillIconFace(pixels,size,c,new(x,y),new(x+w,y),new(x+w,y+h),new(x,y+h));
        var dark=new Color32(25,36,44,255);
        var steel=new Color32(158,184,194,255);
        var orange=new Color32(232,130,49,255);
        var cyan=new Color32(74,241,246,255);
        if(kit){
            Box(3,10,58,43,dark);
            Box(3,41,58,10,strip?cyan:orange);
            Box(9,9,5,45,steel);
            Box(50,9,5,45,steel);
        }
        if(strip){
            Box(16,20,32,18,steel);
            for(int i=0;i<6;i++)Box(18+i*5,21,3,16,i%2==0?cyan:dark);
            Box(16,19,32,3,orange);
        }else{
            Box(16,17,31,5,steel);
            Box(22,22,16,7,steel);
            Box(17,28,19,10,orange);
            Box(36,30,12,5,steel);
            Box(29,34,5,3,cyan);
        }
        return CreateIcon(pixels,size,strip?"Shock strip":"Guard turret");
    }
}
