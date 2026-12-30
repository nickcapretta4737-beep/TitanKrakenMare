using UnityEngine;
using static KrakenMare.Coating;

namespace KrakenMare;

internal sealed partial class WeaponShape
{
    private void Sidearm()
    {
        var b=Body;var slide=Motion;var f=Feed;
        b.Profile(Oxide,0,46,5,(-139,-2),(136,-2),(142,-22),(125,-38),(-39,-41),(-135,-29));
        b.Block(Rubber,-91,-29,0,85,11,39,2);
        Rail(b,-129,-54,-36);
        b.Axle(Steel,-89,-162,10,13);
        b.Axle(Oxide,-158,-173,10,15,14,7);
        b.Axle(Steel,-104,-146,-16,7);
        b.Axle(Rubber,-146,-148,-16,5);

        // Split slide with a fixed barrel hood visible through the port.
        slide.Profile(Oxide,0,53,6,(-148,-5),(149,-5),(149,23),(138,34),(-134,34),(-148,23));
        slide.Block(Rubber,147,12,0,6,30,37,2);
        slide.Block(Steel,151,18,0,2,3,16);
        slide.Block(Rubber,-18,33,0,61,5,32,2);
        b.Block(Steel,-13,35,0,44,3,26,1);
        Iron(slide,113,-123,34);
        slide.Stamp(47,10,26.85f,45,Steel);
        foreach(int s in Both){
            for(int i=0;i<6;i++)slide.Block(Rubber,74+i*10,11,s*26.2f,4,24,2,0,7);
            for(int i=0;i<4;i++)slide.Block(Rubber,-122+i*10,9,s*26.2f,4,20,2,0,7);
            slide.Block(Steel,-15,23,s*26,56,2,2);
            slide.Block(Rubber,11,15,s*26,4,13,2,0,-2);
            b.Block(Rubber,67,-13,s*23,44,11,5,1,6);
            for(int i=0;i<5;i++)b.Block(Steel,57+i*5,-12,s*26,1.6f,5,1);
            b.Pin(19,-21,s*23,4);
            b.Pin(110,-14,s*23,3);
            b.Block(Amber,104,-24,s*23,5,3,1);
        }
        slide.Block(Rubber,-18,15,26.7f,51,21,1);
        b.Block(Steel,-17,15,27.4f,42,16,1);
        f.Block(Steel,102,-119,0,52,131,34,3,33);
        f.Block(Rubber,116,-185,0,78,15,51,3,4);
        f.Block(Oxide,116,-192,0,69,5,45,1);
        // .45 inlaid on the heel. The rear face is the first-person view.
        void Ink(float z,float y,float w,float h)=>slide.Block(Mark,150.3f,y,z,1,h,w);
        Ink(-11,2,2,2);Ink(-7,9,1.4f,6);Ink(-4,6,7,1.4f);Ink(-1,7,1.4f,11);
        for(int i=0;i<3;i++)Ink(6,2+i*5,7,1.4f);
        Ink(3,10,1.4f,5);Ink(9,4,1.4f,5);
    }

    // The open ejection port reveals a moving bolt set below a fixed lip.
    private void Port(float x,float length,Coating finish)
    {
        foreach(int s in Both){
            Body.Block(Rubber,x,9,28*s,length+6,27,3,1.4f);
            Motion.Block(Steel,x+2,9,30*s,length-5,20,2,.7f);
            Motion.Block(Oxide,x+length*.32f,9,31*s,6,18,2,.7f);
            Body.Block(finish,x+length*.5f+26,10,s*33,53,35,5,2);
        }
    }

    private void Submachine()
    {
        var b=Body;
        Stock(Slate,true);BoxFeed(true);
        b.Profile(Slate,0,54,5,(-158,-10),(119,-10),(119,-26),(92,-37),(-119,-41),(-158,-27));
        b.Block(Oxide,-10,13,0,277,48,54,6);
        b.Block(Rubber,119,10,0,13,53,58,4);
        Port(-22,73,Oxide);
        b.Stamp(43,12,35.9f,9,Steel);
        Controls(b,27);
        Rail(b,-270,104,38);
        Aperture(b,36,-253,78);
        // Short slotted shroud and a stepped, recessed muzzle.
        b.Axle(Steel,-268,-325,10,14);
        b.Axle(Oxide,-298,-326,10,19,18,10,12);
        b.Axle(Rubber,-324,-340,10,18,17,7);
        b.Block(Slate,-214,3,0,142,69,56,7);
        b.Block(Oxide,-283,6,0,13,63,56,5);
        b.Block(Rubber,-215,-33,0,113,16,49,4);
        for(int i=0;i<9;i++)b.Block(Oxide,-261+i*11,-37,0,5,12,49,2,-2);
        foreach(int s in Both){
            for(int i=0;i<5;i++){
                b.Block(Rubber,-261+i*23,14,28*s,16,9,2,1,4);
                b.Block(Oxide,-261+i*23,15,29*s,12,3,1);
            }
            b.Block(Oxide,-215,-12,28*s,96,16,7,3);
            b.Pin(-256,-12,s*31,4);b.Pin(-174,-12,s*31,4);
            b.Block(Rubber,-109,13,s*27,54,10,3,1);
            Motion.Block(Steel,-124,13,s*34,12,7,20,1);
            Motion.Block(Oxide,-124,13,s*44,18,14,9,2);
        }
    }

    private void Shotgun()
    {
        var b=Body;var p=Motion;
        Stock(Oxide,solid:true);BoxFeed();
        b.Profile(Oxide,0,54,5,(-156,-32),(-155,29),(-144,40),(85,40),(125,23),(125,-34),(64,-41),(-105,-41));
        b.Block(Rubber,-27,-29,0,213,17,56,3);
        Port(-46,106,Oxide);
        b.Stamp(34,12,35.9f,12,Steel);
        Controls(b,28);
        Rail(b,-110,83,41);
        Iron(b,65,-474,48);
        b.Block(Oxide,-474,37,0,23,25,14,2);
        b.Axle(Steel,-140,-504,12,20,18);
        b.Axle(Oxide,-489,-512,12,21,21,13);
        b.Axle(Rubber,-510,-530,12,21,19,12);
        b.Axle(Oxide,-134,-457,-39,16);
        b.Axle(Steel,-438,-465,-39,17,18,0,12);
        b.Axle(Rubber,-464,-474,-39,18,16);
        b.Block(Oxide,-435,-13,0,16,69,32,5);
        // The wrist travels with this separate, ribbed carriage.
        p.Block(Rubber,-333,-44,0,165,52,59,6);
        for(int i=0;i<11;i++)p.Block(Oxide,-404+i*14,-45,0,7,57,65,3,-6);
        p.Block(Oxide,-412,-45,0,12,63,68,4);
        foreach(int s in Both){
            p.Block(Steel,-212,-16,s*30,197,9,6,1);
            p.Block(Rubber,-335,-23,s*30,160,15,8,2);
            b.Block(Rubber,-16,-16,s*34,182,11,6,2);
            for(int i=0;i<3;i++)b.Block(Steel,82+i*9,9,s*27,3,24,2,0,6);
        }
        for(int i=0;i<9;i++)b.Block(Oxide,-174-i*35,33,0,4,12,15,1);
        b.Block(Oxide,-308,38,0,333,6,16,1);
    }

    private void Rifle()
    {
        var b=Body;var a=Motion;
        Stock(Sand);BoxFeed();
        b.Stamp(-17,-13,27.45f,76,Oxide);
        // Height-adjustable cheek piece, locking wheel and length spacers.
        foreach(int x in new[]{165,202})b.Turn(Steel,new(x,23,0),new(x,48,0),5,5);
        b.Profile(Sand,0,50,4,(134,45),(155,51),(218,51),(220,37),(148,36));
        b.Profile(Rubber,0,54,4,(132,47),(148,57),(213,57),(218,49),(150,42));
        b.Block(Oxide,223,-32,0,9,95,46,2,3);
        b.Block(Sand,213,-22,0,12,84,38,3);
        b.Turn(Oxide,new(198,4,17),new(198,4,32),11,11,12);
        b.Pin(198,4,32,6);
        for(int i=0;i<3;i++)b.Block(Rubber,193+i*8,42,25,3,6,1);
        b.Profile(Sand,0,54,6,(-159,14),(132,14),(136,-27),(98,-38),(-110,-40),(-165,-31));
        Controls(b,27);
        b.Axle(Oxide,-160,-93,12,23);
        b.Axle(Oxide,18,105,12,23);
        b.Block(Oxide,-36,30,0,121,10,37,3);
        b.Axle(Steel,-170,-756,12,19,13);
        b.Axle(Oxide,-718,-754,12,16,17);
        b.Axle(Rubber,-750,-840,12,22,22,9);
        for(int i=0;i<3;i++){
            int x=-764-i*25;
            b.Axle(Steel,x,x-5,12,22.5f,22.5f,20);
            foreach(int s in Both)b.Block(Oxide,x-13,12,21*s,10,21,4,1,-3);
        }
        // Free-floated barrel and ventilated chassis. The fore-end stays
        // planted in the support hand while the bolt rotates independently.
        b.Block(Sand,-310,3,0,347,66,53,7);
        b.Block(Oxide,-482,5,0,15,61,54,5);
        b.Block(Rubber,-297,-30,0,148,12,49,4);
        foreach(int s in Both){
            for(int i=0;i<11;i++){
                float x=-456+i*27;
                b.Block(Rubber,x,17,26*s,19,11,3,1,3);
                b.Block(Steel,x,14,27.5f*s,14,1,1);
                b.Block(Oxide,x,-8,26*s,19,7,2,1);
            }
            b.Pin(-150,-13,27*s,4);
            b.Pin(-470,-14,27*s,4);
            b.Block(Rubber,-43,11,27*s,99,20,2);
            a.Block(Steel,-42,12,28*s,90,15,1.8f,.6f);
        }
        a.Axle(Steel,-91,47,12,17);
        a.Axle(Oxide,22,55,12,21,19);
        a.Turn(Steel,new(40,12,14),new(40,12,64),7,5);
        a.Turn(Rubber,new(40,12,56),new(40,12,82),12,12,12);
        for(int i=0;i<4;i++)a.Turn(Oxide,new(40,12,60+i*5),new(40,12,62+i*5),13,13,12);
        Rail(b,-471,112,37);
        Optic();
    }

    private void Optic()
    {
        var b=Body;
        const int y=90;
        b.Axle(Oxide,116,-137,y,20);
        b.Axle(Oxide,-106,-167,y,21,36);
        b.Axle(Rubber,-166,-233,y,36,36,30);
        b.Axle(Glass,-180,-187,y,31);
        b.Axle(Steel,-216,-220,y,36.4f,36.4f,34);
        b.Axle(Rubber,104,167,y,28,27,21);
        b.Axle(Glass,148,152,y,22);
        b.Axle(Oxide,112,133,y,30,30,20,16);
        for(int j=0;j<5;j++)b.Axle(Rubber,137+j*6,139+j*6,y,28,28,25);
        foreach(int x in new[]{-83,65}){
            b.Block(Oxide,x,58,0,21,31,34,3);
            b.Axle(Oxide,x-8,x+8,y,27,27,18);
            foreach(int s in Both)b.Pin(x,54,17*s,4);
        }
        // Knurled elevation and windage drums, with engraved index marks.
        foreach(var axis in new[]{Vector3.up,Vector3.forward,Vector3.back}){
            var origin=new Vector3(-12,y,0);
            b.Turn(Oxide,origin+axis*10,origin+axis*36,15,15);
            b.Turn(Rubber,origin+axis*32,origin+axis*46,18,18,16);
            b.Turn(Steel,origin+axis*46,origin+axis*47,13,13);
            b.Turn(Oxide,origin+axis*47,origin+axis*48,10,10);
            b.Block(Mark,-12+15.1f,y+axis.y*27,axis.z*27,1,axis.y==0?2:8,axis.z==0?2:8);
        }
    }
}
