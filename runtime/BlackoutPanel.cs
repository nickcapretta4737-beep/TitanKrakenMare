using System;
using Assets.Scripts;
using Assets.Scripts.Inventory;
using UnityEngine;
using B=KrakenMare.BlackoutState;

namespace KrakenMare;

internal static partial class MissionBoard
{
    private static int pressedBlackout=-1;
    private static GUIStyle operationText;
    private static readonly string[] steps={
        "Operation Blackout","Something Beneath Us","The Hive","Orbital Confirmation",
        "Project Blackout","Final Preparations","Hold the Line","Fire From Below","Ground Zero","Sector quiet"
    };
    private static void BlackoutPanel(MissionState state)
    {
        operationText??=new GUIStyle(heading){fontSize=16,fontStyle=FontStyle.Normal,wordWrap=false,clipping=TextClipping.Clip};
        var b=state.Blackout;
        int stage=b.Stage;
        bool open=Blackout.Open(state);
        bool done=stage==B.Done;
        int number=Math.Min(8,stage);
        string title=steps[stage];
        string detail=stage switch{
            B.Locked=>"A second pulse is answering the one on the Pelagos recorder.",
            B.Listen=>"Place two Seismic Sensors within 100 m of this computer, at least 12 m apart.",
            B.Hive=>"Place a Titan Survey Beacon within 24 m of the nest and press Start Scan.",
            B.Confirm=>"Switch on a satellite dish and point it at the Wayfarer. A small dish works.",
            B.Build=>"Build a Blackout Silo within 100 m of this computer. Keep it 60 m from the nest.",
            B.Charge=>"Hold four steel sheets in one hand to fabricate the missile inside the silo.",
            B.Hold=>"Prepare for three minutes of attacks. Keep a defender within 45 m of the silo.",
            B.Fire=>b.Flying?"Doors open. Track the missile from the platform.":"The sequence is complete. Check the airspace and authorize launch.",
            B.Inspect=>"Approach within 6 m of the broken shell to retrieve the Hive Heart.",
            _=>"Patrols are permanently reduced within 185 m of this destroyed nest."
        };
        string hint=stage switch{
            B.Locked when !state.Expedition.CaseSolved=>"Recover all four records in Archive. This operation opens at story mission 60.",
            B.Locked when !open=>"Archive decoded. Reach story mission 60 to unlock the seismic survey.",
            B.Locked=>"Hunt three nests independently of the campaign. Each pays 5,000 credits.",
            B.Listen=>"Buy both kits in Store. Wire 50 W to each floor connector and switch them on.",
            B.Hive=>"Stay within 45 m and protect the dish for 45 seconds. The signal attracts hunters.",
            B.Confirm=>"Aim for 120° horizontal and 40° vertical. Allow up to 2° of error on each dial.",
            B.Build=>"Buy the kit in Store. Reserve three cells vertically under open sky. Switch on 2 kW.",
            B.Charge=>"Keep the silo powered for 60 seconds. Defence begins only on your command.",
            B.Hold=>"Power loss pauses the timer. If the silo is destroyed, rebuild and reload.",
            B.Fire=>"Only the confirmed nest is targeted. Personnel and buildings remain safe.",
            B.Inspect=>"Keep a hand free. With both hands full, look by your feet for the heart.",
            _=>"Hold the heart with alien organic material to study it in Bio lab."
        };
        string label=stage switch{
            B.Locked when open=>"Begin operation",
            B.Listen=>"Triangulate",
            B.Confirm=>"Confirm via Wayfarer",
            B.Build=>"Link nearest silo",
            B.Charge when b.Seconds==0=>"Fabricate  /  4 steel sheets",
            B.Hold when b.Seconds==0=>"Begin defence",
            B.Fire when !b.Flying=>"Launch at "+Blackout.Names[b.Sector],
            B.Done when b.Sector<B.Sectors-1=>"Locate next nest",
            _=>null
        };

        TrackerLine(new Rect(26,106,462,37),title,heading,Paper);
        TrackerLine(new Rect(496,108,238,34),stage==0?"SPECIAL OPERATION":
            $"BLACKOUT     /     {number:00}    OF    08",eyebrow,Gold);
        for(int i=0;i<8;i++)Fill(new Rect(26+i*89,150,85,4),i<number-1||done?Mint:i==number-1?Gold:Slate);
        Fill(new Rect(26,170,708,84),stripe);
        TrackerLine(new Rect(42,179,675,30),detail,operationText,Paper);
        TrackerLine(new Rect(42,210,675,30),hint,operationText,Mint);

        bool located=stage>=B.Hive;
        string address=!located?"Unknown signal":$"{Blackout.Names[b.Sector]}     X {b.Nest.x:0}   Z {b.Nest.z:0}";
        int duration=stage switch {B.Hive=>B.ScanTime,B.Charge=>B.ChargeTime,B.Hold=>B.DefenceTime,
            B.Fire when b.Flying=>B.FlightTime,_=>0};
        float progress=b.Flying?Mathf.Clamp((float)(Titan.SurfaceTime-b.Launch),0,duration):b.Seconds;
        TrackerLine(new Rect(26,267,350,24),"SEISMIC CONTACT",eyebrow,Gold);
        TrackerLine(new Rect(390,267,344,24),duration>0?"ELAPSED":"NESTS DESTROYED",eyebrow,Gold);
        TrackerLine(new Rect(26,293,350,34),address,operationText,Paper);
        TrackerLine(new Rect(390,293,344,34),duration>0?$"{(int)progress} / {duration} s":$"{b.Cleared} / {B.Sectors}",heading,Paper);
        Fill(new Rect(26,336,708,6),Slate);
        float ratio=duration>0?progress/duration:b.Cleared/(float)B.Sectors;
        if(ratio>0)Fill(new Rect(26,336,708*ratio,6),Mint);
        string note=b.Info.Length>0?b.Info:
            stage==B.Locked?"Mercer  /  Find out what stopped the drills.":"Operation restored. Follow the current objective.";
        TrackerLine(new Rect(26,359,708,34),note,operationText,Paper);
        TrackerLine(new Rect(26,398,708,31),done?"5,000 credits awarded to the crew":
            "Crew reward    5,000 cr     /     No campaign slot required",eyebrow,Mint);
        if(label==null)return;
        int code=Blackout.FirstAction+b.Stage;
        var area=new Rect(26,449,345,48);
        if(Event.current.type==EventType.MouseDown && area.Contains(Event.current.mousePosition)){
            pressedRevision=state.Serial;
            pressedBlackout=code;
        }
        if(Key(area,label,true) && pressedRevision==state.Serial && pressedBlackout==code){
            pressedBlackout=-1;
            Send(code);
        }
    }
}

internal static partial class Blackout
{
    internal static void Show()
    {
        if(Event.current.type!=EventType.Repaint || MissionControl.State?.Blackout is not {} b ||
           b.Stage is not (B.Hive or B.Charge or B.Hold or B.Fire or B.Inspect) ||
           Cursor.visible || !InventoryManager.ShowUi || AlienArms.Scoped || CameraController.CinematicMode)return;
        var player=InventoryManager.ParentHuman;
        if(!player || player.IsDead)return;
        double time=Titan.SurfaceTime;
        if(hud==null || time>=hudAt || hudAt>time+.3){
            hudAt=time+.25;
            if(b.Stage is B.Hive or B.Inspect){
                Vector3 v=b.Nest-player.Position;
                int bearing=(Mathf.RoundToInt(Mathf.Atan2(v.x,v.z)*Mathf.Rad2Deg)+360)%360;
                string destination=b.Stage==B.Hive?"NEST":"GROUND ZERO";
                string action=b.Stage==B.Inspect?"Approach within 6 m":b.Recording?$"Scan   {b.Seconds} / 45 s":"Place survey beacon";
                hud=$"{destination}     {v.magnitude:0} m     {Front.Compass(bearing)} {bearing:000}°      /      {action}";
            }else{
                hud=b.Stage switch{
                    B.Charge=>b.Seconds==0?null:$"SILO   /   Fabricating     {b.Seconds} / 60 s",
                    B.Hold=>b.Seconds==0?null:$"HOLD THE LINE     /     {B.DefenceTime-b.Seconds} s     /     {(player.Position-b.Base).magnitude:0} m to silo",
                    _=>!b.Flying?"BLACKOUT     /     Authorize launch at the mission computer":
                        $"BLACKOUT     /     Impact in {Math.Max(0,Math.Ceiling(B.FlightTime-time+b.Launch))} s"
                };
                if(hud==null)hud="";
            }
        }
        if(!string.IsNullOrEmpty(hud))GUI.Box(new Rect(Screen.width*.5f-180,Screen.height*.24f,360,27),hud);
    }
}

