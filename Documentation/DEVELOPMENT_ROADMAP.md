# ByteNOVA — Development Roadmap

Incremental. Each phase ends with a working, building, launchable game. ✅ done · 🟡 in progress · ⬜ not started.

Reordered 2026-12-19 after the vision correction: first-person character movement, physical cockpit interaction,
ship interiors and first-person ship combat are **foundational** and come before universe scale, economy and strategy.

## ✅ Phase 1: Flight foundation
6DOF Newtonian flight model, flight assist, propellant, data-driven ship spec, environment, HUD.
(The original third-person chase camera was removed in the vision correction.)

## ✅ Phase 2: First-person foundation
First-person character controller (walk, run, jump, look, head bob); walkable Kestrel interior generated from the hull
meshes; ship-grid proxy so walking is stable inside a moving ship, with thrust acceleration felt by the character;
look-at interaction system; physical pilot seat (sit, fly, free look, stand up); unattended ship coasts with attitude hold;
removal of all third-person camera code.
Modular ship foundation: data-driven ship + component definitions (reactor, engine, RCS, radiators, shield, sensors,
cargo, hardpoints) with integrity and an efficiency degradation hook; engine-free `ShipState` with power bus, lumped
thermal model, shields, hull, damage routing; thrust derived from components; diegetic console status display; debug damage/repair keys.
**Deliverable:** walk your ship, sit down, fly it, stand up while it coasts; damage to components visibly changes how it flies and heats.

## ✅ Phase 3: Combat foundation
Done (Step 3, 2026-12-19): prioritised power tiers, weapon capacitor, AC-20 ballistic autocannon on hardpoints with gun
convergence, deterministic projectiles with swept hit tests, hull-section → component damage routing, target drone,
sensor contacts scaled by integrity/power/signature, target lock, lead marker, ship save v1 (atomic, backup, versioned).
Done (Step 4, 2026-12-19): simulation event stream; shield ripple, hull sparks, explosion + debris; cockpit shake, HUD
master-caution warnings, damage flash, hit-confirm pip, kill notice; procedural cockpit audio with mute; guns converge at lock range.
Done (Step 5, 2026-12-19): AI-flown Kestrel that locks, attacks and shoots back through the player's own controls
(TD-032); the special target drone was removed.
Done (2026-12-19): player respawn and score, AI aim skill, solid asteroids with collision damage and cover, pilot power
modes (balanced / shields / weapons, keys 1–3, saved), factions so AI wingmen fly together, three pirate Kestrels.
Done (2026-12-19): PC-5 nose plasma cannon (capacitor-fed, no ammo) and weapon groups (G: all / guns / plasma) (TD-037).
Done (2026-12-19): guided missiles (R) and decoys (X) for player and AI, incoming-missile warning (TD-038).
Done (2026-12-19): AI steers around asteroids and jinks away from incoming missiles (TD-039).
Done (2026-12-19): physical cockpit displays: systems, radar and damage screens (TD-040). Phase 3 list complete.
**Deliverable:** first-person dogfight against an AI ship, with component damage felt in flight. ✅ reached; items above deepen it.

## 🟡 Phase 4: Interior consequences, EVA and boarding
Doors, hatches, airlocks; per-compartment atmosphere and pressure; hull breaches; fire/heat hazards; repair interactions on
physical components; EVA outside the ship (zero-g movement, thrusters); boarding and leaving ships; escape and evacuation.
Interior-gravity design decision (see GDD open questions).
Done (2026-12-19): field repair at physical access panels, up to 60 % (TD-041).
Done (2026-12-19): cabin atmosphere, hull breaches you seal by hand, life support, suit oxygen and hypoxia (TD-042).
Done (2026-12-19): reactive cabin lighting; EVA through the dorsal hatch with a Newtonian suit thruster pack (TD-043).
Done (2026-12-21): Kestrel cockpit and cabin are separate pressure zones with a pressure door that shuts on a breach (TD-070).
Done (2026-12-21): fires from overheating, heavy hits and brownout faults; spread, smoke, extinguisher, venting (TD-072).
Done (2026-12-21): salvage by hand: your drifting wreck and adrift ships are boarded at the hatch on EVA, cargo carried
crate by crate to your own hold; robbing traders costs standing (TD-075).
Done (2026-12-21): AI ships leave wrecks with their real cargo; pirates carry stolen loot; let-go crates float (TD-081).
Done (2026-12-25): your own articulated body in first person: walk/run/crouch with planted feet, hands on the controls,
reaching for what you use, carried things in hand, floating on EVA; the same body for co-op crew (TD-082).
Done (2026-12-25): character creator on a new game; suits as data with real oxygen, pack and mass figures, changed at
lockers and bought at the Highport outfitter; peers see your character and suit (TD-088).
Done (2026-12-25): emote wheel on the visor (hold B): wave, point, salute, sit, lean and more, on your own body in first
person, seen in sync by co-op crew; NPCs wave and nod (TD-094).
Done (2026-12-25): walk inside boarded ships and wrecks (own grid, gravity only with power, real air, cargo from the
real hold); bail out of a doomed ship on EVA, the suit beacon calls a patrol pickup (TD-083). Interior gravity decided:
artificial plating on the Essential bus.
Done (2026-12-26): no teleporting at hatches: physical outer hatches, a ladder up into the Kestrel's dorsal airlock pod,
walk out into EVA and float back in with the same position and velocity, a ramp down to the hangar deck when docked;
the same Airlock component serves the Petrel and wrecks (TD-083).
**Deliverable:** survive a damaged ship from the inside.

## 🟡 Phase 5: Universe foundation
Double-precision hierarchical coordinates, floating origin, star system data, celestial bodies with analytic orbits,
gravity, streaming of sectors/asteroid fields, navigation, quantum/long-range travel concept.
Done (2026-12-19): double-precision universe positions and a floating origin (TD-045).
Done (2026-12-19): Halden star system data with Kepler orbits, drawn at true angular size (TD-046).
Done (2026-12-19): parking of far-away content; long-range drive and navigation between bodies (TD-047).
Done (2026-12-19): pirates live in a den down the belt, patrol, engage what they detect, leash home (TD-048).
Done (2026-12-19): gravity with patched frames: ride with a planet inside its sphere of influence (TD-049).
Done (2026-12-21): open-world respawn: wake in the last docked station's infirmary, the wreck stays where you died (TD-066).
Done (2026-12-21): ship modes: Nav mode pre-spools the drive, aim at a destination marker and jump; Scan mode (TD-067).
Done (2026-12-21): navigation display on a cockpit screen: system map, destinations, distance and drive ETA (TD-064).
Done (2026-12-25): sector streaming: belt fields generated per seed on the belt's orbit, loaded and unloaded by distance
with hysteresis off the main thread; cut rocks persist as deltas (TD-084).
**Deliverable:** navigable star system without loading screens.

## 🟡 Phase 6: Stations and places
Station interiors (grids), docking and hangars, elevators, landing pads, walkable trading areas and shipyards, NPCs present in the world.
Done (2026-12-19): Veyra Highport: fly there, dock (K), walk down onto the hangar deck, board again (TD-050).
Done (2026-12-19): station interior: door, corridor, operations room, lift, observation deck; mining debris (TD-051).
Done (2026-12-25): Highport detail (TD-096): docking rings, solar wings, radiators, antennas, window strips and hull greebles outside; catwalks, trusses, rails, racks, floor markings and lighting inside; scene generated only by Tools/highport_scene.py.
Done (2026-12-25): station life: a walkable trading concourse with staffed exchange, contracts and services counters
(their pages on in-world screens), infirmary, mess and crew quarters; staff on 12-hour rotas walking routes; trader
crews walk in and out with their ships (TD-085).
Done (2026-12-26): station designs (TD-105): their own paint, signs and outer structures for the Ores Mining Outpost, Kessin Claim and Aurax Refinery, generated by Tools/station_designs.py on the shared Highport layout.
Done (2026-12-26): multiple docks and the west wing (TD-106): four extra landing pads with their own gantries and PAD 2..5 marks in every station hangar, and three new rooms off the concourse (the Long Haul cantina, the Green Bay hydroponics garden and the machine shop).
Done (2026-12-26): full HD trailer and YouTube upload (TD-111): `Tools/make_trailer.sh` renders and encodes 1920x1080 by default (scaled cards and bars, temporary `override.cfg` for the live captures; 2560x1440 and 3840x2160 via WIDTH/HEIGHT), and the website embeds the trailer from YouTube instead of keeping the MP4 in git.
Done (2026-12-26): project website on GitHub Pages (TD-110): `Tools/build_site.py` generates `docs/` from the real ship and component data: an intro page with the trailer, interiors and stills, and a shipyard list of all 21 ships with filters, search and full spec dialogs; `.github/workflows/pages.yml` publishes it.
Done (2026-12-26): station interior shots and an epic score for the trailer (TD-109): `--trailer-interior` records a dolly through Veyra Highport's concourse and the Long Haul cantina, and the soundtrack gained taiko drums, cymbals, a bass pulse, a lead motif, stabs and risers.
Done (2026-12-26): battle shot in the trailer (TD-108): `--trailer-battle` flies a Petrel GS-1 against a Redwake Mako and a Thel Nym in the belt under real AI pilots and Movie Maker records it into the trailer as "Pirates in the belt".
Done (2026-12-26): generated cinematic trailer (TD-107): `Tools/trailer.gd` renders ten camera shots from the real station, ship and hangar scenes and `Tools/build_trailer.py` composites titles, a procedural soundtrack and the end card into `Trailer/ByteNOVA_trailer.mp4` (46 s, 1600x900, 30 fps) with a poster frame.
**Deliverable:** fly to a station, dock, walk around it.

## 🟡 Phase 7: Economy
Commodities, inventories, production chains, dynamic pricing, mining and refining, trading through terminals and physical markets, cargo you can see in the cargo bay.
Done (2026-12-20): commodities, station markets with supply-driven prices, trade terminal, cargo with real mass and volume; Ores Mining Outpost (TD-055).
Done (2026-12-20): six independent traders, simulated on game time, keep stock moving; shown on station screens (TD-057).
Done (2026-12-20): station-relative flight assist; trader arrivals and departures fly as real ships near you (TD-058, TD-059).
Done (2026-12-20): world save v1: time, credits, cargo, markets, traders, ship and its place (TD-060).
Done (2026-12-20): pirate raids on trade routes through the belt; Kessin Claim market (TD-061).
Done (2026-12-20): raids near you are physical: jammed trader, mayday, pirates board or are driven off (TD-062).
Done (2026-12-21): buy a ship and hire a captain to trade for you with your credits (TD-063).
Done (2026-12-21): mining: belt rocks hold ore and ice from data; a mining laser in Mining mode cuts them into the hold;
Scan reads a rock's make-up; depletion saved (world save v4) (TD-073).
Done (2026-12-21): production chains: data-driven station recipes; the outpost smelts ore into metal, Highport's fab
turns metal and water into electronics; they starve or fill up and move prices (TD-076).
**Deliverable:** earn money trading and mining.

## ✅ Phase 8: NPCs and factions
NPC professions and AI pilots, autonomous trade/mining/patrol, three simulation detail levels, factions, diplomacy, military behaviour visible in space.
Started (2026-12-21): factions in data (station authority, independent traders, Kessin pirates) and player standing; hostility follows standing (TD-065).
Done (2026-12-21): Halden Authority patrol in the belt: flies a route, fights pirates (and a hostile player), answers maydays (TD-069).
Done (2026-12-21): AI ships use the long-range drive: patrol duty between the belt and Veyra Highport; traffic drops in and jumps out (TD-071).
Done (2026-12-21): AI avoidance of rocks, ships and stations; situational evasion; pilot skill per faction (TD-074).
Done (2026-12-21): refuel, rearm and repair at stations; AI ships resupply at their base (TD-078).
Done (2026-12-21): contracts from the live simulation at station terminals: delivery and bounty (TD-080).
Done (2026-12-25): three simulation detail levels for NPC miners (full physics, coarse, abstract) with seamless,
conserving transitions; NPC miners deplete belt rocks and sell ore; haulers keep the production chains supplied (TD-087).
Done (2026-12-25): pirates and patrols on the agent detail levels; factions with money, yards, losses and strategy:
patrols follow raid heat, escort, strike the den; pirates shift zones, lie low, rebuild from loot (TD-091).
**Deliverable:** autonomous universe.

## 🟡 Phase 9: Crew, fleets and larger ships
Multi-crew ships with functional stations (pilot, co-pilot, turret, engineering), NPC crew, fleet command through terminals/comms, logistics.
Done (2026-12-25): fleet command through in-world comms consoles in the Kestrel, Petrel and Highport; typed orders trade, mine-and-sell, escort, come-to and dock-and-wait; fleet agents run on all three detail levels and report on comms (TD-097).
**Deliverable:** command a crewed ship and a small fleet.

## 🟡 Phase 10: Industrial empire
Station construction, modules, production networks, shipyards, corporate and territory management, all operated through physical interfaces.
Done (2026-12-25): buy a construction kit at a station terminal, fly it to an orbit you pick around a system body, place a core
from the cockpit and build station modules from data (core, habitat, docking ring, storage, solar/radiator, smelter) from metal
and electronics you deliver or haulers bring; a finished station has a walkable ship-grid interior, its own market and production;
saved in the optional v7 station field (TD-100).
**Deliverable:** player-owned industry.

## 🟡 Phase 11: Multiplayer
Steam (evaluate GodotSteam vs Steamworks.NET against the installed Godot version), lobbies, invites, transport adapter for MultiplayerAPI, host authority, replication of grids/characters/ships, multiplayer persistence, shared crew stations.
Done (2026-12-21), first slice: Steam co-op as crew in the host's ship: Steamworks.NET (AppID 480) lobbies, invites
and P2P under Godot's MultiplayerAPI, ENet for tests, host authority, replicated ship/crew/nearby ships (TD-077).
Done (2026-12-21), slice 2: crew see gunfire, missiles, hits and explosions, fires, breaches and mined rocks; nearby
ships drawn with their own scene and definition (TD-079). Client-owned ships are still to come.
**Deliverable:** player-hosted Steam multiplayer.

## Cross-cutting (start when the first consumer exists)
- Immersion (2026-12-25, TD-089): no screen-space HUD. Visor projection, canopy HUD glass, caution strip and master
  caution, wrist device, terminals on their own screens; an optional one-time briefing in the world.
- Persistence: versioned saves, migrations, atomic writes, backups. First slice in Phase 3 (ship component state).
- Release builds (2026-12-25, TD-101): `export_presets.cfg` for Linux x86_64 and Windows x86_64, `Tools/build_release.sh` builds both into `build/` with Steamworks.NET/native Steam library, DiscordRPC, `steam_appid.txt`, icon and Data folder.
- Profiling before optimisation.
