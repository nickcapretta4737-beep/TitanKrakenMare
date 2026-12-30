using System;
using UnityEngine;
using static System.Math;

namespace KrakenMare;

// Print the same cooling circuit on the two different uniform UV layouts.
// All dimensions are millimetres in the native jumpsuit's relaxed pose.
// Both garments share UVs across the centreline, so every seam is mirrored.
internal static class AuroraUniformWeave
{
    internal const int IconSize=128;
    private const byte Black=0, Carbon=1, Indigo=2, Gunmetal=3, Alloy=4, Ice=5, Copper=6,
        Iris=7, Cyan=8, Core=9, Violet=10, Blue=11;

    private static byte Pump(float x,float y)
    {
        float r=x*x+y*y;
        if(r>41*41)return Black;
        if(r>38*38)return Alloy;
        if(r>33*33)return Gunmetal;
        if(r>29*29)return Black;
        if(r>23*23)return Min(x,Abs(y))<3 ? Gunmetal : y>0?Cyan:Violet;
        if(r>19*19)return Black;
        if(r>15*15)return Indigo;
        if(r>10*10)return Blue;
        return r>36?Cyan:Core;
    }

    private static byte Jacket(float x,float y,float z)
    {
        if(y>785){
            if(y>823)return Black;
            if(y>816)return Cyan;
            if(y>810)return Gunmetal;
            return y>795?Indigo:Black;
        }
        float d=x*x+(y-654)*(y-654);
        if(z>12 && d<45*45)return Pump(x,y-654);
        if(z<0 && x<24 && y>536 && y<757){
            if(x>20)return Gunmetal;
            if(x<8 && y<740)return y%25<14?Cyan:Indigo;
            return Black;
        }
        // A pair of hoses splay over the clavicle, turn in towards the
        // sternum, then diverge again at the rib cage.
        float line=y>738?91+(y-738)*.48f:
            y>657?31+(y-657)*.74f:y>591?31+(657-y)*.79f:83-(591-y)*.36f;
        float rail=Abs(x-line);
        if(rail<13){
            if(rail<4)return Cyan;
            if(rail<7)return Indigo;
            if(rail<10)return Black;
            return Gunmetal;
        }
        if(x<5)return y%9<5?Gunmetal:Black;
        if(x<11)return Black;
        if(x>line){
            if(y>743 && rail>19)return y<753?Alloy:Ice;
            if(rail<21)return y>702?Ice:Iris;
            if(z<44 && z>-34)return y%21<5?Black:Carbon;
            if(y>602 && y<664){
                if(rail<29)return Black;
                return y%17<6?Gunmetal:Carbon;
            }
            return Indigo;
        }
        float v=y-x*.42f;
        if(v>724)return v>730 ? (x>25?Indigo:Carbon):Gunmetal;
        if(v>697)return v>707?Ice:Alloy;
        if(v>687)return Black;
        if(v>581)return Indigo;
        if(v>575)return Violet;
        if(y<525 && rail<24)return Copper;
        if(x<line-24 && v%21<6)return Black;
        return Carbon;
    }

    private static byte Arm(float x,float y,float z)
    {
        // Angled cuffs follow the downward arm rather than world height.
        float v=y-.32f*(x-199);
        float u=x+.33f*(y-596)-209;
        if(v<408){
            if(v<375)return Carbon;
            if(v<383)return Cyan;
            if(v<402)return Black;
            return Gunmetal;
        }
        if(v<535){
            if(u< -9)return Carbon;
            if(Abs(u)<5)return Blue;
            if(u<12)return Black;
            if(v<478 && z>8 && z<36)return v>461?Copper:Indigo;
            return v<516?Iris:Indigo;
        }
        if(v<566)return v%12<4?Black:Carbon;
        if(v<682){
            if(v<573)return Gunmetal;
            if(v>669)return Black;
            if(u< -19)return Carbon;
            if(z>38 && Abs(u-6)<5)return Violet;
            if(u>10 && Abs(z-11)<30 && v>597 && v<654){
                float tab=v-Abs(z-11)*.5f;
                if(tab>617 && tab<625 || tab>630 && tab<638)return Cyan;
                return Black;
            }
            return Indigo;
        }
        if(v<690)return Cyan;
        if(v<700)return Gunmetal;
        return v<752?Ice:Carbon;
    }

    private static byte Trousers(float x,float y,float z)
    {
        if(y>430){
            if(y<439 || y>488)return Carbon;
            if(x<34 && z>57){
                if(y<445 || y>481 || x>28)return Gunmetal;
                return y>457 && y<467 && x<17?Cyan:Black;
            }
            if(x>53 && x<82)return y>472?Copper:Indigo;
            return y<446 || y>480?Black:Gunmetal;
        }
        float knee=Abs(x-84);
        float edge=y+.38f*x;
        if(y>294){
            if(edge>436)return Carbon;
            if(edge>428)return Gunmetal;
            if(edge>395 && knee<40)return Indigo;
            if(x<42 || z< -13)return Carbon;
            if(x>127)return Black;
            if(x>119)return Cyan;
            if(x>104)return Black;
            if(edge>357)return edge<364?Violet:Iris;
            return Indigo;
        }
        if(y>192){
            if(z<10)return y%11<4?Black:Carbon;
            float bevel=Max(knee,Abs(y-243))+.35f*Min(knee,Abs(y-243));
            if(bevel>46)return Black;
            if(bevel>39)return Gunmetal;
            if(y>249 && y<258 && knee<24)return Alloy;
            return Carbon;
        }
        if(y<75){
            if(y<17)return Black;
            if(y<24)return Gunmetal;
            if(z>106)return Carbon;
            return y>60 && y<68?Blue:Black;
        }
        if(y<88)return Gunmetal;
        if(x<60 || z< -30)return Carbon;
        if(Abs(x-106)<4)return Cyan;
        if(Abs(x-106)<10)return Black;
        if(x<90 && y<158 && y>107)return y%17<6?Indigo:Iris;
        return Indigo;
    }

    internal static byte Tone(float x,float y,float z,bool folded)
    {
        x=Abs(x);
        if(folded){
            // The ground model is packed with two cuffs lying side by side.
            if(y<48)return y<11?Black:y<20?Indigo:y<25?Blue:Carbon;
            float u=Abs(x-40);
            if(y>74 && u*u+(z+24)*(z+24)<32*32)return Pump(u*1.4f,(z+24)*1.4f);
            if(z< -67)return z< -91?Carbon:z< -84?Cyan:z< -75?Black:Alloy;
            if(z>58)return z>75?Indigo:z>64?Black:Ice;
            if(u<4)return Cyan;
            if(u<10)return Black;
            if(x>67)return z>14?Carbon:Indigo;
            return z>37?Violet:Iris;
        }
        if(y>350 && x>163-.25f*(y-500))return Arm(x,y,z);
        return y>494?Jacket(x,y,z):Trousers(x,y,z);
    }

    // The shop stamp uses the same pattern as the worn garment. Sample
    // twice per axis to keep the piping clean at inventory resolution.
    internal static Color32[] Icon()
    {
        var pixels=new Color32[IconSize*IconSize];
        var palette=AuroraMesh.Palette(3);
        for(int row=0;row<IconSize;row++)for(int col=0;col<IconSize;col++){
            int r=0,g=0,b=0,coverage=0;
            for(int i=0;i<4;i++){
                float sx=(2*col+(i&1)+.5f-IconSize)*2.74f;
                float y=(2*row+(i>>1)+.5f)*2.18f+319;
                float x=Abs(sx);
                if(y>844 || y<366)continue;
                float width=y>793?64:y>743?71+(793-y)*2.35f:
                    y<445?145:114+Abs(y-501)*.12f;
                float centre=207-.34f*(y-600);
                float sleeve=y>401 && y<754?Min(51f,(754-y)*2.5f):0;
                bool arm=x>width && Abs(x-centre)<sleeve;
                if(!arm && x>width)continue;
                float depth=arm?(x-centre)/sleeve:x/width;
                byte tone=y>802+x*.49f?Black:Tone(x,y,87, false);
                Color32 color=palette[tone];
                float light=tone>=Cyan?1f:1.18f-.49f*depth*depth-.20f*Sign(sx)*depth;
                if(tone<Cyan && arm && depth<-.52f)light*=.72f;
                r+=Min(255,(int)(color.r*light));
                g+=Min(255,(int)(color.g*light));
                b+=Min(255,(int)(color.b*light));coverage++;
            }
            if(coverage!=0)pixels[row*IconSize+col]=new Color32((byte)(r/coverage),
                (byte)(g/coverage),(byte)(b/coverage),(byte)(255*coverage/4));
        }
        return pixels;
    }
}
