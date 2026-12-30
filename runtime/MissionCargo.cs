using System;
using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.Genetics;
using Assets.Scripts.Networking;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Entities;
using Assets.Scripts.Objects.Items;
using UnityEngine;

namespace KrakenMare;

// Host only. Build the plan from the live slots again on confirmation.
internal static partial class MissionCargo
{
    private readonly struct Line
    {
        internal readonly Item Item;
        internal readonly Slot Slot;
        internal readonly float Original, Extra;
        private readonly List<GeneCollection> traits;

        internal Line(Item item, Slot slot, double needed)
        {
            Item=item;
            Slot=slot;
            Original=item.GetQuantity;
            Extra=(float)Math.Max(0,Original-Math.Max(0,needed));
            traits=item is Plant plant && Extra>0 && Extra<Original ? plant.StackedGeneCollections : null;
        }

        internal bool Available(float quantity) => Item && !Item.IsBeingDestroyed && !Item.IsBeingDragged &&
            !Item.IsCursor && Item.GetQuantity==quantity && (Item.Slots==null || !Item.HasOccupiedSlot);
        internal bool InSlot(float quantity) => Available(quantity) && Item.ParentSlot==Slot && Slot.Get()==Item;
        internal bool Unchanged => InSlot(Original);

        internal void Resize(float quantity)
        {
            if (Item is not Stackable stack) { Item.SetQuantity(quantity); return; }
            int count=(int)quantity;
            if (count<1 || count!=quantity) throw new InvalidOperationException("Invalid stack split.");
            // A harvested plant stores one trait record per unit. Keep the
            // bottom of the stack and retain the original list for rollback.
            // The integer setter then synchronizes both count and genes.
            if (stack is Plant plant && traits!=null)
                plant.StackedGeneCollections=quantity==Original ? traits : traits.GetRange(0,Math.Min(count,traits.Count));
            stack.SetQuantity(count);
        }
    }

    private static readonly List<Line> manifest = new();
    private static readonly List<Line> resized = new();
    private static readonly List<Vector3> drops = new();
    private static DynamicThing crate;
    private static int returns;

    internal static void Reset()
    {
        manifest.Clear();
        resized.Clear();
        stock.Clear();
        drops.Clear();
        crate=null;
        returns=0;
    }

    internal static bool Inspect(MissionState s, MissionControl.Contract job, DynamicThing box, Human vendingUser=null)
    {
        Reset();
        string idA=job.IdA, idB=job.IdB;
        double a=0,b=0;
        bool clean=true, welcome=false;
        foreach (var slot in box.Slots)
        {
            var cargo=slot.Get();
            if (!cargo) continue;
            if (slot.Parent!=box || cargo.ParentSlot!=slot || cargo.ReferenceId<=0 || cargo.IsBeingDestroyed || cargo.IsBeingDragged ||
                cargo.IsCursor || (cargo.Slots!=null && cargo.HasOccupiedSlot))
            { clean=false; continue; }
            // A fresh supply rocket brings a small gift. Return this exact
            // parcel intact so a remote shipment need not visit the hatch.
            if (s.WelcomeParcel>0 && cargo.ReferenceId==s.WelcomeParcel &&
                cargo is Item { PrefabName:"ItemBiomass" } gift && gift.GetQuantity>0 && float.IsFinite(gift.GetQuantity))
            {
                if (!vendingUser) { welcome=true; continue; }
                manifest.Add(new Line(gift,slot,0));
                returns++;
                continue;
            }
            if (cargo is not Item item || !ValidQuantity(item))
            { clean=false; continue; }

            // Sum partial units before rounding for the integer HUD counters.
            // The first stacks fulfil the order, so only one per product can split.
            Line line;
            if (item.PrefabName==idA) { line=new(item,slot,job.QtyA-a); a+=line.Original; }
            else if (item.PrefabName==idB) { line=new(item,slot,job.QtyB-b); b+=line.Original; }
            else { clean=false; continue; }
            manifest.Add(line);
            if (line.Extra>0) returns++;
        }
        s.CountA=(int)Math.Min(a,int.MaxValue);
        s.CountB=(int)Math.Min(b,int.MaxValue);
        if (!clean) { s.Note="Remove unrelated or unusable cargo and release the stacks. Nothing taken."; return false; }
        if (welcome)
        {
            s.Note=MissionLanding.OnTradingPad(s) ? "Unload the bonus biomass or use vending stock to leave it under the rocket." :
                "Unload the bonus biomass before shipping.";
            return false;
        }
        if (vendingUser)
        {
            try { if (!TopUp(s,job,vendingUser,a,b)) return false; }
            catch (Exception error)
            {
                Debug.LogWarning("Titan could not read vending stock. "+error.Message);
                s.Note="Pad network unavailable. Nothing taken. Check the connection or use the crate.";
                return false;
            }
        }
        else if (a<job.QtyA || b<job.QtyB) { s.Note="Load the requested amount of each product."; return false; }
        crate=box;
        s.Note=returns==0 ? "Manifest complete. Confirm to send the cargo." :
            "Confirm to ship the requested amounts. Surplus cargo will drop under the rocket.";
        return true;
    }

    private static bool ValidQuantity(Item item) => (item is Ingot or Stackable) &&
        item is IQuantity amount && float.IsFinite(amount.GetQuantity) &&
        amount.GetQuantity>0 && amount.GetQuantity<=amount.GetMaxQuantity &&
        (item is not Plant plant || (!plant.IsPlanted && !plant.IsDead && plant.StackedGeneCollections!=null));

    private static void Split(Line line)
    {
        // The native setter can throw from inventory callbacks after changing
        // the count. Record only splits we actually attempt, before the call.
        resized.Add(line);
        line.Resize(line.Extra);
    }

    private static void CheckCrate(MissionState s)
    {
        if (!crate || crate.IsBeingDestroyed || crate.IsBeingDragged || crate.ParentSlot!=null ||
            crate.ReferenceId!=s.Crate) throw new InvalidOperationException("Crate moved during loading.");
        int left=0;
        foreach (var slot in crate.Slots) if (slot.Get()) left++;
        if (left!=manifest.Count-returns) throw new InvalidOperationException("Crate contents changed.");
        foreach (var line in manifest)
        {
            if (line.Slot.Parent!=crate || (line.Extra==0 ? !line.Unchanged :
                !line.Available(line.Extra) || line.Item.ParentSlot!=null || line.Slot.Get()))
                throw new InvalidOperationException("Cargo changed during loading.");
        }
    }

    internal static bool ReturnSurplus(MissionState s, Human vendingUser=null)
    {
        if (!GameManager.RunSimulation || NetworkManager.IsClient || !crate || crate.IsBeingDestroyed ||
            crate.ReferenceId!=s.Crate || (manifest.Count==0 && stock.Count==0))
        { s.Note="Shipment held. Check the crate again."; return false; }

        int moved=0;
        try
        {
            if (returns>0 && !MissionLanding.TrySurplusSites(s,returns,drops))
            {
                s.Note="No safe space for surplus. Clear the ground under the rocket or remove extra cargo.";
                return false;
            }

            // Detach the actual stacks first. No material is spent if a slot
            // refuses to release its occupant, and the original item IDs survive.
            foreach (var line in manifest)
            {
                if (!line.Unchanged) throw new InvalidOperationException("Cargo changed during loading.");
                if (line.Extra==0) continue;
                OnServer.MoveToWorld(line.Item,drops[moved++],Quaternion.identity);
                if (line.Item.ParentSlot!=null || line.Slot.Get())
                    throw new InvalidOperationException("Cargo release failed.");
            }
            foreach (var line in manifest)
            {
                if (line.Extra==0) continue;
                if (!line.Available(line.Original) || line.Item.ParentSlot!=null)
                    throw new InvalidOperationException("Surplus release failed.");
                if (line.Extra<line.Original) Split(line);
            }
            if (stock.Count>0) PrepareStock(s,vendingUser);
            // Vending splits can run inventory callbacks too. Verify the exact
            // occupants once all quantity and slot changes have finished.
            CheckCrate(s);
            return true;
        }
        catch (Exception ex)
        {
            Debug.LogWarning("Titan withheld shipment. "+ex.Message);
            for (int i=resized.Count-1;i>=0;i--)
            {
                var line=resized[i];
                try { if (line.Item && !line.Item.IsBeingDestroyed) line.Resize(line.Original); }
                catch (Exception restore) { Debug.LogWarning("Titan could not restore a stack. "+restore.Message); }
            }
            foreach (var line in manifest)
            {
                if (line.Extra==0) continue;
                if (moved--==0) break;
                try
                {
                    if (line.Item && !line.Item.IsBeingDestroyed && !line.Item.IsBeingDragged &&
                        line.Item.ParentSlot==null && !line.Slot.Get() && crate && !crate.IsBeingDestroyed)
                        OnServer.MoveToSlot(line.Item,line.Slot);
                }
                catch (Exception restore) { Debug.LogWarning("Titan could not restore cargo. "+restore.Message); }
            }
            s.Note=stock.Count>0 ? "Shipment held. Recheck the crate, vending stock and pad connection." :
                "Shipment held. Check the crate and any loose cargo under the rocket.";
            Reset();
            return false;
        }
    }

    internal static void Consume()
    {
        // One failed native cleanup must not skip every remaining vendor.
        static void Remove(Line line)
        {
            if (line.Extra!=0) return;
            try
            {
                if (!line.Unchanged) throw new InvalidOperationException("Committed cargo left its slot.");
                // A hook can fail before native removal starts, or throw
                // afterwards. Never retry the latter or touch a replacement.
                try { OnServer.Destroy(line.Item); }
                catch (Exception ex)
                {
                    if (!line.Unchanged) throw;
                    Debug.LogWarning("Titan retrying removal of unchanged shipped cargo. "+ex.Message);
                    OnServer.Destroy(line.Item);
                }
            }
            catch (Exception ex) { Debug.LogWarning("Titan could not remove shipped cargo. "+ex.Message); }
        }
        foreach (var line in manifest) Remove(line);
        foreach (var line in stock) Remove(line);
        Reset();
    }
}
