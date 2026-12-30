# Titan — Kraken Mare 0.5.35

**[Play on Steam Workshop](https://steamcommunity.com/sharedfiles/filedetails/?id=3864662356) · [Read the player guide](Mod/Field-guide.md) · [Report a bug](https://github.com/nickcapretta4737-beep/TitanKrakenMare/issues)**

Blackwater HQ has gone silent. Cross a broken bridge over Titan's methane sea, make a room safe to breathe in and get the power back before the hunters arrive. Choose Story for 300 assignments or Free to pick your landing site and set your own goals.

Install BepInEx 5 and StationeersLaunchPad on the server and each client. Subscribe on Steam, enable Titan in LaunchPad, then select **New World → Titan — Kraken Mare**. Keep the host and clients on the same version.

Open the **Blackwater Field Guide** with the shortcut under the Stationpedia hint. It defaults to **F6** and checks the game's bindings for conflicts. On Titan, the book covers seven chapters in Story and Free. Select the illustrations to pause or resume them.

Story crews can research 30 shared upgrades. Print a Blackwater Research Lab kit and Plant Genetic Analyzer at the Electronics Printer. [Assembly and study costs](Mod/Field-guide.md#bio-lab) include paths for miners and growers. The original six studies carry forward in older worlds.

Jump to [your first day](Mod/Field-guide.md#first-descent), [shots to kill](Mod/Field-guide.md#shots-to-kill), [missions](Mod/Field-guide.md#mission-control), [mining](Mod/Field-guide.md#mining-on-titan-and-in-orbit), [storm forecasts](Mod/Field-guide.md#forecast-and-controls) or [build instructions](#build-and-check).

## Starts and survival

- [Storm categories](Mod/Field-guide.md#storm-categories) set turbine output limits. Category 5 is rare and damages exposed gear and structures without breaking them.
- Blackwater sells the [Aurora Flow Uniform](Mod/Field-guide.md#aurora-flow-uniform) for 8,500 credits. It includes cooling, a toilet and two liquid canisters. The crew map stays closed while typing and using Construction Swarm.
- Press [M for the crew map](Mod/Field-guide.md#crew-map). The orbital store unlocks deep scanning for 2,500 credits per world. The cobalt drill objective normally comes at mission 24. Try the shore beside HQ at X 16, Z 24.
- In an Armoured Helmet, **U** switches lenses and **Y** shows repair targets. See [Blackwater expedition](Mod/Field-guide.md#blackwater-expedition) for the Archive, Pelagos, Bio lab and Operation Blackout. Prepare for [the Long Night](Mod/Field-guide.md#the-long-night) every 4–6 days.
- Right-click for 1.35× iron sights on five guns or the sniper’s 5× scope. The rifle hides the hip dot and restores thin crosshairs with gentle sway while scoped. Use matching host and client versions.
- The angle grinder fills an existing stack of Alien Organic Material in either hand up to 50.
- Weather watch unlocks storm calls from the Wayfarer. Keep a powered dish aimed at 120° horizontal and 40° vertical. Free crews can use the same receiver without story objectives.
- [Power for the Wayfarer](Mod/Field-guide.md#power-for-the-wayfarer) opens at the first mission computer check-in. Send 37.5 kWh through a satellite dish for a 20,000-credit crew award. It runs alongside the campaign.
- Print two Silicone Bandages for one silicon at a Tier One Tool Printer. They stack to five. Hold secondary use for 1.5 seconds with a bandage in either active hand to restore up to 25 health.
- Hunters track noise, use extended access bridges and break off failed attacks. Both turrets aim 60° down and 85° up. Mercer has 78 new recordings, including alternate warnings for all 11 storms.
- Occupied bases can face a mixed assault every 5–8 days. Starting defenders who survive within 100 m of the site split 2,000 credits for clearing the assault within five minutes. Victory grants a day without roaming packs. See the [field guide](Mod/Field-guide.md#base-assaults).
- Reload the world to find exposed and buried ore under the sea. Supply 500 W to the Guard Turret and 100 W to the Shock Strip.
- Print the Guard Turret, Shock Strip and Guard rounds at the Security Printer. Hunters look for stairs and raised decks. Frost Burrowers are three times larger. Stop the howl before 60 seconds to prevent a Rifthawk joining the fight. Use matching host and client versions for the new hunter, hit detection and inventory.
- In 0.5.22, wind above the turbine storm threshold of 2.5 m/s refills exposed dry excavations during all ten windy storms. Cyclones follow the local wind field.
- Power in reserve follows the first survey and checks for a standard or large Station Battery charged to 90% within 100 m of the mission computer. Into bedrock now requires a drill in the cobalt basin and a working Centrifuge. The crew earns at least 500 credits per job and at least 600 per survey. Above those minimums, payouts increase 50% and 75% respectively.

- The [Workshop item](https://steamcommunity.com/sharedfiles/filedetails/?id=3864662356) and the local mod share the same identity. Enable only one copy at a time.
- The Armoured Hardsuit has five filter slots and a reserve battery. The suit and Armoured Helmet prevent punctures independently. The suit and helmet each recover 5% of their maximum durability per Titan day, up to 100%. The Aurora IV Plasma Jetpack has 19 cargo slots and one propellant slot. Its four speeds and fuel costs are in the [field guide](Mod/Field-guide.md).
- This release includes 0.5.11's black armour. Existing paint colours and protection values stay the same.
- Hunters must howl for 25 seconds to call a Frost Burrower. Mercer explains the first call and celebrates the first successful pack interception per player and world.
- **Performance check.** Keep the game focused and play on Titan for at least 40 seconds after landing. Search Player.log for `Titan performance`. Three ten-second samples report FPS, mean, 95th percentile and worst frame times, plus CPU time for the mod’s LateUpdate and scene preparation. These CPU measurements exclude GPU rendering, physics hooks and other mods. Compare the same landing, view direction, time of day, weather, mod set and graphics settings. A steady 120 FPS needs about 8.33 ms per frame.
- **Cyclone comparison.** Search for `Titan performance cyclone` after the landing samples. Each available phase gets one short sample, including a close pass triggered within 180 m. Compare before, approach, active wind and recovery under the same graphics settings. Surface passes count camera submissions. Eye distance is measured at the end of the sample.
- Stalkers, Mantises and Frost Burrowers use three detail levels. The 5× sight extends the detail ranges. The host tests shots against full-detail geometry at every range.
- A progress bar distinguishes a recording survey from a paused one. Follow the chip marker after ejection. A dispenser failure preserves the completed scan and retries.
- A conscious teammate has 60 seconds to revive a critically injured player. Each casualty has a HUD marker with their name, distance, time left and a directional arrow. Hold primary action for one second with an Auto-Injector (Health) to consume one dose and return the player to 50% health. The host validates the medic, item, distance and line of sight. Damage to equipment persists. Normal solo death and nonfatal stuns are unchanged.
- On new worlds Blackwater HQ is at X 7, Z 71. The host builds a 38 m grated approach from X 5, Z 20 with three side platforms, two rescue ladders and a 6 m break. Existing saves retain their construction. Retracted access bridges block all hunters. Only a Frost Burrower can jump ordinary gaps up to 6 m.
- Story starts at Kraken Landing, the dry bench at X 0, Z 0. The first crew capsule faces the bridge. Free retains all three landing sites in the Starting Conditions panel.
- Damage to a Mk II lander releases the actual cargo before lethal destruction. The lander stays if a slot cannot release its contents.
- The soft cloud towers and overhead banks from 0.5.3 follow the shared forecast from the warning through the 210-second visual departure. Each group fades into the haze. Nearby lightning causes a 0.7-second camera shake with a 55 m cutoff.
- Titan's piped AC uses an operating range of −250 to +250 °C on input and waste. The operating factor is 100% between −200 and +200 °C and falls smoothly to zero over the outer 50 degrees on either end. The native pressure factor, temperature differential, power and energy transfer remain in effect.
- KrakenStarts.xml gives Expedition crews three upright turbines, a Weather Station and a Security Printer kit in the electrical crate. The survival crate includes a portable scrubber with a full cell and separate methane and hydrogen filters. Stranded has two upright turbine kits and a small charger in the power package. A white 790 L Mk II tank of pure oxygen at 9 MPa and 20 °C lands beside each yellow survival crate. Human suits on Stranded retain the 18 MPa smart oxygen canister at 10 °C.
- The Expedition lander carries 2 parts hydrogen to 1 part oxygen in a red insulated tank at 8 MPa at 20 °C. Stranded crews can find their lamp inside **Grow Light, Seeds and Biomass** in the yellow crate. Both starts include biomass, switchgrass, water, trays, a grow light and a 64 L greenhouse CO₂ canister at 8 MPa at 20 °C. Expedition adds wheat and Stranded adds potatoes. Story adds a computer kit and motherboard. Community variants issue supplies once per new arrival.
- All eight starts use Mars-style personal equipment on respawn, without rations, weapons or another supply delivery. Humans receive oxygen, Zrilians receive volatiles and robots use the stock battery kit. The respawn jumpsuit carries an empty credit card.

## Hunters and weapons

- Use a powered angle grinder within 3 m of a settled body to harvest 2, 3, 5 or 10 Alien Organic Material depending on species. Excess material drops at the body. Harvested bodies disappear immediately. Other bodies expire 180 seconds after death. The host records each claim and keeps the original spawn cooldown across reloads. The native Recycler and Centrifuge yield one biomass per unit for all three furnace types.
- The handgun and SMG displays now measure each field and stay on one line. The last two rounds turn orange. In-game coordinates, temperatures and gas labels use characters supported by the English font.
- The first hunt is due one configured day after the first crew landing. The host records elapsed seconds in the wildlife save, including deliberate simulation. One roaming pack at a time can spawn on dry ground, with 8–14 minutes between spawns and at least six minutes of recovery after a fight. Encounters roll for five Shale Stalkers (70%), three Rift Mantises (23%) or one Frost Burrower (7%).
- Patrols can spot crew up to 80 m away. Packmates share a target and investigate machinery, movement and weapon fire. Losing visual contact away from a base starts a 30-second search. A normal siege lasts at most two minutes.
- A single glowing caller can summon one Frost Burrower after 25 seconds and one Rifthawk at 60 seconds. Killing the caller delays the next attempt by 30 seconds. Stopping two callers before reinforcements arrive breaks the siege. The host saves hunt progress, assault timing and outstanding rewards.
- Mercer gives a landing briefing and one contact alert per local player and world unless they choose storms only. Listen for directional calls up to 62 m away, staggered across the pack.
- HunterSnare.cs warns an exposed jetpack user before a hunter can interrupt thrust. The whole pack shares a cooldown. The [hunter guide](Mod/Field-guide.md#first-contact) explains how to break the lock.
- Hunters have 100, 300 or 600 health. Claws deal 10, 20 or 30 damage. From the third strike per character they damage suits by 10%, 20% or 30% and helmets by 5%, 10% or 15%. These hits can puncture ordinary pressure gear. The host checks for a reachable structure and a player within 30 m before applying 5.5%, 11% or 27% damage to the structure.
- AlienLink sends poses and blood events to clients. AlienPlayback smooths the gait phase, body position, strike and burrowing depth. AlienAim intersects the animated shapes, including limbs and tails. The host checks for closer obstructions and doubles damage for skull and jaw hits.
- AlienMotion uses a four-beat prowl and gallop, a two-legged stride with counter-swinging sickles, and an alternating tripod gait. Near the camera the feet plant on terrain or solid decks. AlienSoil emits dust and chips as the foreclaws scoop. Blood and debris are short-lived mesh effects. Neither changes the terrain or atmosphere.
- A new character’s pack contains a handgun with 10 rounds and a box with 30 spare. The Security Printer makes four ballistic weapons, ammo boxes and batches of 10 rounds for 4 iron and 1 copper. Each ammunition type stacks to 50. The Security Printer kit matches the Electronics Printer at the Autolathe. Its standard recipe is 20 iron, 10 copper and 2 gold. The weld and dismantling refund use two iron sheets on Titan, including on older printers.
- All four ballistic weapons reload automatically or with R. An early reload with spare ammunition drops the remaining stack. The host splits and combines matching stacks and migrates old four-slot weapons on load. Loose legacy rounds remain .45 while loaded rounds convert to the weapon type.
- All four ballistic weapons show tracers. AlienRules.cs applies linear distance falloff to handgun and SMG fire. Each pump shotgun shell spreads nine pellets for a combined 75 body damage through 10 m. Each pellet deals double damage on a headshot. Quadratic falloff reaches zero at 25 m. The sniper rifle keeps full damage along an unobstructed shot and has a 5× scope. The rifle and pump reserve both hands. See [weapons and ammunition](Mod/Field-guide.md#weapons-and-ammunition) for capacities, recoil and damage.
- AlienWeaponHud.cs positions ammunition, battery charge and reload prompts directly above the native hand slots. The strip follows the player’s UI scale and falls back to the bottom centre while the slots reload. MissionRadio.cs keeps captions above the strip.
- The Arc Pistol costs 18,000 credits and deals 100 body or 200 head damage. The Storm Carbine costs 42,000 and deals 150 or 300. Their lightning hits structures for 4× and 6× the material damage of a standard handgun. The host validates the battery and resolves each hit.
- Both weapons require the store’s 4,500-credit rechargeable Arc Cell. Each new cell arrives with 180 kJ, enough for up to 300 pistol or 150 carbine shots before cold losses. Group five per slot in a backpack or ammo box. The weapon loads one at a time. Older saves retain removable standard batteries. The XL Wireless Battery remains a separate utility item.
- The armoured hardsuit uses raised plates rigged to the character. The helmet, hand models and pack icons also show the new armour.
- The 6,800-credit Arc Sentry kit follows the same construction sequence as Miller’s lunar laser. Place it upright, weld four steel sheets with a torch, install four cable coils with wire cutters, connect 500 W and switch it on. The wired sentry covers 32 m and the battery-powered portable covers 25 m. Hunters surface on the Blackwater shore. Sentries favor attackers and howlers and check a visible head above low cover when a body shot is blocked.
- A host-confirmed hit on the connected sea or rendered liquid triggers spray and ripples for nearby viewers.
- The first solid target intercepts the bullet. Exposed items, all damageable player structures and pressure vessels take damage based on type. Friendly fire can injure other players and damage their worn protection. Native damage handlers govern failure and replication.

## Surface and sea

- VisualCyclone.cs draws a continuous tapered tornado and follows the same moving centre, bend and width as the physical funnel in Front.cs. Terrain samples at the foot drive the transition between dust and methane spray. The weather station reports the funnel bearing and distance. Existing worlds use the new cyclone without terrain changes.
- VisualWater.cs and Visuals.cs fade distant objects gradually through the methane. The local fog range decreases with depth.
- All 11 storms wear down exposed loose gear. The five-second sweep samples local showers, the squall lull and cyclone winds above 12 m/s. Unoccupied landing pods and Mk II supply landers take 2.5× wear and ejected doors take 5×. The host rechecks occupancy and mission IDs before cleanup. Carriers release intact cargo, which the storm skips until the event ends or the world reloads. Loaded tools retain their components. Roofs, enclosed rooms and storage protect loose gear. The terrain survey runs independently.
- Starting deliveries use their physical feet on the authored benches. The host restores eligible Mk II poses before native load interpolation. Mission rockets use the final support height measured at touchdown.
- The atmospheric phase guard handles the original game call and the wrapper installed by Miller’s Tide. Weather and cold surface air no longer provide a passive source of liquid fuel. Tanks, pipes and deliberately admitted liquid retain their normal behavior.
- The host models tides, excavations and shorelines through the connected sea surface. Only a submerged, sea-connected former room can receive new physical floodwater. The pre-mix and end-of-tick atmosphere hooks retire exposed methane and hydrogen spills, including old coastal deposits. Sealed rooms, equipment, pipe networks and crew modules retain their contents.
- JetpackOcean.cs feeds the local methane surface into the native height limiter on both maps. Underwater checks use the pilot’s actual cell.
- OceanExposure.cs blocks breathing when an unsealed head is submerged. The host applies cold injury to exposed torsos and adds oxygen and toxic lung injury on head immersion. The gameplay rates per simulated second are 2% of body capacity for cold, 2.5% for oxygen and 2% of lung capacity for toxins. Damage the game has already applied in the same channel counts toward that rate. Breached rooms use measured liquid height.
- Underwater jetpack drag drops by up to 60% along active thrust. The effect fades from 6 to 10 m/s. Idle sinking is unchanged.

The [Steam Workshop release](https://steamcommunity.com/sharedfiles/filedetails/?id=3864662356) includes the audio, artwork and generated world files used by this source tree. See [Build and check](#build-and-check) to set up a local development copy.

## Blackwater recovery

- Story • Expedition is the default. Both maps support Story and Free with all four equipment choices. Weather, industry and the orbital store work in both modes. TitanListener.cs stores the local storms-only choice per world and player. Shift + F7 toggles it without changing crew progress, contracts or rewards.
- KrakenRecovery.xml registers three native objectives. BlackwaterMission.cs reads the host’s cached atmosphere about once per second, even with hints disabled. Humans need an oxygen refuge and Zrilians need methane quarters. A mixed crew needs separate rooms. Robots can share either room. A robot-only crew needs a working charger inside a dry, sealed room.
- Computer setup stays at job 0, stage 6 to preserve old saves. After check-in, **Restore the grid** requires two turbines generating within 100 m of HQ or the terminal. **Weather watch** follows, then **The first harvest** completes habitat setup. Older saves retain credit for a completed harvest, including when tracking an extra contract. WaterProduction.cs moves **Fresh water** forward from mission 20 if surface reserves fall below 2 L after the first five jobs. The host tracks new production on active machines separately from the 2 L liquid reserve.
- MissionBoard.cs registers the Titan Mission Motherboard, Pickup Grenade and Survey Beacon. The Electronics Printer makes all three. Click **Missions** on an unlocked, powered mission computer within 4 m or use F7. Esc closes just the terminal. The mission display and survey guidance hide in Free and storms-only modes.
- The mission computer offers 300 shared story assignments and a **Contracts** tab. After check-in, every two Titan days the crew gets three offers each for ingots, ore, crops and surveys. Take three extras or one active story job and two extras. Accepted work persists across rotations. The tracked job controls the shared rocket and HUD. A separate dish can keep surveying for each accepted job.
- FieldSurvey.cs tracks a powered Survey Beacon per active site. SurveyPlacement.cs previews the 1.12 m instrument. Use Start Scan and Pause Scan on the deployed panel. SurveyWaves.cs checks for defenders and a dry approach after day one, with one attack window at two seconds and one halfway through recording. The host saves wave progress with each contract. Replacing a lost chip invalidates it and requires a fresh scan.
- Releasing a Pickup Grenade from a hand starts 90 seconds of orange smoke and cyan laser guidance. Builders cannot pick up a deployed marker. The host removes it at burnout. The nearest settled dry signal within 100 m of the computer takes priority over legacy powered pickup beacons.
- MissionLanding.cs searches within 100 m of the terminal or pickup signal. A clear, powered, idle 3 × 3 trading pad qualifies ahead of unpowered pads, roofs and dry terrain. The pilot checks approach and hatch support again on arrival. The search relies on loaded geometry. The rocket does not reserve the native trading network.
- MissionCargo.cs counts the requested contents of the orange crate. Confirm a manual shipment or use **Use vending stock** on a trading pad to cover a shortfall from unlocked, powered vending machines on that pad’s data network. The host rechecks stock and access before shipping. Crate surplus drops beneath the rocket. Unused machine stock remains in place.
- MissionLedger.cs saves shared progress, pending balances and completed flights. Each paid objective splits its award among online crew and rotates leftover credits. Missing or full cards leave a balance pending. Robots can keep their card in a direct slot of the worn pack.
- TradeCatalog.cs builds the searchable list of carryable trader goods from loaded records. Imported lots cost five times the previous store quote, equivalent to 20× the highest list price rounded up in 5-credit increments with a 50-credit minimum. Blackwater equipment uses separate fixed prices. StorePanel.cs combines both lists in one cart and preserves it when the computer closes. No free hand is required.
- TitanStore.cs tracks exact quantities with `Units` and `SetUnits`. `InitialUnits` defaults to the advertised pack size for stacks or one complete package. `Limit` uses the native `StackSize` and remaining capacity. Each entry in `Cart` represents one occupied crate slot, up to ten. `LineCost` rounds up once per listing. `Request` submits offer IDs, counts, total and card ID. The host calls `Resolve` to reprice the order and split it into legal stacks.
- The store and mission flights share a single rocket. StoreFlight.cs uses the mission landing priorities and displays the destination. Allow 22 seconds for approach, five seconds on the ground and 14 seconds for departure. At touchdown the buyer must still be present with the same equipped card and enough credit. StoreCargo.cs checks the green crate and its contents before charging. An interrupted or blocked delivery costs nothing. Reloading before touchdown cancels the order.
- MissionFlight.cs puts a physical seat in the landed capsule. An equipped passenger holds the hatch or seat with an empty hand for half a second and can exit during the eight-second countdown. Ignition commits that player’s one-way flight to open space. An empty capsule can be recalled. Other crew can continue working or request later flights.
- MissionRadio.cs plays locally for living surface listeners. Front.cs supplies the eleven warning types, timing and bearings. The client assembles radio cues, optional lead time and dialogue from mono, 24 kHz, 16-bit PCM under Audio/Radio. Server and clients need matching code, definitions and audio.

## Mining changes

- Both surface maps use Volatiles as the only mineable ice. Old planetary Oxite IDs resolve to Volatiles. The pre-0.4.0 planetary water ID retains its silicon fallback. Neither legacy ID participates in generation.
- The original distribution of 69 ice varieties across 48 asteroids is restored in the layout, generator, native vein definitions, survey and deep-miner tables. No planet-wide ice filter runs against these deposits.
- Both world definitions use Vulcan’s 2.5 surface and 1 underground density. Stationeers attempts 12 placements per density unit per 32 m cube. The 30 surface attempts include Volatiles. Eligible underground cubes get 12 attempts. Terrain and previously mined positions affect actual yields.
- Titan retains its original metal selection by layer and its own mining times. Vulcan supplies the corresponding metal weights, vein geometry and drop ranges. Stationeers normalizes the weights within each pool. The new planetary ice uses the stock VolatilesSurface settings. Cobalt stays in regional deep mining. The four regional profiles already use Vulcan’s deep-drill quantity and timing ranges.
- TitanOreLayers.cs uses the original terrain to recognize fully buried Crust blocks as underground. Each cube uses only one pool. The asteroid generator keeps its separate layout.
- Planetary deep miners draw from four non-overlapping recipes in KrakenOres.xml. Each of the nine metals belongs to just one basin. Both world definitions use the same DeepRegions.png and basin IDs. The optional deep mining layer in the field chart embeds that texture. Existing dirty ore retains its original contents.

## Survey instruments

- The deep-miner cartridge evaluates the position shown on the tablet. Both drill types, their placement previews and revealed map cells use the same regional conditions. A missing deposit blocks the drill until a valid profile can be selected.
- SurveyMap.cs aligns the deep-mining image with the region lookup and selects the clicked mask cell. GPS and Tracker use the displayed coordinates on Titan and identify nearby rocks in orbit.
- Surface Scan uses the existing Kraken Mare Orbit entry and native scanner, avionics, data link and computer checks. SurveyNetwork.cs shares only a receiving board’s earned 64 × 64 discovery mask. The host sends a 512-byte mask plus identifiers after scan updates and refreshes tracked boards every 20 seconds. Clients merge newly revealed cells on the main thread. The game still handles saving and joining. Use the same build on all peers.
- VeinInstruments.cs limits the handheld detector to live nodes and bounds AIMEE’s nearby count to its search area. The mining cursor identifies authored ice by vein ID. The basic and color cartridges and ore glasses use native vein categories. The five remote rocket sites retain their separate discovery and survey actions.

## Weather changes

See [the field guide](Mod/Field-guide.md) for the warning signals, IC10 hashes and storm mechanics. The new schedule uses the existing world clock on either map. Existing saves can have a different next forecast. Use the same revision on the host and every client.

- Front.cs derives all eleven weather types from the world seed and orbital time. The same storm type waits at least three host-configured game days after its previous all-clear. Other types can arrive sooner. Cyclones cross the map in ten game hours along routes independent of player locations. Longer passages move later events back to preserve their five-minute warning.
- Methane snow covers distant terrain, peaks near 20 m/s and cools the surface by up to 7.2 °C. The two-minute electrical superstorm can cool it by 8 °C. StormCold.cs limits additional cooling at −189.4 °C. Exposed suits including hardsuits draw extra power in local weather down to 15% charge.
- Titan uses the earlier vertical storm banks and rain shafts. The storm strip shows the active event and its timer. Storms have distinct spatial audio and stronger precipitation. Clear skies skip the depth filter. Underwater haze stays on the Titan camera without writing global fog settings.
- ForecastNetwork.cs sends time, day length, world seed, pause and snow state to ready clients on join, on changes and at three-second intervals. If the relay goes silent for 15 seconds, local orbital data takes over. VisualFront.cs draws the approaching storm and CloudDeck.cs projects the storm shadow. Harmless preview flashes are separate from server lightning.
- CycloneWind.cs applies forces on the machine controlling each body. At full strength the near-surface inflow starts about 155 m out. It draws a pilot inward and up, then the core releases them at a target 45 m/s up and 26 m/s horizontally. Jetpack thrust weakens and automatic braking pauses during capture and ejection. The gust lasts up to 5.5 s after release or 210 m of total ascent. A 12-second cooldown prevents immediate recapture. These values are gameplay tuning.
- CycloneDamage.cs checks exposed people on the host five times per simulation second. A full-strength initial hit deals 10% body and 18% suit damage. Further hits deal up to 4% and 7% respectively. Severity drops as the player rises above the debris. Direct impacts are separate from gradual wear.
- The ten-second wear survey retains limits of 8% of suit durability outside the funnel, 12% of shell and 20% of equipment per passage. Reloading resets these allowances. Including existing damage, gradual wear stops at 15%, 40% and 50% respectively.
- WindInfill.cs and WindSoilClient.cs adapt Miller’s wave terrain safeguards to exposed dry ground. FlashFlood.cs uses temporary surface runoff and inlet collection. No persistent puddles or destructive river erosion are generated.
- Version 0.4.1 compiled and passed the XML, terrain and simulation checks. Results for earlier revisions apply only to the stated versions.

## Build and check

The repository includes C# source, game definitions, the IC10 example, terrain generators and offline tests. Steam Workshop supplies the playable build, including audio, images and terrain. For a local development copy, start with a clean checkout. Copy the matching release's audio, images and terrain files into the same relative paths under `Mod`. Keep the checkout's XML and documentation. Build the DLL locally. Keep the development copy separate from your Steam subscription.

Use PowerShell 7, .NET SDK 10 and Node.js. The compiler resolves Stationeers, BepInEx 5 and LaunchPadBooster locally. None of their libraries are redistributed. From the source root, the following commands regenerate and check terrain and build the runtime.

```powershell
node tools/terrain/BuildWorld.mjs
node tools/terrain/GenerateSeaBasin.mjs
node tools/terrain/BuildWorld.mjs --deep
node tools/terrain/GenerateSeaBasin.mjs --deep --check
node tools/terrain/Chart.mjs
./Build.ps1
./tools/CheckWorld.ps1
node tools/terrain/BuildWorld.mjs --verify
dotnet run --project tests/Check.csproj -c Release
```

The default game location is the normal Steam library under Program Files (x86). To use another library pass -GamePath to Build.ps1, -StationeersPath to CheckWorld.ps1 and -p:GamePath to dotnet. The world must register before entering a save, so enable the complete Mod directory via StationeersLaunchPad with the game closed.

## Blackwater HQ

New worlds use KrakenMareDeep. KrakenMare retains its original tiles for existing saves. Both versions share the same 1 m basin mask. The new air and ocean measurements use an extra 20 m vertical offset. Site generation runs once. Existing saves retain their buildings and supplies.

- SitesPlan.cs builds Beacon Point and Gale Watch entirely from wrecked steel frames. Neither outpost has a locker, functioning equipment or a seed cache.
- SitesHeadquarters.cs defines the 49-bay station, with 25 ruined floor bays and four more wrecks on the perimeter. The mast retains its Kraken Lightning Rod. Crews supply their own turbines. Each of the two power runs to the airlock has three burnt segments.
- The refuge, west bunks, mess, watch bridge and nursery use native structures. The two entry lockers contain eight stacks of emergency tools and repair parts. The advanced airlock controller needs pairing after the exterior active vent and both burst pipes are replaced. The blue passive return ends above the hab bunk and the orange one behind the entry lockers.
- SitesGarden.cs checks four deck supports before placing six dead plants in two connected rows. Three insulated elbows and a tee join the trays to an empty liquid canister holder. The south-wall lamp is broken. The two green lockers hold five seed packets, with potato, soybean and wheat in A and corn and tomato in B.
- CrewSeats.cs places the named skulls of Ellis and Park in a single bed and a mess chair. The host moves the actual skull between the active hand and the furniture’s occupant slot. CrewRemains.cs draws the skeletons 20% shorter in bed, chair and level-floor poses. The new proportions apply automatically to existing saves.

## Playtest results and further checks

Keep the full [release history](CHANGELOG.md) outside the Workshop text. Run `./tools/CheckMetadata.ps1` before packaging to measure Description and ChangeLog separately, including BBCode. Both the character count and the UTF-8 byte count of each field must stay below 8,000. The build, world checker and installer also validate both fields.

Run `./qa/Run.ps1` from the Titan folder for every update. The script checks the build, XML, terrain, mesh and gameplay. Each build also reads existing Titan frame samples and writes `obj/performance.json`. See [FPS review](qa/README.md#fps-review) for comparisons and regression checks. These tools never start Stationeers or open player saves.

The historical results below apply to the versions named. Live checks remain for multiplayer campaign handoffs, survey chip recovery, cargo returns on a 3 × 3 trading pad, card settlement, furniture interactions, saving during a flight and the EVA exit. The 0.5.7 checks also cover mixed store deliveries, interrupted flights, sentry construction, tracers, pellet impacts and arc damage to structures.

A 0.3.0 solo check in a disposable profile loaded KrakenMareDeep on Normal, placed all three sites and measured both lander colliders resting on the terrain. The global sample contained methane vapour and no liquid hydrogen. A direct test strike gave the character 200 stun and the suit 40 damage, followed by recovery. The site test checks foundation coverage, guardrail support, frame wrecks, burnt cables and the intended breach in the refuge. Multiplayer and complete manual salvage still need a player test.

The original 0.1.0 solo run on Stationeers 0.2.6437.27829 loaded Kraken Landing, all three outposts, the Pop-up Overflow, the rod and all five asteroid modules. Downward gravity was 1.354293 m/s². Version 0.2.0 changes the visual pass and lightning effects. The old screenshots and knockout duration belong to 0.1.0.

The 0.2.0 checks cover atmosphere restoration and phase change, the weather clock and accumulated snow, inlet pressure limits, slow sinking, landing clearances, pressure differences and methane moving through a mock tunnel. For live verification compare an exposed lamp with one protected by a powered circuit and rod. Check the surface and underwater camera, mine a tunnel from land to the sea, close a bulkhead and confirm that pumping the water out works. Check suit wear and recovery on Normal difficulty. Test save and reload, then repeat on a multiplayer host.

## Systems

- Front.cs derives forecasts from the world's saved orbital time and seed. New wind, visibility and lake conditions are published at 10 Hz. The server calculates direct strikes, protection and stun. The client draws the weather, lights and sea.
- SeaBasin.Generated.cs is the original connected ocean mask. Inundation.cs handles local edits and room openings on the mixing worker. OceanBoundary.cs applies pressure to the native structure solver. PolarAir.cs keeps atmospheric methane and hydrogen gaseous on the surface, including in cold rooms.
- Sites.cs and SitesPlan.cs place native structures at new-world creation. Saves own the subsequent state. Rebuilding the DLL never reseeds a dismantled station.
- The 48 generated orbital bodies use separate terrain files, authored ice clusters, local gravity and region-specific drill output. Regenerate them together with the layout, profiles and vein XML.
- Parts, mechanics and audio build on [Miller’s Tide](https://github.com/nickcapretta4737-beep/MillersTide) and Lightning Storms. Concept art was produced with an image generator. See [audio credits](Mod/Audio/CREDITS.txt).

