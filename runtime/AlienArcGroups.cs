using System;
using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.Networking;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Items;
using HarmonyLib;
using UnityEngine;

namespace KrakenMare;

internal static partial class AlienArms
{
    // BatteryCell.GetQuantity is the charge fraction. Store real cells in
    // four native slots so each keeps its charge, damage and saved identity.
    private static bool CanGroup(BatteryCell root) =>
        IsArcCell(root) && !root.IsBeingDestroyed && !root.IsBroken &&
        root.ParentSlot?.Type!=Slot.Class.Battery && !IsArcCell(root.ParentSlot?.Parent);

    private static bool CellConflict(Thing incoming, Slot target)
    {
        if(!incoming || target==null)return false;
        if(GuardAmmo.Reject(incoming,target))return true;
        if(target.Parent && target.Parent.PrefabName==Box)
            return !IsAmmo(incoming.PrefabName) && !IsArcCell(incoming);
        if(!IsArcCell(incoming))return IsArcCell(target.Parent);
        if(IsArcCell(target.Parent) && !CanGroup((BatteryCell)target.Parent))return true;
        // No recursive groups, and exactly one cell per device/charger.
        return (target.Type==Slot.Class.Battery || IsArcCell(target.Parent)) && incoming.HasOccupiedSlot;
    }

    private static int CellCount(BatteryCell root)
    {
        int count=1;
        foreach(var slot in root.Slots)
            if(slot.Get() is BatteryCell cell && IsArcCell(cell) && cell.ParentSlot==slot && !cell.IsBeingDestroyed)count++;
        return count;
    }

    [HarmonyPostfix,HarmonyPatch(typeof(DynamicThing),nameof(DynamicThing.GetSecondaryNameText))]
    private static void GroupCount(DynamicThing __instance,ref string __result)
    {
        if(!IsArcCell(__instance))return;
        int n=CellCount((BatteryCell)__instance);
        if(n>1)__result="×"+n;
    }

    [HarmonyPostfix,HarmonyPatch(typeof(Thing),nameof(Thing.CheckOnSlot))]
    private static void RefreshGroup(Thing __instance)
    {
        if(IsArcCell(__instance) && !GameManager.IsBatchMode)
            ((BatteryCell)__instance).ParentSlot?.RefreshQuantity();
    }

    // The native drop handler skips two identical prefab hashes. Recognize
    // only this pair, then use ordinary slot moves, including on clients.
    private static bool CanCombine(Slot destination,DynamicThing source)
    {
        if(!IsArcCell(source) || destination==null || destination.IsLocked ||
            destination.Get() is not BatteryCell root || !CanGroup(root) || root==source ||
            source.IsBeingDestroyed || source.ParentSlot?.IsLocked==true ||
            source.ParentSlot?.Parent==root || root.ParentSlot!=destination)return false;
        foreach(var free in root.Slots){
            if(free.IsLocked || !free.IsEmpty())continue;
            if(!source.HasOccupiedSlot)return Slot.AllowMove(source,free);
            foreach(var sub in source.Slots)
                if(!sub.IsLocked && sub.Get() is BatteryCell single && single.ParentSlot==sub &&
                    IsArcCell(single) && Slot.AllowMove(single,free))return true;
        }
        return false;
    }

    [HarmonyPostfix,HarmonyPatch(typeof(Slot),nameof(Slot.CanInsert))]
    private static void GroupPreview(DynamicThing __0,Slot __1,ref bool __result)
    {
        if(!__result && IsArcCell(__0))__result=CanCombine(__1,__0);
    }

    [HarmonyPrefix,HarmonyPatch(typeof(Slot),nameof(Slot.PlayerInsertToFreeSlot))]
    private static bool CombineCells(Slot __instance,DynamicThing __0)
    {
        if(!IsArcCell(__0) || !IsArcCell(__instance.Get()))return true;
        if(!CanCombine(__instance,__0))return false;
        var root=__instance.Get<BatteryCell>();
        // Transfer loose members first. Send the source itself last only if
        // it will be empty. The host revalidates each move in sequence.
        int index=0;
        int remaining=CellCount((BatteryCell)__0)-1;
        foreach(var childSlot in __0.Slots){
            if(childSlot.IsLocked || childSlot.Get() is not BatteryCell member ||
                member.ParentSlot!=childSlot || !IsArcCell(member))continue;
            if(!Insert(member))return false;
            remaining--;
        }
        if(remaining==0)Insert(__0);
        return false;

        bool Insert(DynamicThing item)
        {
            while(index<root.Slots.Count){
                var target=root.Slots[index++];
                if(target.IsLocked || !target.IsEmpty())continue;
                OnServer.MoveToSlot(item,target);
                if(GameManager.RunSimulation && target.Get()!=item)return false;
                target.PlaySlotEnterUiSound();
                return true;
            }
            return false;
        }
    }

    internal static bool PackArcCells(DynamicThing root,int count,List<DynamicThing> made)
    {
        if(!GameManager.RunSimulation || NetworkManager.IsClient || made==null ||
            root is not BatteryCell first || !CanGroup(first) || first.HasOccupiedSlot ||
            count is <1 or >ArcCellLimit || first.Slots.Count!=ArcCellLimit-1)return false;
        PrepareArcCell(first);
        for(int i=0;i<count-1;i++){
            var child=OnServer.Create<BatteryCell>(ArcCell,root.CenterPosition,Quaternion.identity);
            if(!child)return false;
            made.Add(child); // The shipment owns rollback even if fitting this cell fails.
            var slot=first.Slots[i];
            if(!IsArcCell(child) || !Slot.AllowMove(child,slot))return false;
            PrepareArcCell(child);
            OnServer.MoveToSlot(child,slot);
            if(slot.Get()!=child || child.ParentSlot!=slot)return false;
        }
        return VerifyArcCells(root,count);
    }

    internal static bool VerifyArcCells(DynamicThing root,int count)
    {
        static bool Ready(BatteryCell cell)=>IsArcCell(cell) && !cell.IsBeingDestroyed &&
            !cell.IsBroken && cell.PowerMaximum==ArcCapacity && cell.PowerStored==ArcCapacity;
        if(root is not BatteryCell first || !Ready(first) || count is <1 or >ArcCellLimit ||
           first.Slots.Count!=ArcCellLimit-1)return false;
        int found=1;
        foreach(var slot in first.Slots){
            if(slot.IsEmpty())continue;
            if(slot.Get() is not BatteryCell cell || cell.ParentSlot!=slot || slot.Parent!=first ||
               !Ready(cell) || cell.HasOccupiedSlot)return false;
            found++;
        }
        return count==found;
    }
}
