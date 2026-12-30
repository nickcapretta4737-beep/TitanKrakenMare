using System;
using Assets.Scripts;

namespace KrakenMare;

internal static partial class MissionControl
{
    // The host advances the offer sheet on Titan's saved orbital clock.
    // Accepted job IDs are independent of the current page and its bitmask.
    private static double Period => 2d*(OrbitalSimulation.System.DayLengthSeconds is >0 and var day ? day : 1200);
    internal static string RefreshIn(MissionState s)
    {
        int left=(int)Math.Max(0,Math.Ceiling((s.Rotation+1d)*Period-Titan.SurfaceTime));
        return $"{left/60}:{left%60:00}";
    }

    private static bool RefreshOffers(MissionState s)
    {
        int rotation=(int)Math.Min(int.MaxValue,Math.Floor(Titan.SurfaceTime/Period));
        if(rotation==s.Rotation)return false;
        s.Rotation=rotation;
        s.Claimed=0;
        MarkHeldOffers(s);
        s.Serial++;
        return true;
    }

    internal static void MarkHeldOffers(MissionState s)
    {
        for(int i=0;i<12;i++)
            if(Array.IndexOf(s.Extras,Offer(s.Seed,s.Rotation,i))>=0)s.Claimed|=1<<i;
    }

    internal static int SlotCount(MissionState s)
    {
        int n=s.StoryJob!=LastWatch && s.StoryStage!=Ready ? 1:0;
        foreach(int id in s.Extras)if(id>=0)n++;
        return n;
    }

    internal static bool SiteBusy(MissionState s,int id)
    {
        string site=Jobs[id].SiteAddress;
        if(site==null)return false;
        // A paused story dish cannot record. Check again on story resume
        // so that only one active job can ever claim a recording here.
        if(s.StoryStage!=Ready && Jobs[s.StoryJob].SiteAddress==site)return true;
        foreach(int other in s.Extras)
            if(other>=0 && Jobs[other].SiteAddress==site)return true;
        return false;
    }

    private static void RosterAction(MissionState s,int action)
    {
        if(s.StoryJob==0 || RefreshOffers(s))return;
        if(action<=21){
            int index=action-10,mask=1<<index;
            if(SlotCount(s)>=3 || (s.Claimed&mask)!=0)return;
            int job=Offer(s.Seed,s.Rotation,index);
            int slot=Array.IndexOf(s.Extras,-1);
            if(slot<0 || Array.IndexOf(s.Extras,job)>=0 || SiteBusy(s,job))return;
            s.Claimed|=mask;
            s.Extras[slot]=job;
            s.Parked[slot+1]=new MissionState {Job=job,Stage=Work,Start=Titan.SurfaceTime,
                Note="Contract accepted."};
            s.Debrief=0;
            s.Serial++;
            return;
        }
        if(s.Stage is Incoming or Loading or Outgoing)return;
        if(action==28)s.Track(0);
        else if(action<=24)s.Track(action-21);
        else ReleaseExtra(s,action-25,null);
    }

    private static void ReleaseExtra(MissionState s,int index,string paid)
    {
        if((uint)index>=3 || s.Extras[index]<0)return;
        int id=s.Extras[index];
        if(s.Job==id)s.Track(0);
        s.Parked[index+1]=null;
        s.Extras[index]=-1;
        s.Serial++;
        if(paid==null){s.Debrief=0;return;}
        if(s.Stage==Work && !Final(s))return;
        s.Debrief=id+1;
        s.Start=Titan.SurfaceTime;
        string report=Debrief(id);
        if(report.Length+paid.Length>198)report=report.Substring(0,Math.Max(0,198-paid.Length))+"…";
        s.Note=report+"\n"+paid;
    }

    // Keep instruments collecting on their own sites while the crew tracks
    // a different delivery. An issued chip belongs only to its own survey.
    private static void PollRoster(MissionState s,float sea)
    {
        foreach(var other in s.Parked){
            if(other is not {Stage:Work})continue;
            if(other.Job==WaterJob)WaterProduction.Tick();
            if(Jobs[other.Job].Site is not {} site)continue;
            int revision=other.Serial;
            site.Tick(other,sea);
            if(other.Serial!=revision)s.Serial++;
        }
    }
}
