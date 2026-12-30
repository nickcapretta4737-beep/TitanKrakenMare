using System;
using UnityEngine;

namespace KrakenMare;

internal static partial class MissionBoard
{
    private static bool special;
    private static int pressedBeam;
    private static GUIStyle beamValue,beamText;

    private static string TimeToCharge(double remaining,double watts)
    {
        if(watts<=0)return "—";
        double minutes=Math.Ceiling(remaining*60_000d/watts);
        if(minutes<60)return $"{minutes:0} min";
        return $"{Math.Floor(minutes/60):0} h {minutes%60:00} min";
    }

    private static void Dial(float x,string label,int target,float current,bool linked)
    {
        Fill(new Rect(x,282,348,46),stripe);
        TrackerLine(new Rect(x+12,282,190,46),$"{label}   {target}° ±{WayfarerState.Tolerance}°",eyebrow,Paper);
        bool aligned=Math.Abs(current-target)<=WayfarerState.Tolerance;
        string reading=linked ? $"Now   {current:0.0}°" : "—";
        TrackerLine(new Rect(x+205,282,140,46),reading,button,!linked?muted:aligned?Mint:Gold);
    }

    private static void WayfarerPanel(MissionState state)
    {
        beamValue??=new GUIStyle(heading){fontSize=21,wordWrap=false,clipping=TextClipping.Clip};
        beamText??=new GUIStyle(beamValue){fontSize=16,fontStyle=FontStyle.Normal};
        var link=state.Link;
        // Read the final electricity tick and its automatic unlink together.
        // Release the meter before drawing or sending any new commands.
        bool done,armed,paid;
        double charge,watts;
        float horizontal,vertical;
        string status;
        lock(link)
        {
            done=link.Complete; armed=link.Armed; paid=link.Paid;
            charge=link.KWh; watts=link.Watts;
            horizontal=link.Horizontal; vertical=link.Vertical; status=link.Status;
        }
        const double goal=WayfarerState.Target;
        // The last fraction of a Wh must never look like a finished transfer.
        double shown=done ? goal : Math.Min(goal-.001,Math.Floor(charge*1000)/1000);
        TrackerLine(new Rect(26,57,466,38),"Power for the Wayfarer",heading,Paper);
        Fill(new Rect(504,60,230,32),Slate);
        TrackerLine(new Rect(504,60,230,32),$"{(paid?"Awarded":"Crew reward")}   {WayfarerState.Reward:N0} cr",prompt,Gold);
        TrackerLine(new Rect(26,96,708,24),done
            ? "The Wayfarer can keep her crew alive through the reactor repairs."
            : "Our mothership’s reactor is damaged. Beam power to keep her life support online.",beamText,Paper);
        TrackerLine(new Rect(26,120,708,22),"Optional   •   Uses no mission slots   •   Story and contracts stay active",eyebrow,Mint);

        Fill(new Rect(26,155,708,86),stripe);
        Text(new Rect(40,162,240,22),"CHARGE RECEIVED",eyebrow,Mint);
        Text(new Rect(320,162,164,22),"BEAM POWER",eyebrow,Mint);
        Text(new Rect(502,162,218,22),"TIME LEFT AT THIS RATE",eyebrow,Mint);
        TrackerLine(new Rect(40,183,274,32),$"{shown:N3} / {goal:N3} kWh",beamValue,Paper);
        TrackerLine(new Rect(320,183,164,32),$"{watts:N0} W",beamValue,Paper);
        TrackerLine(new Rect(502,183,218,32),done?"Complete":TimeToCharge(goal-charge,watts),beamValue,Paper);
        Fill(new Rect(42,222,676,6),Slate);
        if(charge>0)Fill(new Rect(42,222,676*Mathf.Clamp01((float)(charge/goal)),6),Mint);

        if(done)
        {
            TrackerLine(new Rect(26,272,708,36),"Transmission complete",heading,Mint);
            TrackerLine(new Rect(26,317,708,32),"The link closed automatically. The dish is free for other work.",beamText,Paper);
            TrackerLine(new Rect(26,349,708,32),paid?"Orbital Control has issued the crew reward.":
                "Orbital Control is processing the crew reward.",beamText,Paper);
        }
        else
        {
            TrackerLine(new Rect(26,249,708,26),
                $"Power a satellite dish within {WayfarerState.Range} m of this computer. Set the dials as shown.",beamText,Paper);
            Dial(26,"Horizontal",WayfarerState.H,horizontal,armed);
            Dial(386,"Vertical",WayfarerState.V,vertical,armed);
            TrackerLine(new Rect(26,336,708,26),"A medium dish takes 5 hours at 7,500 W. Lower settings take longer.",beamText,Paper);
            TrackerLine(new Rect(26,364,708,28),"Don’t drain the base batteries. Leave enough power for life support and heating.",beamText,Gold);
            TrackerLine(new Rect(26,402,708,32),status,beamText,watts>0?Mint:Paper);

            // Another player may link or pause while the operator holds the button.
            int action=armed ? WayfarerState.Disconnect : WayfarerState.Connect;
            if(Event.current.type==EventType.MouseDown)
            {
                pressedRevision=state.Serial;
                pressedBeam=action;
            }
            if(Key(new Rect(26,456,348,48),armed?"Pause & unlink":"Link nearest dish",true) &&
                pressedRevision==state.Serial && pressedBeam==action)Send(action);
        }
        if(Key(new Rect(386,456,348,48),"Back to missions",done))special=false;
    }
}
