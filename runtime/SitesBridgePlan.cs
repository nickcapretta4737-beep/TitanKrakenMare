using System.Collections.Generic;
using static KrakenMare.SitesPlan;

namespace KrakenMare;

// A grating causeway from the south shore to the west side of the sea gate.
// The survey uses absolute Z (northing) and elevations above bedrock. Output
// uses HQ offsets like the rest of the site. The two decks are at Y 26 / 46.
internal static class SitesBridgePlan
{
    private const int Axis = -2;  // X 5. Leave the sea gate ladder at X 7.
    private const string Steel = "StructureFrame";

    // This short reach stays on the upper shelf in both terrain variants.
    // The shore plates sit directly on the flat landing bench at the south.
    private static int Foot(int northing, int rise) => northing switch
    {
        35 => 22 + rise,
        43 or 55 => 18 + rise,
        _ => -1
    };

    // The swept-away span has no rail or supporting steel across the void.
    // Wrecks at each lip must be dismantled before rebuilding the lost bays.
    private static bool Gap(int northing) => northing is > 46 and < 52;
    private static bool Torn(float northing) => northing is 45 or 53;

    internal static bool IsWreck(float localX, float northing, bool legacy) =>
        localX == Axis && (legacy ? northing is 101 or 113 or 179 or 189 : Torn(northing));

    internal static List<Part> Layout(int rise)
    {
        var parts = new List<Part>(96);
        int deck = Locations[1].Deck + rise;
        // Keep each bay together, starting with its spine or pile foot.
        // Only the short end rails of a side landing are off its centre line.
        // Centre the first bay at Z 21 so its south edge is at Z 20,
        // six metres past the last capsule row. The HQ apron begins at 58.
        for (int north = Locations[1].Z - 14; north >= 21; north -= 2)
        {
            if (Gap(north)) continue;
            int z = north - Locations[1].Z;
            int foot = Foot(north, rise);
            bool pier = foot >= 0;
            bool warning = north is 43 or 55;
            if (Torn(north))
            {
                bool plated = north == 53;
                parts.Add(new Part(Steel, Axis, -1, z, plated ? "Gray" : "Black",
                    plated ? 90 : 180, stage:plated ? 1 : 0, broken:true));
                continue;
            }

            // Solid plates where terrain would show through the grating.
            // Open trusswork begins as the beach slopes into the water.
            if (pier)
                for (int y = foot + 1 - deck; y <= -3; y += 2)
                    parts.Add(new Part(Steel, Axis, y, z,
                        y == -5 ? "Yellow" : y == -3 ? "Orange" : "Gray", stage:y == -3 ? 1 : 0));
            if (pier || north <= 29)
                parts.Add(new Part(Steel, Axis, -1, z,
                    warning ? "Red" : north is 21 or 29 or 35 ? "Yellow" : "Black", stage:2));
            else
            {
                parts.Add(new Part(Steel, Axis, -1, z, "Gray", stage:0));
                bool stripe = north is 31 or 41 or 57;
                parts.Add(new Part("StructureCompositeFloorGrating", Axis, 0, z,
                    stripe ? "Yellow" : "Gray", pitch:-90));
            }

            // Recovery ladders face away from the side bays at each lip.
            int landing = north switch
            {
                25 or 55 => -1,
                43 => 1,
                _ => 0
            };
            int ladder = warning ? -landing : 0;
            for (int side = -1; side <= 1; side += 2)
            {
                if (side == landing) continue;
                int yaw = side < 0 ? 90 : 270;
                if (side == ladder)
                {
                    // The rungs project out from the exposed face of the pile.
                    // One less section on the shallow shoreward pile.
                    for (int y = north == 43 ? -5 : -7; y <= -1; y += 2)
                        parts.Add(new Part("StructureLadder", Axis + side, y, z, "Yellow", side < 0 ? 270 : 90));
                    continue;
                }
                parts.Add(new Part("StructureRailing", Axis + side, 1, z,
                    warning ? "Red" : pier ? "Orange" : "Yellow", yaw));
            }
            if (landing == 0) continue;

            int bay = Axis + 2 * landing, wall = bay + landing;
            int inward = landing < 0 ? 90 : 270;
            string color = warning ? "Red" : "Blue";
            string board = warning ? "SPAN 01 / CLOSED" : "BLACKWATER HQ / PIER 01";
            parts.Add(new Part(Steel, bay, -1, z, "Gray", stage:2));
            parts.Add(new Part("StructureWallIron", wall, 1, z, color, inward));
            parts.Add(new Part("StructureSign2x1", wall, 1.5f, z, "Black", inward, board));
            parts.Add(new Part("StructureWallLight", wall, .5f, z,
                warning ? "Red" : "Orange", inward, "BW / Emergency lighting"));
            parts.Add(new Part("StructureRailing", bay, 1, z - 1, "Yellow", 0));
            parts.Add(new Part("StructureRailing", bay, 1, z + 1, "Yellow", 180));
        }
        return parts;
    }
}
