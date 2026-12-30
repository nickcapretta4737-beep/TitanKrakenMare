using System;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Electrical;
using Assets.Scripts.Objects.Items;
using HarmonyLib;
using Reagents;
using UnityEngine;

namespace KrakenMare;

// The base printer is also available on other planets. Keep the native
// prefab, kit, power settings and recipes for its products. Only change
// the kit cost and the weld material while a Titan world is selected.
[HarmonyPatch]
internal static class SecurityPrinterCost
{
    private static DynamicThing kit;
    private static Recipe oldRecipe,applied;
    private static ReagentMixture oldScrap,scrap;
    private static ToolUse weld;
    private static Item original,iron;

    [HarmonyPostfix,HarmonyPatch(typeof(WorldSetting),nameof(WorldSetting.SetCurrent),
        typeof(WorldSetting),typeof(StartConditionData),typeof(StartLocationData))]
    private static void Selected()
    {
        Restore();
        if(Titan.IsWorld(WorldManager.CurrentWorldId))Apply();
    }

    // Native Recipe.Equals does not compare the manufacturing time or cost.
    private static bool Same(Recipe a,Recipe b) =>
        a.Time==b.Time && a.Energy==b.Energy && a.Equals(b);

    internal static void Apply()
    {
        try
        {
            var costs=Autolathe.RecipeComparable.AllRecipes;
            if(kit && costs.TryGetValue(kit,out var active) && Same(active,applied) &&
               Recycler.RecycleRecipes.TryGetValue(kit.PrefabHash,out var value) && ReferenceEquals(value,scrap))return;
            // A joining client can receive the server's recipe table after
            // world selection. Read the effective electronics recipe there.
            Restore();
            var equipment=Prefab.Find<DynamicThing>("ItemKitSecurityPrinter");
            var reference=Prefab.Find<DynamicThing>("ItemKitElectronicsPrinter");
            var printer=Prefab.Find<SecurityPrinter>("StructureSecurityPrinter");
            var sheets=Prefab.Find<Item>("ItemIronSheets");
            if(!equipment || !reference || !printer || !sheets ||
               !costs.TryGetValue(equipment,out oldRecipe) || !costs.TryGetValue(reference,out applied) ||
               !Recycler.RecycleRecipes.TryGetValue(reference.PrefabHash,out var materials) ||
               !Recycler.RecycleRecipes.TryGetValue(equipment.PrefabHash,out oldScrap))return;
            kit=equipment;
            scrap=new ReagentMixture(materials);
            costs[kit]=applied;
            Recycler.RecycleRecipes[kit.PrefabHash]=scrap;
            UpdateReader(oldRecipe,applied);
            // Build state zero is the kit. Only the weld step uses steel.
            // Native deconstruction uses these same fields for its refund.
            if(printer.BuildStates?.Count>1 && printer.BuildStates[1]?.Tool is {EntryQuantity2:2} tool &&
               tool.ToolEntry2 && tool.ToolEntry2.PrefabName=="ItemSteelSheets")
            {
                weld=tool;
                original=tool.ToolEntry2;
                iron=sheets;
                tool.ToolEntry2=iron;
            }
        }
        catch(Exception ex){Restore();Debug.LogWarning("Titan printer setup skipped. "+ex.Message);}
    }

    private static void UpdateReader(Recipe before,Recipe after)
    {
        // The tablet and its combined list share the same reference objects.
        foreach(var row in ElectronicReader.AutolatheRecipes)
            if(row.DynamicThing==kit && Same(row.Recipe,before))row.Recipe=after;
    }

    internal static void Restore()
    {
        if(weld!=null && weld.ToolEntry2==iron)weld.ToolEntry2=original;
        weld=null;
        original=iron=null;
        if(kit)
        {
            var costs=Autolathe.RecipeComparable.AllRecipes;
            if(costs.TryGetValue(kit,out var active) && Same(active,applied))costs[kit]=oldRecipe;
            if(Recycler.RecycleRecipes.TryGetValue(kit.PrefabHash,out var current) && ReferenceEquals(current,scrap))
                Recycler.RecycleRecipes[kit.PrefabHash]=oldScrap;
            UpdateReader(applied,oldRecipe);
        }
        kit=null;
        oldScrap=scrap=null;
    }
}
