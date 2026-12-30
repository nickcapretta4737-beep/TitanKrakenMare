using System;
using System.Collections.Generic;

namespace KrakenMare;

// X and Z denote the centre of an odd-numbered grid cell. Deck is the
// walkable height, not the frame pivot. All three entrances face south.
internal static class SitesPlan
{
    internal const string Locker = "StructureLockerSmall";
    // Ground is the lower edge of the terrain survey. On the sloping shelf
    // the deep world's ground did not rise by the full 20 m of the shoreline.
    internal static readonly (string Name, int X, int Deck, int Z, int Ground, int DeepGround)[] Locations =
    {
        ("Beacon Point",     73, 30,  35, 28, 48),
        ("Blackwater HQ",     7, 26,  71, 12, 16),
        ("Gale Watch",    -1129, 50, 841, 48, 68)
    };

    internal readonly struct Part
    {
        internal readonly string Id, Color, Label;
        internal readonly float X, Y, Z;
        internal readonly int Yaw, Pitch, Stage, Roll;
        internal readonly bool Unfinished, Broken;

        internal Part(string id, float x, float y, float z, string color, int yaw = 0,
            string label = null, int pitch = 0, bool unfinished = false, int stage = -1, int roll = 0,
            bool broken = false)
        {
            Id = id; X = x; Y = y; Z = z; Color = color;
            Yaw = yaw; Pitch = pitch; Label = label; Unfinished = unfinished; Stage = stage; Roll = roll;
            Broken = broken;
        }
    }

    internal static (string Id, int Quantity)[] Cargo(int site) => site switch
    {
        // Blackwater alone has emergency access and repair stock.
        0 or 2 => Array.Empty<(string Id,int Quantity)>(),
        1 => new[] { ("ItemCrowbar", 1), ("ItemActiveVent", 1), ("ItemDataDisk", 1),
            ("ItemKitPipe", 2), ("ItemCableCoilHeavy", 6), ("ItemLiquidDrain", 1),
            ("ItemKitInsulatedLiquidPipe", 12), ("ItemSteelSheets", 2) },
        _ => throw new ArgumentOutOfRangeException(nameof(site))
    };

    // North is up. Each digit counts shattered 2 m frames from the ground
    // up. Stay within the surveyed 14 m clearance square in both worlds.
    // Beacon Point has a striped mast stump and a torn-open survey court.
    // Gale Watch has two separated ribs of the old communications hall.
    private static readonly string[] Beacon = {
        ".3211..",
        "145111.",
        "121..12",
        "11...13",
        ".1..112",
        ".21111.",
        "..11..."
    };
    private static readonly string[] Gale = {
        "431..24",
        "2111123",
        "2111112",
        "11..111",
        "321..11",
        "13..121",
        ".1..21."
    };

    internal static bool IsOutpostWreck(string id,float x,float y,float z,int rise)
    {
        if(id!="StructureFrame")return false;
        return At(0,Beacon) || At(2,Gale);

        bool At(int index,string[] map)
        {
            var site=Locations[index];
            float dx=x-site.X, dz=z-site.Z, level=y-site.Deck-rise+1;
            if(Math.Abs(dx)>6 || Math.Abs(dz)>6 || dx%2!=0 || dz%2!=0 || level<0 || level%2!=0)return false;
            return level/2 < map[3-(int)dz/2][3+(int)dx/2]-'0';
        }
    }

    internal static List<Part> Layout(int site, int rise = 0)
    {
        var plan = new List<Part>(64);
        if(site==1)
        {
            SitesHeadquarters.Plan(plan,rise);
            return plan;
        }
        var map=site switch { 0=>Beacon, 2=>Gale, _=>throw new ArgumentOutOfRangeException(nameof(site)) };
        for(int row=0;row<map.Length;row++)
        for(int col=0;col<map[row].Length;col++)
        {
            int height=map[row][col]-'0';
            for(int level=0;level<height;level++)
            {
                bool beacon=site==0;
                int twist=row*11+col*7+level*5+site;
                string paint=level==0 ? (col==2 || col==4 ? "Yellow":"Gray") :
                    level%2==0 ? "White" : beacon ? "Orange":"Blue";
                // Only steel with native negative wreck states. Even the
                // remaining plates need scrapping before this bay can be used.
                bool plated=level==0 ? twist%4!=0 : level<height-1 && twist%3==0;
                plan.Add(new Part("StructureFrame",2*col-6,2*level-1,6-2*row,paint,
                    yaw:90*(twist%4),stage:plated?1:0,broken:true));
            }
        }
        return plan;
    }
}
