# ByteNOVA — System Status

Last updated: 2026-12-25 · Phases 1–3 complete (combat foundation) · Godot 4.8.stable.mono · .NET SDK 11.0.100 (targets net10.0)

Read this first when resuming work in a new session.

## Git

- `6f8b5fa` initial commit (Steps 1–2), `f1be2b4` degenerate-tick guards, `f3bc76f` Step 3 (combat foundation),
  `db1f57d` Step 4 (combat feedback), `d8d91f3` Step 5 (AI flies player ships), then respawn/score/AI aim (see git log).
- `.github/` (release pipeline copied from another project) is excluded via `.git/info/exclude`; files left on disk (TD-027).

## Works (verified)

| System | Verified by |
|---|---|
| Build: 0 warnings, 0 errors | `dotnet build ByteNOVA.csproj` |
| Data, flight model, invariants, degenerate ticks (dt 0/neg/NaN/∞, NaN commands) | unit tests |
| Power tiers: brownout serves essential + propulsion, sheds shields then sensors/weapons; damaged reactor throttles thrust; dead reactor stays dark (no oscillation) | unit tests |
| Capacitor: shot drain, empty stops fire, recharge at rated power | unit tests |
| Weapons: cooldown, ammo, damage slows refire, destroyed hardpoint stops gun, oversized weapon rejected, shot heat, gun convergence | unit tests |
| Projectiles: hit rotated box, surface hit point, no tunnelling at 1000 m/tick, lifetime, miss, owner exclusion, determinism, lead-point intercept | unit tests |
| Hit routing: wing/engine/nose sections → nearest component, outside → nearest section, hull always damaged, shields first | unit tests |
| Sensors/lock: range × signature, integrity-scaled range, cone selection, lock timing, hold/break rules | unit tests |
| Save v1: full round trip, identical re-serialisation, `.bak` on overwrite, no temp left, corrupt → backup, version/model/slot/NaN rejection | unit tests |
| Flight + walking inside the ship under Godot physics | smoke test |
| In-engine combat: lock the drone, fire, rounds damage it, ammo/capacitor spent, no self-hits | smoke test |
| Seated HUD lock bracket, range, target shield/hull readout | rendered frames |
| Ship events: shield hit/break, hull hit with slot, single Destroyed, WeaponFired, lock started/acquired/lost, brownout start/end, bounded buffer | unit tests |
| Short range: fixed 500 m convergence misses at 120 m, lock-range convergence hits with both guns; 50 m clamp | unit tests |
| Events reach presentation in-engine, attributed to the attacker; shield ripple built on the drone | smoke test |
| Hit-confirm pip, TARGET DESTROYED, explosion + debris at 400 m, full HUD with warnings panel | rendered frames |

| AI pilot: turns toward targets in its own frame, fires only locked/on-axis/in range, requests lock, standoff, patrol, determinism | unit tests |
| Closed loop: AI Kestrel under the real flight model swings 67° onto a target and fires | unit test |
| In-engine: AI Kestrel locks the player, fires, lands hits; flies the same ship model | smoke test |

| Airlocks without teleporting (TD-083): outer hatch is a sliding panel that blocks when shut, opens at vacuum (or docked in a pressurised hangar); walking out past the doorstep hands the body to EVA, floating into an open doorway hands it to the grid, same world position and velocity; the Kestrel's dorsal pod: ladder, floor hatch, cycling chamber; unpowered airlocks work by hand; docked, a ramp from the hull top to the deck and a grid handover on it; rescuers hold their open doorway at you | unit + smoke tests (walk-throughs with a per-tick jump monitor) |
| Boarding and evacuation (TD-083): in through another vessel's hatch onto its own grid; deck gravity from its Essential power (a dead or destroyed ship is weightless); its real air (wrecks are vacuum); crates from its real hold at the cargo-bay hatch, ~25 kg under 1 g, 0.5 t weightless; abandon-ship cue (strobe, klaxon, MFD line) at critical hull, reactor lost or fire with no extinguisher; a ship destroyed with the player out of it is lost, not the player; the suit beacon calls the nearest friendly patrol, which flies its hatch to the player (decoupled approach), takes them home, and the insurer's ship waits on the pad | unit + smoke tests |
| AI wrecks (TD-081): a destroyed pirate leaves a drifting wreck with its loot, seen by AI as a hazard; a let-go crate floats on and is taken back; pirates load the den's stolen goods; save v6 | unit + smoke tests |
| Salvage (TD-075): die with cargo, revive, fly back to the drifting wreck, carry its cargo crate by crate on EVA into the own hold; adrift ships boardable; robbing costs standing; save v5 | unit + smoke tests |
| Player death (TD-066): the wreck drifts on from where the ship died with the cargo aboard; the player wakes in the last docked station's infirmary, a fresh ship clamped on its pad, fees billed, death counted | unit + smoke tests |
| AI aim wander within its skill bound; AI still lands hits in-engine (18 in 8 s at 700 m) | unit + smoke tests |

| Collisions: free bumps ≤ 3 m/s, energy-scaled damage, lethal at 100 m/s, bad inputs ignored | unit tests |
| Rocks stop rounds at the surface and shield ships behind them; no tunnelling | unit tests |
| In-engine: ship coasting at 30 m/s into an asteroid bounces off (can't pass through) and takes ~500 damage | smoke test |

| Power modes: serve order, shields-first throttles thrust, weapons-first keeps capacitor and sensors; saved; old saves load as Balanced | unit tests |
| Power order (TD-068): pilot-set order of engines/shields/systems, Essential fixed first; move-to-top, presets set it, invalid orders rejected; custom order throttles engines; saved, old saves load their preset | unit tests |
| Power screen on the console: tiers in serve order with demand and supply bars | smoke test, `--dump-mfd` |
| Factions: nearest-hostile target choice, keeps locked hostile, drops friendly, hostile-only lock | unit tests |
| In-engine: two pirates fight together and only ever lock the player | smoke test |
| Factions and reputation (TD-065): faction data, every station assigned, hostility from data and standing, pirate kills/rescues raise standing, attacks on traders lower it (one per ship per minute) until they turn hostile, clamp, save v2 round trip, v1 migration | unit tests |
| Authority patrols (TD-069): route flown back and forth, leash to the nearest leg, FRIENDLY/NEUTRAL/HOSTILE labels, authority turns hostile on repeated fire | unit tests |
| In-engine: a patrol answers a mayday at Kessin Claim and destroys the pirate; the player is paid nothing; a player kill pays reward, bounty and standing | smoke test |
| AI jumps (TD-071): idle drive goes nowhere, 1.5 AU trip arrives at the stop point in the estimate less the pre-spool, a drive destroyed in flight drops out short | unit tests |
| AI avoidance and evasion (TD-074): relative-motion hazards, time-to-stop look-ahead, full braking inside it; reaction time; boost-and-reverse from behind, beam a side shooter or missile, fight a head-on one; maneuvers held; evasion skill sets how often; skill from faction data; propellant reserve | unit tests |
| Autoplay 1,800 s: collision damage 16,223 → 0, kills 1 → 4, deaths 2 → 1 | `--autoplay=1800` |
| Docked services (TD-078): propellant at market price from stock, repair to factory condition, rearm, reload, refill; charges exactly the quote; repair first when credits are short; wrecks not repaired; free faction refit | unit tests |
| Contracts (TD-080): delivery offers from shortages and starved plants, bounty scaled by standing, hostile factions offer nothing, accept / deliver / bounty progress / deadline failure with standing, board renewal, save v6 and v5 migration | unit tests |
| In-engine: Highport short of food → delivery offered, accepted, kept through F5/F6, handed in and paid | smoke test |
| In-engine: R at Highport repairs, refuels and rearms for the quote; a patrol low on supplies flies into Kessin Claim, is refitted and comes out normally; autoplay stand-in no longer goes adrift | smoke test, `--autoplay=1800` |
| In-engine: trader drops in at Highport on its drive (no sensor contact while cruising) and flies in; released traders jump out; patrol changes duty and drops out at its Highport post | smoke test |

| Energy weapons: plasma cannon fires without ammo from the capacitor (3 shots per full charge), recharge resumes fire; groups select guns/plasma; lead speed follows the selection; bad data rejected | unit tests |
| In-engine: player's plasma cannon fires with the guns; AI fires its gun group only | smoke test |

| Missiles: hit still, crossing (150 m/s) and 3 km/s head-on targets; seeker loses targets behind it; rocks stop them; decoys seduce at their effectiveness, deterministically; launch needs lock and range; rack/dispenser reload, damage, save round trip; AI launch/decoy rules | unit tests |
| In-engine: player missile guides onto the target ship and detonates; decoy released | smoke test |

| AI avoidance: escape direction away from rocks on the flight path, ignores rocks off-path/behind/beyond look-ahead; overrides attack; missile jinks; closed loop clears a rock it would otherwise hit | unit tests |

| First-person body (TD-082): one articulated `SuitBody` for the player, co-op crew and (later) NPCs; two-bone IK legs and arms, a distance-driven gait whose planted feet never slide (walk with double support, run with a flight phase), crouch (C), head pitching on the neck plus a waist bend so looking down shows chest, legs and boots; seated hands on throttle/stick and boots on new rudder pedals; holding F reaches for the focused panel/patch/door; extinguisher and EVA crate in the hands; EVA floats with pack-nozzle glow; casts shadows, helmet shadow-only in first person with a visor rim at the view's corners; sit/stand eases over 0.7 s; wrist-display and visor mounts; height scale keeps eye, grips and reach world-fixed; co-op crew entries carry stance, pitch, carry, seat and reach (snapshot format 3) | unit tests (IK, gait, pose round trip/rejects), `--net-test` (client sees the host crouch), rendered `--stand= --look=`, `--walk`, `--crouch`, `--seated --look=`, `--extinguisher`, `--reach`, `--wrist`, `--eva --body-cam=`, `--suit-dummy=` views |
| Character and suits (TD-088): Data/Suits load and bad data is rejected; oxygen per body mass, pack acceleration/Δv as a fixed impulse over wearer + suit, walking slowed by suit mass; buying (not sold here, too poor, once only), locker order; character sanitized from saves and peers; world save v7 and v6 migration; snapshot v4 carries suit and body; the Kestrel locker changes into the EV-7 rig (oxygen, walking and body follow); a co-op client sees the host crouch in the rig it changed into; creator, suit lineup and outfitter render | unit tests, smoke test, `--net-test`, rendered `--creator`, `--suit-dummy=…,suit`, `--docked --stand=-11.5,0,-75 --look=-90,-3`, `--suit=` |
| Emote wheel (TD-094): Data/Emotes load and bad data is rejected; wheel sectors clockwise with a dead zone; start rules (controls, passenger seat, walking speed, EVA/floor, wall, suit limits, full hands, busy) and end rules; blend weights; snapshot v6 carries emote and start time; the host waves and a co-op client sees it in sync; emotes on your own body in first and third person (wheel on the visor, wave, point, clap, thumbs up, sit on the deck with the camera lowered, lean on a wall) | unit tests, `--net-test`, rendered `--emote-wheel=0`, `--emote=wave` (± `--body-cam=`), `--emote=sit`, `--emote=lean` |
| Cockpit MFDs: systems, radar (contacts, lock) and damage pages render; side screens inside the seated view | `--seated --dump-mfd` snapshots |
| Nav screen (TD-064): Halden map, destination list, mode, drive state; ETA matches a flown trip within 2 s (idle and mid-cruise, damaged, broken) | unit tests, smoke test, `--dump-mfd` |

| Field repair: stops at 60 %, restores full function and real thrust, ignores bad amounts, not on a wrecked ship | unit tests |
| Kestrel access panels reach all 17 components; holding one repairs a destroyed main engine | smoke test |

| Atmosphere: exact choked-flow decay (50 cm² halves 60 m³ in 70 s), breach merge/seal, refill from reserve, empty reserve, breaches only in pressurised sections and reachable inside, destroyed life support, save round trip; suit O2 drain, hypoxia, recovery, incapacitation | unit tests |
| In-engine: cabin hit opens a breach, cabin vents, patch points appear at each breach, holding them seals the hull, life support repressurises, pilot survives | smoke test |
| Co-op snapshots (TD-077): exact round trip incl. universe positions at 2.6 AU; malformed input rejected (truncated, trailing, NaN, empty, unknown format, too many entries); double-precision interpolation | unit tests |
| Co-op slice 2 (TD-079): snapshot v2 round trip with rounds, missiles, fires, breaches and ship scene/definition; effect batches round trip, malformed rejected; in-engine the client sees the host's gunfire (rounds in flight) and a hit effect | unit tests, `--net-test` |
| Co-op over ENet, two processes (TD-077): client connects, crew body spawns in the host's ship; 2 km/s ship motion across both peers' floating-origin shifts reaches the client exactly; client input moves only its own body; client drop removes its body, client exits clean; host quit sends the client to the menu with a message | `--net-test` |
| Client-owned ships (TD-092): the client signs for a ship, boards, flies, shoots a pirate, docks, saves; crosses on EVA into the host's ship, loses its own, wakes with a replacement; flies 1 AU from the host with rocks loaded round it; own ship answers at once, also at 75 ± 20 ms one way with 3 % loss. Open: one 2.45 m prediction outlier on the bad line; mining check not rerun after its limit was corrected | unit tests, `--coop-ships-test` (parts: default, `far`, `crew`) |
| Steam on this machine (TD-077): SteamAPI as AppID 480, relay network available, friends-only lobby created and tagged; Godot MultiplayerAPI host and client through SteamMultiplayerPeer over a Steam socket pair: 40/40 snapshot RPCs decode identically, reliable RPCs both ways; in-game `--steam-host` creates a lobby and listens; `--steam-join` enters a lobby and validates it (refuses your own) | `--steam-selftest`, manual runs |
| Discord (TD-090): join secret round trip; malformed, foreign, non-lobby and wrong-version secrets rejected; party id hides the lobby; ask-to-join accepted only with room; presence text and small image per state (docked, flying, EVA, menu, co-op wins); live against a stand-in IPC server: handshake, ACTIVITY_JOIN(_REQUEST) subscribed, presence "Docked at Veyra Highport / Solo" with logo + docked art, foreign secret ignored, request declined when solo; off in headless runs | unit tests, manual runs (stand-in server; main menu presence and launch registration against real Vesktop 1.7.2); invite between two accounts not tested |
| Production (TD-076): outpost smelter 12 t ore → 6 t metal per hour, metal price there falls; Highport fab 2 t metal + 1 t water → 0.5 t electronics; starved without metal, restarted by hauled metal; full store stops it; one big tick = many small; bad recipes rejected | unit tests |
| In-engine: an hour of game time at the docked outpost, the smelter turns ore into metal | smoke test |
| Sector streaming (TD-084): sector data validated; generated belt fields identical per seed and different across seeds, on the belt's orbit, inside their cell, clear of the start; field ids rebuild their field; load inside 100 km, unload beyond 120 km; nearest first; only deltas saved; save restore keeps fields in use, resets the rest; bad rock records rejected | unit tests |
| In-engine: Godot's RNG ported engine-free (uniform draws exact); at 10 km/s two generated fields load ahead (worker thread + 2 ms/tick budget) and unload behind without a hitch; the start field unloads at the outpost and reloads with its mined rock still cut and a rock cut while unloaded gone; nav screen offers nearby belt fields | smoke test |
| Mining (TD-073): belt data validated, yields are traded commodities; rock mass = volume × density, make-up deterministic per seed; laser only in Mining mode (weapons safe), 1 MW from Systems, 1.6 kg/s, beam energy leaves the ship, damaged laser slower; cut loads ore/ice with mass, waste stays; depleted rock gone; full hold stops the cut; depletion round trip; ore sells at the outpost; world save v4 and v3 migration | unit tests |
| In-engine: Scan reads a belt rock's make-up in a second; Mining mode cuts it into the hold (≥ 30 kg ore); dock at the Ores Mining Outpost, sell ore and ice, credits go up | smoke test |
| Pressure zones (TD-070): Kestrel cockpit + cabin; door flow choked/subsonic and continuous; breach shuts the auto-close door, cockpit holds while the cabin vents; reopened door equalises without overshoot, mass conserved; door held open vents both; per-zone save, older saves share air by volume; bad door data rejected | unit tests |
| Fire (TD-072): only components in the pressure hull burn; heavy hit on a powered component ignites, light hit doesn't; grows, burns O₂, smokes, heats, damages; spreads to the neighbour; extinguisher puts it out (CO₂ into the air); venting starves it, shut door spares the cockpit; foul air puts the suit on its own supply; brownout fault and overheating ignite; save round trip; repair clears | unit tests |
| In-engine: heavy hit starts a cabin fire, it spreads, a fire point at each; extinguisher taken off the wall puts them out; second fire starved by venting the cabin, cockpit stays at pressure | smoke test |
| In-engine: walk through the open cockpit door into the cockpit; breach shuts the door (doorway blocked, cockpit at pressure); F reopens it | smoke test |

| Highport detail (TD-096): scene built only by `Tools/highport_scene.py` — 1640 hull meshes (1003 exterior, 577 interior detail), 553 sub-resources; two docking rings (aft ring with hub/spokes/berths/clamps/radiator, equatorial ring with struts), solar wings and roof banks, radiator banks, antennas/dishes/domes/whips/dipole, lit window strips, hull greebles; interior catwalks, ladders, rails, wall panels/vents, ceiling trusses/trays, floor markings, cargo racks/tanks, concourse overhead coves, labels; generator checks hull clear of walkable zones and trim clear of every NPC route link at chest height | script self-check, smoke test |
| Station life (TD-085): layout of 69 route points all reachable; berth → exchange routed through the hangar door; 12-hour rotas (shift, meal, hour off, 8 h sleep, breakfast, hour off); hot bunking never double-books a bed, seat or spot; every Highport counter staffed all day; 06:00 handover leaves the exchange unstaffed 26 s; trader captain waits at a shut door, walks to the exchange, back to the berth 3 min before departure; walkers wait for someone in the way; bad data rejected | unit tests |
| In-engine: Highport alive with the player aboard (17 people, each with a body and a deck-grid capsule); all three counters staffed; the contracts office works at its own screen (no overlay), exchange keys ignored there; unstaffed counter won't serve; every route link clear of walls at chest height; respawn bed in the infirmary; a trader's captain walks in from the berth | smoke test |

| In-world UI (TD-089): no screen HUD (only the menus' canvas layer); the visor glass lines up with the eye (a point straight ahead lands mid-glass); seated, the canopy HUD glass lights with the boresight on it; caution strip fitted and master caution dark with nothing wrong, red after a hit through the shields; the wrist device comes up facing the eyes and turns pages; the operations terminal and the counters work on their own screens; Esc steps away | `--tutorial --briefing-test`, smoke test |
| Briefing (TD-089): starts in Highport's infirmary at the briefing spot; the medic on duty walks over (called off the rota and released after); each step advances when done: wrist, exchange counter, dealing, boarding, seat; ends after undocking and docking | `--tutorial --briefing-test`; unit tests (crew hold) |
| Tutorial replayable (TD-112): the main menu has a permanent "Play tutorial (Veyra Highport)" item; the first-time offer can be skipped and choosing it never touches the saved world | menu code (build check); `--briefing-test` covers the tutorial flow |

| EVA pack: thrust along the wearer's axes, no faster diagonally, exact match without overshoot, Δv budget, refill, NaN guards | unit tests |
| In-engine EVA: out through the hatch at the hull's point velocity, +2.40 m/s for 2.40 m/s Δv, suit oxygen in vacuum, match velocity, hatch offered within reach, back in on the deck | smoke test |

| NPC miners and agent LOD (TD-087): analytic legs end at rest; a cycle mines, sells, services; 1 s / 60 s / 1 h steps end identically; promote/demote round trips change nothing; demotion keeps damage, cargo, propellant; raids, tow, distinct rocks, save round trip | unit tests |
| Autonomous economy (TD-087): a simulated week with miners, traders and haulers: nobody stuck, a metal shortage recovered, fewer goods pinned than with nobody flying, haulers profitable; slippage pricing ends the hauling money pump | unit tests |
| In-engine: a coarse miner promoted where the model had it (0.000 m), demoted and promoted again with nothing lost, fills its hold with its own laser, flies into Kessin Claim's hangar and sells | smoke test |
| Agent LOD under roaming: miners cross full/coarse/abstract both ways every 300 s; books audited (one ship per agent, rock mass lost = mass loaded) | `--autoplay=7200 --autoplay-roam` |


| Multi-crew ship (TD-086): Petrel GS-1 mass/thrust/power sized from its parts (74.4 t dry, 2.1 g, 5.2 MW reactor short of 5.42 MW full load); six pressure zones, five doors, cycling airlock (pump to reserve, interlock, vent < 5 kPa, refill); turret slew, limits, short way round, fires along itself; station roles; shipyard purchase; AI closed loop; AI gunner rule; snapshot seats/turrets | unit tests |
| In-engine: buy the Petrel at Highport's kiosk (Kestrel joins the fleet, cargo moves, systems retargeted); board; stand in all six compartments; doors seal doorways; pilot flies, co-pilot sets power but can't fly, engineer sets power but can't lock; lift to the turret; gunner's turret trains and hits a target, view and head turn with it, reflector sight lit; access panels reach all 24 components; save/load keeps the Petrel; an AI pilot and gunner fly and fight it | `--multicrew-test` |
| Factions at war (TD-091): a simulated month: books balance hourly, stolen cargo fully accounted, pirates 0–4 and authority 1–6 ships, raids, escorts, strikes, solvent traders; deterministic; mid-month save round trip | unit tests |
| In-engine (TD-091): every pirate and patrol is an agent on a pooled hull; demote/promote in place (0.000 m); a pirate shot down is the faction's loss, no respawn | smoke test |

| Release builds (TD-101): `export_presets.cfg` presets Linux x86_64 and Windows x86_64; `Tools/build_release.sh` builds both into `build/linux` and `build/windows` with Steamworks.NET and its native library, DiscordRPC.dll, `steam_appid.txt` and the icon next to the executable and the Data folder in the pack | script run; Linux export started, menu frame captured, `--steam-selftest` reached SteamAPI init (Steam client not running); Windows export checked on disk only |

Totals: 659 unit checks across 61 sections, 203 smoke checks, 38 multi-crew checks, 16 briefing checks (2026-12-25).
| Fleet command (TD-097): `FleetOrders` parses all five order forms (names/ids, arrows); trade route buys/sells on the player's account and reports; mine-and-sell cuts rocks and sells; come-to arrives exactly in 1 s and 60 s steps; escort follows a moving player; dock-and-wait docks; promote/demote keeps the same ship state; fleet save round trip and invalid save rejected | unit tests |
| In-engine: a fleet Kestrel is promoted in loaded space, a typed "come to my position" from Highport's comms console makes it fly in and report on comms; then "escort me" makes it follow the player's moving ship | smoke test |

| Player station construction (TD-100): Data/StationModules loads all six module kinds and rejects bad data; orbit choice validates a real Kepler orbit; core placed only on the chosen orbit with a kit; exact material use (40 t metal + 8 t electronics for the core) and 1,800 s build time (one big tick = many small); modules ordered at the station terminal; built modules add market goods and production (smelter 12 t ore -> 6 t metal/h); a metal hauler delivers to the site's high bid; station program round trips in the optional v7 field and bad records are rejected | unit tests |
| In-engine: buy a core kit and choose an orbit at Highport's terminal, place the core from the cockpit on that orbit, deliver materials, the core builds in 1,800 s, a smelter is ordered and built at the station terminal, and the finished station has a walkable ship-grid hull, pad and terminal; the ship docks and the player steps onto its deck | smoke test |


## Playtest readiness review (done before Step 3)

- Seat exit: zeroes the flight command and trigger, restores flight assist on re-entry, resets the virtual stick. Standing up now resets physics interpolation (no streak).
- HUD redraws every frame; console display every 0.2 s.
- Every tick path guards dt ≤ 0, NaN and ∞; non-finite commands become zero; all divisions have validated non-zero denominators.

## Balance probe (`--autoplay`, 2026-12-19)

`godot-mono --headless --fixed-fps 60 -- --autoplay=180` puts the pirates' AI in the player's seat and prints kills,
deaths, hits, missiles, ranges, ammo and shots every 15 s (180 s of game time in ~15 s). First run: in 3-vs-1 the
stand-in dealt 3 hits (its missiles) and took 106 in 75 s; its sensors were shot out, and with no lock it stopped
fighting (the AI doesn't field-repair). The stand-in aims within 0.3–0.7° but spent most of its early rounds at
2–3 km, where 0.4° of aim wander misses a 3 m target. First tuning pass (TD-044): pirates join in waves (now, +60 s, +120 s),
Kestrel hull 1500 → 700, shield regen 20 → 8/s. Result: a 1-vs-1 opening; ships die (5 player deaths in 5 min at hull 700);
a single ship can now break shields (the stand-in took a pirate to 78 % hull and shot out its sensors). Still open: the
stand-in loses about 2:1 once two pirates are in; two "deaths without hits" turned out to be a rock ramming (fixed: AI
avoids rocks by their largest radius) and a respawn straight into a second death (fixed: a respawn teleport no longer
counts as a collision). Judge the rest with a human play-test.

## Not verified

- **No human play-test.** Firing with the mouse, T lock, F5/F6, lead marker, shake feel and audio levels are untested by hand.
- Audio was not listened to (headless/movie runs); cues are generated and wired but their mix is unverified.
- Shield ripple shader and cockpit shake not visually confirmed (ripple builds and receives hit params; shake is code-reviewed only).
- Movie captures under the tiling window manager crop the HUD (the window is taller than the capture), so the telemetry panel isn't in the frames; the code path was confirmed by instrumentation.
- Windows release build runs on Windows (TD-101 exports it and checks its files on disk, but has not started it there).
- Steam self-test from the exported Linux build with the Steam client running (TD-101: init is reached, Steam was not running).

## Known limitations

- Ship save v1 does not include pose/velocity, projectiles or locks.
- Projectile sweep ignores target motion within a tick; tracers are not interpolated.
- Propulsion power sizing is conservative (assumes engines + RCS at full draw together).
- AI: no NPC body in the seat; evasion and avoidance are rule-based, no teamwork (TD-074); AI ships resupply at their base (TD-078). Three pirates can focus
  fire: balance not tuned by hand.
- Hull-hit sparks are 4–8 cm and invisible beyond ~100 m (the hit pip covers long range).
- Placeholder synthesised audio; no positional audio by design (TD-030).
- Earlier limitations still apply: no doors/EVA, no floating origin, placeholder art.

## Next (after review)

1. Play-test Steps 3–4 by hand (feel of shake, audio mix, effect sizes at range).
2. ~~Physical power-distribution console~~ done as a cockpit power screen with seated keys (TD-068).
3. AI evasion and difficulty tuning by hand; missiles/countermeasures.
4. Save v2 with pose/velocity once a universe save exists.

## Commands

```bash
godot-mono --headless --path . -- --tutorial --briefing-test   # in-world UI and briefing
dotnet build ByteNOVA.csproj
dotnet run --project Tests/ByteNOVA.Tests
godot-mono --headless --path . --import
godot-mono --headless --path . -- --smoke-test
godot-mono --headless --path . -- --multicrew-test   # multi-crew ship (TD-086)
godot-mono --path . --write-movie /tmp/frames/f.png --fixed-fps 30 --quit-after 60   # visual check
```
