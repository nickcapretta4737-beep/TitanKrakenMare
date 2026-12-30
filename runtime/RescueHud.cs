using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Inventory;
using Assets.Scripts.Objects.Entities;
using UnityEngine;

namespace KrakenMare;

internal static partial class Rescue
{
    // Cache only strings and reusable GUI content. Select and project the
    // actual bodies on each repaint so a moving or rescued patient never
    // leaves a screen-space marker behind.
    private sealed class Label
    {
        internal long Id;
        internal int Metres=-1,Seconds=-1;
        internal readonly GUIContent Name=new(),Range=new(),Clock=new();
        internal void Refresh(Human body,int metres,int seconds)
        {
            if(Id!=body.ReferenceId){
                Id=body.ReferenceId;
                string name=body.DisplayName;
                Name.text=string.IsNullOrWhiteSpace(name) ? "Crewmate" : name.Replace('\n',' ').Replace('\r',' ');
            }
            if(Metres!=metres){Metres=metres;Range.text=$"DOWNED    {metres} m";}
            if(Seconds!=seconds){Seconds=seconds;Clock.text=ClockText(seconds);}
        }
    }

    private static readonly List<Label> labels=new();
    private static readonly List<Rect> occupied=new();
    private static readonly Color ink=new(.042f,.078f,.095f,.95f), coral=new(1f,.38f,.24f),
        urgent=new(1f,.18f,.12f), paper=new(.96f,.98f,1f);
    private static GUIStyle nameStyle,rangeStyle,clockStyle,hintStyle;
    private static GUIContent hint;
    private static int hintSeconds=-1;

    private static void ResetHud()
    {
        labels.Clear();
        occupied.Clear();
        hintSeconds=-1;
        hint=null;
    }

    private static string ClockText(int seconds)=>$"{seconds/60}:{seconds%60:00}";

    private static GUIStyle TextStyle(int size,TextAnchor anchor,Color color)
    {
        var style=new GUIStyle(GUI.skin.label){fontSize=size,fontStyle=FontStyle.Bold,alignment=anchor,
            clipping=TextClipping.Clip,wordWrap=false,richText=false,padding=new RectOffset()};
        style.normal.textColor=color;
        return style;
    }

    internal static void Show()
    {
        if(UnityEngine.Event.current.type!=EventType.Repaint || Application.isBatchMode || GameManager.IsBatchMode ||
           (!remoteActive && down.IsEmpty) || GameManager.GameState!=GameState.Running || WorldManager.IsGamePaused ||
           !InventoryManager.Instance || InventoryManager.Instance.InGameMenuOpen || CameraController.CinematicMode)return;
        var viewer=InventoryManager.ParentHuman;
        if(!viewer || !viewer.IsLocalPlayer || viewer.IsDead || viewer.IsSleeping)return;
        var original=GUI.color;
        var matrix=GUI.matrix;
        try{
            // A downed player's native unconscious prompt may hide the inventory.
            if(viewer.State==EntityState.Unconscious){
                int left=Remaining(viewer);
                if(left>0)Help(left);
                return;
            }
            if(!InventoryManager.ShowUi || viewer.State!=EntityState.Alive)return;
            var camera=CameraController.CurrentCamera;
            if(!camera || !camera.isActiveAndEnabled)return;
            var view=camera.pixelRect;
            view.y=Screen.height-view.yMax;
            float scale=Mathf.Min(view.width/480f,Mathf.Clamp(view.height/1080f,.8f,1.6f));
            occupied.Clear();
            bool near=false;
            foreach(var patient in Human.AllHumans){
                if(!CanGuide(viewer,patient))continue;
                var root=patient.IsHiddenInSlot ? patient.RootParent : patient;
                var point=root ? root.CenterPosition : patient.CenterPosition;
                float distance=Vector3.Distance(viewer.CenterPosition,point);
                if(!float.IsFinite(distance) || !RescueLayout.TryPlace(view,camera.WorldToViewportPoint(point),
                    scale,occupied,out var box,out var direction))continue;
                int index=occupied.Count;
                if(index==labels.Count)labels.Add(new Label());
                var label=labels[index];
                label.Refresh(patient,Mathf.RoundToInt(distance),Remaining(patient));
                DrawTag(label,box,direction,scale,matrix);
                occupied.Add(box);
                if(distance<=CursorManager.MaxInteractDistance)near=true;
            }
            GUI.matrix=matrix;
            if(near)Help(0);
        }finally{GUI.matrix=matrix;GUI.color=original;}
    }

    private static void Help(int seconds)
    {
        hintStyle??=TextStyle(16,TextAnchor.MiddleCenter,paper);
        hint??=new GUIContent();
        if(hintSeconds!=seconds){
            hintSeconds=seconds;
            hint.text=seconds>0 ? $"DOWNED    {ClockText(seconds)}     Wait for a teammate with an Auto-Injector (Health)" :
                "Auto-Injector (Health)    •    Aim at your teammate and hold primary for 1 s";
        }
        hintStyle.fontSize=Mathf.Clamp(Screen.height/72,12,22);
        hintStyle.wordWrap=true;
        float width=Mathf.Min(Screen.width*.92f,hintStyle.CalcSize(hint).x+32);
        float height=hintStyle.CalcHeight(hint,width-24)+16;
        var panel=new Rect((Screen.width-width)*.5f,Screen.height*.18f,width,height);
        if(seconds==0)foreach(var tag in occupied)if(tag.Overlaps(panel))return;
        Fill(panel,ink);
        Fill(new Rect(panel.x,panel.y,4,height),coral);
        GUI.color=Color.white;
        GUI.Label(new Rect(panel.x+12,panel.y,width-24,height),hint,hintStyle);
    }

    private static void DrawTag(Label label,Rect box,Vector2 direction,float scale,Matrix4x4 original)
    {
        const float w=RescueLayout.Width,h=RescueLayout.Height;
        nameStyle??=TextStyle(15,TextAnchor.MiddleLeft,paper);
        rangeStyle??=TextStyle(12,TextAnchor.MiddleLeft,new Color(.78f,.85f,.88f));
        clockStyle??=TextStyle(18,TextAnchor.MiddleRight,paper);
        Color accent=label.Seconds<=10 ? urgent : coral;
        var local=original*Matrix4x4.TRS(new Vector3(box.x,box.y,0),Quaternion.identity,new Vector3(scale,scale,1));
        GUI.matrix=local;
        Fill(new Rect(0,0,w,h),ink);
        Fill(new Rect(0,h-3,w,3),new Color(.28f,.16f,.15f));
        Fill(new Rect(0,h-3,w*label.Seconds/Window,3),accent);
        Fill(new Rect(10,19,18,6),accent);
        Fill(new Rect(16,13,6,18),accent);
        GUI.color=Color.white;
        GUI.Label(new Rect(37,3,w-102,20),label.Name,nameStyle);
        GUI.Label(new Rect(37,23,w-102,16),label.Range,rangeStyle);
        GUI.Label(new Rect(w-62,3,52,h-9),label.Clock,clockStyle);

        // Two strokes form a chevron independent of the active font.
        float extent=Mathf.Max(Mathf.Abs(direction.x)/(w*.5f+11),Mathf.Abs(direction.y)/(h*.5f+11));
        if(extent<=0)return;
        var pivot=new Vector3(w*.5f+direction.x/extent,h*.5f+direction.y/extent,0);
        float angle=Mathf.Atan2(direction.x,-direction.y)*Mathf.Rad2Deg;
        for(int side=-1;side<=1;side+=2){
            GUI.matrix=local*Matrix4x4.TRS(pivot,Quaternion.AngleAxis(angle+side*45,Vector3.forward),Vector3.one);
            Fill(new Rect(-2,-1,4,12),accent);
        }
    }

    private static void Fill(Rect area,Color colour)
    {
        GUI.color=colour;
        GUI.DrawTexture(area,Texture2D.whiteTexture);
    }
}
