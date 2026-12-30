using System;
using UnityEngine;
using KrakenMare;

internal static class CycloneFrameChecks
{
    private static void Require(bool condition,string reason)
    {
        if(!condition)throw new Exception("Cyclone cache: "+reason);
    }

    internal static void Check()
    {
        var frame=new CycloneFrame();
        foreach(var (distance,rate) in new[]{(100,40),(500,30),(1500,20)}){
            frame=default;
            int rebuilds=0;
            var eye=new Vector3(0,22,distance);
            var front=new Front.Passage(10,5911,200,500);
            for(int i=0;i<1200;i++){
                float age=200+i/120f;
                var p=front.CycloneAt(age);
                var centre=new Vector3(p.X,20,p.Z);
                var observer=eye+centre;
                if(frame.Refresh(front.Seed,age,observer,centre,2048,1,1,true))rebuilds++;
                Require(!frame.Refresh(front.Seed,age,observer,centre,2048,1,1,true),"repeat camera pass");
                Require((frame.Origin-observer).sqrMagnitude<=1,"sample origin drift");
            }
            Require(rebuilds==rate*10,"unexpected rebuild count at "+distance+" m: "+rebuilds);
            Console.WriteLine($"PASS cyclone at {distance} m, {rebuilds} mesh refreshes in 1200 frames plus 1200 repeat views");
        }

        frame=default;
        bool Update(int seed=1,float age=0,float x=0,float centre=0,float far=500,float alpha=1,float day=1,bool core=true)
            =>frame.Refresh(seed,age,new Vector3(x,20,0),new Vector3(centre,20,0),far,alpha,day,core);
        Require(Update(core:false) && !Update(core:false),"initial hidden funnel");
        Require(Update() && !Update(core:false) && !Update(),"turn back into view");
        Require(!Update(x:.3f) && frame.Origin.x==0,"world anchoring");
        Require(Update(x:2) && Update(),"camera teleport");
        Require(Update(centre:2) && Update(),"forecast correction");
        Require(Update(age:.009f,seed:2) && Update(seed:2,age:.008f),"clock rewind");
        Require(Update() && Update(far:1000) && Update(),"storm seed and clip");
        Require(Update(alpha:.5f) && Update() && Update(day:.5f) && Update(),"atmospheric changes");
        Require(Update(age:30) && !Update(age:30),"pause");
        Console.WriteLine("PASS cyclone cache visibility, storm changes, pause, teleports and forecast corrections");
    }
}
