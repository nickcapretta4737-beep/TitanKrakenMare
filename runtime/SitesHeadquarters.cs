using System;
using System.Collections.Generic;
using static KrakenMare.SitesPlan;

namespace KrakenMare;

// Survey looking north. Each printed bay is 2 m. The blast ran through the
// cross passage and peeled the roof off the east wing. # still has a floor.
// * and x use the two native steel wrecks, plated and skeletal respectively.
internal static class SitesHeadquarters
{
    internal static readonly (int X, int Deck, int Z) Legacy = (-95, 24, 269);
    // Absolute bottom edges of the six 2 m piles. Each foot reaches below
    // the lowest corner of its footprint in each shipped terrain variant.
    internal static readonly (int X, int Z, int Foot, int DeepFoot)[] Piles = {
        (-8, 0,14,28), (8, 0,16,36),
        (-4, 6,14,26), (4, 6,16,30),
        (-2,-8,16,36), (2,-8,18,36)
    };

    // Only used for signed state recovery on a client joining an existing
    // world. Both the old station and its much longer bridge can still exist.
    internal static bool IsWreckSite(string id, float x, float y, float z, int rise)
    {
        var hq = Locations[1];
        return At(hq.X, hq.Deck, hq.Z, false) || At(Legacy.X, Legacy.Deck, Legacy.Z, true);

        bool At(int east, int deck, int north, bool legacy)
        {
            float dx = x - east, dy = y - deck - rise, dz = z - north;
            if (id == "StructureFrame")
                return dy == -1 && ((Math.Abs(dx) <= 12 && dz >= -12 && dz <= 10) ||
                    SitesBridgePlan.IsWreck(dx, z, legacy));
            if (id == "StructureCompositeWindow")
                return legacy && ((dx == 9 && dy == 1 && dz == 8) || (dx == 8 && dy == 2 && dz == 8));
            if (id == ExteriorActive.Id)
                return !legacy && dx == ExteriorActive.X && dy == ExteriorActive.Y && dz == ExteriorActive.Z;
            foreach (var part in Nursery)
                if (part.Broken && id == part.Id && dx == part.X && dy == part.Y && dz == part.Z) return true;
            return false;
        }
    }

    internal static readonly Part[] EntryLockers = {
        new(Locker,1.5f,0,-9.5f,"Orange",180,"BW / Break seal for emergency entry"),
        new(Locker,2.5f,0,-9.5f,"Yellow",180,"BW / Electrical and pipe repairs")
    };
    internal const string AirlockBoard = "CircuitboardAdvAirlockControl";
    private static readonly Part ExteriorActive =
        new("StructureActiveVent",1,1,-8.5f,"Orange",270,"01 / Exterior",broken:true);

    // Both active faces sample the lock. Their gas sockets point down and
    // their power/data sockets point up. Only the blue line enters the hab.
    // Each straight marked broken is a separate, accessible burst pipe.
    private static readonly Part[] LockPlumbing = {
        new("StructureActiveVent",-1,1,-8.5f,"Blue",90,"02 / Interior"),
        new("StructurePipeCorner",-1,.5f,-8.5f,"Blue",0,pitch:90),
        new("StructurePipeStraight",-1.5f,.5f,-8.5f,"Blue",90,broken:true),
        new("StructurePipeCorner",-2,.5f,-8.5f,"Blue",180),
        new("StructurePipeStraight",-2,.5f,-8,"Blue"),
        new("StructurePipeStraight",-2,.5f,-7.5f,"Blue"),
        new("StructurePipeCorner",-2,.5f,-7,"Blue",270,pitch:90),
        new("StructurePipeStraight",-2,1,-7,"Blue",pitch:90),
        // North face of the hab's south wall, above Sato's bunk.
        new("StructurePassiveVent",-2,1.5f,-7,"Blue",0,"BW / Hab return"),

        ExteriorActive,
        new("StructurePipeCorner",1,.5f,-8.5f,"Orange",180,pitch:90),
        new("StructurePipeStraight",1.5f,.5f,-8.5f,"Orange",90,broken:true),
        new("StructurePipeCorner",2,.5f,-8.5f,"Orange"),
        new("StructurePipeCorner",2,.5f,-9,"Orange",90,pitch:90),
        // Back of the entry locker wall, open to the exterior apron.
        new("StructurePassiveVent",2,1,-9,"Orange",0,"BW / Outside air")
    };
    internal static readonly Part[] SeedLockers = {
        new(Locker,7.5f,0,8.5f,"Green",180,"BW / Seed reserve A"),
        new(Locker,8.5f,0,8.5f,"Green",180,"BW / Seed reserve B")
    };
    // Each wall locker has four slots. Wheet is the native wheat prefab.
    // Keep all three staple foods together, independently of the dead trays.
    internal static readonly string[][] SeedPackets = {
        new[] { "SeedBag_Potato", "SeedBag_Soybean", "SeedBag_Wheet" },
        new[] { "SeedBag_Corn", "SeedBag_Tomato" }
    };
    // Two contiguous east-west rows under the lamp. The insulated turns
    // join both ends and the eastern tee takes water from a liquid canister.
    internal const int TrayYaw = 90;
    internal static readonly (string Id, float X, float Z)[] NurseryCrops = {
        ("SeedBag_Potato",     6, 5.5f), ("SeedBag_Soybean",   6.5f, 5.5f), ("SeedBag_Wheet",7, 5.5f),
        ("SeedBag_Tomato",     6, 6),    ("SeedBag_Corn",      6.5f, 6),    ("SeedBag_Wheet",7, 6)
    };
    internal static readonly Part[] Irrigation = {
        new("StructureInsulatedPipeLiquidCorner",5.5f,0,5.5f,"Blue",180),
        new("StructureInsulatedPipeLiquidCorner",5.5f,0,6,"Blue",270),
        new("StructureInsulatedPipeLiquidCorner",7.5f,0,5.5f,"Blue",90),
        new("StructureInsulatedPipeLiquidTJunction",7.5f,0,6,"Blue",270),
        new("StructureLiquidTankStorage",8,0,6,"Blue",270,"BW / Irrigation water")
    };
    // The nursery was an indoor grow room lit entirely by the station.
    // The west opening at (5,6) is its only entrance, from the bridge.
    // Place this only after SitesGarden checks the four original deck bays.
    internal static readonly Part[] Nursery = {
        // Carry the damaged bridge roofline to the open passage.
        new("StructureWallIron",4,1,5,"Blue",180,stage:0),
        new("StructureWallIron",4,1,7,"Blue",0,stage:0),
        new("StructureWallIron",4,2,6,"Blue",pitch:90,stage:0),
        new("StructureWallIron",5,1,8,"White",270),
        new("StructureWallIron",6,1,5,"Green",180),
        new("StructureWallIron",8,1,5,"Green",180),
        new("StructureWallIron",6,1,9,"White"),
        new("StructureWallIron",8,1,9,"Green"),
        new("StructureWallIron",9,1,6,"White",90),
        new("StructureWallIron",9,1,8,"Green",90),
        new("StructureWallIron",8,2,8,"Green",pitch:-90),
        new("StructureWallIron",6,2,6,"White",pitch:-90),
        new("StructureWallIron",6,2,8,"White",pitch:-90),
        new("StructureWallIron",8,2,6,"Green",pitch:-90),
        // The lamp's native wreck projects along +Z from the south wall.
        new("StructureGrowLight",6.5f,1.5f,5,"White",0,"BW / Propagation",broken:true),
        new("StructureActiveVent",9,1.5f,6.5f,"Green",270,"BW / Nursery air return"),
        new("StructureGasSensor",9,1,5.5f,"White",270,"BW / Nursery atmosphere")
    };
    internal static readonly string[] Bays = {
        // A solid bridge floor at (4,6) leads into the nursery. The bay
        // southwest of the crossing took the damage instead.
        "..x####..",
        ".x*##x*x.",
        "x##*##**.",
        "*##*###*x",
        "x*#*##*xx",
        "..*##*#x.",
        "..x##*...",
        "....#...."
    };
    internal static void Plan(List<Part> parts, int rise)
    {
        const string frame="StructureFrame", wall="StructureWallIron",
            glass="StructureReinforcedWallPaddedWindowThin", door="StructureAirlock",
            cable="StructureCableStraightH", corner="StructureCableCornerH",
            three="StructureCableStraightH3", five="StructureCableStraightH5",
            burnt="StructureCableStraightHBurnt";
        void Place(string id,float x,float y,float z,string c="Gray",int yaw=0,string name=null,
            int pitch=0,int stage=-1) => parts.Add(new Part(id,x,y,z,c,yaw,name,pitch,stage:stage));
        void Rail(int x,int z,int yaw) => Place("StructureRailing",x,1,z,"Yellow",yaw);
        void Panel(int x,int z,int yaw,string color="White",bool window=false,bool bare=false) =>
            Place(window ? glass : wall,x,1,z,color,yaw,stage:bare ? 0 : -1);
        void Roof(int x,int z,string color="White",bool bare=false) =>
            Place(wall,x,2,z,color,pitch:90,stage:bare ? 0 : -1);

        // Start with the stage whose wreck we want. Vary the orientation of
        // the torn steel without changing which grid cell has to be cleared.
        void Wreck(int x,int z,bool plated=false) =>
            parts.Add(new Part(frame,x,-1,z,plated?"Gray":"Black",
                yaw:90*(((x/2)*3+z/2)&3),stage:plated?1:0,broken:true));

        // Piles built from the seabed up. Leave the lower spans as lattices.
        int deckY = Locations[1].Deck + rise;
        foreach(var (x,z,foot,deepFoot) in Piles)
            for(int y=(rise == 0 ? foot : deepFoot)+1-deckY;y<=-3;y+=2)
                Place(frame,x,y,z,y==-5?"Yellow":"Gray",stage:y< -5 ? 1:2);

        // Dilate the actual outline by two frame widths, including re-entrant
        // corners. The rim follows the bays rather than a bounding rectangle.
        var cells=new Dictionary<(int,int),char>();
        var deck=new HashSet<(int,int)>();
        for(int row=0;row<Bays.Length;row++)
        for(int col=0;col<Bays[row].Length;col++){
            char state=Bays[row][col];
            if(state=='.')continue;
            int x=2*(col-4),z=2*(3-row);
            cells[(x,z)]=state;
            for(int i=x-4;i<=x+4;i+=2)
            for(int j=z-4;j<=z+4;j+=2)deck.Add((i,j));
        }
        for(int z=-12;z<=10;z+=2)
        for(int x=-12;x<=12;x+=2){
            if(!deck.Contains((x,z))) continue;
            if(cells.TryGetValue((x,z),out char state)){
                if(state is 'x' or '*'){Wreck(x,z,state=='*');continue;}
                Place(frame,x,-1,z,z< -2?"White":(z>=4?"Blue":"Gray"),stage:2);
                continue;
            }
            // Four collapsed perimeter bays. Leave both routes to the lock.
            if((x,z) is (-12,2) or (-8,8) or (10,-6) or (10,4)){Wreck(x,z);continue;}
            bool rim=!deck.Contains((x-2,z))||!deck.Contains((x+2,z))||
                     !deck.Contains((x,z-2))||!deck.Contains((x,z+2));
            string paint=x==0&&z<=-10?"Yellow":rim&&((x+z)&2)==0?"Yellow":"Gray";
            Place(frame,x,-1,z,paint,stage:2);
        }
        for(int y=-7;y<=-1;y+=2)Place("StructureLadder",0,y,-13,"Yellow",180);
        // The shore gangway docks in the bay beside the sea gate ladder.
        foreach(int x in new[]{-4,2,4})Rail(x,-13,0);
        foreach(int x in new[]{-8,-6,-4,0,2,6,8})Rail(x,11,180);
        foreach(int z in new[]{-6,-4,0,4})Rail(-13,z,90);
        foreach(int z in new[]{-4,-2,0})Rail(13,z,270);
        foreach(int side in new[]{-1,1}){
            Rail(6*side,-11,0);
            Rail(11*side,8,side<0?90:270);
        }
        Rail(-8,-11,0); Rail(8,-9,0); Rail(10,-9,0);

        // Numbers match the advanced controller's selection order. Leave
        // pairing to the crew after the exterior active vent is replaced.
        Place(door,0,1,-9,"Orange",0,"01 / Exterior sea gate");
        Place(door,0,1,-7,"White",180,"02 / Interior crew access");
        Panel(-1,-8,270,"Orange"); Panel(1,-8,90,"Orange");
        Roof(0,-8,"Orange");
        Place("StructureGasSensor",-1,1,-7.5f,"White",90,"Lock / kPa");
        Place("StructureConsole",1,1,-7.5f,"White",270,"Lock / Advanced airlock",stage:0);
        // A common power/data bus crosses the lock under the threshold.
        // Heavy elbows have local -X/-Z sockets. The two upright risers
        // pass through the side panels and fold down to the vent ports.
        Place(three,.5f,0,-8,"Yellow",90);
        foreach(int side in new[]{-1,1}){
            bool east=side>0;
            Place("StructureCableJunctionH5",side,0,-8,"Yellow",pitch:180);
            Place(three,side,.5f,-8,"Yellow",pitch:90);
            Place(corner,side,2,-8,"Yellow",270,pitch:-90);
            Place(corner,side,2,-8.5f,"Yellow",90,pitch:-90);
            Place(cable,side,1.5f,-8.5f,"Yellow",pitch:90);
            // The sensor and console connect from below, beside the door terminals.
            Place("StructureCableCornerH3",side,0,-7.5f,"Blue",east?270:180,pitch:180);
            Place(cable,side,.5f,-7.5f,"Blue",pitch:90);
            Place(corner,side*.5f,0,-7.5f,"Yellow",east?180:90);
            Place(corner,side,0,-8.5f,"Yellow",east?90:180);
            Place(corner,side*.5f,0,-8.5f,"Yellow",east?270:0);
        }
        // Back both upright lockers against the gate's east return. Their
        // doors face the apron and stay clear of the airlock and ladder.
        Panel(2,-9,0,"Orange");
        parts.AddRange(EntryLockers);

        // The warm room needs one missing northern panel. Dismantle the
        // matching wall under the bridge clock and reuse its kit and sheet.
        foreach(int z in new[]{-6,-4}){
            Panel(-3,z,90,"White",window:z==-4); Panel(1,z,270);
            Roof(-2,z);Roof(0,z);
        }
        Panel(-2,-7,0);Panel(-2,-3,0,"Orange");
        parts.AddRange(LockPlumbing);
        Place("StructureWallLight",-2,1.5f,-3,"Yellow",180,"Refuge / Four places");
        Place("StructureSingleBed",-2f,0,-6.5f,"Blue",270,"I. Sato / Day shift");

        // West bunk room. The last watch left breakfast on the table.
        foreach(int z in new[]{0,2}){
            Panel(-7,z,90,"Blue",window:z==2);
            Roof(-6,z,"Blue");
            Place("StructureSingleBed",-6.5f,0,z-.5f,z==0?"Orange":"Blue",0,
                z==0?"07 / Ellis":"09 / Park");
        }
        Panel(-6,3,180);Panel(-4,3,180,"Blue",true,true);
        Panel(-6,-1,0,"Orange",bare:true);
        Place("StructureSmallTableDinnerSingle",-4,0,-2,"White",0,"Mess / Table 3");
        Place("StructureChair",-4,0,-3,"Yellow",0,"Mess / Park");
        Place("StructureChair",-4,0,-1,"Blue",180);
        // North watch bridge and a collapsed telemetry wing.
        foreach(int x in new[]{-2,0,2}){
            Panel(x,7,0,"Blue",window:x!=0);
            Roof(x,6,"Blue",bare:x==2);
        }
        // The east side opens into the passage to hydroponics.
        Panel(-3,6,90,"White",true);
        Panel(-3,4,270,"Orange");Roof(-2,4);Roof(0,4,"Blue",true);
        Place("StructureComputerBigScreenWallMounted",0,1,7,"White",180,"Tide desk / Evacuation 03.17");
        Place("StructureSmallTableDinnerSingle",-2,0,6,"Gray",0,"Navigation / Watch log");
        Place("StructureSmallTableDinnerSingle",-1f,0,6,"Gray",0,"Navigation / Charts");
        Place("StructureChairThickSingle",0,0,5,"Blue");
        Place("StructureChair",-2,0,5,"Yellow");
        Place("StructureWallLight",-3,1.5f,4,"Yellow",90,"Night watch");
        Panel(5,-4,270,"Orange",bare:true);Panel(4,-5,0,"Black",true,true);
        Panel(2,-5,0,"Orange",bare:true);Panel(0,1,180,"Gray",bare:true);
        foreach(int y in new[]{1,3,5})Place(frame,4,y,0,y==3?"White":"Orange",stage:2);
        Place("StructureKrakenRod",4,7,0,"White",180,"BW / Storm arrester");
        Place("StructureWallLight",4,4,-1,"Red",180,"Last beacon");
        for(int y=1;y<=5;y+=2)Place("StructureLadder",3,y,0,"Yellow",270);

        // Continuous heavy runs skirt the wrecks on the way to the airlock.
        // Each native ruptured segment occupies one repair cell and breaks
        // the network. The locker has six lengths, enough for both feeds.
        // Straight H3/H5 start at the indicated cell and extend along -Z.
        foreach(int side in new[]{-1,1}){
            int x=side*10, bend=side>0?90:180, across=side*90;
            foreach(float z in new[]{-1.5f,-2f,-2.5f,-3f,-3.5f})
                Place(z==-2.5f?burnt:cable,x,0,z,"Yellow");
            Place(corner,x,0,-4,"Yellow",bend);
            Place(three,side*9.5f,0,-4,"Yellow",across);
            Place(corner,side*8,0,-4,"Yellow",side>0?270:0);
            Place(three,side*8,0,-4.5f,"Yellow");
            Place(burnt,side*8,0,-6,"Yellow");
            Place(three,side*8,0,-6.5f,"Yellow");
            Place(corner,side*8,0,-8,"Yellow",bend);
            Place(five,side*7.5f,0,-8,"Yellow",across);
            Place(cable,side*5,0,-8,"Yellow",across);
            Place(burnt,side*4.5f,0,-8,"Yellow",across);
            Place(five,side*4,0,-8,"Yellow",across);
            Place(cable,side*1.5f,0,-8,"Yellow",across);
        }
        // The original cryogenic line is now on the aft service apron.
        Place("StructureLiquidTankSmallInsulatedInLine",-2,1,10,"White",90,"Blackwater / CH4 buffer");
        Place("StructureLiquidVolumePump",1.5f,0,10,"Yellow",90,"Blackwater / feed pump");
        foreach(float x in new[]{-1f,-.5f,.5f,1f,2f,2.5f,3f,3.5f,4f,4.5f})
            Place("StructureInsulatedPipeLiquidStraight",x,0,10,"Blue",90);
    }

    internal static readonly Part[] Keepsakes = {
        new("HumanSkull",-4,.15f,2,"",180,"BW07 / Ellis",-90),
        new("HumanSkull",2,.15f,2,"",180,"BW09 / Park",-90),
        new("ItemCoffeeMug",-4.35f,.66f,-1.75f,"",45),
        new("ItemCerealBar",-4.08f,.69f,-1.68f,"",120),
        new("ItemHardHat",-5.9f,.62f,1.75f,"",30),
        new("ItemRoadFlare",.38f,.065f,-4.35f,"",0,pitch:90)
    };
}
