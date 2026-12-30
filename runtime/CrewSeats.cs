using System;
using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.Networking;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Entities;
using Assets.Scripts.Objects.Structures;
using HarmonyLib;
using UnityEngine;
using SupportPose = KrakenMare.CrewRemains.SupportPose;

namespace KrakenMare;

// Use the same real slot that an astronaut occupies. This keeps occupancy,
// removal and late joins in the game's inventory and save system.
[HarmonyPatch]
internal static class CrewSeats
{
    private static bool Furniture(Seat seat) => seat && seat.Slots is { Count: > 0 } &&
        seat.PrefabName is "StructureChair" or "StructureChairThickSingle" or "StructureSingleBed";

    private static bool Crew(HumanSkull skull) =>
        skull && skull.CustomName is "BW07 / Ellis" or "BW09 / Park";

    internal static void Furnish(HumanSkull skull, List<Structure> built)
    {
        if (!Crew(skull)) return;
        string label = skull.CustomName == "BW07 / Ellis" ? "07 / Ellis" : "Mess / Park";
        try
        {
            foreach (var part in built)
            {
                if (part is not Seat seat || !Furniture(seat) || seat.CustomName != label) continue;
                var slot = seat.SeatSlot;
                if (slot == null || slot.IsLocked || slot.Get() || !skull.CanEnter(slot)) break;
                OnServer.MoveToSlot(skull, slot);
                if (skull.ParentSlot == slot) return;
                break;
            }
            Debug.LogWarning("Kraken Mare could not place the remains at " + label);
        }
        catch (Exception error)
        {
            // The loose keepsake is still recoverable if an optional prop changes.
            Debug.LogWarning("Kraken Mare crew placement at " + label + " failed. " + error.Message);
        }
    }

    [HarmonyPrefix, HarmonyPatch(typeof(Seat), nameof(Seat.InteractWith))]
    private static bool Move(Seat __instance, Interactable __0, Interaction __1, bool __2,
        ref Thing.DelayedActionInstance __result)
    {
        if (__0?.Action != InteractableType.Slot1 || !Furniture(__instance) ||
            __0.Slot == null || __0.Slot != __instance.SeatSlot || !Titan.IsWorld(WorldManager.CurrentWorldId) ||
            __1.SourceThing is not Human human || !human) return true;
        var hand = __1.SourceSlot;
        if (hand == null || hand != human.LeftHandSlot && hand != human.RightHandSlot) return true;
        var slot = __0.Slot;
        bool placing = Crew(hand.Get() as HumanSkull);
        if (!placing && !Crew(slot.Get() as HumanSkull)) return true;
        var skull = (HumanSkull)(placing ? hand.Get() : slot.Get());
        var destination = placing ? slot : hand;
        var action = new Thing.DelayedActionInstance
        {
            Duration = .65f,
            ActionMessage = (placing ? "Place remains of " : "Retrieve remains of ") + skull.CustomName
        };
        if (destination.Get())
            __result = action.Fail(placing ? "Already occupied." : "Use an empty hand.");
        else if (human.IsDead || human.Unconscious || human.ParentSlot != null ||
            human.GridController != __instance.GridController || (human.CenterPosition-__instance.CenterPosition).sqrMagnitude > 16f ||
            slot.IsLocked || hand.IsLocked || __instance.IsBeingDestroyed || skull.IsBeingDestroyed ||
            placing && (!__instance.IsStructureCompleted || __instance.IsBroken) ||
            skull.ParentSlot != (placing ? hand : slot) || !skull.CanEnter(destination))
            __result = action.Fail("Cannot move the remains here.");
        else
        {
            if (__2 && GameManager.RunSimulation && !NetworkManager.IsClient)
            {
                OnServer.MoveToSlot(skull, destination);
                if (skull.ParentSlot != destination)
                {
                    __result = action.Fail("The remains could not be moved.");
                    return false;
                }
            }
            __result = action.Succeed();
        }
        return false;
    }

    internal static bool TryPose(HumanSkull owner, out SupportPose pose, out Vector3 origin, out Quaternion rotation)
    {
        pose = SupportPose.Floor;
        origin = default;
        rotation = Quaternion.identity;
        if (owner.ParentSlot?.Parent is not Seat seat || !Furniture(seat) ||
            owner.ParentSlot != seat.SeatSlot || seat.SeatSlot.Get() != owner) return false;
        // The slot is a tilted animation pivot. Anchor against the actual
        // seat cushion or mattress in the furniture's own coordinate frame.
        pose = seat.PrefabName switch
        {
            "StructureChair" => SupportPose.Chair,
            "StructureChairThickSingle" => SupportPose.ThickChair,
            _ => SupportPose.Bed
        };
        var frame = seat.ThingTransform;
        bool chair = pose != SupportPose.Bed;
        // Put the pelvis on the cushion and the shins just beyond its lip.
        // The bed pillow peaks above the mattress, under the back of the skull.
        origin = frame.TransformPoint(chair
            ? new Vector3(-.25f, CrewRemains.CushionHeight(pose), pose == SupportPose.Chair ? .402f : .290f)
            : new Vector3(.17f,.40f,.25f));
        rotation = chair ? frame.rotation : frame.rotation * Quaternion.Euler(0,90,0);
        var head = chair ? new Vector3(.052f,.792f,.053f) * CrewRemains.BodyScale : new Vector3(0,.196f,0);
        var tilt = chair ? Quaternion.Euler(28f,-13f,-12f) :
            Quaternion.Euler(-90f,0f,0f) * Quaternion.AngleAxis(19f,Vector3.up);
        owner.transform.SetPositionAndRotation(origin + rotation * head, rotation * tilt);
        return true;
    }
}
