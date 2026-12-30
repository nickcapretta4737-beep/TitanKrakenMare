using System;

namespace KrakenMare;

// A single reusable, opaque plate. Stamp pigment into the paper only when
// the reader changes the drawing. Moving signals are separate overlays.
internal static partial class FieldBook
{
    private const int W=456,H=290;
    private const int Cream=0xF7E7C4, Copper=0xD65832, Ochre=0xECA550,
        Deep=0x113842, Night=0x102E38, Blue=0x206369, Aqua=0x3A9992, Sky=0xBBD8C9;
    private static byte[] rgba;
    private static readonly int[] cuts=new int[48];

    private static void Pixel(int x,int y,int color)
    {
        if((uint)x>=W || (uint)y>=H)return;
        int n=((H-1-y)*W+x)*4;
        rgba[n]=(byte)(color>>16);rgba[n+1]=(byte)(color>>8);rgba[n+2]=(byte)color;rgba[n+3]=255;
    }
    private static void B(int c,int x,int y,int w,int h)
    {
        int right=Math.Min(W,x+w),bottom=Math.Min(H,y+h);
        for(int v=Math.Max(y,0);v<bottom;v++)for(int u=Math.Max(0,x);u<right;u++)Pixel(u,v,c);
    }
    private static void D(int c,int x,int y,int r)
    {
        for(int v=-r;v<=r;v++)
        {
            int dx=(int)Math.Sqrt(r*r-v*v);
            B(c,x-dx,y+v,2*dx+1,1);
        }
    }
    private static void Ring(int c,int x,int y,int r,int thickness=1)
    {
        int steps=7*r;
        for(int j=0;j<steps;j++)
        {
            double a=j*(2*Math.PI/steps);
            int u=(int)Math.Round(x+Math.Cos(a)*r),v=(int)Math.Round(y+Math.Sin(a)*r);
            if(thickness<=1)Pixel(u,v,c);else B(c,u,v,thickness,thickness);
        }
    }
    private static void L(int c,int width,int x,int y,int x2,int y2)
    {
        int dx=x2-x,dy=y2-y,steps=1+Math.Max(Math.Abs(dx),Math.Abs(dy));
        for(int i=0;i<=steps;i++)B(c,x+dx*i/steps-width/2,y+dy*i/steps-width/2,width,width);
    }
    private static void Path(int c,int w,params int[] xy)
    {
        for(int i=2;i<xy.Length;i+=2)L(c,w,xy[i-2],xy[i-1],xy[i],xy[i+1]);
    }
    private static void P(int c,params int[] xy)
    {
        for(int y=0;y<H;y++)
        {
            int n=0;
            for(int i=0,j=xy.Length-2;i<xy.Length;j=i,i+=2)
            {
                int a=xy[i+1],b=xy[j+1];
                if((a>y)==(b>y))continue;
                int at=xy[i]+(y-a)*(xy[j]-xy[i])/(b-a), k=n++;
                while(k>0 && cuts[k-1]>at){cuts[k]=cuts[k-1];k--;}
                cuts[k]=at;
            }
            for(int i=1;i<n;i+=2)B(c,cuts[i-1],y,cuts[i]-cuts[i-1]+1,1);
        }
    }

    private static void DrawPlate(Plate p)
    {
        rgba??=new byte[W*H*4];
        bool night=p is Plate.Atlas or Plate.Relay or Plate.Return or Plate.Dive or Plate.Howl;
        int bg=night?Night:Sky;
        B(bg,0,0,W,H);
        // Graph paper, registration ticks and dry ink grain.
        for(int i=8;i<W;i+=20)B(night?0x163740:0xAFCEBF,i,0,1,H);
        for(int i=5;i<H;i+=20)B(night?0x163740:0xAFCEBF,0,i,W,1);
        if(night)for(int i=0;i<90;i++)D(i%9==0?Cream:Aqua,(i*647)%W,(i*i*47+97*i)%H,i%9==0?1:0);
        switch(p)
        {
            case Plate.Atlas:
                Saturn(282,100,65);
                D(Cream,107,84,13); D(Night,101,82,11);
                Hills();
                // Off-shore relay and service deck.
                B(Deep,48,192,102,39); B(Cream,53,196,85,22);
                B(Copper,53,199,85,6);
                for(int j=0;j<5;j++)B(Night,57+j*16,204,11,10);
                Path(Cream,3,70,192,84,105,99,192);
                for(int j=0;j<5;j++)L(Cream,2,71+j,181-13*j,95-j,170-13*j);
                B(Cream,81,82,3,80); B(Deep,0,221,212,6);
                for(int i=9;i<210;i+=33)Path(Deep,3,i,263,i,222,i+29,246);
                break;
            case Plate.Landing:
            case Plate.Return:
                if(night)Saturn(116,91,43);else D(Cream,353,79,44);
                Hills();
                Capsule(230,55);
                for(int i=0;i<14;i++)B(Cream,133+17*i,235+(i*17)%35,12,2);
                break;
            case Plate.Map:
                P(Aqua,0,0,198,0,193,56,136,90,152,126,198,157,309,128,339,86,400,105,456,66,456,289,0,289);
                for(int i=0;i<5;i++)Path(Blue,1,20+i*7,16,121+i*7,8,134+i*6,47,97+i*6,78,120+i*4,135,194,182+i*8,303,155+i*8,363,140+i*7,448,160+i*7);
                B(Cream,200,118,4,99); B(Deep,204,118,3,99);
                B(Cream,169,68,71,66); B(Deep,173,72,63,58); B(Sky,192,85,29,30);
                for(int i=0;i<5;i++)B(Deep,314+i*11,43+i*7,10,9);
                Path(Copper,4,70,253,137,240,203,215,203,91);
                Path(Copper,4,193,104,203,90,213,104);
                D(Deep,70,253,9); D(Cream,70,253,5);
                P(Cream,411,192,398,239,411,232,424,239);
                break;
            case Plate.Lock:
                B(Deep,42,84,372,146); B(Cream,47,89,362,135);
                B(Sky,156,89,138,135); B(Blue,147,89,9,135); B(Blue,294,89,9,135);
                for(int j=0;j<2;j++)
                {
                    int x=j==0?76:373, vent=j==0?186:265, c=j==0?Sea:Copper;
                    Path(c,6,x,124,x,46,vent,46,vent,120);
                    B(Deep,vent-20,112,41,37); D(c,vent,130,14);
                    for(int k=-2;k<=2;k++)B(Cream,vent-9,129+k*4,19,2);
                    B(Deep,x-15,113,31,26);
                    for(int k=0;k<5;k++)B(c,x-10,116+k*4,21,2);
                    B(Deep,vent-14,176,29,48); B(c,vent-10,181,21,13);
                }
                B(Blue,26,228,404,6); B(Sea,58,181,75,12); B(Deep,55,193,81,27);
                break;
            case Plate.Grid:
                D(Cream,100,111,64);
                for(int j=0;j<2;j++)
                {
                    int x=95+j*106,v=82+j*28;
                    P(Deep,x-10,219,x,v,x+11,219); L(Cream,2,x-4,211,x,v);
                    for(int k=0;k<3;k++)
                    {
                        double a=k*Math.PI*2/3+.35+j*.6;
                        int dx=(int)(55*Math.Cos(a)),dy=(int)(55*Math.Sin(a));
                        P(Blue,x,v,x+dx,v+dy,x+dx/2-dy/5,v+dy/2+dx/5);
                    }
                    D(Deep,x,v,10); D(Copper,x,v,5); B(Deep,x-22,216,44,9);
                }
                B(Deep,275,144,61,80); B(Cream,281,151,48,64);
                for(int j=0;j<4;j++)B(j==0?Copper:Sea,287,157+j*14,36,10);
                B(Deep,353,113,77,110); B(Blue,360,120,62,48);
                for(int j=0;j<5;j++)B(Mint,367,128+j*6,37-j*4,2);
                B(Copper,359,178,64,8);
                Path(Copper,4,95,225,95,250,393,250,393,222); B(Copper,200,225,4,25);B(Copper,304,225,4,25);
                break;
            case Plate.Dish:
            case Plate.Survey:
            case Plate.Relay:
                if(p==Plate.Survey)Hills();
                else
                {
                    P(night?Cream:Deep,309,52,371,29,399,36,427,27,399,54,361,59,329,68);
                    Path(night?Blue:Sea,4,347,49,378,44,399,44);
                    L(Copper,2,375,46,205,59);
                }
                Dish(night);
                break;
            case Plate.Harvest:
                D(Cream,220,99,87);
                P(Ochre,88,65,368,65,403,184,53,184);
                B(Deep,81,42,294,26); B(Cream,92,61,272,6);
                B(Deep,102,12,4,31); B(Deep,351,12,4,31);
                for(int j=0;j<3;j++)
                {
                    int x=125+j*104;
                    for(int k=-3;k<=3;k++)
                    {
                        int h=(k*k*17+13*j)%45;
                        P(Sea,x-4,190,x+k*7,131+h/2,x+k*15,78+h,x+k*5+7,137+h/2,x+6,190);
                    }
                    B(Deep,x-51,179,102,53);B(Cream,x-47,186,92,38);B(Blue,x-35,195,70,23);
                    B(Copper,x-12,209,24,8); B(Deep,x-3,232,6,21);
                }
                B(Aqua,37,250,383,7);
                break;
            case Plate.Weather:
                Hills();
                for(int i=0;i<11;i++)D(Deep,42+i*38,62+(i*13%21),37+(i*73%15));
                P(Blue,96,82,363,86,261,157,260,212,287,237,247,237,216,177,174,135);
                for(int i=0;i<8;i++)L(Sky,3,110+i*17,103+i*16,331-i*10,80+i*18);
                P(Ochre,74,100,41,160,74,154,49,210,107,137,73,139,100,100);
                break;
            case Plate.Aid:
                D(Cream,141,143,93); D(Copper,141,143,68);
                B(Cream,129,99,24,88);B(Cream,97,131,88,24);
                Path(Deep,3,191,240,382,51);
                P(Deep,211,181,318,74,358,114,251,221);
                P(Cream,219,181,285,115,318,148,252,214);
                for(int j=0;j<6;j++)L(Blue,3,230+9*j,185-9*j,240+9*j,195-9*j);
                L(Copper,8,340,81,362,103);L(Deep,7,352,42,392,82);
                break;
            case Plate.Gear:
                D(Cream,218,125,102);
                P(Deep,122,89,154,40,216,24,278,42,316,85,321,188,269,240,177,239,123,190);
                P(Cream,126,89,162,45,214,31,276,49,306,89,276,78,160,78);
                P(Aqua,145,102,173,85,269,85,298,102,285,161,266,181,176,181,151,156);
                P(Blue,161,125,190,98,275,98,279,106,210,108,168,139);
                Path(Cream,8,144,181,187,215,265,215,301,181);
                for(int j=0;j<2;j++){B(Deep,103+j*199,107,37,66);B(Copper,108+j*199,118,27,42);}
                Path(Copper,3,337,141,384,141,415,110);D(Copper,415,110,6);
                break;
            case Plate.Howl:
                D(Ochre,254,123,97);
                P(Deep,26,272,109,144,95,93,132,130,153,88,189,118,247,111,280,70,317,107,393,129,375,152,315,150,332,177,373,165,357,188,312,198,269,158,221,189,161,184,98,272);
                P(Blue,108,151,172,120,241,119,186,135,161,162);
                P(Aqua,219,145,269,106,301,87,273,123);
                P(Cream,325,122,356,126,337,132);
                for(int i=0;i<4;i++)P(Cream,325+i*10,149,331+i*10,149,329+i*10,160);
                Path(Blue,16,201,159,249,221,245,261,268,267);
                Path(Deep,11,266,157,300,213,363,252,382,268);
                for(int i=0;i<7;i++)L(Aqua,2,98+i*9,195,134+i*9,165);
                break;
            case Plate.Fire:
                B(Deep,42,124,151,35);B(Blue,56,126,131,19);
                B(Deep,168,133,94,14);B(Cream,168,135,90,3);
                P(Deep,42,124,17,143,17,181,57,155,80,155,96,187,116,187,106,133);
                B(Copper,128,148,77,21);for(int i=0;i<9;i++)B(Deep,134+i*8,148,3,21);
                for(int i=-4;i<=4;i++)L(Sea,1,262,140,411,140+i*19);
                L(Copper,3,363,43,363,236);B(Copper,359,43,28,3); B(Copper,359,233,28,3);
                break;
            case Plate.Guard:
                P(Cream,150,136,355,13,355,266);
                Ring(Blue,148,139,113);Ring(Blue,148,139,84);
                Path(Copper,3,356,13,150,137,356,266);
                B(Deep,64,155,130,39);B(Blue,92,112,94,65); D(Deep,132,138,52);
                B(Cream,102,106,62,63); B(Copper,117,118,57,36);
                B(Deep,157,129,88,15);B(Blue,240,124,19,25);
                for(int i=0;i<4;i++)B(Blue,67,94+i*19,23,15);
                B(Deep,360,40,32,193);
                for(int i=0;i<7;i++)B(Ochre,367,47+i*26,18,21);
                break;
            case Plate.Freight:
            case Plate.Store:
                P(Blue,30,215,157,165,421,202,295,268);
                for(int i=0;i<=3;i++){L(Mint,1,30+88*i,215+17*i,157+88*i,165+12*i); L(Mint,1,30+42*i,215-16*i,295+42*i,267-22*i);}
                if(p==Plate.Freight)Capsule(236,37);
                Crate(p==Plate.Store ? 170:62,p==Plate.Store ? 99:139,p==Plate.Store?Sea:Copper);
                if(p==Plate.Store)
                {
                    Path(Deep,4,297,55,340,55,340,152,281,152);
                    for(int i=0;i<3;i++)D(Copper,340,79+i*22,6);
                    B(Cream,61,61,98,64); B(Deep,61,74,98,12);B(Copper,77,95,23,16);
                }
                break;
            case Plate.Drill:
                B(Blue,0,119,W,52);B(Deep,0,171,W,119);
                P(Aqua,0,156,97,192,148,174,218,212,361,151,456,177,456,193,361,168,221,227,147,191,97,207,0,174);
                for(int i=0;i<50;i++)D(i%3==0?Cream:Ochre,(i*193)%W,224+i*i%51,i%5+2);
                Path(Deep,7,99,120,140,34,221,34,257,120); B(Deep,109,48,139,42); B(Copper,116,54,125,23);
                B(Cream,164,90,28,159);B(Deep,171,89,14,157);
                for(int i=0;i<10;i++)L(Ochre,4,163,104+i*13,193,97+i*13);
                B(Deep,312,59,73,62);B(Cream,320,67,57,45);D(Sea,349,89,18);
                Path(Deep,5,243,72,280,72,280,89,312,89);
                break;
            case Plate.Dive:
                for(int j=1;j<=4;j++)Ring(Blue,225,147,j*31);
                Path(Aqua,1,89,147,358,147);L(Aqua,1,225,11,225,280);
                P(Blue,225,145,257,27,336,95);
                for(int j=0;j<9;j++)D(Ochre,110+j*21,205+j*j%27,3);
                B(Mint,266,73,29,21);B(Mint,297,81,21,15);B(Cream,278,73,4,21);
                P(Cream,225,127,214,164,225,156,237,164);
                break;
            case Plate.Lab:
                B(Deep,57,226,342,19); B(Blue,89,197,268,31);
                B(Deep,88,54,56,153);B(Deep,83,45,196,37);B(Copper,95,54,169,12);
                B(Deep,182,69,73,29); B(Cream,186,98,65,98);
                B(Aqua,190,132,57,64); B(Deep,176,191,85,10);
                Path(Sea,4,219,188,204,163,221,149,231,122);
                Path(Sea,3,222,149,239,155,221,161,222,149);
                B(Deep,293,105,86,103); B(Mint,302,116,68,53);
                Path(Deep,2,304,145,321,145,331,124,343,156,350,140,367,140);
                for(int j=0;j<3;j++)D(j==0 ? Copper : Gold,316+j*19,183,5);
                break;
            case Plate.Silo:
                D(Cream,294,86,53);Hills();
                P(Deep,184,222,184,78,204,38,220,23,236,38,256,78,256,222);
                P(Cream,191,220,191,79,220,32,246,79,246,220);
                B(Copper,191,91,56,17);B(Blue,191,128,56,7);
                B(Deep,107,118,63,132); B(Deep,270,118,63,132);
                for(int i=0;i<6;i++){L(Ochre,3,110,128+i*20,165,139+i*20);L(Ochre,3,273,128+i*20,328,139+i*20);}
                B(Deep,74,214,293,34);
                break;
        }
        for(int k=0;k<1300;k++)
        {
            int dot=((H-1-(k*k*83+k)%H)*W+k*71%W)*4;
            for(int j=0;j<3;j++)rgba[dot+j]=(byte)((rgba[dot+j]*4+((k%5==0)?240:96))/5);
        }
        for(int j=0;j<4;j++)
        {
            int x=j%2==0?14:W-15,y=j<2?14:H-15,c=night?Mint:Deep;
            B(c,x-5,y,11,1); B(c,x,y-5,1,11);
        }
    }

    private static void Hills()
    {
        P(Aqua,0,143,49,112,61,124,76,121,112,167,191,180,289,170,363,99,384,108,426,70,456,81,456,258,0,258);
        P(Blue,0,195,42,164,90,176,148,211,295,193,314,156,330,163,407,116,456,126,456,245,0,245);
        B(Aqua,0,215,W,75);
        for(int j=0;j<44;j++)B(j%3==0?Mint:Blue,(j*137)%W,218+j*13%71,8+j*7%33,1);
    }
    private static void Saturn(int x,int y,int r)
    {
        for(int i=0;i<2;i++)
        {
            if(i==1)
            {
                D(Ochre,x,y,r);
                for(int k=-5;k<=4;k+=2)
                {
                    int v=k*r/6,dx=(int)Math.Sqrt(r*r-v*v)-4;
                    L(k%3==0?Copper:Cream,r/13,x-dx,y+v,x+dx,y+v);
                }
            }
            for(int j=0;j<500;j++)
            {
                double a=j*Math.PI/500;
                int u=(int)(2.05*r*Math.Cos(a)),v=(int)(.32*r*Math.Sin(a));
                int py=y-u/4+(i==0?-v:v);
                B(Cream,x+u,py,2,5); B(Ochre,x+u,py+7,2,2);
            }
        }
    }
    private static void Capsule(int x,int y)
    {
        for(int i=0;i<2;i++)
        {
            int side=i==0?-1:1;
            Path(Deep,7,x+side*45,y+114,x+side*71,y+140,x+side*79,y+172);
            B(Deep,x+side*79-14,y+172,27,6);
        }
        P(Deep,x-54,y+126,x-58,y+60,x-39,y+13,x-19,y,x+23,y,x+38,y+10,x+57,y+60,x+52,y+126,x+34,y+140,x-32,y+140);
        B(Cream,x-48,y+55,96,69); B(Copper,x-48,y+94,96,17);
        P(Cream,x-49,y+49,x-31,y+13,x+30,y+13,x+49,y+49);
        B(Deep,x-27,y+24,54,19); B(Aqua,x-24,y+26,47,12);
        B(Deep,x-23,y+60,46,65);B(Blue,x-19,y+65,38,56);
        B(Copper,x-14,y+70,6,13); B(Cream,x-13,y+97,23,3);
        B(Deep,x-17,y+137,34,12);
    }
    private static void Dish(bool night)
    {
        int rail=night?Mint:Deep;
        Path(rail,8,89,253,137,184,197,253); B(rail,131,154,14,102);
        P(rail,66,68,221,197,142,203,99,179,68,134);
        P(Cream,65,61,111,77,184,132,224,195,168,168,97,111);
        Path(rail,3,91,93,205,59,205,166); L(rail,6,139,134,205,59);
        D(Copper,205,59,11);
        B(rail,71,240,148,21); B(Copper,109,208,64,43); B(Deep,117,215,49,29);
        D(Mint,130,228,6);B(Cream,142,224,17,3);
    }
    private static void Crate(int x,int y,int c)
    {
        B(Deep,x,y,121,87); B(c,x+5,y+6,111,75);
        B(Cream,x+5,y+12,111,13); B(Deep,x+47,y+11,27,23);
        for(int i=0;i<4;i++)B(Deep,x+16+i*26,y+42,11,31);
    }
}
