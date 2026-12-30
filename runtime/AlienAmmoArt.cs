using UnityEngine;
using Builder = KrakenMare.RodVisuals.ModelBuilder<KrakenMare.AlienArms.Finish>;

namespace KrakenMare;

internal static partial class AlienArms
{
    private static readonly Bounds AmmoBounds=new(Vector3.zero,new Vector3(.077f,.152f,.042f));
    private static readonly Sprite[] ammoIcons=new Sprite[5];

    // Same physical envelope in the case and on the ground. Match the
    // floorplate on the animated insert that slides out during a reload.
    private static void MagazineArt(Builder b,string id)
    {
        if(id==GuardAmmo.Id){
            // Purple cassette with two feed rails and a row of brass links.
            b.Box(new(0,0,0),new(.068f,.144f,.027f),Finish.Carbon);
            for(int side=-1;side<=1;side+=2){
                b.Box(new(side*.035f,0,0),new(.006f,.14f,.04f),Finish.Alloy);
                b.Box(new(0,side*.064f,0),new(.07f,.017f,.042f),Finish.Violet);
            }
            for(int link=-3;link<=3;link++){
                float row=link*.015f;
                b.Tube(new(-.026f,row,.015f),new(.014f,row,.015f),.0055f,.0055f,8,Finish.Brass);
                b.Tube(new(.014f,row,.015f),new(.026f,row,.015f),.0055f,.002f,8,Finish.Enamel);
            }
            return;
        }
        bool smg=id==SmgMag, slug=id==Slugs;
        float width=smg?.051f:slug?.069f:.059f;
        Finish band=smg?Finish.Teal:slug?Finish.Brass:id==RifleAmmo?Finish.Enamel:Finish.Stripe;
        b.Box(new(0,-.003f,0),new(width,.116f,.034f),Finish.Alloy);
        b.Box(new(0,-.071f,0),new(width+.008f,.010f,.042f),Finish.Carbon);
        b.Box(new(0,-.058f,0),new(width+.006f,.016f,.041f),band);
        if(smg)b.Box(new(0,-.042f,0),new(width+.003f,.006f,.039f),band);
        b.Box(new(0,.052f,0),new(width+.002f,.011f,.038f),Finish.Carbon);

        // Exposed top round, brass rim and retaining lips.
        float r=slug?.013f:smg?.008f:.010f, reach=width*.45f;
        float y=.055f+r*.5f;
        b.Tube(new(-reach,y,0),new(reach,y,0),r,r,12,slug?Finish.Enamel:Finish.Brass);
        b.Tube(new(reach-(slug?.011f:.003f),y,0),new(reach+.002f,y,0),
            r+.001f,r+.001f,12,Finish.Brass);
        if(!slug)b.Tube(new(-reach+.001f,y,0),new(-reach-.008f,y,0),r*.88f,r*.46f,10,Finish.Alloy);
        foreach(int side in new[]{-1,1}){
            b.Box(new(.004f,.059f,side*(r+.001f)),new(width*.56f,.011f,.005f),Finish.Alloy);
            float z=side*.018f;
            b.Box(new(0,.004f,z),new(width-.012f,.080f,.004f),Finish.Carbon);
            if(slug){
                for(int i=-1;i<=1;i++)
                    b.Box(new(i*.016f,.004f,z),new(.008f,.070f,.006f),Finish.Enamel);
            }else if(smg){
                for(int i=-1;i<=1;i+=2)
                    b.Box(new(i*.010f,.004f,z),new(.006f,.066f,.006f),Finish.Teal);
            }else{
                b.Box(new(-.014f,.004f,z),new(.007f,.069f,.006f),Finish.Stripe);
                for(int i=-1;i<=1;i++)
                    b.Tube(new(.008f,.004f+i*.022f,z),new(.008f,.004f+i*.022f,side*.021f),
                        .005f,.005f,8,Finish.Brass);
            }
        }
    }

    // Leave the top right free for Stationeers' live stack count. The face
    // identifies the calibre or shell, independent of the number of rounds.
    private static Sprite AmmoIcon(string id)
    {
        bool smg=id==SmgMag, slug=id==Slugs;
        bool guard=id==GuardAmmo.Id;
        int slot=guard?4:smg?1:slug?2:id==RifleAmmo?3:0;
        if(ammoIcons[slot])return ammoIcons[slot];
        const int size=96;
        var pixels=new Color32[size*size];
        Color32 edge=new(13,20,25,255), carbon=new(36,46,55,255), alloy=new(108,133,147,255),
            silver=new(180,204,212,255), ivory=new(249,241,208,255), gold=new(245,177,61,255),
            orange=new(255,103,25,255), teal=new(38,234,211,255);
        Color32 band=guard?new Color32(191,112,255,255):smg?teal:slug?gold:id==RifleAmmo?ivory:orange;
        void Face(Color32 color,params Vector2Int[] points){
            for(int i=0;i<points.Length;i++){
                int x=points[i].x, y=points[i].y;
                points[i]=new(Mathf.RoundToInt(42+x-(y-45)*.28f),Mathf.RoundToInt(y+x*.22f));
            }
            RodVisuals.FillIconFace(pixels,size,color,points);
        }
        void Bar(Color32 c,int x,int y,int w,int h)=>
            Face(c,new(x,y),new(x+w,y),new(x+w,y+h),new(x,y+h));
        int half=smg?14:slug?22:18, left=-half, right=half;
        int top=smg?77:slug?68:73;
        Face(edge,new(left-2,10),new(right+1,10),new(right+11,16),new(right+11,top+6),
            new(right+4,top+11),new(left+4,top+11),new(left-2,top));
        Face(carbon,new(right,14),new(right+8,19),new(right+8,top+5),new(right,top));
        Bar(alloy,left,16,half*2,top-16);
        Bar(silver,left,22,3,top-22);
        Bar(carbon,left+5,24,2*half-9,top-29);
        Bar(slug?ivory:gold,left+5,top,half*2-3,8);
        Bar(ivory,left+6,top+5,half*2-7,2);
        Bar(gold,right-3,top,6,9);
        Bar(edge,left,top-4,half*2,4);
        Bar(alloy,left+5,top-2,half+3,4);
        Bar(edge,left-3,9,half*2+6,14);
        Bar(band,left-1,14,half*2+2,7);
        Face(band,new(right+1,14),new(right+9,19),new(right+9,26),new(right+1,21));
        if(guard){
            Bar(band,left,top,half*2,8);
            for(int y=29;y<=61;y+=8){
                Bar(gold,-12,y,18,5);
                Bar(ivory,6,y+1,5,3);
                Bar(ivory,-12,y,2,5);
            }
        }else if(smg){
            Bar(teal,left,25,half*2,4);
            Bar(teal,-7,48,15,17);
            Bar(carbon,-3,52,7,9);
            Bar(teal,4,36,4,17);
            Bar(teal,-6,36,13,4);
        }else if(slug){
            Bar(ivory,-7,37,14,22);
            Bar(alloy,1,38,3,19);
            Bar(gold,-7,31,14,5);
            Bar(gold,-10,29,20,3);
        }else{
            Bar(orange,-12,34,3,3);
            Bar(ivory,-7,43,3,12);
            Bar(ivory,-7,42,8,3);
            Bar(ivory,-1,34,3,21);
            for(int i=0;i<3;i++)Bar(ivory,5,34+i*9,8,3);
            Bar(ivory,5,44,3,10);
            Bar(ivory,10,35,3,10);
        }
        return ammoIcons[slot]=RodVisuals.CreateIcon(pixels,size,"Blackwater / "+id);
    }
}
