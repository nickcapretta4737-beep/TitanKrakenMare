using System;
using UnityEngine;

namespace KrakenMare;

internal static partial class AlienArms
{
    // A one-time orthographic thumbnail from the same three parts as the
    // held model. No scene camera, render textures or GPU readback on load.
    private static Sprite WeaponIcon(WeaponShape model,string id)
    {
        const int size=128;
        var pixels=new Color32[size*size];var depth=new float[pixels.Length];
        var view=Quaternion.Euler(-12,-17,-29);
        var parts=new[]{model.Body,model.Motion,model.Feed};
        Vector3 lo=Vector3.one*10,hi=-lo;
        foreach(var p in parts)foreach(var v in p.P){
            var q=view*v;
            lo=Vector3.Min(lo,q);hi=Vector3.Max(hi,q);
        }
        float scale=(size-8)/Mathf.Max(hi.x-lo.x,hi.y-lo.y);
        var center=(lo+hi)*.5f;
        var light=(Quaternion.Inverse(view)*new Vector3(-.35f,.74f,-.57f)).normalized;
        float Cross(Vector3 a,Vector3 b)=>a.x*b.y-a.y*b.x;
        foreach(var p in parts){
            var screen=new Vector3[p.P.Count];
            for(int i=0;i<screen.Length;i++)
                screen[i]=(view*p.P[i]-center)*scale+new Vector3(size/2,size/2,-size);
            for(int f=0;f<p.I.Length;f++){
                var t=p.I[f];
                var rgb=WeaponMetal.Surface[f].RGB;
                for(int i=0;i<t.Count;i+=3){
                    var a=screen[t[i]];var b=screen[t[i+1]];var c=screen[t[i+2]];
                    var u=b-a;var v=c-a;
                    float denom=Cross(u,v);
                    if(denom>=-.0001f)continue;
                    float power=1.08f+.81f*Vector3.Dot(p.N[t[i]],light);
                    byte Tone(int k)=>(byte)Mathf.Clamp((k&255)*power+7,0,255);
                    var tone=new Color32(Tone(rgb>>16),Tone(rgb>>8),Tone(rgb),255);
                    var min=Vector3.Min(a,Vector3.Min(b,c));var max=Vector3.Max(a,Vector3.Max(b,c));
                    for(int y=(int)min.y;y<=max.y;y++)
                    for(int x=(int)min.x;x<=max.x;x++){
                        var delta=new Vector3(x+.5f-a.x,y+.5f-a.y,0);
                        float h=Cross(delta,v)/denom,k=Cross(u,delta)/denom;
                        if(h<0 || k<0 || h+k>1)continue;
                        int at=x+y*size;
                        float z=a.z+h*u.z+k*v.z;
                        if(z>=depth[at])continue;
                        depth[at]=z;pixels[at]=tone;
                    }
                }
            }
        }
        return RodVisuals.CreateIcon(pixels,size,id);
    }
}
