using System;
using Assets.Scripts;
using Assets.Scripts.Inventory;
using Assets.Scripts.UI;
using UnityEngine;

namespace KrakenMare;

internal static partial class MissionBoard
{
    private const float StormWidth=720f;
    private static readonly string[] categoryLabels={"","CATEGORY 1","CATEGORY 2","CATEGORY 3","CATEGORY 4","CATEGORY 5"};
    private static int lastSecond=-1,lastKind;
    private static string headline,clockText;
    private static GUIStyle stormType,riskStyle,categoryStyle;
    private static int nightSecond=-1;
    private static string nightClock;

    // The forecast is global. Distinguish a distant local cell from an
    // actual impact so a player on the far bank gets a useful warning.
    private static string Risk(in Front f,Vector3 p)=>f.Kind switch {
        1=>"Dust outflow followed by heavy rain",
        2=>"Wind has dropped   /   shed loads",
        3 when f.StormAge is >=103 and <188=>"Lull   /   stronger squall to follow",
        3 when f.StormAge>=188=>"Second squall   /   shelter loose gear",
        3=>"Two bands   /   stay under cover",
        4=>"Take cover or get near a rod",
        5=>"Whiteout   /   check suit charge",
        6=>"Low solar output   /   check reserves",
        7=>"Electrical blizzard   /   get indoors",
        8 when f.RainAt(p.x,p.z)<.01f=>"Dry here   /   watch the rain band",
        8=>"Local downpour   /   check suit charge",
        9=>"Flash flooding   /   seek high ground",
        10=>"Pits refill   /   stow loose gear now",
        11 when f.FunnelAt(p.x,p.y,p.z,out _,out float pull)>0 || pull>0=>"Funnel nearby   /   take solid cover",
        11=>"Avoid the funnel and outer rain bands",
        _=>"Seek cover"
    };

    private static void StormBanner()
    {
        if(Event.current.type!=EventType.Repaint || !InventoryManager.ShowUi || AlienArms.Scoped ||
           CameraController.CinematicMode || !Titan.Read(out var f) ||
           !MissionRadio.OnTitan(InventoryManager.ParentHuman))return;
        bool live=f.Mode==2;
        bool storm=live || f.Mode==1 && WeatherRelay.Live && f.Until<=30;
        int dawn=ForecastNetwork.NightResult;
        bool night=f.Night.Active || dawn>0 || f.Night.Warning && WeatherRelay.Live;
        if(!storm && !night)return;
        EnsureStyles();
        stormType??=new GUIStyle(eyebrow){fontSize=14,wordWrap=false,alignment=TextAnchor.MiddleLeft};
        riskStyle??=new GUIStyle(stormType){fontStyle=FontStyle.Normal,alignment=TextAnchor.MiddleCenter};
        categoryStyle??=new GUIStyle(stormType){fontSize=13,alignment=TextAnchor.MiddleCenter};
        float scale=Mathf.Min(Screen.width*.83f/StormWidth,Screen.height/960f);
        var old=GUI.matrix;
        var tint=GUI.color;
        int depth=GUI.depth;
        try{
            float height=storm && night ? 66f : 34f;
            float top=Screen.height*.078f;
            if(MissionControl.State is {Stage:1} s && MissionControl.NeedsScan(s))
                top=Mathf.Min(top,Screen.height*.18f-92f*Mathf.Min(Screen.width*.83f/590f,
                    Mathf.Clamp(Screen.height/1080f,.80f,1.5f)));
            scale=Mathf.Min(scale,top/height);
            if(scale<=0)return;
            float y=Mathf.Max(0,Mathf.Min(Screen.height*.028f,top-height*scale));
            GUI.matrix=Matrix4x4.TRS(new Vector3((Screen.width-StormWidth*scale)*.5f,y,0),Quaternion.identity,Vector3.one*scale);
            GUI.depth=-54;
            if(night){
                int left=(int)Math.Ceiling(f.Night.Active ? f.Night.Remaining : f.Night.Until);
                if(left!=nightSecond){
                    nightSecond=left;
                    nightClock=$"{left/60:00}:{left%60:00}";
                }
                string advice=dawn==2 ? "Survivors share 5,000 credits" : dawn==1 ? "The horizon is clear" :
                    !f.Night.Active ? "Incoming   /   charge your reserves" :
                    f.Night.Reception<.5f ? "Radio signal fading" : "Deep cold   /   hunters active";
                Color blue=dawn>0 ? Mint : new Color(.66f,.76f,1f);
                Banner(0,dawn>0 ? "LONG NIGHT ENDED" : "THE LONG NIGHT",advice,dawn>0 ? "" : nightClock,blue);
            }
            if(!storm)return;
            int second=(int)Math.Ceiling(live?f.Remaining:f.Until);
            string risk=live?Risk(f,InventoryManager.ParentHuman.CenterPosition):"Storm approaching   /   secure gear";
            if(headline==null || lastKind!=f.Kind){
                lastKind=f.Kind;
                headline=f.Name.ToUpperInvariant();
            }
            if(lastSecond!=second){
                lastSecond=second;
                clockText=$"{second/60:00}:{second%60:00}";
            }
            Color accent=f.Electric>.05f ? new Color(1f,.49f,.4f) : f.Snow>.05f ? new Color(.64f,.87f,1f) : Gold;
            Banner(night?32:0,headline,risk,clockText,accent,f.Category);
        }
        finally{GUI.depth=depth;GUI.color=tint;GUI.matrix=old;}
    }

    private static void Banner(float y,string title,string description,string time,Color accent,int category=0)
    {
        Fill(new Rect(0,y,StormWidth,30),new Color(Ink.r,Ink.g,Ink.b,.91f));
        Fill(new Rect(0,y,4,30),accent);
        // Keep both clocks aligned when the Long Night overlaps a front.
        // The category always belongs to the storm, never to the night.
        bool ranked=category is >=1 and <=5;
        if(ranked){
            Fill(new Rect(12,y+4,103,22),category==5?new Color(1f,.49f,.4f):accent);
            TrackerLine(new Rect(12,y+4,103,22),categoryLabels[category],categoryStyle,Ink);
        }
        float start=ranked?124:14;
        TrackerLine(new Rect(start,y+2,342-start,26),title,stormType,accent);
        TrackerLine(new Rect(346,y+2,305,26),description,riskStyle,Paper);
        TrackerLine(new Rect(661,y+2,56,26),time,stormType,Mint);
    }
}
