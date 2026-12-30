using UnityEngine;
using static KrakenMare.Coating;

namespace KrakenMare;

internal enum Firearm { Sidearm, SMG, Pump, Rifle, Arc, Storm }
internal sealed partial class WeaponShape
{
    internal readonly WeaponMetal Body=new(), Motion=new(), Feed=new();
    private static readonly int[] Both={-1,1};
    internal WeaponShape(Firearm type)
    {
        Grip(type);
        switch(type){
            case Firearm.Sidearm:Sidearm();break;
            case Firearm.SMG:Submachine();break;
            case Firearm.Pump:Shotgun();break;
            case Firearm.Rifle:Rifle();break;
            default:Induction(type==Firearm.Storm);break;
        }
    }

    private void Grip(Firearm type)
    {
        var b=Body;
        var frame=type switch { Firearm.Rifle=>Sand, Firearm.SMG=>Slate, _=>Oxide };
        b.Profile(frame,0,48,6,(38,-26),(107,-28),(149,-175),(84,-184),(49,-54));
        b.Profile(frame,0,44,4,(67,-25),(125,-16),(136,-28),(128,-39),(108,-51),(74,-47));
        b.Profile(Rubber,0,48.5f,6,(54,-64),(107,-54),(138,-169),(86,-177));
        // Swept guard and separate trigger shoe, visible through the opening.
        b.Profile(frame,0,20,2,(-49,-32),(-39,-32),(-36,-72),(-44,-77));
        b.Profile(frame,0,20,2,(-44,-76),(-36,-71),(-22,-84),(-26,-91));
        b.Profile(frame,0,20,2,(-26,-91),(-22,-84),(63,-80),(66,-92));
        b.Profile(Steel,0,11,1,(11,-35),(23,-35),(21,-51),(13,-65),(12,-55));
        b.Profile(Steel,0,11,1,(13,-62),(20,-56),(21,-69),(27,-75),(18,-73));
        for(int j=0;j<4;j++)b.Block(Oxide,14+j*3,-87,0,1.7f,8,21);
        foreach(int s in Both){
            b.Profile(Oxide,s*24,2,0,(68,-78),(104,-70),(126,-154),(92,-159));
            for(int i=0;i<14;i++){
                float x=84+1.44f*i,y=-80-i*5.5f;
                b.Block(Rubber,x,y,s*25,29,2.9f,2,.6f,-2.3f);
                if(type==Firearm.Sidearm)
                    for(int j=-2;j<=2;j++)b.Block(Oxide,x+5*j,y,s*26,2,2,1,.3f,-1);
            }
            b.Pin(86,-63,s*24);
            b.Pin(113,-164,s*24);
            b.Block(Rubber,59,-48,s*22,14,14,6,2,3);
            for(int i=0;i<3;i++)b.Block(Steel,55+4*i,-48,s*25,1,7,1,0,1.5f);
        }
        if(type!=Firearm.Sidearm)b.Block(Rubber,115,-179,0,70,12,49,3,3);
    }

    private void Stock(Coating color,bool shortStock=false,bool solid=false)
    {
        var b=Body;
        int x=shortStock?238:246;
        b.Axle(Oxide,107,x-10,8,16);
        b.Axle(Steel,124,142,8,19,19,0,10);
        b.Axle(Oxide,145,151,8,18);
        b.Profile(color,0,44,7,(148,28),(x-21,26),(x-12,14),(x-26,-9),(161,-14),(148,-9));
        b.Profile(Rubber,0,46,5,(150,21),(160,32),(x-23,31),(x-18,20));
        if(solid){
            b.Profile(color,0,41,6,(115,9),(x-18,19),(x-13,-93),(x-35,-91),(129,-28));
            b.Profile(Rubber,0,39,5,(118,23),(150,39),(x-12,38),(x-13,16),(124,11));
            foreach(int s in Both){
                b.Profile(Rubber,s*20,4,1,(162,-9),(216,-11),(216,-55),(206,-54));
                for(int j=0;j<3;j++)
                    b.Block(Oxide,185+10*j,-17-4*j,s*22,4,12+8*j,2,0,4);
                b.Pin(152,-4,s*21,4);
            }
        }else b.Profile(color,0,25,3,(143,-10),(170,-9),(x-16,-72),(x-19,-90));
        b.Profile(color,0,43,5,(x-31,23),(x-12,23),(x-8,-95),(x-30,-78));
        b.Block(Rubber,x-2,-33,0,16,132,48,4,5);
        if(solid)b.Block(Oxide,x-13,-33,0,10,130,47,3,5);
        for(int i=0;i<14;i++)b.Block(Oxide,x+6,-90+i*8.6f,0,3,4,40,1);
        foreach(int s in Both){
            b.Pin(x-20,-60,s*21,5);
            b.Block(Rubber,x-19,-23,s*21,11,25,2,1);
            b.Block(Steel,170,-3,s*22,27,6,3,1);
        }
    }

    private static void Rail(WeaponMetal b,float begin,float end,float y)
    {
        b.Block(Oxide,(begin+end)*.5f,y,0,end-begin,6,19,1);
        for(float x=begin+4;x<=end-2;x+=11)b.Block(Oxide,x,y+4,0,6.7f,6,25,1.4f);
    }

    private static void Controls(WeaponMetal b,float z)
    {
        foreach(int s in Both){
            b.Pin(42,-20,s*z,6);
            b.Profile(Rubber,s*(z+2),5,1,(39,-19),(45,-16),(70,-27),(68,-32),(54,-30));
            b.Block(Amber,43,-10,s*(z+.4f),3,3,1);
            b.Pin(94,-16,s*z,4);
            b.Pin(-45,-19,s*z,4);
        }
    }

    // Steel feed lips, a ribbed polymer shell and a separate floor plate.
    private void BoxFeed(bool slim=false)
    {
        var b=Body;var f=Feed;
        int w=slim?45:64,l=slim?161:135;
        b.Block(Oxide,-92,-49,0,w+19,40,57,5,-5);
        b.Block(Rubber,-94,-64,0,w+23,13,61,3,-2);
        f.Block(Oxide,-102,-43-l*.5f,0,w,l,41,4,-l*.12f);
        f.Block(Rubber,-103-l*.06f,-43-l,0,w+9,13,47,3,-1);
        for(int i=-1;i<=1;i++){
            float x=-103+i*(slim?11:17);
            f.Block(Rubber,x,-50-l*.5f,0,slim?5:9,l-40,44,2,-(l-40)*.12f);
        }
        for(int i=0;i<3;i++)
            f.Block(Oxide,-103-l*.06f+i,-31-l+i*7,0,w+3,3,45,.7f);
        foreach(int s in Both){
            b.Pin(-68,-44,s*28);
            b.Block(Steel,-90,-45,29*s,17,4,2,.5f);
        }
    }

    // Look down -X through a hollow rear ring. The top of the blade
    // sits half a millimetre below the sight line, like the notch irons.
    private static void Aperture(WeaponMetal b,float rear,float front,float y)
    {
        b.Block(Rubber,rear,y-29,0,44,11,36,2);
        b.Block(Oxide,rear,y-20,0,23,12,27,2);
        b.Axle(Oxide,rear-8,rear+4,y,18,19,13);
        b.Axle(Steel,rear+4,rear+6,y,19,19,13.5f);
        b.Axle(Rubber,rear+6,rear+9,y,19,17,14);
        b.Turn(Oxide,new(rear,y,16),new(rear,y,24),8,8,16);
        b.Turn(Rubber,new(rear,y,23),new(rear,y,28),7,7,10);
        b.Block(Oxide,front,y-29,0,25,11,34,2);
        b.Block(Steel,front,y-21,0,13,7,10,1);
        b.Block(Oxide,front,y-9.5f,0,8,18,5,1);
        b.Block(Diode,front+4,y-4,0,1,5,2.6f,.3f);
        foreach(int s in Both){
            b.Pin(rear+8,y-29,s*18,4);
            b.Profile(Oxide,s*13,4,1,(front-9,y-25),(front+9,y-25),
                (front+4,y-2),(front-4,y+2),(front-7,y+2));
        }
    }

    private static void Iron(WeaponMetal b,float rear,float front,float y)
    {
        b.Block(Rubber,rear,y+3,0,23,6,35,1);
        foreach(int s in Both){
            b.Block(Oxide,rear,y+9,10*s,20,13,12,2);
            b.Turn(Diode,new(rear+9,y+10,8*s),new(rear+10.5f,y+10,8*s),2,2,10);
        }
        b.Block(Oxide,front,y+7,0,14,14,7,1.4f);
        b.Block(Diode,front+6,y+10,0,4,6,3,.6f);
    }
}
