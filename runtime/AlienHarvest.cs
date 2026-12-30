using System;
using Assets.Scripts;
using Assets.Scripts.Inventory;
using Assets.Scripts.Networking;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Entities;
using Assets.Scripts.Objects.Items;
using UnityEngine;

namespace KrakenMare;

internal static partial class AlienDirector
{
    // The grinder occupies the other hand. Match the custom prefab, since
    // ordinary decayed food uses the same native item class.
    private static Stackable HeldOrganics(Slot slot) =>
        slot is {IsLocked:false} && slot.Get() is Stackable stack && stack &&
        stack.PrefabName==AlienRules.Organics && !stack.IsBeingDestroyed && !stack.IsBeingDragged &&
        stack.Quantity>0 && stack.Quantity<stack.MaxQuantity ? stack : null;

    private static int TopUpOrganics(Stackable stack,int amount)
    {
        int before=stack.Quantity;
        // The native setter writes the count before notifying slot listeners.
        // A failing listener must not make a successful claim payable twice.
        try{stack.SetQuantity(before+amount);}
        catch(Exception ex){Warn(ex);}
        return Math.Clamp(stack.Quantity-before,0,amount);
    }

    private static bool GiveOrganics(Human user,Stackable tissue,int amount,Vector3 point)
    {
        var held=HeldOrganics(user.LeftHandSlot) ?? HeldOrganics(user.RightHandSlot);
        int available=held ? held.MaxQuantity-held.Quantity : 0;
        if(available>=amount)return TopUpOrganics(held,amount)==amount;

        var hand=user.LeftHandSlot is {IsLocked:false} left && left.IsEmpty() ? left :
            user.RightHandSlot is {IsLocked:false} right && right.IsEmpty() ? right : null;
        if(!held && hand==null)return OnServer.CreateOrStack(tissue,amount,point,Quaternion.identity);

        // Reserve overflow before increasing the held count. If creation
        // fails, the remains can safely be tried again with no partial payout.
        var loot=OnServer.Create<Stackable>(AlienRules.Organics,point,Quaternion.identity);
        if(!loot)return false;
        try{
            if(held && user && !user.IsDead &&
               (HeldOrganics(user.LeftHandSlot)==held || HeldOrganics(user.RightHandSlot)==held))
                amount-=TopUpOrganics(held,Math.Min(available,held.MaxQuantity-held.Quantity));
            loot.SetQuantity(amount);
            if(hand!=null && user && !user.IsDead && hand.IsEmpty() && !hand.IsLocked && Slot.AllowMove(loot,hand))
                OnServer.MoveToSlot(loot,hand);
        }catch(Exception ex){Warn(ex);}
        return true;
    }

    // Only the authoritative grinder check calls this, on the simulation
    // thread. Reserve the serial before creating the stack so a second
    // operator (or an item callback) cannot claim the same remains.
    internal static bool Harvest(int serial,Human user)
    {
        if(!GameManager.RunSimulation || NetworkManager.IsClient || !user || user.IsDead ||
           serial==0 || world==null || !ReferenceEquals(world,OrbitalSimulation.System))return false;
        for(int i=0;i<animals.Length;i++)
        {
            var h=animals[i];
            if(h==null || h.Serial!=serial)continue;
            if(h.Health!=0 || h.Death<1f || h.CorpseState!=1 || h.AcidId>0 ||
               !(previous>=h.Died && previous-h.Died<AlienRules.BodyLifetime))return false;
            var tissue=Prefab.Find<Stackable>(AlienRules.Organics);
            if(!tissue)return false;
            h.CorpseState=2;
            bool placed=false;
            try
            {
                placed=GiveOrganics(user,tissue,AlienRules.DropQuantity(h.Kind)+Research.Level(26),h.Feet+Vector3.up*.4f);
            }
            finally
            {
                if(!placed)h.CorpseState=1;
            }
            if(!placed)return false;
            // Keep the original death time for pack and survey cooldowns.
            try{AlienLink.Send(i,null);}catch(Exception ex){Warn(ex);}
            try{ClearView(i);}catch(Exception ex){Warn(ex);}
            return true;
        }
        return false;
    }
}
