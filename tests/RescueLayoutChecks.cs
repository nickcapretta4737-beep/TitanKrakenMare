using System;
using System.Collections.Generic;
using KrakenMare;
using UnityEngine;

internal static class RescueLayoutChecks
{
    public static void Check()
    {
        int count=0;
        var tags=new List<Rect>();
        foreach(var view in new[]{new Rect(0,0,1024,768),new Rect(0,0,1920,1080),
            new Rect(440,0,2560,1440),new Rect(0,32,3440,1376),new Rect(0,0,3840,2160)}){
            float scale=Math.Min(view.width/480f,Math.Clamp(view.height/1080f,.8f,1.6f));
            Rect Place(float x,float y,float z,int horizontal,int vertical)
            {
                if(!RescueLayout.TryPlace(view,new Vector3(x,y,z),scale,tags,out var panel,out var arrow) ||
                   !float.IsFinite(panel.x+panel.y+arrow.x+arrow.y) ||
                   panel.xMin<view.xMin || panel.xMax>view.xMax ||
                   panel.yMin<view.yMin+view.height*.18f-1 || panel.yMax>view.yMin+view.height*.81f+1 ||
                   (horizontal!=0 && horizontal*arrow.x<=0) || (vertical!=0 && vertical*arrow.y<=0) ||
                   panel.Contains(view.center) || tags.Exists(t=>t.Overlaps(panel)))
                    throw new Exception($"Rescue marker {count} projection");
                count++;
                return panel;
            }
            if(Place(.5f,.5f,1,0,1).yMax>=view.center.y)throw new Exception("Marker covers reticle");
            Place(.5f,.5f-48*scale/view.height,1,0,1);
            Place(.5f,.5f,-1,0,1);
            Place(2,.5f,1,1,0);
            Place(-1,.5f,1,-1,0);
            Place(.2f,.5f,-1,1,0);
            Place(.9f,.5f,-1,-1,0);
            Place(.5f,1.3f,1,0,-1);
            Place(.5f,-.7f,1,0,1);
            foreach(var position in new[]{new Vector3(.5f,.5f,1),new Vector3(.5f,.5f,-1),new Vector3(2,2,1)}){
                for(int i=0;i<4;i++)tags.Add(Place(position.x,position.y,position.z,0,0));
                tags.Clear();
            }
            if(RescueLayout.TryPlace(view,new Vector3(float.NaN,0,0),scale,tags,out _,out _))
                throw new Exception("Accepted invalid rescue position");
        }
        Console.WriteLine($"PASS {count} rescue projections, edge directions, stacked casualties and letterboxed HUD");
    }
}
