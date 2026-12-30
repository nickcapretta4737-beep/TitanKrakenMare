# Titan — Kraken Mare

**Version 0.5.35** • Stationeers 0.2.6437.27829 • Survival world for BepInEx 5 and StationeersLaunchPad

[Steam Workshop](https://steamcommunity.com/sharedfiles/filedetails/?id=3864662356) · [Source code](https://github.com/nickcapretta4737-beep/TitanKrakenMare) · [First descent](#first-descent) · [Hunters](#first-contact) · [Missions](#mission-control) · [Research](#bio-lab) · [Mining](#mining-on-titan-and-in-orbit) · [Weather](#forecast-and-controls)

**Open your field guide.** On Titan, look below the Stationpedia hint for **Field guide**. Press the key shown there, normally **F6**. If Stationeers uses that key for something else, the guide picks an available shortcut. Close other menus and lower your sights first.

Choose a chapter tab or a title in Contents. Use the mouse wheel, left and right arrows, or page buttons to turn pages. **Home** returns to Contents. Click an illustration to pause or resume it. Press **Esc** or the guide key to close the book. Your place is kept until you leave the world. The simulation continues while you read.

**Storm categories** • Check the category before you size your circuits. A [Category 5 storm](#storm-categories) can supply up to 100 kW per large turbine and damage exposed structures.

**Aurora Flow** • Order the [exotic uniform](#aurora-flow-uniform) from Blackwater. Open the worn uniform and select **Use toilet** to flush while suited.

**Crew controls** • Press [M for the shared map](#crew-map). With the Armoured Helmet, use [U for lenses and Y for repairs](#armoured-helmet). Open [Special](#blackwater-expedition) at the Story computer to investigate the missing crew.

**Hunter identification** • Stalkers, Mantises and Frost Burrowers show finer skin contours, claws and armor up close and through the rifle scope. Head and jaw hits still deal double damage.

**Survey defence** • [Place the beacon](#survey-a-site) and press **Start Scan**. From day two onward, the signal can bring Stalkers in two waves.

**Version 0.5.7** • Mix supplies in a [store delivery](#collect-pay-and-order-supplies), build a wired sentry and fire nine-pellet buckshot. The [weapons guide](#weapons-and-ammunition) covers the new tracers and ammo display. Arc weapons hit harder and the crew skeletons fit their furniture more closely.

**Version 0.5.6** • The [mission computer](#mission-control) now offers a 300-assignment campaign, repeatable freight and an orbital store. On new maps, Blackwater HQ holds the repair stock and five seed packets. The other two outposts are wrecks. Existing saves keep their buildings, loot and terrain and receive the shoreline cleanup. The chart shows KrakenMareDeep. Original KrakenMare terrain is 20 m lower. In worlds created before 0.5.5, look for the old station at X −95, Z 269.

**Upgrading from 0.1.0** • Restart the game after installing the update. Keep a copy of any world you value. A matching old Titan atmosphere recovers methane that had condensed into the planetary reservoir on load. Stored room and tank contents are left alone. The new weather cycle uses the existing world clock, so the next forecast can change. The landing fix checks for clear ground before settling eligible old cargo near a start.

## First descent

Use the [offline route map](Field-chart.html) to locate each outpost. Enter your X and Z coordinates to plot a route. Y is altitude.

Enable **Titan — Kraken Mare**, choose **New World**, **Kraken Landing**, and **Story • Expedition**. On an existing installation, a game restart is needed to discover the DLL. The world is self-contained. The separate Miller’s Tide, Lightning Storms and Compute Shaders mods are optional. Use the same build on the server and every client.

If installing manually, put the KrakenMare folder from the archive in the Stationeers mods folder. The file layout ends in `mods/KrakenMare/About/About.xml`. Avoid a second copy. Leave the mod enabled for saves containing its parts.

1. Stay sealed in your suit. Get your batteries, water and seeds into a heated airtight room. Set up wind generation, charging and storage. Solar panels receive little sun. Keeping production on a separate circuit lets you ration power during the inversion.
2. Set up an outdoor Weather Station for local readings. Expedition crews get one in the orange electrical crate. Stranded crews need to supply their own. For radio warnings, see [Weather watch](#get-the-station-running).
3. Conserve water and oxygen from the first day. **Volatiles are the only ice you can mine on Titan.** The asteroids have water ice and Oxite. Leave enough oxygen and propellant for the return flight.
4. Head north to **Blackwater HQ**, X 7, Z 71. Follow the yellow rails from **X 5, Z 20** and save jetpack fuel for the 6 m break. The deck is at Y 46. The ladder beside the sea gate is at X 7, Z 58.
5. Look for the striped mast stump at **Beacon Point**, X 73, Z 35, and the two broken wings of **Gale Watch**, X −1129, Z 841. Both sites consist entirely of wrecked steel frames. Bring tools for salvage and carry your own supplies. Neither site has lockers or working equipment.
6. When your base can run unattended, reach low orbit and stock a fuel depot. The [orbital survey](OrbitalSurvey.md) lists all 48 asteroids, approach coordinates and deep deposits. Keep some EVA propellant for slowing down. Asteroids have weak local gravity for walking and drilling.

**Other starts.** Amber Ridge is high in the western fjords. Knife Island is near deep cobalt-rich deposits. Community starts give each new arrival their own supplies.

**Stranded (Brutal).** Look beside the yellow survival crate for a white portable Mk II tank. It holds 790 L of pure oxygen at **9 MPa at 20 °C**. The gauge has room for higher pressures. Move it under cover before the first storm. The crate contains two turbine kits. Human suits also start with a separate smart oxygen canister at 18 MPa at 10 °C. Respawning does not replace the portable tank.

**Cooling a room.** Connect the AC's input and output to the room circuit and use a separate waste pipe with a passive vent above the sea, or a charged radiator loop. On Titan the piped AC's operating temperature factor stays at 100% from −200 °C through +200 °C. It tapers to zero at −250 °C and +250 °C on either input or waste. Pressure, power, setpoint and the temperature difference between pipes still affect actual cooling. Under 10.13 kPa on either side, the pressure factor drops to zero. Check both pipes if the unit is powered but moves no heat.

**Waste tank check.** Creative difficulty has no breathing demand. The filters may have almost no CO₂ to collect even in extreme cold. Suit heating draws battery power. Choose Normal difficulty to test breathing and waste production. The Expedition and Stranded labels select the equipment you start with.

**Treat your injuries.** Print two **Silicone Bandages** for one silicon at the Tier One Tool Printer. Carry up to **five** per stack in a tool belt or pack. Put the roll in your active hand and hold **secondary use** (right mouse by default) for **1.5 seconds**, just as you would with duct tape. One completed wrap restores **25 health** up to 100. At 90 health you recover 10. Cancel early or start at full health and you keep the bandage. Your suit can stay sealed. Use duct tape separately to patch a leak.

**Rescue a crewmate.** If another crew member is online and conscious, a lethal injury can leave you downed for **60 seconds**. Choose to wait. Conscious teammates see a marker for each casualty with their name, distance and time left. Follow the arrow if a casualty is out of view. The marker disappears when the casualty recovers, dies, respawns or disconnects. Equip an **Auto-Injector (Health)**, get close, aim directly at the casualty and hold primary action for one second. A successful rescue uses one dose and restores half health. Check the patient's oxygen and patch leaks immediately. The injection leaves damaged gear and environmental hazards in place. Solo deaths and ordinary knockouts follow the usual rules.

**After a death.** Every Titan start uses the standard Mars personal equipment on respawn. Humans get a basic EVA suit and helmet, 150 mol of oxygen, three CO₂ filters, an empty waste tank, a full large battery, a basic nitrogen jetpack, tools and duct tape. The jumpsuit has an empty credit card for mission pay. Robots and Zrilians keep their species-specific power or breathing equipment. No food, water, replacement gun, ammunition or supply delivery comes with a respawn. The passenger capsule carries no cargo.

**Recover supplies.** If damage destroys a Mk II supply lander, look for the original crates and tanks where the racks were. Move them under cover before the next storm.

## Crew map

Finish typing and close any Construction Swarm tools before using the map shortcut. Pressing **M** in a search box, name field or chat leaves the map closed.

On Titan, lower your sights and press **M** to view the crew’s map. Press **M** again or **Esc** to close it. As you travel, each 16 m square whose centre comes within 40 m of you (50 or 60 m with Cartography) becomes visible to the whole team. This works on land and underwater in Story and Free. Arrivals in a descending capsule and players in orbit don’t chart the ground beneath them.

The world save keeps the crew’s discoveries and the shared map upgrade. Joining players receive the same discoveries. Older saves begin charting at the crew’s current positions because they have no travel history.

Drag to pan and use the wheel to zoom. X increases east and Z increases north. Hover over the map to read coordinates. Dark squares are unexplored. White marks show player structures and ruins. Amber marks identify equipment such as trading pads and sentries. Each mark covers an 8 m square.

Order **Deep Ore Scanner** from the orbital store for **2,500 credits**. The upgrade activates for everyone when the shuttle delivers the order and payment clears. Open **M** and toggle the deep ore layer. Hover over explored ground to read the local drill mix. The scanner leaves unexplored areas hidden.

### Aurora Flow Uniform

Order the **Aurora Flow Uniform** for **8,500 credits** under **Missions → Store → Blackwater** and request delivery. Equip it in the uniform slot under your suit. Move your credit card and pocket items over from the old uniform.

The working uniform maintains **150% hygiene**, the same maximum as a shower. Built-in cooling reduces extra thirst from heat. You still need drinking water and protection from dangerous temperatures. Cooling works with the canisters removed and uses no battery.

With sanitation enabled, wait until your waste meter is **above 25%**. Open your worn uniform and select **Use toilet**. You can leave your helmet sealed. Keep both canister valves closed.

- **Blue** holds 12 L of clean water on delivery. Each flush uses 0.9 L (50 mol). Refill with pure liquid water.
- **Orange** starts empty. It collects the flush water and your waste as polluted water. Remove it to drain or replace it. If the waste canister lacks room, the flush stops before it uses clean water.

### Armoured Helmet

In first person, press **U** to cycle through T-ray, cables, pipes, ore, orbital paths and clear glass. T-ray shows nearby cables in green, pipes in cyan and chutes in violet. Remove separate sensor glasses before using the built-in ore scanner.

Press **Y** in any mode to toggle repairs. Look for orange broken cables, pink burst pipes and yellow damaged structures. Center a marker to read the fault type. The local scan reaches 10 m and refreshes in short sweeps. A completely removed segment leaves nothing to detect. Use T-ray to trace a gap.

## First contact

**You have one full day without hunters from the first crew landing.** The timer starts when the first capsule opens or a player spawns directly on Titan. Joining later, reloading or respawning does not restart it. Simulating a day advances it. Mercer gives a wildlife briefing on your first surface load in Story and Free. Each player gets one radio warning on first contact in that world. Selecting storms only silences both calls.

- **Scan open ground.** After day one, Titan can have one roaming pack at a time. Allow 8–14 minutes between spawns and at least six minutes after a pack dies or withdraws. Survey signals can still draw hunters.
- **Stay out of sight.** A hunter facing you can spot you up to 80 m away. At close quarters it checks behind itself too. Most charge at 42 m. A Frost Burrower can charge at 60 m. Stalkers usually break after three losses unless a Burrower backs them up. Mantises try to skirt powered turrets.
- **Lose the pack.** Break sight and stay quiet for 30 seconds away from your base. Hunters investigate footsteps, drills, explosions and gunfire. Strong winds mask noise. A sealed room hides your footsteps, but a pack that saw you take shelter can besiege the building for up to two minutes.
- **Listen before turning.** Stalkers growl, Mantises click and Burrowers rumble. Listen for the first directional calls up to 62 m away, then for answering calls on the flanks. Walls and soil muffle them.
- **Guard the stairs.** Hunters can follow a detour along the beach, take stairs, ramps and extended access bridges, and pull themselves over solid ledges. They check again when a crossing is blocked. Cover the foot of the stairs and the upper landing.
- **Give Frost Burrowers space.** They now stand about 3.3 m tall and can start a swipe from 4.1 m away. Their claws, head and armour are larger targets too.
- **Watch the ground.** Hunters hide in dry soil and try to circle behind you. Look for a spray of dirt as one breaks the surface. Hunters stay above ground on the beach leading to Blackwater HQ. Give a sentry a clear view over the bridge rail to cover that bank. Stalkers and Mantises need connected decking. A Frost Burrower can jump a gap of **three grid spaces (6 m)** onto a clear, dry landing. Retracting an access bridge blocks all three species along that route. None can swim.
- **Interrupt the howl.** Look for the single hunter with a glowing throat. A call draws one Frost Burrower at **25 seconds** and a Rifthawk at **60 seconds total**. The timer continues through quiet gaps. Kill the caller to buy **30 seconds** before another can start. Stop two callers before help arrives and the pack withdraws.
- **Watch the sky.** The Rifthawk hovers, spits a glowing glob and dives for a grab. Move as soon as it lines up its shot. Acid splashes exposed crew and structures within **3.5 m**. Break line of sight or shoot the flyer to free a crewmate. The Shock Strip only catches ground hunters.
- **Dodge a hunter lock.** If you hover at least 3 m above a hunting pack within 38 m, a hunter with a clear shot can target your jetpack. When **HUNTER LOCK** appears, move more than 2.5 m sideways or get behind cover within 1.6 seconds. A hit interrupts thrust for up to 6 seconds and pulls you down. Steer clear of ledges. The pack has to wait 14 seconds after the attempt, even on a miss.
- **Defend the shelter.** A sealed room blocks claw strikes against the occupants. Hunters can damage a reachable wall, door or roof while your crew is nearby. Repair the breach and check the atmosphere before removing your helmet.
- **Check both seals.** From the third damaging claw strike of your current life, each hit can puncture an ordinary suit or helmet. Stalkers take 10% suit durability, Mantises 20% and Burrowers 30%. Helmets take half that amount. Patch each leak with duct tape. The hit count carries across encounters until you respawn.
- **Aim for the head.** Skull and jaw hits deal double damage. Glowing yellow-green blood marks an impact. A limb across the face can take the hit instead. Solid cover blocks fire.
- **Harvest the remains.** You have **three minutes** from the kill. Let the body settle, get within **3 m** and aim a powered angle grinder at it. Hold primary use until the harvest bar fills. A Stalker gives **2**, a Mantis **3**, a Frost Burrower **5** and a Rifthawk **10**.
- **Carry up to 50 Alien Organic Material per stack.** Leave your other hand empty or hold a partial stack. The grinder puts as much as will fit in that hand and drops the rest at the body. [Process the material into charcoal](#charcoal-without-coal).

### Shots to kill

Read **4 / 2** as **four body shots or two headshots** to kill a healthy hunter. A handgun deals 25 damage to the body or 50 to the head. These counts assume full damage and hits to the same area. For the shotgun, all nine pellets must hit that area within 10 m.

| Hunter | Chance | Pack | Health each | Claw damage | Handgun or SMG shots to kill (body / head) | Shotgun or rifle shots to kill (body / head) |
|---|---:|---:|---:|---:|---:|---:|
| Shale Stalker | 70% | 5 | 100 | 10 | 4 / 2 | 2 / 1 |
| Rift Mantis | 23% | 3 | 300 | 20 | 12 / 6 | 4 / 2 |
| Frost Burrower | 7% | 1 | 600 | 30 | 24 / 12 | 8 / 4 |
| Rifthawk | 60-second call | 1 | 100 | 10 | 4 / 2 | 2 / 1 |

### Base assaults

Every **5–8 game days** a crew in a sealed room or on a developed platform can draw an assault. Mercer gives **45 seconds** of warning with the base coordinates. Listen for two distant calls. Retract your bridge, load both approaches with defenses and keep sight of the sky. An active survey delays the assault. Starting a survey during the assault adds no extra waves.

Two Stalkers, two Mantises, a Frost Burrower and a Rifthawk attack together. Clear all six within **five minutes**. Keep at least one starting defender alive near the base. If everyone goes down, a teammate can still save the defense by reviving someone before their timer runs out.

The crew shares **2,000 credits** in Story or Free. Be within **100 m** of the site when the fighting begins and alive there when it ends. Revived defenders qualify. Respawning forfeits your share. A solo defender earns the full amount. If your card is missing or full, your unpaid balance waits for space. A successful defense buys one full day without roaming packs. Surveys can still draw hunters.

### Weapons and ammunition

| Weapon | Ammunition | Loaded / stack | Hunter damage (body / head) | Full damage | Zero damage |
| --- | --- | ---: | ---: | ---: | ---: |
| Handgun | .45 | 10 / 50 | 25 / 50 | Through 25 m | 70 m |
| SMG | 9 mm | 25 / 50 | 25 / 50 | Through 35 m | 100 m |
| Pump shotgun | Buckshot shells | 6 / 50 | 75 / 150 per full spread | Through 10 m | 25 m |
| Sniper rifle | Precision rifle rounds | 5 / 50 | 75 / 150 | Entire clear shot | No distance cutoff |

- **Find your sidearm.** Open your jetpack. The Blackwater handgun starts with 10 rounds in its single magazine. Three full magazines in the **Blackwater Ammo Box** bring the total to 40. On a basic jetpack the tracker cartridge moves into the tablet to make space.
- **Watch your shots.** Tracers show the path of all four ballistic weapons. Check your ammo and reload prompt just above the hand slots at the bottom of the screen.
- **Choose your range.** Handgun and SMG damage falls evenly between the two distances shown. Each shotgun shell fires nine pellets in a spread. Every pellet that hits a hunter’s head deals double damage. All nine body hits together deal 75 damage through 10 m, about 19 at 17.5 m and zero at 25 m. The same range reduction applies to players, equipment and structures.
- **Control recoil.** Select the hand holding the gun. Tap primary fire for the .45 or hold it for the SMG. The muzzle kicks up and settles after a shot. Sustained SMG fire lifts it farther. Fire short bursts to let it settle.
- **Free both hands** for the shotgun or sniper rifle. Either hand can take the trigger. The other stays reserved until you stow or drop the weapon. Allow 0.64 seconds between shotgun shells and 1.2 seconds between rifle shots.
- **Aim in first person.** Tap **secondary fire** (right-click) to raise or lower any gun. The handgun, SMG, shotgun, Arc Pistol and Storm Carbine use **1.35× zoom**. Aim just above the front post, centred in the rear notch or ring.
- **Use the sniper’s 5× scope.** The white centre dot disappears when you select the rifle. Right-click for thin crosshairs. They drift slightly as you breathe. Fire when the lines cross your target. Mouse sensitivity falls to one fifth while scoped.
- **Brace the weapon.** The SMG and Storm Carbine use your other hand for support when it is free. You can still carry another item. Ejected brass and shells are visual effects. You can pick up partially loaded magazines dropped during a manual reload.
- **Reload.** All four guns reload automatically when empty. Press **R** to reload early. With a spare available, the old magazine drops at your feet with its remaining rounds. Without a spare you keep the one in the gun. Reloading takes 1.15 seconds for the handgun and SMG or 1.85 seconds for the shotgun and rifle. The gun draws matching rounds from your worn pack and ammo boxes, splitting or combining stacks as needed. Each box has four slots. Use the inventory button to open the gun’s slot.
- **Check behind your target.** A bullet stops at the first solid hit or water surface. At full power a handgun or SMG shot costs an unprotected player 25 health, a suited player 18 and a player wearing body armor 10. Head impacts can puncture an unarmoured helmet. Body hits can damage a suit or armor.
- **Protect pressure vessels.** A full-power handgun or SMG shot damages exposed canisters by 50%, portable tanks by 25% and fixed tanks by 12.5%. A window takes 34%, a door 8%, a solid wall 5% and a frame 2.5%. A full-power rifle round or all nine buckshot pellets together triple these damage amounts. Indestructible objects still block shots.
- **Find the Security Printer kit** in the orange electrical crate on new Expedition landers, including Community starts. For a replacement or a Stranded start, make the kit at an Autolathe for **20 iron, 10 copper and 2 gold**. Use a welding torch with two iron sheets, fit four cable coils and two plastic sheets, then finish with a screwdriver.
- **Print supplies.** The Security Printer makes the four firearms above, ammo boxes and ammunition. The shotgun costs 24 steel, 6 copper and 4 silicon. The rifle costs 36 steel, 8 copper, 12 silicon and 4 gold. Each batch of 10 rounds costs 4 iron and 1 copper. Printed guns and boxes arrive empty. Loading a save or respawning never replenishes ammunition.
- **Older saves.** Shared ammo inside a gun converts to that weapon’s type. Loose or boxed shared ammo stays .45. Check your pack and the ground nearby for surplus ammunition.

## Mission control

**Story • Expedition** is the default in the New World starting conditions. All Story crews land on dry ground at **Kraken Landing**, X 0, Z 0, near the south end of the bridge. Choose **Free** to pick Kraken Landing, Amber Ridge or Knife Island in Starting Conditions. Free keeps storms, radio warnings, ruins, growing supplies and mining regions and skips the campaign. Both modes support Expedition, Stranded and their Community versions. The host chooses for the whole world.

### Stay on Titan

In a Story world you can opt out at any time. Press **Shift + F7** while on Titan, even before you build a computer. You can also open the mission terminal and select **Stay on Titan**, then **Confirm storms only**. Mercer stops giving you assignments, flight updates and payment notices. Blackwater hints, their completion sounds and the terminal prompt go quiet. Storm calls still require the crew to complete Weather watch and keep a dish on the Wayfarer.

This is a local preference for your player and world. It follows you across reloads on this device. It leaves the crew’s mission, flights already requested and payment shares alone. Press **Shift + F7** again or open **Missions** on a powered computer and select **Resume Story** to rejoin at the crew’s current assignment.

### Find the computer

- **Expedition** crews get the computer kit and Titan Mission Motherboard in the green hydroponics crate, inside **Blackwater Seeds and Mission Computer**.
- **Stranded** crews get both items in **Wind Power and Mission Computer**. Check the yellow survival crate.
- **Print a replacement motherboard** or a **Titan Pickup Grenade** at the Electronics Printer for 2 iron, 1 copper and 1 silicon each. A reusable **Titan Survey Beacon** uses 2 iron, 1 copper and 2 silicon. Older worlds keep their original supplies.
- **Use the board** by installing it in a finished computer. Connect power, switch it on and unlock it. Within 4 m, click **Missions** on the computer screen or aim at the computer and press **F7**. Press **Esc** to close just the terminal, or press **F7** again. **Replay briefing** plays locally. Continue at any powered mission computer.

### Get the station running

1. **Crew shelter** starts automatically. Seal a room at HQ or anywhere on Titan. The host checks about once a second. Humans need oxygen and Zrilians need gaseous methane. If you have both species on the surface, give each its own room. A robot-only crew needs a powered battery charger inside a dry, sealed room.
2. **Mission computer** begins once the refuge is livable. Install and power the mission computer. Click **Missions** and select **Check in**. If you built it early, just check in. One crew member can do this for everyone. Crews already on the harvest or a later assignment keep their progress.
3. **Restore the grid** requires two working wind turbines within 100 m of HQ or the mission computer. Bring the turbine kits from your starting supplies. Wire them to an active load such as your running mission computer. A working station battery also counts if you build one. HQ has no preinstalled station battery. Check in during wind while both produce power.
4. **Weather watch** needs a powered outdoor Weather Station within 100 m of the mission computer. Power a satellite dish on Titan and aim it at the Wayfarer, **120° horizontal and 40° vertical** (±2°). A small dish works. Wait for it to settle, then select **Check objective**. Leave the beam transfer off unless you want to work on the separate power assignment.
5. **The first harvest** finishes habitat setup. Grow switchgrass and keep one hay and one charcoal at the same time. You can plant early. Reserve one hay before you recycle any surplus. The starter biomass goes straight into the Arc Furnace.

Crews that already completed Weather watch keep credit. To hear Mercer, power a dish and aim it at the Wayfarer. A replacement works too.

**Power in reserve** normally follows your first survey, at mission 8. Charge a standard or large **Station Battery** to at least **90%** within 100 m of the mission computer. You can switch the battery off once charged. Select **Check objective** to see the best nearby charge if you fall short. APC cells, portable cells and rocket batteries do not count.

**Into bedrock** normally arrives at **mission 24**. Put a Deep Miner on dry ground beside the HQ approach at **X 16, Z 24**. The seam runs under Blackwater HQ and yields 60% cobalt and 40% nickel. The landing point at X 0, Z 0 is still iron. Confirm your location with a Deep Miner Cartridge or the crew map’s deep ore layer. Check in with a drill turning in the cobalt basin and a Centrifuge switched on anywhere on Titan. Either machine can use electricity or combustion. Previously active or completed drill assignments keep their place, and Knife Island rigs near X 720, Z 704 still qualify.

**Fresh water** is normally mission 20. After the first five assignments, the host checks the crew's combined surface reserves between missions. Below 2 L, Fresh water moves to the next slot. Your current job continues and the remaining missions keep their order.

- Start the mission, then make **2 L** of new water. Crush water ice from the asteroids, purify polluted water or synthesise water in a combustor. Steam from combustion counts toward production. Transferring the starting supply between tanks earns no production credit.
- Keep **2 L of liquid water** in bottles, canisters, tanks or pipe networks on Titan for check-in. The same two litres can meet both requirements. Condense steam before checking in. The crew keeps the water.

### Power for the Wayfarer

The ship that brought you to Titan has a damaged reactor. After the first **Check in**, open **Special** at a mission computer to send power for life support. This optional job uses no mission slot. Keep working on the story and contracts while you transmit.

1. Build a satellite dish within **100 m** of the computer. Switch it on and set the dish dials to **120° horizontal** and **40° vertical**. Each dial has a 2° tolerance.
2. Leave power for your base. Set the beam wattage on the dish and choose **Link nearest dish**. A medium dish at full power sends **7,500 W** and draws another **50 W** for itself. Leave headroom on the circuit and check your cable rating. A low setting works if you need to save power for air and heat.
3. Check the live readings and remaining time on **Special**. You can close the terminal. Turning the dish off, moving it off target, losing power or using it to contact traders interrupts transmission. It resumes when the linked dish is ready again. Use **Pause & unlink** to stop or change dishes. The ship keeps the charge across saves.

The Wayfarer needs **37.5 kWh**. A medium dish at full power takes **five hours** of transmission. Mercer calls at halfway and when the link closes. The crew earns **20,000 credits total** once, split among online crew through the normal mission payment system.

### Work through the campaign

The crew shares **300 assignments**. Choose **Start mission** to begin the next one. The display at the top of your visor follows the crew’s progress. Use **Pause assignment** to put an active job on hold before calling a rocket.

- **Station projects** count equipment in the condition specified by the assignment. For example, check both turbines while they are generating power. For crop missions, keep the plants alive and choose **Check objective** before harvesting.
- **Reserve checks** count supplies in storage within 100 m of the computer you use to check in. Keep the full quantity in that area. The crew keeps these supplies.
- **Surveys** return a single data chip to orbit. **Freight** sends the required metal from the orange crate. Both use a supply rocket.

### Survey a site

1. Take a **Titan Survey Beacon** to the marker. New printed and purchased units come with a charged battery. Follow the arrow until the visor reads **SITE REACHED**. At Beacon Point, find dry ground within 14 m of X 73, Z 35.
2. With the beacon in your active hand, click open ground or use precision placement (default **T**). Click to place the 1.12 m dish upright. Press the green **Start Scan** button on its front panel. The dish rotates and its lights turn cyan. The first scan takes 20 seconds. Leave a metre clear beside the base for the chip.
   - **Guard the site.** After day one, the signal attracts nearby hunters. Up to two Stalkers can approach shortly after recording starts and up to two more halfway through. Watch the visor for incoming waves. Survey waves stop adding hunters when six are alive across all sites. An assault warning or battle also suspends new waves.
   - **Pause Scan** or loss of power interrupts recording. Keep the beacon in place to resume. Moving it or swapping instruments can restart the recording. The same survey keeps its wave progress.
3. Watch the scan bar. It turns amber if recording pauses. When the chip drops, the arrow follows it even if it rolls downhill. Pick it up and keep the beacon for the next survey. Return to a mission computer and select **Call supply rocket**.
4. Put **only the chip issued for this survey** in the orange crate. Release the crate at the hatch, then select **Confirm shipment** at the computer.
5. If you lose the chip, cancel any inbound flight or recall the empty rocket first. Choose **Replace lost chip** and confirm **Void chip and rescan?** The old chip becomes invalid. Scan the site again.

### Call the supply rocket

- **Choose the site.** The computer is the default search centre. To move it, throw a **Titan Pickup Grenade** from your hand onto a dry surface within 100 m of the computer. Wait for it to settle and request the ship while you see orange smoke and a cyan laser. The nearest qualifying grenade guides mission and store flights. It burns out after 90 seconds. Earlier powered pickup beacons still work if there is no active grenade.
- **Request the rocket.** Select **Call supply rocket**. Within 100 m of the search centre, the pilot checks powered, idle trading pads first. A complete **3 × 3 pad** with a clear approach is large enough. Keep the power connector outside the landing area and avoid trading traffic until launch. The pilot checks idle unpowered pads next, then compares supported roofs and dry ground. During flash floods only elevated structures qualify.
- **Clear the approach.** Allow 6 × 6 m of level support and about 6.5 m of unobstructed width overhead. Finished frames and solid non-glass roof panels can support the ship. Keep people, loose objects and antennas clear. Watch the coordinates and 22-second countdown. The pilot checks again at touchdown. If the site floods or becomes obstructed, clear it and call again.
- **Change plans.** Choose **Cancel approach** while the rocket is inbound. Once it lands, unload everything and leave the empty crate at the hatch before choosing **Recall rocket**. Recall preserves the contract and its supply history.

### Choose crew contracts

- After checking in at the mission computer, select **Contracts**. The crew shares three slots. An active story mission leaves two open for extras. Pause the story or finish the campaign to take three extras. You can take several offers of the same kind.
- Every **two in-game days** a fresh list offers three ingot orders, three raw ore orders, three harvest orders and three surveys. Accepted jobs stay on the board. A released job stays claimed until the list refreshes.
- Select **Track** to bring a job to the crew HUD and request its rocket. Other survey dishes keep recording. Each survey needs its own chip. Wait for the current rocket to clear before switching or releasing work.
- **Track story** returns to a paused assignment. Complete or release one extra before resuming if all three slots are occupied.

### Ship supplies and recover excess

1. Remove the starter biomass from the orange crate. The first landing of each freight contract delivers up to four units.
2. Load **at least** the requested amount of each requested item directly into the crate. Whole and fractional stacks count. Remove unrelated items and release the crate at the hatch.
3. Select **Check manifest** if needed. When the bay lights turn green, choose **Confirm shipment** at the computer. The rocket takes the exact order. **Surplus drops under the rocket** on the pad, roof or ground. If there’s no safe spot to drop it, clear the area or remove the surplus and retry.

For **First consignment**, load 50 iron and 25 copper. The rocket takes 40 iron and 20 copper. Pick up 10 iron and 5 copper beneath it before the weather turns.

**Ship from a trading pad.** If the rocket landed on your pad, wire powered, unlocked vending machines to the pad’s data network. Select **Use vending stock**, then **Confirm and ship**. The crew must have access to the pad and machines. The rocket takes the crate contents first and draws only what is missing from vending machines. A new rocket’s starter biomass drops beneath the hatch. Shortages or unrelated crate items hold the shipment. Survey chips still go into the crate by hand.

| Early freight assignment | Required ingots | Crew credits |
| --- | --- | ---: |
| First consignment | 40 iron, 20 copper | 500 |
| Signal return | 30 silicon, 15 silver | 500 |
| Reinforce the hub | 60 steel, 20 nickel | 500 |
| Shield the lab | 45 lead, 15 gold | 600 |
| Pressure seals | 25 electrum, 80 steel | 788 |

### Collect pay and order supplies

**Contract rates.** All 300 story assignments and every open contract pay the crew at least **500 credits**. Surveys pay at least **600 credits**, including repeat visits. Higher payouts include a 50% increase for regular work or 75% for surveys. Shelter and computer check-in earn 500 credits each. The board shows the crew total before the split.

**Crew pay.** The server divides each reward among the crew online when the objective or shipment is accepted, including players listening only to storm reports. Leftover single credits rotate among accounts. Keep a credit card in your uniform or either hand. Robots can also place a card directly in a slot of their worn pack or jetpack. An absent or full card leaves the unpaid balance pending until a card has room.

**Orbital store.** Open **Missions → Store** in Story, Free or storms-only mode. Search **Blackwater** for specialist equipment or **Trader goods** for portable supplies. The store charges 20 times the highest trader price for each imported lot, rounded up to a multiple of 5 credits with a 50-credit minimum. Bulk gas transfers and transport services are unavailable.

1. **Fill the cart.** Add items from either list. Press **Ctrl+F** to search and use **↑ / ↓** to select a listing. The first addition uses the advertised quantity. Use **+ / −** to adjust by one. Each stack or complete package takes one of the **10 cargo slots**. Guns arrive empty, so include matching ammo or an Arc Cell.
2. **Review cart.** Type the exact number of rounds or other stackable units, check subtotals and remove unwanted items. The store rounds each line up once. For example, 17 rounds of .45 cost 102 credits at 60 credits per 10. Use **Clear cart** to start over. Closing the computer keeps your cart for the session.
3. **Request delivery.** Equip a funded card and confirm the displayed total within eight seconds. You can keep both hands occupied. Everyone shares one rocket. Wait for any active store or mission flight to finish before requesting another.
4. **Watch the landing site.** After you close the store, your visor shows the estimated arrival and coordinates, then the receipt. The pilot uses the [mission rocket’s landing priorities](#call-the-supply-rocket), starting with clear powered trading pads. The approach takes 22 seconds. Stay in the world with the same card equipped and enough credits until touchdown.
5. **Collect the green crate.** Payment happens when the rocket successfully delivers the crate. Check the receipt in the store. The ship waits five seconds and takes 14 seconds to depart. You can collect the crate after it leaves.

**If delivery fails.** A blocked landing or interrupted delivery costs nothing. Check the site, card and balance before trying again. Reloading a save before touchdown cancels the order.

### Blackwater equipment

- **Power the exotics.** The Arc Pistol costs **18,000 credits** and the Storm Carbine costs **42,000**. Both require a store-exclusive **Arc Cell** sold separately for **4,500 credits**. A full 180 kJ charge gives up to 300 pistol or 150 carbine shots before losses to the cold. Recharge it in a battery charger. Standard and wireless cells cannot fire either weapon.
- **Reload.** Drag one Arc Cell onto another to group up to five per slot. Each keeps its own charge. Open the group to take a single cell for charging. Carry spares loose in your worn pack or inside its Blackwater Ammo Box. Press **R** to swap in a better cell, or let an empty weapon reload automatically. The old cell returns to storage. You can still remove a standard battery left in an older gun.
- **Watch the lightning.** Each jump loses 20% damage. Only the first hit can receive the headshot bonus.

| Weapon | Charge per shot | Range | Hunter damage (body / head) | Extra hunters | Structure damage vs. handgun |
| --- | ---: | ---: | ---: | --- | ---: |
| Arc Pistol | 600 J | 42 m | 100 / 200 | Up to 2, within 8 m per jump | 4× |
| Storm Carbine | 1,200 J | 70 m | 150 / 300 | Up to 4, within 12 m per jump | 6× |

### Early base defences

Print these at the Security Printer or order them through the orbital store. To finish either kit, weld one iron sheet and fit one cable coil with wire cutters.

| Item | Iron | Copper | Silicon | Store | Power |
|---|---:|---:|---:|---:|---:|
| Shock Strip | 4 | 2 | 1 | 200 | 100 W |
| Guard Turret | 8 | 3 | 2 | 450 | 500 W |
| 25 Guard rounds | 4 | 1 | 0 | 30 | — |

Lay the two-metre strip across a choke point. Each crossing deals 10 damage and slows a ground hunter by 65% for two seconds. Aim the Guard down that approach. Its 90° arc extends 12 m. It fires four rounds per burst, then cools for four seconds. Load the four feeds above the switch with **Guard rounds**. Each holds 100 rounds for **400 total**. Carry spares in the Blackwater Ammo Box.

- **Cover the high and low approaches.** Guard Turrets and Arc Sentries can aim **60° down** and **85° up**. Place them near the roof edge so the floor and railings leave the lower approach visible.
- **Keep a clear line of fire.** A direct arc shot can injure a crewmate or damage a structure. Subsequent jumps target only hunters. Crew and solid cover block the jumps.
- **Defend a doorway.** Order the **Arc Sentry kit** for **6,800 credits**. Place the frame upright with a clear view of the approach. Weld **four steel sheets** with a welding torch, then use wire cutters to fit **four cable coils**. Connect a power line that can supply **500 W** and switch it on. The wired turret tracks exposed hunters within **32 m** and can fire once a second. It favors attackers and howlers, holds a target when threats are similar and checks for a visible head if the body is behind cover. Keep crew and structures clear of its barrel. Existing portable sentries have a **25 m** range and use 600 J per shot.
- **Protect your seals.** The **Armoured Hardsuit** comes in black with raised plates. It protects you without increasing maximum health. It reduces claw damage to your health by 35%. Its closed **Armoured Hardsuit Helmet** adds 15% for 50% total protection. Each piece halves bullet damage to the protected area and takes 40% of normal wear from bullets and claws.
- **Fit a reserve battery.** The armoured chest has **five filter slots and two battery slots**. Put the main cell in Life Support and the spare in Reserve Battery at the bottom right. The spare takes over if you remove the main cell or it runs out. Suit storage charges the main cell first, then the spare.
- **Give the armour time to repair.** The Armoured Hardsuit and Armoured Helmet each prevent punctures, even when worn separately. Existing punctures seal on load. Both pieces still take damage. Each recovers **5 percentage points of durability per Titan day**, even in storage, up to **100%**. Destroyed gear is lost.
- **Fly the Aurora IV.** Order this exotic plasma jetpack for **12,000 credits**. Its four rows give you **19 cargo slots and one propellant slot**. It arrives with a green canister containing **150 mol of nitrogen**. Equip it on your back, open the pack and use the two thrust buttons to step up or down. The illuminated bars show the setting. Your HUD shows the speed limit and burn rate. The stabilizer and replaceable tank work like the standard pack.

| Bars | Speed limit | Fuel per thrust pulse |
| --- | ---: | ---: |
| 1 | 14 m/s | 100% |
| 2 | 18 m/s | 112% |
| 3 | 22 m/s | 129% |
| 4 | 25 m/s | 150% |

The comparison uses the standard Hardsuit Jetpack at its default thrust setting. Wind, drag and height can reduce your actual speed.


- **Extend battery life.** The charged **XL Wireless Battery** holds four times as much energy as a large wireless cell and loses 80% less to the cold. Use a wireless transmitter to recharge it.

### Last watch

After the campaign, your crew can keep building, earn more credits or fly out one person at a time.

- **Browse contracts** opens the same two-day offer list. Finish or release jobs at your own pace. **Storm updates only** silences mission prompts for you while the crew continues.
- **Prepare crew flight**, then choose **Call return rocket**. Each player gets one one-way departure into open space above the landing site. Plan your route and take enough fuel to return. Keep the entire ascent path clear.
- **Check EVA gear.** Every passenger needs a working jetpack above critical propellant or charge. Wear a powered sealed suit with a closed helmet and working internals. Check for at least 16 kPa of breathing gas in the helmet and 100 kPa in the tank. Humans need oxygen and Zrilians need Volatiles. Robots need a battery above critical.
- **Board at the capsule.** Approach the landed capsule with an empty hand. Aim at the hatch or seat and hold **Get In** for half a second. Sitting starts an **8-second countdown**. Exit before ignition to cancel. The crew can recall an empty capsule. If you reload mid-countdown or the pad was blocked, clear the area, exit and board again.
- **Ride to orbit.** At ignition the seat locks and the bottom thruster lifts the capsule. After 48 seconds it stops in zero gravity, usually around Y 1,565. The seat unlocks there. Exit when ready. Everyone else stays on Titan and can choose **Request crew flight** for another passenger.

## Blackwater expedition

Open **Special** on a Story mission computer after the opening setup. The archive, dive, research and silo projects run alongside your assignments. They leave all three contract slots available.

### Recover the crew records

Choose **Archive → Enable recovery**. Carry a tablet in one hand and leave the other free. Get within 14 m of each land site to copy a chip, then hold the chip at the mission computer and select **Upload evidence**.

| File | Site | X | Z |
| --- | --- | ---: | ---: |
| Relay echo | Beacon Point | 73 | 35 |
| Ward seven | Blackwater HQ | 7 | 71 |
| Camera 04 | Gale Watch | −1129 | 841 |
| Pelagos | Submerged lab | See the dive panel | |

Select **Play recording** on Ward seven or Pelagos to hear Ellis. Safety warnings take priority. **Rewind camera** replays the reconstructed gate footage. Recover all four files to identify the nest network.

### Pelagos and the Manta One

In Story, finish the opening setup and choose **Special → Pelagos → Enable recovery** at the mission computer. Take a tablet. The dive panel gives the actual coordinates. Look near X 200, Z 440 at deck height Y 12. The lab can move by 32 m when a crew already occupies that spot.

The store sells a Pelagos Pressure Suit for 2,400 credits, a Floodlight Helmet for 1,400 and a Manta One for 4,200. Transfer your life support, air, filters and power before leaving shelter. The sealed pair reduces heat loss underwater. Switch on the helmet light to widen the beam.

Wear the Manta in your back slot. This single-diver wet sub leaves you exposed to the sea, so keep your suit sealed. Use the usual jetpack controls. The green canister fuels the thrusters. The white oxygen canister is a spare you can move to your suit. Keep samples in the cargo slots. A rechargeable battery powers the sonar and hydrophone. When the battery runs out, the gas drive can still get you home.

The sonar updates every two seconds with north at the top. Cyan marks submerged structures within 72 m. White marks the Pelagos fix and amber marks a mineral trace. Cobalt, uranium, gold and silver occur around the basin. The trace marks the geology even after a vein is exhausted. Listen for the long call of the choir ray and watch for the smaller lantern eels. Both are harmless.

Enter through the breached south wall. Take the **Pelagos Recorder** from the orange locker on the north wall. If the locker is gone, stay submerged within 6 m of it for 90 seconds with your tablet in one hand and the other free. Bring the recorder back in your inventory and choose **Upload recorder** to share the file with your crew.

### Bio lab

Story crews can share 30 permanent upgrades after the mission computer check-in. Existing studies carry over when you load an older world. You only need the lab to run a new study or make a biolight.

1. At the Electronics Printer, print **Kit (Blackwater Research Lab)** using 8 steel, 4 copper, 4 silicon and 2 gold. Print a **Plant Genetic Analyzer** too. Empty the analyzer before installation.
2. Place the lab within **100 m** of your mission computer. Use a screwdriver to install the analyzer and wire cutters to fit two cable coils. Supply **250 W** and switch the lab on.
3. Open **Missions → Special → Bio lab**. Pick a branch and select a study to see its effect and requirements. Hold the full sample in one hand and press **Study**. Only the listed amount is spent. You can start with 15 iron ore for faster printing or five harvested potatoes for faster growth.

#### Manufacturing, habitat, defense and fieldwork

Read each row from left to right. Buy rank I first. Rank II replaces its bonus. Each additional row in the branch opens after the first rank of the study above it, except where the table names a different prerequisite. All minerals listed here are raw ore. Use harvested crops for plant samples.

| Branch and study | Rank I | Rank II | Effect at I / II |
| --- | --- | --- | --- |
| Fabrication • Fast feed | 15 iron | 25 nickel | Print 20% / 40% faster |
| Fine cutting | 20 copper | 12 cobalt | Use 5% / 10% less material |
| Idle recovery | 20 silicon | 15 gold | Use 15% / 30% less energy per job |
| Habitat • Root culture | 5 potatoes | 8 soybeans | Grow 15% / 30% faster under suitable conditions |
| Blade pitch | 25 iron | 30 nickel | Generate 5% / 10% more wind power |
| Low light • needs Root culture I | 16 silicon | 18 silver | Generate 20% / 40% more surface solar power |
| Defense • Long watch | 15 copper | 20 gold | Extend wired turret range by 25% / 50% |
| Overdrive | 20 lead | 15 cobalt | Increase Guard and Arc sentry damage by 20% / 40% |
| Quick change • needs Long watch I | 20 iron | 18 nickel | Shorten reloads and Arc Cell swaps by 10% / 20% |
| Fieldwork • Cartography | 10 silicon | 15 silver | Reveal the crew chart within 50 / 60 m |
| Clean cut | 5 wheat | 10 soybeans | Harvest 1 / 2 more organic material per hunter |
| Repair mesh • needs Cartography I | 25 copper | 18 cobalt | Repair 7.5% / 10% armoured suit and helmet durability daily |

#### Xenobiology

Use the grinder on fallen hunters for Alien Organic Material. The original six studies have the same costs.

| Study | Material | Effect |
| --- | ---: | --- |
| Alien physiology | 5 | Injectors revive at 75% health. |
| Chitin plating | 12 | Suits reduce claw damage by an additional 25%. |
| Bioluminescence | 6 | Spend one more unit per 15-minute green light. Keep your other hand free. |
| Regenerative tissue | 18 | Bandages restore 40% of maximum health. Study physiology first. |
| Hunter senses | 15 | Any helmet can detect hunters within 85 m. |
| Queen tissue | 30 | Arc weapons draw 25% less power. Solve the case and hold a Hive Heart in your other hand. You keep the heart. |

### Operation Blackout

- Open Special → Blackout at the mission computer. Reach story assignment 60 and complete the Archive case. This optional project uses no contract slot and follows the crew even while they track other missions.
- Place two Seismic Sensors at least 12 m apart and within 100 m of the computer. Each kit costs 150 credits. Finish each with one iron sheet and one cable, supply 50 W and switch it on. Select Triangulate.
- Carry a Titan Survey Beacon to the marked nest. Start it on dry ground within 24 m. Keep a defender within 45 m for 45 seconds. Two calls draw hunters, subject to terrain, first-day protection and the live population limit.
- Confirm the target with a powered satellite dish aimed at 120° horizontal, 40° vertical, within 2°. Existing weather receivers count.
- Buy a Blackout Silo Kit for 2,750 credits. Reserve three vertical grid cells under clear sky, within 100 m of the computer and at least 60 m from the target. Weld six steel sheets and finish with four cables. Wire 2 kW to the floor socket and switch it on. Link the nearest eligible silo from the computer.
- Hold four steel sheets in one hand to fabricate the payload. Allow a minute to charge. Choose Begin defence when ready and defend the tower for three minutes through six hunter calls. Lost power or an absent defender pauses the operation. A dismantled silo requires a new link and fresh payload.
- Authorize the launch at the computer. Doors, warning lights, launch cloud, missile and nest collapse follow the server clock. The effect targets only a fixed alien nest. It cannot damage player structures or terrain.
- Walk within 6 m of Ground Zero for a Hive Heart and a 5,000-credit crew award. Leave a free hand or collect the item by your feet. Keep it for Queen tissue research in Bio lab.
- Repeat for three sectors in order. Relay Spur, West Notch and Broken Cape each suppress new ordinary pack placements within 185 m of the sector centre in three of four encounter windows. Scripted assaults and existing hunters remain. The result persists after changing contracts, reconnecting or restarting.
- The tower reserves 2 kW whenever switched on. Switch it off between operations.

## Mining on Titan and in orbit

### Charcoal without coal

- **Find the Blackwater seed package.** In Expedition, open the green hydroponics crate. In Stranded, open **Grow Light, Seeds and Biomass** in the yellow survival crate. Put the starter biomass straight into the Arc Furnace. One biomass yields one charcoal.
- **Recover fuel from a hunt.** Send Alien Organic Material through the Recycler and Centrifuge. Each unit yields one biomass. A powered Arc Furnace, a Furnace or an Advanced Furnace can turn each biomass into one charcoal. For either pressure furnace, aim above 580 K and 100 kPa.
- **Grow the next batch indoors.** Start a tray of switchgrass with water, a grow light and a dark period. Aim for 20–40 °C and 50–100 kPa in the greenhouse. Keep the methane atmosphere out. Meter CO₂ from the supplied greenhouse bottle into the growing room. Separate that room from the crew quarters.
- **Harvest hay.** Leave the perennial plant in its tray to regrow. Set one hay aside for the mission. Process the rest in a Recycler, separate the resulting slag in a Centrifuge and run the biomass through the Arc Furnace. Printing both processing kits at the Autolathe costs 40 iron and 15 copper in total.
- **Keep a reserve.** Save some switchgrass seeds from the starting package. The five seed packets in the HQ nursery are food crops. Respawning never replenishes the starter supplies or lockers.

| Arrival | Seeds | Starting biomass | Growing equipment |
| --- | --- | --- | --- |
| Expedition | 10 switchgrass, 3 wheat | 8 | 10 trays, a grow light, packaged water and 8 MPa CO₂ |
| Stranded | 3 switchgrass, 3 potato | 4 | 2 trays, a grow light, 12 L water and 8 MPa CO₂ |

- The packaged **Greenhouse CO₂** is a standard 64 L gas canister filled with 210.06 mol at 20 °C. Keep it warm. The pressure changes with temperature.
- The Expedition lander’s orange electrical crate holds three upright wind turbine kits, a Weather Station, a Security Printer kit, a small charger, two full large cells, two area power controllers, 50 cable coils and a portable generator package. Bring the turbines to HQ. The lander carries no solar panel kits.
- Open the portable scrubber package in the red survival crate for a scrubber, a charged battery and one filter each for methane and hydrogen. Zrilians should keep the methane filter away from their breathing circuit.

The Expedition lander carries seven crates including trading supplies. It carries two oxygen tanks, a water tank and a red insulated fuel tank. The fuel tank starts with two parts hydrogen to one part oxygen at **8 MPa at 20 °C**. Its pressure drops as it cools. Look in the green crate for two stacks of switchgrass. One is inside the seed package with the wheat.

**Blackwater HQ hydroponics room.** Walk east from the watch bridge through the open passage and follow the aisle past the six dead crops. On new worlds the two green lockers hold five packets in total, one per variety. Reloading never restocks them.

- **BW / Seed reserve A** contains potato, soybean and wheat.
- **BW / Seed reserve B** contains corn and tomato.

The six trays sit in two rows of three under the broken south-wall grow light. Insulated elbows connect both rows to one water line. Clear the dead plants, replace the lamp and restore power to the gas sensor and air return. Seal the passage or bridge, then pressurize and warm the room before fitting a water canister to the blue holder at the east end. The holder starts empty.

In the yellow Stranded crate, open the power package for two upright wind turbine kits, a small charger, a full cell and an area power controller. Look in **Hatch and Irrigation Supplies** for the short stack of 10 steel sheets, a liquid utility kit and four liquid pipes. Keep the canisters packaged until the shelter is warm.

### Mineral distribution

| Location | Resources |
| --- | --- |
| Surface veins | Iron, copper, gold, silicon, silver, nickel, lead and Volatiles |
| Underground veins | Iron, uranium, copper, gold and silicon |
| Deep miners | A different set of metals in each of the four basins |
| Asteroid surfaces | Water ice, Oxite, Nitrice and Volatiles on every asteroid, plus five other ice varieties per rock |
| Asteroid deep miners | Three ice choices per asteroid, listed in the [orbital survey](OrbitalSurvey.md), plus the local dirty ore mix |

The 48 asteroids share 69 ice varieties, including pure ozone and mixed space ice. There is no planetary coal vein. The two Titan maps use Vulcan’s surface and underground ore densities. Local terrain affects the number of veins you find.

In an older save, a partially mined planetary Oxite vein now gives Volatiles. Previously collected supplies stay in your inventory. Existing excavations do not reset.

### Planning a deep-mining outpost

Each metal comes from **one basin only** when using planetary deep miners. To supply all nine metals this way, establish drilling sites in all four basins. Both deep miner types follow the same regional rules. Increasing the depth of a shaft does not change the basin.

| Basin | Where to survey | Fresh dirty ore mix |
| --- | --- | --- |
| Iron | Central strip around Kraken Landing | 70% iron, 30% silicon |
| Sulphide | West, around Amber Ridge and Gale Watch | 70% copper, 30% silver |
| Dense | Eastern lowlands, south of Knife Island | 70% lead, 26% gold, 4% uranium |
| Cobalt | Blackwater HQ and its approach at X 16, Z 24, plus Knife Island | 60% cobalt, 40% nickel |

Open **Deep mining basins** on the [field chart](Field-chart.html) to see the boundaries. Select a location to read its basin. Confirm the site with the Deep Miner Cartridge before hauling out power equipment. Keep output from different sites in separate stacks if you want to see each local mix. Combining dirty ore blends its composition.

### Surveying a drilling site

1. Fit a **Rocket Surface Scanner Head** to a powered **Rocket Scanner**. Put the scanner, avionics and **Logic Rocket Downlink** on the same rocket data network.
2. Connect the ground **Logic Uplink** to the downlink. Connect the uplink and a computer with a **Map Motherboard** to the same ground data network. Power them on and clear any errors.
3. Hold the rocket at **Kraken Mare Orbit** (entry node 10) and select **Surface Scan**. Leave the scanner running. On the computer, choose **Toggle Deep Minables** and click a revealed cell to read the basin and its ore mix. Black cells stay unknown until scanned. Discovery progress belongs to each receiving motherboard.
4. At the site, hold a powered tablet with **Cartridge (Deep Miner)** in your active hand. Stand where the drill will go and compare the X and Z coordinates with the map. On a boundary, check the miner panel at the final placement. A few steps can move you into the next basin.

**If the map stays black**, check the head type, the rocket’s orbit, the data link and power at both ends. A regular **Rocket Scanner Head** is for discovery and survey of remote sites such as the E Ring Debris field. Those missions have their own deposits.

### Finding nearby ore

- **Cartridge (Ore Scanner)**, **Cartridge (Ore Scanner Color)** and glasses fitted with a **Sensor Processing Unit (Ore Scanner)** locate nearby physical veins. A copper vein can sit above an iron deep-mining basin.
- **Ore Detector** signals the nearest active node of the selected type. Its standard modes do not include uranium. For underground uranium, use the vein scanners. AIMEE’s `MineablesInVicinity` counts active ore within the robot’s search area and mining depth.
- **In orbit**, the GPS and Tracker show a nearby asteroid or open orbit. Use the deep-miner cartridge on solid rock to see its core mix and three possible ice drops. Nearby vein scanners use standard ice categories. Aim at a vein for its specific ice name and survey number, where available. See the [orbital survey](OrbitalSurvey.md) for approach coordinates.

## Blackwater HQ

**Crew shelter.** Mercer calls after your landing capsule opens. Repair Blackwater at X 7, Z 71 or build elsewhere. One sealed cell can qualify. The check excludes open spaces, flooded rooms and rocket cabins. For organic crew, keep total pressure between 20 and about 608 kPa and combined toxins at or below 1 kPa. Each species present on the surface needs its own suitable quarters.

| Surface crew | Shelter requirement | Temperature | Nitrous oxide limit |
| --- | --- | --- | --- |
| Humans | At least 16 kPa oxygen. Methane counts as a toxin. | −10 to 50 °C | 5 kPa |
| Zrilians | At least 16 kPa methane (volatiles) | −20 to 80 °C | 16 kPa |
| Robots alone | Powered battery charger in a sealed, dry room | No temperature check | No gas check |

Robots can share the living quarters of organic crewmates. Keep human and Zrilian air systems separate.

**Mission computer** follows the shelter objective. Install the board in a powered computer, switch it on, unlock it and click **Missions** on the screen. Choose **Check in**, then **Start mission** for **Restore the grid**.

**Mission display.** Look near the top of the screen for your assignment and next step. The display uses the host's readings even when helper hints are off. Shift + F7 switches between Story and storm updates only. Completed objectives stay in the world save. Existing bases keep their current layout.

**Suit radio.** Calls are local to each surface player. Leaving for orbit silences the receiver, including during a call. The five-minute warning uses the weather station forecast. Late listeners hear a shorter alert while at least ten seconds remain. The caption gives the incoming bearing. For a cyclone, the bearing points towards the moving funnel. The all-clear waits for the whole front to pass. Each client can set Radio → Volume from 0 to 1 and Radio → ShowDirections in the mod configuration.

**Repair the sea gate.** The south ladder reaches below low tide. Both doors are intact. New HQs have an Advanced Airlock Control board already installed under the console glass.

- Open the orange entry locker for the crowbar, replacement active vent, two gas pipe kits and data disk. The yellow locker holds heavy cable, insulated liquid pipe kits, steel sheets and a drain.
- Scrap the destroyed active vent on the east wall of the lock. Fit the replacement facing the chamber with its gas port down and power port up.
- Replace the burst straight pipe just outside each side wall. Trace the blue line to the passive vent above the hab bunk and the orange line to the passive vent behind the entry lockers. Keep the lines separate.
- Replace three burnt cable sections on each side and connect your own power source. Six lengths of heavy cable in the yellow locker cover both runs. The old turbines are gone.
- Seal the hab. Use a screwdriver on the console to configure the chamber sensor, doors and active vents. Select the exterior door and vent first, then the interior pair. Set pressures to match the deck and hab before cycling.

**Follow the service bridge.** Walk north along X 5. The 38 m bridge runs from Z 20 to Z 58. Rescue ladders at Z 43 and 55 flank the gap from Z 46 to 52. Scrap the wrecked steel at each end before rebuilding. Worlds created before 0.5.5 keep their original structures at X −95, Z 269 and any existing bridge.

**Salvage the deck.** Scrap the twisted frames to clear building space. There are 25 wrecked bays in the main structure and four around the platform. The intact Kraken Lightning Rod on the mast protects the tower even without power. Its output is available for a strike collector. There’s no weather tablet at HQ. Bring your own forecast equipment.

**Repair the refuge.** The four-bay shelter inside the airlock has one opening in its north wall. Recover an iron wall kit and sheet from the watch bridge. Check that the room registers as sealed before pumping. The west wing holds the bunks and mess. The north watch bridge leads east to the nursery.

**Move the crew’s remains.** Look for **BW07 / Ellis** in the west bunk and **BW09 / Park** in a chair at the mess table. Interact with the furniture using an empty active hand to retrieve a skull. Hold the named skull in your active hand and interact with a vacant chair or single bed to place it. The bones follow the skull and also appear when it rests on a level surface. In 0.5.7 the skeletons are 20% shorter in beds, chairs and on the floor. Existing saves pick up the change automatically.

The service pipes are on the north apron. Complete the span, connect a Passive Liquid Inlet below the liquid surface and power the pump. Check the direction of flow before you open the line.

## The sea and the atmosphere

**Seabed mining** • Look for outcrops along the submerged slopes. Other seams lie 2–4 m below the original floor where the rock is thick enough. The same shore and shelf minerals are available in older saves after reloading. Storms leave underwater digs alone.

**Flying over Kraken Mare** • The jetpack height limit follows the local methane surface as the tide rises and falls. Hold thrust underwater to travel faster or climb toward the surface. The pack reduces drag in the direction of thrust through 6 m/s. Normal drag returns gradually by 10 m/s. Let go and the usual slow sink resumes. Solid decks and higher terrain still count. Dry lowlands and tunnels keep their ordinary flight limits.

**Diving** • Keep the suit and helmet sealed. If your torso is exposed in the methane, you take cold damage. An exposed head underwater gets no breathable oxygen. You take oxygen, toxic and cold damage together. Get your head above the liquid, restore your air supply and get warm. In a flooded room the liquid has to reach your head to stop you breathing.

**Collecting methane** • Surface air stays gaseous, even in a cold room. Use a submerged intake, collect precipitation through a drain or process gas in sealed equipment. Opening a submerged passage can still flood a room with liquid methane. Sealed rooms keep their existing liquid. Methane and hydrogen spilled onto exposed land or roofs dissipate, so use enclosed storage.

The ocean follows the connected Kraken Mare basin. Low ground behind a ridge can stay dry. Opening a submerged passage lets the sea advance through the channel. The shore and open channels use the ocean surface. Only a breached room connected to the sea fills with simulated methane. Repair the breach, then pump out the trapped liquid. Floors, walls and doors still have to withstand the pressure difference.

New maps have a mean sea surface at Y 40. The deep basin at X −1846.5, Z 583.5 measures 37.53 m at mean tide, about 22.87 kPa of additional pressure. The seabed slopes steeply under the new headquarters. The northern piles reach deeper water than the entrance. Bedrock under dry land is an additional 20 m below the terrain.

Underwater visibility fades gradually with depth. The fog range starts around 52 m just below the surface and approaches 9 m at depth. Bring a light for deep dives.

The external pressure reading increases by about 0.61 kPa per metre below the current surface. At 10 m depth add 6.09 kPa to the air pressure. The suit keeps its own internal pressure when sealed. A submerged intake draws liquid methane. Gas vents cannot harvest outside air through the sea. Players and loose gear sink slowly in methane, so keep enough propellant to climb out.

## Forecast and controls

### The Long Night

Every 4–6 Titan days after the first landing, a cloud bank cuts off sunlight for 18 in-game hours. At the default day length, that lasts 15 minutes. A working weather link gives five minutes of warning. Point a powered dish at Wayfarer, 120° horizontal and 40° vertical. Story crews need to reach Weather Watch first.

Charge your reserves and light the perimeter. Solar output drops to zero at the peak, exposed suits use more battery power and the radio fades in and out. Captions still work. Hunters favor pursuit and can return sooner. Ordinary storms can overlap the darkness, so check both countdowns.

The crew shares **5,000 credits** at dawn. Be alive and on Titan when the darkness arrives and when it lifts, in the same character. A respawn loses that share. Unpaid credits wait for space on your card.

**Mercer’s radio** unlocks storm warnings and all-clears when the crew completes Weather watch. Free crews can tune in immediately with a powered dish. Keep any satellite dish on Titan aimed at **120° horizontal, 40° vertical**. A small dish draws 10 W at idle. If the link drops, check power and both dials. Reception returns automatically once the dish settles, even after you pack it up and rebuild it. There’s no repeat assignment or payment.

Watch the horizon or read the compass heading on a powered Weather Station. Storm towers appear five minutes before arrival. The cloud bank and rain shafts stay visible during the storm and fade after the all-clear. A working dish gives you the final 30-second countdown. The active hazard remains visible even if reception fails. The forecast pauses with the world.

The host shares the same forecast across the map. **Active** means a storm is in progress somewhere on Titan. For local conditions, check the funnel bearing, distance and local wind at your weather station. A cyclone can miss your site completely.

### Storm categories

Read the category on the storm banner or a powered Weather Station. A linked dish also shows the category on the mission computer and in Mercer’s forecast captions. Categories are a gameplay scale for Titan. The storm name tells you what hazards to expect.

| Category | Small turbine limit | Large turbine limit |
| --- | ---: | ---: |
| 1 | 1 kW | 20 kW |
| 2 | 1.5 kW | 30 kW |
| 3 | 2 kW | 40 kW |
| 4 | 3 kW | 60 kW |
| 5 | 5 kW | 100 kW |

These are limits per exposed turbine. The extra power starts above 2.5 m/s of local wind and reaches the limit at 9.5 m/s. A shower can fall short, and the wind can stop entirely during an inversion or squall lull. Check the load on each cable before connecting a bank of turbines. An overloaded circuit can still fail.

**Category 5** comes once in every 48 scheduled fronts, with at least 15 other fronts between events. Watch for severe squalls, snowfall, dust walls, monsoons and megastorms. Put gear under cover and brace your base before the gusts arrive. During a double squall, stay inside through the lull. The second band hits harder.

- Exposed walls and other shell pieces can take up to 35% wear in one continuous event. Exposed equipment, including turbines, pipes and ordinary wiring, can take up to 45%. Loose gear also takes damage.
- Direct Category 5 wear stops at 80% total damage. It leaves already worse damage alone. It cannot break a device, rupture a tank, empty a crate or delete a stack. Other hazards, including attacks, keep their usual effects.
- Miller’s wave protections apply. Solid steel and concrete frames, reinforced airtight shells, protected doors and properly braced panels resist the wind. Heavy cables and ordinary runs backed along their full length by sealed frames are protected. Shelter equipment behind intact barriers or inside sealed rooms.

### Storm hazards

**Plan for the next front.** At least three full in-game days pass between a storm’s all-clear and the next approach of that same type. A different type can arrive sooner. The host’s day length sets the interval. Times below assume the default 20-minute day.

**Keep a spare battery warm.** Exposed suits and hardsuits use extra power during storms. A standard large cell can lose up to another 4.1 percentage points per minute in methane snow and 6.75 in an electrical superstorm. The extra draw stops at 15% charge, under shelter or in a direct funnel hit. Ordinary life support keeps drawing power.

| Front | Watch for | Prepare |
| --- | --- | --- |
| Red lightning | The first storm starts 10 min 40 s to 13 min 20 s after a fresh start. It lasts 228 s. | Install a rod. A surge can switch off an exposed powered device. Check its On setting after the storm. |
| Electrical superstorm | Every second electrical front. A two-minute blizzard with 30 red discharges and gusts near 24 m/s. The first arrives between 70 min 40 s and 73 min 20 s of world time. | Seek cover before the cold front arrives. Outdoor cooling reaches 8 °C by day and bottoms out at −189.4 °C. | 
| Inversion | Cold, dense haze and a wind collapse lasting up to 260 s | Shed loads before wind fails. |
| Double squall | A quiet eye within a 365 s front, then the stronger gusts | Stay sheltered until the sensor clears. |
| Convective shower | An isolated bright cloud and a short, narrow rain shaft lasting 85 s | Open a methane collection line in the rain path. |
| Methane monsoon | A low orange gust front followed by dense methane rain during a 265 s passage | Cover sensitive equipment before the dust arrives. |
| Methane megastorm | Towering dark clouds, a leading dust wall and a downpour lasting much of a 390 s passage | Collect extra runoff in low spots. Leave room in your tanks after the rain stops. |
| Equinox windstorm | Streaks, descending gusts up to 10 m/s and blowing sediment for 330 s | Stow loose items and protect excavations. Exposed stacks are lost. |
| Polar cyclone | A twisting tornado under a low cloud base, with swirling dust on land and spray at sea | The centre is dangerous. Get under cover, secure loose gear and check turbine circuit capacity. |
| Methane snow | Drifting crystals for 5 min 10 s, gusts near 20 m/s and cooling of up to 7.2 °C, down to −189.4 °C. Ground cover recedes after the storm. | Shelter from the wind. Exposed liquid inlets can collect methane from snowfall and runoff. |
| Organic dust | A rolling orange wall, high winds, poor visibility and very low solar output for 295 s | Mark the route home and carry a spare battery. |

### Cyclone passage

A polar cyclone lasts **10 in-game hours** from arrival to departure across the map. At the default 20-minute day length, that takes **8 min 20 s** of unpaused play. The five-minute warning comes first. The host’s day length determines the duration even on custom servers. The route depends on the world seed and event number. A base can take one glancing hit, pass through the funnel or see the storm pass in the distance.

- **Take cover early.** The wind starts pulling you inward through the spray or dust, up to about 155 m from the centre near the ground. The funnel spins you upward and then throws you clear. You can rise more than 200 m in open air. Jetpack thrust weakens and automatic braking pauses while you are caught. Keep propellant for the descent. Loose gear can fly too.
- **Protect yourself.** Debris hits you and your suit as you enter the funnel. It can hit again five times a second. The heaviest debris stays close to the pickup point. Even a new suit cannot prevent all injuries. Get inside a sealed room.
- **Protect the base.** Outside the funnel, exposed suits can take wear above 15 m/s. Exposed structures and equipment can take wear above 12 m/s. Miller’s wave protections apply to the eligible parts, including bracing, reinforced shells, closed roller covers and critical doors. Direct cyclone wear does not delete devices, empty lockers or destroy panels and turbines.
- **Prepare the grid.** Working, exposed turbines can produce power while damaged. A polar cyclone is Category 4. Near the funnel a small turbine can offer 3 kW and a large one 60 kW. Actual draw depends on demand. Peak winds extend through the centre.

### Sediment and runoff

**Roof excavations you want to keep open.** All ten storms that boost turbine output gradually refill exposed dry ground where wind exceeds **2.5 m/s**. You do not need a turbine nearby. A cyclone fills cuts along its wind path. Both bands of a double squall can fill cuts, with a pause in the calm interval. Warnings and inversions leave the ground alone.

Wind restores the original ground level a little at a time, so a large excavation may take several storms to fill. It leaves at least four metres around players, reserves an exit route and skips protected structures, loose gear, ore, roofed cuts, sealed pockets and the seabed. Restored soil stays in the save. Mined ore does not grow back.

**Stow loose gear before any storm.** Category 1–4 storms can finish off damaged gear and rupture pressurised tanks. Carry it, put it in storage or move it under a solid roof. An upwind wall alone won’t keep it safe. In the last five seconds of equinox winds, even a freshly dropped stack of 500 iron can disappear in one go.

**Unload the lander.** Once the hatch is open and the seat is empty, a landing capsule takes 2.5 times the wear of loose gear. Mk II supply landers wear at the same rate. Ejected doors take five times the wear. A fully exposed door can disappear in the first red lightning storm. A hull left out through that storm and the next snowfall can break apart. Occupied capsules, active extraction flights and the mission shipping crate are protected.

**Salvage spilled supplies.** When a storm breaks a lander or crate, it drops its cargo. The storm skips those drops for the rest of the event in the current session. Bring them inside before the next storm or before reloading the world.

**Close lightning.** A strike within 55 m briefly shakes the camera, even if a rod intercepted it. The effect fades with distance and ends within 0.7 seconds. Distant flashes and thunder leave the camera steady.

During a megastorm, temporary methane runoff follows the terrain and can pool up to 22 cm deep. Exposed Passive Liquid Inlets close to the ground can collect up to an extra 0.25 L per tick. The visible flow covers a 25 m radius around each observer. These channels recede after the storm without cutting permanent rivers, filling rooms or placing individual liquid cells on frames.

**Lightning protection.** Print the Kraken Lightning Rod kit on the Autolathe for 2 g of steel. Mount it upright, weld on eight steel sheets and finish with a screwdriver and ten cable coils. Keep the tip above the sea with clear sky overhead. The rod protects a 25 m horizontal radius without power. Riding in a seat, standing under cover or staying inside also reduces exposure.

Direct hits apply **200 stun** and damage a destructible suit by **20% of its maximum durability**. A damaged suit can break. There is no direct body damage. There is a 90 s protection interval between player hits. Check your battery after a strike. High points attract more bolts. A spark can ignite a combustible mix near a vent. A wired rod can supply five one-second 5 kW pulses per circuit per storm. Protection continues after the fifth pulse. The display option **ReduceFlashes** dims the forks and removes their pulsed illumination.

**Pop-up Overflow.** Select it from the normal liquid pipe kit. Fit the green cap facing open space. It relieves liquid above 95% fill and vents gas above 1 MPa. A flooded or pressurized outlet can limit flow. Route spills away from living spaces. Use insulation and monitor pressure too.

**Fuel intake.** Use a Passive Liquid Inlet in the ocean below the low water mark, preferably below Y 39.5 on the new map (Y 19.5 in a legacy save). A pressurized line can stop the flow. The open sea is modelled as a reservoir. The breach simulation uses local liquid cells, with a bounded search of up to 4,096 reached grid cells per update for performance. Very large excavations and narrow channels below grid resolution may fill incompletely.

### IC10

Read a powered surface Weather Station. [StormWatch.ic10](Examples/StormWatch.ic10) uses d0 for the station, d1 for a warning lamp and d2 for an optional pump. It disables that pump during a warning, the active front and a missing-sensor fault. Check that the pump can safely stop before connecting it.

| Field | Meaning |
| --- | --- |
| Mode | 0 clear, 1 within 300 s of arrival, 2 active |
| Time | Seconds to arrival, switching to seconds remaining during the event |
| Output | 1 during warning or active weather, 0 otherwise |
| Horizontal | Local forecast wind speed in m/s |
| Vertical | Lake height in metres above map datum |
| NextWeatherEventTime | Seconds to start, zero during the front |
| NextWeatherHash | IC10 HASH of KrakenRedLightning, KrakenInversion, KrakenSquall, KrakenRain, KrakenMethaneSnow, KrakenDust, KrakenSuperstorm, KrakenShower, KrakenMegastorm, KrakenEquinox or KrakenCyclone |

## What came from the measurements

- **Gravity** is 1.354293 m/s² from GM divided by mean radius squared, using [JPL satellite parameters](https://ssd.jpl.nasa.gov/sats/phys_par/sep.html). Stationeers uses the negative value for downward acceleration. The playable body uses the game's Saturn system and a 15.945-day rotation. Game time remains accelerated.
- **Air** uses [Huygens readings](https://www.nature.com/articles/nature04314) as a reference and the upper end of the surface [GCMS methane measurements](https://ntrs.nasa.gov/citations/20110008599). The game mix is 94.2% nitrogen, 5.65% methane, 0.1499% gaseous hydrogen and 0.0001% helium as a trace noble gas. It has no breathable oxygen. The day and night targets are −180 and −189 °C, about 146 and 132 kPa respectively. This wider swing is a gameplay choice. The in-game methane freezing point is approximately −191.6 °C.
- **Light and liquid** draw on [NASA’s Titan Explorer study](https://ntrs.nasa.gov/api/citations/20050212185/downloads/20050212185.pdf#page=90) and [Cassini’s northern seas](https://science.nasa.gov/resource/flying-over-an-extraterrestrial-land-of-lakes/). The game supplies distance-dependent irradiance. Haze transmits at most 10% of the surface panels’ normal output. The real sea contains multiple hydrocarbons. Here the pumps deliver pure methane for the game’s liquid engines.
- **Weather** uses a 25 cm tidal amplitude, with up to 65 cm of extra surge during a double squall, megastorm or cyclone. Winds can reach about 24 m/s. Weather frequency and season length are compressed for gameplay. The polar cyclone, extreme updrafts, turbine overdrive, sea surges, ground snow and the enlarged Saturn are artistic choices. The visible snow coats terrain only. Exposed liquid inlets collect precipitation directly. The weather system creates no individual piles or puddles on frames.
- **Artistic choices** include the occasional visible Saturn, the red electrical storms, the ruins, the mineral distribution, the low-orbit asteroid belt and its walking gravity. [Cassini’s radio search](https://space.physics.uiowa.edu/~dag/publications/2020_Nondetection_of_Radio_Emissions_From_Titan_Lightning_by_Cassini_RPWS_JGR.pdf) found no confirmed Titan lightning. The world thumbnail is concept art.
