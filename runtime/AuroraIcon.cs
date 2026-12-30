using System;
using UnityEngine;

namespace KrakenMare;

// Project the finished shell once at prefab load. No temporary camera,
// render target or graphics readback is needed for the inventory icon.
internal static class AuroraIcon
{
    internal const int Size=112;

    internal static Color32[] Draw(AuroraMesh mesh)
    {
        var colours=AuroraMesh.Palette(3);
        var pixels=new Color32[Size*Size];
        var z=new float[pixels.Length];
        var projected=new Vector3[mesh.Vertices.Count];
        var light=new Vector3(-.48f,.64f,-.60f);
        for(int i=0;i<projected.Length;i++){
            var p=mesh.Vertices[i]-new Vector3(0,.020f,-.21f);
            float depth=.375f*p.x-.927f*p.z;
            projected[i]=new Vector3(56+181*(.927f*p.x+.375f*p.z),
                56+181*(.967f*p.y-.255f*depth),1+.255f*p.y+.967f*depth);
        }
        var t=mesh.Triangles;
        for(int f=0;f<t.Count;f+=3){
            int index=t[f];
            var a=projected[index];
            var u=projected[t[f+1]]-a;
            var v=projected[t[f+2]]-a;
            float det=u.x*v.y-u.y*v.x;
            if(det>=-.0001f)continue;
            int x0=Math.Max(0,(int)(a.x+Math.Min(0,Math.Min(u.x,v.x))));
            int x1=Math.Min(Size-1,(int)(a.x+Math.Max(0,Math.Max(u.x,v.x))));
            int y0=Math.Max(0,(int)(a.y+Math.Min(0,Math.Min(u.y,v.y))));
            int y1=Math.Min(Size-1,(int)(a.y+Math.Max(0,Math.Max(u.y,v.y))));
            var colour=colours[mesh.Tones[index]];
            if(mesh.Tones[index]<AuroraMesh.Glow){
                float shade=.63f+.59f*Math.Max(0,Vector3.Dot(light,mesh.Normals[index]));
                colour.r=(byte)Math.Min(255,colour.r*shade);
                colour.g=(byte)Math.Min(255,colour.g*shade);
                colour.b=(byte)Math.Min(255,colour.b*shade);
            }
            for(int y=y0;y<=y1;y++)for(int x=x0;x<=x1;x++){
                float dx=x+.5f-a.x,dy=y+.5f-a.y;
                float s=(dx*v.y-dy*v.x)/det,b=(dy*u.x-dx*u.y)/det;
                if(s<0 || b<0 || s+b>1)continue;
                float h=a.z+s*u.z+b*v.z;
                int slot=y*Size+x;
                if(h<=z[slot])continue;
                z[slot]=h;
                pixels[slot]=colour;
            }
        }
        return pixels;
    }
}
