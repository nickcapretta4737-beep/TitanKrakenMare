using System;
using Assets.Scripts;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Entities;
using UnityEngine;
using AccessBridge=Objects.Pipes.AccessBridge;

namespace KrakenMare;

internal sealed partial class MissionRadio
{
    private HuntNotice bulletin,liveNotice;
    private int leadSeconds;
    private Vector3 site;
    private double deadline,nextBridgeCheck,nextLesson;

    private void ReceiveBulletin(Human listener,bool listening)
    {
        double now=Titan.SurfaceTime;
        // Quiet receivers discard events. Do not replay the warning when
        // the same player reopens the channel during the countdown.
        var update=AlienLink.TakeReport(listener.CenterPosition,out double end,out var point);
        if(!listening){bulletin=HuntNotice.None;return;}
        if(update!=HuntNotice.None)
        {
            if(liveNotice is HuntNotice.AssaultWarning or HuntNotice.AssaultStarted)Stop();
            bulletin=update;
            deadline=end;
            site=point;
        }
        if(now>=deadline)
        {
            bulletin=HuntNotice.None;
            if(liveNotice==HuntNotice.AssaultWarning)Stop();
        }
        else if(liveNotice==HuntNotice.AssaultWarning && leadSeconds!=(int)Math.Ceiling(deadline-now))
            message=AssaultWarning();
    }

    private string AssaultWarning()
    {
        leadSeconds=(int)Math.Ceiling(deadline-Titan.SurfaceTime);
        return $"Assault in {leadSeconds} s  •  Base at X {site.x:F0}, Z {site.z:F0}\n"+
            "Be within 100 m when the attack starts to qualify for the reward.\n"+
            "Retract the bridge, load the turrets and watch the sky.";
    }

    private bool ReportAssault()
    {
        if(bulletin<HuntNotice.AssaultWarning)return false;
        liveNotice=bulletin;
        bulletin=HuntNotice.None;
        string caption=liveNotice switch
        {
            HuntNotice.AssaultWarning=>AssaultWarning(),
            HuntNotice.AssaultStarted=>"Clear the assault in five minutes. Keep a defender alive at the base.\n"+
                "Starting defenders alive within 100 m at the end split 2,000 credits.",
            HuntNotice.AssaultWon=>"You held the base! Defenders share 2,000 credits. Keep a card ready to collect.\n"+
                "One day free of new patrols. Surveys can still draw hunters.",
            _=>"We lost the perimeter. No payout this time.\n"+
                "Keep a defender within 100 m until the last attacker falls."
        };
        Play(liveNotice.ToString(),caption);
        nextLesson=Titan.SurfaceTime+60;
        return true;
    }

    private bool ReportTactics(Human listener)
    {
        if(bulletin==HuntNotice.Retreat)
        {
            bulletin=HuntNotice.None;
            if((history & RetreatExplained)==0)
            {
                Remember(RetreatExplained);
                Play("HuntRetreat","They're pulling back. Let them go.\nBreak sight and keep quiet for about 30 seconds to shake a patrol.");
                nextLesson=Titan.SurfaceTime+60;
                return true;
            }
        }

        // Leave room for landing, first contact and active mission calls.
        if(readyTime<45 || Titan.SurfaceTime<nextLesson || AlienDirector.Nearby)return false;
        if((history & NoiseExplained)==0)
        {
            Remember(NoiseExplained);
            Play("HuntQuiet","A passing patrol may leave you alone. Drills and gunfire draw attention.\n"+
                "A sealed room hides footsteps. Strong winds mask movement and machinery.");
            nextLesson=Titan.SurfaceTime+60;
            return true;
        }
        if((history & BridgeExplained)!=0 || Titan.SurfaceTime<nextBridgeCheck)return false;
        nextBridgeCheck=Titan.SurfaceTime+4;
        // Only check the cells around a player until their first crossing.
        // A retracted or still-moving deck does not count.
        for(int y=-1;y<=0;y++)
        for(int x=-1;x<=1;x++)
        for(int z=-1;z<=1;z++)
        {
            var cell=GridController.World.GetCell(new WorldGrid(listener.CenterPosition+new Vector3(x*2,y*2,z*2)));
            if(cell==null)continue;
            foreach(var part in cell.AllStructures)
                if(part is AccessBridge && AlienTerrain.Footing(part))
                {
                    Remember(BridgeExplained);
                    Play("HuntBridge","Hunters can follow you across an extended access bridge.\n"+
                        "Retract it behind you. Cover the far end with a turret.");
                    return true;
                }
        }
        return false;
    }
}
