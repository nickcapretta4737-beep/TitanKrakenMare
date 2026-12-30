using Assets.Scripts;
using Assets.Scripts.Inventory;
using Assets.Scripts.UI;
using UnityEngine;

namespace KrakenMare;

internal static class AuroraHud
{
    private static readonly Vector3[] corners=new Vector3[4];
    private static readonly GUIContent[] labels=new GUIContent[4];
    private static GUIStyle text;

    internal static void Show()
    {
        if(Event.current.type!=EventType.Repaint || !InventoryManager.Instance || !InventoryManager.ShowUi ||
           InventoryManager.Instance.InGameMenuOpen || AlienArms.Scoped || CameraController.CinematicMode)return;
        var wearer=InventoryManager.ParentHuman;
        if(!wearer || !wearer.TryGetJetpack(out var pack) || !pack || pack.PrefabName!=AuroraDrive.Id)return;
        var ui=PlayerStateWindow.Instance;
        if(!ui || !ui.gameObject.activeInHierarchy || !ui.InfoJetpack)return;
        // Native thrust is hidden for packs mounted in a suit's own slot.
        // In that case align to the same column above the world readings.
        Vector2 bottom,top;
        if(!ui.InfoJetpack.IsVisible){
            if(pack.ParentSlot==wearer.BackpackSlot)return;
            bottom=new Vector2(Screen.width*.94f,Screen.height*.15f);
            top=bottom+Vector2.up*(Screen.height*.06f);
        }else{
            if(ui.InfoJetpack.transform is not RectTransform panel || !panel.gameObject.activeInHierarchy)return;
            var canvas=InventoryManager.Instance.GameCanvas;
            var camera=canvas && canvas.renderMode!=RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
            panel.GetWorldCorners(corners);
            bottom=RectTransformUtility.WorldToScreenPoint(camera,corners[0]);
            top=RectTransformUtility.WorldToScreenPoint(camera,corners[1]);
        }
        if(top.y<=bottom.y+8 || top.y>Screen.height || bottom.y<0)return;

        int mode=AuroraDrive.Mode(pack);
        int font=Mathf.Clamp(Mathf.RoundToInt((top.y-bottom.y)*.18f),11,18);
        var label=labels[mode]??=new GUIContent($"{AuroraDrive.Speed(mode)} m/s\nBurn {AuroraDrive.BurnPercent(mode)}%");
        if(text==null || text.fontSize!=font){
            text=new GUIStyle(GUI.skin.label){
                alignment=TextAnchor.MiddleCenter,fontSize=font,fontStyle=FontStyle.Bold,
                padding=new RectOffset(),wordWrap=false,richText=false
            };
            text.normal.textColor=Color.white;
        }
        var size=text.CalcSize(label);
        float w=Mathf.Ceil(size.x)+font,h=Mathf.Ceil(size.y)+font;
        // Leave room for the native 'J' key hint outside the panel.
        float x=Mathf.Round(bottom.x-3.5f*font-w);
        float y=Mathf.Round(Screen.height-(bottom.y+top.y+h)*.5f);
        if(x<0 || x+w>Screen.width || y<0 || y+h>Screen.height)return;
        var old=GUI.color;
        try{
            GUI.color=new Color(.025f,.060f,.09f,.91f);
            GUI.DrawTexture(new Rect(x,y,w,h),Texture2D.whiteTexture);
            GUI.color=Color.white;
            GUI.Label(new Rect(x,y,w,h-3),label,text);
            for(int i=0;i<4;i++){
                GUI.color=i>mode?new Color(.13f,.23f,.27f):i==3?new Color(.72f,.5f,1):new Color(.23f,.91f,.98f);
                GUI.DrawTexture(new Rect(x+i*w/4+1,y+h-3,w/4-2,3),Texture2D.whiteTexture);
            }
        }finally{GUI.color=old;}
    }
}
