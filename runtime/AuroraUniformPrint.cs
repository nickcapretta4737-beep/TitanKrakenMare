using System;
using UnityEngine;
using static System.Math;

namespace KrakenMare;

// Project the dye and the emitter mask onto the garment once, before
// publishing its prefab. Unity then skins it with the original body rig.
internal static class AuroraUniformPrint
{
    private const byte Blank=255;
    internal static byte[] Project(Vector3[] positions,Vector2[] uv,int[] tris,int size,bool folded)
    {
        var ink=new byte[size*size];
        Array.Fill(ink,Blank);
        for(int i=0;i<tris.Length;i+=3){
            int a=tris[i],b=tris[i+1],c=tris[i+2];
            var start=uv[a]*size;
            var u=uv[b]*size-start;
            var v=uv[c]*size-start;
            float det=u.x*v.y-v.x*u.y;
            if(Abs(det)<.0001f)continue;
            var p=positions[a]*1000;
            var du=positions[b]*1000-p;
            var dv=positions[c]*1000-p;
            int x0=Max(0,(int)(start.x+Min(0f,Min(u.x,v.x))));
            int y0=Max(0,(int)(start.y+Min(0f,Min(u.y,v.y))));
            int x1=Min(size-1,(int)(start.x+Max(0f,Max(u.x,v.x))));
            int y1=Min(size-1,(int)(start.y+Max(0f,Max(u.y,v.y))));
            for(int y=y0;y<=y1;y++){
                float dy=y+.5f-start.y;
                for(int x=x0;x<=x1;x++){
                    int idx=y*size+x;
                    if(ink[idx]!=Blank)continue;
                    float dx=x+.5f-start.x;
                    float s=(dx*v.y-dy*v.x)/det;
                    float t=(dy*u.x-dx*u.y)/det;
                    if(s<0 || t<0 || s+t>1.00001f)continue;
                    ink[idx]=AuroraUniformWeave.Tone(p.x+s*du.x+t*dv.x,p.y+s*du.y+t*dv.y,
                        p.z+s*du.z+t*dv.z,folded);
                }
            }
        }
        // Bleed colour two texels past each UV island for bilinear filtering.
        // The upper nibble marks the pass so padding can never run down a row.
        for(int layer=16;layer<=32;layer+=16){
            for(int k=0;k<ink.Length;k++){
                if(ink[k]!=Blank)continue;
                int near=k>=size && ink[k-size]<layer?k-size:
                    k+size<ink.Length && ink[k+size]<layer?k+size:
                    k%size>0 && ink[k-1]<layer?k-1:
                    k%size<size-1 && ink[k+1]<layer?k+1:-1;
                if(near>=0)ink[k]=(byte)(layer|(ink[near]&15));
            }
        }
        for(int i=0;i<ink.Length;i++)ink[i]=ink[i]==Blank?(byte)1:(byte)(ink[i]&15);
        return ink;
    }
}
