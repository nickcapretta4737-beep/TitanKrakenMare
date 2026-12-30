using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using Assets.Scripts;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Items;
using HarmonyLib;
using Objects.Rockets.Mining;
using TerrainSystem;
using UnityEngine;

namespace KrakenMare;

internal static partial class AsteroidIce
{
    private sealed class Deposit
    {
        internal readonly string PrefabName;
        internal readonly string Label;
        private readonly DepositMaterialGasData mix;

        internal Deposit(string prefabName, string label, DepositMaterialGasData composition)
        {
            PrefabName = prefabName;
            Label = label;
            mix = composition;
        }

        internal Ice Configure(Ice ice)
        {
            if (ice == null || mix == null)
                return ice;

            // Match MineableDeposit.SetPrefabValues. Each Space Ice stack must own
            // its contents so splitting or blending one stack cannot change another.
            mix.Cache();
            ice.SpawnContents.Clear();
            mix.Populate(ice.SpawnContents);
            ice.temperature = ice.meltTemperature = mix.Temperature.ToFloat();
            return ice;
        }
    }

    internal static string[] DeepIds(int siteIndex) => Deep[siteIndex];
    internal static string Label(string veinId) => Deposits[veinId].Label;
    internal static bool TryLabel(string veinId, out string label)
    {
        label = veinId != null && Deposits.TryGetValue(veinId, out var deposit) ? deposit.Label : null;
        return !string.IsNullOrEmpty(label);
    }

    internal static Ice CreateAt(string veinId, Transform location)
    {
        if (!Titan.IsWorld(WorldManager.CurrentWorldId) || !GameManager.RunSimulation ||
            !Deposits.TryGetValue(veinId, out var deposit))
            return null;
        Ice prefab = Prefab.Find<Ice>(deposit.PrefabName);
        return prefab ? deposit.Configure(Thing.Create<Ice>(prefab, location)) : null;
    }

    internal static void Register(Harmony patches)
    {
        var mine = AccessTools.DeclaredMethod(typeof(Vein), nameof(Vein.TryMineServer),
            new[] { typeof(Vector3Int), typeof(Ore).MakeByRefType(), typeof(Vector3) })
            ?? throw new MissingMethodException("Stationeers' vein mining method could not be found.");
        patches.Patch(mine, transpiler: new HarmonyMethod(typeof(AsteroidIce), nameof(RouteDrops)) { priority = Priority.Last });
    }

    private static Func<int,Vector3,Quaternion,long,Vein,Ore> priorDrop;

    // Leave depletion, difficulty, quantity, position, networking and save handling to the game.
    private static IEnumerable<CodeInstruction> RouteDrops(IEnumerable<CodeInstruction> instructions)
    {
        var result = new List<CodeInstruction>(instructions);
        var replacement = AccessTools.DeclaredMethod(typeof(AsteroidIce), nameof(CreateDrop));
        priorDrop = null;
        int count = 0;
        for (int i = 0; i < result.Count; i++)
        {
            var call = result[i];
            // An earlier world mod may already have routed drops. Keep its handler
            // for all other IDs, with no compile-time dependency on that mod.
            if (call.opcode == OpCodes.Call && call.operand is MethodInfo prior &&
                prior.Name == nameof(CreateDrop) && prior.ReturnType == typeof(Ore) &&
                prior.GetParameters() is [{ParameterType: var first},_,_,_,{ParameterType: var last}] &&
                first == typeof(int) && last == typeof(Vein)) {
                priorDrop = (Func<int,Vector3,Quaternion,long,Vein,Ore>)prior.CreateDelegate(typeof(Func<int,Vector3,Quaternion,long,Vein,Ore>));
                call.operand = replacement;
                count++;
                continue;
            }
            if (call.opcode != OpCodes.Call || call.operand is not MethodInfo method ||
                method.DeclaringType != typeof(Thing) || method.Name != nameof(Thing.Create) ||
                method.ReturnType != typeof(Ore) || method.GetParameters() is not
                    [{ ParameterType: var hash }, { ParameterType: var point }, { ParameterType: var rotation }, { ParameterType: var id }] ||
                hash != typeof(int) || point != typeof(Vector3) || rotation != typeof(Quaternion) || id != typeof(long))
                continue;
            var vein = new CodeInstruction(OpCodes.Ldarg_0);
            vein.labels.AddRange(call.labels);
            call.labels.Clear();
            call.operand = replacement;
            result.Insert(i++, vein);
            count++;
        }
        if (count != 1)
            throw new InvalidOperationException("Stationeers changed how a mined vein creates its drop.");
        return result;
    }

    private static Ore CreateDrop(int hash, Vector3 point, Quaternion rotation, long id, Vein vein)
    {
        if (vein.VeinWorldPosition.y >= 1500 && Titan.IsWorld(WorldManager.CurrentWorldId) &&
            Deposits.TryGetValue(vein.Data.Id, out var deposit))
        {
            Ice prefab = Prefab.Find<Ice>(deposit.PrefabName);
            if (prefab)
                return deposit.Configure(Thing.Create<Ice>(prefab, point, rotation, id));
        }
        return priorDrop != null ? priorDrop(hash,point,rotation,id,vein) : Thing.Create<Ore>(hash, point, rotation, id);
    }
}
