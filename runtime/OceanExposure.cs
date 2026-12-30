using System;
using Assets.Scripts;
using Assets.Scripts.Atmospherics;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Networking;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Electrical;
using Assets.Scripts.Objects.Entities;
using Assets.Scripts.UI;
using HarmonyLib;
using UnityEngine;

namespace KrakenMare;

[HarmonyPatch]
internal static class OceanExposure
{
    private enum Contact : byte { Dry, Torso, Head }

    private static bool Host => GameManager.RunSimulation && !NetworkManager.IsClient &&
        GameManager.GameState==GameState.Running && !WorldManager.IsGamePaused;

    private static bool Immersed(Vector3 point,float level)
    {
        if(!(point.y>=0f && point.y<level))return false;
        var grid=new WorldGrid(point);
        if(Cell.IsInCrewModule(grid,out _))return false;
        if(!Inundation.PhysicalFlood(grid.Value) && Sea.Open(point))return true;

        // A breach fills from the bottom up. Reclosing the wall stops the
        // supply, but leaves the existing liquid until it is drained. Never
        // create an atmosphere, infer water from altitude, or count dry rooms.
        var cell=AtmosphericsController.World?.GetAtmosphereLocal(grid,allowCrewModules:false);
        if(cell==null || cell.BeingDestroyed || cell.Mode!=AtmosphereHelper.AtmosphereMode.World ||
           cell.ParentGridController!=GridController.World || cell.TotalVolumeLiquids<=LiquidSolver.RenderThreshold(cell) ||
           !(point.y<grid.Value.ToVector3().y-1f+2f*Mathf.Clamp01(cell.LiquidVolumeRatio)))return false;
        return MethaneFlood(cell);
    }

    // Ordinary water and a trace of condensate are not a methane flood.
    internal static bool MethaneFlood(Atmosphere cell) =>
        cell.GasMixture.LiquidMethane.Volume.ToDouble()>.5d*cell.GasMixture.VolumeLiquids.ToDouble();

    private static Contact Sample(Human h,bool headOnly=false)
    {
        if(!Titan.Read(out Front front) || !h || h.IsDead || h.IsArtificial || h.IsCursor ||
           h.IsBeingDestroyed || !h.OrganBrain || (!h.IsLocalPlayer && !h.OrganBrain.IsOnline) ||
           GridController.World?.RoomController==null || h.GridController!=GridController.World ||
           h.RootParent is ILifeSuspender { IsSuspendingLife:true } ||
           h.ParentSlot?.Parent is LanderCapsule { IsOpen:false })return Contact.Dry;

        var suit=h.Suit?.AsThing;
        bool covered=suit && !suit.IsBroken && !suit.IsLeaking && h.Suit.LeakRatio<=0f;
        var helmet=h.HeadAsSpaceHelmet;
        if(covered && h.HasInternals && h.InternalsOn && helmet && !helmet.IsBroken && !helmet.IsLeaking)
            return Contact.Dry;
        if(Immersed(OceanPressure.AtHead(h),front.SeaLevel))return Contact.Head;
        return !headOnly && !covered && Immersed(h.CenterPosition,front.SeaLevel) ? Contact.Torso : Contact.Dry;
    }

    // The setter also marks the normal oxygen-quality replication flag.
    private static readonly Action<Entity,float> SetQuality=(Action<Entity,float>)Delegate.CreateDelegate(
        typeof(Action<Entity,float>),AccessTools.PropertySetter(typeof(Entity),nameof(Entity.OxygenQuality)));

    [HarmonyPrefix,HarmonyPatch(typeof(Entity),"LifeBreathe",new Type[]{})]
    private static bool Breathe(Entity __instance)
    {
        if(!Host || __instance is not Human h || Sample(h,headOnly:true)!=Contact.Head)return true;
        // Native TakeBreath happens BEFORE the mix. Skip both underwater.
        // Brain.OnLifeTick still consumes stored oxygen normally. Neither
        // the shared atmospheric cell nor any tank or helmet is modified.
        SetQuality(h,0f);
        return false;
    }

    private readonly struct Injury
    {
        internal readonly Contact Wet;
        internal readonly float Oxygen,Toxic,Cold;
        internal Injury(Human h,Contact wet)
        {
            Wet=wet;
            var body=h.DamageState;
            var lungs=h.OrganLungs?.DamageState;
            Oxygen=body.Oxygen;
            Toxic=body.Toxic+(lungs?.Toxic??0f);
            Cold=body.Burn+(lungs?.Burn??0f);
        }
    }

    [HarmonyPrefix,HarmonyPatch(typeof(Human),nameof(Human.OnLifeTick))]
    private static void BeforeLife(Human __instance,out Injury __state)
    {
        __state=default;
        if(!Host || __instance.DamageState is not { Defend:false, Indestructable:false })return;
        var wet=Sample(__instance);
        if(wet!=Contact.Dry)__state=new Injury(__instance,wet);
    }

    // Count harm already applied by the native brain and lungs this tick.
    // Only make up each channel's shortfall. Never set absolute health,
    // bypass medical rescue, or multiply an injury by frame rate or depth.
    private static void Add(IndestructableDamageState state,DamageUpdateType type,float amount,float applied)
    {
        amount-=Mathf.Max(0f,applied);
        if(amount>0f && state is { Defend:false, Indestructable:false })
            state.Damage(ChangeDamageType.Increment,amount,type);
    }

    [HarmonyPostfix,HarmonyPatch(typeof(Human),nameof(Human.OnLifeTick))]
    private static void AfterLife(Human __instance,bool __result,Injury __state)
    {
        if(!__result || __state.Wet==Contact.Dry || __instance.IsDead || !Host)return;
        var body=__instance.DamageState;
        var after=new Injury(__instance,__state.Wet);
        float dt=Mathf.Clamp(GameManager.GameTickSpeedMs*.001f,0f,1f);
        // Gameplay rates per second. Stationeers uses Burn for cold injury
        // and routes the body's Oxygen damage to the brain.
        Add(body,DamageUpdateType.Burn,.02f*body.MaxDamage*dt,after.Cold-__state.Cold);
        if(__state.Wet!=Contact.Head)return;
        Add(body,DamageUpdateType.Oxygen,.025f*body.MaxDamage*dt,after.Oxygen-__state.Oxygen);
        var lungs=__instance.OrganLungs?.DamageState??body;
        Add(lungs,DamageUpdateType.Toxic,.02f*lungs.MaxDamage*dt,after.Toxic-__state.Toxic);
    }

    // Use the player's own position on each client for the native alarms.
    // These callbacks only affect feedback. All injuries are host-owned.
    private static Contact warning;
    private static long owner;

    [HarmonyPostfix,HarmonyPatch(typeof(StatusUpdates),nameof(StatusUpdates.RefreshAtmosphereValues))]
    private static void ReadWarnings()
    {
        var h=StatusUpdates.Parent?.AsHuman;
        warning=h && h.IsLocalPlayer ? Sample(h) : Contact.Dry;
        owner=warning==Contact.Dry ? 0 : h.ReferenceId;
    }

    private static bool Showing => owner>0 && StatusUpdates.Parent?.ReferenceId==owner && Titan.Read(out _);

    [HarmonyPostfix,HarmonyPatch(typeof(StatusUpdates),nameof(StatusUpdates.IsColdCritical))]
    private static void Cold(ref bool __result) => __result|=warning!=Contact.Dry && Showing;

    [HarmonyPostfix,HarmonyPatch(typeof(StatusUpdates),nameof(StatusUpdates.IsToxinCritical))]
    private static void Poison(ref bool __result) => __result|=warning==Contact.Head && Showing;

    [HarmonyPostfix,HarmonyPatch(typeof(StatusUpdates),nameof(StatusUpdates.IsOxygenCritical))]
    private static void Drowning(ref bool __result) => __result|=warning==Contact.Head && Showing;
}
