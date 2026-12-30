using System;
using System.Collections.Generic;
using UnityEngine;

namespace KrakenMare;

// Hard breaks at milled edges, continuous radial normals on the turned
// housings. Build once per prefab. Coordinates below are in millimetres.
internal sealed class AuroraMesh
{
    internal readonly List<Vector3> Vertices=new(), Normals=new();
    internal readonly List<int> Triangles=new(), Tones=new();
    private const int Rubber=0, Carbon=1, Indigo=2, Slate=3, Silver=4, Ice=5, Copper=6, Enamel=7;
    internal const int Glow=8, Lamp=12;
    private const int Cyan=8, Hot=9, Violet=10, Blue=11;

    internal static Color32[] Palette(int mode)
    {
        var colours=new Color32[]{
            new(9,13,24,255),new(26,34,51,255),new(43,50,117,255),new(74,94,121,255),
            new(158,184,204,255),new(222,235,239,255),new(244,130,55,255),new(63,77,173,255),
            new(31,230,250,255),new(199,255,255,255),new(159,94,255,255),new(36,107,255,255),
            default,default,default,default
        };
        for(int i=0;i<4;++i)colours[Lamp+i]=colours[i>mode?Carbon:i==3?Violet:Cyan];
        return colours;
    }

    internal static AuroraMesh Body()
    {
        var m=new AuroraMesh();
        // Broad harness plate and cargo spine. Outboard pods leave the
        // existing JetUp and JetDown particle systems at their own pivots.
        m.Plate(0,27,342,392,87,149,44,9,Carbon);
        m.Plate(0,30,232,422,129,251,40,14,Indigo);
        m.Plate(0,20,194,392,240,275,32,11,Carbon);
        m.Plate(0,29,178,356,266,288,28,8,Slate);
        m.Plate(0,66,169,176,282,302,42,7,Indigo);
        m.Plate(0,202,146,44,247,284,12,6,Ice);
        m.Plate(0,203,104,20,284,287,6,1,Rubber);
        for(int i=-3;i<=3;i++)m.Plate(13*i,203,7,15,287,290,2,1,Slate);
        m.Plate(0,166,71,7,288,291,2,1,Copper);
        // Recessed four-step power ladder.
        m.Plate(0,-87,136,132,275,301,22,7,Carbon);
        m.Plate(0,-86,84,99,298,306,12,3,Rubber);
        for(int i=0;i<4;i++)m.Plate(0,-117+21*i,48+7*i,11,305,310,4,1,Lamp+i);
        m.Plate(0,-164,118,26,236,285,9,4,Silver);
        m.Plate(0,-164,54,8,285,288,3,1,Copper);

        foreach(int s in new[]{-1,1}){
            m.Pod(168*s);
            m.Plate(97*s,48,26,260,219,280,10,4,Rubber);
            m.Plate(95*s,49,12,166,280,284,5,2,Copper);
            m.Plate(96*s,49,6,130,284,286,2,1,Cyan);
            m.Plate(70*s,-86,26,87,289,306,9,3,Ice);
            for(int i=0;i<4;i++)m.Plate(70*s,-107+14*i,19,6,306,308,2,1,Slate);
            foreach(int y in new[]{-53,144}){
                m.Plate(124*s,y,93,32,177,263,10,4,Slate);
                m.Plate(127*s,y,57,17,263,270,6,3,Silver);
                m.Disc(114*s,y,270,274,6,5,Carbon,8);
            }
        }
        // Concentric magnetic bottle. Separate narrow bands keep the lens
        // readable from the side and avoid coplanar surfaces.
        m.Disc(0,65,298,307,82,78,Carbon);
        m.Disc(0,65,307,312,77,73,Silver);
        m.Disc(0,65,312,315,69,67,Rubber);
        m.Disc(0,65,315,317,59,58,Cyan);
        m.Disc(0,65,317,320,52,49,Enamel);
        m.Disc(0,65,320,322,44,40,Copper);
        m.Disc(0,65,322,325,38,36,Rubber);
        m.Disc(0,65,325,329,31,26,Blue);
        m.Disc(0,65,329,333,23,18,Cyan);
        m.Disc(0,65,333,335,14,11,Hot);
        for(int i=0;i<8;i++){
            float a=(i+.5f)*MathF.PI/4;
            float x=MathF.Cos(a)*64,y=65+MathF.Sin(a)*64;
            m.Disc(x,y,315,318,4,3,i%2==0?Ice:Slate,8);
        }
        return m;
    }

    private void Pod(int x)
    {
        // Shoulder caps, induction coils, radiator fins, throat and bell.
        const int z=182;
        void Band(int a,int b,int r,int r2,int tone)=>Round(x,z,a,b,r,r2,tone,false,24);
        Band(-221,222,45,48,Carbon);
        Band(218,250,64,52,Ice);
        Band(250,262,52,36,Silver);
        Band(262,266,33,28,Rubber);
        Band(266,269,24,21,Violet);
        Band(192,218,69,64,Indigo);
        Band(184,192,69,69,Copper);
        Band(171,184,64,64,Rubber);
        Band(174,180,65,65,Cyan);
        Band(153,171,72,68,Ice);
        Band(51,153,72,72,Ice);
        Band(31,51,65,72,Silver);
        Plate(x,100,46,109,247,258,14,3,Indigo);
        Plate(x,104,27,78,258,261,9,2,Carbon);
        Plate(x,104,9,60,261,264,3,1,Cyan);
        Plate(x,59,22,6,258,262,2,1,Copper);
        Band(-78,31,54,54,Blue);
        for(int i=0;i<5;i++){
            int y=-77+i*22;
            Band(y,y+8,65,65,Carbon);
            Band(y+8,y+13,65,57,Slate);
            Band(y+14,y+19,55,55,i<2?Violet:Cyan);
        }
        Band(-119,-78,71,66,Indigo);
        Band(-131,-119,67,71,Enamel);
        Band(-141,-131,53,54,Copper);
        Band(-164,-141,46,46,Rubber);
        Band(-157,-149,47,47,Cyan);
        Band(-211,-164,65,45,Slate);
        Band(-218,-211,66,65,Carbon);
        Band(-225,-218,61,66,Silver);
        Band(-227,-225,53,53,Blue);
        Band(-228,-227,45,45,Hot);
    }

    // Both plumes share a pivot at the nozzle plane. Taper and sweep
    // outboard along the native jets. Additive lighting blends the cores.
    internal static AuroraMesh Flames()
    {
        var m=new AuroraMesh();
        foreach(int x in new[]{-168,168}){
            m.Round(x,182,-163,0,2,42,Blue,false,16,true);
            m.Round(x,182,-112,0,3,33,Cyan,false,16,true);
            m.Round(x,182,-68,0,2,24,Hot,false,16,true);
            m.Round(x,182,-37,0,37,47,Violet,false,16,true);
        }
        return m;
    }

    private void Disc(float x,float y,float a,float b,float radius,float rim,int tone,int count=32)
        =>Round(x,y,a,b,radius,rim,tone,true,count);

    private void Round(float x,float offset,float a,float b,float r0,float r1,int tone,bool rear,int count,bool plume=false)
    {
        var axis=rear ? Vector3.back : Vector3.up;
        var centre=rear ? new Vector3(x,offset,0) : new Vector3(x,0,-offset);
        var travel=plume ? new Vector3(-Math.Sign(x)*.17f,1,.27f) : axis;
        var bottom=centre+a*travel;
        var top=centre+b*travel;
        int start=Vertices.Count;
        for(int i=0;i<count;i++){
            float angle=i*(MathF.PI*2/count);
            var radial=Vector3.right*MathF.Cos(angle)+(rear?Vector3.down:Vector3.back)*MathF.Sin(angle);
            var normal=((b-a)*radial+(r0-r1)*axis).normalized;
            Vector3 lo=bottom+r0*radial,hi=top+r1*radial;
            Point(lo,normal,tone);
            Point(hi,normal,tone);
            if(!plume){
                Point(lo,-axis,tone);
                Point(hi,axis,tone);
            }
        }
        int stride=plume?2:4;
        for(int i=0;i<count;i++){
            int j=start+i*stride,k=start+((i+1)%count)*stride;
            Tri(j,k,k+1);
            Tri(j,k+1,j+1);
            if(!plume && i>0 && i<count-1){
                Tri(start+2,k+2,j+2);
                Tri(start+3,j+3,k+3);
            }
        }
    }

    private void Plate(float x,float y,float width,float height,float a,float b,float cut,float bevel,int tone)
    {
        Vector3 Corner(int i,float inset,float depth)
        {
            float w=width*.5f-inset,h=height*.5f-inset;
            float c=Math.Min(cut-inset*.5f,Math.Min(w,h)-.5f);
            float dx=(i is 0 or 1 or 4 or 5 ? w-c : w)*(i is 0 or 5 or 6 or 7 ? -1 : 1);
            float dy=(i is 0 or 1 or 4 or 5 ? h : h-c)*(i is 0 or 1 or 2 or 7 ? 1 : -1);
            return new Vector3(x+dx,y+dy,-depth);
        }
        int start=Vertices.Count;
        for(int i=0;i<8;i++){
            Point(Corner(i,bevel,b),Vector3.back,tone);
            Point(Corner(i,0,a),Vector3.forward,tone);
        }
        for(int i=0;i<8;i++){
            int next=(i+1)%8;
            var p=Corner(i,0,b-bevel);
            var q=Corner(next,0,b-bevel);
            Quad(Corner(i,0,a),Corner(next,0,a),q,p,tone);
            Quad(p,q,Corner(next,bevel,b),Corner(i,bevel,b),tone);
            if(i>0 && i<7){
                Tri(start,start+2*i,start+2*next);
                Tri(start+1,start+2*next+1,start+2*i+1);
            }
        }
    }

    private void Quad(Vector3 a,Vector3 b,Vector3 c,Vector3 d,int tone)
    {
        int start=Vertices.Count;
        var n=Vector3.Cross(b-a,d-a).normalized;
        Point(a,n,tone);Point(b,n,tone);Point(c,n,tone);Point(d,n,tone);
        Tri(start,start+1,start+2);
        Tri(start,start+2,start+3);
    }

    private void Point(Vector3 p,Vector3 n,int tone)
    {
        Vertices.Add(p*.001f);
        Normals.Add(n);
        Tones.Add(tone);
    }
    private void Tri(int a,int b,int c){Triangles.Add(a);Triangles.Add(b);Triangles.Add(c);}
}
