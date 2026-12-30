using System;
using System.Collections.Generic;
using System.Globalization;
using Assets.Scripts;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Networking;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Entities;
using HarmonyLib;
using UnityEngine;

namespace KrakenMare;

// Only a hand release lights the fuse. Printers, cargo and inventory transfers
// all use the same prefab, so a loose item alone cannot mean "deployed".
[HarmonyPatch]
internal static class PickupSignal
{
    internal const string Id="ItemKrakenPickupGrenade";
    internal const float Duration=90f;
    private const string Prefix="Pickup smoke / T+";
    private static readonly List<(DynamicThing Item,double Until)> live=new();
    private static readonly HashSet<DynamicThing> swapping=new();
    internal static bool Any => live.Count!=0;
    internal static void Reset()
    {
        live.Clear();
        swapping.Clear();
    }

    [HarmonyPrefix,HarmonyPatch(typeof(DynamicThing),nameof(DynamicThing.MoveToWorld),
        new[]{typeof(Vector3),typeof(Quaternion),typeof(Vector3),typeof(Vector3),typeof(float)})]
    private static void BeforeDrop(DynamicThing __instance,out bool __state)
    {
        __state=__instance.PrefabName==Id && !__instance.IsCursor &&
            __instance.ParentSlot?.Parent is Human h &&
            (__instance.ParentSlot==h.LeftHandSlot || __instance.ParentSlot==h.RightHandSlot) &&
            GameManager.RunSimulation && !NetworkManager.IsClient && Titan.Read(out _);
    }

    [HarmonyPostfix,HarmonyPatch(typeof(DynamicThing),nameof(DynamicThing.MoveToWorld),
        new[]{typeof(Vector3),typeof(Quaternion),typeof(Vector3),typeof(Vector3),typeof(float)})]
    private static void AfterDrop(DynamicThing __instance,bool __state,bool __result)
    {
        if(!__state || !__result || __instance.ParentSlot!=null || __instance.IsBeingDestroyed)return;
        // SwapSlotsAsync temporarily moves its first item to the world under
        // Defend. SortContents uses Indestructable for the same purpose.
        // Let the synchronous moves finish before disabling pickup.
        if(__instance.DamageState.Defend || __instance.Indestructable)
        {
            swapping.Add(__instance);
            return;
        }
        swapping.Remove(__instance);
        Ignite(__instance);
    }

    private static void Ignite(DynamicThing item)
    {
        double until=Titan.SurfaceTime+Duration;
        item.CanPickup=false;
        // The native replicated label carries the absolute world-clock expiry
        // to late joiners and through a save, without a timer packet every frame.
        item.CustomName=Prefix+until.ToString("F2",CultureInfo.InvariantCulture);
        live.Add((item,until));
    }

    private static bool ReadEnd(DynamicThing item,out double end)
    {
        end=0;
        string label=item.CustomName;
        return label!=null && label.StartsWith(Prefix,StringComparison.Ordinal) &&
            double.TryParse(label.AsSpan(Prefix.Length),NumberStyles.AllowDecimalPoint,
                CultureInfo.InvariantCulture,out end) && double.IsFinite(end);
    }

    [HarmonyPostfix,HarmonyPatch(typeof(DynamicThing),nameof(DynamicThing.DeserializeSave))]
    private static void Restore(DynamicThing __instance)
    {
        if(__instance.PrefabName!=Id || __instance.IsCursor || __instance.ParentSlot!=null ||
            NetworkManager.IsClient || !ReadEnd(__instance,out var end))return;
        __instance.CanPickup=false;
        live.Add((__instance,end));
    }

    internal static bool Active(DynamicThing item,out float secondsLeft)
    {
        secondsLeft=0;
        if(!item || item.PrefabName!=Id || item.IsBeingDestroyed || item.IsCursor || item.ParentSlot!=null)return false;
        if(NetworkManager.IsClient)
        {
            if(!ReadEnd(item,out var end))return false;
            secondsLeft=(float)Math.Clamp(end-Titan.SurfaceTime,0,Duration);
            if(secondsLeft>0)item.CanPickup=false;
        }
        else foreach(var entry in live)
            if(entry.Item==item)
            {
                secondsLeft=(float)Math.Clamp(entry.Until-Titan.SurfaceTime,0,Duration);
                break;
            }
        return secondsLeft>0;
    }

    internal static bool IsMarker(Collider part)=>Any && part &&
        Active(part.GetComponentInParent<DynamicThing>(),out _);

    internal static bool Find(Vector3 board,out Vector3 origin)
    {
        origin=board;
        if(!Any || !Titan.Read(out var front))return false;
        float best=100f*100f;
        bool found=false;
        foreach(var (item,_) in live)
        {
            if(!Active(item,out _) || item.IsBeingDragged || item.GridController!=GridController.World ||
                !(item.Velocity.sqrMagnitude<=.04f))continue;
            Vector3 p=item.Position;
            float distance=(board-p).sqrMagnitude;
            if(!(distance<=best) || !AlienTerrain.Dry(p,front.SeaLevel))continue;
            best=distance;
            origin=p;
            found=true;
        }
        return found;
    }

    internal static void Tick(double now)
    {
        if(swapping.Count>0)
        {
            foreach(var pending in swapping)
                if(pending && pending.ParentSlot==null && !pending.IsCursor && !pending.IsBeingDestroyed)
                    Ignite(pending);
            swapping.Clear();
        }
        for(int i=live.Count-1;i>=0;i--)
        {
            var (item,until)=live[i];
            if(item && !item.IsBeingDestroyed && item.PrefabName==Id && !item.IsCursor)
            {
                if(item.ParentSlot!=null)
                {
                    item.CanPickup=true;
                    item.CustomName=string.Empty;
                }
                else if(until>now && until<=now+Duration+1)continue;
                else OnServer.Destroy(item);
            }
            live.RemoveAt(i);
        }
    }
}
