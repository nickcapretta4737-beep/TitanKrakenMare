using System;
using Assets.Scripts;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Inventory;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Entities;
using Assets.Scripts.Objects.Items;
using UnityEngine;
using UnityEngine.Rendering;
using Object=UnityEngine.Object;
using SuitBaseSuit=Assets.Scripts.Objects.Clothing.SuitBase;

namespace KrakenMare;

internal static partial class Abyss
{
    // This is a geological return, not a guarantee of remaining material.
    // Depleted roots retain their original signature after excavation.
    internal static Vector3 Outcrop(Vector3 p,out string mineral)
    {
        float range=96*96;
        var nearest=default(Vector3);
        mineral=null;
        foreach(var s in Seams){
            var delta=new Vector2(s.x-p.x,s.z-p.z);
            if(delta.sqrMagnitude>=range)continue;
            range=delta.sqrMagnitude;
            mineral=s.ore;
            nearest=new Vector3(s.x,7,s.z);
        }
        return nearest;
    }
}

internal static partial class AbyssView
{
    private static readonly Collider[] returns=new Collider[96];
    private static readonly Vector3[] metal=new Vector3[18];
    private static readonly Color Panel=new(.021f,.074f,.096f,.91f),Beam=new(.25f,.89f,.88f),
        Chart=new(.23f,.42f,.45f,.5f),Gold=new(1f,.73f,.32f);
    private static int contacts;
    private static double check=-1,pulse=-1;
    private static bool immersed,sonar,online;
    private static string readout,geo,destination;
    private static Vector3 rock,lab;
    private static GUIStyle title,line;
    private static Light flood;
    private static float sweep;

    internal static void Tick(Front f,Human h)
    {
        var camera=CameraController.CurrentCamera;
        if(!camera || !h || h.IsDead || h.IsBeingDestroyed || !h.IsLocalPlayer ||
            h.GridController!=GridController.World || camera.transform.position.y>=f.SeaLevel){
            Leave();
            return;
        }
        var p=h.CenterPosition;
        if(f.Seconds>=check || f.Seconds<check-1){
            bool wet=Sea.Open(camera.transform.position);
            if(!wet){
                Leave();
                check=f.Seconds+.2;
                return;
            }
            immersed=true;
            check=f.Seconds+.2;
        }
        if(!immersed)return;
        var pack=Abyss.Worn(h);
        sonar=pack;
        bool last=online;
        online=pack && Abyss.Charge(pack)>0;
        if(sonar && (last!=online || pulse<0 || f.Seconds-pulse>=2 || f.Seconds<pulse)){
            pulse=f.Seconds;
            readout=$"MANTA   /   {f.SeaLevel-p.y:0} m    {Abyss.Charge(pack)*100f:0}%";
            if(online)Scan(p,f.SeaLevel);
        }
        if(!sonar)pulse=-1;
        sweep=Mathf.Clamp01((float)((Titan.SurfaceTime-pulse)*.5));

        var helmet=h.HelmetSlot?.Get();
        bool beam=helmet && helmet.PrefabName==Abyss.Helmet && !helmet.IsBroken && helmet.OnOff &&
            h.SuitSlot?.Get() is SuitBaseSuit suit && suit.HasBatterySlot &&
            suit.Battery is {} cell && cell && !cell.IsBroken && !cell.IsEmpty;
        if(beam){
            if(!flood){
                flood=new GameObject("Pelagos wide beam").AddComponent<Light>();
                flood.type=LightType.Spot;
                flood.intensity=3.6f;
                flood.range=44f;
                flood.spotAngle=78f;
                flood.color=new Color(.83f,.96f,1f);
                flood.shadows=LightShadows.None;
            }
            var eye=camera.transform;
            flood.cullingMask=camera.cullingMask;
            flood.transform.SetPositionAndRotation(eye.position+eye.forward*.16f,eye.rotation);
            flood.enabled=true;
        }else if(flood)flood.enabled=false;
        AbyssShoal.Tick(f,p,online);
    }

    private static void Leave()
    {
        if(flood)flood.enabled=false;
        if(immersed || sonar || pulse>=0)AbyssShoal.Hide();
        immersed=sonar=online=false;
        pulse=check=-1;
    }

    private static void Scan(Vector3 p,float sea)
    {
        contacts=0;
        int hits=Physics.OverlapSphereNonAlloc(p,72f,returns,
            Physics.DefaultRaycastLayers & ~(1<<(int)Layers.Terrain),QueryTriggerInteraction.Ignore);
        for(int i=0;i<hits && contacts<metal.Length;i++){
            var c=returns[i];
            if(!c || (Thing.Find(c)??c.GetComponentInParent<Thing>()) is not Structure s ||
                s.IsBeingDestroyed || s.IsCursor || s.CenterPosition.y>=sea)continue;
            var point=s.CenterPosition;
            bool seen=false;
            for(int j=0;j<contacts;j++)if((point-metal[j]).sqrMagnitude<8f){seen=true;break;}
            if(!seen)metal[contacts++]=point;
        }
        Array.Clear(returns,0,hits);
        lab=new Vector3(Abyss.LabX+.5f,13,Abyss.LabZ+3.5f);
        bool fix=MissionControl.State?.Expedition is { LabPlaced:true } && (lab-p).sqrMagnitude<=550*550;
        destination=fix?"PELAGOS   "+Bearing(lab-p):$"HULL ECHOES   {contacts}";
        if(!fix)lab=Vector3.zero;
        rock=Abyss.Outcrop(p,out var mineral);
        geo=mineral==null?"No mineral trace":mineral+"   "+Bearing(rock-p);
    }

    private static string Bearing(Vector3 delta)
    {
        int degrees=(Mathf.RoundToInt(Mathf.Atan2(delta.x,delta.z)*Mathf.Rad2Deg)+360)%360;
        return $"{Front.Compass(degrees)} {degrees:000}°   {delta.magnitude:0} m";
    }

    internal static void Show()
    {
        if(!sonar || Event.current.type!=EventType.Repaint || !InventoryManager.Instance ||
           !InventoryManager.ShowUi || InventoryManager.Instance.InGameMenuOpen ||
           CameraController.CinematicMode || !InventoryManager.ParentHuman)return;
        var old=GUI.color;
        var matrix=GUI.matrix;
        try{
            float scale=Mathf.Clamp(Screen.height/1000f,.77f,1.3f);
            GUI.matrix=Matrix4x4.TRS(new Vector3(20,Screen.height*.16f,0),Quaternion.identity,new Vector3(scale,scale,1));
            title??=new GUIStyle(GUI.skin.label){fontStyle=FontStyle.Bold,fontSize=14,alignment=TextAnchor.MiddleLeft};
            line??=new GUIStyle(title){fontStyle=FontStyle.Normal,fontSize=13};
            Fill(0,0,298,92,Panel);
            Fill(0,0,3,92,online?Beam:Gold);
            GUI.color=Beam;
            GUI.Label(new Rect(104,8,194,22),readout,title);
            GUI.color=Color.white;
            GUI.Label(new Rect(104,33,194,22),online?destination:"Sonar offline",line);
            GUI.color=Gold;
            GUI.Label(new Rect(104,57,194,22),online?geo:"Fit a charged battery",line);
            Fill(12,46,80,1,Chart);
            Fill(52,6,1,80,Chart);
            if(!online)return;
            var h=InventoryManager.ParentHuman;
            var p=h.CenterPosition;
            Fill(12,7+78*sweep,80,1,Beam);
            Fill(50,44,5,5,Color.white);
            var d=h.EntityRotation*Vector3.forward;
            Fill(51+8*d.x,45-8*d.z,3,3,Color.white);
            for(int i=0;i<contacts;i++)Dot(metal[i]-p,3,Beam);
            if(rock!=Vector3.zero)Dot(rock-p,5,Gold);
            if(lab!=Vector3.zero)Dot(lab-p,6,Color.white);
        }finally{GUI.color=old;GUI.matrix=matrix;}
    }
    private static void Dot(Vector3 d,float size,Color color)
    {
        var point=Vector2.ClampMagnitude(new Vector2(d.x,-d.z)*.48f,38);
        Fill(52+point.x-size/2,46+point.y-size/2,size,size,color);
    }
    private static void Fill(float x,float y,float w,float h,Color tint)
    {
        GUI.color=tint;
        GUI.DrawTexture(new Rect(x,y,w,h),Texture2D.whiteTexture);
    }
    internal static void Reset()
    {
        Leave();
        if(flood)Object.Destroy(flood.gameObject);
        flood=null;
        AbyssShoal.Reset();
        title=line=null;
    }
}
