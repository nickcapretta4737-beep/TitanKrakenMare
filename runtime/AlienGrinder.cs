using System;
using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Inventory;
using Assets.Scripts.Networking;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Entities;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.UI;
using Assets.Scripts.Util;
using HarmonyLib;
using LaunchPadBooster.Networking;
using UnityEngine;

namespace KrakenMare;

// Hunters are drawn directly, without a networked Thing for AttackWith.
// Send the contact point, never an origin, amount, species or player ID.
public sealed class BlackwaterGrind : INetworkMessage
{
    internal int Seed,Serial;
    internal bool Deep,Finish;
    internal long Tool,Cell;
    internal Vector3 Point;
    public void Serialize(RocketBinaryWriter w)
    {
        w.WriteInt32(Seed);w.WriteBoolean(Deep);w.WriteInt32(Serial);
        w.WriteInt64(Tool);w.WriteInt64(Cell);w.WriteVector3(Point);w.WriteBoolean(Finish);
    }
    public void Deserialize(RocketBinaryReader r)
    {
        Seed=r.ReadInt32();Deep=r.ReadBoolean();Serial=r.ReadInt32();
        Tool=r.ReadInt64();Cell=r.ReadInt64();Point=r.ReadVector3();Finish=r.ReadBoolean();
    }
    public void Process(long sender)=>AlienGrinder.Enqueue(sender,this);
}

internal sealed partial class AlienVisuals
{
    // Collapse ends in one fixed pose per species. Keep these numerical
    // transforms separate from the live shot rig and from the local renderer.
    private static readonly AlienVisuals[] remains=new AlienVisuals[AlienRules.KindCount];
    internal static float DeadHit(AlienHunter h,Vector3 eye,Vector3 ray)
    {
        var rig=remains[h.Kind];
        if(rig==null){
            rig=new AlienVisuals(h.Kind);
            rig.Animate(0,0,0,1,0,false,0,0);
            remains[h.Kind]=rig;
        }
        var inverse=Quaternion.Inverse(Quaternion.LookRotation(h.Forward));
        return ModelFor(h.Kind,0).Hit(rig.transforms,rig.normalBasis,inverse*(eye-h.Feet),inverse*ray,out _);
    }
}

internal static partial class AlienDirector
{
    internal static int GrinderContact(Human user,Vector3 eye,Vector3 ray,out Vector3 point)
    {
        point=default;
        if(!ShotReady(out var front) || !((eye-user.CenterPosition).sqrMagnitude<=4f) ||
           !(ray.sqrMagnitude is >.99f and <1.01f))return 0;
        float range=Mathf.Min(3f,CursorManager.MaxInteractDistance);
        int serialHit=0;
        // The end of a giant's tail can be near the tool even when the
        // centre is far away. Only the actual contact may be in tool range.
        static bool Near(AlienHunter h,Vector3 eye,float reach)
        {
            float radius=reach+AlienRules.PoseRadius(h.Kind);
            return (eye-h.Feet).sqrMagnitude<=radius*radius;
        }
        foreach(var h in animals){
            if(h==null || h.Health!=0 || h.Death<1f || h.CorpseState!=1 || h.Burrow>.01f ||
               !Near(h,eye,range))continue;
            float hit=AlienVisuals.DeadHit(h,eye,ray);
            if(!(hit>0 && hit<=range))continue;
            serialHit=h.Serial;
            range=hit;
        }
        if(serialHit==0)return 0;
        float clear=range;
        AlienWorldHit.Trace(user,eye,ray,ref clear);
        if(clear<range || AlienWaterHit.Trace(eye,ray,front.SeaLevel,range,out _))return 0;
        // Living hunters have no native collider either. Only test their
        // silhouettes after a corpse hit, and only those within reach.
        foreach(var h in animals){
            if(h==null || h.Health<=0 || h.Burrow>.7f || !Near(h,eye,range))continue;
            float hit=AlienVisuals.Trace(h.Kind,h.Feet,h.Forward,h.Speed,h.Burrow,h.Attack,
                h.Gait,previous,eye,ray,null,out _,h.Howling,h.LeapPhase,h.Serial);
            if(hit>0f && hit<range)return 0;
        }
        point=eye+ray*range;
        return serialHit;
    }
}

[HarmonyPatch]
internal static class AlienGrinder
{
    private static readonly Queue<(long Sender,BlackwaterGrind Message)> inbox=new();
    private static readonly Dictionary<long,(BlackwaterGrind Start,double Time,float Duration)> cuts=new();
    private static readonly List<long> expired=new();
    private static double nextSweep;
    private static bool receiving,reserved;
    private static AngleGrinder grinder;
    private static Human operatorLocal;
    private static long cellId;
    private static int bodyId;
    private static float progress,duration;
    private static double nextProbe;

    private static bool Ready(Human user,AngleGrinder tool,long battery) =>
        GameManager.GameState==GameState.Running && !WorldManager.IsGamePaused && Titan.IsWorld(WorldManager.CurrentWorldId) &&
        user && user.State==EntityState.Alive && !user.IsDead && !user.IsSleeping && !user.IsRagdoll &&
        !user.IsBeingDestroyed && user.GridController==GridController.World && user.ParentSlot==null &&
        tool && tool.ReferenceId>0 && !tool.IsBroken && !tool.IsCursor && !tool.IsBeingDestroyed &&
        tool.RootParentHuman==user && (user.LeftHandSlot?.Get()==tool || user.RightHandSlot?.Get()==tool) &&
        tool.BatterySlot!=null && tool.Battery is {} cell && cell && cell.ReferenceId==battery && battery>0 &&
        cell.ParentSlot==tool.BatterySlot && !cell.IsBroken && !cell.IsBeingDestroyed && tool.IsOperable &&
        (!GameManager.RunSimulation || float.IsFinite(cell.PowerStored) && cell.PowerStored>0f);

    private static float Duration(AngleGrinder tool)=>1.5f/Mathf.Clamp(tool.getToolSpeed(),.25f,4f);

    private static bool Playing()=>InventoryManager.Instance && InventoryManager.Instance.ActionCoroutine==null &&
        InventoryManager.EnablePlayerKeys && KeyManager.InputState==KeyInputState.Game &&
        InventoryManager.CurrentMode==InventoryManager.Mode.Normal && !InventoryManager.Instance.InGameMenuOpen &&
        !Cursor.visible && !MyGraphicsRaycaster.ShouldCast && !CursorManager.Instance.BlockCursorRaycast &&
        CameraController.CurrentCamera;

    private static int Sight(Human user,out Vector3 point)
    {
        var ray=InputHelpers.GetCameraRay();
        return AlienDirector.GrinderContact(user,ray.origin,ray.direction,out point);
    }

    // Intercept before NormalModeThing can activate a switch beneath a body.
    // Claim only an initial press on exposed remains and keep it until release
    // so removing a body never starts dismantling the floor beneath it.
    [HarmonyPrefix,HarmonyPatch(typeof(InventoryManager),"NormalMode")]
    private static bool Primary(InventoryManager __instance)
    {
        if(reserved)return false;
        if(InventoryManager.ActiveHandSlot?.Get() is not AngleGrinder tool ||
           !KeyManager.GetMouseDown("Primary") || !Playing())return true;
        try{
            var user=InventoryManager.ParentHuman;
            if(!user || !user.IsLocalPlayer || tool.BatterySlot==null || !tool.Battery ||
               !Ready(user,tool,tool.Battery.ReferenceId))return true;
            int serial=Sight(user,out var point);
            if(serial==0)return true;
            duration=Duration(tool);
            if(!(duration>0f) || !float.IsFinite(duration))return true;
            reserved=true;
            grinder=tool;
            operatorLocal=user;
            bodyId=serial;
            cellId=tool.Battery.ReferenceId;
            progress=0f;
            nextProbe=Time.timeAsDouble+.075;
            __instance.ClearCursor();
            __instance.CancelSmartTool();
            tool.OnPrimaryUseStart();
            if(user.BaseAnimator)user.BaseAnimator.SetBool(MovementController.CastingHash,tool.CastAnimation!=CastingAnimation.None);
            __instance.UIProgressionBar.SetProgress(0f,"Harvest","Hunter remains");
            __instance.UIProgressionBar.SetActive(true);
            if(NetworkManager.IsClient)Send(point,false);
            return false;
        }catch(Exception error){
            Stop();
            AlienDirector.Warn(error);
            return !reserved;
        }
    }

    private static void Send(Vector3 point,bool finish) =>
        new BlackwaterGrind {Seed=WorldManager.Seed,Deep=WorldManager.CurrentWorldId==Titan.Deep,
            Serial=bodyId,Tool=grinder.ReferenceId,Cell=cellId,Point=point,Finish=finish}.SendToHost();

    private static void Stop()
    {
        var user=operatorLocal;
        var tool=grinder;
        operatorLocal=null;
        grinder=null;
        bodyId=0;
        if(InventoryManager.Instance && InventoryManager.Instance.ActionCoroutine==null){
            if(InventoryManager.Instance.UIProgressionBar)InventoryManager.Instance.UIProgressionBar.SetActive(false);
            if(user && user.BaseAnimator)user.BaseAnimator.SetBool(MovementController.CastingHash,false);
        }
        if(tool && !tool.IsBeingDestroyed)tool.OnPrimaryUseEnd();
    }

    private static void Local()
    {
        if(!KeyManager.GetMouse("Primary"))reserved=false;
        if(bodyId==0)return;
        if(!reserved || !Playing() || !Ready(operatorLocal,grinder,cellId) ||
           InventoryManager.ActiveHandSlot?.Get()!=grinder || InventoryManager.ParentHuman!=operatorLocal){
            Stop();
            return;
        }
        progress=Mathf.Min(1f,progress+Mathf.Min(.1f,Time.deltaTime)/duration);
        InventoryManager.Instance.UIProgressionBar.SetProgress(progress);
        double now=Time.timeAsDouble;
        if(progress<1f && now<nextProbe)return;
        nextProbe=now+.075;
        if(Sight(operatorLocal,out var point)!=bodyId){Stop();return;}
        if(progress<1f)return;
        try{
            if(NetworkManager.IsClient)Send(point,true);
            else if(GameManager.RunSimulation)Complete(grinder,operatorLocal,bodyId);
        }finally{Stop();}
    }

    private static void Complete(AngleGrinder tool,Human user,int serial)
    {
        // Charge exactly one native power-tool use to the successful operator.
        if(!AlienDirector.Harvest(serial,user))return;
        tool.OnUseItem(1f,null);
        tool.PlayNetworkSound(tool.FinishedDeconstructingSoundHash);
    }

    internal static void Enqueue(long sender,BlackwaterGrind message)
    {
        if(sender==-1 || message.Serial<=0 || message.Tool<=0 || message.Cell<=0 ||
           !float.IsFinite(message.Point.sqrMagnitude))return;
        lock(inbox)if(receiving && inbox.Count<64)inbox.Enqueue((sender,message));
    }

    private static void Remote(long sender,BlackwaterGrind m)
    {
        if(m.Seed!=WorldManager.Seed || m.Deep!=(WorldManager.CurrentWorldId==Titan.Deep))return;
        var client=Client.Find(sender);
        if(client==null || client.IsHost || client.state!=ClientState.Ready)return;
        // Consume the prior attempt even if the battery, character, or
        // target changed. A failed finish must require another full cut.
        bool started=cuts.TryGetValue(sender,out var cut);
        if(started)cuts.Remove(sender);
        double now=Time.timeAsDouble;
        if(m.Finish && (!started || cut.Start.Tool!=m.Tool || cut.Start.Cell!=m.Cell ||
           cut.Start.Serial!=m.Serial || now-cut.Time<cut.Duration-.16 || now-cut.Time>cut.Duration+2d))return;
        var tool=Thing.Find<AngleGrinder>(m.Tool);
        if(!tool)return;
        var user=tool.RootParentHuman;
        if(!user || user.OwnerClientId!=client.ClientId || user.OrganBrain?.IsOnline!=true || !Ready(user,tool,m.Cell))return;
        // Reconstruct the contact from the replicated operator's head, so a
        // client cannot nominate a corpse across the map or through a wall.
        var eye=user.HeadBone?user.HeadBone.position:user.CenterPosition+Vector3.up*.65f;
        var direction=m.Point-eye;
        if(!(direction.sqrMagnitude is >.0001f and <11f) ||
           AlienDirector.GrinderContact(user,eye,direction.normalized,out _)!=m.Serial)return;
        if(m.Finish)Complete(tool,user,m.Serial);
        else{
            float seconds=Duration(tool);
            if(seconds>0f && float.IsFinite(seconds))cuts[sender]=(m,now,seconds);
        }
    }

    internal static void Tick()
    {
        if(reserved || bodyId!=0){
            try{Local();}
            catch{if(bodyId!=0)Stop();throw;}
        }
        if(!GameManager.RunSimulation || NetworkManager.NetworkRole!=NetworkRole.Server)return;
        if(cuts.Count!=0 && Time.timeAsDouble>=nextSweep){
            double now=Time.timeAsDouble;
            nextSweep=now+4d;
            foreach(var cut in cuts)
                if(now-cut.Value.Time>cut.Value.Duration+2d)expired.Add(cut.Key);
            foreach(long sender in expired)cuts.Remove(sender);
            expired.Clear();
        }
        for(int i=0;i<8;i++){
            (long Sender,BlackwaterGrind Message) entry;
            lock(inbox){
                receiving=true;
                if(inbox.Count==0)break;
                entry=inbox.Dequeue();
            }
            Remote(entry.Sender,entry.Message);
        }
    }

    internal static void Reset()
    {
        lock(inbox){receiving=false;inbox.Clear();}
        cuts.Clear();
        nextSweep=0d;
        reserved=false;
        if(bodyId!=0)try{Stop();}catch(Exception error){AlienDirector.Warn(error);}
    }
}
