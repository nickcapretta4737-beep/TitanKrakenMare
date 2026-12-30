using System;
using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.Inventory;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Items;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering;
using static KrakenMare.HelmetScannerRules;

namespace KrakenMare;

internal static partial class HelmetScanner
{
    private sealed class Batch
    {
        internal readonly Matrix4x4[] Matrices=new Matrix4x4[Capacity];
        internal readonly Vector4[] Colors=new Vector4[Capacity];
        internal readonly MaterialPropertyBlock Block=new();
        internal int Used;
    }
    private static readonly Batch[] batches=new Batch[32];
    private static readonly Dictionary<Mesh,int> meshIndex=new(32);
    private static readonly bool[] rendered=new bool[Capacity];
    private static Material material;
    private static bool lookedUp,rebuild;
    private static GUIStyle label;
    private static readonly Color Frost=new(.33f,.92f,1f);
    private static Color Tint(Layer kind)=>kind switch {
        Layer.Wire=>new(.4f,1f,.61f),
        Layer.Pipe=>Frost,
        Layer.Chute=>new(.79f,.62f,1f),
        Layer.BrokenCable=>new(1f,.32f,.13f),
        Layer.BrokenPipe=>new(1f,.36f,.71f),
        _=>new(1f,.88f,.07f)
    };

    private static void BuildBatches()
    {
        rebuild=false;
        meshIndex.Clear();
        if(!lookedUp){
            lookedUp=true;
            var scanner=Prefab.Find<SPUMesonScanner>("ItemSensorProcessingUnitMesonScanner");
            if(scanner && SystemInfo.supportsInstancing)
                material=AccessTools.Field(typeof(SPUMesonScanner),"_material")?.GetValue(scanner) as Material;
            if(material && !material.enableInstancing)material=null;
        }
        Array.Clear(rendered,0,shown.Count);
        if(!material)return; // The HUD also works without instanced rendering.
        for(int i=0;i<shown.Count;i++){
            ref var hit=ref shown.Hits[i];
            var mesh=hit.Surface;
            if(!mesh || !Alive(hit.Part))continue;
            if(!meshIndex.TryGetValue(mesh,out int id)){
                id=meshIndex.Count;
                if(id==batches.Length)continue;
                meshIndex.Add(mesh,id);
                batches[id]??=new Batch();
                batches[id].Used=0;
            }
            var batch=batches[id];
            batch.Matrices[batch.Used]=hit.Matrix;
            batch.Colors[batch.Used++]=Tint(hit.Kind);
            rendered[i]=true;
        }
        for(int i=0;i<meshIndex.Count;i++)batches[i].Block.SetVectorArray("_Color",batches[i].Colors);
    }

    private static void DrawParts(Camera camera)
    {
        if(shown.Count==0)return;
        try{
            if(rebuild)BuildBatches();
            if(!material)return;
            foreach(var entry in meshIndex){
                if(!entry.Key)continue;
                var data=batches[entry.Value];
                Graphics.DrawMeshInstanced(entry.Key,0,material,data.Matrices,data.Used,data.Block,
                    ShadowCastingMode.Off,false,0,camera,LightProbeUsage.Off);
            }
        }catch(Exception ex){
            material=null;
            meshIndex.Clear();
            Array.Clear(rendered,0,shown.Count);
            Debug.LogWarning("Titan helmet switched to HUD markers. "+ex.Message);
        }
    }

    private static string Name(Layer kind)=>kind switch {
        Layer.Wire=>"CABLE", Layer.Pipe=>"PIPE", Layer.Chute=>"CHUTE",
        Layer.BrokenCable=>"BROKEN CABLE", Layer.BrokenPipe=>"BURST PIPE", _=>"DAMAGED STRUCTURE"
    };
    private static string Title()=>mode switch {
        Lens.Power=>"CABLES",Lens.Plumbing=>"PIPES",Lens.Services=>"T-RAY",
        Lens.Ore=>"ORE",Lens.Orbits=>"ORBITS",_=>"CLEAR"
    };
    private static void Box(float x,float y,float w,float h,Color color)
    {
        GUI.color=color;
        GUI.DrawTexture(new Rect(x,y,w,h),Texture2D.whiteTexture);
    }
    private static void Line(float x,float y,float width,float h,string text,Color color)
    {
        Box(x,y,width,h,new Color(.022f,.057f,.082f,.93f));
        Box(x,y,3,h,color);
        GUI.color=color;
        GUI.Label(new Rect(x+3,y,width-3,h),text,label);
    }
    private static void Mark(Camera camera,float scale)
    {
        float best=Screen.height*.055f;
        best*=best;
        int draw=0;
        Layer focus=Layer.Hidden;
        Vector2 selected=default;
        for(int i=0;i<shown.Count;i++){
            ref var h=ref shown.Hits[i];
            if(!Alive(h.Part))continue;
            var point=camera.WorldToScreenPoint(h.Position);
            if(point.z<=.1f || point.x<0 || point.x>Screen.width || point.y<0 || point.y>Screen.height)continue;
            float x=point.x,y=Screen.height-point.y;
            float dx=x-Screen.width*.5f,dy=y-Screen.height*.5f;
            if(dx*dx+dy*dy<best){
                best=dx*dx+dy*dy;
                selected=new Vector2(x,y);
                focus=h.Kind;
            }
            if((h.Kind<Layer.Damage && rendered[i]) || draw>=42)continue;
            draw++;
            var color=Tint(h.Kind);
            float a=(h.Kind>=Layer.Damage?5f:3f)*scale;
            Box(x-a-1,y-a-1,2*a+2,2*a+2,Color.black);
            Box(x-a,y-a,2*a,2*a,color);
            if(h.Kind>=Layer.Damage)Box(x-a*.6f,y-a*.6f,a*1.2f,a*1.2f,Color.black);
        }
        if(focus!=Layer.Hidden)
            Line(selected.x-103*scale,selected.y+16*scale,206*scale,25*scale,Name(focus),Tint(focus));
    }

    internal static void Show()
    {
        if(!visible || Event.current.type!=EventType.Repaint || !helmet || !InventoryManager.ShowUi ||
            mode==Lens.Clear && !repair && Time.unscaledTime>=helpUntil)return;
        var camera=CameraController.CurrentCamera;
        if(!camera)return;
        float scale=Mathf.Clamp(Mathf.Min(Screen.width/1700f,Screen.height/970f),.8f,1.5f);
        label??=new GUIStyle(GUI.skin.label){fontStyle=FontStyle.Bold,alignment=TextAnchor.MiddleCenter,
            wordWrap=false,padding=new RectOffset()};
        label.normal.textColor=Color.white;
        label.fontSize=Mathf.RoundToInt(scale*14);
        var tint=GUI.color;
        try{
            if(shown.Count>0)Mark(camera,scale);
            float x=Screen.width*.018f,y=Screen.height*.10f;
            Line(x,y,155*scale,27*scale,Title(),Frost);
            Line(x+157*scale,y,159*scale,27*scale,repair?"REPAIRS ON":"REPAIRS OFF",repair?Tint(Layer.Damage):Color.white);
            Line(x,y+29*scale,316*scale,26*scale,obstructed ? "Remove sensor glasses to scan ore" :
                "[U]  Cycle lenses      [Y]  Repairs",Color.white);
            if(repair){
                Line(x,y+57*scale,100*scale,25*scale,"CABLE",Tint(Layer.BrokenCable));
                Line(x+102*scale,y+57*scale,91*scale,25*scale,"PIPE",Tint(Layer.BrokenPipe));
                Line(x+195*scale,y+57*scale,121*scale,25*scale,"DAMAGE",Tint(Layer.Damage));
            }
        }finally{GUI.color=tint;}
    }
}
