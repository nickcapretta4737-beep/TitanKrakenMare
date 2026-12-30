using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Assets.Scripts;
using Assets.Scripts.Objects;
using Assets.Scripts.UI;
using HarmonyLib;
using TMPro;
using UI.LoadGame;
using UnityEngine;
using UnityEngine.UI;

namespace KrakenMare;

[HarmonyPatch]
internal static class TitanStartingSites
{
    private const string LandingId = "KrakenMareLanding";

    // Both the menu and dedicated commands reach this point after choosing
    // the preset. First-time characters and shared cargo read the same site.
    // Loading a save and spawning at a registered respawn point bypass it.
    [HarmonyPrefix, HarmonyPatch(typeof(World), nameof(World.StartNewWorld))]
    private static void ChooseStoryLanding()
    {
        var world = WorldSetting.Current;
        if (!Titan.IsWorld(world?.Id) || !TitanModes.IsStoryStart(world.StartConditionData?.Id)) return;
        if (DataCollection.TryGet<StartLocationData>(LandingId, out var landing) && landing != null)
            world.StartLocationData = landing;
    }

    // Stationeers asks for a location before showing the mode picker. Keep
    // the original row objects for Free and filter only this menu instance.
    private sealed class Sites
    {
        internal readonly List<StartLocationItem> Original;
        internal readonly List<StartLocationItem> Choices = new();
        internal StartLocationItem FreeSelection;
        internal Sites(WorldPresetItem preset) => Original = new(preset.StartLocationItems);
    }

    private static readonly ConditionalWeakTable<WorldPresetItem, Sites> Menus = new();

    [HarmonyPostfix, HarmonyPatch(typeof(NewWorldStartCondition), nameof(NewWorldStartCondition.SetStartCondition))]
    private static void ShowSites(NewWorldStartCondition __instance, int __0, List<GameObject> ____createdTitles)
    {
        var menu = NewWorldMenu.Instance;
        var preset = NewWorldMenu.SelectedWorld;
        if (!preset || !Titan.IsWorld(preset.WorldSetting?.Id) || !menu || menu.InGameTravel ||
            !menu.StartConditionMenu || menu.StartConditionMenu.StartConditionDescription != __instance ||
            !DataCollection.TryGet<StartConditionData>(__0, out var condition) || condition == null) return;

        bool story = TitanModes.IsStoryStart(condition.Id);
        bool free = TitanModes.IsFreeStart(condition.Id);
        if (!story && !free && !Menus.TryGetValue(preset, out _)) return;
        var sites = Menus.GetValue(preset, static item => new Sites(item));
        var landing = sites.Original.Find(static row => row && row.Data?.Id == LandingId);
        if (!landing) return;

        // The native layout counts rows even when their objects are hidden.
        var rows = preset.StartLocationItems;
        sites.Choices.Clear();
        rows.Clear();
        foreach (var row in sites.Original)
        {
            if (!row) continue;
            bool show = !story || row == landing;
            row.gameObject.SetActive(show);
            if (show) rows.Add(row);
        }
        var selected = free && sites.FreeSelection ? sites.FreeSelection : NewWorldMenu.SelectedStartLocation;
        if (!rows.Contains(selected)) selected = landing;
        menu.StartLocationClicked(selected);
        if (!story && !free) return;

        // Story has one fixed location. Use the same full-width heading as
        // the equipment list instead of presenting a button with no choice.
        var parent = __instance.ContentParent;
        int index = ____createdTitles.Count == 0 ? parent.childCount :
            ____createdTitles[0].transform.GetSiblingIndex();
        var title = Object.Instantiate(__instance.SubTitlePrefab, parent);
        string siteName = landing.Data.Name;
        if (string.IsNullOrWhiteSpace(siteName)) siteName = "Kraken Landing";
        title.text = story ? "Landing site    •    " + siteName : "Landing site";
        SingleLine(title);
        title.transform.SetSiblingIndex(index++);
        ____createdTitles.Add(title.gameObject);
        if (story) return;

        // StartLocationItem.CalculateSize sets only the height. The planet
        // page supplies its width, which is lost when copying a collapsed
        // row into the starting-equipment panel. Give each copy its own
        // full-width slot and let ClearElements remove the whole slot.
        foreach (var row in rows)
        {
            var slot = new GameObject("Titan landing site", typeof(RectTransform), typeof(TitanLandingRow))
                { layer = parent.gameObject.layer };
            var box = (RectTransform)slot.transform;
            box.SetParent(parent, false);
            box.SetSiblingIndex(index++);
            ____createdTitles.Add(slot);
            var choice = Object.Instantiate(row, box);
            choice.Initialise(preset, row.Data);
            var layout = slot.GetComponent<TitanLandingRow>();
            layout.minHeight = layout.preferredHeight = choice.CalculateSize();
            layout.preferredWidth = 280f;
            layout.flexibleWidth = 1f;
            box.sizeDelta = new Vector2(layout.preferredWidth, layout.preferredHeight);
            var rect = choice.RectTransform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            var label = choice.GetComponentInChildren<TMP_Text>(true);
            if (label)
            {
                SingleLine(label);
                var text = label.rectTransform;
                text.anchorMin = Vector2.zero;
                text.anchorMax = Vector2.one;
                text.offsetMin = new Vector2(14f, 2f);
                text.offsetMax = new Vector2(-14f, -2f);
            }
            choice.Select(row == selected);
            sites.Choices.Add(choice);
        }
    }

    private static void SingleLine(TMP_Text label)
    {
        label.enableWordWrapping = false;
        label.overflowMode = TextOverflowModes.Ellipsis;
        if (!label.enableAutoSizing) label.fontSizeMax = label.fontSize;
        label.fontSizeMin = Mathf.Min(14f, label.fontSizeMax);
        label.enableAutoSizing = true;
    }

    // MainMenu.StartGame must retain the permanent planet-page selection,
    // since rebuilding the starting equipment panel destroys its copies.
    [HarmonyPrefix, HarmonyPatch(typeof(NewWorldMenu), nameof(NewWorldMenu.StartLocationClicked))]
    private static bool SelectSite(ref StartLocationItem __0)
    {
        if (!__0 || !__0.WorldPresetItem || !Menus.TryGetValue(__0.WorldPresetItem, out var sites)) return true;
        var rows = __0.WorldPresetItem.StartLocationItems;
        int index = sites.Choices.IndexOf(__0);
        if (index >= 0 && index < rows.Count) __0 = rows[index];
        // Destroy runs at the end of the frame. Ignore a click left over
        // from the previous panel, and remember Free picks across Story.
        if (!rows.Contains(__0)) return false;
        if (rows.Count > 1) sites.FreeSelection = __0;
        foreach (var choice in sites.Choices)
            if (choice) choice.Select(choice.Data == __0.Data);
        return true;
    }
}

// Unity calls this after the parent's horizontal layout, including when
// the panel opens or its canvas is resized. Some game layouts leave child
// width to the prefab. Respect layouts that already drive it themselves.
internal sealed class TitanLandingRow : LayoutElement, ILayoutSelfController
{
    public void SetLayoutHorizontal()
    {
        if (transform.parent is not RectTransform panel) return;
        var list = panel.GetComponent<VerticalLayoutGroup>();
        if (list && list.childControlWidth) return;
        float width = panel.rect.width - (list ? list.padding.horizontal : 0);
        var rect = (RectTransform)transform;
        if (width > 0 && !Mathf.Approximately(width, rect.rect.width))
            rect.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, width);
    }

    public void SetLayoutVertical() { }
}
