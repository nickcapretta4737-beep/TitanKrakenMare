using UnityEngine;

namespace KrakenMare;

internal sealed partial class MissionRadio
{
    private const int WayfarerIntro=4096, WayfarerWarning=8192, WayfarerHalf=16384, WayfarerFull=32768;
    private bool trackingWayfarer, beforeHalf;
    private int liveWayfarer;
    private float wayfarerGap;

    // Capture the first host reading even if another call is playing. A late
    // arrival still needs the safety instructions while the link is available,
    // but should only hear milestones the crew reaches while they're listening.
    private void ObserveWayfarer(MissionState mission)
    {
        if (mission==null || mission.StoryJob==0) trackingWayfarer=false;
        else if (!trackingWayfarer && !mission.Link.Complete)
        {
            trackingWayfarer=true;
            beforeHalf=mission.Link.KWh<WayfarerState.Target*.5;
        }
    }

    private bool ReportWayfarer(WayfarerState link)
    {
        if (link.Complete)
        {
            if ((history & WayfarerFull)!=0) return false;
            liveWayfarer=WayfarerFull;
            Play("WayfarerFull","That's it. The Wayfarer's at full charge. I've closed the link. The entire flight deck's on its feet for you, Blackwater.");
        }
        else if ((history & WayfarerIntro)==0)
        {
            liveWayfarer=WayfarerIntro;
            Play("Wayfarer","Blackwater, the Wayfarer's reactor is damaged. She's the ship that brought us here. I've sent the dish coordinates to your mission computer.");
        }
        else if ((history & WayfarerWarning)==0)
        {
            if (Time.unscaledTime<wayfarerGap) return true;
            liveWayfarer=WayfarerWarning;
            Play("WayfarerSafety","Listen, don't drain your batteries trying to charge the mothership. Keep the air and the heaters running. We can wait.");
        }
        else if (beforeHalf && (history & WayfarerHalf)==0 && link.KWh>=WayfarerState.Target*.5)
        {
            liveWayfarer=WayfarerHalf;
            Play("WayfarerHalf","Halfway there, Blackwater. They've just switched the lights back on in the mess. First hot meal in days.");
        }
        else return false;
        return true;
    }
}
