using System.Collections.Generic;
using Assets.Scripts;
using HarmonyLib;
using Trading;

namespace KrakenMare;

[HarmonyPatch]
internal static class TitanModes
{
    // Only the bundled Story presets own a fixed landing. Older saves and
    // injected start conditions still use the existing objective policy.
    internal static bool IsStoryStart(string id) => id is
        "KrakenMareStandard" or "KrakenMareBrutal" or
        "KrakenMareStandardCommunity" or "KrakenMareBrutalCommunity";

    internal static bool IsFreeStart(string id) => id is
        "KrakenMareStandardFree" or "KrakenMareBrutalFree" or
        "KrakenMareStandardCommunityFree" or "KrakenMareBrutalCommunityFree";

    internal static bool Story
    {
        get
        {
            if (!Titan.IsWorld(WorldManager.CurrentWorldId)) return false;
            // Stationeers sends every objective on join, including completed
            // and dismissed ones. It does not send the host's start condition.
            if (!GameManager.RunSimulation)
                return WorldObjectiveState.CurrentWorldObjectives.Exists(
                    static state => state?.WorldObjective?.Id == BlackwaterMission.Home);

            // Preserve the original four start IDs and older Titan saves.
            return !IsFreeStart(WorldSetting.Current?.StartConditionData?.Id);
        }
    }

    // HelperHintsManager.SetupWorldObjectives resolves each collection here.
    // Filter this one read without editing either map's shared definitions.
    [HarmonyPrefix, HarmonyPatch(typeof(WorldObjectiveCollection), nameof(WorldObjectiveCollection.GetObjectives))]
    private static bool FilterRecovery(WorldObjectiveCollection __instance, ref List<WorldObjective> __result)
    {
        if (__instance.Id != "KrakenMareRecovery" || !GameManager.RunSimulation ||
            !Titan.IsWorld(WorldManager.CurrentWorldId) || Story) return true;
        __result = new List<WorldObjective>(0);
        return false;
    }
}
