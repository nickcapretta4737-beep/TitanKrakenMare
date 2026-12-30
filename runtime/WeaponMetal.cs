using System;
using System.Collections.Generic;
using UnityEngine;

namespace KrakenMare;

// Each tool has a fixed housing, a moving mechanism and one removable insert.
// Author in millimetres, positive X toward the butt and Z to the shooter's right.
// No per-instance geometry or materials. These lists are discarded after import.
internal enum Coating { Rubber, Oxide, Steel, Sand, Slate, Copper, Mark, Amber, Glass, Diode }
internal sealed class WeaponMetal
{
    internal static readonly (int RGB,float Metal,float Gloss)[] Surface={
        (0x24272a,.03f,.26f), (0x353c42,.52f,.44f), (0x737e85,.74f,.51f),
        (0x998368,.24f,.32f), (0x56625e,.27f,.33f), (0xac613a,.69f,.53f),
        (0xc4c8b7,.23f,.35f), (0xf38c26,.26f,.33f), (0x17363e,.61f,.90f), (0x76dccb,.12f,.55f)
    };
    internal readonly List<Vector3> P=new(), N=new();
    internal readonly List<int>[] I=new List<int>[Surface.Length];
    internal WeaponMetal(){for(int i=0;i<I.Length;i++)I[i]=new();}

    private void Add(Vector3 point,Vector3 normal){P.Add(point*.001f);N.Add(normal);}
    private void Tri(Coating m,Vector3 a,Vector3 b,Vector3 c)
    {
        var n=Vector3.Cross(b-a,c-a).normalized;
        int k=P.Count;
        Add(a,n);Add(b,n);Add(c,n);
        var t=I[(int)m];t.Add(k);t.Add(k+1);t.Add(k+2);
    }

    private void Quad(Coating m,Vector3 a,Vector3 b,Vector3 c,Vector3 d)
    {
        var n=Vector3.Cross(b-a,c-a).normalized;
        Quad(m,a,b,c,d,n,n);
    }

    private void Quad(Coating m,Vector3 a,Vector3 b,Vector3 c,Vector3 d,Vector3 u,Vector3 v)
    {
        int k=P.Count;
        Add(a,u);Add(b,v);Add(c,v);Add(d,u);
        var t=I[(int)m];t.Add(k);t.Add(k+1);t.Add(k+2);t.Add(k);t.Add(k+2);t.Add(k+3);
    }

    // Edge breaks catch the light on the shoulders of a machined profile.
    // Convex profiles in the XY plane, either winding. The cap inset is
    // bounded by the shoulder width even on slim stampings.
    internal void Profile(Coating m,float z,float width,float bevel,params (float x,float y)[] points)
    {
        int count=points.Length;
        float area=0,x0=0,y0=0,x1=float.MaxValue,x2=float.MinValue,y1=float.MaxValue,y2=float.MinValue;
        for(int i=0;i<count;i++){
            var p=points[i];var q=points[(i+1)%count];
            area+=p.x*q.y-p.y*q.x;x0+=p.x;y0+=p.y;
            x1=Math.Min(x1,p.x);x2=Math.Max(x2,p.x);y1=Math.Min(y1,p.y);y2=Math.Max(y2,p.y);
        }
        if(area<0)Array.Reverse(points);
        x0/=count;y0/=count;
        float depth=width*.5f;
        bevel=Math.Min(bevel,Math.Min(depth*.89f,Math.Min(x2-x1,y2-y1)*.39f));
        Vector3 Point(int i,int side,bool cap){
            var p=points[i];
            return cap ? new Vector3(p.x+(x0-p.x)*2*bevel/(x2-x1),p.y+(y0-p.y)*2*bevel/(y2-y1),z+side*depth)
                : new Vector3(p.x,p.y,z+side*(depth-bevel));
        }
        for(int i=0;i<count;i++){
            int j=(i+1)%count;
            var a=Point(i,-1,false);var b=Point(j,-1,false);
            var c=Point(j,1,false);var d=Point(i,1,false);
            Quad(m,a,b,c,d);
            var f=Point(i,1,true);var g=Point(j,1,true);
            var h=Point(i,-1,true);var k=Point(j,-1,true);
            if(bevel>0){Quad(m,d,c,g,f);Quad(m,b,a,h,k);}
            Tri(m,new Vector3(x0,y0,z+depth),f,g);
            Tri(m,new Vector3(x0,y0,z-depth),k,h);
        }
    }

    internal void Block(Coating m,float x,float y,float z,float length,float height,float width,float edge=0,float rake=0)
    {
        float a=x-length*.5f,b=x+length*.5f,u=y-height*.5f,v=y+height*.5f,r=rake*.5f;
        Profile(m,z,width,edge,(a+r,u),(b+r,u),(b-r,v),(a-r,v));
    }

    // Open bores and lens hoods have a true inside wall. Interpolate normals
    // around the barrel, retaining hard seams at the two turned shoulders.
    internal void Turn(Coating m,Vector3 a,Vector3 b,float r,float s,int sides=20,float bore=0)
    {
        var dir=(b-a).normalized;
        var x=Vector3.Cross(dir,Math.Abs(dir.y)>.94f?Vector3.right:Vector3.up).normalized;
        var y=Vector3.Cross(dir,x);
        var u=x;
        var taper=dir*((r-s)/(b-a).magnitude);
        for(int i=1;i<=sides;i++){
            double phi=i*Math.PI*2/sides;
            var v=i==sides?x:x*(float)Math.Cos(phi)+y*(float)Math.Sin(phi);
            var p=a+u*r;var q=a+v*r;var h=b+v*s;var k=b+u*s;
            if(sides>=12)Quad(m,p,q,h,k,(u+taper).normalized,(v+taper).normalized);
            else Quad(m,p,q,h,k);
            if(bore>0){
                var l=a+u*bore;var n=a+v*bore;var j=b+v*bore;var f=b+u*bore;
                Quad(m,n,l,f,j,-v,-u);Quad(m,p,l,n,q);Quad(m,k,h,j,f);
            }else{Tri(m,a,q,p);Tri(m,b,k,h);}
            u=v;
        }
    }

    internal void Axle(Coating m,float x1,float x2,float y,float radius,float end=0,float hole=0,int sides=24)=>
        Turn(m,new(x1,y,0),new(x2,y,0),radius,end>0?end:radius,sides,hole);

    internal void Pin(float x,float y,float z,float radius=3)
    {
        float sign=Math.Sign(z);
        Turn(Coating.Steel,new(x,y,z-sign*2),new(x,y,z+sign*.5f),radius,radius*.91f,12);
        Turn(Coating.Rubber,new(x,y,z+sign*.45f),new(x,y,z+sign*.7f),radius*.50f,radius*.50f,6);
    }

    // Thin inlaid two-digit unit stamps. Mirror the order on the far cheek
    // so both markings read correctly from outside the receiver.
    internal void Stamp(float x,float y,float z,int code,Coating paint)
    {
        int[] masks={63,6,91,79,102,109,125,7,127,111};
        foreach(int side in new[]{-1,1}){
            void Stroke(float dx,float dy,float w,float h){
                var p=new Vector3(x-side*dx,y+dy,z*side);
                var l=Vector3.right*(w*.5f*side);var u=Vector3.up*(h*.5f);
                Quad(paint,p-l-u,p+l-u,p+l+u,p-l+u);
            }
            for(int i=0;i<2;i++){
                float a=6.5f*i;
                int bits=masks[i==0?code/10:code%10];
                if((bits&1)!=0)Stroke(a,3,4,.76f);
                if((bits&2)!=0)Stroke(a+2,1.5f,.76f,2.9f);
                if((bits&4)!=0)Stroke(a+2,-1.5f,.76f,2.9f);
                if((bits&8)!=0)Stroke(a,-3,4,.76f);
                if((bits&16)!=0)Stroke(a-2,-1.5f,.76f,2.9f);
                if((bits&32)!=0)Stroke(a-2,1.5f,.76f,2.9f);
                if((bits&64)!=0)Stroke(a,0,4,.76f);
            }
            Stroke(-6,0,.7f,6);
            for(int i=0;i<3;i++)Stroke(-14,2.2f-i*2.2f,9-i*2,.65f);
        }
    }
}
