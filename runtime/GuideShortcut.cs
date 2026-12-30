using Assets.Scripts;
using Assets.Scripts.Inventory;
using Assets.Scripts.UI;
using Assets.Scripts.Util;
using UnityEngine;

namespace KrakenMare;

internal static partial class MissionBoard
{
    private static ShortcutPress guidePress;
    private static bool guideOpen;
    private static double checkGuideKey;
    private static KeyCode guideKey;
    private static string guideHint="Field guide   /   Click";
    private static void RefreshGuideKey()
    {
        checkGuideKey=Time.realtimeSinceStartupAsDouble+2;
        KeyCode next=GuideBinding.Choose();
        if(next==guideKey)return;
        guidePress.Reset();
        guideKey=next;
        guideHint=next==KeyCode.None?"Field guide   /   Click":"["+next+"]   Field guide";
    }

    private static bool GuideWindow(Event evt)
    {
        bool keyEvent=evt.type==EventType.KeyDown || evt.type==EventType.KeyUp;
        if(!guideOpen && !keyEvent && evt.type!=EventType.Repaint && evt.type!=EventType.MouseDown)return false;
        // MissionBoard.Show already restricts this to Titan. Keep the book
        // available to a reader in a capsule or in orbit as well as on land.
        var reader=InventoryManager.ParentHuman;
        if(!InventoryManager.ShowUi || CameraController.CinematicMode || !reader.IsLocalPlayer ||
           reader.IsBeingDestroyed || reader.IsDead){
            guidePress.Reset();
            if(guideOpen)Reset();
            return false;
        }
        bool click=false;
        if(!guideOpen){
            if(KeyManager.InputState!=KeyInputState.Game || !KeyManager.IsMenuInputAllowed ||
               CursorManager.Instance.BlockCursorRaycast || AlienArms.Scoped){
                guidePress.Reset();
                return false;
            }
            if(Time.realtimeSinceStartupAsDouble>=checkGuideKey || (keyEvent && evt.keyCode==guideKey))RefreshGuideKey();
            if(!keyEvent){
                var bounds=new Rect(9,Mathf.Max(38,Screen.height*.033f),guideHint.Length>19?180:150,26);
                if(evt.type==EventType.Repaint){
                    EnsureStyles();
                    var old=GUI.color;
                    Fill(bounds,Ink);
                    Fill(new Rect(bounds.x,bounds.y,3,26),Gold);
                    Text(bounds,guideHint,prompt,Paper);
                    GUI.color=old;
                }else click=evt.button==0 && Cursor.visible && MouseModeController.AltKeyDown &&
                    bounds.Contains(evt.mousePosition) && ShortcutPress.FreeForClick();
            }
        }
        if(click || (guideKey!=KeyCode.None && guidePress.Toggle(evt,guideOpen,guideKey))){
            evt.Use();
            if(guideOpen){Reset();return true;}
            ChartShortcut.Reset();
            guideOpen=true;
            blocked=CursorManager.Instance;
            blocked.BlockCursorRaycast=true;
            KeyManager.SetInputState(InputOwner,KeyInputState.Typing);
            MouseModeController.AddModal(Modal);
            MouseModeController.Reset();
            return true;
        }
        if(!guideOpen)return false;
        int depth=GUI.depth;
        try{
            GUI.depth=-100;
            if(FieldBook.Draw())Reset();
        }finally{GUI.depth=depth;}
        return true;
    }
}
