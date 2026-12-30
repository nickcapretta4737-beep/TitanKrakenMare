using System;
using Assets.Scripts.Objects;
using Objects.Structures;

namespace KrakenMare;

internal static class LightningFrameProtection
{
    private static bool IsStockSteel(string name) =>
        name is "StructureFrame" or "StructureFrameCorner" or "StructureFrameSide" or "StructureFrameCornerCut";

    // AAF 1.5.5 encodes the same two-digit shape in all material and lighting kits.
    internal static int AirtightShape(string name)
    {
        if (name == null || !name.StartsWith("StructureAAF", StringComparison.Ordinal)) return 0;
        int tens = name[name.Length - 2] - '0', units = name[name.Length - 1] - '0';
        return (uint)tens <= 9 && (uint)units <= 9 ? tens * 10 + units : 0;
    }

    private static int SteelShape(string name) =>
        name != null && (name.Length == "StructureAAFSteel00".Length && name.StartsWith("StructureAAFSteel", StringComparison.Ordinal) ||
                         name.Length == "StructureAAFLit00".Length && name.StartsWith("StructureAAFLit", StringComparison.Ordinal) ||
                         name.Length == "StructureAAFUnlit00".Length && name.StartsWith("StructureAAFUnlit", StringComparison.Ordinal))
            ? AirtightShape(name) : 0;

    internal static bool BlocksSteelIgnition(Structure structure) =>
        structure is Frame && (IsStockSteel(structure.PrefabName) || IsStructuralBody(SteelShape(structure.PrefabName)));

    private static bool IsStructuralBody(int shape) => shape is
        25 or 26 or 62 or 63 or 64 or                         // frames and supports
        23 or 33 or 46 or 51 or 52 or 59 or                   // stairs and landings
        >= 1 and <= 7 or 9 or 10 or 11 or 28 or 30 or 32 or  // straight and curved ramps
        53 or 60 or 69 or 70;                                // lower wedge, junction and corners
}
