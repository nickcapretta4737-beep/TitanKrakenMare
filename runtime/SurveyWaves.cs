using System;
using Assets.Scripts;
using Assets.Scripts.Networking;
using UnityEngine;

namespace KrakenMare;

internal static partial class AlienDirector
{
    private const float DefendRange=45f;

    private static int LiveRoom()
    {
        int room=AlienRules.Capacity;
        foreach(var h in animals)if(h is {Health:>0})room--;
        return Math.Max(0,room);
    }

    private static bool Broadcasting(MissionState task) =>
        task is {Stage:1,Recording:true,Scanner:>0,Chip:0};

    private static bool SurveyActive()
    {
        var host=MissionControl.Host;
        if(host==null)return false;
        if(Blackout.Signal.HasValue || Broadcasting(host))return true;
        foreach(var task in host.Parked)if(Broadcasting(task))return true;
        return false;
    }

    // Resolve the live roster on the host. Tracking another contract moves
    // tasks between objects, and a paused or finished dish falls silent.
    private static Vector3? SignalNear(Vector3 feet)
    {
        var host=MissionControl.Host;
        if(host==null)return null;
        float best=90f*90f;
        Vector3? signal=null;
        if(Blackout.Signal is Vector3 point && (point-feet).sqrMagnitude<best)
        {signal=point;best=(point-feet).sqrMagnitude;}
        void Consider(MissionState task)
        {
            if(!Broadcasting(task))return;
            float d=(task.Anchor-feet).sqrMagnitude;
            if(d>=best)return;
            best=d;
            signal=task.Anchor;
        }
        Consider(host);
        foreach(var task in host.Parked)Consider(task);
        return signal;
    }

    // Leave room for a second approach and for other instruments operating
    // at the same time. Never evict an existing animal or body to make room.
    private static int WaveSize()
    {
        int empty=0;
        for(int i=Width;i<AlienRules.FlyerSlot;i++)if(animals[i]==null)empty++;
        int free=Math.Min(empty,LiveRoom());
        if(free<2)return free;
        var host=MissionControl.Host;
        int pending=Broadcasting(host) ? 2-host.Waves : 0;
        foreach(var task in host.Parked)if(Broadcasting(task))pending+=2-task.Waves;
        return free>pending ? 2 : 1;
    }

    // Called once by the host's mission poll after the physical beacon has
    // passed its power, placement and progress checks. Wildlife failures must
    // never interrupt the recording or take the mission computer offline.
    internal static void ScanPulse(MissionState task,int duration,float sea)
    {
        try{
            if(activeWindow<0 || AssaultReserved || !GameManager.RunSimulation || NetworkManager.IsClient || MissionControl.Host==null ||
               !ReferenceEquals(world,OrbitalSimulation.System) || !Broadcasting(task))return;
            int wave=AlienRules.ScanWave(task.Scanned,duration,task.Waves);
            if(wave==0)return;
            int size=WaveSize();
            if(size==0)return;
            GatherListeners(sea);
            if(!Closest(task.Anchor,DefendRange))return;
            int placed=WaveSites(task,sea,size);
            if(placed==0)return;
            int n=0;
            for(int i=Width;i<AlienRules.FlyerSlot && n<placed;i++){
                if(animals[i]!=null)continue;
                var feet=sites[n++];
                Vector3 facing=task.Anchor-feet;
                facing.y=0f;
                facing.Normalize();
                animals[i]=new AlienHunter(AlienRules.Stalker,NextSerial(),feet,facing,previous,AlienRules.Rank(i)){
                    AlertUntil=previous+12d
                };
                positions[i]=feet;
                directions[i]=facing;
            }
            task.Waves=wave;
            lastWindow=activeWindow;
            nextHunt=previous+AlienRules.Interval(WorldManager.Seed,activeWindow);
            replication=0;
        }catch(Exception ex){Warn(ex);}
    }

    private static int WaveSites(MissionState task,float sea,int size)
    {
        int found=0;
        var anchor=task.Anchor;
        int seed=WorldManager.Seed;
        int bearing=AlienRules.Roll(seed,task.Job,task.Scanned)%360;
        // Retry on a later recording tick if a headland, flood or shelter
        // blocks the approach. A patrol over the water is never a fallback.
        for(int n=0;n<16 && found<size;n++){
            int roll=AlienRules.Roll(seed,task.Job,task.Scanned*17+n);
            var direction=Quaternion.Euler(0f,bearing+45f*n,0f)*Vector3.forward;
            float distance=(n<8 ? 31f : 26f)+roll%12;
            var origin=anchor+direction*distance+Vector3.up*20f;
            if(!AlienTerrain.Ground(origin,40f,sea,out var feet,out var part) || part ||
               Closest(feet,AlienRules.HuntClearance) ||
               (found!=0 && (feet-sites[0]).sqrMagnitude<9f) ||
               !AlienTerrain.SpawnSite(feet,AlienRules.Stalker,anchor,sea,false) ||
               AlienTerrain.RetractedBetween(feet,anchor))continue;
            bool crowded=false;
            foreach(var h in animals)if(h!=null && (feet-h.Feet).sqrMagnitude<4f){crowded=true;break;}
            if(!crowded)sites[found++]=feet;
        }
        return found;
    }
}
