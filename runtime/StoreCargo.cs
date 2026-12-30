using System;
using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.Networking;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Entities;
using Assets.Scripts.Objects.Items;
using UnityEngine;

namespace KrakenMare;

// One synchronous host transaction at a rechecked landing site. Each lot
// uses one crate slot. A trader package owns its own internal slots.
internal static class StoreCargo
{
    internal const int Capacity=10;

    internal static bool TryDeliver(IReadOnlyList<(TradeCatalog.Offer Lot,int Count)> lots, Human buyer, CreditCard card,
        int total, Vector3 hatch, string label, out string failure)
    {
        failure="Shipment unavailable.";
        if(!GameManager.RunSimulation || NetworkManager.IsClient || !float.IsFinite(hatch.sqrMagnitude) ||
            lots==null || lots.Count is <1 or >Capacity || total<=0 || total>CreditCard.MAX_CURRENCY ||
            string.IsNullOrWhiteSpace(label))
            return false;
        failure="Check your payment card and balance.";
        if(!buyer || !TitanStore.ValidCard(card) || card.Currency<total)return false;
        long cardId=card.ReferenceId;
        ulong owner=buyer.OwnerClientId;
        float balance=card.Currency;
        bool charging=false, committed=false;
        bool installScanner=false;
        var made=new List<DynamicThing>(lots.Count+1);
        try
        {
            failure="Order changed. Check the current listings.";
            // The host already priced the complete order. Rounding each
            // crate slot here would overcharge lines split across stacks.
            foreach(var (lot,count) in lots)
            {
                if(lot?.PrefabName==TitanStore.DeepChip){
                    if(ChartSurvey.DeepUnlocked || installScanner || count!=1)return false;
                    installScanner=true;
                }
                if(lot==null || lot.Cost<=0 || !float.IsFinite(lot.Quantity) || lot.Quantity<=0 ||
                    count<1 || count>TitanStore.StackSize(lot) ||
                    lot.Prefab is not Item item || !item || !item.CanPickup || item is CreditCard)return false;
            }

            failure="The supply crate is unavailable.";
            var prefab=Prefab.Find<DynamicThing>("DynamicCrate");
            var green=GameManager.GetColorSwatch("ColorGreen") ?? GameManager.GetColorSwatch("Green");
            if(!prefab || green==null)return false;
            var crate=OnServer.Create<DynamicThing>(prefab,hatch,Quaternion.identity);
            if(!crate)return false;
            made.Add(crate);
            if(crate.IsBeingDestroyed || crate.ReferenceId<=0 || crate.Slots==null ||
                crate.Slots.Count<lots.Count || crate.HasOccupiedSlot)return false;
            crate.RenameThing(label);
            crate.SetCustomColor(green);

            // Check all live slots before creating any goods. Two-handed
            // weapons reserve the opposite hand only after the buyer equips them.
            for(int i=0;i<lots.Count;i++)
            {
                var slot=crate.Slots[i];
                if(slot==null || slot.Parent!=crate || !Slot.AllowMove(lots[i].Lot.Prefab,slot))
                {
                    failure=$"{lots[i].Lot.Name} cannot fit in this crate.";
                    return false;
                }
            }
            for(int i=0;i<lots.Count;i++)
            {
                var (lot,count)=lots[i];
                failure=$"Could not pack {lot.Name}.";
                var slot=crate.Slots[i];
                if(!TradeCatalog.TryCreate(lot,slot,out var cargo,made))return false;
                // Each spare is a separate battery owned by this transaction,
                // including one that fails to enter the root cell's slots.
                if(lot==TitanStore.ArcCells)
                {
                    if(!AlienArms.PackArcCells(cargo,count,made))return false;
                }
                else if(!TradeCatalog.SetUnits(lot,cargo,count))return false;
                if(cargo.ParentSlot!=slot || slot.Get()!=cargo)return false;
                ExpeditionGear.Prepare(cargo);
                if(lot.PrefabName==AuroraDrive.Id && !AuroraSupply.Fit(cargo,green,made))return false;
                if(lot.PrefabName==AuroraUniform.Id && !AuroraWater.Fit(cargo,made))return false;
                if(lot.PrefabName==Abyss.Sub && !Abyss.Fit(cargo,green,made))return false;
                if(cargo is Beacon beacon && beacon.PrefabName==MissionBoard.SurveyId &&
                    !SurveyDish.FitCell(beacon))return false;
            }

            // Packing a later lot can run native container callbacks. Verify
            // the entire tree after those callbacks, before the only debit.
            failure="The shipment could not be secured.";
            if(!crate || crate.IsBeingDestroyed || crate.ParentSlot!=null || crate.IsBeingDragged)return false;
            for(int i=0;i<lots.Count;i++)
            {
                var (lot,count)=lots[i];
                var cargo=crate.Slots[i].Get<Item>();
                if(!cargo || cargo.PrefabHash!=lot.Prefab.PrefabHash)return false;
                if(lot.PrefabName==AuroraDrive.Id && !AuroraSupply.Verify(cargo,made))return false;
                if(lot.PrefabName==AuroraUniform.Id && !AuroraWater.Verify(cargo,made))return false;
                if(lot.PrefabName==Abyss.Sub && !Abyss.Verify(cargo,made))return false;
                if(lot==TitanStore.ArcCells)
                {
                    if(!AlienArms.VerifyArcCells(cargo,count))return false;
                }
                else if(TradeCatalog.StackSize(lot)>1 && cargo.GetQuantity!=count)return false;
            }
            for(int i=1;i<made.Count;i++)
            {
                var cargo=made[i];
                if(!cargo || cargo.ReferenceId<=0 || cargo.IsBeingDestroyed || cargo.ParentSlot?.Get()!=cargo ||
                    cargo.RootParent!=crate)return false;
            }
            failure="Payment failed. Check your card and balance.";
            // Native inventory callbacks can move the card or change which
            // one the buyer has equipped while the shipment is being packed.
            if(!buyer || buyer.IsDead || buyer.IsBeingDestroyed || buyer.OwnerClientId!=owner ||
                !TitanStore.ValidCard(card) || card.ReferenceId!=cardId || card.Currency!=balance ||
                MissionLedger.PaymentCard(buyer)!=card)return false;
            charging=true;
            card.Currency=balance-total;
            if(card.Currency!=balance-total)return false;
            if(installScanner){
                ChartSurvey.UnlockDeep();
                if(!ChartSurvey.DeepUnlocked)return false;
            }
            committed=true;
            failure=null;
            return true;
        }
        catch(Exception error)
        {
            Debug.LogWarning("Titan store delivery failed. "+error.Message);
            return false;
        }
        finally
        {
            if(!committed)
            {
                // Currency refreshes native UI on assignment and may throw
                // after its backing field changes. Still clean up every item.
                if(charging && card)
                {
                    try { card.Currency=balance; }
                    catch(Exception error) { Debug.LogError("Titan store refund error. "+error.Message); }
                }
                for(int i=made.Count-1;i>=0;i--)
                {
                    var thing=made[i];
                    if(!thing || thing.IsBeingDestroyed)continue;
                    try
                    {
                        thing.DestroyChildrenOnDead=true;
                        OnServer.Destroy(thing);
                    }
                    catch(Exception error) { Debug.LogError("Titan store cleanup error. "+error.Message); }
                }
            }
        }
    }
}
