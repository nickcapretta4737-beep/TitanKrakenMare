using System;
using Assets.Scripts;
using Assets.Scripts.Atmospherics;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Networking;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Clothing;
using Assets.Scripts.Objects.Entities;
using Assets.Scripts.Objects.Items;
using HarmonyLib;
using UnityEngine;

namespace KrakenMare;

// One opt-in EVA seat. The capsule itself, the human and the seat relationship
// use the ordinary game replication and save format. Only the path is scripted.
[HarmonyPatch]
internal static class MissionFlight
{
    internal const double Duration = 48d;
    internal const string PrefabId = "LanderCapsuleSmall";
    // The capsule floor sits 0.327 m below its pivot. Leave room for
    // the thrust frame and bell while keeping the entrance within reach.
    internal static readonly Vector3 SeatBase = new(0f,.95f,-.55f);
    internal const string Invitation = "Empty hand • Hold the hatch or seat for 0.5 s. Exit within 8 s to cancel.";
    private static float Orbit => Mathf.Max(1565f,PlanetaryAtmosphereSimulation.SpaceHeight+65f);
    private static bool Server => GameManager.RunSimulation && !NetworkManager.IsClient;
    private static LanderCapsule active;
    private static Interactable seatAction;
    private static BoxCollider hatch;
    private static Collider cushion,backrest,originalTarget;
    private static Vector3 originalSize;
    private static bool originalEnabled;
    private static long rider, ended, boarding;
    private static ulong owner;
    private static double launchTime;
    private static int countdown;
    private static bool migrated;
    private static bool collisions;

    // Flight and shell share one clock. A one-second spool is followed by
    // a smooth acceleration and braking curve, ending with zero velocity.
    internal static float Climb(Vector3 point, double elapsed)
    {
        float t = Mathf.Clamp01((float)((elapsed-1d)/(Duration-1d)));
        return (Orbit-point.y)*(t*t*t*(10f+t*(-15f+t*6f)));
    }

    internal static bool ClearAbove(Vector3 site)
    {
        // MissionLanding checks the first 158 m. The asteroid gravity band
        // starts at 1768 m. Never fly through it if another mod moves space.
        float bottom = site.y+157f, top = Orbit+10f;
        if (!float.IsFinite(top) || top >= 1768f || bottom >= top || WorldManager.HasGravityAtHeight(Orbit)) return false;
        return !Physics.CheckBox(new Vector3(site.x,(top+bottom)*.5f,site.z),
            new Vector3(3.25f,(top-bottom)*.5f,3.25f),Quaternion.identity,Physics.AllLayers,QueryTriggerInteraction.Ignore);
    }

    private static bool Corridor(Vector3 site)
    {
        if (!ClearAbove(site)) return false;
        // Distant structures and sleeping things may have no active collider.
        // This full pass is only done on the final boarding confirmation.
        foreach (var thing in OcclusionManager.AllThings.Active())
        {
            if (!thing || thing.IsCursor || thing.IsBeingDestroyed || thing is DynamicThing { ParentSlot: not null }) continue;
            Vector3 at = thing.CenterPosition;
            float radius = Mathf.Max(.35f,thing.Bounds.extents.magnitude);
            if (at.y + radius < site.y+150f || at.y-radius > Orbit+10f) continue;
            if (Mathf.Abs(at.x-site.x) <= radius+3.25f && Mathf.Abs(at.z-site.z) <= radius+3.25f)
                return false;
        }
        return true;
    }

    private static bool Equipped(Human person, out string reason)
    {
        reason = "An awake crew member is required for departure.";
        if (!person || person.IsCursor || person.ReferenceId <= 0 || person.IsBeingDestroyed || person.IsDead ||
            person.Unconscious || person.IsRagdoll || person.LockedToSeat || person.IsBeingDragged ||
            !person.OrganBrain || (!person.IsLocalPlayer && (!person.OrganBrain.IsOnline ||
                person.OwnerClientId == 0 || Client.Find(person.OwnerClientId)?.state != ClientState.Ready))) return false;
        reason = "You have already used your flight.";
        if (MissionLedger.HasFlown(person.OwnerClientId)) return false;
        reason = "Release anyone or anything you are dragging before boarding.";
        foreach (var other in Human.AllHumans)
            if (other && other != person && other.RootParent == person) return false;
        foreach (var slot in person.Slots)
            if (slot.Get() is { } carried && carried && (carried is Human || carried.IsBeingDragged)) return false;

        if (person.IsArtificial)
        {
            reason = "Check your robot battery. EVA requires charge above critical.";
            var battery = person.RobotBattery;
            if (!battery || battery.IsBroken || battery.IsEmpty || battery.IsCritical) return false;
        }
        else
        {
            // Expedition and armoured hardsuits implement ISuit through Suit.
            // Their OnOff switch is the A/C, independent of life support.
            var worn=person.SuitSlot?.Get();
            reason = "Wear a sealed EVA suit. Repair any suit leak or damage.";
            if (!worn || worn is not ISuit suit || worn.IsBroken || worn.IsLeaking) return false;
            reason = "Fit a working suit battery with charge above critical.";
            var cell=suit.BatterySlot?.Get<BatteryCell>();
            if (!worn.Powered || !cell || cell.IsBroken || cell.IsEmpty || cell.IsCritical) return false;
            reason = "Close your helmet and repair any helmet leak or damage.";
            if (!person.HasInternals || !person.InternalsOn || !person.HeadAsSpaceHelmet ||
                person.HeadAsSpaceHelmet.IsOpen || person.HeadAsSpaceHelmet.IsBroken || person.HeadAsSpaceHelmet.IsLeaking) return false;
            bool zrilian = person.OrganLungs is LungsZrilian;
            reason = (zrilian ? "Volatiles" : "Oxygen")+" required. Check for 16 kPa in the helmet and 100 kPa in the tank.";
            var tank=suit.AirTankSlot?.Get<GasCanister>();
            if (!person.OrganLungs || person.BreathingAtmosphere == null ||
                !tank || tank.IsBroken || tank.InternalAtmosphere == null) return false;
            var gas = zrilian ? Chemistry.GasType.Methane : person.OrganLungs.BreathedType;
            if (!(person.BreathingAtmosphere.PartialPressure(gas).ToFloat() >= 16f) ||
                !(tank.InternalAtmosphere.PartialPressure(gas).ToFloat() >= 100f)) return false;
        }
        reason = "Equip a working jetpack with propellant or battery power above critical.";
        return person.TryGetJetpack(out var pack) && pack && !pack.IsBroken &&
            pack.HasPropellent && !pack.PropellantCritical && !pack.PowerCritical;
    }

    private static string Label(long id, long who) => $"BW EVA {id:X}/{who:X}";

    private static bool AtSite(MissionState s) => s != null && MissionControl.Story &&
        Titan.IsWorld(WorldManager.CurrentWorldId) && s.Job == MissionControl.LastWatch &&
        float.IsFinite(s.Point.sqrMagnitude) && s.Point.y >= 0 && s.Point.y < 512 &&
        Mathf.Abs(s.Point.x)<1840f && Mathf.Abs(s.Point.z)<1840f;

    private static bool HostAt(MissionState s) => Server && ReferenceEquals(s,MissionControl.Host) && AtSite(s) &&
        GameManager.GameState == GameState.Running && !WorldManager.IsGamePaused;

    internal static bool Land(MissionState s, out string reason)
    {
        reason = "Capsule deployment failed. Call the flight again.";
        if (!HostAt(s) || s.Stage is not (2 or 3) || s.Capsule != 0 || s.Rider != 0 || active) return false;
        LanderCapsule pod = null;
        try
        {
            pod = OnServer.Create<LanderCapsule>(PrefabId,s.Point+SeatBase,Quaternion.identity);
            if (!pod || pod.ReferenceId <= 0 || pod.Slots.Count < 2 || pod.HasOccupiedSlot ||
                !pod.ActiveRigidbody || pod.InteractLock == null || pod.InteractOpen == null ||
                pod.Slots[1] == null || !pod.Slots[1].Location || pod.Slots[1].Parent != pod) return false;
            pod.RenameThing(Label(pod.ReferenceId,0));
            // An open pod has a real, accessible SeatSlot and no ejectable
            // door. Closed pods trigger the game's entry sequence on reload.
            OnServer.Interact(pod.InteractOpen,1,true);
            if (pod.IsLocked) OnServer.Interact(pod.InteractLock,0,true);
            if (!pod.IsOpen || pod.IsLocked || pod.IsDescending) return false;
            Attach(pod,0);
            Hold(s.Point+SeatBase);
            s.Capsule = pod.ReferenceId;
            reason = Invitation;
            return true;
        }
        catch (Exception ex)
        {
            Debug.LogWarning("Blackwater capsule deployment unavailable. "+ex);
            return false;
        }
        finally
        {
            if (pod && s.Capsule == 0)
            {
                if (active == pod) Release();
                if (!pod.HasOccupiedSlot) OnServer.Destroy(pod);
            }
        }
    }

    internal static bool Recall(MissionState s, out string reason)
    {
        reason = "Empty the return capsule before recall.";
        if (!HostAt(s) || s.Stage != 3 || s.Rider != 0) return false;
        if (s.Capsule > 0 && Thing.TryFind<LanderCapsule>(s.Capsule,out var pod) && pod && !pod.IsBeingDestroyed)
        {
            if (pod.HasOccupiedSlot || pod.IsBeingDragged || pod.ParentSlot != null) return false;
            if (pod == active) Release();
            // A missing or renamed lander must never authorize deleting an
            // unrelated capsule. Allow clearing a stale order without it.
            if (pod.PrefabName == PrefabId && pod.CustomName == Label(s.Capsule,0) &&
                (pod.Position-s.Point-SeatBase).sqrMagnitude < 1f) OnServer.Destroy(pod);
        }
        boarding = s.Capsule = 0;
        return true;
    }

    // Native slot interactions carry both a network sender and a source
    // thing. Only the owner can volunteer a remote passenger for this seat.
    [HarmonyPrefix, HarmonyPatch(typeof(InteractionMessage),nameof(InteractionMessage.Process))]
    private static bool OwnSeat(InteractionMessage __instance, long __0)
    {
        if (!Server || !__instance.InteractWith || !active || active.ReferenceId != __instance.DestinationId)
            return true;
        var client = Client.Find(__0);
        return client != null && client.state == ClientState.Ready &&
            Thing.TryFind<Human>(__instance.SourceId,out var person) && person &&
            person.OwnerClientId == client.ClientId && __instance.SourceSlotId >= 0 &&
            __instance.SourceSlotId < person.Slots.Count;
    }

    // Only the designated return pod has this boarding target. The stock
    // seat has no selectable collider, although Slot2 handles Get In.
    [HarmonyPostfix,HarmonyPatch(typeof(Thing),nameof(Thing.GetInteractable),typeof(Collider))]
    private static void BoardingTarget(Thing __instance,Collider __0,ref Interactable __result)
    {
        if(!ReferenceEquals(__instance,active) || rider!=0 || seatAction==null || !__0)return;
        if(__0==hatch || __0==cushion || __0==backrest)__result=seatAction;
    }

    // Keep the native Get In interaction, so a direct, empty-hand hold
    // seats the human via OnServer.MoveToSlot. Dragging a body into a seat,
    // reloading a save, or pressing a terminal button cannot start a flight.
    [HarmonyPrefix, HarmonyPatch(typeof(LanderCapsule),nameof(LanderCapsule.InteractWith))]
    private static bool CheckSeat(LanderCapsule __instance, ref Interactable __0, Interaction __1, bool __2,
        ref Thing.DelayedActionInstance __result, out Human __state)
    {
        __state = null;
        if (!active || active != __instance) return true;
        if (__0?.Action==InteractableType.Open && rider==0 && seatAction!=null)__0=seatAction;
        if (__0?.Action is InteractableType.Open or InteractableType.Lock or InteractableType.Mode)
        {
            __result = new Thing.DelayedActionInstance { ActionMessage="Return capsule" }.Fail("Automatic flight controls.");
            return false;
        }
        if (__0?.Action != InteractableType.Slot2) return true;
        // Preserve native rescue/removal for incapacitated occupants.
        if (rider == 0 && active.Slots[1].Get() is Human current && current &&
            (current.IsDead || current.Unconscious || !current.OrganBrain || !current.IsLocalPlayer && !current.OrganBrain.IsOnline))
            return true;
        string reason = "Board the empty capsule with an empty hand.";
        if (rider == 0 && active.Slots[1].IsEmpty() && active.IsOpen && !active.IsLocked &&
            __1.SourceThing is Human player && player && player.ParentSlot == null &&
            __1.SourceSlot != null && (__1.SourceSlot == player.LeftHandSlot || __1.SourceSlot == player.RightHandSlot) &&
            !__1.SourceSlot.Get() && (active.CenterPosition-player.CenterPosition).sqrMagnitude <= 16f &&
            (!Server || !__2 || HostAt(MissionControl.Host) && MissionControl.Host.Stage == 3 && Equipped(player,out reason)))
        {
            __state = player;
            return true;
        }
        if (Server && __2 && rider == 0 && active.Slots[1].IsEmpty() && MissionControl.Host is { } s && s.Note!=reason){
            s.Note=reason;
            s.Serial++;
        }
        __result = new Thing.DelayedActionInstance { ActionMessage="Board return capsule" }.Fail(reason);
        return false;
    }

    [HarmonyPostfix, HarmonyPatch(typeof(LanderCapsule),nameof(LanderCapsule.InteractWith))]
    private static void ArmSeat(LanderCapsule __instance, bool __2, Human __state, Thing.DelayedActionInstance __result)
    {
        if (!__state || __result == null || __result.IsDisabled) return;
        __result.ActionMessage = "Hold to board • launch in 8 s";
        if (!__2 || !Server || active != __instance) return;
        if(!Seated(active,__state.ReferenceId))
        {
            if(MissionControl.Host is { } s)s.Note="Could not enter the seat. Stand near the hatch and hold with an empty hand.";
            return;
        }
        boarding = __state.ReferenceId;
        owner = __state.OwnerClientId;
        countdown = 0;
        launchTime = Titan.SurfaceTime + 8d;
    }

    internal static Human Departing(MissionState s,double now)
    {
        if (!HostAt(s) || s.Stage != 3 || s.Rider != 0) return null;
        if (s.Capsule == 0 && !migrated)
        {
            // Older saves used a visual-only landed ship.
            migrated = true;
            if (!MissionLanding.StillClear(s.Point,s.Surface)) s.Note = "Site blocked. Recall and call again.";
            else { Land(s,out var note); s.Note = note; }
        }
        if (!active || active.ReferenceId != s.Capsule)
        {
            if (s.Capsule != 0) s.Note = "Return capsule unavailable. Recall and call again.";
            return null;
        }
        if (boarding == 0) return null;
        if (!Seated(active,boarding) || active.Slots[1].Get() is not Human pilot || pilot.OwnerClientId != owner ||
            pilot.IsDead || pilot.Unconscious || !pilot.OrganBrain || (!pilot.IsLocalPlayer && !pilot.OrganBrain.IsOnline))
        {
            boarding = 0;
            s.Note = Invitation;
            return null;
        }
        int seconds = (int)Math.Ceiling(launchTime-now);
        if (seconds <= 0) return pilot;
        if (seconds != countdown)
        {
            countdown = seconds;
            s.Note = $"Launch in {seconds} s. Exit to cancel. Other crew, clear the pad.";
        }
        return null;
    }

    internal static bool Begin(MissionState s, Human caller, out string reason)
    {
        reason = "Board the return capsule and stay seated for 8 seconds.";
        if (!HostAt(s) || s.Stage != 3 || !active || active.ReferenceId != s.Capsule || !caller ||
            s.Rider != 0 || rider != 0 || boarding == 0 || boarding != caller.ReferenceId ||
            owner != caller.OwnerClientId || Titan.SurfaceTime < launchTime || !Seated(active,boarding)) return false;
        // A failed launch requires fresh consent after the fault is fixed.
        boarding = 0;
        if (!Equipped(caller,out reason)) return false;
        reason = "Launch zone blocked or flooded. Clear the area, then exit and board again.";
        if (!MissionLanding.StillClear(s.Point,s.Surface,out _,active,caller) || !Corridor(s.Point)) return false;
        reason = "Seat lock failed. Exit and board again.";
        try
        {
            OnServer.Interact(active.InteractLock,1,true);
            if (!active.IsLocked || !Seated(active,caller.ReferenceId)) return false;
            active.RenameThing(Label(active.ReferenceId,caller.ReferenceId));
            rider = s.Rider = caller.ReferenceId;
            return true;
        }
        catch (Exception ex)
        {
            Debug.LogWarning("Blackwater boarding unavailable. "+ex);
            return false;
        }
        finally
        {
            if (rider == 0 && active && active.IsLocked) OnServer.Interact(active.InteractLock,0,true);
        }
    }

    private static void Attach(LanderCapsule pod,long who)
    {
        // A partially loaded pod can still be missing its seat or trigger.
        // Validate before claiming it so Release cannot overwrite native
        // collider settings with defaults from a failed attachment.
        var action=pod.Interactables.Find(a=>a.Action==InteractableType.Slot2);
        var trigger=pod.InteractOpen?.Collider as BoxCollider;
        if(!trigger || action==null)throw new InvalidOperationException("Return capsule has no hatch or seat action.");
        active = pod;
        rider = who;
        collisions = pod.ActiveRigidbody.detectCollisions;
        seatAction=action;
        hatch=trigger;
        originalTarget=seatAction.Collider;
        originalSize=hatch.size;
        originalEnabled=hatch.enabled;
        foreach(var box in pod.GetComponentsInChildren<BoxCollider>(true))
        {
            if(box.name=="SeatBoxCollider1")cushion=box;
            else if(box.name=="SeatBoxCollider2")backrest=box;
        }
        // Keep the original interaction ID on the wire. GetSelection needs
        // an actual collider and cached bounds for the cursor highlight.
        if(hatch.isTrigger)hatch.size=new Vector3(.72f,.94f,.18f);
        seatAction.Collider=hatch;
        seatAction.CacheBounds();
        pod.InteractOpen.CacheBounds();
        BoardingAccess(who==0);
    }

    private static void BoardingAccess(bool waiting)
    {
        if(!hatch)return;
        // OnFinishedLoad disables this trigger on every open capsule.
        if(hatch.gameObject.activeSelf!=waiting)hatch.gameObject.SetActive(waiting);
        if(waiting && !hatch.enabled)hatch.enabled=true;
    }

    private static bool Seated(LanderCapsule pod,long who) =>
        pod && !pod.IsBeingDestroyed && pod.PrefabName == PrefabId && pod.ParentSlot == null &&
        !pod.IsBeingDragged && pod.ActiveRigidbody && pod.Slots.Count > 1 &&
        pod.Slots[1].Get() is Human passenger && passenger && passenger.ReferenceId == who &&
        passenger.ParentSlot == pod.Slots[1];

    private static void Hold(Vector3 at)
    {
        var body = active.ActiveRigidbody;
        if (!body.isKinematic)
        {
            body.velocity = body.angularVelocity = Vector3.zero;
            body.isKinematic = true;
        }
        active.IsKinematic = true;
        body.useGravity = false;
        // Keep the native interaction surfaces live until launch.
        body.detectCollisions = rider == 0;
        body.position = at;
        body.rotation = Quaternion.identity;
        active.SnapTransform(at,Quaternion.identity);
    }

    private static void Release()
    {
        var pod = active;
        BoardingAccess(false);
        if(hatch)
        {
            hatch.size=originalSize;
            hatch.enabled=originalEnabled;
            if(pod)pod.InteractOpen?.CacheBounds();
        }
        if(seatAction!=null)
        {
            seatAction.Collider=originalTarget;
            if(originalTarget)seatAction.CacheBounds();
        }
        hatch=null;
        seatAction=null;
        cushion=backrest=originalTarget=null;
        active = null;
        if (pod && rider > 0) ended = pod.ReferenceId;
        boarding = 0;
        rider = 0;
        if (!pod || pod.IsBeingDestroyed) return;
        if (Server && pod.IsLocked) OnServer.Interact(pod.InteractLock,0,true);
        var body = pod.ActiveRigidbody;
        if (!body) return;
        body.detectCollisions = collisions;
        if (pod.ParentSlot != null) return;
        body.useGravity = WorldManager.HasGravityAtHeight(pod.Position.y);
        if (Server || !pod.IsOccluded)
        {
            pod.IsKinematic = false;
            body.isKinematic = false;
            body.velocity = body.angularVelocity = Vector3.zero;
            pod.ResetInterpolation();
        }
    }

    internal static void Tick(MissionState s,double now)
    {
        bool match = AtSite(s) && s.Capsule > 0 && double.IsFinite(now-s.Start);
        if (active && (!match || s.Capsule != active.ReferenceId)) Release();
        if (!match || ended == s.Capsule) return;
        if (s.Stage == 5 && active && rider > 0 && Seated(active,rider))
            Hold(s.Point+SeatBase+Vector3.up*Climb(s.Point,Duration));
        bool waiting = s.Stage == 3 && s.Rider == 0;
        if (!waiting && (s.Stage != 4 || s.Rider <= 0))
        {
            if (active) Release();
            return;
        }
        try
        {
            if (!active)
            {
                // A late join can deliver mission state before the native pod,
                // its name or its seat. Only the host owns the saved label.
                if (!Thing.TryFind<LanderCapsule>(s.Capsule,out var pod) || !pod || pod.IsBeingDestroyed ||
                    pod.PrefabName != PrefabId || !pod.ActiveRigidbody || pod.ParentSlot != null ||
                    pod.IsBeingDragged || pod.IsDescending || pod.Slots.Count < 2 || pod.Slots[1]?.Parent!=pod ||
                    (waiting && !pod.IsOpen) ||
                    (Server && pod.CustomName != Label(s.Capsule,s.Rider)) ||
                    (!waiting && !Seated(pod,s.Rider))) return;
                Vector3 delta = pod.Position-(s.Point+SeatBase);
                if (!float.IsFinite(delta.sqrMagnitude) || delta.x*delta.x+delta.z*delta.z > 4f ||
                    (waiting && Mathf.Abs(delta.y) > 2f)) return;
                Attach(pod,s.Rider);
                if (Server && waiting)
                    s.Note = !pod.Slots[1].IsEmpty() ? "Exit and board again to start the launch countdown." : Invitation;
            }
            if (waiting)
            {
                if (active.IsBeingDestroyed || active.ParentSlot != null || active.IsBeingDragged ||
                    active.IsDescending || !active.IsOpen || !active.ActiveRigidbody)
                {
                    Release();
                    return;
                }
                if (Server && active.IsLocked) OnServer.Interact(active.InteractLock,0,true);
                BoardingAccess(true);
                var body = active.ActiveRigidbody;
                Vector3 target = s.Point+SeatBase;
                if (!body.isKinematic || !body.detectCollisions || (body.position-target).sqrMagnitude > .0001f ||
                    Quaternion.Angle(body.rotation,Quaternion.identity) > .1f) Hold(target);
                return;
            }
            if (!Seated(active,s.Rider) || (rider != 0 && rider != s.Rider))
            {
                Release();
                return;
            }
            rider = s.Rider;
            BoardingAccess(false);
            if (Server && !active.IsLocked) OnServer.Interact(active.InteractLock,1,true);
            double elapsed = now-s.Start;
            Hold(s.Point+SeatBase+Vector3.up*Climb(s.Point,elapsed));
            if (elapsed >= Duration) Release();
        }
        catch (Exception ex)
        {
            Release();
            Debug.LogWarning("Blackwater EVA seat returned to native control. "+ex);
        }
    }

    // The native capsule save does not include its kinematic state. If the
    // mission ledger is ever absent, restore a stationary, unlocked seat in
    // zero gravity instead of a locked passenger falling from mid-ascent.
    [HarmonyPostfix, HarmonyPatch(typeof(LanderCapsule),nameof(LanderCapsule.SerializeSave))]
    private static void SafeSave(LanderCapsule __instance, ThingSaveData __result)
    {
        var state = MissionControl.Host;
        if (!Server || !active || __instance != active || __result == null ||
            state == null || state.Stage is not (3 or 4) || state.Capsule != active.ReferenceId ||
            state.Rider != rider || (state.Stage == 4 && !Seated(active,rider))) return;
        __result.WorldPosition = state.Point+SeatBase;
        if (state.Stage == 4) __result.WorldPosition += Vector3.up*Climb(state.Point,Duration);
        __result.WorldRotation = Quaternion.identity;
        bool open = false;
        foreach (var entry in __result.States)
        {
            if (entry.StateName == "Lock" || entry.StateName == "Mode") entry.State = 0;
            if (entry.StateName == "Open") { entry.State = 1; open = true; }
        }
        if (!open) __result.States.Add(new InteractableState { StateName = "Open", State = 1 });
    }

    internal static void Reset()
    {
        Release();
        ended = 0;
        migrated = false;
    }
}
