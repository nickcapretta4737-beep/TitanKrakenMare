using System;
using System.Linq;
using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Inventory;
using Assets.Scripts.Networking;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Electrical;
using Assets.Scripts.Objects.Pipes;
using Assets.Scripts.UI;
using Assets.Scripts.Util;
using HarmonyLib;
using Rendering;
using UnityEngine;
using UnityEngine.Rendering;
using Object=UnityEngine.Object;
using static KrakenMare.Rod;
using Stage=KrakenMare.SentryKitMesh.Stage;

namespace KrakenMare;

internal static partial class Blackout
{
    internal const string Silo="StructureKrakenBlackoutSilo", SiloKit="ItemKrakenBlackoutSiloKit";
    internal const string Sensor="StructureKrakenSeismicSensor",SensorKit="ItemKrakenSeismicSensorKit";
    internal const string Heart="ItemKrakenHiveHeart";
    private static Harmony patches;
    private static readonly Grid3[] socketCells={new(SentryKit.CableCell+Vector3.back*SmallGrid.SmallGridSize)};
    private static bool DeviceId(string id)=>id is Silo or Sensor;

    internal static void Install()
    {
        if(patches!=null)return;
        patches=new Harmony(Titan.Id+".blackout");
        void Patch(Type type,string method,string name,bool post=false,Type[] args=null){
            var hook=new HarmonyMethod(typeof(Blackout),name);
            patches.Patch(AccessTools.DeclaredMethod(type,method,args),prefix:post?null:hook,postfix:post?hook:null);
        }
        try{
            Patch(typeof(Thing),nameof(Thing.Awake),nameof(Clone));
            Patch(typeof(Structure),nameof(Structure.GetLocalSmallGridBounds),nameof(Socket),true);
            Patch(typeof(Structure),nameof(Structure.UpdateStateVisualizer),nameof(Wreck),true);
            Patch(typeof(Device),nameof(Device.CanConstruct),nameof(Preview));
            Patch(typeof(MultiConstructor),nameof(MultiConstructor.Construct),nameof(Use),false,
                new[]{typeof(Grid3),typeof(Quaternion),typeof(int),typeof(Item),typeof(bool),typeof(ulong),typeof(int)});
            Patch(typeof(Constructor),nameof(Constructor.SpawnConstruct),nameof(Spawn));
            Patch(typeof(ConstructionCreationMessage),nameof(ConstructionCreationMessage.Process),nameof(Receive));
            Prefab.OnPrefabsLoaded+=Load;
            if(Prefab.Character && Prefab.PrefabsGameObject && Prefab.Character==Prefab.Find<Thing>("Character"))Register(true);
        }catch{Dispose();throw;}
    }
    internal static void Dispose()
    {
        Prefab.OnPrefabsLoaded-=Load;
        patches?.UnpatchSelf();
        patches=null;
        Reset();
    }
    private static void Clone(Thing __instance)
    {
        if(__instance.PrefabName is Silo or SiloKit or Sensor or SensorKit or Heart)ClearRenderers(__instance);
    }
    private static void Socket(Structure __instance,ref object __result)
    {
        if(DeviceId(__instance.PrefabName))__result=socketCells;
    }
    private static void Wreck(Structure __instance)
    {
        if(!DeviceId(__instance.PrefabName) || __instance.IsCursor ||
            __instance.BrokenBuildStates is not {Count:>0})return;
        var wreck=__instance.BrokenBuildStates[0].BuildState.Visualizer;
        if(!wreck)return;
        bool visible=__instance.CurrentBuildStateIndex==-1;
        if(wreck.gameObject.activeSelf!=visible)wreck.gameObject.SetActive(visible);
        if(visible)wreck.enabled=true;
    }
    private static bool Place(Vector3 p,Quaternion q)=>Titan.IsWorld(WorldManager.CurrentWorldId) &&
        float.IsFinite(p.sqrMagnitude) && WorldManager.HasGravityAtHeight(p.y) && (q*Vector3.up).y>=.99f;
    private static bool Preview(Device __instance,ref CanConstructInfo __result)
    {
        if(!DeviceId(__instance.PrefabName) || Place(__instance.ThingTransform.position,__instance.ThingTransform.rotation))return true;
        __result=CanConstructInfo.InvalidPlacement("Place upright on Titan.");
        return false;
    }
    private static bool Use(MultiConstructor __instance,Grid3 __0,Quaternion __1)=>
        __instance.PrefabName is not (SensorKit or SiloKit) || Place(__0.ToVector3(),__1);
    private static bool Spawn(CreateStructureInstance __0)=>!DeviceId(__0.Prefab?.PrefabName) ||
        (__0.GridController!=null && __0.GridController==GridController.World && Place(__0.WorldPosition,__0.WorldRotation));
    private static bool Receive(ConstructionCreationMessage __instance)
    {
        if(__instance.PrefabHash!=Animator.StringToHash(Sensor) && __instance.PrefabHash!=Animator.StringToHash(Silo))return true;
        var p=__instance.LocalGrid.ToVector3();
        return Place(p,__instance.LocalRotation) && Place(__instance.WorldPosition,__instance.WorldRotation) &&
            (__instance.WorldPosition-p).sqrMagnitude<.0001f;
    }
    private static void Load()=>Register(false);
    private static void Register(bool late)
    {
        foreach(string id in new[]{Sensor,Silo,Heart}){
            try{
                if(Prefab.Find<Thing>(id))continue;
                if(id==Heart)MissionBoard.CreateHeart(late);
                else SentryKit.RegisterBlackout(id,id==Silo?SiloKit:SensorKit,late);
            }catch(Exception ex){Debug.LogError("Blackout registration failed for "+id+". "+ex);}
        }
    }
}

internal static partial class MissionBoard
{
    internal static void CreateHeart(bool late)=>Clone<Item>("ItemDataDisk",Blackout.Heart,late,item=>{
        item.SlotType=Slot.Class.None;
        item.CreatedReagentMixture=new Reagents.ReagentMixture();
        foreach(var r in item.GetComponentsInChildren<Renderer>(true))r.forceRenderingOff=true;
        BlackoutArt.Artifact(item.transform);
        if(SystemInfo.graphicsDeviceType!=GraphicsDeviceType.Null){
            item.Thumbnail=BlackoutArt.Icon(Blackout.Heart,false);
            item.Thumbnails=Array.Empty<Sprite>();
        }
    });
}

// Reuse the field devices' physical switch, socket layout and native build path.
// No sentry tracking or sentry ammunition slots are attached to these devices.
internal static partial class SentryKit
{
    internal static void RegisterBlackout(string id,string kitId,bool late)
    {
        if(Prefab.Find<Thing>(kitId))return;
        var parent=Prefab.PrefabsGameObject.transform;
        var d=Object.Instantiate(FindSource<PassiveSpeaker>("PassiveSpeaker"),parent);
        var kit=Object.Instantiate(FindSource<MultiConstructor>("ItemSteelFrames"),parent);
        try{
            bool silo=id==Blackout.Silo;
            var frame=FindSource<Structure>("StructureFrame");
            SetIdentity(d,id); SetIdentity(kit,kitId);
            kit.Constructables=new List<Structure>{d};
            kit.LastSelectedIndex=0;
            kit.CreatedReagentMixture=new Reagents.ReagentMixture(silo?
                new Reagents.Recipe(iron:20,copper:8,silicon:6):new Reagents.Recipe(iron:3,copper:2,silicon:1));
            foreach(var r in kit.GetComponentsInChildren<Renderer>(true))r.forceRenderingOff=true;
            d.UsedPower=silo?2000:50;
            d.Indestructable=false;
            d.structureRenderMode=StructureRenderMode.Standard;
            d.RenderUsingTerrainLod=false;
            d.BuildingTip=silo?"Reserve three vertical cells. Connect 2 kW and use the mission computer within 100 m.":
                "Connect 50 W. Place a second sensor 12 m away and triangulate from the mission computer.";
            ConfigureGridSnapping(d,frame);
            d.RotationAxis=RotationAxis.Y;
            d.AllowedRotations=AllowedRotations.Wall;
            d.SetConnectionType(SmartRotate.ConnectionType.FlatExhaustive);
            d.SetOpenEndsPermutation(new[]{0,1,2,3});
            d.ForceGridBounds=silo?new List<Grid3>{Grid3.zero,new(0,20,0),new(0,40,0)}:new List<Grid3>{Grid3.zero};
            d.HasDataConnection=false;
            d.BaseAnimator=null;
            foreach(var c in d.GetComponentsInChildren<Collider>(true))c.enabled=false;
            foreach(var r in d.GetComponentsInChildren<Renderer>(true)){
                BlackoutArt.Fallback??=r.sharedMaterials.FirstOrDefault(m=>m && m.shader)?.shader;
                var f=r.GetComponent<MeshFilter>();Object.DestroyImmediate(r);
                if(f)Object.DestroyImmediate(f);
            }
            BlackoutArt.Case(kit.transform,silo);
            var port=FindSource<RadioscopicThermalGenerator>("StructureRTG").OpenEnds
                .First(p=>p.Transform && p.Collider && (p.ConnectionType&NetworkType.Power)!=0);
            var input=CreatePort(d,port,"Blackout input",CableCell,Vector3.back,NetworkType.Power,ConnectionRole.Input);
            var contact=CableContact(SmallGrid.SmallGridSize);
            var socket=new Vector3(0,contact.y-CableCell.y,CableCell.z-contact.z);
            if(input.HelperRenderer)input.HelperRenderer.transform.localPosition=socket;
            var socketHit=(BoxCollider)input.Collider;
            socketHit.center=socket+Vector3.up*.03f+Vector3.back*.045f;
            socketHit.size=new(.19f,.12f,.17f);
            d.OpenEnds=new List<Connection>{input};
            var torch=FindSource<Item>("ItemWeldingTorch");
            var sheet=FindSource<Item>(silo?"ItemSteelSheets":"ItemIronSheets");
            var grinder=FindSource<Item>("ItemAngleGrinder");
            var cutters=FindSource<Item>("ItemWireCutters");
            var bounds=silo?new Bounds(new(0,1.97f,0),new(1.96f,5.94f,1.96f)):
                new Bounds(new(0,-.38f,.06f),new(1.35f,1.24f,1.35f));
            BuildState StageModel(Stage stage,Item enter,Item extra,int count,Item exit)
            {
                var model=BlackoutArt.Device(d.transform,silo,stage);
                model.SetActive(stage==Stage.Ready);
                var colliders=new List<Collider>();
                void Box(Vector3 centre,Vector3 size){
                    var box=model.AddComponent<BoxCollider>();
                    box.size=size; box.center=centre;colliders.Add(box);
                }
                Box(new(0,-.901f,0),new(silo?1.9f:1.25f,.198f,silo?1.23f:1.06f));
                if(stage!=Stage.Wreck){
                    float height=silo?5.52f:1f;
                    Box(new(0,-.80f+.5f*height,-.08f),new(silo?1.24f:.58f,height,silo?1.24f:.58f));
                }
                if(stage is Stage.Housing or Stage.Ready)Box(new(0,-.81f,.59f),new(.35f,.27f,.16f));
                var build=new BuildState{
                    Tool=new ToolUse{ToolUseType=ToolUseType.Construction,ToolEntry=enter,ToolEntry2=extra,
                        EntryQuantity=enter==kit?1:0,EntryQuantity2=count,EntryTime=stage==Stage.Frame?1:3,ToolExit=exit,ExitTime=2},
                    DamagedBuildState=stage==Stage.Wreck,RenderMode=BuildStateRenderMode.OnMyState,
                    Visualizer=model.GetComponent<MeshRenderer>(),LinkedGameObjects=new List<GameObject>{model},
                    ColliderMode=BuildStateColliders.This,Colliders=colliders,TemperatureRadiationFactor=.5f
                };
                AccessTools.Field(typeof(BuildState),"initialDrawData").SetValue(build,new DrawData{materials=Array.Empty<Material>()});
                return build;
            }
            var ready=StageModel(Stage.Ready,cutters,FindSource<Item>("ItemCableCoil"),silo?4:1,cutters);
            d.BuildStates=new List<BuildState>{
                StageModel(Stage.Frame,kit,null,0,FindSource<Item>("ItemWrench")),
                StageModel(Stage.Housing,torch,sheet,silo?6:1,grinder),ready
            };
            d.BrokenBuildStates=new List<BrokenBuildState>{new(){BuildState=StageModel(Stage.Wreck,null,null,0,grinder)}};
            d.RepairTools=new ToolBasic{ToolEntry=torch,ToolEntry2=sheet,EntryQuantity2=1,EntryTime=2};
            ready.LinkedGameObjects.Add(input.Transform.gameObject);
            ready.Colliders.Add(input.Collider);
            var button=new GameObject("Power control"){layer=d.gameObject.layer};
            button.transform.SetParent(ready.Visualizer.transform,false);
            button.transform.localPosition=Switch;
            var hit=button.AddComponent<BoxCollider>();
            hit.size=new(.24f,.14f,.09f);
            ready.Colliders.Add(hit);
            d.Interactables=new List<Interactable>{Interaction(d,InteractableType.OnOff,hit),Interaction(d,InteractableType.Powered,null)};
            d.CacheStates(cacheInteractables:true);
            if(!d.HasPowerState || !d.HasOnOffState)throw new InvalidOperationException("Missing Blackout input.");
            d.Blueprint=Blueprint(frame.Blueprint,ready.Visualizer.GetComponent<MeshFilter>().sharedMesh,id);
            var wire=d.Blueprint.GetComponent<Wireframe>();
            wire.BlueprintBounds=bounds;
            wire.WireframeEdges.Clear();
            Vector3 Corner(int i)=>bounds.center+Vector3.Scale(bounds.extents,
                new((i&1)==0?-1:1,(i&2)==0?-1:1,(i&4)==0?-1:1));
            for(int i=0;i<8;i++)for(int a=1;a<=4;a*=2)
                if((i&a)==0)wire.WireframeEdges.Add(new Edge{Point1=Corner(i),Point2=Corner(i|a)});
            MarkCableDirection(wire.WireframeEdges);
            d.Wireframe=null;
            if(SystemInfo.graphicsDeviceType!=GraphicsDeviceType.Null){
                d.Thumbnail=BlackoutArt.Icon(id,false);
                kit.Thumbnail=BlackoutArt.Icon(id,true);
                d.Thumbnails=kit.Thumbnails=Array.Empty<Sprite>();
                foreach(var state in d.BuildStates)state.Thumbnail=d.Thumbnail;
                d.BrokenBuildStates[0].BuildState.Thumbnail=d.Thumbnail;
            }
            d.OnPrefabLoad(); kit.OnPrefabLoad();
            Publish(d); Publish(kit);
            d.Bounds=bounds; d.GridBounds=new GridBounds(d);
            if(late){d.OnAllPrefabsLoaded();kit.OnAllPrefabsLoaded();}
        }finally{
            if(d && !Prefab.AllPrefabs.Contains(d))Object.Destroy(d.gameObject);
            if(kit && !Prefab.AllPrefabs.Contains(kit))Object.Destroy(kit.gameObject);
        }
    }
}
