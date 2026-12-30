using System;
using Assets.Scripts;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Entities;
using UnityEngine;

namespace KrakenMare;

internal static class AlienWorldHit
{
    private static readonly RaycastHit[] hits=new RaycastHit[64];

    // The shot stops at the nearest solid even if it has no damageable
    // object. The distance also clips the procedural hunters and water.
    internal static Thing Trace(Human shooter,Vector3 eye,Vector3 ray,ref float range,Thing emitter=null)
    {
        Thing target=null;
        int mask=Physics.DefaultRaycastLayers & ~(int)LayerMasks.CursorVoxel;
        const QueryTriggerInteraction triggers=QueryTriggerInteraction.Ignore;
        if(Physics.Raycast(eye,ray,out var first,range,mask,triggers)){
            if(Contact(first.collider,shooter,out target) && (!emitter || target!=emitter))range=first.distance;
            else{
                target=null;
                // An arm, the shooter's equipment or a placement preview
                // crosses the sight. Never advance the origin past cover.
                int count=Physics.RaycastNonAlloc(eye,ray,hits,range,mask,triggers);
                var contacts=hits;
                if(count==hits.Length){
                    // A saturated non-alloc query can omit the nearest hit.
                    contacts=Physics.RaycastAll(eye,ray,range,mask,triggers);
                    count=contacts.Length;
                }
                for(int i=0;i<count;i++){
                    var hit=contacts[i];
                    if(hit.distance>=range || !Contact(hit.collider,shooter,out var thing) || emitter && thing==emitter)continue;
                    range=hit.distance;
                    target=thing;
                }
                Array.Clear(hits,0,Math.Min(count,hits.Length));
            }
        }
        if(AlienTerrain.RockBefore(eye,ray,range,out var rock)){
            range=Vector3.Dot(rock-eye,ray);
            return null;
        }
        return target;
    }

    private static bool Contact(Collider collider,Human shooter,out Thing target)
    {
        target=null;
        if(!collider || collider.gameObject.layer==(int)Layers.Terrain)return true;
        var thing=Thing.Find(collider) ?? collider.GetComponentInParent<Thing>();
        // Worn equipment belongs to the wearer. Never punch through a
        // container into a nested item, or redirect a dragged object to a
        // player several metres away. A floor-mounted portable is exposed.
        for(int depth=0;thing && depth<16;depth++){
            if(thing==shooter || thing.IsCursor)return false;
            if(thing.IsBeingDestroyed)return true;
            if(thing is DynamicThing item && item is not Entity && item.ParentSlot is { } slot){
                if(item.IsBeingDragged)return true;
                if(item is PortableAtmospherics && slot.Parent is IPortablesConnector port && port.TankSlot==slot){
                    target=item;
                    return true;
                }
                if(slot.Parent is Human owner && owner!=shooter &&
                   (slot==owner.LeftHandSlot || slot==owner.RightHandSlot))return true;
                thing=slot.Parent;
                continue;
            }
            target=thing;
            return true;
        }
        return true;
    }
}
