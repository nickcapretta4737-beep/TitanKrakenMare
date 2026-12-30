using System;
using System.IO;
using Assets.Scripts;
using Assets.Scripts.Inventory;
using Assets.Scripts.Objects.Entities;
using Assets.Scripts.UI;
using Assets.Scripts.Util;
using UnityEngine;
using Object=UnityEngine.Object;

namespace KrakenMare;

internal static partial class MissionBoard
{
    internal static bool MapOpen {get;private set;}
    private const float Edge=2048, ChartSize=576, MapX=76, MapY=86;
    private static readonly Rect Plan=new(MapX,MapY,ChartSize,ChartSize);
    private static readonly string[] mixes={"Iron 70%   /   Silicon 30%","Copper 70%   /   Silver 30%",
        "Lead 70%   /   Gold 26%   /   Uranium 4%","Cobalt 60%   /   Nickel 40%"};
    private static readonly Color32[] geology={new(214,93,22,255),new(43,166,125,255),new(120,102,192,255),new(38,109,220,255)};
    private static Texture2D terrain,cover,geologyMap,buildings;
    private static Color32[] fogPixels,structures;
    private static int explored=-1,built=-1,visibleCells;
    private static bool strata,dragging,facilities=true;
    private static Vector2 centre;
    private static Vector2 lastProbe;
    private static int lastMix=-1;
    private static float span=256;
    private static GUIStyle coordinate,mapCaption;

    internal static void DisposeChart()
    {
        ChartShortcut.Reset();
        if(MapOpen)Reset();
        ChartBuildings.Reset();
        if(terrain)Object.Destroy(terrain);
        if(cover)Object.Destroy(cover);
        if(geologyMap)Object.Destroy(geologyMap);
        if(buildings)Object.Destroy(buildings);
        terrain=cover=geologyMap=buildings=null;
        structures=fogPixels=null;
        built=explored=-1;
        lastMix=-1;
        strata=dragging=false;facilities=true;span=256;
    }

    // Only load the maps when first opened. The two 256-wide overlays
    // deliberately use point sampling so a pixel never leaks across fog.
    private static Texture2D Layer(int size)=>new Texture2D(size,size,TextureFormat.RGBA32,false){
        filterMode=FilterMode.Point,wrapMode=TextureWrapMode.Clamp,hideFlags=HideFlags.HideAndDontSave
    };
    private static Texture2D ChartAsset(string name,int side)
    {
        var path=Path.Combine(Path.GetDirectoryName(typeof(Titan).Assembly.Location),
            "GameData","Worlds","KrakenMare","Textures",name+".png");
        var tex=Layer(2);
        try{
            if(!ImageConversion.LoadImage(tex,File.ReadAllBytes(path),true) || tex.width!=side || tex.height!=side)
                throw new InvalidDataException("Invalid Titan chart "+name);
            tex.filterMode=side==256?FilterMode.Point:FilterMode.Bilinear;
            tex.wrapMode=TextureWrapMode.Clamp;
            return tex;
        }catch{Object.Destroy(tex);throw;}
    }
    private static void UpdateChart()
    {
        if(!terrain)terrain=ChartAsset("Minimap",1024);
        if(strata && !geologyMap)geologyMap=ChartAsset("DeepRegions",256);
        if(!cover){cover=Layer(256);fogPixels=new Color32[256*256];}
        if(explored!=ChartSurvey.Revision){
            int count=0;
            for(int n=0;n<fogPixels.Length;n++){
                bool visible=ChartSurvey.Revealed(n&255,n>>8);
                if(visible)count++;
                fogPixels[n]=visible?default:new Color32(10,25,32,255);
            }
            visibleCells=count;
            cover.SetPixels32(fogPixels);cover.Apply(false);
            explored=ChartSurvey.Revision;
        }
        if(!facilities || built==ChartBuildings.Revision)return;
        if(!buildings){buildings=Layer(512);structures=new Color32[512*512];}
        Array.Clear(structures,0,structures.Length);
        foreach(var m in ChartBuildings.Marks){
            int x=(int)(m.X+Edge)>>3,z=(int)(m.Z+Edge)>>3;
            if((uint)x<512 && (uint)z<512 && ChartSurvey.Revealed(x>>1,z>>1))
                structures[z*512+x]=m.Label.Length>0 ? new Color32(255,189,68,255) :
                    new Color32(224,249,249,(byte)(m.Count>3?248:193));
        }
        buildings.SetPixels32(structures);buildings.Apply(false);
        built=ChartBuildings.Revision;
    }
    private static Vector2 MapPoint(float x,float z)=>Plan.center+new Vector2(x-centre.x,centre.y-z)*(ChartSize/span);
    private static Vector2 GroundPoint(Vector2 mouse){
        var d=(mouse-Plan.center)*(span/ChartSize);
        return centre+new Vector2(d.x,-d.y);
    }
    private static void Constrain()
    {
        float limit=Edge-span*.5f;
        centre=new Vector2(Mathf.Clamp(centre.x,-limit,limit),Mathf.Clamp(centre.y,-limit,limit));
    }
    private static void Zoom(float factor,Vector2 mouse){
        var anchor=GroundPoint(mouse);
        span=Mathf.Clamp(span*factor,96,4096);
        centre+=anchor-GroundPoint(mouse);
        Constrain();
    }
    private static void Home(Human player){
        var p=player.CenterPosition;
        centre=new Vector2(p.x,p.z);
        Constrain();
    }
    private static bool ChartWindow(Event evt)
    {
        if(!MapOpen && (evt.type==EventType.KeyDown || evt.type==EventType.KeyUp) &&
           evt.keyCode==KeyCode.M && (KeyManager.InputState!=KeyInputState.Game || !KeyManager.IsMenuInputAllowed ||
           CursorManager.Instance.BlockCursorRaycast || AlienArms.Scoped)){
            ChartShortcut.Reset();
            return false;
        }
        bool toggle=ChartShortcut.Toggle(evt,MapOpen);
        if(!MapOpen && !toggle)return false;
        var player=InventoryManager.ParentHuman;
        if(!MissionRadio.OnTitan(player) || !InventoryManager.ShowUi || CameraController.CinematicMode){
            if(MapOpen)Reset();
            return false;
        }
        if(toggle){
            if(MapOpen){evt.Use();Reset();return true;}
            evt.Use();
            MapOpen=true;dragging=false;
            Home(player);
            blocked=CursorManager.Instance;
            blocked.BlockCursorRaycast=true;
            KeyManager.SetInputState(InputOwner,KeyInputState.Typing);
            MouseModeController.AddModal(Modal);
            MouseModeController.Reset();
        }
        var matrix=GUI.matrix;
        var color=GUI.color;
        int depth=GUI.depth;
        try{
            GUI.depth=-100;
            EnsureStyles();
            coordinate??=new GUIStyle(eyebrow){alignment=TextAnchor.MiddleCenter,fontSize=12};
            mapCaption??=new GUIStyle(copy){fontSize=15};
            const float width=970,height=720;
            float k=Mathf.Min(1.7f,Mathf.Min(Screen.width/(width+30),Screen.height/(height+32)));
            GUI.matrix=Matrix4x4.TRS(new Vector3((Screen.width-k*width)*.5f,(Screen.height-k*height)*.5f,0),
                Quaternion.identity,Vector3.one*k);
            Fill(new Rect(0,0,width,height),Ink);
            Fill(new Rect(0,0,width,4),Mint);
            TrackerLine(new Rect(25,12,500,43),"Kraken Mare   /   Crew chart",heading,Paper);
            if(Key(new Rect(806,14,141,36),"Close    [M]")){Reset();return true;}
            if(!ChartSurvey.DeepUnlocked)strata=false;
            var mouse=evt.mousePosition;
            bool inside=Plan.Contains(mouse);
            if(evt.type==EventType.ScrollWheel && inside){
                Zoom(evt.delta.y>0?1.5f:1f/1.5f,mouse);evt.Use();
            }
            if(evt.type==EventType.MouseDown && evt.button==0 && inside){dragging=true;evt.Use();}
            if(evt.type==EventType.MouseUp)dragging=false;
            if(evt.type==EventType.MouseDrag && dragging){
                centre+=new Vector2(-evt.delta.x,evt.delta.y)*(span/ChartSize);
                Constrain();evt.Use();
            }
            if(evt.type==EventType.Repaint){
                UpdateChart();
                PaintMap(player,mouse,inside);
            }
            if(Key(new Rect(677,86,54,39),"−"))Zoom(1.5f,Plan.center);
            if(Key(new Rect(739,86,54,39),"+"))Zoom(1f/1.5f,Plan.center);
            if(Key(new Rect(801,86,146,39),"Centre on me"))Home(player);
            if(Key(new Rect(677,143,130,40),"Terrain",!strata))strata=false;
            if(ChartSurvey.DeepUnlocked){
                if(Key(new Rect(816,143,131,40),"Deep ore",strata))strata=true;
            }else Text(new Rect(816,143,131,40),"Deep ore locked",prompt,muted);
            if(Key(new Rect(677,192,270,38),facilities?"Structures    /    On":"Structures    /    Off",facilities))
                facilities=!facilities;
        }catch(Exception ex){
            Reset();DisposeChart();
            Debug.LogWarning("Titan chart closed. "+ex.Message);
        }finally{GUI.color=color;GUI.matrix=matrix;GUI.depth=depth;}
        return true;
    }

    private static void PaintMap(Human player,Vector2 mouse,bool inside)
    {
        float scale=ChartSize/span;
        var uv=new Rect((Edge+centre.x-.5f*span)/4096,(Edge+centre.y-.5f*span)/4096,span/4096,span/4096);
        GUI.color=Color.white;
        // surfacePixel samples whole 4 m steps from the northwest corner.
        // Move that sample to the centre of its texel at every zoom level.
        var land=uv;land.x+=.5f/1024;land.y-=.5f/1024;
        GUI.DrawTextureWithTexCoords(Plan,terrain,land);
        if(strata){
            // Match the native RegionManager nearest-cell sampling.
            var deep=uv;deep.x+=.5f/256;deep.y+=.5f/256;
            GUI.color=new Color(1,1,1,.76f);
            GUI.DrawTextureWithTexCoords(Plan,geologyMap,deep);
            GUI.color=Color.white;
        }
        if(facilities && buildings)GUI.DrawTextureWithTexCoords(Plan,buildings,uv);
        GUI.DrawTextureWithTexCoords(Plan,cover,uv);
        int step=16;
        while(span>step*8)step*=2;
        Color grid=new(.69f,.89f,.92f,.18f);
        for(int i=0;i<=8;i++){
            int x=(Mathf.CeilToInt((centre.x-span*.5f)/step)+i)*step;
            int z=(Mathf.CeilToInt((centre.y-span*.5f)/step)+i)*step;
            var pt=MapPoint(x,z);
            if(pt.x>=Plan.x && pt.x<Plan.xMax){
                Fill(new Rect(pt.x,Plan.y,1,ChartSize),grid);
                Text(new Rect(pt.x-32,60,64,22),x.ToString(),coordinate,Mint);
            }
            if(pt.y>=Plan.y && pt.y<Plan.yMax){
                Fill(new Rect(MapX,pt.y,ChartSize,1),grid);
                Text(new Rect(5,pt.y-11,64,22),z.ToString(),coordinate,Mint);
            }
        }
        var pos=player.CenterPosition;
        var sample=inside?GroundPoint(mouse):new Vector2(pos.x,pos.z);
        int ix=Mathf.FloorToInt(sample.x/16)+128,iz=Mathf.FloorToInt(sample.y/16)+128;
        bool known=ChartSurvey.Revealed(ix,iz);
        if(inside){
            Fill(new Rect(mouse.x-9,mouse.y,19,1),Gold);
            Fill(new Rect(mouse.x,mouse.y-9,1,19),Gold);
        }
        var marker=MapPoint(pos.x,pos.z);
        if(Plan.Contains(marker)){
            Fill(new Rect(marker.x-7,marker.y-7,14,14),Ink);
            Fill(new Rect(marker.x-5,marker.y-5,10,10),Mint);
            var original=GUI.matrix;
            GUIUtility.RotateAroundPivot(player.CharacterRotationY?player.CharacterRotationY.eulerAngles.y:0,marker);
            Fill(new Rect(marker.x-1.5f,marker.y-16,3,11),Mint);
            GUI.matrix=original;
        }
        Text(new Rect(MapX,673,590,24),$"X  EAST     /     Z  NORTH                 {step} m grid      •      Drag to pan, scroll to zoom",eyebrow,Mint);
        Text(new Rect(677,247,272,22),inside?"POINTER    /    METRES":"YOUR POSITION    /    METRES",eyebrow,Mint);
        TrackerLine(new Rect(677,273,270,40),$"X {sample.x:0}     Z {sample.y:0}",heading,Paper);
        string info=known?"Surveyed ground":"Uncharted";
        if(known && facilities && ChartBuildings.At(sample.x,sample.y,out var m))
            info=m.Label.Length==0?$"Structure parts    /    {m.Count}":m.Label+"    /    "+m.Count;
        TrackerLine(new Rect(677,317,270,29),info,eyebrow,Gold);
        if(strata){
            Text(new Rect(677,358,270,22),"DEEP MINING    /    ORE MIX",eyebrow,Mint);
            if(known && (lastMix<0 || !sample.Equals(lastProbe))){
                lastProbe=sample;
                var id=TitanBasins.At(new Vector3(sample.x,0,sample.y))?.Id;
                lastMix=id switch {"KrakenMareIronBeds"=>0,"KrakenMareSulphideBeds"=>1,
                    "KrakenMareDenseBeds"=>2,"KrakenMareCobaltBeds"=>3,_=>-1};
            }
            int match=known?lastMix:-1;
            for(int i=0;i<4;i++){
                float y=390+i*35;
                if(i==match)Fill(new Rect(675,y,274,30),Slate);
                Fill(new Rect(684,y+8,13,13),geology[i]);
                TrackerLine(new Rect(705,y,240,30),mixes[i],eyebrow,i==match?Paper:muted);
            }
        }else{
            Text(new Rect(677,360,270,111),$"The crew charts ground within {ChartSurvey.Radius} m. Dark areas are unexplored. White squares show buildings and ruins. Amber marks equipment. Hover over a square for details.",mapCaption,Paper);
            Text(new Rect(677,479,270,60),ChartSurvey.DeepUnlocked?"Deep ore installed. Select it above to inspect your drilling sites.":
                "Deep Ore Scanner   /   2,500 cr\nAvailable in the orbital store.",mapCaption,Gold);
        }
        Fill(new Rect(676,551,271,1),Slate);
        Text(new Rect(677,563,270,26),"CREW SURVEY    /    16 m CELLS",eyebrow,Mint);
        Text(new Rect(677,592,270,28),$"{visibleCells:N0} of 65,536 explored",eyebrow,Paper);
        Text(new Rect(677,632,270,32),$"YOU     X {pos.x:0}     Z {pos.z:0}",eyebrow,Mint);
    }
}
