using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using Assets.Scripts;
using Assets.Scripts.Atmospherics;
using Assets.Scripts.GridSystem;
using HarmonyLib;
using UnityEngine;
using Gas=Assets.Scripts.Atmospherics.Chemistry.GasType;

namespace KrakenMare;

// Stationeers checks a gas against the *whole* planetary pressure. At 93 K
// this turned all CH4 into global liquid before anyone could capture it.
// Keep free atmospheric gases gaseous. Intakes, flooding, tanks and pipes
// supply physical liquid independently of this atmospheric phase step.
[HarmonyPatch]
internal static class PolarAir
{
    [HarmonyPrefix,HarmonyPatch(typeof(GlobalGasMix),nameof(GlobalGasMix.StateChangeMoleQuantity))]
    private static bool KeepVapour(GlobalGasMix __instance, Gas __0, ref MoleEnergy __result)
    {
        if (__0 is not (Gas.Methane or Gas.Hydrogen) || !Titan.IsWorld(WorldManager.CurrentWorldId) ||
            !ReferenceEquals(__instance, PlanetaryAtmosphereSimulation.GetGlobalGasMix())) return true;
        __result=MoleEnergy.Zero;
        return false;
    }

    // Miller's Tide replaces the native call with a five-argument static
    // wrapper. Branch around that exact call only for Titan surface air.
    // Other maps run the original instruction, including any Miller logic.
    [HarmonyAfter("local.millerstide.puddles")]
    [HarmonyTranspiler,HarmonyPatch(typeof(Atmosphere),nameof(Atmosphere.StateChange))]
    private static IEnumerable<CodeInstruction> LocalPhase(IEnumerable<CodeInstruction> instructions, ILGenerator generator)
    {
        var change=AccessTools.DeclaredMethod(typeof(GasMixture),nameof(GasMixture.StateChange),
            new[]{typeof(AtmosphereHelper.MatterState),typeof(PressurekPa),typeof(VolumeLitres)});
        var phase=AccessTools.DeclaredMethod(typeof(PolarAir),nameof(Phase));
        bool Miller(CodeInstruction op)
        {
            if (op.opcode!=OpCodes.Call || op.operand is not MethodInfo method ||
                method.DeclaringType?.FullName!="MillersTide.TidePuddleEvaporation" ||
                method.Name!="ChangeCell" || !method.IsStatic || method.ReturnType!=phase.ReturnType) return false;
            var expected=phase.GetParameters();
            var args=method.GetParameters();
            if(args.Length!=expected.Length)return false;
            for(int i=0;i<args.Length;i++)if(args[i].ParameterType!=expected[i].ParameterType)return false;
            return true;
        }
        var code=new List<CodeInstruction>(instructions);
        var calls=code.FindAll(op=>(change!=null && op.Calls(change)) || Miller(op));
        if(calls.Count!=1){
            UnityEngine.Debug.LogWarning("Kraken Mare could not identify the atmospheric phase step. Check compatible atmosphere mods.");
            return code;
        }
        var call=calls[0];
        int index=code.IndexOf(call);
        if(!Miller(call)){
            code.Insert(index,new CodeInstruction(OpCodes.Ldarg_0).MoveLabelsFrom(call));
            call.opcode=OpCodes.Call;
            call.operand=phase;
            return code;
        }
        // The guard consumed the extra ldarg.0. Drop Miller's cell argument
        // only on the Titan path, leaving the native four operands in place.
        var other=generator.DefineLabel();
        var done=generator.DefineLabel();
        var start=new CodeInstruction(OpCodes.Ldarg_0).MoveLabelsFrom(call);
        call.labels.Add(other);
        code[index+1].labels.Add(done);
        code.InsertRange(index,new[]{
            start, new CodeInstruction(OpCodes.Call,AccessTools.DeclaredMethod(typeof(PolarAir),nameof(SurfaceAir))),
            new CodeInstruction(OpCodes.Brfalse,other), new CodeInstruction(OpCodes.Pop),
            new CodeInstruction(OpCodes.Call,AccessTools.DeclaredMethod(typeof(PolarAir),nameof(ChangeOtherGases))),
            new CodeInstruction(OpCodes.Br,done)
        });
        return code;
    }

    private static bool SurfaceAir(Atmosphere cell) =>
        cell.Mode==AtmosphereHelper.AtmosphereMode.World && Titan.IsWorld(WorldManager.CurrentWorldId) &&
        cell.ParentGridController==GridController.World && (cell.ParentGridController==null ||
        (!PlanetaryAtmosphereSimulation.IsInSpaceAtmosphere(cell.Grid) && !Cell.IsInCrewModule(cell.WorldGrid,out _)));

    internal static GasMixture Phase(ref GasMixture mix, AtmosphereHelper.MatterState state,
        PressurekPa pressure,VolumeLitres volume,Atmosphere cell)
    {
        if(!SurfaceAir(cell))return mix.StateChange(state,pressure,volume);
        return ChangeOtherGases(ref mix,state,pressure,volume);
    }

    // Exclude only the two vapours. Existing liquid can still evaporate and
    // newly added floodwater remains in the native liquid solver.
    private static GasMixture ChangeOtherGases(ref GasMixture mix, AtmosphereHelper.MatterState state,
        PressurekPa pressure,VolumeLitres volume)
    {
        var methane=mix.Methane;
        var hydrogen=mix.Hydrogen;
        mix.Methane.Clear();
        mix.Hydrogen.Clear();
        try {return mix.StateChange(state,pressure,volume);}
        finally {mix.Methane=methane;mix.Hydrogen=hydrogen;}
    }

    [HarmonyPrefix,HarmonyPatch(typeof(PlanetaryAtmosphereSimulation),"TickPlanetarySimulation")]
    private static void RecoverLegacy()
    {
        if(!Titan.IsWorld(WorldManager.CurrentWorldId)) return;
        var gas=PlanetaryAtmosphereSimulation.GetGlobalGasMix();
        if(gas==null || gas.Get(Gas.Hydrogen).ToDouble()>0) return;
        if(Upgrade(gas,ref PlanetaryAtmosphereSimulation.LatentEnergyOffset))
            Debug.Log("Kraken Mare restored atmospheric methane from the 0.1 planetary reservoir. Local contents untouched.");
    }

    internal static bool Upgrade(GlobalGasMix gas,ref MoleEnergy heat)
    {
        double cells=gas.Volume.ToDouble()/8000d;
        if(!(cells>0) || gas.Get(Gas.Hydrogen).ToDouble()>0 || gas.Get(Gas.Helium).ToDouble()>0) return false;
        double nitrogen=gas.Get(Gas.Nitrogen).ToDouble();
        double vapour=gas.Get(Gas.Methane).ToDouble();
        double liquid=gas.Get(Gas.LiquidMethane).ToDouble();
        // Require the old nitrogen signature. Leave modified atmospheres and
        // any excess methane e.g. a player's spill alone.
        if(!(Math.Abs(nitrogen/cells-1422.07742)<.5) || !(vapour>=0 && liquid>=0)) return false;
        // The original world XML was read through a single-precision float.
        double restore=Math.Min(liquid, Math.Max(0,(double)85.16258f*cells-vapour));
        double released=restore*Mole.LatentHeatOfVaporization(Gas.Methane);
        gas.Set(new MoleQuantity(vapour+restore),Gas.Methane);
        gas.Set(new MoleQuantity(liquid-restore),Gas.LiquidMethane);
        heat=new MoleEnergy(heat.ToDouble()-Math.Min(Math.Max(0,heat.ToDouble()),released));
        gas.Set(new MoleQuantity(nitrogen-2.26086*cells),Gas.Nitrogen);
        gas.Set(new MoleQuantity(2.25935276*cells),Gas.Hydrogen);
        gas.Set(new MoleQuantity(.00150724*cells),Gas.Helium);
        return true;
    }
}
