using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Entities;
using Assets.Scripts.Objects.Weapons;
using Assets.Scripts.Serialization;
using HarmonyLib;
using UnityEngine;

namespace KrakenMare;

internal static partial class AlienArms
{
    private const string ShellName="Blackwater receiver", SlideName="Action", InsertName="Insert";
    private static readonly Vector3 Palm=new(.098f,-.112f,0f);
    private static readonly List<GunPose> held=new();

    // Both the first-person tool and other players' hands use the native
    // launcher. Apply recoil after the native animator so the glove and
    // forearm follow each discharge, independently of the moving action.
    private sealed partial class GunPose
    {
        internal readonly ProjectileLauncher Gun;
        internal readonly Transform Shell, Action, Insert;
        private readonly bool automatic, pump, sniper, electric, carbine, stocked;
        private readonly double duration;
        private readonly Vector3 withdrawal;
        private double fired=-10, reloadEnd;
        private long magazine;
        private bool emptyStart, drawOld, lastRound;
        private float twist=1f, burstLift;

        internal GunPose(ProjectileLauncher gun,Transform shell)
        {
            Gun=gun;
            Shell=shell;
            Action=shell.Find(SlideName);
            Insert=shell.Find(InsertName);
            automatic=gun.PrefabName==Smg;
            pump=gun.PrefabName==Shotgun;
            sniper=gun.PrefabName==Sniper;
            electric=Electric(gun.PrefabName);
            carbine=gun.PrefabName==ArcCarbine;
            stocked=automatic || carbine || pump || sniper;
            duration=ReloadTime(gun);
            withdrawal=Quaternion.Euler(0,0,electric?0:stocked?-7:14)*Vector3.down;
            magazine=gun.Slots[0].Get()?.ReferenceId??0;
            emptyStart=magazine==0;
        }

        internal void Shot()
        {
            double now=Time.timeAsDouble;
            if(automatic)burstLift=Climb((float)(now-fired));
            fired=now;
            lastRound=!electric && !Loaded(Gun);
            twist=-twist;
        }

        // Carry only residual rise into a following shot. Sample the previous
        // impulse at its actual age so burst height is independent of FPS.
        private float Climb(float age) => Mathf.Min(3f,burstLift+.92f*Ease(age,0f,.058f))*
            (1f-Ease(age,.155f,.36f));

        internal void Restore()
        {
            if(Shell)Shell.SetLocalPositionAndRotation(Vector3.zero,Quaternion.identity);
            if(Action){
                Action.SetLocalPositionAndRotation(Vector3.zero,Quaternion.identity);
                Action.localScale=Vector3.one;
            }
            if(Insert){
                Insert.SetLocalPositionAndRotation(Vector3.zero,Quaternion.identity);
                Insert.localScale=Vector3.one;
            }
        }

        private static float Ease(float t,float a,float b)
        {
            float u=Mathf.Clamp01((t-a)/(b-a));
            return u*u*(3f-2f*u);
        }

        private static float Pulse(float t,float start,float peak,float end)=>
            Ease(t,start,peak)*(1f-Ease(t,peak,end));

        private static float Hold(float t,float a,float b,float c,float d)=>
            Ease(t,a,b)*(1f-Ease(t,c,d));

        internal bool Tick(double now)
        {
            if(!Gun || Gun.IsBeingDestroyed || !Shell || !Action || !Insert)return false;
            var owner=Gun.RootParentHuman;
            if(!owner || Gun.ParentSlot==null)return false;
            bool left=owner.LeftHandSlot==Gun.ParentSlot;
            if(!left && owner.RightHandSlot!=Gun.ParentSlot)return false;
            long current=electric ? Gun.Slots[0].Get()?.ReferenceId??0 : Loaded(Gun)?.ReferenceId??0;
            double until=timers.TryGetValue(Gun,out var cycle)?cycle.ReloadUntil:0;
            bool inserted=current!=0 && current!=magazine;
            float age=(float)(now-fired);
            if(inserted){
                if(Settings.SoundOn)PlayReloadSound(Gun,magazine==0 || (lastRound && age<.22f));
                // An empty pickup can reload on the host without local input.
                if(owner.IsLocalPlayer && !GameManager.RunSimulation && now>=until && now>=reloadEnd){
                    cycle=timers.GetOrCreateValue(Gun);
                    until=cycle.ReloadUntil=cycle.NextRequest=now+duration;
                }
            }
            // Remote observers see the physical swap. Keep the owner's early
            // prediction on its original clock when that swap is confirmed.
            if((until>now && until!=reloadEnd) || (inserted && now>=reloadEnd)){
                drawOld=magazine!=0 || age<.22f;
                emptyStart=magazine==0 || (lastRound && age<.22f);
                reloadEnd=until>now?until:now+duration;
            }
            magazine=current;
            float t=Mathf.Clamp01(1f-(float)((reloadEnd-now)/duration));
            float side=left?-1f:1f;
            Cycle(age,t,side);
            Pose(owner,left,now,age,t,side);
            return true;
        }
    }

    private static GunPose Track(ProjectileLauncher gun)
    {
        if(!Weapon(gun) || !OnTitan || GameManager.IsBatchMode || Application.isBatchMode)return null;
        foreach(var pose in held)if(pose.Gun==gun)return pose;
        Transform shell=gun.transform.Find(ShellName);
        if(!shell)return null;
        var added=new GunPose(gun,shell);
        held.Add(added);
        return added;
    }

    [HarmonyPostfix,HarmonyPatch(typeof(ProjectileLauncher),nameof(ProjectileLauncher.OnEnterInventory))]
    private static void Equipped(ProjectileLauncher __instance,Thing __0)
    {
        if(__0 is Human)Track(__instance);
    }

    // This is the same replicated edge that starts the native muzzle flash.
    [HarmonyPostfix,HarmonyPatch(typeof(ProjectileLauncher),nameof(ProjectileLauncher.OnInteractableUpdated))]
    private static void AnimateDischarge(ProjectileLauncher __instance,Interactable __0)
    {
        if(__0.Action==InteractableType.Activate && __0.State==1 && Track(__instance) is { } pose){
            pose.Shot();
            SpentCases.Schedule(__instance);
        }
    }

    internal static void TickMotion()
    {
        Scope.Update();
        double now=Time.timeAsDouble;
        for(int i=held.Count-1;i>=0;i--){
            if(held[i].Tick(now))continue;
            held[i].Restore();
            held.RemoveAt(i);
        }
        SpentCases.Draw();
    }

    internal static void ResetMotion()
    {
        Scope.Reset();
        SpentCases.Clear();
        foreach(var pose in held)pose.Restore();
        held.Clear();
    }
}
