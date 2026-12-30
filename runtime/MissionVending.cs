using System;
using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.Networking;
using Assets.Scripts.Networks;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Electrical;
using Assets.Scripts.Objects.Entities;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.Objects.Motherboards;
using Objects.Electrical;
using UnityEngine;

namespace KrakenMare;

internal static partial class MissionCargo
{
    // Only the explicit terminal action builds this plan. The normal crate
    // polling loop never searches a data network or reserves machine stock.
    private static readonly List<Line> stock=new();

    private static HashSet<VendingMachine> Vendors(MissionState s, Human buyer)
    {
        var result=new HashSet<VendingMachine>();
        if (!GameManager.RunSimulation || NetworkManager.IsClient || !buyer || buyer.IsDead ||
            buyer.IsBeingDestroyed || buyer.IsUnresponsive) return result;
        var pad=MissionLanding.CargoPad(s);
        if (!pad || !pad.OnOff || !pad.IsAuthorized(buyer)) return result;
        var seen=new HashSet<CableNetwork>();
        // Follow the native landing pad's data connectors. A second
        // connector on one cable network must not count that stock twice.
        foreach (var part in pad.LandingPadNetwork.StructureList)
        {
            if (part is not LandingPadDataPowerConnection port || !port || port.IsCursor ||
                port.IsBeingDestroyed || port.IsBroken || !port.IsStructureCompleted || !port.Powered ||
                port.LandingPadCenter!=pad || !port.IsAuthorized(buyer) ||
                port.DataCableNetwork is not { } network || !seen.Add(network)) continue;
            foreach (var device in network.DataDeviceList)
            {
                if (device is not VendingMachine vendor || !vendor || vendor.IsCursor ||
                    vendor.IsBeingDestroyed || vendor.IsBroken || !vendor.IsStructureCompleted ||
                    vendor.GridController!=pad.GridController || vendor.DataCableNetwork!=network ||
                    !vendor.Powered || !vendor.OnOff || vendor.IsLocked || vendor.RequestedHash!=0 ||
                    !vendor.IsAuthorized(buyer)) continue;
                result.Add(vendor);
            }
        }
        return result;
    }

    private static bool Tradable(VendingMachine vendor, Slot slot) =>
        slot!=null && slot.Parent==vendor && !slot.IsLocked && vendor.IsSlotTradable(slot) &&
        slot.SlotIndex>=VendingMachine.StartIndex && vendor.GetLogicValue(LogicType.DispenseSlot)!=slot.SlotIndex;

    private static bool TopUp(MissionState s, MissionControl.Contract job, Human buyer, double a, double b)
    {
        var vendors=Vendors(s,buyer);
        if (vendors.Count==0)
        {
            s.Note="Check this pad’s power and data connection. Switch on and unlock an accessible vending machine on that network.";
            return false;
        }
        string idA=job.IdA, idB=job.IdB;
        var used=new HashSet<long>();
        foreach (var line in manifest) used.Add(line.Item.ReferenceId);
        foreach (var vendor in vendors)
        {
            if (a>=job.QtyA && b>=job.QtyB) break;
            foreach (var slot in vendor.Slots)
            {
                if (a>=job.QtyA && b>=job.QtyB) break;
                if (slot?.Get() is not Item item || !item ||
                    ((a>=job.QtyA || item.PrefabName!=idA) && (b>=job.QtyB || item.PrefabName!=idB)) ||
                    item.IsCursor || item.IsBeingDestroyed ||
                    item.IsBeingDragged || item.ParentSlot!=slot || item.ReferenceId<=0 ||
                    (item.Slots!=null && item.HasOccupiedSlot) || !ValidQuantity(item) ||
                    !Tradable(vendor,slot) || !used.Add(item.ReferenceId)) continue;
                if (item.PrefabName==idA && a<job.QtyA)
                {
                    stock.Add(new Line(item,slot,job.QtyA-a));
                    a+=item.GetQuantity;
                }
                else if (item.PrefabName==idB && b<job.QtyB)
                {
                    stock.Add(new Line(item,slot,job.QtyB-b));
                    b+=item.GetQuantity;
                }
            }
        }
        if (a>=job.QtyA && b>=job.QtyB) return true;
        int missingA=(int)Math.Ceiling(Math.Max(0,job.QtyA-a));
        int missingB=(int)Math.Ceiling(Math.Max(0,job.QtyB-b));
        string missing=missingA==0 ? $"{missingB} {job.B}" : missingB==0 ? $"{missingA} {job.A}" :
            $"{missingA} {job.A}, {missingB} {job.B}";
        s.Note=$"Crate + vending short by {missing}. Nothing taken.";
        return false;
    }

    // Crate surplus moves can invoke native inventory callbacks. Recheck
    // the connection and all live slots before making any machine changes.
    private static void PrepareStock(MissionState s, Human buyer)
    {
        var vendors=Vendors(s,buyer);
        foreach (var line in stock)
            if (!line.Unchanged || line.Slot.Parent is not VendingMachine machine ||
                !vendors.Contains(machine) || !Tradable(machine,line.Slot))
                throw new InvalidOperationException("Vending stock or pad network changed.");

        // Partial stacks stay in their original slots. Defer destruction of
        // whole stacks to Consume, after the host invalidates this revision.
        bool split=false;
        foreach (var line in stock)
        {
            if (line.Extra==0) continue;
            if (!line.Unchanged) throw new InvalidOperationException("Vending stock changed during loading.");
            Split(line);
            split=true;
        }
        if (!split) return;
        vendors=Vendors(s,buyer);
        foreach (var line in stock)
            if (!line.InSlot(line.Extra==0 ? line.Original : line.Extra) ||
                line.Slot.Parent is not VendingMachine machine || !vendors.Contains(machine) ||
                !Tradable(machine,line.Slot))
                throw new InvalidOperationException("Vending stock could not be secured.");
    }
}
