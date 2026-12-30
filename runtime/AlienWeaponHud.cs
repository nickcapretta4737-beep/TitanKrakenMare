using Assets.Scripts;
using Assets.Scripts.Inventory;
using Assets.Scripts.UI;
using UnityEngine;

namespace KrakenMare;

internal static partial class AlienArms
{
    // Radio captions draw after the weapon. Ignore the previous frame's
    // bounds when the player stows the weapon or hides the inventory.
    private static int hudFrame=-1;
    private static float hudTop;
    internal static float WeaponHudTop => hudFrame==Time.frameCount ? hudTop : Screen.height;

    // Measure each field with the font actually used by this client. A fixed
    // strip can wrap the last word of the reload hint below the clipping edge.
    private static class WeaponHud
    {
        private static readonly GUIContent weapon=new(), rounds=new(), reserve=new(), hint=new();
        private static readonly GUIContent full=new("25/25");
        private static readonly Vector3[] slotCorners=new Vector3[4];
        private static readonly Color Muted=new(.72f,.89f,.90f), Gold=new(1f,.75f,.38f), Danger=new(1f,.49f,.32f);
        private static GUIStyle small, large;
        private static int lastLoaded=-1, lastSpare=-1;
        private static float nameWidth, ammoWidth, spareWidth, hintWidth, width, height, gap;

        private static GUIStyle Style(int size)
        {
            var style=new GUIStyle(GUI.skin.label){
                alignment=TextAnchor.MiddleCenter, fontStyle=FontStyle.Bold, fontSize=size,
                wordWrap=false, richText=false, padding=new RectOffset(), fixedWidth=0, fixedHeight=0
            };
            style.normal.textColor=Color.white;
            return style;
        }

        private static float Measure(GUIStyle style,GUIContent field) => Mathf.Ceil(style.CalcSize(field).x)+2;

        // Use the native buttons so UI scale, canvas mode and changes to
        // the player's HUD layout all affect the ammo strip on the next draw.
        private static bool SlotTop(SlotDisplayButton button,Camera camera,out Vector2 top)
        {
            top=default;
            if(!button || !button.gameObject.activeInHierarchy)return false;
            var rect=button.RectTransform;
            if(!rect)rect=button.transform as RectTransform;
            if(!rect)return false;
            rect.GetWorldCorners(slotCorners);
            var bottomLeft=RectTransformUtility.WorldToScreenPoint(camera,slotCorners[0]);
            var topRight=RectTransformUtility.WorldToScreenPoint(camera,slotCorners[2]);
            top=new Vector2((bottomLeft.x+topRight.x)*.5f,topRight.y);
            return topRight.x-bottomLeft.x>4 && topRight.y-bottomLeft.y>4 &&
                   top.x>0 && top.x<Screen.width && top.y>4 && top.y<Screen.height*.4f;
        }

        private static Vector2 HandAnchor()
        {
            var canvas=InventoryManager.Instance.GameCanvas;
            var camera=canvas && canvas.renderMode!=RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
            if(SlotTop(InventoryManager.LeftHandSlot?.Button,camera,out var left) &&
               SlotTop(InventoryManager.RightHandSlot?.Button,camera,out var right))
                return new Vector2((left.x+right.x)*.5f,Screen.height-Mathf.Max(left.y,right.y));

            // During a hand-panel rebuild, reserve the usual bottom tenth.
            return new Vector2(Screen.width*.5f,Screen.height-Mathf.Max(56f,Screen.height*.1f));
        }

        private static void Layout(int size,string name,int loaded,int capacity,int spare,string action,bool electric)
        {
            if(small==null || small.fontSize!=size){
                small=Style(size);
                large=Style(size+3);
            }
            weapon.text=name;
            rounds.text=electric?$"{loaded}%":$"{loaded}/{capacity}";
            reserve.text=electric?$"{spare/1000f:F1} kJ / SHOT":$"+{spare} SPARE";
            hint.text=action;
            lastLoaded=loaded;
            lastSpare=spare;
            gap=Mathf.Round(size*.85f);
            nameWidth=Measure(small,weapon);
            ammoWidth=Mathf.Max(Measure(large,full),Measure(large,rounds));
            spareWidth=Measure(small,reserve);
            hintWidth=action.Length==0 ? 0 : Measure(small,hint);
            width=nameWidth+ammoWidth+spareWidth+hintWidth+gap*(hintWidth>0?5:4);
            float line=Mathf.Max(large.CalcSize(rounds).y,small.CalcSize(weapon).y);
            height=Mathf.Ceil(line)+gap;
        }

        internal static void Draw(string name,int loaded,int capacity,int spare,string action,bool electric=false)
        {
            int size=Mathf.Clamp(Mathf.RoundToInt(Screen.height/84f),12,18);
            if(small==null || small.fontSize!=size || weapon.text!=name || lastLoaded!=loaded ||
               lastSpare!=spare || hint.text!=action)Layout(size,name,loaded,capacity,spare,action,electric);

            float scale=Mathf.Min(1f,Screen.width*.94f/width);
            var anchor=HandAnchor();
            float left=Mathf.Clamp(anchor.x-width*scale*.5f,0,Screen.width-width*scale);
            float margin=Mathf.Clamp(Screen.height*.006f,4f,12f);
            hudTop=Mathf.Max(0,Mathf.Round(anchor.y-height*scale-margin));
            hudFrame=Time.frameCount;
            var origin=new Vector3(Mathf.Round(left),hudTop,0);
            var matrix=GUI.matrix;
            var color=GUI.color;
            try{
                GUI.matrix=Matrix4x4.TRS(origin,Quaternion.identity,Vector3.one*scale);
                GUI.color=new Color(.028f,.068f,.091f,.90f);
                GUI.DrawTexture(new Rect(0,0,width,height),Texture2D.whiteTexture);
                GUI.color=loaded==0 || action=="DAMAGED" ? Danger : Gold;
                GUI.DrawTexture(new Rect(0,0,3,height),Texture2D.whiteTexture);
                float x=gap;
                GUI.color=Muted;
                GUI.Label(new Rect(x,0,nameWidth,height),weapon,small);
                x+=nameWidth+gap;
                GUI.color=loaded<=2 ? Danger : Color.white;
                GUI.Label(new Rect(x,0,ammoWidth,height),rounds,large);
                x+=ammoWidth+gap;
                GUI.color=Muted;
                GUI.Label(new Rect(x,0,spareWidth,height),reserve,small);
                if(hintWidth>0){
                    GUI.color=action=="DAMAGED" || (spare==0 && action!="RELOADING") ? Danger : Gold;
                    GUI.Label(new Rect(x+spareWidth+gap,0,hintWidth,height),hint,small);
                }
            }finally{GUI.color=color;GUI.matrix=matrix;}
        }
    }
}
