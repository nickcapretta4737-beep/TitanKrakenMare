using System;
using System.Collections.Generic;
using UnityEngine;

namespace KrakenMare;

// Camera viewport coordinates have their origin at the bottom left. IMGUI
// coordinates and the returned arrow direction have their origin at the top.
internal static class RescueLayout
{
    internal const float Width=206, Height=46;

    internal static bool TryPlace(Rect view,Vector3 projected,float scale,List<Rect> used,
        out Rect tag,out Vector2 direction)
    {
        tag=default; direction=default;
        if(!float.IsFinite(projected.x) || !float.IsFinite(projected.y) ||
           !float.IsFinite(projected.z) || !(scale>0))return false;
        float halfW=Width*scale*.5f,halfH=Height*scale*.5f;
        float margin=21*scale;
        float maxX=view.width*.5f-halfW-margin;
        // Leave room for the mission card at the top and the hands below.
        float top=view.height*.18f+halfH, bottom=view.height*.19f+halfH;
        float minY=top-view.height*.5f,maxY=view.height*.5f-bottom;
        if(maxX<=0 || minY>=0 || maxY<=0)return false;
        float dx=(projected.x-.5f)*view.width,dy=(.5f-projected.y)*view.height;
        if(!float.IsFinite(dx) || !float.IsFinite(dy))return false;
        bool behind=projected.z<=0;
        if(behind){
            // Perspective projection mirrors objects behind the camera.
            dx=-dx;dy=-dy;
            if(Math.Abs(dx)+Math.Abs(dy)<.01f)dy=1;
        }
        float x,y;
        bool outside=behind || Math.Abs(dx)>view.width*.5f || Math.Abs(dy)>view.height*.5f;
        if(outside){
            float ratio=Math.Max(Math.Abs(dx)/maxX,dy/(dy<0?minY:maxY));
            x=dx/ratio; y=dy/ratio;
        }else{
            x=Math.Clamp(dx,-maxX,maxX);
            y=Math.Clamp(dy-halfH-25*scale,minY,maxY);
            // If there is no headroom, put the tag below the casualty.
            if(Math.Abs(y-dy)<halfH+12*scale)y=Math.Min(maxY,dy+halfH+25*scale);
        }
        float cx=view.x+view.width*.5f,cy=view.y+view.height*.5f;
        tag=new Rect(cx+x-halfW,cy+y-halfH,halfW*2,halfH*2);
        // Leave the reticle clear while aiming an injector. Try neighbouring
        // rows when several casualties line up on the same edge.
        var reticle=new Rect(cx-12*scale,cy-12*scale,24*scale,24*scale);
        float step=tag.height+8*scale;
        for(int i=1;i<=2*(used.Count+1) && (tag.Overlaps(reticle) || Overlaps(tag,used));i++){
            float offset=((i+1)/2)*(i%2==0 ? step : -step);
            tag.y=cy+Math.Clamp(y+offset,minY,maxY)-halfH;
        }
        direction=outside ? new Vector2(dx,dy) : new Vector2(dx-x,dy-(tag.y+halfH-cy));
        return true;
    }

    private static bool Overlaps(Rect tag,List<Rect> used)
    {
        foreach(var earlier in used)if(earlier.Overlaps(tag))return true;
        return false;
    }
}
