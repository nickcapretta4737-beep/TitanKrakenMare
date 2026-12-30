using System;

namespace KrakenMare;

internal static partial class FieldBook
{
    private static float Cycle(float seconds)=>(float)(seconds-Math.Floor(seconds));

    // The printed plate stays still. A handful of moving marks explain it
    // without rebuilding geometry or the texture each frame.
    private static void Animate(Plate p,float x,float y,float t)
    {
        float a=Cycle(t*.43f), b=(float)Math.Sin(t*2f),pulse=.75f+.25f*b;
        switch(p)
        {
            case Plate.Atlas:
                Signal(x+82,y+83,Gold,a,35);
                for(int i=0;i<4;i++)Box(x+245+131*Cycle(a+i*.19f),y+230+i*11,25,2,Mint,.68f);
                break;
            case Plate.Return:
            case Plate.Landing:
                for(int j=-2;j<=2;j++)
                    Box(x+227+j*6,y+204,6,18+41*Cycle(t*1.8f+j*.39f),j==0 ? Cream : Gold,.89f);
                break;
            case Plate.Map:
                Signal(x+203,y+95,Copper,a,39);
                Box(x+199,y+209-a*90,9,9,Cream);
                break;
            case Plate.Lock:
                for(int j=0;j<2;j++)
                {
                    float f=Cycle(a+j*.5f)*3;
                    int side=j==0?1:-1,v=j==0 ?76:373;
                    Box(x+v+side*110*Math.Min(1,Math.Max(0,f-1))-4,y+42+62*Math.Abs(f<1 ? 1-f : f>2 ? f-2 : 0),8,8,Cream);
                }
                break;
            case Plate.Grid:
                for(int j=0;j<4;j++)Box(x+94+299*Cycle(a+j*.25f),y+247,9,7,Cream);
                Box(x+287,y+157,36,10,Gold,pulse);
                break;
            case Plate.Dish:
            case Plate.Relay:
                for(int i=0;i<3;i++)
                {
                    float f=Cycle(a+i/3f);
                    if(p==Plate.Dish)f=1-f;
                    Box(x+201+156*f,y+55-11*f,8,8,Copper);
                }
                Signal(x+205,y+59,Copper,a,36);
                break;
            case Plate.Survey:
                Signal(x+205,y+59,Sea,a,51);
                Signal(x+314,y+159,Cream,Cycle(a+.5f),78);
                Box(x+117,y+233,45*a,5,Mint);
                break;
            case Plate.Harvest:
                for(int i=0;i<7;i++)Box(x+38+371*Cycle(a+i/7f),y+250,10,6,Cream);
                Box(x+92,y+61,272,6,Gold,pulse);
                break;
            case Plate.Weather:
                for(int i=0;i<14;i++)
                {
                    float f=Cycle(t*.65f+i*.47f);
                    Box(x+38+345*Cycle(f+i*.24f),y+109+i*10,21,2,Cream,1-f);
                }
                break;
            case Plate.Aid:
                Signal(x+141,y+143,Copper,a,107);
                break;
            case Plate.Gear:
                Box(x+155,y+108+a*49,128,4,Cream);
                Signal(x+414,y+111,Copper,a,22);
                break;
            case Plate.Howl:
                Signal(x+305,y+175,Gold,a,71);
                Box(x+296,y+163,13,15,Gold,pulse);
                break;
            case Plate.Fire:
                for(int i=-4;i<=4;i++)Box(x+261+145*a,y+138+19*i*a,6,6,Copper);
                break;
            case Plate.Guard:
                Box(x+368,y+32+184*a,14,17,Cream);
                for(int j=0;j<4;j++)
                    Box(x+254+103*Cycle(t+j*.22f),y+135,10,3,Copper,pulse);
                break;
            case Plate.Freight:
            case Plate.Store:
                Signal(x+(p==Plate.Store?230:123),y+(p==Plate.Store?121:161),Cream,a,55);
                break;
            case Plate.Drill:
                for(int j=0;j<9;j++)Box(x+173,y+104+125*Cycle(j/9f-a),9,6,Gold);
                break;
            case Plate.Dive:
                RingOverlay(x+225,y+147,120*a,Mint,1-a);
                Signal(x+279,y+83,Cream,Cycle(a+.45f),27);
                break;
            case Plate.Lab:
                for(int j=0;j<5;j++)Box(x+193+10*j+b*2,y+180-50*Cycle(a+j*.37f),5,5,Cream);
                Box(x+308+a*54,y+118,3,45,Cream);
                break;
            case Plate.Silo:
                for(int j=0;j<6;j++)Box(x+194,y+198-10*j,49,5, j<6*a ? Copper : Sky);
                break;
        }
    }

    private static void Signal(float x,float y,int c,float phase,float radius)
    {
        RingOverlay(x,y,6+phase*radius,c,1-phase);
        RingOverlay(x,y,6,c,1);
    }
}
