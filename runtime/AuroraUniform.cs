using System;
using System.Collections.Generic;
using System.Reflection.Emit;
using System.Text;
using Assets.Scripts;
using Assets.Scripts.Inventory;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Clothing;
using Assets.Scripts.Objects.Entities;
using Assets.Scripts.UI;
using HarmonyLib;
using UnityEngine;

namespace KrakenMare;

[HarmonyPatch]
internal static partial class AuroraUniform
{
    internal const string Id="UniformKrakenAurora";
    private const float ShowerMax=1.5f;
    private const string Cooling="Aurora Flow   •   Cooling active\nHygiene maintained at 150%. Open your uniform to use the toilet.";

    internal static void Configure(Item uniform)
    {
        // Keep the donor's pockets and credit-card slot at their saved indices.
        AddTank(uniform,"KrakenClean");
        AddTank(uniform,"KrakenDirty");
        uniform.Interactables.Add(new Interactable{
            Parent=uniform,Action=InteractableType.Button1,CanKeyInteract=true,
            StringKey="KrakenToilet",StringHash=Animator.StringToHash("KrakenToilet"),KeyMap="",ActionName=""
        });
    }

    private static void AddTank(Item uniform,string key)
    {
        uniform.Slots.Add(new Slot{
            Parent=uniform,Action=(InteractableType)((int)InteractableType.Slot1+uniform.Slots.Count),
            Type=Slot.Class.LiquidCanister,StringKey=key,StringHash=Animator.StringToHash(key),
            SpecificTypePrefabHashes=Array.Empty<int>(),RealWorldScale=true,Size=new Vector3(.5f,.65f,.5f),
            HidesOccupant=true,IsInteractable=true,IsSwappable=true,AllowDragging=true
        });
    }

    internal static bool Worn(Human h)=>h && h.UniformSlot?.Get() is Uniform item && item &&
        item.PrefabName==Id && item.ParentSlot==h.UniformSlot && !item.IsCursor && !item.IsBeingDestroyed &&
        !item.IsBroken && !h.IsDead && !h.IsArtificial && !h.IsBeingDestroyed && !h.IsCursor &&
        Titan.IsWorld(WorldManager.CurrentWorldId);

    // Use native synchronization. No frame loop, inventory sweeps or changes
    // to the game's difficulty, sanitation, or gas and suit temperatures.
    [HarmonyPostfix,HarmonyPatch(typeof(Human),"OnUniformOccupantChanged")]
    private static void Equipped(Human __instance)
    {
        if(GameManager.RunSimulation && Worn(__instance))Refresh(__instance);
    }
    private static void Refresh(Human wearer)
    {
        if(wearer.Hygiene!=ShowerMax)wearer.Hygiene=ShowerMax;
    }
    [HarmonyPrefix,HarmonyPatch(typeof(Human),"AssessHygiene")]
    private static bool Maintain(Human __instance)
    {
        if(!Worn(__instance))return true;
        if(GameManager.RunSimulation)Refresh(__instance);
        return false;
    }
    [HarmonyPrefix,HarmonyPatch(typeof(Human),"CalculateHygieneChange")]
    private static bool Rate(Human __instance,ref float __result)
    {
        if(!Worn(__instance))return true;
        __result=0;
        return false;
    }
    [HarmonyPrefix,HarmonyPatch(typeof(Human),"AppendHygieneTooltip")]
    private static bool Explain(Human __instance,StringBuilder __0,ref StringBuilder __result)
    {
        if(!Worn(__instance))return true;
        __result=__0.AppendLine(Cooling);
        return false;
    }
    [HarmonyPrefix,HarmonyPatch(typeof(StatusUpdates),nameof(StatusUpdates.HygieneToolTip))]
    private static bool Status(ref string __result)
    {
        if(!Worn(InventoryManager.ParentHuman))return true;
        __result=Cooling;
        return false;
    }

    // LifeDehydrate computes the heat supplement as max(.1, Celsius/100).
    // Use the cool-weather minimum, preserving normal thirst and modifiers.
    [HarmonyTranspiler,HarmonyPatch(typeof(Human),"LifeDehydrate")]
    internal static IEnumerable<CodeInstruction> Coolant(IEnumerable<CodeInstruction> instructions)
    {
        var code=new List<CodeInstruction>(instructions);
        var max=AccessTools.Method(typeof(Mathf),nameof(Mathf.Max),new[]{typeof(float),typeof(float)});
        int at=code.FindIndex(i=>i.Calls(max));
        if(at<0 || code.FindLastIndex(i=>i.Calls(max))!=at){
            Debug.LogWarning("Titan did not recognize the heat modifier. Retaining standard hydration.");
            return code;
        }
        code.Insert(at+1,new CodeInstruction(OpCodes.Ldarg_0));
        code.Insert(at+2,new CodeInstruction(OpCodes.Call,AccessTools.Method(typeof(AuroraUniform),nameof(Cooled))));
        return code;
    }
    internal static float Cooled(float heat,Human human) => heat > .1f && Worn(human) ? .1f : heat;
}
