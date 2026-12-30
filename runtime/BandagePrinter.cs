using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Electrical;
using Assets.Scripts.Objects.Items;
using HarmonyLib;

namespace KrakenMare;

internal static partial class Rescue
{
    internal static void ConfigureBandage(Stackable item)
    {
        item.RecipeTier=MachineTier.TierOne;
        item.SlotType=Slot.Class.Tool;
        item.CastAnimation=CastingAnimation.None;
        item.AllowSelfUse=false;
        item.MaxQuantity=BandageLimit;
        item.DeleteOnDestroyed=true;
        item.PaintableMaterial=null;
        item.CreatedReagentMixture=new Reagents.ReagentMixture(new Reagents.Recipe(silicon:1d/BandageBatch));
    }

    [HarmonyPostfix,HarmonyPatch(typeof(ToolManufactory),nameof(ToolManufactory.PopulateDynamicThingsDict))]
    private static void FilterBandages(Dictionary<MachineTier,List<DynamicThing>> __0)
    {
        if(Titan.IsWorld(WorldManager.CurrentWorldId))return;
        foreach(var tier in __0.Values)tier.RemoveAll(item=>item && item.PrefabName==BandageId);
    }

    // Only new printer output gets a pair. Existing stacks, including
    // partial stacks in saved games, retain their exact quantity.
    [HarmonyPrefix,HarmonyPatch(typeof(DynamicThing),nameof(DynamicThing.ItemManufactured))]
    private static void PrintBandages(DynamicThing __0,ref int __1)
    {
        if(__0 && __0.PrefabName==BandageId && __1>0 && Titan.IsWorld(WorldManager.CurrentWorldId))
            __1=BandageBatch;
    }
}
