using Assets.Scripts.Objects.Entities;
using UnityEngine;

namespace KrakenMare;

internal enum HuntNotice { Retreat }
internal static class AlienLink
{
    internal static int Notices;
    internal static void Advise(HuntNotice notice,Vector3 point)=>Notices++;
}

internal static partial class AlienNoise
{
    internal static float Mask=1f,Volume;
    internal static float Masking(Vector3 p)=>Mask;
    internal static float Movement(Human h)=>Volume;
}

internal static partial class AlienDirector
{
    internal static int packKills;
    internal static bool AssaultActive;
    internal static Vector3? Signal;
    private static Human AssaultTarget()=>Player;
    internal static Vector3 AssaultPoint=>Player.CenterPosition;
    internal static bool ReserveCall(AlienHunter h,double now)=>true;
    internal static void InterruptCall(AlienHunter h,double now){}
    internal static void Reload(double now,double then)
    {
        using var stream=new MemoryStream();
        using(var writer=new BinaryWriter(stream,System.Text.Encoding.UTF8,true))SaveTracking(writer,now);
        stream.Position=0;
        ResetTracking();
        using var reader=new BinaryReader(stream);
        ReadTracking(reader,then);
        if(stream.Position!=stream.Length)throw new Exception("Unread tracking data");
    }
}

internal static partial class Program
{
    private static void BehaviorChecks()
    {
        AlienHunter Set(int kind=AlienRules.Stalker)
        {
            AlienTerrain.Reset(Access.None,0);
            var animal=AlienDirector.Start(new(0,1,-60),0,kind);
            animal.Born=clock;
            AlienDirector.AtBase=AlienDirector.AssaultActive=false;
            AlienDirector.Player.CenterPosition=new(0,1.9f,-95);
            AlienNoise.Mask=1f;AlienNoise.Volume=0f;
            AlienLink.Notices=0;
            return animal;
        }
        AlienDirector.Hunt Sense(double dt=.25d)=>new(0,clock+=dt);

        var hunter=Set();
        var player=AlienDirector.Player;
        var hunt=Sense();
        Check(!hunt.Target && !hunt.Signal.HasValue && hunter.Roaming,"Pass unnoticed behind a patrol");
        hunt=Sense(32);
        Check(!hunt.Charging && hunter.Roaming,"Patrol age no longer forces a charge");
        AlienNoise.Report(player.CenterPosition,AlienNoise.Drill);
        hunt=Sense();
        Check(!hunt.Target && hunt.Signal.HasValue && !hunter.Roaming,"A drill draws a search, not an omniscient target");
        var noise=hunt.Signal.Value;
        player.CenterPosition+=Vector3.right*26f;
        hunt=Sense(18);
        Check(!hunt.Target && hunt.Signal is {} p && (p-noise).sqrMagnitude<.01f,"Search stays at last heard location");
        AlienDirector.Reload(clock,clock+400d);
        clock+=400d;
        Check(!Sense(11).Leaving && Sense(2).Leaving && AlienLink.Notices==1,"30 s search survives a save without tracking hidden crew");
        bool kept=true;
        for(int n=0;n<350 && kept;n++){
            hunt=Sense(.05);
            kept=hunter.Think(clock,.05f,0,in hunt);
        }
        Check(!kept && hunter.Burrow>=1f && hunter.Feet.z>-30 && AlienLink.Notices==1,"Visible withdrawal ends underground with one notice");
        AlienDirector.Reload(clock,clock+10);
        Check(Sense(10).Leaving && AlienLink.Notices==1,"Reload never repeats the retreat call");

        hunter=Set();
        Sense();
        AlienNoise.Mask=.4f;
        AlienNoise.Report(player.CenterPosition,AlienNoise.Drill);
        Check(!Sense().Signal.HasValue,"Storm masks a distant drill");
        AlienNoise.Report(player.CenterPosition,AlienNoise.Gun);
        Check(Sense().Signal.HasValue,"Gunfire still cuts through storm masking");

        hunter=Set();
        player.CenterPosition=new(0,1.9f,-85);
        AlienNoise.Volume=9f;
        Check(!Sense().Signal.HasValue,"Quiet steps don't travel 25 m");
        AlienNoise.Volume=28f;
        Check(Sense().Signal.HasValue,"Running attracts nearby hunters");
        hunter=Set();
        player.CenterPosition=new(0,1.9f,-220);
        Sense();
        AlienNoise.Report(player.CenterPosition,AlienNoise.Gun);
        Check(!Sense().Signal.HasValue,"Gunfire range is bounded");
        AlienNoise.Report(player.CenterPosition,AlienNoise.Blast);
        Check(Sense().Signal.HasValue,"Detonation carries farther than a gunshot");

        hunter=Set();
        player.CenterPosition=new(0,1.9f,-5);
        hunt=Sense();
        Check(hunt.Target && !hunt.Charging,"Stalker observes a visible target at 55 m");
        player.CenterPosition=new(0,1.9f,-40);
        hunt=Sense();
        Check(hunt.Target && hunt.Charging,"Stalker commits up close");
        player.CenterPosition=new(0,3.9f,3);
        AlienTerrain.Entrance=Access.Wall;
        hunt=Sense();
        Check(!hunt.Target && hunt.Signal is {z:-40f},"A wall breaks sight without disclosing the current position");
        Check(Sense(31).Leaving,"Losing visual contact ends pursuit");

        hunter=Set(AlienRules.Burrower);
        player.CenterPosition=new(0,1.9f,-5);
        Check(Sense().Charging,"A territorial giant commits at 55 m");
        hunter=Set();
        AlienDirector.AtBase=true;
        player.CenterPosition=new(0,1.9f,-2);
        Sense();
        AlienTerrain.Entrance=Access.Wall;
        player.CenterPosition=new(0,3.9f,3);
        hunt=Sense(61);
        Check(!hunt.Target && hunt.Witness && hunt.Signal is {z:-2f},"Siege targets last sighting at occupied base");
        Check(Sense(60).Leaving,"An entrenched siege ends without a fresh kill");

        hunter=Set();
        player.CenterPosition=new(0,1.9f,-20);
        Sense();
        AlienDirector.packKills=0b1110;
        Check(Sense().Leaving,"Three lost stalkers break pack morale");
        hunter=Set();
        AlienDirector.Signal=new(0,1,-65);
        AlienDirector.packKills=0b1110;
        Check(Sense().Charging && !AlienDirector.Withdrawing,"Active survey still draws a wounded pack");
        AlienDirector.AssaultActive=true;
        player.CenterPosition=new(0,1.9f,-200);
        hunt=Sense();
        Check(hunt.Target==player && hunt.Charging && hunt.AtBase && !hunt.Leaving,"Assault keeps focus on its base");
        AlienDirector.AssaultActive=false;
        AlienDirector.Signal=null;
        AlienDirector.OrderRetreat();
        Check(Sense().Leaving,"Failed call order causes retreat");

        hunter=Set(AlienRules.Mantis);
        AlienNoise.Listen(hunter.Feet,1f,out _);
        AlienNoise.Sentry(hunter.Feet+Vector3.forward*18f,clock);
        Check(Mathf.Abs(AlienNoise.Flank(hunter.Feet,Vector3.forward,30f,1f,clock).x)>.5f &&
            AlienNoise.Flank(hunter.Feet,Vector3.forward,30f,1f,clock+2).x==0f,
            "Mantis flanks sentries and discards stale hazards");

        // The bulk route fixtures use a fixed assault target. In a normal
        // hunt, prove the same path under real sensing and withdrawal rules.
        AlienTerrain.Reset(Access.LongBridge,12f,true);
        hunter=AlienDirector.Start(new(0,3,-2),0,AlienRules.Stalker);
        AlienDirector.AssaultActive=false;
        player.CenterPosition=new(0,3.9f,11);
        double deadline=clock+20d;
        while(clock<deadline && AlienDirector.Claws==0)Tick(hunter,.05f);
        Check(AlienDirector.Claws>0 && hunter.Feet.z>8f,"A normal pack tracks across an offset extended bridge");
        AlienDirector.OrderRetreat();
        deadline=clock+30d;
        bool present=true;
        while(clock<deadline && present){
            Titan.SurfaceTime=clock+=.05d;
            hunt=new(0,clock);
            present=hunter.Think(clock,.05f,0,in hunt);
            if(hunter.Feet.z is >=0 and <8 && MathF.Abs(hunter.Feet.x-12f)>1f)
                throw new Exception("A fleeing hunter crossed open water.");
        }
        Check(!present && hunter.Feet.z<0 && hunter.Burrow>=1f,"Retreat crosses back over the same bridge before burrowing");
    }
}
