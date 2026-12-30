using System;
using UnityEngine;

namespace KrakenMare;

internal static partial class MissionBoard
{
    private static readonly string[] wings={"Wayfarer","Archive","Pelagos","Bio lab","Blackout"};
    private static readonly string[] tapes={
        "02:41   /   RELAY 6   •   HEADER RECOVERED\n\nA pulse every eight seconds. The operator cut power to the drill at 02:36. Five minutes later the seismograph was still tracing the same pulse. A hand-written note on the casing reads “Check the incubator.”",
        "02:58   /   ELLIS   •   MEDICAL LOG\n\nWe warmed a piece of the hunter tissue. It started beating. I put my hand on the floor and felt the same beat coming back through the rock. I think something down there heard us.",
        "03:17   /   GALE WATCH   •   REMOTE FEED\nAn animal breaches the inner gate. The relay fails.",
        "03:24   /   ELLIS   •   LAST TRANSMISSION\n\nI shut the incubator down. Too late. The sonar picked up three chambers under the ridge, and now they're all awake. If you get this, take a seismic sensor up there. Find the one that's still answering."};
    private static int wing,file;
    private static float filmStart;
    private static GUIStyle journal,caption;
    internal static void ResetArchive(){wing=file=branch=studySlot=0;filmStart=0;}
    private static void ExpeditionPanel(MissionState state)
    {
        journal??=new GUIStyle(copy){fontSize=16,clipping=TextClipping.Clip};
        caption??=new GUIStyle(eyebrow){fontSize=14,fontStyle=FontStyle.Normal};
        for(int i=0;i<wings.Length;i++){
            if(Key(new Rect(26+i*143,58,136,32),wings[i],wing==i)){wing=i;confirm=0;filmStart=Time.unscaledTime;return;}
        }
        if(wing==0){
            // Preserve the original panel's hit boxes, including on scaled displays.
            GUI.BeginGroup(new Rect(0,38,760,522));
            try{WayfarerPanel(state);}finally{GUI.EndGroup();}
            return;
        }
        if(wing==4){BlackoutPanel(state);return;}
        var e=state.Expedition;
        if(wing==3)LabPanel(e);
        else if(wing==2)DivePanel(e);
        else ArchivePanel(e);
        Fill(new Rect(26,502,708,38),Slate);
        TrackerLine(new Rect(39,502,682,38),e.Notice.Length==0?"Shared crew project    /    No contract slot required":e.Notice,caption,Mint);
    }
    private static void DivePanel(ExpeditionState e)
    {
        TrackerLine(new Rect(26,103,708,40),"Pelagos   /   Below the ice",heading,Paper);
        Fill(new Rect(26,151,708,73),stripe);
        TrackerLine(new Rect(40,158,680,28),$"SUBMERGED LAB     •     X {Abyss.LabX}    Z {Abyss.LabZ}    /    Deck Y 12",eyebrow,Gold);
        TrackerLine(new Rect(40,185,680,30),e.ReadFile(3)?"Recorder archived":e.LabVisited?"Lab reached    /    Return the recorder to the terminal":
            "Salvage the flight recorder from the orange locker on the north wall.",caption,Mint);
        Text(new Rect(28,243,700,157),
            "Order a Pelagos Pressure Suit, Floodlight Helmet and Manta One from the store. Check air, propellant and battery before going under. The Manta is a wearable wet sub. You still need a sealed suit.\n\n"+
            "Use the sonar to find the lab. If the recorder is missing, wait 90 seconds by the locker with a tablet and one empty hand to recover its backup.",journal,Paper);
        if(Key(new Rect(26,425,344,49),"Open archive")){file=3;wing=1;}
        if(Key(new Rect(382,425,352,49),e.Search?"Upload recorder":"Enable recovery",true))Send(160);
    }
    private static void ArchivePanel(ExpeditionState e)
    {
        TrackerLine(new Rect(26,100,708,40),"Blackwater   /   The last watch",heading,Paper);
        for(int i=0;i<4;i++){
            float y=151+i*61;
            if(Key(new Rect(26,y,213,54),(e.ReadFile(i)?"✓   ":"0"+(i+1)+"   ")+Expeditions.Titles[i],i==file)){
                file=i;filmStart=Time.unscaledTime;
            }
        }
        Fill(new Rect(251,151,483,237),stripe);
        if(e.ReadFile(file)){
            if(file==2)GateCamera();
            Text(new Rect(265,file==2?319:161,456,file==2?69:221),tapes[file],journal,Paper);
        }else{
            var at=file==3?$"Pelagos   /   X {Abyss.LabX}, Z {Abyss.LabZ}":
                $"{SitesPlan.Locations[file].Name}   /   X {SitesPlan.Locations[file].X}, Z {SitesPlan.Locations[file].Z}";
            TrackerLine(new Rect(265,165,450,32),at,eyebrow,Gold);
            Text(new Rect(265,207,449,175),file==3?
                "Dive to the sunken laboratory and take the Pelagos Recorder from its marked locker. Bring it back in your pack. See the Pelagos tab for diving instructions.":
                "Enable recovery below. Approach within 14 m of the site with a tablet in one hand and the other empty. The tablet copies the record to a chip.\n\nBring the chip back in your hand and upload it here.",journal,Paper);
        }
        TrackerLine(new Rect(26,394,708,39),e.CaseSolved?"Three chambers confirmed. Operation Blackout opens at story mission 060.":
            "Recover all four records to locate the nest network.",caption,Mint);
        if(e.CaseSolved){
            if(Key(new Rect(26,438,345,48),"View Operation Blackout",true))wing=4;
        }else if(Key(new Rect(26,438,345,48),e.Search?"Upload evidence":"Enable recovery",true))Send(160);
        if(file==2 && e.ReadFile(2)){
            if(Key(new Rect(386,438,348,48),"Rewind camera"))filmStart=Time.unscaledTime;
        }else if(file is 1 or 3 && e.ReadFile(file)){
            if(Key(new Rect(386,438,348,48),MissionRadio.Listening(file)?"Stop playback":"Play recording"))MissionRadio.Listen(file);
        }else if(file==3 && !e.ReadFile(3)){
            if(Key(new Rect(386,438,348,48),"Diving instructions"))wing=2;
        }
    }

    // Eight-second security loop. Reconstruct a damaged low-bandwidth feed
    // from silhouettes. No render camera, scene objects or network traffic.
    private static void GateCamera()
    {
        if(Event.current.type!=EventType.Repaint)return;
        float t=(Time.unscaledTime-filmStart)%8f;
        GUI.BeginGroup(new Rect(264,160,456,152));
        try{
            Color iron=new(.19f,.31f,.31f),wash=new(.42f,.58f,.54f),dark=new(.045f,.101f,.106f);
            void Box(float x,float y,float w,float h,Color c)=>Fill(new Rect(x,y,w,h),c);
            void Stick(float x,float y,float dx,float dy,float w,Color c){
                var m=GUI.matrix;
                GUIUtility.RotateAroundPivot(Mathf.Atan2(dy,dx)*Mathf.Rad2Deg,new Vector2(x,y));
                Box(x,y-w*.5f,Mathf.Sqrt(dx*dx+dy*dy),w,c);
                GUI.matrix=m;
            }
            Box(0,0,456,152,iron);
            Box(0,100,456,55,wash);
            for(int i=0;i<9;i++){
                Box(i*58,0,4,100,dark);
                Stick(i*58,100,(i-4)*16,54,2,iron);
            }
            Box(119,19,142,87,dark);
            Box(124,24,132,79,wash);
            float shift=44*Mathf.SmoothStep(0,1,(t-2.2f)*2);
            Box(125-shift,25,64,77,iron);
            Box(191+shift,25,64,77,iron);
            Box(182,13,15,4,t<2 || (int)(t*5)%2==0?Mint:Gold);
            float x=185+Mathf.SmoothStep(0,1,(t-3.4f)/3)*305;
            float rise=Mathf.SmoothStep(0,1,(t-2.5f)*1.7f);
            if(rise>0){
                float y=108-rise*27+Mathf.Sin(18*t)*3;
                Stick(x-20,y+6,37,-12,16,dark);
                Stick(x+11,y-5,21,5,11,dark);
                for(int j=0;j<4;j++){
                    float foot=Mathf.Sin(18*t+j*3)*10, hip=x-16+j*11;
                    Stick(hip,y,foot-5,13,5,dark);
                    Stick(hip+foot-5,y+13,9,12,3,dark);
                }
                Box(x+26,y-3,4,3,Mint);
            }
            for(int j=0;j<152;j+=4)Box(0,j,456,1,new Color(0,0,0,.22f));
            if(t>6.6f)Box(0,0,456,152,dark);
            TrackerLine(new Rect(12,5,380,21),t>6.6f?"LINK LOST":$"CAM 04    /    INNER GATE     03:17:0{(int)t}",eyebrow,Paper);
        }finally{GUI.EndGroup();}
    }
}
