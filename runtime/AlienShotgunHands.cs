using Assets.Scripts;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Inventory;
using Assets.Scripts.Networking;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Entities;
using Assets.Scripts.Objects.Weapons;
using HarmonyLib;

namespace KrakenMare;

internal static partial class AlienArms
{
    private const string NeedBothHands="This gun needs both hands. Stow the other item first.";
    private static bool TwoHands(string id)=>id is Shotgun or Sniper;

    // Keep exactly one native gun and one inventory parent. The reservation
    // follows the gun, so dropping, stowing or transferring it frees both hands.
    private static Slot OppositeHand(Slot hand)
    {
        if(hand?.Parent is not Human owner)return null;
        return hand==owner.LeftHandSlot ? owner.RightHandSlot :
            hand==owner.RightHandSlot ? owner.LeftHandSlot : null;
    }

    private static bool HasSupport(ProjectileLauncher gun) =>
        gun && (!TwoHands(gun.PrefabName) ||
            (gun.ParentSlot?.Get()==gun && OppositeHand(gun.ParentSlot)?.IsEmpty()==true));

    private static bool HandConflict(Thing incoming,Slot hand)
    {
        var other=OppositeHand(hand)?.Get();
        // A transfer directly from one hand to the other vacates the source.
        return other && incoming && other!=incoming &&
            (TwoHands(other.PrefabName) || TwoHands(incoming.PrefabName)) &&
            GameManager.GameState==GameState.Running && OnTitan;
    }

    // MoveToSlot also runs during native save restoration and on clients as
    // individual item updates arrive out of order. Only the running simulation
    // can reject an actual inventory change. Check client requests separately.
    [HarmonyPostfix,HarmonyPatch(typeof(Thing),nameof(Thing.CanEnter),typeof(Slot))]
    private static void CheckSupportSlot(Thing __instance,Slot __0,ref CanEnterResult __result)
    {
        if(__result && GameManager.RunSimulation && HandConflict(__instance,__0))
            __result=CanEnterResult.Fail(NeedBothHands);
    }

    [HarmonyPrefix,HarmonyPatch(typeof(OnServer),nameof(OnServer.MoveToSlot))]
    private static bool RequestHandMove(DynamicThing __0,Slot __1)=>!HandConflict(__0,__1) &&
        (GameManager.GameState!=GameState.Running || !CellConflict(__0,__1) ||
         // A client still sees the members it just sent ahead of their
         // outer cell. Only the host knows whether all preceding moves took.
         (!GameManager.RunSimulation && NetworkManager.IsClient && IsArcCell(__0) && IsArcCell(__1?.Parent)));

    // Keep client drag-and-drop previews consistent without vetoing a
    // server transform update at DynamicThing.MoveToSlot.
    [HarmonyPrefix,HarmonyPatch(typeof(Slot),nameof(Slot.AllowMove))]
    private static bool PreviewHandMove(DynamicThing __0,Slot __1)=>
        GameManager.RunSimulation || (!HandConflict(__0,__1) && !CellConflict(__0,__1));

    [HarmonyPrefix,HarmonyPatch(typeof(Slot),nameof(Slot.AllowSwap),typeof(Slot),typeof(DynamicThing))]
    private static bool PreviewWorldSwap(Slot __0,DynamicThing __1)=>
        GameManager.RunSimulation || (!HandConflict(__1,__0) && !CellConflict(__1,__0));

    [HarmonyPrefix,HarmonyPatch(typeof(Slot),nameof(Slot.AllowSwap),typeof(Slot),typeof(Slot))]
    private static bool PreviewHandSwap(Slot __0,Slot __1)=>
        GameManager.RunSimulation || (!HandConflict(__0?.Get(),__1) && !HandConflict(__1?.Get(),__0) &&
            !CellConflict(__0?.Get(),__1) && !CellConflict(__1?.Get(),__0));

    private static Slot SwapSlot(Thing owner,int index) =>
        owner && index>=0 && index<owner.Slots.Count ? owner.Slots[index] : null;

    // Native swaps put the first item on the ground before validating the
    // second move. Reject the whole swap first, including slot-to-world swaps.
    [HarmonyPrefix,HarmonyPatch(typeof(OnServer),nameof(OnServer.SwapSlots),
        typeof(long),typeof(long),typeof(int),typeof(int))]
    private static bool RequestHandSwap(long __0,long __1,int __2,int __3)
    {
        if(!OnTitan || GameManager.GameState!=GameState.Running)return true;
        var first=Thing.Find(__0);
        var second=Thing.Find(__1);
        var a=SwapSlot(first,__2);
        var b=SwapSlot(second,__3);
        var itemA=__2<0?first:a?.Get();
        var itemB=__3<0?second:b?.Get();
        return !HandConflict(itemA,b) && !HandConflict(itemB,a) &&
               !WeaponSlotConflict(itemA,b) && !WeaponSlotConflict(itemB,a);
    }

    // Dragging creates a physics joint directly and bypasses CanEnter.
    [HarmonyPrefix,HarmonyPatch(typeof(DraggableThing),nameof(DraggableThing.InteractWith))]
    private static bool DragWithFreeHand(DraggableThing __instance,Interactable __0,Interaction __1,
        ref Thing.DelayedActionInstance __result)
    {
        if(__0?.Action!=__instance.DraggingAction || __instance.IsChild ||
           !HandConflict(__instance,__1.SourceSlot))return true;
        __result=new Thing.DelayedActionInstance{ActionMessage=__0.ContextualName}.Fail(NeedBothHands);
        return false;
    }

    [HarmonyPrefix,HarmonyPatch(typeof(Human),nameof(Human.DragInto))]
    private static bool CarryWithFreeHand(Human __instance,Slot __0,ref Thing.DelayedActionInstance __result)
    {
        if(!HandConflict(__instance,__0))return true;
        __result=new Thing.DelayedActionInstance{ActionMessage="Drag"}.Fail(NeedBothHands);
        return false;
    }

    [HarmonyPrefix,HarmonyPatch(typeof(MoveToSlotMessage),nameof(MoveToSlotMessage.Process))]
    private static bool CheckHostDrag(MoveToSlotMessage __instance)
    {
        if(!__instance.Drag || !GameManager.RunSimulation || !OnTitan)return true;
        var hand=SwapSlot(Thing.Find(__instance.ParentId),__instance.SlotId);
        var incoming=Thing.Find(__instance.ChildId);
        return !HandConflict(incoming,hand) && !WeaponSlotConflict(incoming,hand);
    }

    // Keep the trigger hand active, including after a quick-transfer or a
    // previous save. An old save with a second item can still stow either one.
    [HarmonyPrefix,HarmonyPatch(typeof(HumanHandsBehaviour),nameof(HumanHandsBehaviour.SwapHands))]
    private static bool KeepTriggerHand()
    {
        if(!InventoryManager.Instance || !OnTitan)return true;
        var gun=InventoryManager.ActiveHandSlot?.Get<ProjectileLauncher>();
        return !gun || !TwoHands(gun.PrefabName) || !HasSupport(gun);
    }

    [HarmonyPrefix,HarmonyPriority(Priority.First),HarmonyPatch(typeof(InventoryManager),"CheckDisplaySlotInput")]
    private static void SelectTriggerHand(InventoryManager __instance)
    {
        if(__instance.ActiveHand?.Slot?.IsEmpty()!=true || __instance.IsUsingSmartTool ||
           __instance.InactiveHand?.Slot?.Get<ProjectileLauncher>() is not { } gun ||
           !TwoHands(gun.PrefabName) || !OnTitan || !HasSupport(gun))return;
        var owner=InventoryManager.ParentHuman;
        if(owner && owner.HumanHandsBehaviour && owner==gun.ParentSlot.Parent)owner.SwapHands();
    }
}
