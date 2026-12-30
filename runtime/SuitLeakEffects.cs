using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading;
using Assets.Scripts;
using Assets.Scripts.Objects.Clothing;
using Assets.Scripts.Objects.Entities;
using Assets.Scripts.Objects.Items;
using Cysharp.Threading.Tasks;
using HarmonyLib;
using UnityEngine;

namespace KrakenMare;

// Suit and SuitBase implement the same effects separately. The gas leak
// belongs to the item, while the particles and audio belong to its wearer.
[HarmonyPatch]
internal static class SuitLeakEffects
{
    internal const BindingFlags Declared=BindingFlags.Instance|BindingFlags.Public|BindingFlags.DeclaredOnly;
    private static readonly ConditionalWeakTable<AtmosphericItem,Dictionary<LeakReference,CancellationTokenSource>> running=new();

    [HarmonyTargetMethods]
    internal static IEnumerable<MethodBase> Targets()
    {
        yield return typeof(Suit).GetMethod(nameof(Suit.EnableLeak),SuitLeakEffects.Declared);
        yield return typeof(SuitBase).GetMethod(nameof(SuitBase.EnableLeak),SuitLeakEffects.Declared);
    }

    [HarmonyPrefix]
    private static bool Begin(AtmosphericItem __instance,int __0,out LeakReference __state)
    {
        __state=null;
        if(!Titan.IsWorld(WorldManager.CurrentWorldId))return true;
        // Native WaitForEntity throws after 20 seconds on a loose suit.
        // SetWearableVisibility will request the effect again on equip.
        if(GameManager.IsBatchMode || __instance.IsBeingDestroyed || !__instance.IsLeaking)return false;
        var wearer=__instance is Suit suit ? suit.ParentEntity : ((SuitBase)__instance).ParentEntity;
        if(!wearer || wearer.IsBeingDestroyed || !ReferenceEquals(wearer.LeakReferences,__instance.LeakReferences))return false;
        var effect=Available(__instance.LeakReferences,__0);
        if(effect==null || !effect.Visualizer || !effect.Transform || effect.Visualizer.activeSelf)return false;
        __state=effect;
        return true;
    }

    internal static LeakReference Available(List<LeakReference> slots,int index)
    {
        if(slots==null || (uint)index>=(uint)slots.Count)return null;
        var effect=slots[index];
        // A running effect blinks off. Starting another task in that gap
        // would overwrite the first one's cancellation token.
        if(effect?.TaskCancel is {IsCancellationRequested:false} && effect.LeakTask.Status==UniTaskStatus.Pending)return null;
        return effect;
    }

    [HarmonyPostfix]
    internal static void Remember(AtmosphericItem __instance,LeakReference __state)
    {
        if(__state?.TaskCancel is {} cancel)running.GetOrCreateValue(__instance)[__state]=cancel;
    }

    internal static bool Stop(AtmosphericItem item)
    {
        if(!running.TryGetValue(item,out var effects))return false;
        running.Remove(item);
        foreach(var pair in effects){
            var effect=pair.Key;
            // A replacement suit may already be using the same emitter.
            bool owns=ReferenceEquals(effect.TaskCancel,pair.Value);
            if(owns && effect.LeakTask.Status!=UniTaskStatus.Pending)continue;
            pair.Value.Cancel();
            if(!owns)continue;
            if(effect.Visualizer)effect.Visualizer.SetActive(false);
            if(effect.LeakAudio)effect.LeakAudio.Stop(Animator.StringToHash("AirLeak"));
        }
        return true;
    }
}

[HarmonyPatch]
internal static class DetachSuitLeaks
{
    [HarmonyTargetMethods]
    internal static IEnumerable<MethodBase> Targets()
    {
        yield return typeof(Suit).GetMethod(nameof(Suit.OnExitInventory),SuitLeakEffects.Declared);
        yield return typeof(SuitBase).GetMethod(nameof(SuitBase.OnExitInventory),SuitLeakEffects.Declared);
        yield return typeof(Suit).GetMethod(nameof(Suit.OnDestroy),SuitLeakEffects.Declared);
        yield return typeof(SuitBase).GetMethod(nameof(SuitBase.OnDestroy),SuitLeakEffects.Declared);
    }

    [HarmonyPrefix]
    internal static void Detach(AtmosphericItem __instance)
    {
        // Native OnDestroy clears the list even while LeakEffects is
        // awaiting its next frame. Cancel first, even during world unload.
        if(!SuitLeakEffects.Stop(__instance) && !Titan.IsWorld(WorldManager.CurrentWorldId))return;
        // Never clear a human's shared list. Native code still reads Count
        // on unequipped suits, including those in a container.
        if(__instance.LeakReferences is not {Count:0})__instance.LeakReferences=new();
    }
}
