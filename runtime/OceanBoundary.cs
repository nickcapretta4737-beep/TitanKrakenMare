using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using Assets.Scripts;
using Assets.Scripts.Atmospherics;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Objects;
using HarmonyLib;
using UnityEngine;

namespace KrakenMare;

[HarmonyPatch]
internal static class OceanBoundary
{
    [HarmonyPostfix,HarmonyPatch(typeof(GlobalAtmosphereLiquid),nameof(GlobalAtmosphereLiquid.IsUnderGlobalLiquid),typeof(Vector3))]
    private static void Submerged(Vector3 __0, ref bool __result)
    {
        // IsSubmerged checks the local liquid height after the global
        // query. A filling breach must reach that second check.
        if(__0.y<=41 && Titan.Read(out _))
            __result=!Inundation.PhysicalFlood(new WorldGrid(__0).Value) && Sea.Open(__0);
    }

    [HarmonyPostfix,HarmonyPatch(typeof(GlobalAtmosphereLiquid),nameof(GlobalAtmosphereLiquid.GetWorldGridLiquidVolumeRatio),typeof(WorldGrid))]
    private static void Fill(WorldGrid __0,ref float __result)
    {
        if(__0.Value.y>420 || !Titan.Read(out Front f))return;
        if(Inundation.PhysicalFlood(__0.Value)){__result=0f;return;}
        var bottom=__0.Value.ToVector3()-Vector3.up*.999f;
        if(bottom.y<f.SeaLevel && Sea.Open(bottom))
            __result=Mathf.Max(__result, Mathf.Clamp01(.5f*(f.SeaLevel-bottom.y)));
    }

    // Don't draw Stationeers' generic distant ocean over the methane mesh.
    // Local spills and catch basins keep the game's actual liquid simulation.
    [HarmonyPrefix,HarmonyPatch(typeof(LiquidSolver),"BuildDistantGlobalWater",typeof(Vector3))]
    private static bool Distant() => !Titan.IsWorld(WorldManager.CurrentWorldId);
    [HarmonyPrefix,HarmonyPatch(typeof(LiquidSolver),"BuildGlobalRenderBatches",typeof(Vector3))]
    private static bool Near() => !Titan.IsWorld(WorldManager.CurrentWorldId);

    // The native global water force pushes everything upwards at up to 15 m/s².
    // The sea has a separate partial displacement model. Native *local* water
    // and the ordinary force from currents remain active on every map.
    [HarmonyTranspiler,HarmonyPatch(typeof(DynamicThing),nameof(DynamicThing.PhysicsUpdate),new Type[]{})]
    private static IEnumerable<CodeInstruction> SeaDrag(IEnumerable<CodeInstruction> instructions)
    {
        var global=AccessTools.DeclaredMethod(typeof(GlobalAtmosphereLiquid),nameof(GlobalAtmosphereLiquid.IsUnderGlobalLiquid),new[]{typeof(Vector3)});
        foreach(var code in instructions){
            if(code.Calls(global)) code.operand=AccessTools.DeclaredMethod(typeof(OceanBoundary),nameof(UseDefaultLift));
            yield return code;
        }
    }
    private static bool UseDefaultLift(Vector3 p) => !Titan.IsWorld(WorldManager.CurrentWorldId) &&
        GlobalAtmosphereLiquid.IsUnderGlobalLiquid(p);
}

// Substitute the pressure difference in the native wall solver. It still
// decides what seals the face, how ratings combine, and how much damage to
// apply. A face with equal loads on both sides sees no differential.
[HarmonyPatch]
internal static class HullPressure
{
    [HarmonyTargetMethods]
    private static IEnumerable<MethodBase> Targets()
    {
        yield return AccessTools.DeclaredMethod(typeof(Atmosphere),"ReactWithStructures",Type.EmptyTypes);
        yield return AccessTools.DeclaredMethod(typeof(Atmosphere),"CheckStressOnStructuresClient",Type.EmptyTypes);
        foreach(var asm in AppDomain.CurrentDomain.GetAssemblies()){
            if(asm.IsDynamic)continue;
            var type=asm.GetType("AdvancedAirtightFrames.PressureWholeCell",false);
            if(type==null)continue;
            var method=AccessTools.DeclaredMethod(type,"Evaluate",new[]{typeof(Atmosphere),typeof(bool)});
            if(method!=null && method.IsStatic)yield return method;
        }
    }

    [HarmonyTranspiler]
    private static IEnumerable<CodeInstruction> WaterSide(IEnumerable<CodeInstruction> instructions,MethodBase __originalMethod)
    {
        var code=new List<CodeInstruction>(instructions);
        var sample=AccessTools.Method(typeof(AtmosphericsController),"SampleGlobalAtmosphere",new[]{typeof(WorldGrid),typeof(bool)});
        var sub=AccessTools.Method(typeof(PressurekPa),"op_Subtraction",new[]{typeof(PressurekPa),typeof(PressurekPa)});
        int read=code.FindIndex(c=>c.Calls(sample));
        int delta=code.FindIndex(c=>c.Calls(sub));
        // The optional whole-cell frame solver converts each side to
        // double kPa before subtraction and calls Math.Abs.
        bool scalar=__originalMethod.IsStatic && delta<0;
        if(scalar && read>=0){
            var abs=AccessTools.Method(typeof(Math),nameof(Math.Abs),new[]{typeof(double)});
            int match=code.FindIndex(read,c=>c.Calls(abs));
            if(match>read && code[match-1].opcode==OpCodes.Sub)delta=match-1;
        }
        var ctor=AccessTools.Constructor(typeof(WorldGrid),new[]{typeof(Grid3)});
        bool construct=read>=3 && code[read-2].opcode==OpCodes.Newobj && Equals(code[read-2].operand,ctor);
        int local=read-(construct?3:2);
        if(local<0 || delta<=read || !code[local].IsLdloc() || (!scalar && code.FindLastIndex(c=>c.Calls(sub))!=delta))
        {
            Debug.LogWarning("Kraken Mare left an unknown pressure calculation unmodified in "+__originalMethod);
            return code;
        }
        var change=code[delta];
        var first=new CodeInstruction(OpCodes.Ldarg_0).MoveLabelsFrom(change);
        first.blocks.AddRange(change.blocks);
        change.blocks.Clear();
        code.Insert(delta++,first);
        code.Insert(delta++,new CodeInstruction(code[local].opcode,code[local].operand));
        if(construct)code.Insert(delta,new CodeInstruction(OpCodes.Newobj,ctor));
        change.opcode=OpCodes.Call;
        change.operand=AccessTools.Method(typeof(HullPressure),scalar ? nameof(DifferenceKPa) : nameof(Difference));
        return code;
    }

    private static double DifferenceKPa(double a,double b,Atmosphere cell,WorldGrid neighbor) =>
        Difference(new PressurekPa(a),new PressurekPa(b),cell,neighbor).ToDouble();

    private static PressurekPa Difference(PressurekPa a,PressurekPa b,Atmosphere cell,WorldGrid neighbor)
    {
        if(!Titan.Read(out Front f) || cell.ParentGridController!=GridController.World ||
           (cell.Grid.y>420 && neighbor.Value.y>420))return a-b;
        Vector3 left=cell.Grid.ToVector3(), right=neighbor.Value.ToVector3();
        float faceY=.5f*(left.y+right.y);
        if(faceY>=f.SeaLevel)return a-b;
        // Test just inside each side. A horizontal floor can be above a
        // flooded cell whose roof blocks a vertical sky ray.
        bool leftWet=Sea.Open(left),rightWet=Sea.Open(right);
        if(!leftWet && !rightWet)return a-b;
        var head=new PressurekPa(Sea.SeaPressure(f.SeaLevel-faceY));
        return (leftWet ? head:a) - (rightWet ? head:b);
    }
}
