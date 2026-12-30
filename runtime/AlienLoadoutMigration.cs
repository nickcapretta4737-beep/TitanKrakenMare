using System;
using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Clothing;
using Assets.Scripts.Objects.Entities;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.Objects.Structures;
using Assets.Scripts.Serialization;
using HarmonyLib;
using UnityEngine;

namespace KrakenMare;

internal static partial class AlienArms
{
    // At this point the host has reserved every saved reference ID but has
    // not started DynamicThing.DeserializeSave, which indexes parent.Slots
    // directly. Convert old shared ammunition inside guns in memory, then
    // move any extra slots from the first four-magazine release.
    [HarmonyPrefix,HarmonyPatch(typeof(XmlSaveLoad),"LoadInNetworks",typeof(XmlSaveLoad.WorldData))]
    private static void MigrateMagazines(XmlSaveLoad.WorldData __0)
    {
        if(!GameManager.RunSimulation || !Titan.IsWorld(__0?.WorldSetting?.Id) ||
           __0.GetThings() is not { } things)return;
        try{
            var guns=new Dictionary<long,string>();
            foreach(var record in things)
                if(record is DynamicThingSaveData { ReferenceId:>0, PrefabName:Pistol or Smg or Shotgun })
                    guns[record.ReferenceId]=AmmoFor(record.PrefabName);
            if(guns.Count==0)return;
            var spares=new List<DynamicThingSaveData>();
            foreach(var record in things){
                if(record is not DynamicThingSaveData { ReferenceId:>0, PrefabName:Magazine,
                   ParentSlotId:>=0 and <=3, Dragged:false } mag ||
                   !guns.TryGetValue(mag.ParentReferenceId,out var required))continue;
                mag.PrefabName=required;
                if(mag.ParentSlotId>0)spares.Add(mag);
            }
            // A 0.5.3 pump could hold ten rounds. Retain the first six and
            // route the balance through the same storage plan as legacy spares.
            var overflow=new List<(StackableSaveData Loaded,StackableSaveData Spare)>();
            foreach(var record in things){
                if(record is not StackableSaveData {ParentSlotId:0,Dragged:false,PrefabName:Slugs} stack ||
                   !guns.TryGetValue(stack.ParentReferenceId,out var type) || type!=Slugs ||
                   stack.Quantity<=LoadLimit(Shotgun))continue;
                long id;
                lock(Referencable.NextReferenceIdLock){
                    if(Referencable.NextReferenceId<=0 || Referencable.NextReferenceId==long.MaxValue)
                        throw new InvalidOperationException("No free reference for excess slugs.");
                    id=Referencable.NextReferenceId++;
                }
                var extra=new StackableSaveData{
                    ReferenceId=id,ParentReferenceId=stack.ParentReferenceId,ParentSlotId=1,
                    PrefabName=Slugs,Quantity=stack.Quantity-LoadLimit(Shotgun),
                    WorldPosition=stack.WorldPosition,WorldRotation=Quaternion.identity,
                    CustomColorIndex=stack.CustomColorIndex,OwnerSteamId=stack.OwnerSteamId,
                    DamageState=stack.DamageState,Indestructable=stack.Indestructable
                };
                overflow.Add((stack,extra));
                spares.Add(extra);
            }
            if(spares.Count==0)return;

            // If the original first magazine was spent, the next one was
            // already the active magazine in 0.5.0. Preserve that order.
            spares.Sort((a,b)=>a.ParentReferenceId!=b.ParentReferenceId ?
                a.ParentReferenceId.CompareTo(b.ParentReferenceId) : a.ParentSlotId.CompareTo(b.ParentSlotId));
            new LegacyMagazines().Transfer(things,spares);
            foreach(var pair in overflow)pair.Loaded.Quantity-=pair.Spare.Quantity;
        }catch(Exception error){
            Debug.LogWarning("Titan could not migrate the old gun inventory. "+error);
        }
    }

    private sealed class LegacyMagazines
    {
        private readonly Dictionary<long,ThingSaveData> byId=new();
        private readonly Dictionary<(long Parent,int Slot),DynamicThingSaveData> occupied=new();
        private readonly Dictionary<DynamicThingSaveData,(long Parent,int Slot,Vector3 Drop)> plan=new();
        private readonly List<DynamicThingSaveData> cases=new();
        private readonly CardboardBox box=Prefab.Find<CardboardBox>(Box);

        private static Thing Template(ThingSaveData item) =>
            string.IsNullOrEmpty(item?.PrefabName) ? null : Prefab.Find(item.PrefabName);

        private DynamicThingSaveData Worn(ThingSaveData parent,Slot.Class type)
        {
            var gear=Template(parent);
            var slots=gear?.Slots;
            if(type==Slot.Class.Back && gear is SuitBase suit && suit.BackSlot is { } back &&
               occupied.TryGetValue((parent.ReferenceId,slots.IndexOf(back)),out var pack))return pack;
            if(slots!=null)
                for(int i=0;i<slots.Count;i++)
                    if(slots[i]?.Type==type && occupied.TryGetValue((parent.ReferenceId,i),out var child))
                        return child;
            return null;
        }

        private static bool Accepts(Slot slot,DynamicThing item) =>
            item && slot!=null && !slot.IsLocked && slot.IsSwappable &&
            (slot.Type==Slot.Class.None || slot.Type==item.SlotType) && slot.TakesSpecificItem(item.PrefabHash);

        private int Vacancy(ThingSaveData parent,DynamicThing item)
        {
            var slots=Template(parent)?.Slots;
            if(slots!=null)
                for(int i=0;i<slots.Count;i++)
                    if(!occupied.ContainsKey((parent.ReferenceId,i)) && Accepts(slots[i],item))return i;
            return -1;
        }

        private bool Reserve(DynamicThingSaveData mag,ThingSaveData parent,int slot)
        {
            if(slot<0 || parent==null || occupied.ContainsKey((parent.ReferenceId,slot)))return false;
            occupied.Add((parent.ReferenceId,slot),mag);
            plan.Add(mag,(parent.ReferenceId,slot,default));
            return true;
        }

        private bool Store(DynamicThingSaveData mag,ThingSaveData parent)
        {
            var magazine=Prefab.Find<Stackable>(mag.PrefabName);
            var container=Template(parent);
            if(container is not (Backpack or Uniform or ToolBelt or Locker or Container or CardboardBox) ||
               container.Slots==null)return false;
            for(int i=0;i<container.Slots.Count;i++)
                if(occupied.TryGetValue((parent.ReferenceId,i),out var child) &&
                   child.PrefabName==Box && Reserve(mag,child,Vacancy(child,magazine)))return true;

            // CardboardBox inherits DynamicThing's save format. The single
            // new record is empty. All ammunition comes from existing stacks.
            int slot=container is Backpack && box && box.Slots is { Count:CaseSlots } &&
                Accepts(box.Slots[0],magazine) ? Vacancy(parent,box) : -1;
            if(slot>=0){
                long id;
                lock(Referencable.NextReferenceIdLock){
                    id=Referencable.NextReferenceId;
                    if(id>0 && id<long.MaxValue && !byId.ContainsKey(id))Referencable.NextReferenceId++;
                    else id=0;
                }
                if(id==0)return Reserve(mag,parent,Vacancy(parent,magazine));
                var fresh=new DynamicThingSaveData{
                    PrefabName=Box,ReferenceId=id,ParentReferenceId=parent.ReferenceId,ParentSlotId=slot,
                    WorldPosition=parent.WorldPosition,WorldRotation=Quaternion.identity,
                    Indestructable=box.Indestructable,OwnerSteamId=parent.OwnerSteamId
                };
                cases.Add(fresh);
                byId.Add(id,fresh);
                occupied.Add((parent.ReferenceId,slot),fresh);
                return Reserve(mag,fresh,0);
            }
            return Reserve(mag,parent,Vacancy(parent,magazine));
        }

        private void Place(DynamicThingSaveData mag)
        {
            var gun=byId[mag.ParentReferenceId];
            if(Reserve(mag,gun,0))return;
            // A held gun may also be nested in an equipped belt or pack.
            // Follow only this gun's saved ownership chain, never another
            // player's equipment or the first character in the save.
            ThingSaveData root=gun, container=null;
            for(int depth=0;depth<16 && root is DynamicThingSaveData child &&
                byId.TryGetValue(child.ParentReferenceId,out var parent);depth++){
                root=parent;
                if(Template(root) is Human){
                    var suit=Worn(root,Slot.Class.Suit);
                    var pack=Worn(suit,Slot.Class.Back) ?? Worn(root,Slot.Class.Back);
                    if(Store(mag,pack) || Store(mag,Worn(root,Slot.Class.Uniform)) ||
                       Store(mag,Worn(root,Slot.Class.Belt)))return;
                    break;
                }
                container??=root;
            }
            if(Store(mag,container))return;
            // No pack space or the gun was loose. Leave the original stack
            // beside its owner rather than assigning a nonexistent slot.
            var origin=root.WorldPosition;
            if(!float.IsFinite(origin.sqrMagnitude))origin=gun.WorldPosition;
            plan.Add(mag,(0L,0,origin+Vector3.up*.45f+Vector3.right*((mag.ParentSlotId-2)*.16f)));
        }

        internal void Transfer(List<ThingSaveData> things,List<DynamicThingSaveData> spares)
        {
            foreach(var item in things){
                if(item==null || item.ReferenceId<=0)continue;
                byId[item.ReferenceId]=item;
                if(item is DynamicThingSaveData child && child.ParentReferenceId>0)
                    occupied[(child.ParentReferenceId,child.ParentSlotId)]=child;
            }
            foreach(var mag in spares)Place(mag);

            // All destinations are reserved first. Reinsert only the leaf
            // records after their parents, including any newly created boxes.
            // No quantity, condition, gun position or other gear is rewritten.
            if(things.Capacity<things.Count+cases.Count)things.Capacity=things.Count+cases.Count;
            things.RemoveAll(item=>item is DynamicThingSaveData d && plan.ContainsKey(d));
            things.AddRange(cases);
            foreach(var mag in spares){
                var target=plan[mag];
                mag.ParentReferenceId=target.Parent;
                mag.ParentSlotId=target.Slot;
                if(target.Parent==0){
                    mag.WorldPosition=target.Drop;
                    mag.WorldRotation=Quaternion.identity;
                    mag.Velocity=mag.AngularVelocity=Vector3.zero;
                }
                things.Add(mag);
            }
            Debug.Log($"Titan migrated {spares.Count} legacy magazine records with {cases.Count} new ammo boxes.");
        }
    }
}
