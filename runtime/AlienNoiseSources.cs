using Assets.Scripts;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Objects.Electrical;
using Assets.Scripts.Objects.Entities;
using Assets.Scripts.Objects.Pipes;
using HarmonyLib;
using TerrainSystem;
using UnityEngine;

namespace KrakenMare;

[HarmonyPatch]
internal static partial class AlienNoise
{
    [HarmonyPostfix,HarmonyPatch(typeof(VoxelTerrain),nameof(VoxelTerrain.SetDensityWorldSpace),
        typeof(Vector3),typeof(float),typeof(RoomChangeSource),typeof(bool),typeof(bool),typeof(VoxelNodeType))]
    private static void Dug(Vector3 __0,RoomChangeSource __2)
    {
        if(__2==RoomChangeSource.VoxelRemove)Report(__0,Drill);
    }

    [HarmonyPostfix,HarmonyPatch(typeof(Explosion),nameof(Explosion.Explode))]
    private static void Detonation(Vector3 __1)=>Report(__1,Blast);

    // Called once per second in the existing sentry scan. No extra world
    // enumeration or idle draw for non-firing devices in an empty world.
    internal static void Machine(Device machine)
    {
        if(!listening || machine is not (DeepMiner or SimpleFabricatorBase) &&
           machine.PrefabName is not (SentryKit.StructureName or SentryKit.GuardName))return;
        if(machine.IsCursor || machine.IsBeingDestroyed || machine.GridController!=GridController.World ||
           !machine.IsStructureCompleted || machine.IsBroken || !machine.Powered || !machine.OnOff)return;
        if(machine is DeepMiner miner){
            if(miner.Rpm>0f)Report(machine.CenterPosition,70);
        }else if(machine is SimpleFabricatorBase printer){
            if(printer.Processing>0)Report(machine.CenterPosition,30);
        }else Sentry(machine.CenterPosition,Titan.SurfaceTime);
    }

    internal static float Masking(Vector3 ear)
    {
        if(!Titan.Read(out var weather) || weather.Mode!=2)return 1f;
        return Mathf.Clamp(1f-.065f*weather.WindAt(ear.x,ear.z).Speed,.32f,.85f);
    }

    internal static float Movement(Human human)
    {
        if(RoomController.IsRoomValid(GridController.World.RoomController.GetRoom(new WorldGrid(human.CenterPosition))))
            return 0f;
        if(human.TryGetJetpack(out var pack) && pack && pack.CurrentEmission!=0)return 54f;
        var v=human.Velocity;
        if(!human.Grounded)return 0f;
        float speed=v.x*v.x+v.z*v.z;
        return speed>10f ? 28f : speed>.16f ? 9f : 0f;
    }
}
