using System;
using System.Collections.Generic;
using System.Reflection.Emit;
using Assets.Scripts;
using Assets.Scripts.Objects.Electrical;
using HarmonyLib;
using UnityEngine;

namespace KrakenMare;

// The stock AC stops when either side reaches 100 K, including a healthy
// outdoor vent or radiator on Titan. Replace both temperature lookups as a
// pair, without changing the gases, shared prefab curves or other worlds.
[HarmonyPatch(typeof(AirConditioner),nameof(AirConditioner.OnAtmosphericTick))]
internal static class TitanAirConditioner
{
    [HarmonyTranspiler]
    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        var code=new List<CodeInstruction>(instructions);
        var curve=AccessTools.Field(typeof(AirConditioner),nameof(AirConditioner.InputAndWasteEfficiency));
        var evaluate=AccessTools.Method(typeof(AnimationCurve),nameof(AnimationCurve.Evaluate),new[]{typeof(float)});
        var min=AccessTools.Method(typeof(Math),nameof(Math.Min),new[]{typeof(float),typeof(float)});
        // Identify the exact min(input curve, waste curve) expression.
        // Keep the distinct differential curve, pressure and energy transfer.
        var reads=code.FindAll(op=>op.opcode==OpCodes.Ldfld && Equals(op.operand,curve));
        int hit=reads.Count==2 ? code.IndexOf(reads[1]) : -1;
        if(hit>=2 && evaluate!=null && min!=null && code[hit-1].opcode==OpCodes.Ldarg_0 &&
           code[hit-2].Calls(evaluate) && code.FindIndex(code.IndexOf(reads[0]),op=>op.Calls(evaluate))==hit-2){
            int end=code.FindIndex(hit+1,op=>op.Calls(evaluate));
            if(end>hit && end+1<code.Count && code[end+1].Calls(min)){
                var replacement=AccessTools.DeclaredMethod(typeof(TitanAirConditioner),nameof(Efficiency));
                code[hit-2].opcode=code[end].opcode=OpCodes.Call;
                code[hit-2].operand=code[end].operand=replacement;
                return code;
            }
        }
        Debug.LogWarning("Titan could not locate the AC operating curves. Stock temperature limits remain active.");
        return code;
    }

    private static float Efficiency(AnimationCurve curve,float kelvin)
    {
        if(!Titan.IsWorld(WorldManager.CurrentWorldId))return curve.Evaluate(kelvin);
        // Zero at -250 / +250 C. Taper over the last 50 degrees at either
        // end, with full operating efficiency from -200 to +200 C.
        const float cold=23.15f, hot=523.15f;
        if(!(kelvin>cold && kelvin<hot))return 0f;
        float margin=Math.Min(kelvin-cold,hot-kelvin);
        if(margin>=50f)return 1f;
        float t=margin/50f;
        return t*t*(3f-2f*t);
    }
}
