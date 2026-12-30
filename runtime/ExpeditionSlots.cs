using System;
using Assets.Scripts;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Clothing;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.Objects.Structures;
using HarmonyLib;

namespace KrakenMare;

[HarmonyPatch]
internal static class ExpeditionSlots
{
    // Keep all saved ParentSlot indices. Use a fresh Slot for each new
    // position so occupancy, cached indices, displays and events are private.
    // These two donors expose inventory slots without world interactions.
    internal static void Expand(Item owner)
    {
        var slots=owner.Slots;
        if(owner.PrefabName==ExpeditionGear.Suit){
            var filter=slots.FindLast(s=>s.Type==Slot.Class.GasFilter);
            var cell=slots[2]; // Suit.BatterySlot
            if(filter==null || cell.Type!=Slot.Class.Battery)
                throw new InvalidOperationException("Unrecognized Hardsuit life support slots.");
            Append(owner,filter);
            Append(owner,cell);
        }else if(owner.PrefabName==AuroraDrive.Id){
            var cargo=slots.FindLast(s=>s.Type==Slot.Class.None);
            if(cargo==null)throw new InvalidOperationException("Missing jetpack cargo slot.");
            for(int i=0;i<5;i++)Append(owner,cargo);
        }
    }

    private static void Append(Item owner,Slot source)
    {
        owner.Slots.Add(new Slot{
            Parent=owner,Action=(InteractableType)((int)InteractableType.Slot1+owner.Slots.Count),
            Type=source.Type,StringKey=source.StringKey,StringHash=source.StringHash,
            SpecificTypePrefabHashes=source.SpecificTypePrefabHashes is {Length:>0} ids ?
                (int[])ids.Clone() : Array.Empty<int>(),
            Location=source.Location,Collider=source.Collider,Size=source.Size,
            EntityControlMode=source.EntityControlMode,UseInternalAtmosphere=source.UseInternalAtmosphere,
            RealWorldScale=source.RealWorldScale,ScaleMultiplier=source.ScaleMultiplier,
            HidesOccupant=source.HidesOccupant,OccupantCastsShadows=source.OccupantCastsShadows,
            IsHiddenInSeat=source.IsHiddenInSeat,IsInteractable=source.IsInteractable,
            IsSwappable=source.IsSwappable,AllowDragging=source.AllowDragging
        });
    }

    // Suit.Awake and the conditioner enumerate all filters. The status
    // check alone stops at four and would miss a lone fifth cartridge.
    [HarmonyPostfix,HarmonyPatch(typeof(AdvancedSuit),nameof(AdvancedSuit.HasFilters),MethodType.Getter)]
    internal static void Filters(AdvancedSuit __instance,ref bool __result)
    {
        if(__result || __instance.PrefabName!=ExpeditionGear.Suit)return;
        var slots=__instance.Slots;
        for(int i=8;i<slots.Count;i++)
            if(slots[i].Type==Slot.Class.GasFilter && slots[i].Contains<GasFilter>()){
                __result=true;
                return;
            }
    }

    // Keep the physical cells in their own slots. The native power
    // consumers debit only the selected cell and still own all charge,
    // wireless power, inventory and networking behaviour.
    internal static Slot PowerSlot(Suit suit)
    {
        var slots=suit.Slots;
        var main=slots[2];
        if(suit.PrefabName!=ExpeditionGear.Suit || slots.Count<10)return main;
        var spare=slots[slots.Count-1];
        if(spare.Type!=Slot.Class.Battery || !spare.Contains<BatteryCell>(out var reserve) ||
            reserve.IsBeingDestroyed || reserve.IsBroken)return main;
        if(!main.Contains<BatteryCell>(out var primary) || primary.IsBeingDestroyed || primary.IsBroken)
            return spare;

        // The storage station requests the deficit and credits the same
        // cell. Move on to the reserve once the first is charged.
        if(suit.ParentSlot?.Parent is SuitStorage)
            return primary.IsCharged && !reserve.IsCharged ? spare : main;

        // The server's joule count can hit zero before the replicated
        // charge state updates. Clients only have the replicated state.
        bool host=GameManager.RunSimulation;
        if(!primary.IsEmpty && (!host || primary.PowerStored>0f))return main;
        return !reserve.IsEmpty && (!host || reserve.PowerStored>0f) ? spare : main;
    }

    [HarmonyPostfix,HarmonyPatch(typeof(Suit),nameof(Suit.BatterySlot),MethodType.Getter)]
    private static void ActiveSlot(Suit __instance,ref Slot __result)
    {
        if(__instance.PrefabName==ExpeditionGear.Suit)__result=PowerSlot(__instance);
    }

    // The conditioner and suit storage read Battery through interfaces.
    // Resolve it directly even if the short BatterySlot getter was inlined.
    [HarmonyPrefix,HarmonyPatch(typeof(Suit),nameof(Suit.Battery),MethodType.Getter)]
    private static bool ActiveCell(Suit __instance,ref BatteryCell __result)
    {
        if(__instance.PrefabName!=ExpeditionGear.Suit)return true;
        __result=PowerSlot(__instance).Get<BatteryCell>();
        return false;
    }
}
