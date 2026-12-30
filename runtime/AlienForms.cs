using UnityEngine;

namespace KrakenMare;

internal sealed partial class AlienVisuals
{
    private static void CallSac(Shape s)
    {
        s.Bone=Throat;
        s.Cut(new(0,-.19f,-.045f),new(0,.16f,.02f),.145f,.135f,Finish.Eye,.43f,.65f);
        for(int side=-1;side<=1;side+=2)
            s.Cut(new(.055f*side,-.16f,-.05f),new(.13f*side,.10f,.06f),.028f,.035f,Finish.Coal,.55f);
    }

    // The stalker has an unbroken arch over its shoulders, overlapping
    // copper-edged scutes, a spear-shaped face and long climbing claws.
    private static void FormStalker(Shape s)
    {
        CallSac(s);
        s.Bone = Chest;
        s.Cut(new(0,-.02f,-.70f),new(0,.02f,.49f),.324f,.36f,Finish.Coal,.36f,.94f);
        s.Cut(new(0,.08f,-.70f),new(0,.04f,.48f),.305f,.39f,Finish.Flint,.39f,.81f);
        for (int i=0; i<5; ++i)
        {
            float z = .35f-.176f*i;
            float h = .29f-.018f*(i-2)*(i-2);
            s.Cut(new(0,h-.08f,z+.12f),new(0,h+.22f,z-.29f),.18f,.105f,
                i%2==0?Finish.Flint:Finish.Shale,.36f);
            for(int side=-1;side<=1;side+=2)
            {
                float x = side*(.235f-.01f*Mathf.Abs(i-2));
                s.Cut(new(x,.07f,z+.12f),new(x*.72f,h+.14f,z-.25f),.12f,.088f,
                    i%2==0 ? Finish.Oxide : Finish.Flint,.45f);
                s.Cut(new(x*1.29f,.12f,z+.09f),new(x*.76f,h+.147f,z-.25f),
                    .046f,.04f,i==1||i==3 ? Finish.Copper : Finish.Shale,.3f);
            }
        }
        s.Bone = Neck;
        s.Cut(new(0,0,-.3f),new(0,0,1.25f),.224f,.23f,Finish.Coal,.27f,.8f);
        s.Bone = Skull;
        s.Cut(new(0,.06f,-.39f),new(0,-.16f,.39f),.264f,.23f,Finish.Black,.34f,.73f);
        s.Cut(new(0,.19f,-.42f),new(0,-.145f,.40f),.247f,.205f,Finish.Flint,.45f);
        for(int side=-1;side<=1;side+=2)
        {
            float x = side;
            s.Cut(new(x*.04f,-.14f,.382f),new(x*.29f,.315f,-.37f),.132f,.124f,
                side<0 ? Finish.Flint : Finish.Oxide,.57f);
            s.Cut(new(x*.10f,-.013f,.29f),new(x*.285f,.314f,-.369f),.066f,.086f,
                side<0 ? Finish.Shale : Finish.Copper,.41f);
            s.Cut(new(x*.172f,-.123f,.19f),new(x*.316f,.13f,-.31f),.092f,.12f,Finish.Coal);
            s.Cut(new(x*.11f,-.073f,.295f),new(x*.218f,.006f,.19f),.034f,.026f,Finish.Eye,.45f);
            s.Cut(new(x*.06f,-.17f,.327f),new(x*.242f,-.125f,-.09f),.063f,.066f,Finish.Shale);
            s.Cut(new(x*.126f,-.119f,.217f),new(x*.091f,-.232f,.236f),.026f,.024f,Finish.Tusk);
        }
        s.Bone = Jaw;
        s.Cut(new(0,-.074f,-.23f),new(0,-.202f,.338f),.18f,.125f,Finish.Coal,.43f,.61f);
        FormTail(s,false);
        for(int leg=0;leg<4;leg++) FormLeg(s,leg,leg<2 ? .128f : .155f,Finish.Flint,Finish.Copper);
    }

    // The mantis reads as a tall, narrow fork. Its ochre head fan and
    // pale hooked striking limbs stand out against the dark folded waist.
    private static void FormMantis(Shape s)
    {
        s.Bone = Chest;
        s.Cut(new(0,-.41f,-.21f),new(0,.47f,.12f),.17f,.17f,Finish.Oxide,.26f,1.44f);
        for(int i=0;i<5;i++)
        {
            float y=-.255f+i*.136f, z=.31f*y;
            float w=.157f+.017f*i;
            s.Cut(new(0,y-.15f,z-.034f),new(0,y+.166f,z+.055f),w,w*.83f,
                i%2==1 ? Finish.Rust : Finish.Sandstone,.60f);
            for(int side=-1;side<=1;side+=2)
                s.Cut(new(0,y-.086f,z+w*.89f),new(side*w*1.04f,y+.12f,z),.051f,.045f,
                    i%2==1 ? Finish.Ochre : Finish.Oxide,.44f);
        }
        s.Bone = Neck;
        s.Cut(new(0,0,-.23f),new(0,0,1.28f),.102f,.113f,Finish.Rust,.41f,.72f);
        CallSac(s);
        s.Bone = Skull;
        s.Cut(new(0,.09f,-.26f),new(0,-.21f,.17f),.186f,.184f,Finish.Black,.45f,.64f);
        s.Cut(new(0,.22f,-.18f),new(0,-.252f,.251f),.217f,.129f,Finish.Rust,.29f);
        for(int side=-1;side<=1;side+=2)
        {
            float x=side;
            s.Cut(new(x*.013f,-.155f,.174f),new(x*.401f,.172f,-.06f),.17f,.126f,Finish.Rust,.52f);
            s.Cut(new(0,.185f,-.01f),new(x*.407f,.155f,-.06f),.121f,.091f,Finish.Sandstone,.32f);
            s.Cut(new(0,.067f,.187f),new(x*.398f,.171f,-.03f),.092f,.04f,Finish.Ivory,.42f);
            s.Cut(new(x*.04f,-.132f,.19f),new(x*.153f,-.024f,.151f),.021f,.016f,Finish.Eye);
            s.Cut(new(x*.025f,-.18f,.22f),new(x*.31f,.158f,.105f),.043f,.034f,Finish.Ochre,.53f);
        }
        s.Bone = Jaw;
        s.Cut(new(0,-.03f,-.12f),new(0,-.269f,.199f),.12f,.1f,Finish.Oxide);
        for(int leg=0;leg<2;leg++)
        {
            FormLeg(s,leg,.108f,Finish.Rust,Finish.Sandstone);
            int arm = Legs+8+leg*4;
            s.Bone = arm;
            s.Cut(new(0,0,-.15f),new(0,0,1.13f),.092f,.087f,Finish.Rust,.21f,.45f);
            s.Bone = arm+1;
            s.Cut(new(0,0,-.11f),new(0,0,1.16f),.09f,.11f,Finish.Oxide,.54f,.69f);
            s.Cut(new(0,.05f,.18f),new(0,.063f,1.12f),.083f,.081f,Finish.Sandstone,.69f);
            s.Bone = arm+2;
            s.Cut(new(0,0,-.176f),new(0,0,.61f),.13f,.133f,Finish.Sandstone,.266f,.63f);
            s.Cut(new(0,.039f,-.03f),new(0,-.037f,.77f),.104f,.137f,Finish.Tusk,.37f,.69f);
            s.Cut(new(0,-.003f,.173f),new(0,-.23f,1.11f),.084f,.156f,Finish.Ivory,.32f);
            for(int i=0;i<3;i++)
                s.Cut(new(0,-.065f,.19f+i*.137f),new(0,-.235f,.28f+i*.127f),.057f,.054f,Finish.Ivory);
        }
    }

    // A broad, low plough with overlapping wedges of ice-coloured armour.
    // The front pair of legs carry serrated digging plates.
    private static void FormBurrower(Shape s)
    {
        s.Bone = Chest;
        s.Cut(new(0,-.01f,-.83f),new(0,0,.56f),.464f,.351f,Finish.Basalt,.36f,.86f);
        for(int i=0;i<4;i++)
        {
            float z=.33f-i*.217f, h=.25f-.031f*Mathf.Abs(i-1);
            s.Cut(new(0,.03f,z+.19f),new(0,h+.24f,z-.34f),.29f,.216f,
                i==0 ? Finish.Frost : Finish.Glacier,.46f);
            for(int side=-1;side<=1;side+=2)
            {
                float x=side;
                s.Cut(new(x*.045f,h,z+.147f),new(x*.557f,.024f,z-.257f),.237f,.185f,
                    i%2==0 ? Finish.Glacier : Finish.Blue,.47f);
                s.Cut(new(x*.061f,h,z+.153f),new(x*.463f,.187f,z-.26f),.132f,.152f,Finish.Frost,.48f);
            }
        }
        s.Bone = Neck;
        s.Cut(new(0,0,-.6f),new(0,0,1.3f),.238f,.192f,Finish.Basalt,.34f,.76f);
        s.Bone = Skull;
        s.Cut(new(0,0,-.274f),new(0,-.073f,.347f),.332f,.224f,Finish.Black,.36f,.70f);
        s.Cut(new(0,.127f,-.339f),new(0,-.062f,.412f),.399f,.19f,Finish.Frost,.45f);
        for(int side=-1;side<=1;side+=2)
        {
            float x=side;
            s.Cut(new(0,.042f,.252f),new(x*.398f,.16f,-.234f),.13f,.127f,Finish.Glacier,.56f);
            s.Cut(new(x*.069f,-.092f,.325f),new(x*.186f,-.062f,.242f),.031f,.031f,Finish.Eye,.5f,.71f);
            s.Cut(new(x*.028f,-.176f,.24f),new(x*.332f,-.081f,-.017f),.147f,.085f,Finish.Blue);
        }
        s.Bone = Jaw;
        s.Cut(new(0,-.122f,-.172f),new(0,-.187f,.363f),.264f,.117f,Finish.Glacier,.45f);
        for(int leg=0;leg<6;leg++)
        {
            FormLeg(s,leg,leg<2 ? .14f : .104f,Finish.Blue,Finish.Glacier);
            s.Bone = Legs+leg*4+1;
            if(leg>=2)
            {
                s.Cut(new(0,.012f,-.38f),new(0,.04f,.77f),.114f,.112f,Finish.Glacier,.34f);
                continue;
            }
            s.Cut(new(0,.06f,-.23f),new(0,.095f,1.34f),.204f,.175f,Finish.Glacier,.34f,.72f);
            s.Cut(new(0,.089f,-.18f),new(0,.077f,1.39f),.156f,.19f,Finish.Frost,.387f);
            float side = leg==0 ? 1 : -1;
            for(int i=0;i<5;i++)
                s.Cut(new(0,.071f,.115f+i*.16f),new(.244f*side,.087f,.30f+i*.148f),
                    .075f,.083f,Finish.Frost,.315f);
        }
        FormTail(s,true);
    }

    // Rifthawk. A long sternum carries the flight muscles. Raised, copper
    // edged scutes continue from the brow to the narrow whip of the tail.
    private static void FormFlyer(Shape s)
    {
        s.Bone=Chest;
        s.Cut(new(0,-.01f,-1.14f),new(0,.014f,.58f),.398f,.35f,Finish.Black,.66f,.97f);
        s.Cut(new(0,-.03f,-.52f),new(0,.08f,.55f),.455f,.34f,Finish.Coal,.57f,.81f);
        for(int i=0;i<5;i++)
        {
            float z=.40f-i*.268f,r=1f-i*.12f;
            s.Cut(new(0,.08f,z+.14f),new(0,.67f*r,z-.40f),.265f*r,.19f*r,Finish.Basalt,.31f);
            s.Cut(new(0,.22f*r,z+.105f),new(0,.69f*r,z-.42f),.055f*r,.067f*r,Finish.Copper,.31f);
            for(int side=-1;side<=1;side+=2)
                s.Cut(new(side*.07f,.23f*r,z+.12f),new(side*.49f*r,-.046f,z-.34f),
                    .19f*r,.145f*r,Finish.Flint,.48f);
        }
        s.Bone=Neck;
        s.Cut(new(0,0,-.42f),new(0,0,1.4f),.265f,.223f,Finish.Black,.36f,.94f);
        s.Bone=Skull;
        s.Cut(new(0,.02f,-.54f),new(0,-.077f,.38f),.322f,.287f,Finish.Black,.42f,.69f);
        s.Cut(new(0,.27f,-.36f),new(0,-.181f,.445f),.29f,.146f,Finish.Basalt,.39f);
        s.Cut(new(0,.308f,-.26f),new(0,-.175f,.45f),.037f,.04f,Finish.Copper,.36f);
        for(int side=-1;side<=1;side+=2)
        {
            float x=side;
            s.Cut(new(x*.046f,.05f,.28f),new(x*.35f,.46f,-.53f),.148f,.136f,Finish.Flint,.48f);
            s.Cut(new(x*.14f,.16f,.125f),new(x*.36f,.48f,-.553f),.051f,.047f,Finish.Copper,.27f);
            s.Cut(new(x*.091f,-.021f,.324f),new(x*.37f,.094f,-.11f),.048f,.046f,Finish.Cyan,.49f,.65f);
            s.Cut(new(x*.21f,-.056f,.167f),new(x*.425f,.168f,-.388f),.103f,.09f,Finish.Coal);
            s.Cut(new(x*.212f,-.051f,.207f),new(x*.236f,-.48f,.35f),.062f,.058f,Finish.Tusk,.21f);
        }
        s.Bone=Jaw;
        s.Cut(new(0,-.103f,-.33f),new(0,-.201f,.354f),.213f,.104f,Finish.Black,.45f,.74f);
        s.Cut(new(0,-.144f,-.065f),new(0,-.16f,.324f),.142f,.049f,Finish.Eye,.55f);
        // A separate throat sac swells as the jaws open. Dark ribs break
        // up its luminous silhouette when seen from directly underneath.
        s.Bone=Throat;
        s.Cut(new(0,-.265f,-.09f),new(0,.241f,.105f),.225f,.215f,Finish.Eye,.43f,.69f);
        for(int side=-1;side<=1;side+=2){
            s.Cut(new(side*.091f,-.234f,-.125f),new(side*.22f,.26f,.08f),.065f,.094f,Finish.Coal,.68f);
            s.Cut(new(side*.14f,-.105f,.151f),new(side*.11f,.23f,.188f),.026f,.026f,Finish.Oxide);
        }
        for(int i=0;i<7;i++)
        {
            s.Bone=Tail+i;
            float r=.151f-i*.018f;
            s.Cut(new(0,0,-.25f),new(0,0,1.24f),r,r,Finish.Coal,.42f,.78f);
            s.Cut(new(0,.028f,-.20f),new(0,r*1.65f,1.53f),r*1.06f,r*.73f,Finish.Flint,.37f);
            for(int side=-1;side<=1;side+=2)
                s.Cut(new(side*r*.42f,.031f,.12f),new(side*r*1.47f,.058f,1.46f),r*.45f,r*.39f,Finish.Copper);
        }
        for(int i=0;i<2;i++)
        {
            int leg=Legs+i*4;
            s.Bone=leg;
            s.Cut(new(0,0,-.24f),new(0,0,1.29f),.166f,.165f,Finish.Coal,.38f,.73f);
            s.Cut(new(0,.039f,-.08f),new(0,.175f,1.26f),.156f,.119f,Finish.Flint);
            s.Bone=leg+1;
            s.Cut(new(0,0,-.19f),new(0,0,1.22f),.114f,.107f,Finish.Black,.32f,.72f);
            s.Cut(new(0,.021f,-.32f),new(0,.09f,.82f),.117f,.102f,Finish.Shale,.41f);
            s.Bone=leg+2;
            s.Cut(new(0,0,-.22f),new(0,0,1.33f),.116f,.095f,Finish.Coal,.61f,.89f);
            s.Bone=leg+3;
            s.Cut(new(0,0,-.089f),new(0,-.01f,.16f),.154f,.103f,Finish.Flint,.42f,.9f);
            for(int k=-1;k<=1;k++)
            {
                float x=k*.126f;
                s.Cut(new(x*.51f,.03f,.04f),new(x*1.26f,-.03f,.26f),.072f,.072f,Finish.Coal,.5f,.88f);
                s.Cut(new(x*1.15f,.004f,.18f),new(x*1.48f,-.262f,k==0?.467f:.35f),
                    .056f,.067f,Finish.Tusk,.24f);
            }
            s.Cut(new(0,-.037f,0),new(0,-.23f,-.17f),.054f,.062f,Finish.Tusk,.24f);
            int wing=Wings+i*WingBones;
            for(int j=0;j<6;j++)
            {
                s.Bone=wing+j;
                float r=j==0?.139f:j==1?.103f:j==2?.084f:.046f;
                s.Cut(new(0,0,-.06f),new(0,0,1.064f),r,r*.88f,Finish.Black,.29f,j<2?.69f:0f);
                s.Cut(new(0,r*.47f,-.048f),new(0,r*.16f,1.015f),r*.80f,r*.57f,Finish.Copper,.33f);
                if(j>2)continue;
                s.Cut(new(0,.01f,-.021f),new(0,.074f,1f),r*1.37f,r*.82f,Finish.Basalt,.45f);
                s.Cut(new(0,.018f,j==2?.65f:.15f),new(0,j==2?.166f:.335f,j==2?1.02f:.47f),
                    r*.72f,r*.65f,Finish.Sandstone,.25f);
            }
            for(int j=0;j<6;j++)
            {
                s.Bone=wing+6+j;
                s.Sail(j is 2 or 5 ? Finish.Oxide : Finish.Copper,j is 2 or 5 ? 0f : .37f);
            }
        }
    }

    private static void FormLeg(Shape s,int leg,float r,Finish baseColour,Finish accent)
    {
        int first = Legs+leg*4;
        float side = leg%2==0 ? -1 : 1;
        s.Bone = first;
        s.Cut(new(0,0,-.34f),new(0,0,1.14f),r*1.21f,r*1.26f,baseColour,.33f,.69f);
        s.Cut(new(side*r*.3f,0,-.037f),new(side*r*.49f,0,.93f),r,r*.75f,accent,.44f);
        s.Cut(new(side*r*.74f,.012f,.05f),new(0,.027f,-.63f),r*.81f,r,baseColour,.41f);
        s.Bone = first+1;
        s.Cut(new(0,0,-.14f),new(0,0,1.147f),r*.81f,r*.88f,baseColour,.25f,.52f);
        s.Cut(new(side*r*.23f,0,-.18f),new(side*r*.34f,0,.86f),r*.73f,r*.56f,accent,.37f);
        s.Bone = first+2;
        s.Cut(new(0,0,-.18f),new(0,0,1.27f),r*.52f,r*.57f,baseColour,.27f,.76f);
        s.Bone = first+3;
        s.Cut(new(0,0,-.111f),new(0,-.016f,.188f),r*.88f,.065f,baseColour,.44f,.68f);
        for(int i=-1;i<=1;i++)
        {
            float x=i*.069f, z=.24f-.036f*Mathf.Abs(i);
            s.Cut(new(x*.46f,0,.029f),new(x,.017f,z-.039f),.041f,.044f,baseColour,.6f);
            s.Cut(new(x,.017f,z-.103f),new(x*1.42f,-.073f,z),.034f,.035f,Finish.Ivory,.31f);
        }
    }

    private static void FormTail(Shape s,bool icy)
    {
        for(int i=0;i<7;i++)
        {
            s.Bone = Tail+i;
            float r = .094f-.008f*i;
            s.Cut(new(0,0,-.29f),new(0,0,1.24f),r,r,icy?Finish.Blue:Finish.Coal,.34f,.93f);
            s.Cut(new(0,-r*.29f,-.22f),new(0,-r*.64f,i==6?1.72f:1.32f),r*1.20f,r,
                icy ? Finish.Glacier : i%3==0 ? Finish.Oxide : Finish.Flint,.32f);
        }
    }
}
