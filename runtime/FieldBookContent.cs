namespace KrakenMare;

internal static partial class FieldBook
{
    private enum Plate { Atlas, Landing, Map, Lock, Grid, Dish, Harvest, Weather, Aid, Gear, Howl, Fire, Guard,
        Survey, Freight, Store, Drill, Dive, Relay, Lab, Silo, Return }

    private sealed class Leaf
    {
        internal readonly Plate Drawing;
        internal readonly string Title, Intro, Legend, Note, Folio, Facing;
        internal readonly string[] Steps;
        internal Leaf(Plate drawing,string title,string intro,string legend,string note,params string[] steps)
        {
            Drawing=drawing; Title=title; Intro=intro; Legend=legend; Note=note; Steps=steps;
            Folio=(2*(int)drawing+1).ToString("00"); Facing=(2*(int)drawing+2).ToString("00");
        }
    }

    private const int PerTab=3;
    private static readonly string[] Tabs={"Land","Build","Survive","Defend","Trade","Explore","Special"};
    private static readonly string[] Chapters={"First descent","A working base","Crew safety","Hunter defence",
        "Orbital contracts","Beyond the shore","Blackwater projects"};
    private static readonly string[] Topics={"Landing, crew map, airlock","Computer, weather link, farming",
        "Storms, first aid, Aurora gear","Howls, weapons, sentries","Surveys, freight, store",
        "Cobalt, Pelagos, ship power","Research, Blackout, extraction"};

    private static Leaf[] Pages()=>new Leaf[]
    {
        new(Plate.Atlas,"Kraken Mare","A field guide to Titan for the first crew ashore and the last crew out.",
            "SATURN   /   TITAN   /   KRAKEN MARE","Select a chapter or turn the page to begin."),
        new(Plate.Landing,"First light","You have a full day from the crew’s first landing before the hunters arrive. Use it to get under cover.",
            "DESCENT   /   KEEP THE VISOR SEALED","On a Stranded start, move the white Mk II oxygen tank beside the yellow crate indoors. It starts at 9 MPa.",
            "Unload the lander","Bring batteries, water, seeds and tools inside. Keep your helmet shut. The air outside has no oxygen.",
            "Reach Blackwater HQ","Head north from X 5, Z 20 along the yellow rails to X 7, Z 71. Save jetpack fuel for a 6 m gap.",
            "Seal a refuge","Humans need oxygen and Zrilians need gaseous methane in separate rooms. Robots alone need a powered charger in a dry, sealed room."),
        new(Plate.Map,"Read the coast","Survey the shore together. Each crew member uncovers cells on the same chart, even underwater.",
            "CREW CHART   /   NORTH IS UP","The Deep Ore Scanner costs 2,500 credits. After delivery, toggle the ore layer and hover over explored ground.",
            "Open the map","Lower your sights, finish typing and press M. Drag to pan and use the wheel to zoom. Press M or Esc to close.",
            "Take a bearing","Hover to read coordinates. X grows east and Z grows north. White marks show structures, amber marks show equipment.",
            "Find the ruins","Beacon Point is at X 73, Z 35. Gale Watch lies far west at X -1129, Z 841. Pack supplies for both sites."),
        new(Plate.Lock,"Repair the sea gate","Find the ladder at X 7, Z 58. The orange locker holds a spare vent, gas pipe kits and a data disk.",
            "BLUE TO HAB   /   ORANGE TO DECK","New HQ consoles already have an Advanced Airlock Control board. Check both pressure settings before cycling.",
            "Replace the east vent","Scrap the wreck. Face the new active vent into the chamber with its gas port down and power port up.",
            "Trace both pipes","Repair a burst straight pipe on each side. Blue runs to the bunk and orange runs behind the entry lockers. Keep them separate.",
            "Restore control","Repair three cable breaks per side and add power. Seal the hab. Use a screwdriver on the console to assign the sensor and both pairs, exterior first."),
        new(Plate.Grid,"Bring power online","Once the shelter passes its check, use a Titan Mission Motherboard in a finished computer.",
            "WIND   /   RESERVE   /   TERMINAL","For Power in reserve, charge a Station Battery to 90% within 100 m of the computer. Portable cells in APCs do not count.",
            "Find the board and kit","In Expedition, open the green hydroponics crate. In Stranded, check Wind Power and Mission Computer in the yellow crate.",
            "Check in","Power the computer, turn it on and unlock it. Click Missions or aim at it within 4 m and press F7. Choose Check in.",
            "Restore the grid","Wire two turbines within 100 m of HQ or the computer to a load. Start the mission and check while both are producing power."),
        new(Plate.Dish,"Weather watch","Mercer can relay storm calls once the crew completes Weather watch. A small satellite dish works.",
            "WAYFARER   /   H 120°    V 40°","If calls stop, restore dish power and aim. The crew keeps mission credit. Shift + F7 toggles storms-only radio in Story.",
            "Mount the station","Power a Weather Station outdoors within 100 m of the computer. Expedition crews have one in the orange electrical crate.",
            "Aim at the ship","Power the dish. Set horizontal to 120° and vertical to 40°. Each dial allows 2° of error. Leave power transfer off.",
            "Verify the link","Wait for the dish to settle. Choose Check objective on the computer and leave the dish powered and aligned."),
        new(Plate.Harvest,"The first harvest","Start switchgrass under a grow light early. The first harvest closes the opening habitat assignments.",
            "SWITCHGRASS   /   SAVE ONE HAY","Titan’s only mineable ice is Volatiles. Save water. For a water assignment, produce 2 L after it starts. Transfers do not count.",
            "Build a warm nursery","Keep trays in a sealed room. Connect water, give the plants light and supply carbon dioxide. Sow switchgrass.",
            "Keep one hay","Hold back one hay from the harvest. Put the starter biomass directly in the Arc Furnace for one charcoal.",
            "Close the loop","Recycle spare hay, centrifuge the slag and smelt the biomass. Check the objective while the crew has both hay and charcoal."),
        new(Plate.Weather,"Before the gust","Watch the forecast category and the storm name. A double squall has a quiet eye before its stronger band.",
            "CYCLONE   /   PULL OUT TO ABOUT 155 m","Large turbine limits run from 20 to 100 kW by category. Check cable loads. An inversion can cut the wind entirely.",
            "Secure the deck","Stow loose items and tanks under a roof. Exposed cuts can refill with soil. Category 5 wears down structures and gear.",
            "Ground the charge","Print a Kraken Lightning Rod at the Autolathe. Leave the tip open to the sky. It protects a 25 m radius without power.",
            "Wait inside","A cyclone can pull you upward and weaken thrust. Shelter in a sealed room. Check switches after lightning and save power for Long Night."),
        new(Plate.Aid,"Keep the crew alive","A downed crewmate has 60 seconds to receive an injection. Watch the marker for direction and time remaining.",
            "INJECTOR   /   ONE DOSE PER RESCUE","A respawn brings basic personal gear. Recover your food, water, weapons and ammo from the site if it is safe.",
            "Wrap an injury","Print two Silicone Bandages for one silicon at the Tool Printer. Hold a roll and use secondary action for 1.5 seconds to recover up to 25 health.",
            "Follow the marker","With another conscious player online, a lethal injury can leave you downed. Choose to wait. The rescue marker guides teammates to you.",
            "Give the injection","Aim an Auto-Injector (Health) at the casualty up close. Hold primary use for one second to restore half health. Check oxygen and tape any leaks."),
        new(Plate.Gear,"Aurora equipment","Order specialist equipment from Blackwater. Transfer your life support, batteries and credit card before heading out.",
            "REPAIR SWEEP   /   10 m","Both armoured pieces resist punctures and repair 5% per day up to full durability. They can still be destroyed.",
            "Trace a break","With the Armoured Helmet, press U to cycle lenses and Y for faults. Orange marks cables, pink pipes and yellow damaged structures.",
            "Flush while sealed","Aurora Flow maintains hygiene. Above 25% waste, choose Use toilet in the worn uniform. Keep blue water full, orange waste clear and valves shut.",
            "Set your speed","Open the Aurora IV pack. Step thrust through 14, 18, 22 and 25 m/s. Top speed uses 50% more fuel per pulse than the first setting."),
        new(Plate.Howl,"Silence the caller","Stalkers growl, Mantises click and Burrowers rumble. Break sight and stay quiet for 30 seconds away from base.",
            "HOWL   /   25 s BURROWER   /   60 s RIFTHAWK","Grind a fallen hunter within three minutes. Stand within 3 m, hold primary use and leave a hand free for material.",
            "Follow the sound","Target the glowing throat. A howl brings a Frost Burrower at 25 seconds and a flying Rifthawk at 60, even with quiet gaps.",
            "Cut the call short","Drop the caller for a 30 second reprieve. Stop two callers before help arrives and the pack withdraws.",
            "Dodge the dive","Move away from acid splash. Shoot the flyer to free a captive. On HUNTER LOCK, sidestep over 2.5 m or get behind cover within 1.6 seconds."),
        new(Plate.Fire,"Choose your range","Check the jetpack for a .45 with ten rounds loaded and three spare magazines in the Blackwater Ammo Box.",
            "RANGE TEST   /   PUMP SHOTGUN, NINE PELLETS","Arc weapons need a store Arc Cell. Recharge it in a charger. Direct hits can harm crew and structures.",
            "Line up a shot","Tap secondary fire to aim. Use primary fire for a shot or short SMG burst. Head and jaw hits double damage.",
            "Match the weapon","The .45 hits hardest through 25 m, the 9 mm SMG through 35 m. Use buckshot within 10 m. The rifle has a 5x scope and no range cutoff.",
            "Watch your hands","Rifle and shotgun need both hands free. Empty guns reload from the pack. Press R to reload early and recover the dropped magazine."),
        new(Plate.Guard,"Hold the stairs","Ground hunters climb stairs and extended bridges. Retract your bridge. A Burrower can leap a 6 m open gap.",
            "GUARD TURRET   /   90° ARC   /   12 m","On an assault warning, prepare for six hunters. Clear them in five minutes with a defender surviving near base for 2,000 crew credits.",
            "Slow the approach","Print a Shock Strip and Guard Turret at the Security Printer. Each needs a sheet of iron and a cable. Place the 100 W strip across a choke point.",
            "Cover the landing","Supply the Guard with 500 W. Load Guard rounds into its four feeds, up to 100 each. Keep the barrel clear of railings and crew.",
            "Watch the sky","Strips only slow ground hunters. Guard the upper landing too. A wired Arc Sentry reaches 32 m and needs 500 W."),
        new(Plate.Survey,"Survey a site","Print a Titan Survey Beacon at the Electronics Printer. Take it to the arrow until your visor reads SITE REACHED.",
            "BEACON POINT   /   X 73   Z 35   /   14 m","After day one the survey can draw two waves of Stalkers. Cover the person recording and keep the beacon in place.",
            "Set the instrument","Choose dry ground. Click with the beacon in hand or place it with T. Leave a metre beside the base for the chip.",
            "Start recording","Press the green Start Scan button. The dish turns and lights glow cyan. The first survey takes 20 seconds. Amber means paused.",
            "Send the data","Recover the chip and beacon. Call the supply rocket. Put only this survey’s chip in the orange crate, release it at the hatch and confirm shipment."),
        new(Plate.Freight,"Load the rocket","Open Contracts after checking in. The crew has three slots, including one for an active story job. New offers arrive every two days.",
            "APPROACH   /   3 x 3 POWERED TRADING PAD","On a pad, connect powered, unlocked vending machines to its data network. Choose Use vending stock to supply a shortfall.",
            "Clear the pad","Use an idle trading pad near the computer. Keep its connector outside. Leave 6 x 6 m level and about 6.5 m wide clear overhead.",
            "Call supply rocket","For a different search area, throw a Titan Pickup Grenade on dry land within 100 m of the computer and call during the 90 seconds of smoke.",
            "Check manifest","Remove starter biomass. Add the ordered goods, release the crate at the hatch and choose Confirm shipment. Collect surplus below the ship."),
        new(Plate.Store,"Order from orbit","Open Missions and choose Store in Story or Free. The crew shares one rocket for orders and mission flights.",
            "DELIVERY   /   LOOK FOR A GREEN CRATE","Keep a credit card in your uniform or hand for crew pay. Online crew split each reward. Unpaid shares wait for space.",
            "Search both lists","Use Ctrl + F to find Trader goods or Blackwater equipment. Guns ship empty. Add matching ammunition or an Arc Cell.",
            "Review cart","Set quantities and check the total. Each stack or package takes one of ten slots. Equip a funded credit card.",
            "Request delivery","Confirm within eight seconds. Keep the same card equipped through the 22 second approach. Payment clears on delivery."),
        new(Plate.Drill,"Drill for cobalt","For Into bedrock, try dry ground at X 16, Z 24 by the bridge. The cobalt basin also extends under HQ.",
            "COBALT BASIN   /   60% COBALT   40% NICKEL","Changing shaft depth keeps the same basin. Keep dirty ore from different sites separate to compare their yields.",
            "Check the basin","Use a Deep Miner Cartridge or the upgraded crew map. The central iron basin yields iron and silicon instead.",
            "Run the equipment","Power a Deep Miner over cobalt. Switch on a Centrifuge anywhere on Titan. Feed it the dirty ore to separate the metals.",
            "Expand the works","Look west for copper and silver. The eastern lowlands south of Knife Island have lead, gold and uranium."),
        new(Plate.Dive,"The Pelagos dive","Open Special, then Pelagos. Enable recovery and read the dive coordinates. The lab lies below the methane sea.",
            "MANTA ONE   /   SONAR REACH 72 m","For land records, enable Archive recovery. Visit each fix with a tablet and an empty hand. Hold each chip to Upload evidence.",
            "Check your seals","Wear a sealed suit and helmet. The Manta One rides on your back and leaves you exposed. Check oxygen, heat, fuel and battery.",
            "Follow the sonar","Use jetpack controls. North is up. White shows the Pelagos fix, cyan marks structures and amber marks mineral traces.",
            "Recover the recorder","Enter through the south breach. Find the orange locker on the north wall. Return with the recorder and select Upload recorder."),
        new(Plate.Relay,"Power the Wayfarer","The ship’s reactor is damaged. After check-in, select Special to send power alongside your regular assignments.",
            "UPLINK   /   37.5 kWh   /   20,000 CREDITS","Keep your air and heating circuits supplied. The ship keeps its charge through outages. Choose Pause & unlink to free a dish.",
            "Align a dish","Place one within 100 m of the computer. Set horizontal to 120° and vertical to 40°. Power it and let it settle.",
            "Budget the load","A medium dish at full power sends 7,500 W and needs another 50 W for itself. Lower beam wattage to protect reserves.",
            "Link nearest dish","Check the remaining time under Special. A medium dish at full output takes five hours. You can close the terminal."),
        Research(),
        new(Plate.Silo,"Operation Blackout","Complete the Archive case and reach assignment 60. Open Special and select Blackout to locate the first nest.",
            "SILO   /   THREE CELLS OF CLEAR HEIGHT","Keep a defender and steady power at the silo through three minutes of attacks. Each sector cleared weakens local roaming packs.",
            "Triangulate","Power two Seismic Sensors at least 12 m apart within 100 m of the computer. Select Triangulate. Survey within 24 m of the nest for 45 seconds.",
            "Prepare the silo","Place the kit within 100 m of the computer and at least 60 m from the nest. Fit six steel sheets and four cables. Connect 2 kW.",
            "Confirm the target","Aim a dish at the Wayfarer. Link the silo, hold four steel sheets for the payload and charge for one minute. Choose Begin defence."),
        new(Plate.Return,"Last watch","After 300 assignments, stay to earn more credits on open contracts or leave for open space one person at a time.",
            "RETURN CAPSULE   /   8 s TO IGNITION","The flight is one way. Pack fuel for a return and leave enough for braking. Water ice and Oxite are available on asteroids.",
            "Prepare crew flight","Choose Call return rocket. Stay clear of the approach and check that the entire ascent path is open.",
            "Check life support","Seal up and turn internals on. Check jetpack fuel, battery, at least 16 kPa breathing gas in the helmet and 100 kPa in the tank.",
            "Board the capsule","With an empty hand, aim at the seat or hatch and hold Get In for half a second. Sitting starts the countdown. Exit before ignition to cancel.")
    };

    private static Leaf Research()=>new(Plate.Lab,"Build a research lab",
        "Story only. Open Missions, choose Special and select Bio lab. All 30 studies give the whole crew upgrades.",
        "BLACKWATER RESEARCH LAB   /   250 W","Start with 15 iron ore for Fast feed I to speed up fabrication, 5 potatoes for Root culture I or alien samples harvested with a grinder.",
        "Print the kit","At the Electronics Printer, make Kit (Blackwater Research Lab) with 8 steel, 4 copper, 4 silicon and 2 gold. Print a Plant Genetic Analyzer too.",
        "Fit the analyzer","Place the kit within 100 m of the mission computer. Use a screwdriver to install one empty analyzer. Fit two cable coils with wire cutters.",
        "Start a study","Supply 250 W and switch on the lab. Hold the listed material in one hand. Select a study in Bio lab and press Study.");
}
