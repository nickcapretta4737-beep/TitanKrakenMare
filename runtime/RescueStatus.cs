using System;
using System.Collections.Generic;
using System.Globalization;
using Assets.Scripts;
using Assets.Scripts.Inventory;
using Assets.Scripts.Networking;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Entities;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.Serialization;
using HarmonyLib;
using LaunchPadBooster.Networking;
using UnityEngine;

namespace KrakenMare;

public sealed class RescueRequest : INetworkMessage
{
    internal long Patient,Medic,Injector;
    internal int Seed;
    public void Serialize(RocketBinaryWriter w)
    {w.WriteInt32(Seed);w.WriteInt64(Patient);w.WriteInt64(Medic);w.WriteInt64(Injector);}
    public void Deserialize(RocketBinaryReader r)
    {Seed=r.ReadInt32();Patient=r.ReadInt64();Medic=r.ReadInt64();Injector=r.ReadInt64();}
    public void Process(long sender)=>Rescue.Enqueue(this,sender);
}

// Only the timer needs a mod message. Body state, inventory and health
// already travel over the game's normal entity updates.
public sealed class RescuePulse : INetworkMessage
{
    internal long Id,Sequence;
    internal int Seed,Seconds;
    internal bool Deep;
    public void Serialize(RocketBinaryWriter w)
    {
        w.WriteInt64(Id); w.WriteInt64(Sequence); w.WriteInt32(Seed);
        w.WriteInt32(Seconds); w.WriteBoolean(Deep);
    }
    public void Deserialize(RocketBinaryReader r)
    {
        Id=r.ReadInt64(); Sequence=r.ReadInt64(); Seed=r.ReadInt32();
        Seconds=r.ReadInt32(); Deep=r.ReadBoolean();
    }
    public void Process(long sender)
    {
        if(Id>0 && Sequence>0 && Seconds is >=0 and <=Rescue.Window &&
           AlienLink.Trusted(sender,Seed,Deep))Rescue.Receive(this);
    }
}

internal static partial class Rescue
{
    private const string Marker="TITAN-RESCUE-1/";
    private static readonly Dictionary<long,RescuePulse> inbox=new();
    private static readonly Queue<(long Sender,RescueRequest Request)> requests=new();
    private static readonly Dictionary<long,(long Seq,int Seconds,double Received)> views=new();
    private static long sequence;
    private static double nextSweep;
    private static volatile bool pending;
    private static bool remoteActive;
    private static long lastPrompt;
    private static double promptAt;

    private static void Request(Human target,HealthInjector injector)
    {
        var medic=InventoryManager.ParentHuman;
        if(!medic || !medic.IsLocalPlayer || medic==target || InventoryManager.ActiveHandSlot?.Get()!=injector)return;
        new RescueRequest{Seed=WorldManager.Seed,Patient=target.ReferenceId,
            Medic=medic.ReferenceId,Injector=injector.ReferenceId}.SendToHost();
    }

    internal static void Enqueue(RescueRequest packet,long sender)
    {
        if(sender==-1 || packet.Medic<=0 || packet.Injector<=0 || packet.Medic==packet.Patient ||
           !down.ContainsKey(packet.Patient))return;
        lock(requests)if(requests.Count<64)requests.Enqueue((sender,packet));
    }

    private static void ReceiveRequests()
    {
        if(!NetworkManager.IsServer)return;
        for(int i=0;i<8;i++){
            (long Sender,RescueRequest Request) entry;
            lock(requests){if(requests.Count==0)return;entry=requests.Dequeue();}
            var msg=entry.Request;
            if(msg.Seed!=WorldManager.Seed || !down.TryGetValue(msg.Patient,out var patient))continue;
            var client=Client.Find(entry.Sender);
            if(client==null || client.IsHost || client.state!=ClientState.Ready)continue;
            var medic=Thing.Find<Human>(msg.Medic);
            var injector=Thing.Find<HealthInjector>(msg.Injector);
            if(!Online(medic) || medic.OwnerClientId!=client.ClientId || !injector ||
               injector.RootParentHuman!=medic || !Critical(patient.Body))continue;
            var hand=injector.ParentSlot;
            if(hand==null || hand.Get()!=injector || (hand!=medic.LeftHandSlot && hand!=medic.RightHandSlot))continue;
            var other=hand==medic.LeftHandSlot ? medic.RightHandSlot : medic.LeftHandSlot;
            var action=new Attack(hand,other,patient.Body.CenterPosition,patient.Body,1f,null,false,false);
            Thing.DelayedActionInstance result=null;
            Inject(patient.Body,action,true,ref result);
        }
    }

    // Keep the countdown on the detached save copy of this player's brain.
    // A brain is not programmable. Never overwrite an occupied save field.
    [HarmonyPostfix,HarmonyPatch(typeof(Brain),nameof(Brain.SerializeSave))]
    private static void Save(ThingSaveData __result)
    {
        if(!Host || __result is not BrainSaveData {LogicStack:null} brain ||
           !down.TryGetValue(brain.ParentReferenceId,out var entry) || !(entry.Remaining>0))return;
        brain.LogicStack=LightningRodPersistence.Encode(Marker+entry.Remaining.ToString("R",CultureInfo.InvariantCulture));
    }

    // During load the brain's parent slot can still be waiting for the
    // network graph. Bind by both reference IDs once the world is running.
    private static readonly Dictionary<long,(long Brain,float Seconds)> restoring=new();
    [HarmonyPostfix,HarmonyPatch(typeof(OrbitalSimulation),nameof(OrbitalSimulation.DeserializeSave))]
    private static void Load(XmlSaveLoad.WorldData __0)
    {
        restoring.Clear();
        if(!GameManager.RunSimulation || !Titan.IsWorld(__0?.WorldSetting?.Id) ||
            __0.GetThings() is not { } things)return;
        foreach(var item in things){
            if(item is not BrainSaveData {ParentReferenceId:>0, LogicStack:not null} brain)continue;
            var note=LightningRodPersistence.Decode(brain.LogicStack);
            if(note?.StartsWith(Marker,StringComparison.Ordinal)==true &&
                float.TryParse(note.Substring(Marker.Length),NumberStyles.Float,CultureInfo.InvariantCulture,out var seconds)
                // The original save format allowed two minutes. Never reset a
                // shorter countdown or lose a patient when loading that format.
                && seconds is >0 and <=120)restoring[brain.ParentReferenceId]=(brain.ReferenceId,Math.Min(Window,seconds));
        }
    }

    private static void Restore(Human h)
    {
        if(!h || !restoring.TryGetValue(h.ReferenceId,out var stored) || h.State!=EntityState.Unconscious ||
           !h.OrganBrain || h.OrganBrain.ReferenceId!=stored.Brain)return;
        down.TryAdd(h.ReferenceId,new Patient{Body=h,Remaining=stored.Seconds});
        restoring.Remove(h.ReferenceId);
    }

    private static void Report(long id,int seconds)
    {
        if(!NetworkManager.IsServer)return;
        try{
            var packet=new RescuePulse{Id=id,Sequence=++sequence,Seconds=seconds,
                Seed=WorldManager.Seed,Deep=WorldManager.CurrentWorldId==Titan.Deep};
            foreach(var client in NetworkBase.Clients)
                if(client!=null && !client.IsHost && client.state==ClientState.Ready)packet.SendToClient(client);
        }catch(Exception ex){Warn(ex);}
    }

    internal static void Receive(RescuePulse packet)
    {
        lock(inbox){
            if(inbox.TryGetValue(packet.Id,out var prior) ? prior.Sequence>=packet.Sequence : inbox.Count>=128)return;
            inbox[packet.Id]=packet;
            pending=true;
        }
    }
    private static void ResetDisplay()
    {
        lock(inbox){inbox.Clear();pending=false;}
        lock(requests)requests.Clear();
        restoring.Clear(); views.Clear(); remoteActive=false; lastPrompt=0; nextSweep=0;
        ResetHud();
    }

    private static int Remaining(Human h)
    {
        if(!h || h.State!=EntityState.Unconscious || h.IsSleeping || !Online(h))return 0;
        if(Host)return down.TryGetValue(h.ReferenceId,out var entry) && ReferenceEquals(entry.Body,h) ?
            Mathf.CeilToInt(entry.Remaining) : 0;
        if(!views.TryGetValue(h.ReferenceId,out var view))return 0;
        double age=Time.timeAsDouble-view.Received;
        return age is >=0 and <4 ? Math.Max(0,view.Seconds-(int)age) : 0;
    }

    private static bool Critical(Human h)=>Remaining(h)>0;

    private static bool CanGuide(Human viewer,Human patient) =>
        viewer!=patient && Online(viewer) && viewer.IsLocalPlayer &&
        viewer.State==EntityState.Alive && !viewer.IsSleeping && Critical(patient);

    [HarmonyPrefix,HarmonyPatch(typeof(Human),nameof(Human.DisplayUnconsciousPrompt))]
    private static bool OnePrompt(Human __instance)
    {
        // Two native callbacks can schedule this same modal in one frame.
        if(!Critical(__instance))return true;
        if(lastPrompt==__instance.ReferenceId && Time.timeAsDouble-promptAt<1)return false;
        lastPrompt=__instance.ReferenceId; promptAt=Time.timeAsDouble;
        return true;
    }

    private static void UpdateDisplay()
    {
        if(!NetworkManager.IsClient)return;
        double now=Time.timeAsDouble;
        if(!pending && (views.Count==0 || now<nextSweep))return;
        if(pending){
            lock(inbox){
                foreach(var p in inbox.Values)
                    if(!views.TryGetValue(p.Id,out var v) || v.Seq<p.Sequence)
                        views[p.Id]=(p.Sequence,p.Seconds,now);
                inbox.Clear();
                pending=false;
            }
        }
        // Retain a final sequence number through the old rescue window so
        // a delayed positive pulse cannot put a cleared marker back on screen.
        nextSweep=now+1;
        remoteActive=false;
        expired.Clear();
        foreach(var v in views){
            double age=now-v.Value.Received;
            if(age>Window+4)expired.Add(v.Key);
            else if(age<4 && age<v.Value.Seconds)remoteActive=true;
        }
        foreach(long key in expired)views.Remove(key);
    }
}
