using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.Inventory;
using Assets.Scripts.Objects.Weapons;
using Assets.Scripts.UI;
using Assets.Scripts.Util;
using UnityEngine;
using Object=UnityEngine.Object;

namespace KrakenMare;

internal static partial class AlienArms
{
    internal static bool Scoped => Scope.ThroughGlass;

    // Only the local view changes. The host gets the same direction the
    // shooter saw, using the existing weapon action message.
    private static class Scope
    {
        private const float GlassZoom=5f, IronZoom=1.35f, RaiseSeconds=.16f;
        private static readonly List<(Camera Camera,float Original,float Target,float Applied)> lenses=new();
        private static readonly List<Renderer> hidden=new();
        private static Camera view;
        private static ProjectileLauncher weapon;
        private static GameObject cursor;
        private static UnityEngine.UI.Image pip;
        private static bool restorePip,glass,lowering;
        private static float sensitivity,scaled,blend;
        private static double started,updated;
        private static Texture2D mask;
        private static Vector3 sightPoint;
        internal static bool Active=>lenses.Count!=0;
        internal static bool ThroughGlass=>Active && glass;
        internal static float IronSight(ProjectileLauncher gun)=>
            Active && !glass && weapon==gun ? Mathf.SmoothStep(0,1,blend) : 0;

        // UiCursor is the centre Image. The game owns its GameObject's
        // active state. Ignore the mouse pointer and interaction prompts.
        private static void Pip(GameObject next)
        {
            if(!ReferenceEquals(cursor,next)){
                if(pip && restorePip)pip.enabled=true;
                cursor=next;
                pip=cursor ? cursor.GetComponent<UnityEngine.UI.Image>() : null;
                restorePip=false;
            }
            if(pip && pip.enabled){
                restorePip=true;
                pip.enabled=false;
            }
        }

        private static bool Available(ProjectileLauncher gun) =>
            gun && !gun.IsBeingDestroyed && !gun.IsBroken && HasSupport(gun) &&
            !gun.RootParentHuman.IsUnresponsive && !gun.RootParentHuman.IsSleeping && !gun.RootParentHuman.IsRagdoll &&
            InventoryManager.CurrentMode==InventoryManager.Mode.Normal && !InventoryManager.Instance.InGameMenuOpen &&
            !ConsoleWindow.IsOpen && !Stationpedia.IsOpen && !InputWindowBase.IsInputWindow &&
            !CameraController.CinematicMode && !CameraController.IsThirdPerson && CameraController.Instance &&
            CameraController.CurrentCamera && CameraController.CurrentCamera.isActiveAndEnabled && Application.isFocused;

        private static void Remember(Camera lens,float factor)
        {
            if(!lens || lens.orthographic)return;
            foreach(var saved in lenses)if(saved.Camera==lens)return;
            float original=lens.fieldOfView;
            float target=2f*Mathf.Rad2Deg*Mathf.Atan(Mathf.Tan(original*.5f*Mathf.Deg2Rad)/factor);
            lenses.Add((lens,original,target,original));
        }

        private static void SetZoom(float weight)
        {
            for(int i=0;i<lenses.Count;i++){
                var (lens,original,target,applied)=lenses[i];
                if(!lens || !Mathf.Approximately(lens.fieldOfView,applied))continue;
                float fov=original+(target-original)*weight;
                lens.fieldOfView=fov;
                lenses[i]=(lens,original,target,fov);
            }
            if(Mathf.Approximately(CameraController.CameraSensitivity,scaled)){
                scaled=sensitivity/(1+((glass?GlassZoom:IronZoom)-1)*weight);
                CameraController.CameraSensitivity=scaled;
            }
        }

        private static void Hide(Renderer part)
        {
            if(!part || part.forceRenderingOff)return;
            hidden.Add(part);
            part.forceRenderingOff=true;
        }

        private static void ExitZoom()
        {
            if(Active && Mathf.Approximately(CameraController.CameraSensitivity,scaled))
                CameraController.CameraSensitivity=sensitivity;
            foreach(var (camera,original,_,applied) in lenses)
                if(camera && Mathf.Approximately(camera.fieldOfView,applied))camera.fieldOfView=original;
            lenses.Clear();
            foreach(var part in hidden)if(part)part.forceRenderingOff=false;
            hidden.Clear();
            weapon=null;
            view=null;
            lowering=glass=false;
            blend=0;
        }

        private static void Exit()
        {
            ExitZoom();
            Pip(null);
        }

        internal static void Reset()
        {
            Exit();
            if(mask)Object.Destroy(mask);
            mask=null;
        }

        private static void Enter(ProjectileLauncher gun)
        {
            weapon=gun;
            glass=gun.PrefabName==Sniper;
            view=CameraController.CurrentCamera;
            sensitivity=scaled=CameraController.CameraSensitivity;
            float factor=glass?GlassZoom:IronZoom;
            Remember(view,factor);
            if(!Active){ExitZoom();return;}
            foreach(var lens in CameraController.Instance.ControlledCameras)Remember(lens,factor);
            updated=started=Time.timeAsDouble;
            if(!glass)return;
            sightPoint=new Vector3(.5f,.5f,0);
            SetZoom(1);
            foreach(var part in gun.GetComponentsInChildren<Renderer>(true))Hide(part);
            Hide(gun.RootParentHuman.CosmeticsBehaviour?.BodyRenderer);
        }

        internal static void Update()
        {
            bool toggle=KeyManager.GetMouseDown("Secondary");
            if(!AimInput(out var gun) || (!Active && !toggle && gun.PrefabName!=Sniper) || !Available(gun)){
                if(Active || cursor)Exit();
                return;
            }
            try{
                if(Active && (weapon!=gun || !view || view!=CameraController.CurrentCamera))ExitZoom();
                if(toggle){
                    if(!Active)Enter(gun);
                    else if(glass)ExitZoom();
                    else lowering=!lowering;
                }
                if(Active && !glass){
                    double now=Time.timeAsDouble;
                    if(lowering || blend<1){
                        float dt=(float)System.Math.Clamp(now-updated,0,RaiseSeconds);
                        blend=Mathf.Clamp01(blend+(lowering?-dt:dt)/RaiseSeconds);
                        if(lowering && blend<=0)ExitZoom();
                        else SetZoom(IronSight(gun));
                    }
                    updated=now;
                }
                Pip(Active || gun.PrefabName==Sniper ? InventoryManager.Instance.UiCursor : null);
            }catch{Exit();throw;}
        }

        // Retain the most recently painted intersection until the next
        // repaint. Input can run before LateUpdate on either host or client.
        internal static Vector3 Direction(ProjectileLauncher gun,Camera camera) =>
            ThroughGlass && weapon==gun && view==camera ? camera.ViewportPointToRay(sightPoint).direction :
            camera.transform.forward;

        private static Texture2D LensMask()
        {
            const int size=384;
            var pixels=new Color32[size*size];
            for(int y=0;y<size;y++)
            for(int x=0;x<size;x++){
                float dx=(x+.5f)*2f/size-1f,dy=(y+.5f)*2f/size-1f;
                float r=Mathf.Sqrt(dx*dx+dy*dy);
                pixels[y*size+x]=r>.995f?new Color32(0,0,0,255):
                    r>.984f?new Color32(73,90,94,255):
                    r>.95f?new Color32(7,13,16,255):
                    new Color32(0,13,17,(byte)(165*Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(.63f,.95f,r))));
            }
            var tex=new Texture2D(size,size,TextureFormat.RGBA32,false){
                name="Blackwater scope",hideFlags=HideFlags.HideAndDontSave,wrapMode=TextureWrapMode.Clamp};
            tex.SetPixels32(pixels);
            tex.Apply(false,true);
            return tex;
        }

        private static void Bar(float x,float y,float width,float height) =>
            GUI.DrawTexture(new Rect(x,y,width,height),Texture2D.whiteTexture);

        internal static void Show()
        {
            if(!Active && !cursor)return;
            // A pause or an inventory screen may stop the motion tick.
            if(!AimInput(out var gun) || !Available(gun) ||
                (Active ? gun!=weapon || !view || CameraController.CurrentCamera!=view : gun.PrefabName!=Sniper)){
                Exit();return;
            }
            if(!ThroughGlass || UnityEngine.Event.current.type!=EventType.Repaint)return;
            if(!mask)mask=LensMask();
            // A slow breath moves the whole optic. At 1440p the movement
            // stays within 3 px sideways and 4 px vertically. No random spread.
            float w=Screen.width,h=Screen.height;
            if(w<=0 || h<=0)return;
            float edge=Mathf.Min(w,h),r=edge*.4725f;
            double age=Time.timeAsDouble-started;
            float phase=(float)(age%12d)*(Mathf.PI/6f);
            float amplitude=edge*Mathf.SmoothStep(0f,1f,(float)age*2f);
            float x=w*.5f+amplitude*.002f*Mathf.Sin(phase*2);
            float y=h*.5f+amplitude*.0027f*Mathf.Sin(phase*3);
            sightPoint=new Vector3(x/w,1f-y/h,0);
            var original=GUI.color;
            try{
                GUI.color=Color.black;
                Bar(0,0,x-r+1,h);Bar(x+r-1,0,w-x-r+1,h);
                Bar(0,0,w,y-r+1);Bar(0,y+r-1,w,h-y-r+1);
                GUI.color=Color.white;
                GUI.DrawTexture(new Rect(x-r,y-r,r*2,r*2),mask);
                // Draw the hairlines at display resolution, independent of
                // the cached vignette. A faint edge keeps them visible at night.
                float line=Mathf.Max(1f,Mathf.Round(edge/1152f)),span=.95f*r;
                GUI.color=new Color(1,1,1,.24f);
                Cross(x,y,span,line+2);
                GUI.color=Color.black;
                Cross(x,y,span,line);
            }finally{GUI.color=original;}
        }

        private static void Cross(float x,float y,float span,float width)
        {
            Bar(x-span,y-width*.5f,span*2,width);
            Bar(x-width*.5f,y-span,width,span*2);
        }
    }
}
