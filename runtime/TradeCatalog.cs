using System;
using System.Collections.Generic;
using System.Xml.Linq;
using Assets.Scripts;
using Assets.Scripts.Genetics;
using Assets.Scripts.Networking;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Items;
using Reagents;
using Trading;
using UnityEngine;

namespace KrakenMare;

// Read the same resolved SellData as the native buying screen. Do not roll
// merchant stock, create a contact, or register any trade network objects.
internal static class TradeCatalog
{
    internal sealed class Offer
    {
        internal readonly string Id, Name, PrefabName;
        internal readonly int Cost;
        internal readonly float Quantity;
        internal readonly SellData Sale;
        internal readonly SellItem Product;
        internal DynamicThing Prefab => Product?.Prefab ?? Assets.Scripts.Objects.Prefab.Find<DynamicThing>(PrefabName);

        // Only for additional stock defined in mod code. Requests carry an
        // offer ID, never a prefab name, price, action or requested stack size.
        internal Offer(string id, string name, string prefabName, int cost, float quantity=1f)
        {
            Id=id;
            Name=name;
            PrefabName=prefabName;
            Cost=cost;
            Quantity=quantity;
        }

        internal Offer(string id, string name, SellData sale, SellItem product, int cost, float quantity)
            : this(id,name,product.PrefabName,cost,quantity)
        {
            Sale=sale;
            Product=product;
        }
    }

    private static readonly Dictionary<string,Offer> lookup = new(StringComparer.Ordinal);
    private static readonly List<Offer> offers = new();
    private static int traderCount=-1;

    internal static IReadOnlyList<Offer> All
    {
        get { Load(); return offers; }
    }

    internal static Offer Find(string id)
    {
        if (string.IsNullOrEmpty(id)) return null;
        Load();
        return lookup.TryGetValue(id,out var offer) ? offer : null;
    }

    // IQuantity also describes filter life, card balances and consumable
    // fill levels. Only actual stacks and splittable ingots sell by unit.
    internal static int StackSize(Offer o)
    {
        if (o==null || o.Product?.Children is { Count:>0 } ||
            o.Product?.Actions.Exists(FixedContents)==true ||
            o.Sale?.TradeActions.Exists(FixedContents)==true) return 1;
        var prefab=o.Prefab;
        if (!prefab) return 1;
        if (prefab is Stackable stack) return Math.Max(1,stack.MaxQuantity);
        if (prefab is Ingot { AllowSplitting:true } ingot && float.IsFinite(ingot.MaxQuantity) &&
            ingot.MaxQuantity>=2 && ingot.MaxQuantity<int.MaxValue) return (int)ingot.MaxQuantity;
        return 1;

        static bool FixedContents(ActionData action) =>
            action is ChargeAction or GasAction or PercentAction or SourceCodeAction;
    }

    // Run after normal trade setup so the chosen count wins over the
    // vendor's default lot, without applying any actions from the client.
    internal static bool SetUnits(Offer offer, DynamicThing item, int count)
    {
        int limit=StackSize(offer);
        if (!item || item.IsBeingDestroyed || count<1 || count>limit) return false;
        if (limit==1) return true;
        if (item is Stackable stack) return Resize(stack,count);
        if (item is not Ingot ingot || !ingot.AllowSplitting || count>ingot.MaxQuantity) return false;
        ingot.SetQuantity(count);
        return ingot.Quantity==count;
    }

    private static bool Resize(Stackable stack,int count)
    {
        if (count<1 || count>stack.MaxQuantity) return false;
        if (stack is Plant plant)
        {
            // Seeds and produce save a separate trait record per unit. Copy
            // the selected variety before the native setter syncs the stack.
            var traits=plant.StackedGeneCollections;
            if (traits.Count>count) traits.RemoveRange(count,traits.Count-count);
            while (traits.Count>0 && traits.Count<count) traits.Add(GeneCollection.Copy(traits[0]));
        }
        stack.SetQuantity(count);
        return stack.Quantity==count;
    }

    internal static void Reset()
    {
        traderCount=-1;
        lookup.Clear();
        offers.Clear();
    }

    private static void Load()
    {
        var traders=TraderData.AllTraderData;
        if (traders==null || traderCount==traders.Count) return;
        Reset();
        foreach (var trader in traders)
        {
            if (trader?.SellData==null) continue;
            foreach (var sale in trader.SellData)
            {
                // A top-level gas transaction pumps a pad network. A GasAction
                // on the item itself fills an actual portable canister.
                if (sale?.Stock==null || !float.IsFinite(sale.Value) ||
                    !SafeActions(sale.TradeActions) || sale.TradeActions.Exists(a => a is GasAction)) continue;
                var choices=sale.SelectData?.TradeItems;
                if (choices is {Count:>0})
                {
                    for (int i=0; i<choices.Count; i++)
                        if (choices[i] is SellItem choice) Add(sale,choice,i);
                }
                else Add(sale,sale.SellingItem,-1);
            }
        }
        offers.AddRange(lookup.Values);
        offers.Sort((a,b) => StringComparer.CurrentCultureIgnoreCase.Compare(a.Name,b.Name));
        traderCount=traders.Count;
    }

    private static bool SafeActions(List<ActionData> actions) => actions!=null &&
        actions.TrueForAll(a => a is QuantityAction or PercentAction or ChargeAction or GeneAction
            or ReagentAction or GasAction or SourceCodeAction);

    private static bool Physical(SellItem item) =>
        item?.Prefab is Item prefab && prefab && prefab.CanPickup && prefab is not CreditCard &&
        SafeActions(item.Actions) && item.Children.TrueForAll(Physical);

    private static void Add(SellData sale, SellItem item, int choice)
    {
        if (!Physical(item)) return;
        // One transaction delivers one configured package, regardless of how
        // many copies the trader normally stocks. Round the freight price up.
        double price=5d*Math.Max(10,Math.Ceiling(4d*sale.GetCost()));
        if (price>int.MaxValue) return;
        float amount=1;
        if (item.Prefab is IQuantity stack)
        {
            foreach (var action in sale.TradeActions)
                if (action is QuantityAction q) amount=q.GetSafeValue(stack);
            foreach (var action in item.Actions)
                if (action is QuantityAction q) amount=q.GetSafeValue(stack);
            if (!float.IsFinite(amount) || amount<=0) return;
        }

        string name=sale.Name;
        if (string.IsNullOrWhiteSpace(name)) name=item.Name;
        if (string.IsNullOrWhiteSpace(name)) name=item.Prefab.DisplayName;
        if (string.IsNullOrWhiteSpace(name)) name=item.PrefabName;
        // The native reagent checksum does not distinguish equal quantities
        // of different metals. Keep the choice index and show the ingredients.
        if (choice>=0)
        {
            var ingredients=new List<string>();
            foreach (var action in item.Actions)
                if (action is ReagentAction recipe)
                {
                    var root=new XElement("Item");
                    recipe.Add(ref root,"Reagents");
                    foreach (var attribute in root.Element("Reagents").Attributes())
                        ingredients.Add(attribute.Name.LocalName);
                }
            name+=" · "+(ingredients.Count>0 ? string.Join(" / ",ingredients) : $"{choice+1}");
        }

        // Vendors can advertise the same physical lot under different names.
        // Only a name actually applied to the delivered item distinguishes it.
        int variant=Contents(item);
        foreach (var action in sale.TradeActions) variant=MixAction(variant,action);
        string id=$"tr.{item.Prefab.PrefabHash:X8}.{item.GetChecksum():X8}.{variant:X8}.{choice+1:X}";
        // Multiple traders can offer the same lot. Use the higher list price.
        if (!lookup.TryGetValue(id,out var previous) || previous.Cost<price)
            lookup[id]=new Offer(id,name,sale,item,(int)price,amount);
    }

    private static int Contents(SellItem item)
    {
        int variant=Animator.StringToHash(item.Name?.Key ?? item.Name?.Value ?? string.Empty);
        foreach(var action in item.Actions)variant=MixAction(variant,action);
        foreach(var child in item.Children)variant=unchecked(variant*41 ^ Contents(child));
        return variant;
    }

    private static int MixAction(int value,ActionData action)
    {
        value=unchecked(value*41 ^ Animator.StringToHash(action.GetType().Name));
        if(action is ReagentAction recipe)
        {
            // Equal masses of different metals can share a native checksum.
            var root=new XElement("Item");
            recipe.Add(ref root,"Reagents");
            return unchecked(value*41 ^ Animator.StringToHash(root.ToString(SaveOptions.DisableFormatting)));
        }
        return unchecked(value*41 ^ action.GetChecksum());
    }

    internal static bool TryCreate(Offer offer, Slot slot, out DynamicThing item,
        List<DynamicThing> shipment=null)
    {
        item=null;
        if (!GameManager.RunSimulation || NetworkManager.IsClient || offer==null || offer.Cost<=0 ||
            !float.IsFinite(offer.Quantity) || offer.Quantity<=0 ||
            (offer.Sale!=null && !ReferenceEquals(offer,Find(offer.Id)))) return false;
        // The delivery transaction owns every spawned child, including one
        // that never reached its parent slot. Standalone calls own their lot.
        var made=shipment ?? new List<DynamicThing>();
        try
        {
            item=Pack(offer.Prefab,slot,offer.Product,offer.Sale,offer.Quantity,made);
            if (item) return true;
        }
        catch (Exception error) { Debug.LogWarning($"Titan could not pack {offer.Id}. {error.Message}"); }
        item=null;
        if(shipment!=null)return false;
        // Roll back the entire package, including any unattached child whose
        // slot callback failed. The caller can safely decline the transaction.
        for (int i=made.Count-1; i>=0; i--)
            if (made[i] && !made[i].IsBeingDestroyed) OnServer.Destroy(made[i]);
        return false;
    }

    private static DynamicThing Pack(DynamicThing prefab, Slot slot, SellItem product, SellData sale,
        float amount, List<DynamicThing> made)
    {
        if (!prefab || prefab is not Item || prefab is CreditCard || slot==null ||
            !slot.Parent || !slot.IsEmpty() || !Slot.AllowMove(prefab,slot)) return null;
        // As in TradeDataHelper.Make, initialise the native item before
        // moving it into inventory. Never let a failed fit drop it in-world.
        var at=slot.Location;
        var item=OnServer.Create<DynamicThing>(prefab,at ? at.position : slot.Parent.CenterPosition,
            at ? at.rotation : Quaternion.identity);
        if (!item) return null;
        made.Add(item);
        if (product!=null)
        {
            product.AssignToPrefab(item);
            // Native GeneAction edits a single record. The float setter in
            // QuantityAction does not create records for the rest of the lot.
            if (item is Plant seed && seed.StackedGeneCollections.Count==0) seed.SetQuantity(1);
            if (sale!=null && !Apply(sale.TradeActions,item)) return null;
            if (!Apply(product.Actions,item)) return null;
            if (item is Plant plant && !Resize(plant,plant.Quantity)) return null;
            var container=(ITradable)item;
            foreach (var child in product.Children)
            {
                var target=child.SlotIndex>=0 ? container.GetSlot(child.SlotIndex) :
                    child.SlotIdHash==0 ? container.GetNextFreeSlot() : container.GetNextFreeSlot(child.SlotId);
                if (!Pack(child.Prefab,target,child,null,1f,made)) return null;
            }
        }
        else if (amount!=1 || item is Stackable)
        {
            if (item is not IQuantity stack || amount>stack.GetMaxQuantity) return null;
            stack.SetQuantity(amount);
            if (stack.GetQuantity!=amount) return null;
        }
        if (item.IsBeingDestroyed || !Slot.AllowMove(item,slot)) return null;
        OnServer.MoveToSlot(item,slot);
        return slot.Get()==item && item.ParentSlot==slot && !item.IsBeingDestroyed ? item : null;
    }

    private static bool Apply(List<ActionData> actions, DynamicThing item)
    {
        foreach (var action in actions)
            if (!action.Execute(item,null)) return false;
        return true;
    }
}
