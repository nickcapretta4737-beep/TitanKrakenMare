using System;
using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Inventory;
using Assets.Scripts.Networking;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Entities;
using Assets.Scripts.Util;
using LaunchPadBooster.Networking;
using UnityEngine;

namespace KrakenMare;

// The host picks a pilot and resolves the shot. Only the machine that
// owns that body applies the short thrust interruption and downward pull.
public sealed class HunterSnarePulse : INetworkMessage
{
    internal long Target,Sequence;
    internal double Start;
    internal bool Hit,Deep;
    internal int Seed;
    public void Serialize(RocketBinaryWriter w)
    {
        w.WriteInt64(Target); w.WriteInt64(Sequence); w.WriteInt64(BitConverter.DoubleToInt64Bits(Start));
        w.WriteBoolean(Hit); w.WriteBoolean(Deep); w.WriteInt32(Seed);
    }
    public void Deserialize(RocketBinaryReader r)
    {
        Target=r.ReadInt64(); Sequence=r.ReadInt64(); Start=BitConverter.Int64BitsToDouble(r.ReadInt64());
        Hit=r.ReadBoolean(); Deep=r.ReadBoolean(); Seed=r.ReadInt32();
    }
    public void Process(long sender)=>HunterSnare.Receive(this,sender);
}

internal static class HunterSnare
{
    private const double Telegraph=1.6d, Lockout=6d, Cooldown=14d;
    private const float Reach=38f, Dodge=2.5f;
    private static bool registered;
    private static long sequence;
    private static volatile HunterSnarePulse pulse;
    private static readonly object gate=new();
    private static double ready,release;
    private static AlienHunter attacker;
    private static Human pilot;
    private static Vector3 aim;
    private static GUIStyle style;

    internal static void Register()
    {
        if(registered)return;
        var mod=new LaunchPadBooster.Mod(Titan.Id+".snare","1");
        mod.Networking.RegisterMessage<HunterSnarePulse>();
        registered=true;
    }

    internal static void Reset()
    {
        lock(gate)pulse=null;
        attacker=null;
        pilot=null;
        ready=release=0;
    }

    internal static void Receive(HunterSnarePulse packet,long sender)
    {
        if(packet.Target<=0 || packet.Sequence<=0 || !double.IsFinite(packet.Start) || packet.Start<0 ||
           !AlienLink.Trusted(sender,packet.Seed,packet.Deep))return;
        lock(gate)if(pulse==null || packet.Sequence>pulse.Sequence)pulse=packet;
    }

    private static void Signal(Human target,double now,bool hit)
    {
        var packet=new HunterSnarePulse{Target=target.ReferenceId,Sequence=++sequence,Start=now,Hit=hit,
            Seed=WorldManager.Seed,Deep=WorldManager.CurrentWorldId==Titan.Deep};
        pulse=packet;
        if(!registered || !NetworkManager.IsServer)return;
        foreach(var client in NetworkBase.Clients)
            if(client!=null && !client.IsHost && client.state==ClientState.Ready)
                try{packet.SendToClient(client);}catch(Exception ex){AlienDirector.Warn(ex);}
    }

    private static bool Exposed(Human h)
    {
        if(!h || h.IsBeingDestroyed || h.State!=EntityState.Alive || h.IsRagdoll || h.IsSleeping ||
           h.ParentSlot!=null || h.TargetLadder!=null || h.Invulnerability>0f || h.IsBeingDragged ||
           h.GridController!=GridController.World || GridController.World?.RoomController==null)return false;
        var grid=new WorldGrid(h.CenterPosition);
        return !Cell.IsInCrewModule(grid,out _) &&
            !RoomController.IsRoomValid(GridController.World.RoomController.GetRoom(grid));
    }

    private static Vector3 Origin(AlienHunter h)=>h.Feet+Vector3.up*(AlienRules.Height(h.Kind)*.7f);

    private static bool CanFire(AlienHunter h,Human target,float limit)
    {
        if(h==null || h.Kind==AlienRules.Flyer || h.Health<=0 || h.Burrow>.05f || h.Death>0 || h.Attack>0 || h.Roaming || h.Howling)return false;
        Vector3 p=target.CenterPosition;
        return p.y-h.Feet.y>=3f && (p-h.Feet).sqrMagnitude<=limit &&
            !AlienTerrain.Blocked(Origin(h),p,out _,out _,target,true);
    }

    private static bool Flying(Human h,bool acquiring)
    {
        // Activation and emission are replicated. Remote pilots can lack
        // the local movement controller, so check for a real floor below.
        if(!Exposed(h) || !h.TryGetJetpack(out var pack) || !pack || pack.IsBroken ||
           (acquiring && !pack.JetPackActivate && pack.Activate!=1 && pack.CurrentEmission==0))return false;
        Vector3 p=h.CenterPosition;
        return !AlienTerrain.Blocked(p,p-Vector3.up*1.6f,out _,out _);
    }

    // Runs inside the same host-only, post-landing-day hunt as the claws.
    // The whole pack shares one warning and cooldown, including on a miss.
    internal static void Hunt(double now,AlienHunter[] animals,List<Human> listeners)
    {
        if(now<ready)return;
        if(attacker!=null){
            if(now<release)return;
            var hunter=attacker;
            var target=pilot;
            attacker=null; pilot=null; ready=now+Cooldown;
            if(now>release+.5d || !target || !listeners.Contains(target) || !Array.Exists(animals,h=>h==hunter) ||
               !Flying(target,false))return;
            var drift=target.CenterPosition-aim;
            if(drift.x*drift.x+drift.z*drift.z>Dodge*Dodge || !CanFire(hunter,target,Reach*Reach))return;
            Signal(target,now,true);
            AlienLink.Arc(Origin(hunter),target.CenterPosition,false);
            return;
        }
        ready=now+.25d;
        float nearest=Reach*Reach;
        foreach(var h in listeners){
            if(!Flying(h,true))continue;
            foreach(var hunter in animals){
                if(!CanFire(hunter,h,nearest))continue;
                nearest=(h.CenterPosition-hunter.Feet).sqrMagnitude;
                attacker=hunter;
                pilot=h;
            }
        }
        if(attacker==null)return;
        aim=pilot.CenterPosition;
        release=now+Telegraph;
        Signal(pilot,now,false);
    }

    private static double Remaining(HunterSnarePulse p)
    {
        double age=Titan.SurfaceTime-p.Start;
        return age<-.25d ? 0 : (p.Hit ? Lockout : Telegraph)-Math.Max(0,age);
    }

    internal static bool Grounding(Human h)
    {
        var p=pulse;
        return p is {Hit:true} && !ThreadedManager.IsThread && h && h.ReferenceId==p.Target &&
            h.HasAuthority && Remaining(p)>0 && Titan.Read(out var f) && h.CenterPosition.y>f.SeaLevel &&
            WorldManager.HasGravityAtHeight(h.CenterPosition.y) && Exposed(h);
    }

    internal static void Pull(Human h,Rigidbody body)
    {
        if(Titan.Read(out var weather))AlienDirector.GripForce(h,body,weather.SeaLevel);
        if(!Grounding(h))return;
        // Ease off for the last few metres so the pack, rather than an
        // unavoidable collision, supplies the danger. Keep lateral momentum.
        var p=h.CenterPosition;
        float speed=7.5f;
        if(AlienTerrain.Blocked(p,p-Vector3.up*6f,out _,out var floor)){
            float gap=p.y-floor.y;
            if(gap<=1.15f)return;
            speed=Mathf.Clamp((gap-1f)*1.45f,1.4f,7.5f);
        }
        float delta=Mathf.Max(-20f*Time.fixedDeltaTime,-speed-body.velocity.y);
        body.AddForce(Vector3.up*delta,ForceMode.VelocityChange);
    }

    internal static void Show()
    {
        var p=pulse;
        if(p==null || GameManager.IsBatchMode || Application.isBatchMode || UnityEngine.Event.current.type!=EventType.Repaint ||
           !InventoryManager.Instance || !InventoryManager.ShowUi || InventoryManager.Instance.InGameMenuOpen ||
           !InventoryManager.ParentHuman || InventoryManager.ParentHuman.ReferenceId!=p.Target || WorldManager.IsGamePaused)return;
        double remaining=Remaining(p);
        if(remaining<=0 || !Exposed(InventoryManager.ParentHuman))return;
        style??=new GUIStyle(GUI.skin.label){fontStyle=FontStyle.Bold,alignment=TextAnchor.MiddleCenter,
            wordWrap=false,richText=false,clipping=TextClipping.Clip};
        style.fontSize=Mathf.Clamp(Screen.height/66,12,22);
        style.normal.textColor=new Color(1f,.83f,.55f);
        string text=p.Hit ? $"JETPACK DISABLED    •    {remaining:0.0} s" : "HUNTER LOCK    •    Move sideways or take cover";
        float width=Mathf.Min(Screen.width*.95f,style.CalcSize(new GUIContent(text)).x+38);
        var panel=new Rect((Screen.width-width)*.5f,Screen.height*.32f,width,style.fontSize+18);
        var original=GUI.color;
        try{
            GUI.color=new Color(.17f,.045f,.035f,.94f);
            GUI.DrawTexture(panel,Texture2D.whiteTexture);
            GUI.color=Color.white;
            GUI.Label(panel,text,style);
        }finally{GUI.color=original;}
    }
}
