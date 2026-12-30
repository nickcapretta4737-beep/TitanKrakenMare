using System;
using UnityEngine;

namespace KrakenMare;

internal static partial class FieldBook
{
    private static Texture2D illustration,halo;
    private static GUIStyle type;
    private static readonly GUIContent content=new GUIContent();
    private static bool paint;
    private static Color Shade(int rgb,float opacity=1f)=>
        new Color(((rgb>>16)&255)/255f,((rgb>>8)&255)/255f,(rgb&255)/255f,opacity);

    internal static bool Draw()
    {
        Event e=Event.current;
        if(e==null)return false;
        paint=e.type==EventType.Repaint;
        float now=Time.realtimeSinceStartup;
        if(e.type==EventType.KeyDown || e.type==EventType.ScrollWheel)
        {
            Prepare();
            if(e.type==EventType.ScrollWheel)
            {
                if(e.delta.y!=0 && (turned<0 || now-turned>.16f))Turn(target+Math.Sign(e.delta.y),now);
            }
            else switch(e.keyCode)
            {
                case KeyCode.RightArrow: case KeyCode.PageDown:Turn(target+1,now);break;
                case KeyCode.LeftArrow: case KeyCode.PageUp:Turn(target-1,now);break;
                case KeyCode.Home:Turn(0,now);break;
                case KeyCode.End:Turn(pages.Length-1,now);break;
                default:return false;
            }
            e.Use();
            return false;
        }
        bool click=e.type==EventType.MouseDown && e.button==0;
        if(!paint && !click)return false;
        Matrix4x4 matrix=GUI.matrix;
        Color tint=GUI.color,ink=GUI.contentColor;
        try
        {
            float scale=Math.Min((float)Screen.width/Width,(float)Screen.height/Height)*.965f;
            if(scale<=0)return false;
            float left=(Screen.width-Width*scale)*.5f,top=(Screen.height-Height*scale)*.5f;
            Vector2 mouse=e.mousePosition;
            if(paint)
            {
                GUI.contentColor=Color.white;
                Box(0,0,Screen.width,Screen.height,0x05141A,.78f);
                GUI.matrix=Matrix4x4.TRS(new Vector3(left,top,0),Quaternion.identity,new Vector3(scale,scale,1));
                if(type==null)
                {
                    type=new GUIStyle{wordWrap=true,richText=false,clipping=TextClipping.Clip};
                    type.normal.textColor=Color.white;
                }
            }
            bool close=Render((mouse.x-left)/scale,(mouse.y-top)/scale,click,now);
            if(click)e.Use();
            return close;
        }
        finally{GUI.matrix=matrix;GUI.color=tint;GUI.contentColor=ink;}
    }

    private static void Box(float x,float y,float w,float h,int rgb,float alpha=1)
    {
        if(!paint || w<=0 || h<=0)return;
        GUI.color=Shade(rgb,alpha);
        GUI.DrawTexture(new Rect(x,y,w,h),Texture2D.whiteTexture);
    }

    private static void Text(float x,float y,float w,float h,string s,int size,int rgb,bool bold=false,int alignment=0)
    {
        if(!paint)return;
        GUI.color=Shade(rgb);
        type.fontSize=size;
        type.fontStyle=bold?FontStyle.Bold:FontStyle.Normal;
        type.alignment=alignment==2?TextAnchor.MiddleRight:alignment==1?TextAnchor.MiddleCenter:
            (h>=85 ? TextAnchor.UpperLeft : TextAnchor.MiddleLeft);
        content.text=s;
        type.Draw(new Rect(x,y,w,h),content,false,false,false,false);
    }

    private static void Upload()
    {
        if(illustration==null)
            illustration=new Texture2D(W,H,TextureFormat.RGBA32,false){wrapMode=TextureWrapMode.Clamp,hideFlags=HideFlags.HideAndDontSave};
        illustration.LoadRawTextureData(rgba);
        illustration.Apply(false,false);
    }

    private static void Picture(int x,int y)
    {
        GUI.color=Color.white;
        GUI.DrawTexture(new Rect(x,y,W,H),illustration);
    }

    private static void RingOverlay(float x,float y,float r,int c,float alpha)
    {
        if(r<=0)return;
        if(halo==null)
        {
            const int n=96;
            var dots=new Color32[n*n];
            for(int i=0;i<dots.Length;i++)
            {
                float a=i%n-47.5f,b=i/n-47.5f;
                float d=Math.Abs((float)Math.Sqrt(a*a+b*b)-46);
                dots[i]=new Color32(255,255,255,(byte)(255*Mathf.Clamp01(1.7f-d)));
            }
            halo=new Texture2D(n,n,TextureFormat.RGBA32,false){wrapMode=TextureWrapMode.Clamp,hideFlags=HideFlags.HideAndDontSave};
            halo.SetPixels32(dots);halo.Apply(false,true);
        }
        GUI.color=Shade(c,alpha);
        GUI.DrawTexture(new Rect(x-r,y-r,r*2,r*2),halo);
    }

    internal static void Dispose()
    {
        if(illustration!=null)UnityEngine.Object.Destroy(illustration);
        if(halo!=null)UnityEngine.Object.Destroy(halo);
        illustration=halo=null;
        pages=null;headings=null;rgba=null;type=null;content.text=null;
        painted=-1;target=0;
        Reset();
    }
}
