using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Networking;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Entities;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.Util;
using HarmonyLib;
using UnityEngine;

namespace KrakenMare;

// Only damage destruction enters triage. Voluntary death, administrative
// state changes, ordinary sleep and nonfatal stuns use the native paths.
[HarmonyPatch]
internal static partial class Rescue
{
    internal const int Window=60;
    private sealed class Patient
    {
        internal Human Body;
        internal float Remaining;
        internal int LastSent;
    }
    // The brain may try to wake the player on a life simulation worker.
    // Only the simulation main thread adds, treats or expires patients.
    private static readonly ConcurrentDictionary<long,Patient> down=new();
    private static readonly Dictionary<long,double> treated=new();
    private static readonly List<long> expired=new();
    private static bool warned;
    private static bool Host => GameManager.RunSimulation && !NetworkManager.IsClient &&
        Titan.IsWorld(WorldManager.CurrentWorldId);
    internal static void Warn(Exception ex)
    {
        if(warned)return;
        warned=true;
        Debug.LogWarning("Titan rescue update failed. "+ex);
    }

    [HarmonyPrefix,HarmonyPatch(typeof(WorldManager),nameof(WorldManager.ClearWorld))]
    internal static void Reset()
    {
        down.Clear();
        treated.Clear();
        expired.Clear();
        ResetDisplay();
        ResetBandages();
        warned=false;
    }

    private static bool Online(Human h) => h && h.ReferenceId>0 && !h.IsCursor &&
        !h.IsBeingDestroyed && !h.IsDead && h.OrganBrain && (h.IsLocalPlayer || h.OrganBrain.IsOnline);

    private static bool HasRescuer(Human patient)
    {
        foreach(var h in Human.AllHumans)
            if(h!=patient && Online(h) && h.State==EntityState.Alive && !h.IsSleeping)return true;
        return false;
    }

    [HarmonyPrefix,HarmonyPatch(typeof(Entity),nameof(Entity.OnDamageDestroyed))]
    private static bool BodyDamage(Entity __instance) =>
        __instance is not Human human || AllowDeath(human,human);

    [HarmonyPrefix,HarmonyPatch(typeof(Organ),nameof(Organ.OnDamageDestroyed))]
    private static bool OrganDamage(Organ __instance) =>
        __instance.ParentEntity is not Human human || AllowDeath(human,__instance);

    private static bool AllowDeath(Human human,Thing injury)
    {
        if(!Host || !human || human.IsDead || human.IsBeingDestroyed || !GameManager.IsMainThread)return true;
        long id=human.ReferenceId;
        if(restoring.Count>0)Restore(human);
        if(down.TryGetValue(id,out var entry) && ReferenceEquals(entry.Body,human))return false;
        // Native destruction is deferred a frame. Multiple organs may have
        // scheduled callbacks that arrive after a successful injection.
        if(treated.ContainsKey(id) && !injury.IsBroken)return false;
        if(!injury.IsBroken || GameManager.GameState!=GameState.Running || !Online(human) ||
           human.IsSleeping || !HasRescuer(human))return true;
        try{
            treated.Remove(id);
            down[id]=new Patient{Body=human,Remaining=Window};
            human.OrganBrain.DamageState.Damage(ChangeDamageType.Set,200f,DamageUpdateType.Stun);
            human.State=EntityState.Unconscious;
            return false;
        }catch(Exception ex){
            down.TryRemove(id,out _);
            Warn(ex);
            return true;
        }
    }

    // Life support, nutrition, injuries and suit leaks keep ticking. Simply
    // running out of stun or using a stimulant cannot wake a critical body.
    [HarmonyPrefix,HarmonyPatch(typeof(Entity),nameof(Entity.State),MethodType.Setter)]
    private static bool Wake(Entity __instance,EntityState __0) =>
        __0!=EntityState.Alive || __instance is not Human h ||
        !down.TryGetValue(h.ReferenceId,out var entry) || !ReferenceEquals(h,entry.Body);

    // A confirmation panel may still be open when a medic reaches the player.
    [HarmonyPrefix,HarmonyPatch(typeof(Human),"UnconsciousToRespawn")]
    private static bool GiveUp(Human __instance) =>
        !Titan.IsWorld(WorldManager.CurrentWorldId) || __instance.State==EntityState.Unconscious;

    internal static void Tick(bool paused)
    {
        if(paused)return;
        if(Host){
            if(restoring.Count>0){
                foreach(var human in Human.AllHumans)Restore(human);
                restoring.Clear();
            }
            if(treated.Count!=0){
                expired.Clear();
                foreach(var pair in treated)if(Time.timeAsDouble>=pair.Value)expired.Add(pair.Key);
                foreach(long id in expired)treated.Remove(id);
            }
            if(!down.IsEmpty)foreach(var pair in down){
                var patient=pair.Value;
                var human=patient.Body;
                if(!human || human.IsBeingDestroyed || human.IsDead || !human.OrganBrain ||
                    human.ReferenceId!=pair.Key || human.State!=EntityState.Unconscious){
                    Finish(pair.Key);
                    continue;
                }
                // A working cryotube can take over once it has actually
                // repaired the lethal injury. Entering a seat alone cannot.
                if(human.IsSleeping && !human.IsBroken && OrgansStable(human)){
                    treated[pair.Key]=Time.timeAsDouble+2.5;
                    Finish(pair.Key);
                    continue;
                }
                // Start at 1:00. The previous frame's delta predates the injury.
                if(patient.LastSent!=0)patient.Remaining-=Time.deltaTime;
                if(patient.Remaining<=0){
                    human.State=EntityState.Dead;
                    Finish(pair.Key);
                    continue;
                }
                int seconds=Mathf.CeilToInt(patient.Remaining);
                if(seconds!=patient.LastSent){
                    patient.LastSent=seconds;
                    Report(pair.Key,seconds);
                }
            }
            // Expire patients before accepting any queued remote injections.
            ReceiveRequests();
            ReceiveBandages();
        }
        UpdateDisplay();
    }

    private static bool OrgansStable(Human human)
    {
        foreach(var organ in human.Organs)if(organ && organ.IsBroken)return false;
        return true;
    }

    private static void Finish(long id)
    {
        down.TryRemove(id,out _);
        Report(id,0);
    }

    // Keep the native drag control with an empty hand. With a health
    // injector the unavailable drag prompt used to obscure the hold prompt.
    [HarmonyPrefix,HarmonyPatch(typeof(Human),nameof(Human.DragInto))]
    private static bool Preview(Human __instance,Slot __0,bool __2,ref Thing.DelayedActionInstance __result)
    {
        if(__2 || __0?.Get() is not HealthInjector || !Critical(__instance))return true;
        __result=null;
        return false;
    }

    // General traffic supplies a host ID, not the sending player's ID.
    // Remote rescues arrive via the sender-aware LaunchPad channel instead.
    [HarmonyPrefix,HarmonyPatch(typeof(AttackWithMessage),nameof(AttackWithMessage.Process))]
    private static bool BlockDuplicate(AttackWithMessage __instance)
    {
        if(!Host || !NetworkManager.IsServer ||
            (!down.ContainsKey(__instance.TargetId) && !treated.ContainsKey(__instance.TargetId)))return true;
        var medic=Thing.Find<Human>(__instance.AttackParentId);
        if(!medic || __instance.ActiveHandSlotId>=medic.Slots.Count || __instance.OffHandSlotId>=medic.Slots.Count)return false;
        return medic.Slots[__instance.ActiveHandSlotId].Get() is not HealthInjector;
    }

    [HarmonyPrefix,HarmonyPatch(typeof(Human),nameof(Human.AttackWith))]
    private static bool Inject(Human __instance,Attack __0,bool __1,ref Thing.DelayedActionInstance __result)
    {
        if(__0.SourceItem is not HealthInjector injector || !Titan.IsWorld(WorldManager.CurrentWorldId))return true;
        var target=__instance;
        if(!Critical(target)){
            // Don't spend a second medic's dose when two holds finish together.
            if(!target.IsDead && !down.ContainsKey(target.ReferenceId) && !treated.ContainsKey(target.ReferenceId))return true;
            __result=null;
            return false;
        }
        var action=__result=new Thing.DelayedActionInstance(1f){
            ActionMessage="Revive with Health Injector",
            ExtendedMessage="Restores 50% health. Check the patient's oxygen and suit seals.",
            ActionSoundHash=Defines.Sounds.HemDroidRepairKitHash,
            ActionCompleteSoundHash=Defines.Sounds.HemDroidRepairKitFinishedHash
        };
        if(__0.CompletedRatio!=1f)return false;
        if(NetworkManager.IsClient){
            // OnServer.AttackWith queries with doAction=false on the client
            // when the one-second hold finishes. Suppress its vanilla send.
            __result=null;
            Request(target,injector);
            return false;
        }
        if(!__1 || !Host)return false;
        var medic=injector.RootParentHuman;
        var hand=__0.ActiveHand;
        if(!GameManager.IsMainThread || GameManager.GameState!=GameState.Running || WorldManager.IsGamePaused ||
           !Online(medic) || medic==target || medic.State!=EntityState.Alive || medic.IsRagdoll ||
           !injector || injector.IsBeingDestroyed || injector.IsBroken || injector.IsCursor ||
           hand==null || (hand!=medic.LeftHandSlot && hand!=medic.RightHandSlot) ||
           injector.ParentSlot!=hand || hand.Get()!=injector || __0.DestinationThing!=target ||
           target.IsSleeping || !target.OrganBrain || target.IsBeingDestroyed ||
           target.DamageState.Defend || target.OrganBrain.DamageState.Defend ||
           !Reachable(medic,target) || !down.TryGetValue(target.ReferenceId,out var patient) ||
           patient.Remaining<=0 || !ReferenceEquals(patient.Body,target)){
            __result=action.Fail();
            return false;
        }
        // HealAll caps individual channels. Clear the mixed lethal damage
        // first, then leave half the body maximum as recoverable trauma.
        foreach(var organ in target.Organs)if(organ)organ.DamageState.HealAll(0f);
        target.DamageState.HealAll(0f);
        target.DamageState.Damage(ChangeDamageType.Set,target.DamageState.MaxDamage*
            (Expeditions.Knows(ExpeditionState.Physiology)?.25f:.5f),DamageUpdateType.Brute);
        if(target.IsBroken || !OrgansStable(target)){
            __result=action.Fail();
            return false;
        }
        long id=target.ReferenceId;
        treated[id]=Time.timeAsDouble+2.5;
        if(!target.IsArtificial)target.Oxygenation=.024f;
        // Use the native consumable and cue without its slow HealingEffect,
        // which would overwrite the next wound after a revival.
        OnServer.Destroy(injector);
        Finish(id);
        target.State=EntityState.Alive;
        AudioEvent.Create(target,Defines.Sounds.InjectorUse);
        __result=action.Succeed();
        return false;
    }

    private static bool Reachable(Human medic,Human patient)
    {
        var from=medic.HeadBone ? medic.HeadBone.position : medic.CenterPosition;
        return Clear(from,patient.CenterPosition) || (patient.HeadBone && Clear(from,patient.HeadBone.position));
        bool Clear(Vector3 eye,Vector3 point)
        {
            Vector3 ray=point-eye;
            float length=ray.magnitude;
            if(!(length<=CursorManager.MaxInteractDistance))return false;
            if(length<.01f)return true;
            float limit=length;
            var first=AlienWorldHit.Trace(medic,eye,ray/length,ref limit);
            return first==patient || limit>=length-.01f;
        }
    }
}
