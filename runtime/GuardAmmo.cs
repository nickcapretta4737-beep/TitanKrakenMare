using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.Networking;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.Objects.Pipes;
using UnityEngine;

namespace KrakenMare;

// Native stack quantities and parent slots are the sole magazine state,
// including during a save, late join or transfer between guards.
internal static class GuardAmmo
{
    internal const string Id="ItemKrakenGuardRounds";
    internal const int Batch=25, Limit=100, Feeds=4;

    internal static bool Reject(Thing item,Slot slot) =>
        item && slot?.Parent?.PrefabName==SentryKit.GuardName &&
        (slot.IsLocked || item.IsBeingDestroyed || item is not Stackable ammo ||
         ammo.PrefabName!=Id || ammo.Quantity is <1 or >Limit);

    internal static bool Spend(Device turret)
    {
        if(!GameManager.RunSimulation || NetworkManager.IsClient || WorldManager.IsGamePaused ||
           !Titan.IsWorld(WorldManager.CurrentWorldId) || !turret || turret.PrefabName!=SentryKit.GuardName ||
           turret.IsCursor || turret.IsBeingDestroyed || turret.IsBroken || !turret.IsStructureCompleted ||
           !turret.OnOff || !turret.Powered || turret.Slots.Count!=Feeds)return false;
        foreach(var slot in turret.Slots){
            var stack=slot.Get<Stackable>();
            if(!stack || stack.IsBroken || stack.ParentSlot!=slot || slot.Parent!=turret || Reject(stack,slot))continue;
            // DecrementQuantity replicates the quantity and destroys empty
            // stacks. Its false return means the last shot was consumed.
            stack.DecrementQuantity();
            return true;
        }
        return false;
    }

    // Called before CacheStates. A separate, clickable rear hatch for each
    // slot lets a player load and retrieve rounds even while power is off.
    internal static void Attach(Device turret)
    {
        var ready=turret.BuildStates[2];
        var toggle=turret.Interactables.Find(t=>t.Action==InteractableType.OnOff);
        var source=toggle.Collider;
        const string key="Magazine";
        int label=Animator.StringToHash(key);
        turret.Slots=new List<Slot>(Feeds);
        for(int i=0;i<Feeds;i++){
            var hatch=new GameObject("Guard feed "+(i+1)){layer=source.gameObject.layer,tag=source.gameObject.tag};
            hatch.transform.SetParent(ready.Visualizer.transform,false);
            hatch.transform.localPosition=new Vector3(-.24f+.16f*i,-.50f,.39f);
            var hit=hatch.AddComponent<BoxCollider>();
            hit.size=new Vector3(.145f,.16f,.08f);
            hit.isTrigger=source.isTrigger;
            ready.Colliders.Add(hit);
            var action=(InteractableType)((int)InteractableType.Slot1+i);
            turret.Slots.Add(new Slot{
                Parent=turret, Action=action, StringKey=key, StringHash=label,
                Location=hatch.transform, Collider=hit, Size=hit.size, RealWorldScale=true,
                HidesOccupant=true, OccupantCastsShadows=false, IsInteractable=true, IsSwappable=true,
                Type=Slot.Class.Magazine, SpecificTypePrefabHashes=new[]{Animator.StringToHash(Id)}
            });
            turret.Interactables.Add(new Interactable{
                Parent=turret, Action=action, StringKey=key, StringHash=label,
                Layer=toggle.Layer, Collider=hit, JoinInProgressSync=true,
                CanKeyInteract=true, KeyMap="", ActionName=""
            });
        }
    }
}
