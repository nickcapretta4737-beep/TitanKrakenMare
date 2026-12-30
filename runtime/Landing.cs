using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Assets.Scripts;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Networking;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Entities;
using HarmonyLib;
using TerrainSystem;
using UnityEngine;

namespace KrakenMare;

// Keep the game's spawn event, inventory, seat and controlled descent. Give the
// cargo and capsule separate clear touchdown areas before physics starts. A
// radial drop normally releases four metres above ground, with only three
// seconds to finish settling before the door opens under Titan's low gravity.
[HarmonyPatch]
internal static class Landing
{
    private static readonly Vector3[] Benches =
    {
        new(0f, 26f, 0f), new(-736f, 90f, -532f), new(720f, 64f, 704f)
    };
    private static readonly int[] Rows = { -4, 5, -13, 14 };
    private static readonly ConditionalWeakTable<DynamicThing, SavedPose> Pending = new();
    private static readonly List<SavedPose> arrivals = new();
    private static float nextCheck;
    private sealed class SavedPose
    {
        internal DynamicThing Item;
        internal long Id;
        internal int Attempts;
        internal Vector3 Position;
        internal Quaternion Rotation;
        internal Vector3 Bench;
    }

    private static bool Host => GameManager.RunSimulation && !NetworkManager.IsClient &&
        Titan.IsWorld(WorldSetting.Current?.Id);

    [HarmonyPrefix, HarmonyPatch(typeof(ThingSpawnData), nameof(ThingSpawnData.Execute), typeof(Thing), typeof(Human))]
    private static void SelectPad(ThingSpawnData __instance, Thing __0, Human __1, out SpawnPositionData __state)
    {
        __state = null;
        if (__0 != null || __instance.PrefabId is not ("LanderCapsuleSmall" or "LanderMkII" or "DynamicCrate" or "DynamicGasTankAdvanced") ||
            __instance.SpawnPositionData?.SpawnPositionRule != SpawnPositionRule.Radial || !Host) return;
        try
        {
            var site = __1?.StartLocation ?? WorldSetting.Current.StartLocationData;
            // A pinned landing provided by another mod owns its own coordinates.
            if (site?.GetType() != typeof(StartLocationData)) return;
            int index = site.Id switch
            {
                "KrakenMareLanding" => 0, "KrakenMareRidge" => 1, "KrakenMareKnife" => 2, _ => -1
            };
            if (index < 0) return;
            var centre = Benches[index] + Vector3.up * Titan.Rise;
            var delta = site.WorldPosition() - centre;
            if (delta.x*delta.x + delta.z*delta.z > .01f) return;
            bool capsule = __instance.PrefabId == "LanderCapsuleSmall";
            bool tank = __instance.PrefabId == "DynamicGasTankAdvanced";
            // Use separate halves of the bench so a simultaneous cargo spawn
            // cannot overlap the descending capsule. Its door ejects toward +Z.
            foreach (int row in Rows)
            for (int column = 5; column <= 14; column += 9)
            {
                // Reserve a separate spot beside each Stranded crate even
                // before the physics registry has seen that crate. Tanks
                // mounted in an Expedition lander never enter this hook.
                float x = capsule ? column : tank ? 4.5f-column : -column;
                var p = centre + new Vector3(x, 0f, row);
                if (!Clear(p, capsule ? 108 : 7, null, out float floor)) continue;
                // The lander pivot is at its feet. The bottom of the
                // capsule is 0.327 m below its pivot and the portable
                // tank's base is 0.573 m below its pivot.
                p.y = floor + (capsule ? .36f : __instance.PrefabId=="LanderMkII" ? .025f : .60f);
                var selected = new SpawnPositionData {
                    SpawnPositionRule = SpawnPositionRule.Explicit,
                    Offset = new Vector3Reference(p),
                    Rotation = new Vector3Reference(Vector3.zero)
                };
                __state = __instance.SpawnPositionData;
                __instance.SpawnPositionData = selected;
                return;
            }
        }
        catch (Exception ex) { Debug.LogWarning("Kraken Mare used the native arrival location. "+ex); }
    }

    [HarmonyPostfix, HarmonyPatch(typeof(ThingSpawnData), nameof(ThingSpawnData.Execute), typeof(Thing), typeof(Human))]
    private static void TrackDelivery(ThingSpawnData __instance, SpawnPositionData __state, bool __result)
    {
        if (__state==null || !__result || !Host) return;
        // Only track the root we just placed. Inventory and other community
        // drops also appear in this set, so match the chosen location too.
        Vector3 selected=__instance.SpawnPositionData.Offset.ToVector3();
        foreach (long id in ThingSpawnData.PreSpawnedThingIds)
        {
            if (!Thing.TryFind(id,out DynamicThing item) || !item || item.ParentSlot!=null ||
                item.PrefabName!=__instance.PrefabId) continue;
            var d=item.Position-selected;
            if (d.x*d.x+d.z*d.z>.04f) continue;
            foreach(var pad in Benches)
            {
                var bench=pad+Vector3.up*Titan.Rise;
                var m=selected-bench;
                if(m.x*m.x+m.z*m.z>20*20 || Mathf.Abs(m.y)>1)continue;
                arrivals.Add(new SavedPose{Item=item,Id=id,Position=selected,Bench=bench});
                return;
            }
        }
    }

    [HarmonyFinalizer, HarmonyPatch(typeof(ThingSpawnData), nameof(ThingSpawnData.Execute), typeof(Thing), typeof(Human))]
    private static void RestorePlan(ThingSpawnData __instance, SpawnPositionData __state)
    {
        if (__state != null) __instance.SpawnPositionData = __state;
    }

    // A Mk II load raises the body by one metre and changes its rotation.
    // Capture the original transform before that step, and wait until the
    // rest of the save has loaded before checking what is underneath.
    [HarmonyPrefix, HarmonyPatch(typeof(Lander), nameof(Lander.DeserializeSave))]
    private static void RememberCargo(Lander __instance, ThingSaveData __0)
    {
        if (__0 is DynamicThingSaveData { ParentReferenceId: 0, Dragged: false } data &&
            data.PrefabName == "LanderMkII" && data.Velocity.sqrMagnitude < .04f &&
            data.AngularVelocity.sqrMagnitude < .04f) Remember(__instance, data);
    }

    // Vanilla Lander.DeserializeSave adds 1 m and sets quaternion.y to
    // 180 immediately before calling the base method. Restore the original
    // record before the base class copies it into network interpolation.
    [HarmonyPrefix, HarmonyPatch(typeof(DynamicThing),nameof(DynamicThing.DeserializeSave))]
    private static void KeepOriginalPose(DynamicThing __instance, ThingSaveData __0)
    {
        if (__instance is not Lander || __0==null || !Pending.TryGetValue(__instance,out var saved) ||
            saved.Id!=__0.ReferenceId || !Host) return;
        __0.WorldPosition=saved.Position;
        __0.WorldRotation=saved.Rotation;
    }

    [HarmonyPrefix, HarmonyPatch(typeof(LanderCapsule), nameof(LanderCapsule.DeserializeSave))]
    private static void RememberPod(LanderCapsule __instance, ThingSaveData __0)
    {
        if (__0?.PrefabName == "LanderCapsuleSmall") Remember(__instance,__0);
    }

    private static void Remember(DynamicThing item, ThingSaveData data)
    {
        if (!Host || data.IsCustomName || Vector3.Dot(data.WorldRotation*Vector3.up,Vector3.up) < .98f) return;
        foreach (var pad in Benches)
        {
            var centre = pad + Vector3.up * Titan.Rise;
            var delta = data.WorldPosition - centre;
            if (delta.x*delta.x + delta.z*delta.z > 21*21 || delta.y < -.08f || delta.y > 5f) continue;
            Pending.Remove(item);
            Pending.Add(item, new SavedPose { Item=item, Id=data.ReferenceId, Position = data.WorldPosition, Rotation = data.WorldRotation, Bench = centre });
            break;
        }
    }

    [HarmonyPostfix, HarmonyPatch(typeof(DynamicThing),nameof(DynamicThing.OnFinishedLoad))]
    private static void SettleOnLoad(DynamicThing __instance)
    {
        if (__instance is not (Lander or LanderCapsule) || !Pending.TryGetValue(__instance,out var saved)) return;
        Pending.Remove(__instance);
        if (Host) arrivals.Add(saved);
    }

    internal static void Reset()
    {
        arrivals.Clear();
        nextCheck=0;
    }

    internal static void Tick()
    {
        if(arrivals.Count==0 || !Host || Time.unscaledTime<nextCheck)return;
        nextCheck=Time.unscaledTime+.5f;
        // Bounded retries during load/descent only. Never periodically scan
        // the base for previously landed objects or pin them to terrain.
        for(int i=arrivals.Count-1;i>=0;i--)
        {
            var entry=arrivals[i];
            try
            {
                if(++entry.Attempts<=50 && !Settled(entry))continue;
            }
            catch(Exception ex){ Debug.LogWarning("Kraken Mare kept the delivery position. "+ex.Message); }
            arrivals.RemoveAt(i);
        }
    }

    private static bool Settled(SavedPose saved)
    {
        var item=saved.Item;
        if (!item || item.ReferenceId!=saved.Id || !item.HasAuthority || item.ParentSlot!=null ||
            item.IsBeingDragged || item.IsBeingDestroyed || item.IsCursor || item.Joint || item.OnConveyor)return true;
        if (item is LanderCapsule pod && (pod.IsDescending || !pod.IsOpen))return false;
        var body=item.ActiveRigidbody;
        if (!body || body.isKinematic || !body.detectCollisions || item.IsForceKinematic)return false;
        var pos=body.position;
        var delta=pos-saved.Position;
        if(delta.x*delta.x+delta.z*delta.z>1 || pos.y>saved.Bench.y+5.1f ||
           Vector3.Dot(body.rotation*Vector3.up,Vector3.up)<.98f)return true;
        if(body.velocity.sqrMagnitude>.04f || body.angularVelocity.sqrMagnitude>.04f)return false;
        var ground=new Vector3(pos.x,saved.Bench.y,pos.z);
        if(!Physics.Raycast(ground+Vector3.up,Vector3.down,out var hit,1.2f,
            1<<(int)Layers.Terrain,QueryTriggerInteraction.Ignore) || Mathf.Abs(hit.point.y-ground.y)>.12f)return false;
        // Use actual solid colliders, including the open pod's changed feet.
        float foot=float.PositiveInfinity;
        foreach(var part in body.GetComponentsInChildren<Collider>())
        {
            if(!part.enabled || part.isTrigger || part.attachedRigidbody!=body)continue;
            var bounds=part.bounds;
            float y=part is BoxCollider or CapsuleCollider or SphereCollider or MeshCollider {convex:true}
                ? part.ClosestPoint(bounds.center-Vector3.up*100f).y : bounds.min.y;
            foot=Mathf.Min(foot,y);
        }
        if(!float.IsFinite(foot))return false;
        if(foot-hit.point.y<=.015f)return true;
        if(!Clear(ground,7,item,out float floor))return false;
        float down=foot-Mathf.Max(floor,hit.point.y)-.003f;
        if(down<=.01f)return true;
        var target=pos-Vector3.up*down;
        var rotation=body.rotation;
        item.SnapTransform(target,rotation);
        body.position=target;
        item.ResetInterpolation(Vector3.zero,Vector3.zero);
        item.CachePositionOnSpawn();
        body.WakeUp();
        return true;
    }

    private static bool Clear(Vector3 p, int height, Thing self, out float floor)
    {
        floor = p.y;
        if (VoxelTerrain.Octree?.Root == null || GridController.World?.RoomController == null) return false;
        int y = Mathf.RoundToInt(p.y)-1;
        float peak = 0f;
        // Only accept the original flat bench. Never lower a load into a mine,
        // backfilled terrain, a ceiling or a base built under the old delivery.
        for (int x = Mathf.FloorToInt(p.x)-3; x <= Mathf.CeilToInt(p.x)+2; x++)
        for (int z = Mathf.FloorToInt(p.z)-3; z <= Mathf.CeilToInt(p.z)+2; z++)
        {
            var v = new Vector3Int(x,y,z);
            float a = VoxelTerrain.GetDensityWorldSpace(v);
            float b = VoxelTerrain.GetDensityWorldSpace(v+Vector3Int.up);
            if (a < .5f || b >= .5f || VoxelTerrain.GetDensityWorldSpace(v-Vector3Int.up) < .5f) return false;
            float h = y + VoxelConstants.TerrainMeshOffset.y + (a-.5f)/(a-b);
            if (Mathf.Abs(h-p.y) > .12f) return false;
            peak = Mathf.Max(peak,h);
            for (int dy = 2; dy <= height+1; dy++)
                if (VoxelTerrain.GetDensityWorldSpace(new Vector3Int(x,y+dy,z)) >= .5f) return false;
        }
        if (RoomController.IsRoomValid(GridController.World.RoomController.GetRoom(p+Vector3.up))) return false;
        floor = peak;
        var area = new Bounds(p + Vector3.up*(height*.5f+.10f),new Vector3(5f,height,5f));
        foreach (var item in OcclusionManager.AllThings.Active())
        {
            if (!item || item == self || item.IsBeingDestroyed || item.IsCursor ||
                item is DynamicThing {ParentSlot:not null}) continue;
            Vector3 size = item.Bounds.size;
            float extent = Mathf.Max(.4f,size.magnitude);
            if (area.Intersects(new Bounds(item.CenterPosition,Vector3.one*extent))) return false;
        }
        foreach (var part in Physics.OverlapBox(area.center, area.extents, Quaternion.identity,
            Physics.AllLayers, QueryTriggerInteraction.Ignore))
        {
            if (self && (part.transform.IsChildOf(self.transform) ||
                Thing.Find(part) is DynamicThing member && member.RootParent == self)) continue;
            return false;
        }
        return true;
    }
}
