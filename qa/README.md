# Titan offline regression suite

Run `./qa/Run.ps1` in a fresh PowerShell 7 process from the Titan source folder. It uses .NET SDK 10, Node.js, the default Steam Stationeers library, BepInEx 5 and LaunchPad. It builds the local mod and reads the packaged terrain. It does not launch the game, install files, connect to Steam or load player saves. Test programs deliberately inject inventory, spawn and UI failures. A logged simulated failure is expected when its matching check passes. A failing build, test or assertion stops the run.

The main project under `tests` checks geometry, shot intersections, weather, atmosphere, structures and hunter rules. The 45 additional suites use a combination of original source files, production method bodies extracted at run time, simulated objects and local game assemblies. The Weather, Contracts, Hunters, Routing, Sentry, Printer, Grinder, Weapons, Objectives and Infill folders depend on the runner to extract current methods. Re-run the suite after changes to those methods.

| Suite | Coverage |
| --- | --- |
| FieldBook | 22 spreads, original diagrams, tab and page navigation, pause, resume, closing and text fit with Arial as the offline font |
| LabBench | Electronics Printer recipe, assembly steps, empty analyzer, lab power and valid placement within the terminal radius |
| IndustryPerks | Six printer types, fractional costs, energy and time, native plant stage growth, world and authority checks |
| Survey | Survey sites, waves, day one, interruptions, issued chip identity, retries and crew tracking |
| Weather | Camera release, menu reuse, pause, Saturn disc lighting |
| WaveProtection | Backed wiring, heavy cable, roll covers, mounts, taxiways, event and lifetime wear limits. The core suite checks category cadence and turbine curves. Landing checks Category 5 cargo and tank survival. |
| Infill | Storm eligibility, edit timing, cyclone coverage, stale survey guards, active veins, original soil and terrain mesh updates. The tests supply sample cuts and simulate the voxel API. |
| Contracts | All 300 story rewards and 78 open contracts, crew splits, duplicate check-ins, 15 water schedules, 4,470 prior save states, weather unlocks, offer changes, concurrent jobs and host/client snapshots |
| Wayfarer | Passive weather reception and reconnection, dish selection, alignment, power loss, trader use, 36,000 simulated half-second ticks, final cutoff, saves, client snapshots and a single crew reward |
| Routing | Simulated beaches, stairs, ramps, raised decks, extended and retracted bridges, noise, retreat, Rifthawk attacks and rescue windows at two simulation rates |
| Hunters | Shoreline exposure, bridge traversal, siege, calls, leaps, harvest timing and claims, wildlife save upgrades, pose playback and radio variation and format checks |
| Assault | Warning and deployment, survey exclusion, revivals, eligibility, victory, losses, shared credit, missing or full cards, reloads and clock rewinds |
| Sentry | Host targeting and cooldown, elevation and depression limits, visible head fallback, water and barrel clearance, 25 m and 32 m limits, portable charge |
| Printer | Security Printer cost, tablet, recycling, weld and restore when changing worlds |
| Grinder | Corpse sight, tool checks, reach, line of sight and multiplayer requests |
| Cargo | Crate surplus, live vending stock, partial stacks, plant traits, failed inventory callbacks |
| Ocean | Flooding of long passages, interrupted terrain reads and recovery, jetpack drag, displacement and solar and Saturn highlight equivalence |
| Uniform | Native hook signatures, hygiene, thirst modifier, slots, host verification, button actions and idle allocations |
| UniformArt | Worn and folded cloth projection, palette, lighting masks and inventory art |
| Bathroom | Tank eligibility, sanitation, pressure, fluid and energy balance, failures and queued requests |
| ChartInput | Text entry, IME composition, Swarm planner and tablet, focus changes, key repeats and map close |
| Models | Geometry, normals, moving parts and muzzle alignment for six guns |
| Pose | Both hands, supported and solo grips, first and third person at 30 and 120 FPS |
| Optics | Scope, HUD visibility, camera restoration and local recoil |
| WeaponAudio | Firing clips, levels, timing, caching and reload cues |
| Weapons | Ammo swaps, reloads, hit rounding, pellet damage, clients and world checks |
| Store | Cart edits, quote checks, order validation, capacity, Aurora propellant and debit failure |
| Objectives | Outdoor weather station, separate battery charge and range checks, cobalt drill profile, both centrifuge types, wheat readiness and turbine circuits |
| Landing | Packaged height maps, paired crate and tank placement, settling, exposed landers and gear in 11 storms, shelter, occupied seats, mission flights, cargo salvage, respawn kits and save restoration |
| Basin | Basin mask, site coverage, underwater ore and depleted veins in both terrain sets |
| Flow | Closing and reopening a dam, seal boundaries and gas conservation |
| Pressure | Ocean sensors, pressure and intake states |
| Orbit | Orbital drilling, ore and ice distribution, scanner and reload behavior |
| Rescue | Co-op countdown, multiple patients, marker eligibility, injection, expiry, respawn, saves and network updates. Bandage printing, five-stack limit, both hands, cancellation, mixed damage, duplicate packets and last use |
| Seal | Independent suit and helmet seals, saved leaks, ordinary gear, mixed damage, day length, full cap, network flags and leak effect cancellation on removal or transfer |
| Drive | Speed caps, controls, output save and sync, fuel ratios, mesh winding, model bounds and inventory icon |
| Gear | Armoured suit filter and reserve cell, charging, Aurora storage, slot indices and standard gear isolation |
| Ambience | Convective shower and electrical superstorm stereo, level, high-frequency noise, transitions and allocations. Pass two WAV filenames to render eight seconds of each before the Unity mixer and separate thunder effects. |
| LongNight | Day spacing, first landing, warning, light, power and dawn rewards |
| Blackout | Three sectors, sensor spacing, defence interruptions, launch, saves, network and reward guards |
| Abyss | Pelagos sites and underwater clearance |
| Helmet | Mode cycling, fault priority, 72-cell update budget and warmed allocation check |
| Archive | Case, study prerequisites and save format |
| ChartSurvey | Team exploration, map upgrade, save isolation, late join, packet loss and idle traffic |
| ChartBuildings | Hidden structures, demolition, hover boundaries, 256-part slices and a 10,000-part pool |

For a live map check, have two players visit separate sites, then reconnect a third. Compare the shared fog boundary and toggle the structure overlay. Order a single scanner from the store, test the crew unlock after delivery, save and reload. Check X 16, Z 24 and X 720, Z 704 against a Deep Miner Cartridge, then verify iron at X 0, Z 0. Check that the map closes cleanly with M and Escape, including while a storm alert is visible.

## FPS review

Run `./qa/Run.ps1` from the Titan folder for every update. Review changes to frame callbacks, drawing, physics and network ticks. Look for repeated world or inventory scans, allocations, unnecessary mesh uploads and repeated work across cameras. Optimize the measured bottlenecks and rerun the checks before packaging.

- Every build runs `tools/CheckPerformance.ps1` on the current and previous Stationeers player logs. The latest report stays in `obj/performance.json`. Supply `-LogPath` to check a tester’s log. The report records timing samples and display settings only.
- Compare the same scene, view, weather phase, graphics settings, machine and mod list. Check the build recorded in each window. Older unlabelled samples and missing play sessions leave live FPS unverified. Keep landing and cyclone phases separate.
- The goal is 120 FPS, about 8.33 ms per frame. Review p95 and worst frame time alongside mean FPS, Titan update time and the five surface timings. Camera setup includes lighting. Sky includes clouds and the underwater dome. Snow covers terrain overlays. Water includes waves and reflections. Effects include precipitation and final command submission. These measure CPU work and exclude GPU execution.
- The offline tests enforce repeatable limits for cyclone mesh refreshes, sky shading, sentry searches, ammo HUD scans and allocations in hunter poses and storm audio. Hunter timings use the median of five warmed batches. Compare those timings on the same hardware and investigate repeatable slowdowns.

## Before release

Run a two-player assault. Check that each player hears one countdown, including when a client joins during the warning. Retract and extend a bridge on approach. Revive one defender and finish with one full card. Confirm the crew receives exactly 2,000 credits after freeing card space, including after a server restart. Repeat a storm type three times to check that Mercer cycles through all three warnings.

Check an open trench, a roofed dig and a player escape path during a windy storm on both the host and a joining client. Test grinder contact and simultaneous harvest with two clients, turret tracking from both sides of the bridge, and the Security Printer weld and refund on a live station. Check real GPU frame times with six hunters, a survey and a storm. Test camera swaps and return to menu, two clients joining late, a restart during a delivery, a blocked pad, interrupted chip ejection, native item destruction and checkout on a live account. Use disposable worlds and inspect both client and host logs. Offline budgets for the numerical pose loop exclude Unity mesh submission, GPU rendering, physics, audio and network traffic.
