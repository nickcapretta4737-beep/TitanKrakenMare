using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using System.Text;
using Assets.Scripts;
using Assets.Scripts.Objects.Items;
using HarmonyLib;
using TerrainSystem;
using UI.Motherboard;
using UnityEngine;
using UnityEngine.UI;

namespace KrakenMare;

// Keep the native rocket mission, link checks, reveal mask and tooltips. The
// rendered deep overlay, clicked mask cell and sampled world point use different
// grids, so snap each of them in its own coordinate system.
internal sealed class SurveyMap : IDisposable
{
    private readonly Harmony hooks = new(Titan.Id + ".surveyMap");
    private static readonly Region Space = new() { Name = new LocalizedStringReference("Open orbit") };
    private static readonly Region[] Sites = new Region[AsteroidLayout.Fields.Length];

    internal SurveyMap()
    {
        if (Application.isBatchMode || GameManager.IsBatchMode) return;
        Hook(typeof(MapMotherboardPanel), nameof(MapMotherboardPanel.Initialise), after: nameof(AlignOverlay));
        Hook(typeof(MapMotherboardPanelMouseHandler), nameof(MapMotherboardPanelMouseHandler.OnPointerClick),
            replace: nameof(ClickCell));
        Hook(typeof(MapMotherboardPanelMouseHandler), "AppendMinableInfo", before: nameof(ShowDeposit));
        Hook(typeof(Gps), nameof(Gps.Redraw), replace: nameof(NavigationCalls));
        Hook(typeof(Tracker), nameof(Tracker.Redraw), replace: nameof(NavigationCalls));
    }

    private void Hook(Type owner, string name, string before = null, string after = null, string replace = null)
    {
        try
        {
            HarmonyMethod Method(string hook) => hook == null ? null :
                new HarmonyMethod(typeof(SurveyMap), hook) { priority = Priority.Last };
            var original = AccessTools.DeclaredMethod(owner, name) ?? throw new MissingMethodException(owner.FullName, name);
            hooks.Patch(original, prefix: Method(before), postfix: Method(after), transpiler: Method(replace));
        }
        catch (Exception ex) { Debug.LogWarning($"Kraken Mare survey display unavailable in {owner.Name}.{name}. {ex.Message}"); }
    }

    private static void AlignOverlay(RawImage ____deepMinablesImage)
    {
        if (!Titan.IsWorld(WorldManager.CurrentWorldId) || !____deepMinablesImage ||
            ____deepMinablesImage.texture is not Texture2D map || map.width < 1 || map.height < 1) return;
        var set = WorldSetting.Current?.Data?.DeepMinablesRegionData?.RegionSet;
        if (set?.TextureReference?.Texture != map) return;
        // RegionManager rounds UV * width to the nearest integer. RawImage
        // normally samples cell i at (i + 0.5) / width.
        map.filterMode = FilterMode.Point;
        map.wrapMode = TextureWrapMode.Clamp;
        ____deepMinablesImage.uvRect = new Rect(.5f / map.width, .5f / map.height, 1f, 1f);
    }

    private static IEnumerable<CodeInstruction> ClickCell(IEnumerable<CodeInstruction> instructions)
    {
        var code = new List<CodeInstruction>(instructions);
        var round = AccessTools.DeclaredMethod(typeof(Mathf), nameof(Mathf.RoundToInt), new[] { typeof(float) });
        var cells = new List<int>(2);
        for (int i = 2; i < code.Count; ++i)
            if (code[i].Calls(round) && code[i - 1].opcode == OpCodes.Mul &&
                code[i - 2].opcode == OpCodes.Ldc_R4 && code[i - 2].operand is float size &&
                size == MapMotherboardPanel.MASK_TEX_SIZE)
                cells.Add(i);
        // Do not change the world coordinates, which round to whole metres.
        if (cells.Count == 2)
            foreach (int i in cells)
                code[i].operand = AccessTools.DeclaredMethod(typeof(SurveyMap), nameof(MaskCell));
        else Debug.LogWarning("Kraken Mare kept the game's map click handling. The mask lookup changed.");
        return code;
    }

    private static int MaskCell(float value) => Titan.IsWorld(WorldManager.CurrentWorldId)
        ? Mathf.Clamp(Mathf.FloorToInt(value), 0, MapMotherboardPanel.MASK_TEX_SIZE - 1)
        : Mathf.RoundToInt(value);

    private static bool ShowDeposit(bool __0, int __1, int __2, StringBuilder __3)
    {
        // Let the game render its own unknown-resources message. Never sample
        // a hidden cell, and never substitute an orbital deposit for a surface scan.
        if (!__0 || !Titan.IsWorld(WorldManager.CurrentWorldId)) return true;
        var profile = TitanBasins.At(new Vector3(__1, 0, __2));
        if (profile == null) __3.Append("Unknown resources");
        else profile.ReagentAction.ToolTip(__3, 0);
        return false;
    }

    private static IEnumerable<CodeInstruction> NavigationCalls(IEnumerable<CodeInstruction> instructions)
    {
        var lookup = AccessTools.DeclaredMethod(typeof(RegionManager), nameof(RegionManager.TryGetRegionAtWorldPosition));
        var redirect = AccessTools.DeclaredMethod(typeof(SurveyMap), nameof(NavigationRegion));
        foreach (var instruction in instructions)
        {
            if (instruction.Calls(lookup)) instruction.operand = redirect;
            yield return instruction;
        }
    }

    private static bool NavigationRegion(RegionSet set, Vector3 point, out Region region)
    {
        if (!Titan.IsWorld(WorldManager.CurrentWorldId))
            return RegionManager.TryGetRegionAtWorldPosition(set, point, out region);
        Vector3 reported = Vector3Int.RoundToInt(point);
        if (reported.y < 1500)
            return RegionManager.TryGetRegionAtWorldPosition(set, reported, out region);

        // A navigation fix identifies the nearby rock. A bore survey separately
        // checks that the rock beneath the drill is thick enough to mine.
        region = Space;
        float best = 10f * 10f;
        for (int i = 0; i < AsteroidLayout.Fields.Length; i++)
        {
            float distance = AsteroidLayout.Fields[i].SqrDistance(reported);
            if (distance > best) continue;
            best = distance;
            region = Sites[i] ??= new Region { Name = new LocalizedStringReference(AsteroidLayout.DeepSites[i].Name) };
        }
        return true;
    }

    public void Dispose() => hooks.UnpatchSelf();
}
