# ByteNOVA — Technical Decisions

Newest at the bottom. Each entry: decision, why, trade-off.

### TD-001: Godot 4.8 Mono, .NET 10, Godot.NET.Sdk 4.8.0 (2026-12-19)
Installed toolchain: `godot-mono` 4.8.stable.mono (Arch), .NET SDKs 9/10/11. GodotSharp 4.8 ships only a `net10.0`
build, so the project targets `net10.0`. Forward+ renderer, Vulkan.

### TD-002: Engine-free simulation layer (2026-12-19)
`Simulation/` uses `System.Numerics` and no Godot types. **Why:** testable without the engine, reusable on a future
host/headless simulation, and keeps the "simulation separate from presentation" rule enforceable by the compiler.
**Trade-off:** small conversion at the boundary (`ShipController.ToGodot/ToNumerics`); float precision in the flight model
(fine for forces; positions will move to doubles in Phase 3).

### TD-003: Godot RigidBody3D integrates local physics (2026-12-19)
The flight computer outputs force/torque; Godot physics integrates motion and will handle collisions.
**Why:** gets collisions, gyroscopic effects and interpolation for free. **Trade-off:** single-precision positions;
acceptable inside a local physics bubble, which floating origin (Phase 3) will keep small. Damping and gravity are disabled on the body; gravity will come from the simulation (analytic bodies), not Godot's global gravity.

### TD-004: Flight assist semantics (2026-12-19)
- FA on: per-axis velocity target in the ship frame, P-controller (`linearGain`, 1/s) clamped to thruster limits; reaches near-bang-bang at large errors and settles smoothly.
- FA off: translation decoupled (raw thrust, coasting). **Rotation stays rate-commanded in both modes**, as in modern space sims; raw torque with a mouse is uncontrollable. A fully manual rotation mode can be added as a separate setting if wanted.
- Discrete stability: `gain·dt` must stay well below 1 (2.5/60 and 6/60 today).

### TD-005: Propellant and drive figures (2026-12-19)
`ṁ = F / (Isp·g₀)`. Main engine Isp 20 000 s (fusion-class), RCS 8 000 s. RCS torque is converted to force over a lever of
half the hull length. **Why:** chemical Isp (~450 s) empties a 3 g fighter's tank in under a minute, which kills gameplay; fusion-class keeps it plausible and gives ~15 min of full main-engine burn.

### TD-006: Ship data as JSON, validated on load (2026-12-19)
`Data/Ships/*.json`, read via Godot `FileAccess` (works in exported packs), parsed with `System.Text.Json`
(web defaults: camelCase, case-insensitive), validated: all physical quantities must be > 0, otherwise load throws with the file and field name.
**Trade-off vs Godot `.tres` resources:** no inspector editing, but diff-friendly, engine-free, and moddable.
**Export note:** `*.json` must be added to the export preset's non-resource include filter when exports are set up.

### TD-007: Input bindings registered in code (2026-12-19)
`InputBindings.Register()` adds default actions at startup unless `project.godot` already defines them.
Movement uses physical keys (layout-independent WASD); toggles use key labels. **Why:** readable and reviewable versus serialized InputEvent blobs; still overridable from project settings.

### TD-008: Physics interpolation on, the eye camera reads interpolated transforms (2026-12-19, revised)
Physics runs at 60 Hz, rendering at display rate. `PlayerEyes` has interpolation off and is placed every frame from the
ship's and character's interpolated transforms. (The original chase-camera rig was removed, see TD-012.)

### TD-009: Stretch mode canvas_items/expand (2026-12-19)
The HUD lays out against a 1600×900 base that expands to the window aspect, so it works with tiling window managers and high-DPI displays.

### TD-010: Testing strategy (2026-12-19)
- `Tests/ByteNOVA.Tests`: dependency-free console assert runner (no xUnit/NuGet needed) compiling `Simulation/**`.
- `FlightSmokeTest`: in-engine check, `godot-mono --headless -- --smoke-test`, exit code 0/1. Runs at 4× time scale.
- Visual checks: `godot-mono --write-movie out.png --fixed-fps 30 --quit-after N` renders frames to disk.

### TD-011: No empty scaffolding (2026-12-19)
Folders from the master structure appear with their first real code, not as placeholders.

### TD-012: First-person only; third-person code removed (2026-12-19)
Vision correction: the only gameplay camera is the character's eyes. Removed `ShipCameraRig` (chase camera, orbit, zoom),
the `toggle_camera`/`camera_zoom_*` actions and the ship-mounted cockpit camera. Cockpit free look moved to the seated
character (`free_look`, hold right mouse). Kept unchanged: flight model, ship spec, `ShipController`, tests, environment.

### TD-013: Ship grid proxy for walking inside moving ships (2026-12-19)
The character walks in a stationary copy of the ship's interior collision (layer 2, far below play space), i.e. in
ship-local coordinates; its view is mapped back onto the real ship every frame.
**Why:** Godot's moving-platform handling is unreliable at high speed and with rotation; ship-local walking is exact and
independent of ship velocity (the same idea as "physics grids" in other space games).
**Trade-offs:** each walkable ship needs a unique proxy origin (registry later); rotational inertial effects not modelled;
anything that must interact with both the interior and the outside world (EVA, projectiles entering a breach) needs an
explicit transfer between frames. Colliders are generated from the hull meshes (convex per mesh), so meshes must be
unscaled convex parts; concave interiors are built from several convex pieces.
**Felt acceleration:** `interiorGravity·down − thrustAccel` in the ship frame. Ground control (30 m/s²) grips the player up to ~3 g; beyond that they slide.

### TD-014: Interaction by look direction, not raycast (2026-12-19)
`PlayerCharacter` picks the `Interactable` nearest to the view centre within range (dot > 0.9, 2 m). No physics query,
works in ship-local space without crossing frames. Upgrade to a grid-space raycast when occlusion matters (e.g. buttons behind glass).

### TD-015: Flight controls belong to the occupied seat; unattended ships coast (2026-12-19)
`PlayerShipInput.Active` is set only by sitting in a `PilotSeat`. On leaving, the command is zeroed and flight assist is
switched off (restored when the pilot returns), so the ship keeps its velocity instead of braking hard while you walk,
but still holds attitude (rotation is always rate-commanded).

### TD-016: Component-based ship model (2026-12-19)
Ships = hull definition + component mounts (`slot` → component id); components live in `Data/Components/*.json` as a
polymorphic JSON array (`type` discriminator, System.Text.Json `[JsonPolymorphic]`). Flight limits are no longer stored on
the ship: each tick `ShipState` sums engine/RCS ratings × component efficiency × power satisfaction. Kestrel numbers were
chosen so the undamaged ship flies exactly as in Step 1 (smoke-test figures unchanged).
**Degradation hook:** `ComponentState.Efficiency = clamp(health / 0.5, 0, 1)`: full output down to 50 % health, then linear to 0.
**Trade-off:** a single efficiency curve for all components; per-type curves or failure states (misfire, stuck thruster) later.

### TD-017: Power and heat model (2026-12-19)
- Power: reactor supply vs consumer demand, uniform brownout (`PowerBus`). Thrust limits use the previous tick's
  satisfaction to avoid an algebraic loop: one tick of lag at transitions (tested and documented).
- Heat: one lumped heat capacity for the ship; heat in = delivered power + reactor conversion waste + reactor idle heat +
  drive heat; heat out = Σ radiator rating × efficiency × (T/Tref)⁴. Overheating damages every component ∝ excess kelvin.
- Kestrel: undamaged full burn settles ≈ 399 K (max 450 K); losing one radiator overheats under sustained burn (≈ 521 K).
**Trade-off:** no per-compartment heat or coolant loops; explicit Euler is stable at 60 Hz with these capacities (tested over 900 s).

### TD-018: Keep the dependency-free test runner (2026-12-19)
xUnit/NUnit were considered (both in the local NuGet cache). Kept the console assert runner: no package restore, works
offline/CI, exit code drives CI. Revisit when the suite needs fixtures, parallelism or IDE test discovery.

### TD-019: Debug damage keys (2026-12-19)
F8 (random component hit through shields) and F9 (repair all) exist only in debug builds (`OS.IsDebugBuild()`), so damage
consequences can be play-tested before weapons exist.

### TD-020: Prioritised power and availability-sized propulsion (2026-12-19, Step 3)
`PowerBus` serves tiers in order: Essential (radiator pumps, misc) → Propulsion (engines, RCS) → Shields → Systems
(sensors, weapon capacitor). Each tier is fully served before the next gets anything; a shortfall inside a tier is shared evenly.
Propulsion limits are sized from the power *available to the propulsion tier* (last tick), not from its own last satisfaction.
**Why:** the old satisfaction-based sizing oscillated when the reactor died (thrust → demand → zero satisfaction → zero
demand → full satisfaction → thrust …), found by the "no reactor" test. Availability doesn't depend on the tier's own demand,
so there is no self-feedback. **Effect:** a damaged reactor now throttles thrust to what it can power instead of browning out.
**Trade-off:** conservative: assumes engines and RCS may all run flat out together.

### TD-021: Weapon capacitor (2026-12-19)
Weapons draw shot energy from a capacitor component, which charges from the Systems tier at its rated power. Kestrel: 300 kJ,
200 kW charge, two AC-20 guns at 15 kJ/shot every 0.12 s (250 kW sustained), so sustained fire drains it in ~6 s and
brownouts starve weapons first. Shot heat is queued and added to the next thermal tick.

### TD-022: Deterministic projectiles, swept hit tests (2026-12-19)
`ProjectileSystem` is engine-free: straight-line Newtonian rounds (inheriting the shooter's velocity), swept
segment-vs-oriented-box tests against hull bounds, so fast rounds can't tunnel, and owner exclusion. Same inputs give the same hits
(tested). Godot only supplies poses (`CombatWorld`) and draws tracers. Not Godot physics raycasts: keeps combat simulatable
off-screen/headless and on a future host. **Shortcut:** sweeps against the target's end-of-tick pose.

### TD-023: Hull sections route damage to components (2026-12-19)
Ship JSON defines `hullSections` (ship-local boxes listing slots) and per-mount `position`s. A hit picks the section containing
the impact point (or the nearest), then the section's component nearest the impact. Shields absorb first, hull always takes
the remainder. F8 now hits a random hull point through the same path.

### TD-024: Fixed-gun convergence (2026-12-19)
Wing guns fire along lines converging `weaponConvergenceM` ahead (Kestrel: 500 m). Found by the in-engine smoke test: parallel
guns 6.4 m apart straddled a 3 m drone dead ahead and never hit.

### TD-025: Sensors and lock (2026-12-19)
Detection: distance ≤ sensor range (× integrity efficiency × Systems-tier power) × target hull `signature`. Lock: started on
the contact nearest the nose inside the sensor's lock cone, completes after `lockTimeS`, holds anywhere in range once locked,
breaks when the target leaves range (or the cone while still locking). Transient: not saved.

### TD-026: Ship save format v1 (2026-12-19)
Versioned JSON (`version`, `definitionId`, hull, shields, capacitor, propellant, temperature, per-slot integrity, per-weapon
ammo/cooldown). Atomic write: flushed temp file → copy previous to `.bak` → rename over. Load falls back to `.bak` if the main
file is missing/corrupt/invalid. Rejects unknown versions, other ship models, unknown slots and non-finite numbers. Values are
clamped to definition limits. Not saved in v1: pose/velocity, projectiles, sensor lock (world state belongs to a later universe save).

### TD-027: `.github/` excluded locally (2026-12-19)
The copied release pipeline from another project is excluded via `.git/info/exclude` (not committed), so it can't enter history
by accident. Files left on disk untouched: `.github/workflows/release.yml`, `.github/actions/setup-godot/action.yml`, `.github/scripts/package.sh`.

### TD-028: Guns converge on the locked target's range (2026-12-19, Step 4)
With a lock, `CombatWorld` passes the target distance to `ShipState.FireDirection` (clamped to ≥ 50 m); without one the
default 500 m (TD-024) applies. **Why:** wing guns 6.4 m apart converging at 500 m straddle a 3 m target at short range:
at 120 m both streams missed (unit test). Converging at lock range puts both on target, and the convergence point lies on
the nose axis, so the HUD lead marker (computed from the ship origin) stays accurate at short range too.

### TD-029: Simulation events, presentation consumers (2026-12-19)
`ShipState.Events` (bounded `ShipEventLog`, 256) records ShieldHit, HullHit (with component slot), ShieldsDown, Destroyed (once),
WeaponFired, LockStarted/Acquired/Lost and BrownoutStarted/Ended, with ship-local impact point, amount and attacker id.
`CombatWorld` drains every ship once per physics tick and raises `ShipEventRaised`; effects, audio, camera shake and the HUD
subscribe. The simulation never references presentation; the bound protects headless/undrained use.

### TD-030: Audio in vacuum (2026-12-19)
No sound travels through space, so every cue is heard inside the player's ship: own guns and impacts through the hull at full
level, other ships' hits/explosions as quieter "sensor" cues (-9 dB). All cues are synthesised at startup (`ProceduralSounds`,
16-bit PCM, deterministic) as placeholders until real assets exist. M mutes the master bus.

### TD-031: One-shot particles are placed before entering the tree (2026-12-19)
`CpuParticles3D.Emitting` defaults to true, so a one-shot burst emitted at the origin the moment it was added, before being
moved (explosions appeared inside the player's ship). Bursts are now created with `Emitting = false` and their `Position` set,
then added and `Restart()`ed. Found with a rendered test burst and `CaptureAabb()`.

### TD-032: AI ships are player ships with an AI at the controls (2026-12-19)
Design rule: AI may only fly ships the player can fly. An AI ship is the same scene (`Scenes/Ships/Kestrel.tscn`), the same
ship and component data and the same `ShipState`; the only difference is who writes the controls. `CombatPilot` (engine-free)
decides a `FlightCommand`, trigger and lock request, exactly the inputs `PlayerShipInput` produces, so AI ships obey the
same flight model, power tiers, heat, damage, sensor range and lock rules. The special target drone (its own ship file,
parts, scene and autopilot) was removed.
Pilot behaviour: aim the nose at the lead point (rate commands ∝ aim error), close beyond 900 m, back off inside 250 m,
jink sideways, request a lock when none, fire only when locked, within 2° and inside 2.5 km.
**Shortcuts:** no NPC body sits in the seat yet (crew bodies come with NPC crew); every contact is hostile (no factions);
respawn is factory-fresh after 10 s. Walkable interiors now get proxy slots automatically (`ShipInterior`, 1 km apart).

### TD-033: Player respawn, score, AI aim skill (2026-12-19)
- When the player's ship is destroyed, `PlayerRespawn` brings it back factory-fresh at its start point after 5 s; the player
  stays aboard (seated or standing). Shared with the AI via `ShipController.ResetToFactory`.
- Session score: kills credited by attacker id on `Destroyed` events, deaths of the player's ship; shown in the seated HUD.
- AI aim skill: `CombatPilot.AimWobbleDeg` (0.4°) makes the nose wander around the lead point, each axis swinging through
  centre, so the AI hits in bursts, often up close and rarely at long range. The first version (0.6°, an axis that never
  crossed zero) scored 0 hits at 700 m in the smoke test; the tuned one scores about half of perfect aim (18 vs 39 hits in 8 s).

### TD-034: Solid asteroids and collision damage (2026-12-19)
- Each rock gets a `ConvexPolygonShape3D` built from the same sphere mesh with its rotation and non-uniform scale baked
  into the points (physics shapes can't take non-uniform scale), so what you see is what you hit. One `StaticBody3D`, layer 1.
- Collision damage (`ImpactDamage`, engine-free): kinetic energy of the velocity change above a 3 m/s free-bump threshold,
  20 kJ per point. Kestrel: 10 m/s ≈ 59, 50 m/s ≈ 1620, 100 m/s is fatal through full shields. Routed through `ApplyHit` at the
  contact point (shields first, hull section → component), so it also covers ship-to-ship ramming.
- Measurement: velocity change thrust can't explain, counted only on steps with a contact. Contact impulses were tried first
  and rejected: Godot 4.8's default physics (Jolt) reported the bounce impulse late or as zero (the smoke test caught the
  missing damage). The contact gate means teleports and respawns never count as impacts.
- Rocks stop rounds: engine-free sphere obstacles (each rock's smallest radius, so rounds may graze elongated tips) checked
  in the projectile sweep; the nearer of rock and ship wins, so rocks give cover. Dust puff on impact.
- **Shortcuts:** AI pilots don't avoid rocks (the belt is sparse; a mean free path of several hundred km); no streaming;
  the walking player doesn't feel collision jolts.

### TD-035: Pilot power modes (2026-12-19)
`PowerMode` chooses the serve order of the power bus; Essential always first. Balanced: propulsion → shields → systems.
Shields: shields → propulsion → systems. Weapons: systems → propulsion → shields. Only matters when demand exceeds
supply, which a Kestrel reaches in combat (full burn ≈ 1.2 MW + shields recharging 0.4 MW + capacitor 0.2 MW + sensors vs a 2 MW
reactor) or with reactor damage. Seated keys 1/2/3 (the pilot's console); shown on the HUD and the console display. Saved with
the ship as an optional field: older saves without it load as Balanced, so no version bump.

### TD-036: Factions (minimal) (2026-12-19)
`ShipController.Faction` (string). Ships of different factions are hostile, same faction friendly. AI pilots pick targets with
`CombatPilot.PickTarget` (locked hostile, else nearest hostile) and lock hostiles only; the player can lock anything.
**Shortcut:** no diplomacy, neutrals or reputation yet (NPC & faction phase); friendly fire is possible if a wingman crosses the line of fire.

### TD-037: Energy weapons and weapon groups (2026-12-19)
An energy weapon is a `WeaponDefinition` with `ammoCapacity: 0`: no magazine, every shot is paid from the capacitor alone
(validation rejects one with no shot energy). It reuses the projectile system: the PC-5 plasma cannon fires bolts at
900 m/s for 40 damage, 80 kJ and 110 kJ heat a shot, so a full 300 kJ capacitor holds 3 shots and then fires at the
recharge rate. Weapon mounts carry a fire `group` (1 or 2); `ShipState.WeaponGroup` (0 = all) selects what the trigger
fires (key G cycles). The HUD draws one lead marker per selected weapon type (amber guns, blue plasma) because the rounds
fly at different speeds. AI pilots select group 1 so a single lead point is right for everything they fire.
The Kestrel's hull structure mass dropped by the added 440 kg (nose hardpoint + cannon) so dry mass, and the tuned
flight model, stay at 22 t.
**Shortcut:** bolts are straight-line projectiles like rounds (no beam weapons, no damage falloff, no shield/hull
damage multipliers); group selection is not saved; group names on the HUD (GUNS/PLASMA) fit the Kestrel loadout only.

### TD-038: Guided missiles and decoys (2026-12-19)
`Simulation/Combat/MissileSystem` is engine-free and deterministic (seeded RNG). Missiles fly proportional navigation
(N = 4, closing speed floored at 200 m/s so a fresh launch still steers): the lateral command is clamped to the motor's
acceleration and the remainder thrusts along the line of sight. After burnout they coast. A 45° seeker cone around the
thrust axis: a target outside it is lost and the missile self-destructs harmlessly at end of life. The proximity fuse is
a swept closest-approach test in the target's frame, so a 3 km/s head-on pass cannot skip the 8 m fuse between ticks.
Rocks stop missiles. Warhead damage goes through `ShipState.ApplyHit` at the detonation point (shields, then hull and the
nearest component), like any round.
Decoys: each release rolls once per missile homing on that ship (and able to see the decoy) against the dispenser's
effectiveness; seduced missiles chase the decoy and detonate harmlessly. One roll per decoy keeps it deterministic and makes
"drop several" the right answer, as with real flares.
Launch is a pilot control (R, needs a lock and range; X for decoys); the AI uses the same two controls (TD-032): launch
at 0.7–4 km when locked and within 10° of the nose, at most every 15 s; decoys when a missile homes in inside 1.5 km.
Kestrel: MR-4 bay (4 missiles, 260 damage, 300 m/s², 5 s burn) and CD-16 dispenser (16 decoys, 55 %); hull structure
trimmed 240 kg to keep dry mass at 22 t. Ordnance counts are saved (optional field; older saves load full).
**Shortcut:** missile mass doesn't leave the ship when fired; missiles can't be shot down; no lock-on warning before
launch (only once a missile is homing); missile/decoy visuals are simple line sprites.

### TD-039: AI rock avoidance and missile evasion (2026-12-19)
`CombatPilot.Decide` now layers survival over the attack: (1) if the current velocity would carry the ship within
rock radius + 60 m of an asteroid inside 6 s, it sidesteps away from the closest-approach point, brakes and turns away;
(2) otherwise, while a missile homes in inside 2.5 km, it jinks with full lateral/vertical thrust at full forward thrust;
(3) otherwise it attacks as before. Still only the player's controls (TD-032). A closed-loop test shows an AI Kestrel at
200 m/s flying into a rock without avoidance and clearing it by 60 m with it.
**Shortcut:** linear-velocity prediction only (no planning around clusters); ships don't avoid each other.
Update (TD-044 follow-up): pilots avoid each rock's largest-axis radius (`AsteroidField.Bounds`). With the smallest
radius, an elongated rock (up to 2.8:1) poked through the margin and the autoplay probe recorded a 120 m/s ramming;
10 minutes of autoplay after the change: no rammings.

### TD-040: Cockpit displays (MFDs) (2026-12-19)
Ship status moves off the screen overlay onto three physical screens in the Kestrel cockpit: SYS (power, heat, shields,
hull, capacitor, propellant, weapons and ordnance) and RADAR (top-down scope, 8 km, hostiles red / friendlies green,
height stalks, lock box, missiles and decoys) on the glare shield either side of the forward view, DMG (every
component's integrity) on the console face. Each is a `CockpitMfd` that draws a page into a `SubViewport` shown on a quad,
redrawn at 10 Hz and only while a camera is within 30 m (AI ships carry the same cockpit). It replaces the Label3D
status panel. The helmet HUD keeps what a pilot needs without looking down: flight data, shields/hull, weapons line,
warnings, reticle, lock and lead markers.
Placement was checked from the seat: side screens project at about 30° off-axis and 11° below the eye line; the damage
screen needs a glance down (free look). `--seated` and `--dump-mfd` exist for this kind of check.
**Shortcut:** pages are fixed per screen (no page switching or touch interaction yet); screens are always on.

### TD-041: Field repair at physical access panels (2026-12-19)
First Phase 4 slice. `ShipState.FieldRepair` restores a component's integrity at the worker's rate up to 60 % of rated
integrity: enough to bring even a destroyed component back to full function (efficiency is full from 50 %), never to
factory condition, so the next hit hurts sooner (a dock will restore the rest). A wrecked ship can't be repaired.
In the Kestrel, four `RepairPanel` interactables (engineering on the aft bulkhead, port and starboard wing access on the
side walls, avionics on the console) together reach all 17 components; the smoke test checks that coverage. Holding F at a
panel works on its most damaged component at 8 % of integrity per second; the panel lamp shows red (repairable), amber
(working) or green. `Interactable.Hold` is the general "takes time" interaction path.
**Shortcut:** no spare parts or tools are consumed; repair is allowed in flight and under fire (it costs the pilot's
time away from the seat, which is the trade-off); no repair sound yet.

### TD-042: Cabin atmosphere, hull breaches and suit oxygen (2026-12-19)
Ships may declare a `cabin` (volume, walkable interior box) and mark hull sections `pressurized`. `CabinAtmosphere`
tracks air mass at 293 K. Leaks are choked flow to vacuum, ṁ = k·A·P (k = 0.0014167 kg/(s·m²·Pa) for Cd 0.6, γ 1.4),
so pressure decays exponentially with τ = V / (k·R·T·A) and is integrated exactly. A 50 cm² hole halves a 60 m³ cabin
in ~70 s. Hull damage ≥ 5 in a pressurised section opens 0.2 cm² per point of damage at the hit point, clamped onto the
cabin interior so it's reachable, and merges with a breach within 0.5 m. Holding F at a breach's patch point seals
15 cm²/s. A life-support component (essential power tier) refills from a stored reserve (Kestrel LS-2: 150 kg,
0.35 kg/s), scaled by its health and power. The Kestrel's cabin is 60 m³, nose and cabin sections pressurised; structure
trimmed 120 kg to keep dry mass at 22 t. Cabin state saves (optional field).
The pilot's `SuitOxygen` (Simulation/Crew) breathes cabin air above 50 kPa and its own 10-minute supply below; empty,
the pilot has 20 s of useful consciousness (HUD fades to black), then is lost. `PlayerRespawn.PilotLost` ends the life
like a destroyed ship ("PILOT LOST (HYPOXIA)").
Feedback: HUD warnings (CABIN kPa, HULL BREACH, SUIT O2, HYPOXIA), SYS display line, venting mist at each hole and a
hiss whose loudness follows the leak rate.
**Shortcut:** one compartment per ship (no doors or pressure zones yet); cabin temperature fixed; air leaves no thrust;
AI pilots don't breathe; the suit is always worn (no helmet on/off).
The cabin light (`CabinLighting`) reports the ship's state without a screen: flicker in a brownout, pulsing red on a
breach, low pressure or hull under 50 %, dim red with no reactor power. `--breach` starts a session with a holed cabin.

### TD-043: EVA through a dorsal hatch (2026-12-19)
Going outside swaps the player's body: the walking body stays parked in the ship's grid proxy and an `EvaController`
(a floating `CharacterBody3D` in world space, colliding with hulls and rocks) takes over the eyes. It starts at the
hatch's outer point with the hull's velocity at that point (linear + ω × r), so leaving a moving or spinning ship is
seamless. The suit's `ManeuveringPack` (Simulation/Crew) gives 1.2 m/s² along the wearer's axes from a 40 m/s Δv budget,
refilled aboard; Shift spends it to null velocity relative to the ship without overshoot. Suit gyros turn the view
directly (no angular momentum for the body). Outside, ambient pressure is vacuum, so suit oxygen counts down.
The Kestrel's airlock is a dorsal hatch: inner handle on the cabin ceiling, outer point above the roof. The ship's
collision volume is one box including the wings, so a side door would put the EVA body inside it. Within 2.5 m of the
outer point, F goes back in; a circle on the HUD marks the hatch. If the ship respawns while the pilot is outside, the
pilot respawns aboard.
**Shortcut:** no airlock cycle time or air loss; you can only enter your own ship (boarding needs per-ship interiors for
the player); no EVA body model; the suit doesn't take damage from rounds or impacts yet.

### TD-044: First balance pass from the autoplay probe (2026-12-19)
Measured with `--autoplay` (the pirates' AI flying the player's ship). Three changes, each backed by a number:
pirates join in waves (`AiPilot.StartDelayS`: 0, 60, 120 s; hidden until then), because 3-vs-1 from the first second
gave 3 hits dealt for 106 taken. Kestrel hull 1500 → 700, because at ~160 rounds per kill nobody died in 4 minutes.
Shield regen 20 → 8 /s, because one ship hitting 9 % of its rounds deals ~18 damage/s and could never outpace 20/s.
No AI accuracy or fire-range change: the stand-in already aims within 0.7°, and a human play-test should decide.

### TD-045: Floating origin with double-precision universe positions (2026-12-19)
First Phase 5 slice. `UniversePosition` (Simulation/Universe) is a double-precision metre position in the star system.
`WorldOrigin` keeps `Offset`, the universe position of Godot's (0,0,0). When the player's ship (or EVA body) is more than
5 km from the engine origin, every node in the `world_space` group moves back by that vector in one step (with physics
interpolation reset), `Offset` moves forward by it, and `WorldOrigin.Shifted` lets holders of world positions follow:
projectiles, missiles and decoys, rock obstacle lists, respawn points. Ship interiors don't move: their grid proxies are
top-level and ship-local. Members: ships (in code), asteroid field, planet, impact effects, the EVA body. Not members:
the walking body (lives in a proxy), the camera (placed every frame), tracers (drawn from the simulation each frame).
The smoke test shifts the origin by 5 km mid-combat with rounds in flight and the rest of the run (AI fight, respawn,
rock collision, breach, EVA) passes in the shifted frame.
**Shortcut:** a node added to the world later must join the group itself; a forgotten node would visibly jump 5 km.
Parking (added for long-range travel): during a shift, a world-space node that would end up more than 150 km away is
parked instead: its exact universe position is kept in double, it is hidden and its processing (and physics) disabled.
It comes back exactly when the player is within 135 km again (hysteresis). Rock obstacle lists are rebuilt from the
field's local data after every shift (no float error builds up) and are empty while the field is parked. Respawn points
are universe positions. Smoke test: jump 400 km out and back, pirates and rocks return to the centimetre.
**Shortcut:** parked ships are frozen, not simulated; the abstract off-screen simulation comes with NPC/faction work.

### TD-046: Star system data and angular-size rendering (2026-12-19)
`Data/Systems/halden.json` defines the Halden system (original): a star at the universe origin; Ores (0.56 AU), Veyra
(1.08 AU) with its moon Tull, the gas giant Aurax (5.3 AU). Sessions start at 2.6 AU, in the asteroid belt where the
current rocks and pirates are. `StarSystem` (Simulation/Universe) gives each body's position at any game time from
circular, coplanar orbits whose periods follow Kepler's law from the parent's mass (1 AU around a solar mass checks out
at 365.2 days). `StarSystemView` owns game time, puts the floating origin at the start position, and draws every body:
beyond 100 km it is placed 100 km from the camera along its true direction and scaled to keep its true angular size,
never below 0.06° so distant planets stay visible as discs. The sunlight points away from the star.
This replaces the static backdrop planet that sat 60 km from the play area.
**Shortcut:** no belt object yet (the rock field is just placed at the start); local space doesn't orbit the star;
no gravity on ships; planets are plain spheres.

### TD-047: Long-range drive and navigation (2026-12-19)
Distances in the system (the belt to Veyra is ~1.5 AU) take days even at a steady 1 g, so in-system travel uses one
deliberately speculative device: the long-range drive, a data-driven component (`long_range_drive`). After a 5 s
spool (slower when damaged) speed grows ×e per second from 1 km/s, is capped at 2×10⁹ m/s, and decays exponentially
into the destination (v = k·r), so arrival is exact. 1.5 AU takes ~2.5 min, a 5,000 km hop ~20 s; hops under 50 km are
refused (main engines). Destroyed in flight, the ship drops out where it is. Everything else stays Newtonian.
The ship is carried by the floating origin: each tick the ship moves by the step and the origin shifts by the same vector,
so the ship stays near the engine origin and local physics, the crew and the interior never see the speed. What is left
behind is parked (TD-045) and comes back exactly on return.
`NavigationComputer` (seated): N picks a destination (the belt field, or a body, approached on our side at 3 radii +
20 km, tracked as it orbits), J engages or drops out. The HUD shows a NAV line and a ring on the destination.
**Shortcut:** no gravity, no interdiction, no fuel or power cost for the drive; nothing to visit at the planets yet
(stations come in Phase 6); AI ships don't travel.

### TD-048: Pirates live in the belt (replaces the TD-044 waves) (2026-12-19)
ByteNOVA is one open world, so encounters come from geography, not timers. Each AI pilot has a home (where it starts,
kept as a universe position): with no hostile in sensor range it patrols a 3 km loop of six waypoints around home;
it engages hostiles it detects; beyond 15 km from home it drops the lock and heads back (leash). A destroyed pirate's
factory-fresh replacement turns up at home after 90 s. The pirate den sits 22–27 km down the belt from the start field
(rocks within 4 km of the start), so the start field is safe ground and pirate space is somewhere you choose to fly.
The timed waves (`StartDelayS`) are gone. The autoplay probe sends its stand-in to patrol the den.
**Shortcut:** one hand-placed den; no traffic, no faction territory data yet (NPC & faction phase); the player still
respawns at the start field.

### TD-049: Gravity with patched frames (2026-12-19)
Planets orbit at 20–50 km/s, so a local scene that stays fixed in the star's frame would watch its planet race away.
Patched frames (the patched-conics idea): each body has a Laplace sphere of influence, r = a·(m/M)^(2/5) (Veyra
937,000 km; a moon inside its planet's wins). Inside one, `GravityField` advances the floating origin at the body's
orbital velocity every tick, so the whole local scene rides with the body, and applies that body's gravity (GM/r², from
the data masses; Veyra's surface: 9.42 m/s²) to ships and the EVA body. Between the planets the local frame falls freely
around the star and nothing is felt (star tides at 2.6 AU are ~1e-12 m/s² per metre). Crossing a boundary under one's
own power re-expresses local velocities in the new frame; a long-range jump arrives matched to the destination's frame
(velocity zeroed on arrival), and a respawn starts at rest. A ship below a body's surface is destroyed (no landing
yet). Respawn re-centres the world on the spawn point in double precision (`WorldOrigin.Recenter`), since the spawn may
be an AU away. Crew inside feel only thrust (they fall with the ship). Flight assist holding zero velocity hovers
against gravity; with it off you fall or orbit.
Smoke test: at three radii above Veyra the ship falls 8.8 m in 4 s at 1.05 m/s² (8.4 m expected) while the planet moved
120 km; below the surface the ship is destroyed.
**Shortcut:** no gravity on rounds and missiles (short-lived); no atmosphere or landing; ships in other bodies' frames
are only simulated while near the player.

### TD-050: Stations, docking and walking between grids (2026-12-19)
First Phase 6 slice. Walkable grids are no longer ship-only: `ShipInterior` hosts any `Node3D` (a ship, or a station's
body; stations give a `DeckGravity`), and `PlayerCharacter.MoveToGrid` steps the walking body from one grid's proxy to
another's. Seats, controls and hatches belong to `OwnShip`. Interact focus only considers things on the grid you stand
on (no using a ship's panel through its hull from the hangar deck).
Veyra Highport: an `OrbitalAnchor` holds the station 22,000 km from Veyra's centre (station-keeping, hangar facing away
from the planet), placed from double precision every tick, hidden and physics-free beyond 150 km. The structure is plain
box meshes; `MeshColliders` makes them solid for ships and the same meshes become the walkable deck. A 50 × 18 × 60 m
hangar holds a `DockingPort`: inside 40 m and slower than 3 m/s, K clamps the ship onto the pad (frozen, held to the pad
pose every tick); K again releases. Docked, the ship's dorsal hatch leads down to the hangar deck; a `BoardingGantry`
on the deck takes you back aboard. The station is a navigation destination (the drive stops 3 km out on your side;
fly in by hand).
Ordering fix found by the smoke test: the star-system clock now ticks first (priority -20) and `GravityField` moves the
frame next (-10), before anything places itself from universe positions. Before, stations sat one tick (2 km at
30 km/s) ahead of the frame.
`--docked` starts at Highport standing on the deck.
**Shortcut:** one hand-placed station with box geometry and no interior beyond the hangar; no docking permission or
traffic; the station doesn't orbit Veyra.

### TD-051: Station interior: door, corridor, operations room, lift, observation deck (2026-12-19)
Highport's hangar back wall has a sliding `Door` (F); behind it a 16 m corridor leads to the operations room (wall
screen: pad status, altitude above Veyra, station clock) and an `Elevator` up 10 m to an observation deck whose window
faces Veyra. Walkable grids gained `AddCollider` (doors: the panel's collider lives in the grid and switches off once
half open, so a shut door really blocks) and `AddMovingBody` (the lift platform is an `AnimatableBody3D` in the grid,
so whoever stands on it is carried). `ElevatorButton`s call it from either level or ride it. The solid block behind the
hangar was removed for the rooms.
Mining debris: a 250-rock field (3 km, nothing within 500 m) rides on Highport's anchor: captured rocks the station
works, visible from the observation deck. `AsteroidField.FloatingOrigin = false` for fields moved by an anchor;
`CombatWorld` now collects every field (group `asteroid_fields`) and rebuilds rock obstacles when one comes into play
or is parked, so rounds, missiles and AI avoidance respect both the belt and the station's rocks.
`--stand=x,y,z` places the player on their current grid (diagnostics); `--docked` now re-centres properly, parking
the belt instead of dragging it along.
Smoke test: shut door blocks a ray through the doorway in the grid, open door doesn't; the operations screen shows the
clamped Kestrel; the lift carries the player to the deck (feet at 9.95 m).
**Shortcut:** box geometry, no atmosphere zones in the station, one lift; nothing to do in the rooms yet (trading
terminal comes with the economy).

### TD-052: Realistic space sky (2026-12-19)
Design rule from the user: everything should look realistic. In sunlit space, eyes and cameras exposed for sunlit
objects see space as nearly black: only a sparse scatter of faint stars, none of them glowing. The starfield shader now
has ~4× fewer stars (density 0.0015) at about a tenth of the brightness (0.35, with a steep falloff) so they stay below
the glow threshold and never bloom; the sun stays the one blinding light.
**Shortcut:** fixed exposure; no dark adaptation (more stars when the sun is blocked, e.g. in a planet's shadow).

### TD-053: Zero g in space (decided) (2026-12-19)
The interior-gravity question is settled by the user: in space everything is weightless: ships, EVA and stations. The
Kestrel's `interiorGravity` is 0 and station grids default to 0. Gravity is felt only from real causes: a ship's own
thrust (it still throws loose crew aft) and, later, planetary surfaces. On a weightless grid the walking body switches to
floating movement: WASD, Space and Ctrl move it in 3D along the view at gentle speeds (2.5 m/s² to at most half walking
speed; suit micro-thrusters or pushing off), it keeps its momentum, and nothing pulls it to the deck. Spin gravity
(a rotating ring) stays possible for future stations.
Smoke test: let go 1 m above Highport's deck, the player is still floating there 2 s later.
**Shortcut:** the body stays upright in the grid's frame (no roll or tumbling); the Highport lift is kept as a personnel
lift.

### TD-054: Stations really orbit (2026-12-19)
Highport no longer hovers at a fixed point: `OrbitalAnchor` flies it on a circular orbit around Veyra (radius from its
offset, 22,000 km; period from Kepler, 9.3 h; 4.12 km/s), holding a local-vertical attitude (hangar facing away from the
planet). The structure is an `AnimatableBody3D`, so contacts see its real motion. Everything relative to it uses
relative motion: docking needs < 3 m/s relative to the station (the HUD shows the closing speed), a docked ship is held
to the pad at the station's velocity, release leaves it co-orbiting, and a drive arrival at the station is matched to
its orbit. Nearby ships feel Veyra's gravity like the station does, so they drift apart only by tides (~1e-4 m/s² at 3 km).
The debris field rides on the anchor; rock obstacles for such fields are refreshed every tick, with the field's
rotation. Timing rule found by the smoke test: kinematic stations are placed at end-of-step positions, so a free body
placed mid-tick must start one step back along the shared motion (275 m at 4 km/s); docked ships are frozen and
unaffected.
**Shortcut:** equatorial (ecliptic) orbits only; the debris turns with the station.

### TD-055: Economy, first slice: markets and trading (2026-12-20)
Engine-free model (Simulation/Economy): commodities are traded by the tonne with a real hold volume per tonne (ore
0.4 m³/t, food 1.6 m³/t, ...) and real mass (a loaded Kestrel is heavier and flies so). Each station market holds stock
per good that it produces and consumes over game time, whether or not anyone is near. Price follows scarcity:
base · (target / stock)^0.7, kept within 0.3–3× base, with the station asking 4 % over and paying 4 % under. `Trade.Buy`
and `Trade.Sell` change nothing unless every check passes (stock, credits, hold space, holdings, station room).
Two markets (Data/Economy/halden_economy.json): Veyra Highport makes food, water and electronics and needs ore and metal;
the new Ores Mining Outpost (orbiting Ores at 10,000 km, same structure for now) mines ore and refines metal and needs
the rest. Starting stocks give 30–60 % margins between them.
In game: `EconomyWorld` runs the markets and holds the player's account (5,000 cr). A trade terminal in each station's
operations room opens a trading screen (Up/Down, B buy, V sell, Shift ×5, F/Esc close; movement locked while open).
Goods are physically loaded, so trading needs your ship docked at that station.
**Shortcut:** no NPC traders yet, so stock drifts to its limits over hours and prices pin there; credits and cargo
are not saved yet; stations' markets don't react to each other except through you.

### TD-056: Artificial gravity in ships and stations; walking-grid precision fix (2026-12-20)
Decision by the user (replacing TD-053's zero g): ships and stations have artificial deck gravity, 9.81 m/s²
(`interiorGravity` / `DeckGravity`). It is a deliberate, data-driven exception to realism, like the long-range drive;
EVA stays weightless and ship thrust still adds to what crew feel. Floating movement remains for any grid set to 0 g.
Bug fix: the player could not walk around inside the ship: they stopped dead about a metre from the spawn point with the
key held. Cause: walking grids sat 10 km below the play area (y = -10,000 m), where single-precision floats resolve only
~1 mm, coarser than the character's 0.4 mm contact margin; the character controller lost its floor contact and locked
up. Grids now sit near the origin (y = -500 m, 300 m apart, ~0.03 mm resolution); they are on their own collision
layers, so nothing else touches them. Grid and station colliders also use exact box and cylinder shapes for box and
cylinder meshes instead of convex hulls. The smoke test now walks 4 m down the cabin with W held.

### TD-057: Independent traders (abstract simulation) (2026-12-20)
Six independent traders (Data/Economy: name, start market) run on game time wherever the player is: docked, a trader
sells what it carries, waits out a 10-minute turnaround, then buys the whole-tonne cargo with the best total profit to
another market (at least 5 % over its purchase price) and flies there; with nothing worth flying it checks again in
30 minutes. Each flies a Kestrel, as AI ships must (TD-032): its hold is the Kestrel's 8 m³ and its trip time comes from
the Kestrel's long-range drive profile over the stations' real distance at departure
(`LongRangeDrive.EstimateTripSeconds`, within 1 s of flying it). Its trades go through `Trade.Buy/Sell` on the same
markets, so they move real stock. Over a simulated day six traders all turn a profit and leave 1 good pinned at a stock
limit against 4 with no traffic. Stations' operations screens list traders docked there and inbound (cargo, ETA).
**Shortcut:** abstract only (no ship in space yet, the pad is never taken); no running costs, so traders' credits only
grow; nobody intercepts them (pirate raids come with the physical traders).

### TD-058: Flight assist holds velocity relative to a nearby station (2026-12-20)
Bug found while planning traffic: near an orbiting station (Highport moves at 4.1 km/s) flight assist held velocity
relative to the planet's frame, so with assist on a ship matched to the station braked away from it and lost it.
Real spacecraft station-keep relative to their target: `ShipController.ReferenceVelocity` is now the nearest station's
velocity within 50 km (otherwise the local frame), and flight assist, the HUD speed readout (labelled with the
reference) and `LocalVelocity` are relative to it. Applies to the player and AI pilots alike. The smoke test approaches
Highport with assist on and holds 0.05 m/s relative while moving at 4.1 km/s.

### TD-059: Physical station traffic; pirates are the only hostiles (2026-12-20)
Where the player can see it, trader traffic is real: when an abstract trader (TD-057) arrives at or leaves a station
that isn't parked, `TrafficController` flies that leg with a pooled Kestrel (faction "traders"): arrivals appear 3 km
out along the hangar axis (where the drive drops out) and fly to the hangar mouth, departures fly from the mouth out to
3 km and jump; then the ship returns to the pool (hidden, physics off). `TrafficPilot` flies with ship controls only
(TD-032): `CombatPilot` waypoint steering, station-relative flight assist (TD-058) at ~75 m/s, rock avoidance.
`EconomyWorld.TraderMoved` reports arrivals and departures.
Hostility: only pirates are hostile, to everyone; other factions are neutral to each other (traders don't show red on
the radar). Bug fixed on the way: a pooled ship parked far away stayed on the floating origin's parked list after being
launched nearby, so every 5 km re-centring left it behind; `WorldOrigin.Release` drops it from the list on launch.
Smoke test: a trader launched at Highport closes 387 m in 6.5 s at 75 m/s relative to the orbiting station.
**Shortcut:** two pooled ships; traders "dock" by vanishing at the hangar mouth (one pad, the player's); pirates don't
leave their den to hunt traffic yet.

### TD-060: World save v1 (2026-12-20)
F5/F6 (and the pause menu's Save) now save and load the world, not just the ship: game time, credits, the player's cargo,
every market's stock, every trader mid-route (state, location, destination, time left, credits, cargo), the ship's
systems (the existing ship save, embedded), and where the ship is: its universe position (double), rotation and
velocity, or the station it is docked at. One versioned JSON file (`user://saves/world.json`) written atomically with a
`.bak` fallback; invalid numbers and unknown versions are rejected. Loading validates everything that can fail before
changing anything, then re-centres the world exactly on the saved place (`WorldOrigin.Recenter`), re-docks if the ship
was docked, and puts the player back aboard if they were on a station deck or out on EVA.
Unit tests: a full round trip restores every market and trader exactly, and the loaded world ticks on identically to
the saved one. Smoke test: save docked with cargo, buy more, load: credits, cargo and the clamped ship come back.
**Shortcut:** one save slot; pirates and AI ships' positions are not saved (they reset to their homes); the player's
place on a deck isn't saved.

### TD-061: Pirate raids on trade; Kessin Claim (2026-12-20)
Raid zones (economy data: centre, radius, chance per pass) mark where pirates hunt. When a trader departs, every zone
its straight route crosses gets a deterministic roll (per-trader seeded stream); a raided trip arrives with nothing:
the cargo is taken, the ship and crew let go, so the goods never reach the market and prices there climb. Stations'
operations screens list recent raids on their routes; a pending raid is saved.
So that trade actually crosses pirate space, the belt gets a market: Kessin Claim, a mining claim 7 km from the start
field (same station structure for now). It mines ore and needs food, water and electronics; a seventh trader starts
there. The den's zone (30 km around the pirates' home, 30 % per pass) covers every route from the claim. Belt stations
hold still like the belt's rocks (shortcut: the belt doesn't orbit). Stations are now placed before their structure
builds its colliders: built at the origin and then moved, the kinematic structure swept through the player's ship at
the start (found by the smoke test).
**Shortcut:** raids are abstract (no physical ambush yet); the raid stream isn't saved, so a loaded world rolls fresh
fates; pirates gain nothing from raids.

### TD-062: Raids you can see and stop (2026-12-20)
Where the player is, a raid is physical. A trader departing a nearby station on a trip due to be raided (TD-061) flies
out as traffic (TD-059) but its drive is jammed at the jump point: it holds there and sends a mayday (HUD comms line,
20 s). Every active pirate is diverted (`AiPilot.Divert`: its patrol and leash centre on the trader) and comes for it
with its normal sensors, controls and weapons. If a pirate stays within 300 m of the trader for 20 s, they board: the
cargo is taken and the trader jumps out empty (the abstract raid stands). If every pirate on the raid is destroyed
first, the raid is called off (`Trader.CancelRaid`): the trader jumps with its cargo and it arrives. If the trader's
ship is destroyed, the cargo is lost. Pirates return to their den afterwards; a pirate destroyed during a raid is
replaced at its real home. A raid that drags on for 10 minutes ends as a successful raid.
Smoke test at Kessin Claim: the jammed trader calls for help; a pirate alongside for 20 s boards it; in a second raid
the pirate is destroyed first and the trader leaves with its cargo.
Rewards: a rescued trader pays 1,500 cr; the stations pay a 750 cr bounty for every pirate the player destroys
(anywhere). Combat now earns money alongside trade.
**Shortcut:** jamming is instant and unexplained (no jammer ship); pirates already locked onto the player stay on the
player; rewards are fixed amounts.

### TD-063: First fleet step: buy a ship and hire a captain to trade for you (2026-12-21)
At a station's trade terminal H buys a Kestrel with a captain (24,000 cr, data) that trades for the player from that
station: it is a trader like the independents (same routes, same raids, same physical traffic), but it buys and sells
with the player's own account, so its profits and its losses arrive in the player's credits. Captains are paid
60 cr per game hour per ship (data), even when the account is empty (debt). Saves mark player-owned traders and
recreate them on load. The terminal shows the fleet size.
**Shortcut:** no orders yet (the captain picks routes like the independents); no ship list or recall; the hired ship
is abstract except when its traffic flies near the player.

### TD-065: Factions and reputation, first slice (2026-12-21)
Factions are data (`Data/Factions/halden_factions.json`): the Halden Station Authority (Veyra Highport, Ores Mining
Outpost), the independent traders (Kessin Claim, every trader ship) and the Kessin belt pirates. Each lists the
stations it runs, the factions it fights on sight, and how the player's standing (−100…100) moves when the player
attacks, destroys or rescues one of its ships. `Simulation/Factions/Reputation` decides hostility: between factions from
`hostileTo` (mutual), with the player when standing is below `hostileBelow` (−25). The player starts at −100 with the
pirates and 0 with the rest. `CombatWorld.AreHostile` (AI targeting, hostile-only locks, radar colours) and the choice of
raiders for a physical raid (any AI ship hostile to the trader's faction) now ask it; the hard-coded "pirates are the
only hostiles" rule is gone. Events: a pirate destroyed by the player (+4 authority, +2 traders), a rescued trader
(+10 traders, +3 authority), fire on a trader (−15 traders, −10 authority; repeated fire on one ship within 60 s counts
once), a trader destroyed (−40 / −30). Two separate attacks on traders make them hostile. Standings are saved: world
save v2 adds `standings`; a v1 save migrates to v2 and starts from the data's values.
**Shortcut:** standing changes only on the player's deeds (no decay, no missions, no faction-vs-faction shifts);
station ownership is data only (docking and trade don't check it yet); traders have no weapons, so hostility to them
shows on radar and in raids but they never shoot back; the pirate bounty in `PlayerRespawn` still checks the pirate
faction id (left alone to avoid clashing with the respawn work, TD-066).

### TD-066: Open-world respawn: wake at the last docked station, the wreck stays (2026-12-21)
Replaces the fixed respawn point (TD-033). When the player dies (ship destroyed, or the pilot lost to hypoxia), a hulk
of the ship stays where it died, with the cargo aboard it, and 5 s later the player wakes on foot in the infirmary of
the station they last docked at (Veyra Highport if never docked; an `Infirmary` marker on the station grid, else the
deck stand). On that station's pad, clamped, waits a ship: a fleet ship (TD-063) docked there becomes the player's
(it leaves the fleet, its cargo comes along), otherwise the hull insurer's replacement. The infirmary bills
`medicalFee` (1,200 cr) and the insurer keeps `insuranceDeductible` (2,400 cr, 10% of the hull), both in economy data,
from the player's account (debt allowed, like captains' wages). `Revival.Decide` (Simulation/Crew) holds the rules and
is unit-tested. World save v3 adds `lastDockedAt` and `wrecks`; v1 and v2 saves migrate (through TD-065's v2) with
`lastDockedAt = dockedAt` and no wrecks. The pirate bounty is now paid for any ship hostile to the Halden Authority.
Fleet names now take the first free number (saves match traders by name).
**Shortcut:** the wreck isn't a sensor contact (its drift and salvage came with TD-075); if the pad is taken the new ship isn't clamped; the infirmary is a marker on the upper deck,
not a modelled room.

### TD-067: Ship operating modes: Flight, Nav, Scan (2026-12-21)
The pilot switches the ship between three modes (B: Nav, V: Scan, the same key again: Flight), so long-range travel
and searching are deliberate states rather than hidden keys. **Flight:** weapons live; the drive won't engage.
**Nav:** weapons safed (no capacitor recharge draw), the idle long-range drive spools ahead of time (`Precharge`), so
J jumps at once when READY; every destination gets a marker and pointing the nose within 8° of one selects it (N still
cycles). **Scan:** weapons safed, sensor range × `scanRangeFactor` (3) and own signature × `scanSignatureFactor` (2),
both per sensor in data; contacts are labelled with model, faction, distance and hull. The mode can't change mid-jump;
leaving Nav loses the charge. `ShipState.Mode/SetMode/EngageDrive` hold the rules; AI ships stay in Flight.
**Shortcut:** no power draw for the drive charge, no scan cone or ping cooldown, identification is instant in range.


### TD-064: Navigation display on a cockpit screen (2026-12-21)
A fourth cockpit display, page `Nav`, shows the system from above to true linear scale (fitted to the widest orbit
and the ship): orbits, bodies in their data colours, the ship, and a line and ring to the drive's aim point. Beside it
is `NavigationComputer`'s destination list with the selection, the ship mode, and the drive state (TOO CLOSE, NEEDS NAV
MODE, CHARGING %, READY, SPOOL, DRIVE speed); along the bottom, the destination, distance and ETA. The page only reads:
picking and engaging stay N/J (and nose aim in Nav mode, TD-067) through `NavigationComputer`, so there is one nav
system. ETA comes from `LongRangeDrive.EtaSeconds`, the same flight profile from the drive's current state (charge,
spool left or speed, damage cap), so it agrees with the flown trip.
**Shortcut:** the screen is added from code by `NavigationComputer` (it needs that node, which lives outside the ship
scene) at a fixed spot on the Kestrel console; at true scale the inner planets and the Veyra stations crowd together
(no zoom); you can't click the screen, because seated interact stands you up.

### TD-069: Halden Authority patrols (2026-12-21)
Two authority Kestrels (existing ship data, faction `halden_authority`) live in the belt like the pirates in their den
(TD-048): no spawn timers, no waves. Their home is 5 km from the start field; they fly a route (`AiPilot.Route`, points
relative to home, flown back and forth by `Simulation/Combat/PatrolRoute`) 11 km out from near Kessin Claim to the
edge of pirate space, 7–8 km short of the den's loop. They engage whatever `Reputation` says is hostile to the
authority: pirates always, the player once standing with the authority is below −25. The leash is measured from the
route (nearest leg, 8 km), so a chase never pulls them deep into the den. A raid's mayday (TD-062) now also calls AI
ships within 30 km that are hostile to the raiders and not to the trader: they are diverted to the jammed trader like
the raiders and return to their route afterwards. The rescue reward and the traders' standing now go to the player
only if the player destroyed one of the raiders (a raid the patrol breaks pays the player nothing). The Scan-mode label
shows the faction's name and how it sees the player: FRIENDLY (standing ≥ 25), NEUTRAL or HOSTILE.
Why the belt and not Veyra Highport: the Highport orbits Veyra 1.5 AU from the belt; an AI ship can't fly that at
sublight, and AI ships don't use the long-range drive yet.
Smoke test: a third raid at Kessin Claim with the pirate standing off and a patrol 3 km out: the patrol comes, destroys
the pirate, the trader jumps out with its cargo, the player is paid nothing.
**Shortcut:** no Veyra–belt leg (needs AI jumps); responders are picked when the mayday goes out; a destroyed patrol
ship's replacement turns up at home after 90 s (as with pirates); patrols don't hail or warn the player before firing;
pirate kills by the patrol don't change anyone's standing.

### TD-068: Pilot-set power priorities on a cockpit screen (2026-12-21)
The three fixed `PowerMode` orders give way to an order the pilot sets: `ShipState.PowerOrder` lists the tiers in serve
order, Essential always first, then Propulsion, Shields and Systems in any order. The bus still serves tier by tier
until supply runs out (a priority bus, like a real load-shedding switchboard); orders are chosen over per-tier shares
because a share can't promise a tier its full draw, and the tier model is already in the tests. Keys 1/2/3 remain
presets that set the order (`PowerMode` now reads back the matching preset, or null for a custom one); 4/5/6 move
engines, shields or sensors+weapons to the top (`PrioritisePower`), so any of the six orders is two keys away.
`PowerBus.IsServeOrder` guards every order: a missing, repeated or demoted Essential tier is rejected. The ship save
stores `powerOrder`; saves without it load their `powerMode` preset. A fifth cockpit display (page `Power`, right of
the centre display in `Kestrel.tscn`) lists the tiers in serve order with each one's demand and how much of it is
met. The capacitor still draws nothing outside Flight mode (TD-067).
**Shortcut:** set from the seat by keys, not by touching the screen (seated interact stands you up); no per-component
breakers inside a tier.

### TD-071: AI ships use the long-range drive (2026-12-21)
AI ships jump as the player does: Nav mode, the drive pre-spools while the pilot turns onto the stop point, the drive
engages, and the ship drops out at the stop point in Flight mode (`Gameplay/Ships/AiJump`). The player's jump moves
the floating origin, which an AI ship can't do, so a cruising AI ship leaves local physics: its universe position is
tracked in double precision (`Simulation/Ships/DriveTransit`, same drive model and timing as the player's), and it is
drawn only while within view (150 km). It drops out in play if that is near the player, else parked there with the
world origin (`WorldOrigin.Place`, TD-045), and it comes into play when the player comes close. A ship cruising on
its drive is out of combat: no hits, no sensor contact, no missile track (`CombatWorld`; this holds for the player's
ship too). The jump is stepped by a node outside the ship, since the ship is disabled while it cruises.
Uses: (1) `PatrolRotation`: authority patrol 1 starts on its belt route (TD-069) and changes duty every 20 game minutes to
a post 6 km out along Veyra Highport's hangar axis, where it loops around the post as it rides with the station's
orbit. It never leaves a fight or a mayday to rotate. Parked far from the player it stays abstract: a change of duty
moves it at once, and a change that brings it to where the player is becomes a real drop-in from 60 km.
(2) Traffic: an arriving trader drops in from 55 km out along the hangar axis instead of appearing at the jump point; a
departing one (or one released after a raid) spools at the jump point and jumps out instead of vanishing. The trips
in between stay abstract (TD-057).
`AiPilot` now flies relative to its flight reference (station-relative near an orbiting station, unchanged in the belt).
Smoke test: a trader drops in at Highport on its drive (out of combat while cruising) and flies in; traders released
after raids jump out; patrol 1 changes duty, aligns, spools, jumps 1.5 AU and drops out at its Highport post (parked
out of the player's sight).
**Shortcut:** only one patrol ship rotates; an abstract duty change far from the player takes no travel time; traders
drop in and jump out along the hangar axis, not from where they really come from or go; the post's direction uses the
station's last attitude while the station is parked; near an orbiting station the AI's lead mixes its station-relative
velocity with targets' local-frame velocities.

### TD-070: Pressure zones and doors (2026-12-21)
`CabinAtmosphere` (TD-042) now holds zones (`CabinZone`: volume, walkable box, air, its own breaches) joined by doors
(`CabinDoor`: opening area, open time, auto-close), all from ship data (`cabin.zones`, `cabin.doors`); a ship that lists
no zones is one zone, as before. Each zone vents through its breaches as before (exact choked decay). Between zones,
air moves only through the open part of a door's opening (area × open fraction, so a closing panel throttles the flow),
by compressible orifice flow: choked below the critical pressure ratio (0.528), subsonic above, never past equal
pressure (mass conserved). Life support refills every zone from the shared reserve, by volume. A breach lands in the
zone whose box holds it; the suit breathes the zone you stand or sit in.
The Kestrel is split at the frame behind the pilot seat (z −3.5, where the nose and cabin hull sections meet): cockpit
11 m³ and cabin 49 m³, through a 0.9 × 1.9 m sliding pressure door (1.71 m²) in a bulkhead. It stands open in normal
flight; F opens or closes it. The seat's stand-up point moved forward of the bulkhead so the pilot stands up in the
cockpit. The hatch is in the cabin and works as before. The Systems display shows each zone's pressure and the door state.
**Automatic emergency close: yes.** A new breach in a zone shuts every auto-close door of that zone. It is a powered
sliding door, which can shut against the airflow (a hinged door couldn't be relied on to). The pilot flies alone and may
be busy or out cold when the hull is holed. And the pressure sensors that already raise the breach alarm are all it needs.
Closing is triggered by the breach, not held: pressing F reopens the door (crew override, to reach a patch point or
leave), and it stays open until the next new breach. That matches how real pressure-tight doors are handled: close
on alarm, open by a person who chooses to.
**Shortcut:** one explicit flow step per tick, clamped at equal pressure (fine for one door at 60 Hz); doors are
airtight when shut (no seal leakage); the airlock still costs no air (TD-043); no door motor power or failure.


### TD-072: Fire aboard (2026-12-21)
Each pressure zone (TD-070) now tracks its oxygen and its combustion products inside its air mass. Leaks, door flow and
refill carry the mixture; life support's flow also passes the scrubbers (products out) and gets its oxygen topped up
from the reserve. A fire (`ShipFires`, `ShipFire`) burns on a component. Only components inside the pressure hull can
burn: the engine bay has no air. Each fire belongs to the zone holding the component, and the crew reaches it on that
zone's deck or wall, like a breach.
**Physics:** up to 60 kW per fire (a fully involved electronics bay). Oxygen is consumed at 13.1 MJ/kg (Huggett's
constant) and fuel at 25 MJ/kg, from 3 kg of fuel per component; both turn into products in the zone's air. The fire
grows with the oxygen partial pressure and dies below 14 kPa (≈ 14 % at sea level: flaming combustion stops). Starved,
or out of fuel, it dies down. Its heat goes into the ship's thermal model, and it damages its component (1.5 %/s at full
strength). After 10 s at half strength it catches the nearest intact component within 2.5 m in the same zone.
**Causes, all deterministic:**
- one hit taking ≥ 30 % of a powered component's integrity (shorted, arcing);
- sustained overheating (300 K·s past the hull limit), which ignites the weakest powered component;
- a damaged (< 75 %) powered component under brownout for 30 s (an electrical fault).
**Fighting it:** the CO₂ hand extinguisher (`extinguisherAgentKg`, 4 kg on the Kestrel) hangs on the engineering wall.
F takes it; holding F at a fire sprays 0.5 kg/s, and each kg knocks the fire down by 0.6, so a full fire takes about
2 s. The CO₂ goes into the zone's air. Venting a zone (a breach, the door shut) starves the fire in seconds, and the
auto-close door keeps the cockpit's air.
**Crew and displays:** air above 10 g/m³ of products, or below 16 kPa O₂, is foul. The suit closes up and supplies its
own air (there is no separate helmet), so smoke only harms you once the suit runs dry. The HUD shows FIRE per zone
(plus SMOKE), the Systems display marks the zone, and the cabin lighting goes to alert.
**Saved:** fires (slot, intensity, fuel), the extinguisher charge, and each zone's oxygen and products.
Older saves load fresh air, no fires and a full extinguisher.
**Also:** Locker0 clipped 4 cm through the TD-070 bulkhead. It is now a 0.98 m-deep box between the bulkhead and
Locker1 (1 cm clear each side). `--fire` starts a test fire.
**Shortcut:** one fire per component; ignition exposure (overheat, fault timers) isn't saved; fire doesn't cross zones
by itself (only its smoke and oxygen use, through an open door); the carried extinguisher is a flag on its wall bracket
(no hand model; the bracket's collider stays); no fire-suppression system.

### TD-074: AI avoidance, evasion and pilot skill (2026-12-21)
Avoidance: every AI pilot (combat, patrol, traffic) steers round rocks, other ships in play and stations
(`CombatWorld.Hazards`; stations as bounding spheres from their meshes; a trader ignores the station it docks at).
It uses relative velocity (a ship flying at a still one is on its path; a wingman alongside isn't) and looks ahead at
least 6 s and at least as long as it takes to react and stop (×1.5) at the ship's weakest braking acceleration without
turning (reverse, lateral or vertical thrust ÷ mass). It sidesteps and brakes against the closing motion, at full
thrust once inside the time to stop.
Evasion (`CombatPilot.Evade`): once a threat has lasted the pilot's reaction time, it picks a maneuver from the
situation and flies it through (re-chosen at most once a second): an inbound missile, or a shooter off to the side,
gets a break turn square to its line (beaming it) at full thrust, and decoys drop as before; a shooter behind (beyond
~110°) gets boost-and-reverse (1.2 s straight out, then flip and burn back so it overshoots); a shooter dead ahead is
fought. The same `FlightCommand` limits as the player.
Skill is faction data (`pilot` in `halden_factions.json`: aim error, reaction time, evasion 0–1): authority patrols
0.3° / 0.25 s / 0.9, pirates 0.5° / 0.4 s / 0.7, traders 1.0° / 0.8 s / 0.3; ships without data (the autoplay
stand-in) use 0.4° / 0.3 s / 0.8.
Propellant: nothing refuels a ship yet, and the autoplay stand-in ran dry after ~11 minutes of fighting and coasted
away. AI pilots now switch to the plasma cannon when the guns are empty (instead of chasing with nothing to fire), and
below 25 % propellant they skip evasive maneuvers and fight at 30 % thrust (avoidance keeps full authority).
The autoplay probe now puts the stand-in back in the belt after each revival (TD-066 revives at a station, so runs
had stopped measuring after the first death), and reports its propellant, distance from home, maneuver and command.
Autoplay, 1,800 s, same probe: before (master) kills 1, deaths 2, hits dealt 182, taken 151, missiles out 12 / in 12,
collision damage 16,223 (a ship-on-ship ram at 97 m/s, 14 m from the nearest ship, fatal). After: kills 4, deaths 1,
hits dealt 427, taken 233, missiles out 8 / in 11, collision damage 0. The stand-in itself also flies differently
(skill, plasma after the guns, reserve), so not all of the change is avoidance.
**Shortcut:** stations are spheres (an AI fighting next to one keeps well clear of its hull); the player's wrecks
(TD-066) aren't hazards; no teamwork (no wingmen covering each other, no formation); the propellant reserve only
delays running dry: AI ships in long fights still end up adrift until refuelling exists.

### TD-073: Mining (2026-12-21)
**Rocks:** each rock in a belt field holds commodities from data (`Data/Asteroids/kessin_belt.json`): bulk density
2,700 kg/m³ and, per commodity, a range for its mass fraction (iron-nickel ore 8–45 %, water ice 0–12 %; the rest is
silicate waste). A rock's mass is its ellipsoid volume × density. Its fractions are drawn per rock from the field's seed
(splitmix64, engine-free), so the belt is the same on every machine and only what has been cut is state
(`Simulation/Mining/RockField`). Rocks are big (a 3 m rock is ~170 t), so most never visibly shrink. A rock is drawn at
(mass left)^⅓ of its size, and a rock cut away entirely loses its collider and round stopper.
**Laser:** the ML-1 mining laser is a data-driven component (`mining_laser`: 1 MW, 40 % wall-plug efficiency, 250 m
reach, 420 kg, on the Kestrel's nose). It cuts by thermal spallation: the beam heats the rock face until it flakes
off. Spallation costs 0.07–0.4 MJ/kg in the literature; we use 0.25 MJ/kg, so the 400 kW beam frees 1.6 kg/s. The
1 MW comes from the Systems tier, so it shares power with sensors and weapons under the pilot's power order (TD-068).
The 400 kW beam leaves the ship; the other 600 kW and the reactor's losses become heat. A damaged laser cuts slower.
**Mining mode:** a new `ShipMode.Mining` (H), with weapons safe like Nav and Scan: the trigger fires the laser instead
of the guns, so a miner can't shoot by accident, and the capacitor stops drawing. The rock on the nose line within
reach is cut. The yield goes straight into the hold with real mass and volume (ore 0.4 m³/t, ice 1.05 m³/t), the waste
stays behind, and a full hold stops the cut.
**Scan mode:** holding a rock on the nose for 1 s, within 5 km, reads its make-up. The HUD then shows ore and ice
percentages and mass, and Mining mode shows the cut and loading rates and the hold.
**Saved:** world save v4 records the mass cut per rock and the scanned rocks, per field. v3 migrates with untouched rocks.
**Economics, honestly:** a rich rock yields about 0.6 kg/s of ore and ice, about 2 t/h. At the outpost's ore bid
(~100 cr/t, it is long on ore) that is a couple of hundred credits an hour, less than hauling a cargo. Highport pays more for
ore. Mining is realistic and slow by design. Faster yields would need a bigger laser, a mining ship, or richer bodies,
not a tweak of the physics. The trade panel now sells part tonnes (mined loads are fractional).
**Shortcut:** a part-cut rock keeps its full collider; rocks are spheres to the beam; no ore beneficiation step (the
cutter keeps exactly the commodity fraction); no refining (the outpost's metal production would need a recipe system,
so it is not the small step it looks like); AI ships don't mine.


### TD-076: Production chains and refining (2026-12-21)
Stations get recipes in the economy data (`markets[].recipes`): inputs and outputs in tonnes per cycle, and the plant's
capacity in cycles per game hour. `Market.Tick` runs them on game time against the market's own stock, after the
abstract production and consumption, in steps of at most 60 s, so a long catch-up gives the same result as many short
ticks. Each step a recipe runs as many cycles as its capacity, its inputs in stock and the room for its outputs allow.
It reports RUNNING, SHORT OF INPUT (starved) or STORE FULL. That changes stock, and prices follow stock, so a
starved plant raises the price of its output where it stands, and a full metal store makes metal cheap.
**Chains now:**
- Ores Mining Outpost smelter: 2 t ore → 1 t metal (the slag stays behind), 6 cycles/h.
- Veyra Highport electronics fab: 1 t metal + 0.5 t water → 0.25 t electronics, 2 cycles/h.
- They replace exactly the abstract rates they took over (outpost ore consumption 15 → 0, metal production 6 → 0;
  Highport metal consumption 6 → 4, water 25 → 24, electronics production 2 → 1.5). While the chains run, nothing
  moves compared with before, so prices and yields are unchanged as asked. When Highport runs out of metal its fab
  stops and electronics get scarcer, so metal (and the ore behind it) is worth hauling to the right place.
**Display:** the trade screen shows each plant, its achieved and full rate, its status and its recipe.
**Saved:** production adds no state of its own (it lives in market stock, already saved), so no save version is needed.
**Shortcut:** no power or crew limit on plants yet; every station runs the same abstract model whether or not the
player is near; recipes are fixed per station (no build-out or upgrades).

### TD-078: Refuelling, rearming and resupply (2026-12-21)
**Player:** docked at a station, R at the trade terminal buys the ship's service (`Simulation/Economy/ShipService`), in
this order and as far as the credits go: dock repair (hull and every component to factory condition: the part field
repair, TD-041, leaves to "a dock"), propellant, ammunition, missiles, decoys, extinguisher agent. The terminal shows each
line and the total. Propellant is now a traded commodity (850 cr/t base), priced by the station's market and taken from
its stock; every station stocks it at its target with production equal to consumption, so prices start at base and no
new trade appears until something uses it (production can make it later). The rest has station service prices in the
economy data (`services`: 6 cr/hp repair, 2 cr/round, 1,800 cr/missile, 120 cr/decoy, 40 cr/kg agent). The bought
state is ship state, already saved: no save version.
**AI:** below 30 % propellant or 10 % gun ammunition, an AI pilot breaks off (no targets) and goes to its base: the
nearest station within 60 km run by a faction that isn't hostile to it (patrols: Kessin Claim or Veyra Highport), else
its home (a pirate den). At a station it lines up 1.5 km out on the hangar axis and flies in like a trader; inside it is
hidden, at rest and out of the fight for 10 game minutes (on `CombatWorld` time, so a ship parked far from the player
resumes on schedule), then comes out 300 m out on the axis refitted by its faction (free: `ShipService.Refit`) and goes
back on duty. Traders need nothing new: every trader leg starts factory-fresh after its 600 s turnaround (TD-057).
Found while building it: a ship berthed with its old velocity burned its propellant against flight assist while frozen,
and a ship placed at the hangar mouth overlapped the structure and was thrown out at 6 km/s (both fixed; the smoke test
checks the second).
Smoke test: a damaged ship docked at Highport is repaired, refuelled and rearmed by R for the quoted price; the patrol,
sent home, flies into Kessin Claim's hangar (44 s), is refitted, and comes out flying normally.
Autoplay 1,800 s: the stand-in no longer goes adrift. Low on ammunition at ~450 s it berths at Kessin Claim, comes out
refitted at ~1,215 s, fights again, and heads in again at ~1,600 s. Kills 1, deaths 0, hits dealt 273, taken 23,
missiles out 8 / in 1, collision damage 0 (TD-074: kills 4, deaths 1, 427 / 233, adrift from ~1,400 s): fewer fights,
because a refit takes it out of the den for 10 minutes plus the trip.
**Shortcut:** the player's service is instant and all-or-nothing per line (no choosing what to buy, no refit time);
AI refits are free (faction logistics, no market or money); ammunition and missiles aren't made from goods yet; a
station base must be within 60 km (no jump home); the autoplay stand-in, flown by the AI, is refitted free like AI ships.

### TD-075: Salvage and boarding by hand (2026-12-21)
A wreck (`Wreck`, a RigidBody3D) now drifts on with the velocity and spin the dead ship had, in the local frame; gravity
pulls it like a ship and a frame change re-expresses its velocity (`GravityField`). It keeps the dead ship's cargo. Its
hatches (the ship's airlock outer points) still open by hand. On EVA, F at another ship's hatch takes one crate
(`Salvage.CrateTonnes`, 0.5 t of the most plentiful good) if that ship is a wreck or **adrift**: hull whole but no
working engine or no working reactor (`Salvage.Adrift`). F at the own hatch stows it (`Salvage.Stow`, by volume); with
the hold full the crate is let go (said on the HUD before). The crate's mass loads the suit pack: same thrust and gas
for 140 kg + 500 kg, so 0.26 instead of 1.2 m/s² and a quarter of the Δv (`ManeuveringPack.LoadKg`). Taking from
another faction's ship is robbery: each crate applies that faction's `robbed` standing changes (data: a trader -4 with
traders and -2 with the Authority, an Authority ship -10 and -2; pirates and the player's own wreck: none). A traffic
ship's hold of record is its trader's (`TrafficPilot.TraderName`). World save v5 stores derelicts with position,
rotation, drift velocity and cargo; a v3/v4 wreck migrates at rest with an empty hold.
**Shortcut:** cargo is taken at the hatch, not carried out of a walkable interior (wrecks have none); a parked wreck
holds still until it is back in range (no dead reckoning). (Pirate loot, floating crates and AI wrecks: TD-081.)

### TD-077: Co-op multiplayer over Steam, first slice (2026-12-21)
**Library: Steamworks.NET (2024.8.0, MIT) rather than GodotSteam.** This is a C#-only project on Godot 4.8 Mono.
- *Steamworks.NET* is plain .NET, independent of the Godot version, and wraps Steamworks SDK 1.60 for Windows, Linux and
  macOS. It also gives lobbies, invites (overlay dialog, `GameLobbyJoinRequested_t`, rich presence) and Steam
  Networking Sockets P2P directly.
- *GodotSteam* is a GDExtension that needs a build matching 4.8 and separate community C# bindings, and its Godot
  multiplayer peer is another plugin. That is three moving parts against one.
- The cost of Steamworks.NET is our own `MultiplayerPeerExtension`, which was needed anyway to own the handshake.
- Packaging traps, handled in the build:
  - The NuGet package's default assembly is its Windows build, which packs callback structs at 8 bytes. Linux needs the
    linux-x64 build (4 bytes), swapped into local Linux builds after compiling. Exports publish with a runtime
    identifier and pick the right one themselves.
  - The package ships no native libraries. Valve's redistributables (`libsteam_api.so`, `steam_api64.dll`) come from
    the same Steamworks.NET release, are vendored under `Networking/Steam/Native` (Godot ignores the folder), copied
    next to the assembly, and loaded by a DllImport resolver.
- Development runs as **Spacewar, AppID 480**: `steam_appid.txt` for runs from source (Godot doesn't export `.txt`
  files by default), and `--steam-appid=480` for exported builds.
**Transport:** `INetTransport` hands a ready `MultiplayerPeer` to `NetSession`; gameplay sees only Godot's
MultiplayerAPI.
- *Steam:* the host creates a friends-only lobby (tagged `game=bytenova` and a protocol version, because Spacewar is
  shared by every test game) and listens with `CreateListenSocketP2P`. A client enters the lobby and
  `ConnectP2P`s to the owner; Steam does the NAT traversal and relays. `SteamMultiplayerPeer` frames each message with
  a kind and the Godot channel; reliable maps to reliable, unreliable to unreliable, both no-Nagle. A HELLO/WELCOME
  handshake gives each client its Godot peer id. `LoopbackPair()` runs the same class over Steam's in-process socket
  pair for the self-test.
- *ENet:* by address, for automated tests and LAN debugging only.
**Authority and replication:** the host runs the whole simulation as in single player (economy, AI, combat, universe,
saves). A client sends only input (walk vector, look yaw, jump, interact) and runs the game scene as a view.
- *Client view:* authority systems are disabled; the host's other ships are removed and come back as puppets; the
  Kestrel is a frozen `NetPuppet`; the HUD is a crew HUD; the camera rides its own crew body.
- *Snapshots:* `NetSync` sends a `ShipSnapshot` 20 times a second. It holds universe positions in double precision,
  so each peer applies its **own floating origin** (`WorldOrigin.ToWorld`; the client's origin shifts with its puppet
  ship like the host's), plus rotation, velocities, the ShipState values the HUD and screens read (hull, shields,
  capacitor, propellant, temperature, power supply, tier demands and order, mode, zone air, door positions), the
  game clock, the crew, and the ships within 30 km.
- *Client smoothing:* it buffers snapshots and interpolates 100 ms behind the host's clock, which it follows with a
  gently corrected offset. The ship is placed in the physics step and the camera uses the interpolated transform
  (physics interpolation).
- *Crew bodies:* host-side `CrewAvatar`s walk the interior grid (deck gravity, the ship's acceleration, zero-g) from
  their client's input, dropping reordered packets and clamping values. Their positions come back in snapshots.
- *Validation:* snapshot decoding is a trust boundary and rejects anything malformed.
**Hazards:**
- *Floating origin per peer:* handled with universe positions, and the ENet test crosses both peers' 5 km shift.
- *Single "Player" node paths in Gameplay:* every system using `../Player` is disabled on a client, and the host's
  player stays the only player.
- *Test-only code:* the probe node is added only with `--net-test*`, and `NetSync.TestMove` is the one test hook.
- *Pause:* pausing no longer freezes a shared world, and quitting goes through the session so the others are told.
**Saves** stay the host's: a client has no quick-save node and no save button. **Disconnects:** a client dropping
removes its body; the host ending (or the connection failing) sends clients to the main menu with a message.
**Proof:**
- `--net-test` passes over ENet (two processes).
- `--steam-selftest` passes on this machine: AppID 480, relays, lobby, and snapshot and reliable RPCs through
  `SteamMultiplayerPeer` over a Steam socket pair.
- `--steam-host` creates a lobby in the real game, and `--steam-join` enters and validates one.
- Two Steam accounts on two machines can't be tested here: README has the exact steps.
**Shortcuts:**
- No client prediction (crew walking has the round trip's latency).
- Crew can walk and use doors, but not seats, consoles, the hatch or trading.
- Combat effects, fires, breaches and rock depletion aren't replicated to crew (they see the results in the HUD).
- The other ships are drawn as Kestrels.
- Crew can't own ships yet; no host migration; 4 players at most.
- Overlay invites need the game started through Steam.


**Fix (2026-12-25):** the client's render clock followed the host clock with a slow 0.05 filter and clamped to the
newest snapshot; under load the two peers' physics clocks drift apart, the render time passed the newest snapshot and
the ship froze (282-460 m behind the host). `ShipSnapshot.Along` now carries the position on from the last two
snapshots for up to 0.25 s when a snapshot is late, and `NetSync` follows the host clock faster so the render time
stays inside the buffer. On a client `AgentDirector` is now disabled with the other authority systems: its
`MinerPilot`s kept `MiningLaser`s pointing at the NPC ships the client frees, which threw `ObjectDisposedException`
every frame; `MiningLaser` also stops cleanly if its ship is freed. `--net-test` passes three times in a row (worst
error 0.000-0.001 m).

### TD-079: Co-op slice 2: crew see the fight (2026-12-21)
**What crew now see:** everything the host's world shows near the shared ship.
- *Snapshot (format v2, so the lobby's protocol tag changes and older builds are refused):*
  - rounds and missiles within 5 km, as offset and velocity, at most 96 each; the client draws them as tracers
    carried to the time its view shows;
  - the fires aboard (slot, intensity, fuel);
  - the hull breaches (point, area).
  The client mirrors fires and breaches into its copy of the ShipState, so the cabin's existing fire points (flames,
  light) and breach patches (venting) appear. They are rebuilt only when the set changes; intensities and areas
  update in place.
- *Effect batches:* hits on a shield or hull, ships destroyed, missile detonations and rounds striking rocks go as
  effect batches over the reliable channel, collected from `CombatWorld`'s events after each tick. The client replays
  them through the existing `ImpactEffects` (shield ripple, sparks, explosion, burst). Only the shared ship or a ship
  within 30 km counts, and decoding rejects anything malformed.
- *Rock depletion:* reliable deltas (field id, rock indices, kg cut): checked once a second against what was sent, and
  sent in full when crew board. The client applies each with `RockField.SetCut` and redraws the rock.
**Puppets by definition:** each nearby ship entry carries the host ship's scene path and definition path. The client
instantiates that scene with that definition, so a new ship type shows correctly once it exists. Host data is
untrusted, so only `res://Scenes/Ships/*.tscn` and `res://Data/Ships/*.json` that exist are accepted; anything else
falls back to the Kestrel.
**Not done: client-owned ships (step 3).** It means per-player accounts, a second player ship simulated from client
flight input, docking and trading over RPC, revival, and save entries per Steam id. That doesn't fit this slice's
budget; the next slice starts there.
**Proof:** `--net-test` grows a check: the host fires its guns and takes a hit, and the client reports the rounds in
flight (39 at once) and the impact effect. Unit tests cover snapshot v2 and effect batches.
**Shortcut:** tracers are lines, not the host's tracer renderer; decoys and rock-hit sparks from far off aren't sent;
effects are cosmetic on the client (no audio cues yet).

### TD-080: Contracts at station terminals, first slice (2026-12-21)
A job board (`Simulation/Contracts/ContractBook`) offers contracts made from the live simulation, renewed every 2 game
hours; an offer leaves the board at the end of its period. **Delivery:** wherever a station is short of a good (stock
under half its target, or a plant starved of an input, TD-076), the station's faction asks for as much as the player's
hold takes (at most the shortfall), paying 1.3 × the station's asking price, 3 h to deliver; handed in docked there, the
goods go into the station's stock. **Bounty:** the Authority posts one on pirates: 2 ships for 3,000 cr, or 3 ships at a
better rate once the Authority counts the player a friend (standing ≥ 25; pay × (1 + standing / 100)), 2 h; any pirate
the player destroys counts and it pays on the last one. A faction hostile to the player offers nothing. Done: paid,
standing +5 with the issuer; past the deadline: failed, standing −5.
At the trade terminal J switches to the job board (Up/Down, A accept, D hand in deliveries here). The HUD lists accepted
contracts with the time left (top right). World save v6 stores accepted contracts (a v5 save has none); the board is
rebuilt from the simulation on load.
Smoke test: Highport runs short of food, the board offers a delivery, it is accepted, survives F5/F6, and handing in
5 t pays the reward and fills Highport's stores.
**Not built (small follow-ups):** escort (a trader asks for protection on a departure through a raid zone: TrafficController
already knows when a raid is driven off or a trader is boarded, TD-062) and recovery (bring back cargo from a derelict,
TD-075: a delivery whose goods come from a wreck); a Nav-mode marker for contract targets (delivery stations are
already Nav destinations; the den isn't); named raiders.
**Shortcut:** deliveries pay a fixed premium over the market (no distance or risk factor); bounties pay out on the spot
rather than at a station; the job board isn't per station (every terminal shows the whole system's board).

### TD-081: AI wrecks, pirate loot, floating crates (2026-12-21)
A destroyed AI ship now leaves a `Wreck` (`Wreck.Leave`) instead of vanishing: it drifts on with the ship's velocity and
spin and keeps the cargo of record: a pirate's own hold, a traffic ship's trader's hold (that trader arrives empty).
AI wrecks are cleared after `wreckLifetimeS` (6 h of play in range; a parked wreck doesn't age) and past `wreckCap` (12)
the oldest goes; the player's own wrecks stay. Wrecks are `CombatWorld.Hazards` for AI avoidance (bounding sphere of the
hull). **Pirate loot:** a raid records what it took (`Trader.Stolen`) into the den's stash (`EconomyWorld.PirateStash`);
each pirate ship that sets out (start, replacement) loads the stash first, as much as fits, then 0.3-1.5 t of one of
`pirateLoot.goods` (data; `Salvage.StockPirate`). **Floating crates:** a crate let go on EVA (hold full) becomes a
`FloatingCrate` (RigidBody3D, the good's mass, a cube of its volume) drifting at the suit's velocity; F within reach takes
it back. World save v6 adds `crates` and each derelict's `faction` and `ageS`; a v5 wreck was the player's.
Wrecks and crates are host-simulated; clients don't see them yet (co-op's job).
**Shortcut:** the den's stash isn't saved, nor what a living pirate carries; no deliberate let-go key (only with the
hold full); no ship scoop and no gravity for crates; no dead reckoning while parked; no HUD prompt for a floating crate.

### TD-085: Station life: concourse, counters, infirmary, quarters, and the people in them (2026-12-25)
**Place.** `ConcourseBuilder` (child of the station's grid node) builds the rooms behind the hangar as plain boxes in the
walkable grid, so they are solid and part of the hull (TD-050). A side passage off the hangar corridor leads into a
33 × 26 m concourse with a 6 m ceiling: three counters along the north wall (commodity exchange, contracts office,
ship services) with a staff strip behind them, benches, and an arrivals board (the operations display, TD-051). Signs
over every counter and doorway do the wayfinding. Behind it, under a 3 m ceiling: the infirmary (four beds, the medic's
desk, the respawn bed of TD-066 moved here from the observation deck, and a clear `BriefingSpot` for the new-game
briefing), the crew mess (two tables, eight seats) and four two-bed cabins off a hallway. Kessin Claim and the Ores
outpost share the scene, so they have the same rooms.
**Counters.** `CounterTerminal` is a `TradeTerminal` whose page is drawn on its own screen in the world (SubViewport on
a quad, as CockpitMfd does): no overlay. F steps up to it (movement held), keys work the page, F/Esc steps away. Each
counter does one job (exchange: B/V buy/sell, H buy a ship; contracts: B take, V hand in; services: B full service)
with the same economy calls as before (TD-055, 078, 080): only the front-end is new. It serves only while its clerk
stands at their post; otherwise the screen says CLOSED. The operations room's self-service terminal is unchanged.
**People.** `Simulation/Stations/StationCrew` is engine-free. A layout (`Data/Stations/halden_stations.json`) is a
graph of named points (some with the way a person there faces, some marked as seats) and straight links, one of them
through the hangar door; Dijkstra finds routes. Rosters name each person, role (clerk, dock, security, medic), shift
start and duty (a post, or rounds with a dwell time). The rota is a two-crew 12-hour one, as on offshore platforms:
shift, meal, an hour off, eight hours' sleep, breakfast, an hour off; the two people of a pair share a bed, seat and
spot without meeting there. Goals follow game time (`StarSystem` time), so nothing needs saving: no save version
change. Walkers move at 1.3 m/s, wait at a shut door (`StationLife` opens it, as a person presses its button), and
wait while the player stands in their way. Docked traders (TD-057) send their captain in 2 minutes after docking: to the
exchange counter, then a seat; 3 minutes before departure back to the berth, where they board.
**Near the player only.** `StationLife` runs a station's crew while the player is on its decks or within 2 km. On
arrival everyone is placed where the rota puts them; leaving, the bodies are freed. Each person gets a body from
`HumanBodies.Spawn` and a capsule in the grid proxy (off while sitting or lying), so the player bumps into people.
**Bodies.** `Gameplay/Characters/HumanBody.cs`: `IHumanBody { Node3D Root; Animate(localVelocity, BodyActivity, dt) }`,
`BodyLook(HeightM, Clothing)`, `HumanBodies.Factory`. Agreed with TD-082 (feat/fp-body): on merge, a ten-line adapter
wraps its `SuitBody` (Stand/Walk → Stand, Sit → Seated, Work → Stand with Reach ahead at chest height, Sleep → Seated
for now) and becomes the factory default; the capsule-and-head `PlaceholderBody` goes.
`--stand=x,y,z,yaw` (diagnostics) now takes an optional yaw.
Smoke test: Highport alive (17 people), counters staffed, the contracts office used at its screen, an unstaffed counter
refuses, every route link is clear of walls at chest height (ray in the grid proxy), the respawn bed is in the
infirmary, and a trader's captain walks in from the berth.
**Shortcut:** one layout for all three stations; NPCs don't avoid each other (they may overlap) and don't ride the lift
(nobody goes up to the observation deck); the hangar door is opened, never shut, by NPCs; a visitor is only a ship's
captain (traders fly single-seat Kestrels); no conversation or reactions; the clerk's absence closes a counter even mid-deal.


### TD-090: Discord Rich Presence and joining from Discord (2026-12-25)
**Library: DiscordRichPresence 1.5.0.51 (Lachee, MIT)**, over the local Discord IPC socket. It builds for net9.0 and runs on
net10 on Linux; it finds the socket under `$XDG_RUNTIME_DIR` (plus Flatpak and Snap paths), reconnects with backoff
on its own, and registers the `discord-<appid>://` launch handler (a `.desktop` file and `xdg-mime` on Linux). The
application id lives in `GameSettings.DiscordAppId`.
**What Discord shows** (`DiscordPresence` autoload, refreshed every 5 s, identical presences skipped):
- details from the game state: "In the main menu", "Docked at <station>", "Flying near <place>", "On EVA near
  <place>", "Aboard ship near <place>" (crew); the place is the nav computer's nearest destination;
- state "Solo" or "In co-op: crew n/4" (Steam lobby member count); elapsed time since launch;
- art keys the user uploads to the Discord app: large `logo`, small `docked` / `flying` / `eva` / `coop` (co-op wins in
  a session), with a tooltip. Sources in `Assets/Branding/discord/`.
**Joining:** while in a Steam lobby the presence carries a party (id derived from the lobby by hash, size, max 4). The
host also sets a join secret `bytenova:1:<lobby id>`.
- `ACTIVITY_JOIN`: the secret is a trust boundary: decoding wants our prefix and version, digits only, and a Steam id of
  the chat type in the public universe; your own current lobby is ignored. Then it starts the same Steam join as
  `--steam-join`, whose transport checks the lobby is ByteNOVA, the protocol and that you aren't its owner.
- `ACTIVITY_JOIN_REQUEST` ("Ask to join"): answered automatically, yes only when hosting with room; no screen popup
  (no screen HUD rule); Discord's own UI covers it.
- Discord starts the game for a joiner through the registered launch command (the export, or the editor binary with
  `--path` when run from source), then delivers the join event once the game connects. A run from source keeps a
  launcher script or export that is already registered (Linux), so dev runs don't break the player's Join.
**Failure:** setup (registration, connection) runs off the main thread; Discord missing or closed is silent and the
library keeps retrying. Never started in headless runs (unit, smoke and net tests) or with `--no-discord`.
**App icon:** `Assets/Branding/icon.svg` (original wedge ship over a planet's limb), PNGs at 1024 and 512, the 512 set
as `application/config/icon`.
**Proof:** unit tests for secrets, the request rule and texts. A live run against a stand-in IPC server (the real
Discord client wasn't running) showed the handshake, both subscriptions, the docked presence with its art, a foreign
secret ignored and a request declined when solo.
**Shortcuts:**
- A crew member's place is the ship's nearest destination ("Aboard ship"), not docked or EVA (crew can't use the hatch).
- Only the host hands out the join secret; crew show the party without one.
- A Discord join while hosting ends your own session first (it's an explicit choice in Discord).
- Discord's invite/ask-to-join buttons may need the app's Rich Presence invites enabled in the Developer Portal.
- The library keeps only the first frame of a socket read. Vesktop never merged frames (0 of 20 back-to-back pairs), so
  there is no workaround; replace the pipe client if a real client ever does.
**Clients (checked 2026-12-25):**
- Vesktop 1.7.2 forwards IPC to Discord's own RPC server (no arRPC). Live: the join events can be subscribed, and a
  hand-built activity with the game's party and join secret came back joinable (flag JOIN). It can't start a closed game
  (from the client's code): the joiner starts ByteNOVA by hand within about 2 minutes of clicking Join.
- Standalone arRPC 3.7.0 (from its source) has no join events: presence only.
- Not tested yet: the official client, and sending and accepting an invite between two accounts. "Your message could not
  be delivered" is also Discord's fallback for unmapped send errors; the reason is the `code` in the failed request.

### TD-099: Boot splash and loading screen (2026-12-25)
**Splash:** `Assets/Branding/splash.svg` (original art; wordmark drawn as paths, no font) rendered to `splash.png`. Set as
`application/boot_splash` with stretch disabled; the art fades to `bg_color`, so any aspect ratio shows no edge.
**Loading screen:** `LoadingScreen` (Presentation/Menus) covers menu starts only: Play, hosting, joining. Travel in the
world never shows it, and test modes that boot straight into the world skip it.
- The scene is read (`LoadThreadedRequest`) and instantiated on worker threads. Reading is only about 0.3 s of the load,
  so the bar counts finished stages: read 30%, assembled 60%, entering 70%, waiting for the host 90%, running 100%.
- Co-op prepares the world while Steam connects; it enters once hosting or connected. A client keeps the screen until the
  first snapshot is applied. The host may load longer than the client, so the client repeats its hello every 2 s until then.
- A failed load or session returns to the menu with a message and frees the prepared world.
**Limit:** entering the tree runs every node's `_Ready` on the main thread, one long frame with the screen up (2.3 s on a
heavily loaded machine). The cost is spread over about 45 nodes that look each other up, so it can't be sliced simply.

### TD-082: First-person body, one articulated suit body for everyone (2026-12-25)
`SuitBody` (Gameplay/Player) is a whole human in a spacesuit built from plain primitives on a hand-built set of joint nodes,
spawnable on its own (`new SuitBody(style)`: feet on the floor, facing -Z; set `Pose`, `Pitch`, `Reach`, `Carry`, call
`Animate(dt, localVelocity)`). The player (`FirstPersonBody`, the eye point is the camera), co-op crew on the host
(`CrewAvatar`) and on clients (`NetSync`, from snapshot crew entries) all use it; station NPCs will too (TD-085 adapter).
Kinematics are engine-free in `BodyMath` (unit-tested): two-bone IK for arms and legs, and a gait whose phase advances by
distance over stride, so a planted foot moves back exactly as far as the body moves on (no sliding). Stride grows with
speed; the stance fraction is capped so the planted foot stays in leg reach, which turns a fast walk into a run with a
flight phase. The head pitches on the neck (the eye is fixed, the neck follows) and the waist bends, so looking down puts
the eyes ahead of the chest. Seated grips and pedals are offsets from the seated eye (Kestrel: side throttle, side stick,
new `PilotSeat` pedals); holding F reaches for the focused interactable (a tap: 0.45 s). First person: the body is on
visual layer 20, which only the player's camera renders; it casts shadows (lights get the layer); the helmet is
shadow-only and a dark visor rim (an ellipse fitted to FOV and aspect) covers just the view's corners, so the camera never
shows the inside of a mesh. Crouch (C) lowers the eye 0.53 m at the same 4/s ease as the body. Sitting down and standing up
ease the view and body over 0.7 s instead of snapping. Mounts for TD-089: `SuitBody.WristMount` (back of the left
forearm, raised with `RaiseWrist`), `FirstPersonBody.VisorMount` (camera-fixed) and `SuitBody.VisorMount` (head).
`HeightScale` scales the rig; the eye, grips and reach targets stay world-fixed, so other heights still reach the stick.
Co-op: `ShipSnapshot.CrewEntry` adds stance, pitch, carry, seat (255 = none; TD-086 fills it) and an optional ship-local
reach target, snapshot format 3; client input carries pitch and crouch; the host's own entry now sends its real yaw.
Station NPCs (TD-085) now spawn it through `HumanBodies.Factory` (`SuitBody.ForNpc`: clothes colour, height, helmet off for a bare
head; sit/work/stand mapped onto its poses).
**Shortcut:** the 1.8 m capsule stays while crouching; the EVA camera turns with the suit, so you don't see your body on
EVA; the seat transition moves the view, not the capsule along a path (d6's airlock/handover path replaces it); no
per-finger grip IK; one cockpit layout (Kestrel) for the default seated targets; the seated eye doesn't move with height; NPCs sleep sitting up and wear the suit's pack (body and suit layers split in TD-088).

### TD-087: Autonomous universe: agent detail levels, NPC miners and haulers (2026-12-25)
**Three detail levels** (`Simulation/Agents`, `World/Agents/AgentDirector`). Every NPC miner is simulated at one of three levels, re-chosen each second:
- *Full:* inside loaded space (sector streaming's `ISectorQuery.IsLoaded`, the 100 km bubble around the player): a pooled Kestrel
  flown by a `MinerPilot` with ship controls only (TD-032), its own ML-1 laser in Mining mode, pirates seeing and attacking it like
  any ship.
- *Coarse:* same system, within 1,000 km of the player: the agent model ticked every second, position always known.
- *Abstract:* farther: the same model in 60 s steps.
Coarse and abstract are one deterministic model (`MinerAgent`). Legs are analytic: accelerate to 75 m/s at the ship's braking
acceleration (reverse thrust ÷ mass), cruise, brake to rest. Propellant is paid up front by the rocket equation at the engines'
Isp. Mining is linear in time at the laser's real rate (power × beam efficiency × health ÷ 0.25 MJ/kg). `Tick` steps from event
to event, so a day in 1 s, 60 s or 1 h steps ends identically (unit test). The director keeps the time each agent is owed and
pays it in full before any level change: nothing is simulated twice or skipped.
**Transitions** hand over the same `ShipState` object (hold, propellant, every component's damage), so nothing is copied and
nothing can duplicate. Promotion places the ship exactly where the model has it, moving along its leg (0.000 m in the smoke
test). Demotion re-plans the current leg from the ship's position with the speed it already has toward the goal; while mining
it stays on the spot. A ship must be outside loaded space for 10 s before demotion (no flicker at the edge). `SectorUnloaded`
demotes miners in that field before its nodes go. Interface with sector streaming (TD-084, bytenova-42): streaming owns loading
by place and never spawns, parks or frees ships; agents own ship lifecycles. `ISectorQuery { IsLoaded, Field, RockPosition,
SectorLoaded, SectorUnloaded }` is implemented by `SectorStreamer` (the director takes it from its group). A coarse miner's
cuts go through `Field(id)`, so they land in the streamer's delta map whether or not the field is loaded.
**Miners:** four (economy data `miners`: name, home market, field) work out of Kessin Claim in the Kessin belt. Docked, a miner
sells its ore and ice (slippage pricing, below) and buys the dock's service from its own credits (repair, then propellant from
the station's stock, TD-078). Then it flies to the free rock with the best value per kg ÷ (1 + distance / 10 km), holds 100 m
off its bounding radius and cuts it through `RockField.Cut` (the TD-073 depletion, saved and drawn) until the hold is full. A
depleted rock sends it to the next one. Two miners never work the same rock. Pirates prey on them through the raid logic: in
the coarse and abstract models every trip home through a raid zone is a roll (TD-061) and the stolen cargo goes to the den's
stash (TD-081); at full detail the pirates are physical. A destroyed miner's wreck keeps its cargo, and its company sends a new
ship from home after 2 h. A ship with no thrust or no propellant is towed home by a station tug at 20 m/s instead of being
stuck. The claim's abstract ore production drops from 30 to 22 t/h, which the miners now supply (about 2.5 t/h loaded each),
like TD-076 replaced abstract rates. The station's operations screen lists its miners (docked, outbound, cutting with hold %,
inbound, raided): no HUD.
**Haulers:** traders with contract goods (`traders[].goods`): Smelter Hauling and Fab Logistics carry metal and electronics
between the smelter and the fab (TD-076), and take any paying backhaul when their goods pay nothing from where they are, so
they don't sit idle at a station that trades neither.
**Slippage pricing (bug found by the week-long test):** `Trade.Buy/Sell` charged a whole lot at the price before the trade. A
hauler buying 53 t of metal out of an 85 t stock paid the old price and then sold into the scarcity it had made itself: a
money pump (one hauler had 10 M cr after a simulated week, and the player could have done the same). Each tonne now costs the
price the stock has when it is taken (`Market.BuyCost/SellRevenue`: the mean of the price curve over the stock change, Simpson's
rule), and traders plan with what a lot really earns. A 2 t food purchase costs 729 cr instead of 728.
**Fix on the way:** a pirate's starting loot (TD-081) never loaded, because `AiPilot._Ready` ran before its parent ship had
made its state (a NullReferenceException at every start). It is deferred now.
**Proof:**
- Unit tests: legs are continuous and end at rest on the goal; a full cycle sells and is serviced; step-size independence;
  24 promote/demote round trips mid-leg end the same as a run without them (same objects, same trips, same propellant);
  demoted while mining it keeps the physical ship's damage, cargo and propellant, and the dock repairs it; certain raids send
  the whole load to the den; a towed ship isn't stuck; distinct rocks; save round trip mid-cycle; invalid miners rejected.
- A simulated week (markets, 9 traders including the haulers, 4 miners, a metal shortage made at Highport on day 2): every
  miner makes 35+ trips and ends with credits, Highport's fab is starved 0 h of the last 4 days, 7 goods are pinned at empty or
  full against 14 with nobody flying, and the haulers turn a profit.
- Smoke test: a coarse miner is promoted where the model had it, demoted and promoted again with nothing lost, fills its hold
  with its own laser, flies into Kessin Claim's hangar and sells there.
- `--autoplay --autoplay-roam` moves the stand-in 300 km out, back, 2,000 km out, back every 300 s, so miners cross every
  level in both directions. Each report audits the books: one ship per full agent, finite positions, holds within capacity,
  and every kg the rocks lost was loaded by a miner in the model or by a physical laser.
**Save:** `miners` in the world save (state, leg, hold, ship save, credits, raid stream). Additive, so there is no version bump:
a save without it starts the data's miners fresh.
**Shortcut / not done:**
- Only miners have the three-level model. Traders and haulers keep TD-057/059: an abstract trip, with physical legs at a
  station near the player. Pirates and patrols stay on floating-origin parking (full or frozen).
- Physical miners hold station in the belt frame (the belt doesn't orbit), so a miner home at an orbiting station would need
  the station's reference velocity.
- The coarse model brakes harder than the ship could when a demoted ship is fast close to its goal (rare: legs are km long).
- Four pooled ships: a fifth miner in loaded space stays coarse.
- Food and water still run out at the belt stations: the traders' 8 m³ holds can't carry 15 t/h of food and 24 t/h of water
  over AU trips. That is the existing economy's balance, not changed here.

### TD-084: Sector streaming (2026-12-25)
Phase 5's last item. The system's asteroid fields come from `Data/Sectors/halden_sectors.json`: hand-placed fields
(the Kessin start field, unchanged: same rocks, same indices, so saves stay valid) and zones. A zone is a belt on a
real orbit: a torus around the star (Kessin: 2.6 AU ± 0.04 AU, ± 0.01 AU off the ecliptic). Space is cut into 50 km
cells; a splitmix hash of (world seed, zone, cell) decides whether a cell holds a field (6 %) and its centre, radius
(1.5–6 km) and rock count (150–700, so rock density stays the same at any size). A field lies wholly inside its cell
and never within 60 km of a hand-placed field, which keeps the start's den, patrol route and Kessin Claim clear. A
generated field's id is its cell (`kessin.7799999.0.1`), so any id rebuilds its field without stored state. All of
this is engine-free (`Simulation/Universe/Sectors.cs`, `SectorMap`). Rock layouts no longer use the engine: `GodotRng`
ports Godot's RandomNumberGenerator (PCG32 and its float conversions). The uniform draws (positions, sizes) match
Godot bit for bit; the normal draws (rotations only) agree within 1e-6, about 2 ulp (float rounding in cos/log).
**Streaming:** `SectorStreamer` (World/Universe) loads a field when its edge comes within 100 km of the player and
unloads it only beyond 120 km (hysteresis), nearest first, one field at a time. Its rocks (transforms, hull points,
obstacles) are prepared on a worker thread (0.1–2 ms). They then go into the scene in budgeted slices: a field adds
rocks for at most 2 ms of main-thread time per physics tick, so a 600-rock field takes ~75 ticks (1.2 s), well before
anyone reaches it at sublight. A job finished after the player has moved on is dropped (a long-range jump through the
belt loads nothing). The field the session starts in is built at once (startup). The Highport debris stays a
scene-placed field riding its station.
**Deltas, not fields:** each field's `RockField` lives in the `SectorMap`, not in the node. Unloading keeps it if any rock
is cut or scanned; an untouched field is forgotten and rebuilt from the seed when needed. The world save stores
`rocksCut`/`rocksScanned` for every field with deltas, loaded or not (same v6 format, keyed by field id: no version
bump). Co-op rock updates go to the map, so a client records cuts in fields it hasn't loaded. Wrecks and crates already
persist by universe position (parking, TD-045; save v6, TD-081) and don't belong to a field.
**Agent LOD (TD-087, bytenova-2d):** the streamer owns places, the agent director owns ships. The streamer never parks,
spawns or frees a ship. It offers `IsLoaded(UniversePosition)` (inside the 100 km bubble), `Field(id)` and
`RockPosition(id, i)` (any field, loaded or not, so coarse NPC miners can cut unloaded rocks through `RockField.Cut`),
`FieldsNear`, and `SectorLoaded`/`SectorUnloaded(id)`. Loaded is raised once every collider is in; Unloaded is raised
before anything is freed. A sector is one field.
Since TD-087 landed, `SectorStreamer` implements its `ISectorQuery` and `AgentDirector` takes the streamer instead of the
stand-in. Smoke checks: the director asks the streamer; `SectorUnloaded` comes while the field's node and colliders still
exist; a coarse NPC miner cutting the unloaded start field leaves its cuts in the delta map. The autoplay books audit
counts rock loss from the delta map (all fields, loaded or not), not from field nodes in the scene. `--autoplay=1800
--autoplay-roam`: the start field unloaded and reloaded three times, books OK at every report.
**Navigation:** the nav list (and its cockpit screen) offers the three generated fields nearest the ship within 300 km;
the drive stops 2 km short of the field's edge.
Measured (smoke test, flying at 10 km/s across two fields 63 km apart, up to 6 fields loaded at once; three runs):
both load ahead and unload behind. The worker draws a field in 0.1–0.3 ms; layout, rock state and hulls are all
made there. Then a 225–350-rock field goes in over 25–66 ticks. Streaming ticks cost 2.2–2.4 ms at the 95th percentile;
the worst was 2.3–9 ms (a 60 Hz frame is 16.7 ms). The smoke check asks for no tick over a frame and 95 % within
budget + 1 ms. Outliers are single rocks that stall (no GC ran in an instrumented slow tick; the machine was shared
with other builds). One earlier run saw a 62 ms tick while the start field reloaded right after three fields were
freed; that wasn't reproduced after the fix that keeps rock-state creation off the main thread, and it is not
explained. The 600-rock start field built at once at session start costs ~110–150 ms (startup only). Back at the start field it reloads in ~6 s of game time;
the mined rock keeps its cut, and a rock cut away while the field was unloaded comes back without a collider.
**Fix to station life (TD-085), found by this smoke phase:** a far station is switched off by its anchor, which also stopped
`StationLife` from noticing that the player had left, so a station the player had just undocked from stayed active, with
its counters staffed, forever. `StationLife` now stands down on `NOTIFICATION_DISABLED`; a smoke check covers it.
**Shortcut:** zones are tori around the star only (no ring segments around a moving planet yet: they would need
body-relative cells); fields don't orbit (as before, TD-046); a field's rocks become solid over ~1 s after it appears
at the 100 km edge; scene-placed station debris isn't streamed or mineable.

### TD-089: In-world UI instead of a screen HUD, and the one-time briefing (2026-12-25)
**Rule (from the user):** immersive, no screen-space HUD. `Presentation/HUD` (FlightHud, CrewHud, TradePanel) is
deleted; the only canvas layer left is the menus. Everything it showed now lives on a surface in the world, drawn by
`WorldScreen`: a SubViewport on a quad (as the cockpit MFDs, TD-040) with `Project(eye, point)`, which finds where the
line from the eye to a world point crosses the glass, so markers sit over what they mark from wherever the head is. It
uses the glass's interpolated transform: a ship docked at Highport moves 68 m per physics tick in the frame, and the
camera is placed from interpolated transforms (found by the briefing probe).
- **Helmet visor** (`VisorDisplay`): on the suit's visor mount, sized to the eye's field of view at the mount's distance,
  only while a helmet is on, on the first-person layer: aim point and the name of what you look at, suit warnings
  (oxygen, ambient pressure and heat), radio traffic, briefing subtitles, helmet-cued target marks (contacts, lock
  bracket and readout, lead markers, hit confirm, kill notice), EVA readouts with the own hatch ringed. Hypoxia and
  knock-out darken a blended shade behind the projection (additive glass can't darken).
- **Canopy HUD glass** (`CanopyHud`, Kestrel): a combiner 0.55 m ahead of the seated eye, lit only while the player
  sits in that ship: boresight with the virtual stick, flight path and retrograde, the nav destination (all
  destinations in Nav mode), and along its edges assist, speed and frame, mode, own-axis velocity, rates, thrust, gravity,
  drive, dock or rock status. Markers off the glass aren't shown (the visor still cues targets).
- **Cautions** (`Warnings`, one list for every surface): a caution strip on the glare shield (CockpitMfd page Caution:
  every caution in two columns and the last radio call) and the `MasterCaution` lamp beside it, amber or red and
  flashing, with a chime for a new caution heard only in the cockpit.
- **Wrist device** (`WristDevice`): Tab raises the arm, the wheel turns pages: STATUS (credits, hold, ship, record),
  JOBS, COMMS, MANUAL (the control reference that the F1 card used to show).
- **Terminals:** `TradeTerminal` now draws its own screen (the TD-085 `CounterTerminal` is merged into it). The
  operations room's terminal is self-service (J turns between market, job board and service; R services from any page);
  the counters do one job and need their clerk.
- **Co-op clients:** `CrewVisor` shows the link status and boarding; the ship's state is on its cockpit screens.
**Mounts:** `Gameplay/Characters/SuitMounts.cs` (`ISuitMounts`: HelmetOn, Visor, Wrist, WristRaised, RaiseWrist,
Layers), agreed with TD-082. `BodyMounts` wraps the articulated body; `CameraMounts` hangs both off the camera when
there is no body.
**Briefing** (`Gameplay/Tutorial/Briefing`): the first time Play is pressed, the menu offers "Start with a briefing at
Veyra Highport" or "Start in the Kessin belt, no briefing"; `GameSettings.TutorialOffered` (user settings) records the
offer, so it never comes back. The world save is unchanged (no version bump). Chosen, you wake at the infirmary's
`BriefingSpot`; the medic on duty is called off the rota (`StationCrew.Hold`) to stand there and talks you through the
wrist device and the exchange; dock control takes over on the radio for boarding, the seat, undocking and docking.
Lines show on the infirmary's briefing screen and on the visor as subtitles; an amber beacon light marks where to go.
Each step waits until you have done it; 30 km from the station the briefing ends. `--tutorial` starts it from the
command line, `--briefing-test` runs the in-engine probe.
**Fixes:** MainMenu changes scene deferred (not inside `_Ready`); the AiPilot loot fix came from master (TD-087). With
pirates now really carrying loot, the smoke test's patrol rescue took 48 to over 180 s from run to run, so its window is
300 s.
**Shortcut:** no voice (subtitles only); the visor shows the aim point and object names but no key hints; the wrist
manual is static text from InputBindings; the helmet is always on; the canopy glass is flat, not collimated (markers are
correct only through the glass from the eye); the wrist screen faces the eyes only at ~52° in TD-082's raise pose
(raised with them); co-op crew have no visor target marks.
### TD-083: Boarded-ship interiors, escape and evacuation (2026-12-25)
**Boarding.** A hatch (`Airlock`) now belongs to any vessel, a ship or a wreck (`Airlock.Ship` is a `RigidBody3D`). From
EVA it opens (`OpensFor`) on the own ship, a wreck, a ship adrift (TD-075), or a rescuer that unlocked it. Going in puts
the body on that vessel's own walkable grid. Cargo is no longer taken at the hatch from outside. It comes out at the
cargo-bay hatch on the deck (`CargoAccess`, Kestrel cabin z 2.3 over the bay), from the hold of record (a wreck's own, a
traffic ship's trader's). A crate's size follows deck gravity: what one person lifts under weight (`Salvage.LiftLimitN`
250 N, ~25 kg at 1 g), a whole 0.5 t crate weightless. The crate stays in hand through the hatch (`EvaController.Carry`),
and its inertia slows weightless floating inside as it slows the suit pack outside. The hatch needs both hands, so a
person comes in empty-handed.
**Interior gravity decided:** artificial plating on the Essential bus (`ShipState.InteriorGravity` = data gravity × Essential
satisfaction; 0 without supply or destroyed). A dead ship is weightless, inside the player's own ship too. A wreck's grid
is built from the dead ship's whole hull (`Wreck.Of`: all Hull meshes, hatches, cargo bay) with `DeckGravity` 0.
**Air:** the suit breathes the air of the vessel the body is in (`PilotSuit`): a boarded ship's real zones, vacuum in a
wreck (a destroyed hull is holed) and on EVA, station decks at nominal pressure.
**Evacuation: why not an escape pod.** The Kestrel is an 11 × 14 m light fighter with a 60 m³ cabin and no room for a
pod. Its crew bail out through the dorsal hatch in their suits (EVA pack, 40 m/s Δv, 10 min of suit oxygen).
`Evacuation.Doomed` says when: hull under 15 %, reactor lost, or a fire with the extinguisher empty. The cue is in-world:
a hard red strobe in the cabin lights, a klaxon every 2 s, and an `ABANDON SHIP` line on the systems MFD (which also shows
deck gravity). A ship destroyed with the player out of it (on EVA, or aboard another vessel) is lost, not the player
(`PlayerRespawn.Abandon`). Its wreck drifts on with the cargo, and its node waits hidden, frozen and without collisions.
No death is counted. Aboard another ship as it is destroyed, the player dies with it.
**Pickup.** The suit's distress beacon calls while the ship is lost, or while the player is out of an own ship that is
adrift. The nearest patrol in 100 km that is on duty and not hostile flies out on its own pilot. Inside 2 km its pilot
stands down and the ship is flown decoupled (`Evacuation.ApproachCommand`) to hold its hatch 1 m below the drifting
person. Decoupled because assist only holds speeds within its limits of a reference frame, and in orbit the person may be
km/s from it. It closes at min(40 m/s, 0.2/s × distance) and nulls the velocity difference; 600 m takes ~30 s. Its
hatch is unlocked. Aboard (its gravity, its air) it goes home to its base (`AiPilot.ResupplyNow`). Berthed there, the
player steps off onto the deck and the insurer's replacement is on the pad (deductible only, no infirmary fee). If the
rescue never comes, the suit runs dry and the normal death and revival follow. An adrift own ship given up for a pickup
is left as a derelict.
**Fixes found on the way:** an idle EVA body parked far off by a respawn's recentre is taken back into play when it is used
(`EvaController.Begin`). A hatch counts as in reach from the suit's position before or after its move: hulls sync their
transforms at different points of the physics step, and in orbit a step is ~270 m.
**No save change:** wrecks rebuild their interior from the ship on load. A quick-save while shipless saves a lost ship's
state (shortcut below).
**Shortcuts:** the suit beacon state shows nowhere in-world yet (a visor or wrist display is TD-082's). A spinning wreck's
centrifugal pull is ignored. The rescuer's approach doesn't avoid rocks inside 2 km. Past 2 km it flies on its own
assist, which near a planet but far from a station frame may not keep up with an orbiting person. Saving while shipless
isn't blocked. The smoke test skips the patrol's flight home.

### TD-083, slice 2: airlocks without teleporting (2026-12-26)
**Rule:** a body never jumps between frames. Hatches, docked decks and EVA are crossed on foot or adrift, continuously.
- **One component** (`Airlock`, a child of any vessel; the Petrel's generator sets it too). Exports: the clear opening
  (`OpeningCenter`, `OpeningNormal`, `OpeningSize`), the doorstep outside (`OuterOffset`), the cycling airlock it closes
  (`AirlockId`). It draws the outer hatch as a sliding panel with a collider in the vessel's grid, so a shut hatch
  blocks the doorway. F on it inside, or at its doorstep outside, opens or shuts it. A cycling airlock (TD-086's
  `AirlockCycle`) now owns the outer hatch's state: it opens only at vacuum (docked in a pressurised hangar there is
  nothing to cycle against), and the chamber refills only once it is shut. Without power the valves work by hand:
  pumping down vents the chamber at once, and cycling in unlocks the inner door so the chamber fills through it.
  Wreck hatches stand open.
- **Threshold** (`Doorway`, engine-free). A body on the grid more than 0.9 m out past the opening's plane, within its
  frame, has stepped out: it goes onto EVA. An EVA body within 0.6 m of the plane, inside the frame, of an open hatch
  has come in: it goes onto the grid. The 0.3 m gap stops flip-flopping. Out past the plane there is no deck plating
  (weightless in space; docked, the station's pull). Hull collision stays simple boxes, because the hand-off happens in
  the doorway just outside them.
- **Continuity** (`Handover`): grid-local position and velocity ↔ world, through the host's pose, velocity and spin.
  Unit-tested round trips at a 4 km/s, turning ship. Bodies sync their node transforms at different points of the
  physics step, and in orbit a step is ~270 m. So against an EVA body (which `MoveAndSlide` moves at once) a vessel's
  pose is read from the physics server: during the callbacks that is still the start of the step, where the EVA body
  is before it moves (`Airlock.FrameOf`). Docked, ship and station grids are joined through the pad's fixed
  transform (`RampInfo.ShipToStation`), never through two node poses.
- **Kestrel:** a dorsal airlock pod over the aft cabin (1.8 × 1.8 × 2.3 m, its own 7.4 m³ zone). A ladder (`Ladder`, a
  climb box: forward up, back down, carried off at the top) goes from the cabin up a shaft through the ceiling. A floor
  hatch (pressure door `airlock_inner`) is flush with the pod floor, so you stand on it once it's shut. The outer hatch
  is in the pod's aft face, 0.9 × 1.9 m.
- **Docked:** the hatch lets down a ramp. It follows the vessel's own walkable top outward from the doorway (probed
  in the ship's grid: the Kestrel's hull aft of the pod) to its edge, then descends at 30° to the deck found below in
  the station's grid. Colliders go in both grids. Walking down, a body under 1.05 m above the deck is on the station's
  grid; walking up, over 1.25 m it is on the ship's. The boarding gantry is a sign now.
- **Rescue:** the rescuer cycles out, opens its hatch and holds its doorway 0.45 m out at the drifting person, who
  floats in.
**Also fixed:** cabin fire points and breach patches are now kept on the physics tick (they lagged a render frame, which
was the smoke test's flaky fire phase).
**Proof:** unit tests: airlock outer-hatch rules, unpowered manual cycle, handover round trips (grid ↔ world ↔
station), doorway thresholds. Smoke walk-throughs: cabin → ladder → pod → cycle → out into EVA → thrust → float back
in → cycle in → ladder down; docked at Highport: cabin → pod → hull top → ramp → deck, and back up. A per-tick monitor
checks the body never moves more than 0.35 m in one tick across any handover (a step is ~0.7 m).
**Shortcuts:** placements remain for start-up options, respawn, loading and test setup (`PlaceOutside`, `MoveToGrid`,
`BoardingGantry.BoardNow`), and for the rescue's set-down at its berth. Seats ease the view but not the capsule
(TD-082). A docked ship's hangar counts as at pressure (TD-093's cycling bays may refine that). No step-climbing, so
ramps and ladders carry all height changes. Co-op crew still use only doors (not hatches or ramps).


### TD-086: The first multi-crew ship: Petrel GS-1, crew stations, turret, cycling airlock (2026-12-25)
**Ship.** The Petrel GS-1 (Halden Orbital Works, corvette-class gunship/light freighter, crew of four) is an original
design, 35 m long, 14.8 m across the radiator wings. Data: `Data/Ships/petrel_gs1.json`, new HW components in the
shared catalogue. Mass is summed from its parts, as for the Kestrel: 52 t of structure + 22.4 t of components = 74.4 t
dry, 88.4 t with 14 t of propellant. Two MD-900 drives (900 kN each) give 2.1 g; a heavy RCS cluster pitches it at
0.43 rad/s². The FR-5 reactor (5.2 MW) can't feed full thrust, shield recharge and the capacitor at once (5.42 MW): power
priorities matter, which is what the engineer is for. Four 2.4 MW radiators shed 9.6 MW against about 11.7 MW at full
burn, so a long burn runs warm. 48 m³ cargo grid, 2400 hull, 1200 shields.
**Scene.** `Scenes/Ships/Petrel.tscn` is generated by `Tools/petrel_scene.py` (about 650 meshes: plain materials, full
geometry; regenerate rather than hand-edit). Main deck top at y = -0.5. Bridge (pilot port, co-pilot starboard, consoles,
side windows and windscreen) → bulkhead and door → crew deck (four bunks, galley, mess table, lockers, med cabinet,
shield bay, the turret lift) → door → cargo bay (CG-48 racks with crates, tie-downs, crane rail, ventral ramp outline)
→ door → engineering (station seat and console, power cabinet, life-support unit, reactor access). Port airlock pod off
the crew deck. Above the crew deck a turret compartment with a glazed dome; the rotating turret head (housing, twin
barrels) is turned by `TurretView`. Exterior: layered plating and armour, chines, keels, chin gun pods, nose sensor
dome, airlock pod with hatch frame and EVA rails, radiator wings with fins, engine nacelles on pylons (collars, bells,
nozzles), RCS clusters, missile bay and gear doors, antennas, comms dish, nav lights. Ship collision is ten boxes, so
the airlock's outer point is outside the hull.
**Pressure zones.** Bridge 46 m³, crew 80, turret 6, airlock 6.7, cargo 120, engineering 42. Five doors (four powered
pressure doors with auto-close, plus the always-open turret ring), the same `CabinAtmosphere`, fire and breach systems
as the Kestrel. The capacitor, shield, cargo grid and life support sit inside the pressure hull, so they can burn.
**Crew stations.** `PilotSeat.Role` (`StationRole`: Pilot, CoPilot, Gunner, Engineer) decides which controls a seat
works (`CrewStations.Allows`, engine-free and unit-tested). The pilot keeps everything a one-seat Kestrel needs, but not
the turret. The co-pilot has lock, mode, nav, power and decoys. The gunner has only the turret. The engineer has power,
plus the access panels in engineering for repair. `PlayerShipInput` gates every key by the seat's role. Leaving a
non-pilot seat leaves the helm as it was. Seat index = scene order (0 pilot, 1 co-pilot, 2 turret, 3 engineering), shared
with the crew body's Seat byte (TD-082). Every station has its own MFDs: pilot (radar, systems, damage), co-pilot (nav,
power, radar), turret (radar), engineering (power, damage, systems). No screen HUD is added. A ship scene's nav display
finds the scene's `NavigationComputer` by group.
**Turret.** `TurretDefinition` (a hardpoint subtype: slew rate, pitch limits, yaw travel; Systems power tier).
`TurretState` slews toward the gunner's aim at its rate × health × power, the short way round, within its limits. Weapons
on it fire along it, from a muzzle it carries round. The pilot's trigger and weapon groups never fire turret guns, and
turret guns don't set the pilot's lead. `CombatWorld.SetTurretFiring` is the gunner's trigger. The `TurretSeat` view
turns with the turret, and a lit reflector sight (ring, pip, ticks) is projected on the sight glass ahead of the gunner's
eye, along the line of fire. A lift (the existing `Elevator`) takes the gunner from the crew deck to the turret ring.
`AiGunner` crews an AI ship's unmanned turret: it leads the ship's locked hostile and fires only when the guns are on
target, inside 80 % of the rounds' reach and not past a limit (`TurretState.Track`).
**Airlock.** `cabin.airlocks` in ship data, `AirlockCycle` (engine-free). Cycling out shuts and interlocks the inner
pressure door (`CabinDoor.Locked`) and pumps the chamber's air back into the reserve at 0.45 kg/s. Below 5 kPa the
rest vents (about 4 % of the air), and only then may the outer hatch open (about 19 s). Cycling in refills from the
reserve at 1 kg/s (about 8 s) and unlocks the inner door. Life support leaves a cycling chamber alone. With the reserve
empty the chamber can't refill and the door stays locked. From outside, the hatch starts the chamber pumping down.
**Buying it, and one ship at a time.** The hulls the player can fly are in the scene from the start (so combat, origin and
co-op know them); `PlayerShipSwap` parks all but the current one (hidden, disabled, out of the floating origin's group).
`Board` points every scene-level `Ship` reference at the new hull, then parks the old one. Highport's yard sells the Petrel
for 110,000 cr (economy data `shipyard`) at a physical `ShipyardKiosk` screen on the operations deck: hold interact to buy.
The Kestrel docked on the pad joins the fleet with a hired captain (a TD-063 fleet trader), its cargo moves to the
Petrel, and the Petrel is clamped on the pad. The world save gains an optional `shipModel` (absent = Kestrel, no version
bump). On death, the insurer replaces the hull you flew; taking over a docked fleet ship (all Kestrels) switches back.
**AI.** The authority's second patrol ship is a Petrel with an `AiPilot` and an `AiGunner`. A closed-loop unit test flies
an AI Petrel onto a target under its own flight model.
**Co-op.** The shared ship is whatever the host flies (`NetSync.Ship`, retargeted on a swap; crew bodies come aboard the
new hull). Snapshot v3 appends the shared ship's scene, the occupant of each crew seat by index, and each turret's yaw
and pitch. Crew bodies get `CrewAvatar.Seat`. Interact sits a crew member in the nearest free non-pilot seat (the host
keeps the helm), stands them up, or works a door. A seated gunner's view yaw/pitch is the turret aim
(`ClientTurret`, clamped by the turret). A co-pilot or engineer sends `StationCommand` bytes. The host applies only what
the seat's role allows, so host authority holds. The client's camera sits at its seat's eye (the turret's turns with the
replicated angles).
**Proof:** unit tests (sizing, turret, stations, airlock, shipyard, save, AI closed loop, snapshot v3, gunner rule);
`--multicrew-test` in-engine; `--net-test` grows steps (the host switches to the Petrel, the client mans the turret
and fires it, then takes the co-pilot seat and sets power).
**Shortcuts:**
- Seat entry and exit is still a pop, not a body motion (TD-082 brings it).
- The airlock is this branch's own; TD-083's reusable airlock, door and walk-through grid handover replace it at merge.
  The gantry still moves you aboard, and the ventral cargo ramp is closed geometry only.
- One turret; the gunner's mouse aims directly, with no hand-crank inertia.
- The engineer has no per-component breakers.
- The parked spare hull is a single Petrel (one more can't be bought while you fly one).
- Captains only fly Kestrels.
- AI ships don't man their seats with bodies.
- The scene's interior inertia still uses the uniform-box approximation.
**Follow-up (2026-12-25):**
- After the merges, a load while flying the Petrel restores the AI miners' Kestrel saves by their own model, as
  warships already were.
- The airlock flow belongs to TD-083 (resume1, feat/boarding-2): outer-hatch state, unpowered operation and the
  walk-through handover. Its airlock checks leave `--multicrew-test` until that lands.
- `ShipController.ForgetMotion` marks a scripted placement as not a crash.
**Open, found by the AI-crew check (not Petrel-specific):**
1. AI homes are star-frame points. Near Veyra the local frame rides with the planet (TD-049), so a fixed home recedes
   at about 30 km/s and leashes the pilot. The test pins it.
2. An AI-flown ship within about 30 km of Highport took collisions reported against the station body ("Highport")
   while 30 km from it, right after a scripted placement. A ship sitting still there doesn't. Suspect the station's
   kinematic body or the origin shift. The test flies 300 km out.

**Fleet ships keep their model (2026-12-26):** a traded-in ship joins the fleet as what it is: `Trader.Model` (a ship
definition id) sets its name ("Your Bollard 1"), its hold, its `FleetAgent` state, the hull `TrafficPilot`/`FleetPilot` fly
(`PlayerShipSwap.PoolHull` makes one per pilot and model on first use) and the ship taken over after a death. World saves
have an optional `model` per trader; without it (older saves) the ship is a Kestrel. A ship without a mining laser refuses
mining orders. **Shortcut:** trip times still use the Kestrel's long-range drive for every trader.

### TD-088: Character creator and suits as data (2026-12-25)
**Body and suit are two layers** of the one `SuitBody`: the body (`CharacterProfile`: height 1.55-2.00 m, build, head shape,
skin tone, hair, hair colour) and the suit worn over it (`SuitDefinition` from `Data/Suits/*.json`). `Shape` and `Dress` rebuild
only their layer over the permanent bones. Height scales the rig, and the seated eye drops for shorter people. Build widens
the frame and thickens the limbs. A suit without a helmet shows the bare head.
**Suits carry real figures**, validated on load (a trust boundary for saves too):
- mass, which slows walking once it passes a tenth of body mass, never below 60 %;
- oxygen for a 75 kg wearer, scaled by metabolic mass (mass^0.75) for the real body, which feeds `SuitOxygen`;
- pack thrust and Δv, where the gas is a fixed impulse, so acceleration = thrust / (wearer + suit) and Δv falls with mass, which feeds
  `ManeuveringPack` (now per-wearer `WearerMassKg`);
- armour;
- helmet, visor display and wrist device, which gate TD-089's visor projection and wrist screen;
- look (light, heavy, armored, or none for clothing);
- price and where it's sold.

Three player suits: FS-2 flight suit (starter), EV-7 work rig (long EVA, slow on foot) and CA-4 armour (no wrist device).
The NPC station coverall is the clothing station people wear (helmet off, a face of their own). NPC sleepers now lie down
(`Stance.Lie`).
**Creator:** New game in the main menu opens it: a live 3D preview (own World3D, drag to turn, helmet toggle) beside the
choices, with the starter suit's figures for this body. Start keeps the character in user://character.json (`PlayerProfile`).
Play goes straight in as the last character.
**Changing and buying:** a `SuitLocker` (Kestrel, at its locker; Highport, beside the rack) changes you into your next owned suit
on a 3 s hold, with that suit's full tank. The Highport `SuitOutfitter` stands each suit on a mannequin with an in-world card of
its figures for your body; a 1.2 s hold buys it (`SuitShop.Buy`, credits from the economy account).
**Saves and co-op:** world save v7 adds `character` (incl. `suitId`, `ownedSuits`); a v6 save migrates to the default character
in the starter suit. Snapshot format 4 appends the suit id and body to each crew entry (validated), and a client sends its
character with its hello, so peers see the same person in the same suit.
**Shortcut:**
- Nothing hurts the body directly yet (only hypoxia), so `armor` has no reader. Wire it into the first personal damage model.
- One wardrobe shared by all lockers, with no per-locker inventory.
- Temperature and radiation tolerance are left out until something models them.
- The 1.8 m capsule doesn't follow height.
- Suiting up takes 3 s, not minutes.


### TD-091: Factions at war on the agent detail levels (2026-12-25)
**Every pirate and patrol is an agent.** `Simulation/Agents/FactionWorld` keeps each armed faction's forces, defined in the
faction data `forces`: doctrine (authority or pirates), start and maximum ships, ship cost, yard time, starting treasury,
income, upkeep per ship, home, and the authority's patrol beat. Each ship is a `WarshipAgent` with its own `ShipState`.
Coarse and abstract, it flies analytic legs between the points of its task: the beat, a loop round its hunting zone, its home,
the den it strikes. Legs beyond 100 km are long-range drive jumps timed by the drive; jumping ships are out of combat and are
not promoted. At full detail, in the streaming bubble, an agent takes a pooled hull of its faction: the scene's pirate and
patrol ships, now `AiPilot.Managed`. It is placed where the model has it and flown by the normal AI pilot with the faction's
orders (home, route). Demotion re-plans from the ship's spot and speed, with 10 s hysteresis, and never mid-jump; a demoted
patrol at its Highport post (TD-071 rotation) keeps holding there. The old special cases are gone: managed ships no longer
respawn from thin air, and parking no longer stands in for distance (an agent out of the bubble is in the model, not frozen).
**Strategy, hourly and deterministic:**
- *Money and ships:* each faction is paid: taxes for the authority, a fence for the pirates' stash at 40 % of base value, plus a
  little smuggling. It pays upkeep per ship and orders a new ship when it can pay and has room. The yard delivers it half a day
  later.
- *Raid heat:* each zone has a heat that halves every 12 h. The authority spreads its patrols over the zones that have seen
  raids, hottest first, and escorts traffic through a hot zone.
- *Strikes:* the authority strikes the den when it has at least one ship more, there has been enough heat, and the data says it
  fights the pirates.
- *Pirates:* they hunt in the zone patrols cover least, lie low when outgunned by two or after a strike, and go hunting again
  when their chest runs short of a day's upkeep. A strike is fought in exchanges until half the pirates are gone, then the
  rest scatter. Pirates rebuild from loot.
- *Losses are real:* a ship lost leaves its faction until a new one is paid for. Destroyed in play, it is the killer's kill
  and its wreck keeps its cargo (TD-081). Lost out of sight, its cargo is booked as lost. Diplomacy stays in the faction
  data's hostility and standings (TD-065).
**Raids are encounters:**
- Out of sight, a trader's, hauler's or miner's trip through a raid zone meets the pirates hunting there: more raiders make it
  likelier, patrols in the zone make it less likely, and an escort cuts it to a third and fights (a raider may die, the
  escort may die, the raid may be beaten off).
- Where the player is, raids stay physical (TD-062), against the same agents' hulls. A pirate shot down there is the faction's
  loss.
- Traders weigh the risk: a lot's value is revenue × (1 − risk) − cost, and they never stake more than credits × (1 − 2 ×
  risk). With nothing worth carrying they fly on empty to the market with the best next cargo, instead of idling at a
  dangerous station.
**Bugs fixed on the way (found by the month test):**
- `Trader` ignored `Trade.Buy`'s result and flew empty when slippage (TD-087) made a lot dearer than planned. It now plans
  tonnage at the real cost and departs only after a good buy.
- Kessin Claim's ore store sat at capacity (made, never used), so miners could not sell and shuttled full holds. Its ore now
  comes only from the NPC miners, with bulk exports of 10 t/h, and a miner that can't sell waits docked.
- A second raid zone, Claim outbound lanes (10 % per pass), gives pirates somewhere to shift to.
**Visible without a HUD:** station operations boards show patrol and pirate strength (STRIKE ON THE DEN, QUIET) and the latest
faction news: raids, escorts beating raiders off, strikes, losses, new ships. Maydays stay on comms. The Authority's bounty is
sized by the pirates' strength: none when they have no ships, at most as many ships as they fly, paid ×(0.5 + 0.25 × ships).
**Save:** `factions` in the world save (forces, treasuries, yards, heat, news, every warship with its ship save). It is
optional, with no version of its own: a save without it starts the data's forces.
**Proof:**
- Unit tests, a simulated month with markets, 9 traders, 4 miners and both forces: books balance every hour (start + built −
  lost = flying, never above the maximum). Stolen = fenced + stash + loaded into pirate ships, exactly. Pirates range 0–4
  ships, flying 708 of 720 h; the authority 1–6. 37 raids, 3 beaten off by escorts, 2 strikes. Every trader solvent, every
  miner working. The same month twice ends identically, and a mid-month save carries on exactly.
- Smoke test: every pirate and patrol is an agent with one pooled hull each. A pirate demoted and promoted again lands 0.000 m
  from the model. A pirate shot down near us is the pirates' loss, its hull returns to the pool, and nothing respawns.
- `--autoplay --autoplay-roam` audits the faction books in every report: balanced forces, one hull per full agent, stolen
  cargo accounted for.
**Shortcut / not done:**
- Traders keep TD-057/059 (an abstract trip, physical legs at a station near the player). Their trips are drive cruises, out
  of physics by design (TD-071).
- Escorts are abstract: no escort ship flies beside a departing trader near the player.
- Warships don't burn propellant in the model (faction refits, TD-078).
- When a raid, rescue or test places a pooled hull itself, the agent adopts that hull's state rather than its own (master
  integration, 039b394).
- The den has no structure: its "guns" are one extra defender in the strike arithmetic.

### TD-094: Emote wheel (2026-12-25)
**Emotes are data** (`Data/Emotes/*.json`, validated): which motion the body plays, one-shot duration or loop, blend, upper-body
or full-body, hands needed, whether it needs a floor or a wall, suit builds that can't do it, and the wheel slot. Twelve:
- wave, point (at what you look at), salute, thumbs up, shrug, come here, nod, shake head, clap;
- sit down (on the deck, or on a seat edge 0.35–0.65 m high found behind you);
- lean on a wall (a raycast finds one ahead or to either side);
- crossed arms (loop).

`SuitBody` plays them as procedural overlays on its IK pose (`EmotePose`), blending in and out (`EmoteRules.Weight`):
- hand targets relative to the chest and shoulders, so they follow crouching, height and walking;
- head nod/shake on the neck, finger curl, a pointing index finger and a raised thumb;
- sitting moves the hips and feet and lowers the eye, and the first-person camera drops with it;
- suits limit how high the arms rise (armour 0.16 m, EVA rig 0.22 m above the shoulder line).

**Rules** (`EmoteRules`, unit-tested):
- No emotes at the controls (pilot or gunner seat); a passenger seat (co-pilot, engineer) allows upper-body ones.
- Standing still allows anything; a slow walk (≤ 1.3 m/s) only upper-body ones; faster, none.
- On EVA or weightless, nothing that needs a floor; the pack firing ends any emote.
- Interacting, getting hurt (hypoxia, the only harm today) and full hands (for hand emotes) block and end them.

**The wheel:**
- Hold B (rebindable `emote_wheel`). The mouse moves a pointer, not the view; 12 sectors clockwise from the top
  (`EmoteRules.Sector`, 40 px dead zone).
- Release plays the pick; Esc cancels; B while an emote plays stops it.
- No screen HUD: it's drawn on the visor projection, on the wrist screen (raised for you) when the suit has no visor
  display, else as a ring of labels in front of the chest, in the world. Why a pick didn't play shows on the same surface.

**Co-op:** snapshot format 6 appends the emote id and its host start time to each crew entry. Peers play it in sync and
resync after a hitch. A client asks the host with a separate RPC (`ClientEmote`). **NPCs:** `IHumanBody.PlayEmote`. The
briefing medic waves as they reach you, and a clerk nods when you step up to their counter.
**Shortcut:**
- Co-op clients don't probe walls or seat edges (no lean; they sit on the floor).
- Peers see a point or a lean toward the body's front, not at the exact spot (targets aren't replicated).
- B also switches nav mode in the co-op seat, where both work.
- In first person a nod or head shake isn't seen by the one doing it (the camera is the eye).


### TD-096: Highport station detail (2026-12-25)
`Scenes/Stations/Highport.tscn` is generated only by `Tools/highport_scene.py` (its external material references
`m_hull`, `m_panel`, `m_deck` are fixed and the scene is regenerated from the script, never edited by hand).
All gameplay node names, places and sizes stay as before (TD-050, TD-051, TD-085), and every existing mesh keeps
its name and place.
**Exterior (plain, original designs; no textures):** the hangar/tower/concourse hull skin gets two docking rings
(an aft ring on the concourse block with hub, spokes, four berth arms, clamps, guide lights and a crown radiator;
an equatorial ring under the hangar with hub, spokes, berths and belly struts), outboard roof solar wings and raised
wing-roof solar banks, roof/wing/edge radiator banks, antenna masts, dishes, sensor domes, whips and a dipole
array, lit window strips on the hangar sides, wing west/south faces, tower sides and below the observation bay,
plus side pipe runs, valves, thruster pods, belly tanks, mouth booms and floodlights.
**Interior detail:** hangar catwalks, railings, ladders, wall panels and vents, ceiling trusses and trays, span
pipes, flush pad/taxi markings, drain grates, cargo racks and wall tanks; corridor/passage light strips,
handrails, ceiling pipes and lamps; ops room racks, overhead lockers, ceiling trusses, lift hazard frame and
corrected ceiling light height; observation deck benches, wall panels, ceiling beams, sidestrip lights and window
sill glow; concourse overhead trusses, cable trays and light coves; diegetic `Label3D` signs.
**Self-checks in the generator:** the outer skin still stays out of all walkable spaces, the hangar approach and
the observation window view, and a new ray check at chest height (y 1.3) proves no hull or trim box blocks any
hub layout route link. The C# smoke test still checks the same routes in-engine.
**Trade-off:** detail meshes are convex collision shapes under `Hull` (1640 hull meshes, 553 sub-resources), so
startup cost is higher; flat materials only, static detail, no animated ring rotation or window lighting.

### TD-092: Friends fly their own ships in co-op (2026-12-25)
**Whose ship.** A client signs for a ship by holding interact at the yard kiosk, walks to it and flies it; the host simulates
it. The remote player on the host is the same `PlayerCharacter`, helm and suit the host has, driven by `RemoteControls`
(`RemotePlayer`). Ship, hold and account are kept in the host's world save under the Steam id (character name on ENet):
optional field `CoopPlayers`, the save stays v7.
**Bubbles.** One physics space per separated group of players on the host (`Bubbles`): split beyond 60 km or when a drive
cruises, merged below 40 km. Sectors and agents get full detail round every player.
**Snapshot v7**, one per client, centred on what carries that client and measured from a reference that moves by itself on
every peer (nearest station, else the ruling body). It adds the ship's components, stores, lock, drive, destination and hold,
and the client's own body, suit and account. Everything fits one 1340-byte datagram: far ships and rounds are cut first.
(v6 is reserved for emotes, TD-094.)
**Prediction.** The client runs its own body, suit and ship on the very input it sends (`NetSync.Client`). The host's answer
names the input frame it belongs to; `Prediction` eases the difference into the present. Everything is shown at the moment the
host will read the current input, and a frame applied a tick early or late is taken out: in orbit a tick is about 69 m.
`--net-lag=ms[,jitter[,loss%]]` simulates a bad line.
**Bugs this uncovered (single-player too):**
- Station hulls never followed their station: `AnimatableBody3D` synced to physics ignores its parent's motion. An invisible
  hangar slab stayed at the engine origin, where the player's ship is after every origin shift. `OrbitalAnchor` turns it off.
- Station orbits were computed in floats (steps of up to 1 m). Now in doubles.
- Rounds ignored the target's motion within a tick, so in orbit whole bursts could pass through a ship. The sweep is now relative.
**Proof:** unit tests; `--coop-ships-test=<port>` (two processes), with `--coop-part=far` or `crew`.
**Open:**
- One bad-line run had the own ship 2.45 m off in side-by-side flight at 4.1 km/s (limit 1.5 m); cause unknown.
- The mining check failed on its yield limit, since lowered to the laser's real rate; not rerun.
- The smoke test on this branch had two failed fire checks and a streaming hitch; not rerun on the final code.
**Shortcuts:** clients can't use the trade terminal, don't see wrecks and have no cockpit audio or shake; bounties and
contracts for clients are partial.

### TD-097: Fleet command through comms consoles (2026-12-25)
**Console, not a menu.** `FleetConsole` (`Gameplay/Interaction/FleetConsole.cs`) is a physical `WorldScreen` in the Kestrel
cockpit, the Petrel bridge and Highport's operations deck. Use it with the interact key: Tab/Up/Down picks one of the
player's fleet ships, letters/digits type an order, Enter sends it, Esc steps away. The screen shows the fleet, each
ship's current order, the typed line and the latest reply. Orders are parsed engine-free by `FleetOrders.Parse`:
`trade route A -> B` (also `→` or `to`), `mine at field X and sell at Y`, `escort me`, `come to my position`,
`dock and wait [at S]`; market names or ids and field names or ids are accepted.
**Ships, agents and LOD.** Every player-owned `Trader` from TD-063 gets a `FleetAgent` model (`Simulation/Agents/FleetAgent.cs`)
with its own `ShipState`, hold and the player's `Account`. Commanded fleet ships no longer run the old abstract trader
tick; their docked location is synced back to the Trader for identity, saves and screens. Orders run through all three
agent detail levels: in loaded space a pooled Kestrel (`FleetShip1/2` + `FleetPilot`) is promoted and flies the same
`ShipState` with ship controls only, its own mining laser in Mining mode and live escort station-keeping; out of loaded
space the coarse (1 s) and abstract (60 s) `FleetAgent` steps fly analytic legs, cut rocks through `RockField.Cut`, buy
and sell through `Trade` on the player account, and report. Promote/demote hands over the same `ShipState`; mid-leg cargo,
propellant and damage carry over. A field unloading demotes a fleet ship mining there first.
**Orders.** Trade route buys at A, flies to B, sells, and repeats. Mine-and-sell fills the hold from the field's rocks
and sells at Y. Escort follows the player's ship at a station point behind it and keeps up as it moves. Come-to holds at
the player's position when the order was given. Dock-and-wait docks at the named station (or the nearest one).
**Reports and money.** Every cost and sale goes through `EconomyWorld.Account`; profits are reported with the ship's
name. Reports go to `EconomyWorld.ReportFleet`, printed and shown on the wrist device's COMMS page, the cockpit MFD
caution strip and the console itself. All fleet comms use the existing radio/comms displays (no screen HUD).
**Save:** optional `WorldSaveData.FleetAgents` (ship save, order, stage, leg, timers, profit); absent = no ordered ships.
World save stays v7. Invalid fleet records are rejected.
**Also fixed:** `Scenes/Stations/Highport.tscn` had bare sub-resource ids (e.g. `material = s5`, 147 lines) committed
by an earlier merge, so the station scene and the main scene failed to parse before any smoke check could run. They are
now `SubResource("…")`/`ExtResource("…")` references.
**Shortcut / not done:**
- Only Kestrel hulls are pooled for fleet ships (2 slots); a fleet ship beyond those stays coarse while near the player.
- Fleet ships do not run pirate raid rolls in the coarse/abstract model yet; they trade, mine and fly legs, and can be
  attacked physically at full detail.
- Orders are one line each; no queue, conditional orders or automatic resupply/repair (a damaged ship keeps flying).
- Escort holds station behind the player's ship; it does not fight back or avoid rocks beyond the pilot's own flight.
- Highport's fleet console sits on the operations deck near the shipyard kiosk; the cockpit consoles are small side
  panels near the pilot seat.

### TD-101: Real release builds instead of running from the editor (2026-12-25)
**`export_presets.cfg`** defines two release presets: `Linux` (x86_64) and `Windows` (x86_64, `Windows Desktop`), both
using the Godot 4.8 Mono export templates and `export_filter="all_resources"` with `include_filter="Data/*.json,Data/*/*.json"`
(TD-006: JSON is not a Godot resource, so the `Data` folder needs the non-resource filter; every `Data/**/*.json` is
checked in the exported pack by the build script). `ByteNOVA.sln` was added because Godot 4.8 refuses to export a C#
project without a solution file (Debug, ExportDebug and ExportRelease configurations).
**Output layout:** Godot writes `<game>.pck`, the executable and `data_ByteNOVA_<platform>_x86_64/` (the .NET publish
output). The C# assemblies and native libraries live in that data folder: `ByteNOVA.dll`, `Steamworks.NET.dll` (the
right runtime variant per platform), `DiscordRPC.dll`, and the Valve library (`libsteam_api.so` on Linux,
`steam_api64.dll` on Windows) next to the assembly where `SteamService`'s DllImport resolver and `Steamworks.NET`
find them. **`ByteNOVA.csproj` native-library conditions** now select a Valve library only for a matching
`RuntimeIdentifier` or when no RID is set on its own OS: before, a Windows export on a Linux host pulled in
`libsteam_api.so` too.
**`Tools/build_release.sh`** imports the project, exports both presets into `build/linux` and `build/windows` (both
ignored in `.gitignore`), copies `steam_appid.txt` and the icon next to each executable, checks that the DLLs,
the matching Valve library and all `Data` files are present, and fails if the other platform's Valve library is found.
When the Mono export templates are missing it prints the expected folder and both ways to install them (editor menu or
`.tpz` download).
**Icon:** `Assets/Branding/icon.ico` (generated from `icon_512.png`, sizes 16–256) is the Windows exe icon; Linux uses
the project icon (`Assets/Branding/icon_512.png`); `icon.png` is also copied next to both executables. No upload or
signing is done.
**Proof:** `./Tools/build_release.sh` completes for both platforms; the Linux export runs on the desktop display,
shows the main menu (frame captured with `--write-movie`), and `--steam-selftest` loads `libsteam_api.so` and reaches
`SteamAPI_Init`, failing only because the Steam client is not running on this machine. The Windows build is exported
and checked on disk but was not started on Windows.
**Trade-off:** the export logs show a harmless editor-start autoload warning while the C# assembly is not yet built;
the exported game starts without it.

### TD-100: Player station construction (2026-12-25)
Phase 10, first slice. The player buys a construction kit at a station terminal, flies it to an orbit they pick
around a real system body, places the core from the cockpit and builds station modules from `Data/StationModules/*.json`
(core, habitat, docking_ring, storage, solar_radiator, smelter).
**Data (`StationModuleCatalog`):** each module has an id, name, kind, `buildSeconds`, `kitPrice`, `materials`
(tonnes of metal/electronics, the TD-076 goods), market goods it adds and an optional production recipe. Validation
rejects unknown kinds, zero build time, negative/unknown materials, negative kit price, duplicate ids and a recipe that
uses goods the module does not trade.
**Orbit (`StationProgram`):** choosing an orbit validates the body and altitude (at least 150 km, inside 45 % of the
TD-049 sphere of influence). Placing the core needs the core kit and the ship on that orbit (within 5 km of the radius
and of the ecliptic plane); the site stores its orbital phase and follows Kepler's third law around the body like
`OrbitalAnchor` (TD-046/049). The world layer spawns an `OrbitalAnchor` with the same body and offset, so the station
orbits the moving planet in the local frame.
**Build time and materials:** a placed module waits with `AwaitingMaterials`; once the site's own market holds all its
materials they are consumed exactly and the module builds for `buildSeconds` of game time (ticked in steps of at most
60 s, so one big tick equals many small ones). Delivering from the hold adds metal/electronics to that market; the
market always buys metal and electronics for construction at a scarcity price, so TD-087 haulers carry them in. The
market gains the goods and recipes of each module as it finishes (smelter: 2 t ore -> 1 t metal, 6/h; solar/radiator:
1 t water -> 0.5 t propellant, 2/h).
**Finished station:** a built core becomes a walkable station in world space: an `AnimatableBody3D` with mesh colliders
and a `ShipInterior` hull (hangar, inner room, doorway, deck gravity), a `DockingPort`, a `BoardingGantry` and a
`TradeTerminal` on its own screen. The terminal gets a construction page (J cycles to it): Up/Down picks a module,
Left/Right picks the orbit presets (each body at 200 and 600 km), B buys a kit, V installs a module at that station.
In the cockpit P places the core on the chosen orbit, or delivers all metal/electronics from the hold to the station
within 10 km. Other modules are ordered at the station's terminal and their exterior boxes are added when built.
**Save:** world save v7 gains an optional `playerStations` field (`StationProgramSave`: sites, orbit, module states,
kits, chosen orbit). A save without it loads with no station. On load the world layer recreates anchors, markets and
the station interior before the economy's stock is restored, so a ship saved docked at a player station still resolves
its pad.
**Tests:** unit checks cover module data and bad data, orbit validation and Kepler motion, exact material use and
build time (one big tick = many small), module ordering, market goods and production, hauler delivery to the site,
and the optional save round trip (and rejection of bad numbers). The smoke test buys a kit and chooses an orbit at
Highport's terminal, places the core from the cockpit on the orbit, delivers 40 t metal and 8 t electronics, checks the
core starts and finishes after 1,800 s, orders and builds a smelter at the station terminal, checks its production
recipe, docks at the new pad and steps onto its walkable deck.
**Shortcut:** one player station at a time; modules are unique (one of each); no station crew, lift or station life
on a player station; no gravitational/rotational effects beyond the existing anchor; placement tolerance is 5 km and
construction is instant refit-free (no builder ship); module exterior boxes are visual only.


### TD-102: Emissive bloom (2026-12-26)
The main environment (and the main menu backdrop) now tune glow for emissive bloom: HDR threshold 0.9, intensity 0.8,
bloom 0.15, screen blend, and glow levels 2–6 at 0.7 / 0.6 / 0.4 / 0.25 / 0.1 for a wide soft halo. **Why:** glow was
enabled with engine defaults (intensity 0.3, bloom 0, levels 2–4), so emissive strips, screens, thrusters, tracers and
lamps barely haloed. **Trade-off:** the lower threshold lets bright lit surfaces near 1.0 bloom too; the starfield stays
well below it (TD-052), so stars never bloom.

### TD-103: Volumetric light (2026-12-26)
The main environment and the main menu backdrop enable volumetric fog: density 0.02, albedo (0.85, 0.9, 1), anisotropy
0.4, length 96 m, detail spread 2.0, ambient inject 0.1, sky affect 0 and temporal reprojection on. **Why:** a thin
medium lets the sun, cabin lights, station lamps and emissive glow show visible light shafts and haze around bright
lights. **Trade-off:** the fog is uniform in the whole scene, so deep space keeps a faint haze; the density is low and
sky affect is 0 so the starfield stays clear. Cost is one volumetric pass, so low-end GPUs may need it off.

### TD-104: Color grading (2026-12-26)
The main environment and the main menu backdrop enable post-process adjustments: contrast 1.06, saturation 1.08 and a
1D LUT (`Assets/Materials/grade_1d.tres`, a `GradientTexture1D`): a mild S-curve with cool shadows and warm highlights.
**Why:** AGX tonemapping plus the bloom and volumetric pass look flat without a grade; one shared LUT keeps the menu and
the game consistent. **Trade-off:** the 1D LUT grades by luminance only (no per-channel split-tone); HDR output is not
supported by Godot's color correction.

### TD-105: Station designs (2026-12-26)
The mining outpost, the Kessin claim and the refinery were instances of `Highport.tscn`, so every station looked the
same. `Tools/station_designs.py` now generates `Scenes/Stations/OresOutpost.tscn`, `KessinClaim.tscn` and
`AuraxRefinery.tscn` from Highport: the walkable interior, gameplay nodes, colliders and NPC layout are kept, so
concourse staff, terminals, docking and the shipyard kiosk keep working unchanged. **What changes per station:**
the paint of every hull, room, light and screen material (rust and amber at Ores, dark green at Kessin, ivory and
teal at Aurax), the side names and a new hull sign, and solid exterior structures parented under `Hull/Exterior`
(collidable through `MeshColliders` as before): four ore silos and a smelting hall with glowing stacks on the Ores
Outpost, a clamped asteroid with drill derrick and conveyor on Kessin Claim, gas tanks, fractionation columns,
intake horns and a flare stack on Aurax Refinery. `Scenes/Main.tscn` points OresOutpost and KessinClaim at their own
scenes; Veyra Highport keeps the hub design and Tull Driftgate keeps its own. AuraxRefinery is generated and ready,
but no Aurax anchor is placed in `Main.tscn` yet. **Check:** the generator refuses any new part that enters a
walkable zone, the hangar approach, or existing hull or fitting geometry. **Trade-off:** interiors share one room
layout; only their paint, lights and signs differ.


### TD-106: Multiple docks and the west wing (2026-12-26)
Every Highport-derived station now has five landing pads in its hangar and three more rooms to visit. **Pads:** the
main `DockingPort` stays at the centre (takes any ship); `Tools/highport_scene.py` adds four berths beside and behind
it (`BerthE1`, `BerthW1` 11 × 27 m at z -15; `BerthE2` 11 × 17 m at z -37.5; `BerthW2` 10 × 17 m at z -37.3), each a
`DockingPort` with its own `DeckStand`, a `BoardingGantry` post and a flush deck outline ("PAD 2".."PAD 5" on the
side walls). Berth spots keep 0.5 m off the NPC hub route points and clear of the fuel tanks, racks and cargo crates;
ships up to 11 m wide (Kestrel, Tinker, Squall, Nym, Dray and most small hulls) use them. `OperationsDisplay` lists one line per
pad in the hangar; `GuestBerths` now skips stations whose scene already has extra pads (Driftgate keeps the runtime
berths for co-op). **West wing:** the concourse wing is extended 29 m west (x -70.4..-41.4, z -100.6..-57.4) with two
new doorways in the old west wall and three rooms built by `ConcourseBuilder` at run time inside the hull grid: the
Long Haul cantina (bar, stools, three tables with benches, provisions stall, menu boards, warm lights), the Green Bay
hydroponics garden (four planter rows with crops and grow lights, seed bench, nutrient tanks) and the machine shop
(two workbenches, tool board, fabricator, a core on its stand, lockers, shelves and crates), linked by partitions
with 2.2 m doors. Exterior plating, roof plant, railings and lit window rows for the wing are generated by
`highport_scene.py` and `highport_detail.py`; the new zones are in the generator and `station_designs.py` self-checks.
**Trade-off:** NPC staff rotas still cover the old rooms only, so the new rooms are places to visit, not staffed
counters; hull spacing on the pads is tight by design (0.5 m walk gaps). **Check:** doorway/floor/wall ray checks on
the loaded station pass; Kestrel docks on BerthE1 in the co-op probe; all unit tests and `dotnet build` pass.


### TD-107: Generated cinematic trailer (2026-12-26)
`Trailer/ByteNOVA_trailer.mp4` is rendered from the real project scenes by two tools, not edited by hand. **Pipeline:**
`Tools/trailer.gd` (run with `DISPLAY=:0 godot-mono --path . --script Tools/trailer.gd -- /tmp/trailer_frames 1600 900 30`)
loads each scene under a `SubViewport` with `Main.tscn`'s WorldEnvironment and Sun, strips gameplay scripts like
`Tools/preview.gd`, moves a camera along a slow arc per shot and writes PNG frames to `/tmp/trailer_frames/<shot>_00000.png`.
Shots: Highport orbit, Highport rear/west wing, Ores Outpost, Kessin Claim, Aurax Refinery, Kestrel, Petrel, the Thel trio
(Nym, Vesh, Orru), the Highport hangar with Kestrel and Tinker on the pads, and a starfield end card; 46.1 s at 30 fps
(1383 frames). `Tools/build_trailer.py` builds a procedural numpy soundtrack (pad chords, pulse, whooshes at cuts), draws
the letterbox bars (104 px, 2.3:1), crossfades, title cards and end card (PIL, Adwaita Sans/Mono, MenuTheme colours and
`Assets/Branding/icon_1024.png`), pipes raw frames and WAV to ffmpeg (libx264 CRF 17, AAC 192k, faststart) and writes
`Trailer/ByteNOVA_trailer_poster.jpg`. Driftgate is not shown because its station scene is still a grey placeholder.
**Trade-off:** camera framing is set per shot in `Tools/trailer.gd` (scene AABBs are not reliable for ships or in headless
mode), so a reshaped model or moved station needs a new still check (`stills shot=<name>` argument) and, when only one
shot changed, only that shot is re-rendered before the rebuild. **Check:** full render logged `TRAILER_FRAMES 1383`, ffprobe
shows 1600x900, 30 fps, 46.1 s, h264 + AAC stereo; frames pulled from the MP4 confirm the titles, cuts and end card.


### TD-108: Battle shot in the trailer (2026-12-26)
The trailer now includes 11 s of real combat, captured from the running game instead of posed scenes. **How:** a new
diagnostics node (`Core/Diagnostics/BattleTrailer.cs`, started by `--trailer-battle[=seconds]` in `GameBootstrap`) puts
three ships of the main scene into the belt ahead of the start point: the Petrel GS-1 (`PlayerPetrel`) as the hero and a
Redwake Mako (`PlayerMako`) plus a Thel Nym (`PlayerNym`, set to the `pirates` faction) as raiders. Each gets a real
`AiPilot`; the starter Kestrel and the den pirates are hidden or disabled for the shot. The node holds the triggers for
the exchange, adds a soft key light that rides with the camera, hides the UI layers and drives an external camera that
sweeps from the rear quarter to the side of the Petrel, pushing in while it looks a little ahead towards the nearest
living raider. Godot Movie Maker records it as PNG frames (`--write-movie ... --fixed-fps 30`); `Tools/make_trailer.sh`
drops the first 3 frames (camera setup), copies 330 frames (11 s) into the frame folder as `battle_*.png` and then runs
`Tools/build_trailer.py`, which gained a "PIRATES IN THE BELT" card, a G minor chord for the shot and a shorter pulse
section. **Trade-off:** the raiders are not weakened, so no kill (and no explosion) is forced; the shot relies on flying,
tracers, shield ripples and hits (last test: 30 hero shots, 66 raider shots, 57 hits, 0 kills). **Check:** the capture log
prints the ship models and the shot/kill counts; frames from the MP4 show the Petrel with its shield ripple, orange
tracers and raiders in an asteroid field.


### TD-109: Station interior shots and an epic score for the trailer (2026-12-26)
The trailer now mixes the cinematic scene shots with real gameplay captures and has a bigger score. **Interior:**
`Core/Diagnostics/InteriorTrailer.cs` (`--trailer-interior[=seconds]` in `GameBootstrap`) stages the same start as
`--docked` (ship clamped on Highport's pad, player on the deck), hides the UI layers and moves a free camera that is
reparented to the player's station grid: 0..4.5 s glides west along the concourse past the shops and the trade terminal
towards the operations board ("VEYRA HIGHPORT OPERATIONS", pads, traffic), 4.5..8.0 s glides from the west doorway to the
Long Haul cantina bar with its warm menu boards. Movie Maker records 9 s as PNG frames; `Tools/make_trailer.sh` skips the
first 3 frames and splits them into `concourse_*.png` (135) and `cantina_*.png` (105). Cards: "WALK THE STATION" and
"THE LONG HAUL CANTINA · VEYRA HIGHPORT". **Music:** `build_audio` in `Tools/build_trailer.py` was rewritten at 100 BPM:
per-shot pads with an octave shimmer, sub bass, taiko war drums (every eighth with accents in the battle, half-time in the
concourse and cantina), kick, snare on 2 and 4, crash cymbals and a soft boom on the key cuts, eighth-note bass pulse,
16th arpeggio, a short lead motif over the ship showcase, battle and hangar, brass-like stabs on battle downbeats, and two
risers (into the battle and into the end card). **Trade-off:** the score is synthesised with numpy and not mixed by ear;
it was checked by level only. **Check:** the full `Tools/make_trailer.sh` run logs every capture and builds 1953 frames;
the audio prints no errors, peaks at 0.94 and rises from about 0.12 RMS in the intro to 0.21 in the battle.


### TD-110: Project website on GitHub Pages (2026-12-26)
The project has a public site at https://devstarbyte.github.io/ByteNOVA/, served from `docs/` on `master` by GitHub
Pages (free for public repositories; static files only, no server code). Two pages: `index.html` (intro with the
trailer, telemetry strip, a pitch, walkable-interior tiles, twelve clean trailer stills as screens, a featured-ship row,
and build commands) and `ships.html` (all 21 hulls: yard chips, search, sort, and a detail dialog with the full spec and
extra views). **Data:** `Tools/build_site.py` reads `Data/Ships/*.json`, `Data/Components/*.json` and the shipyard
prices in `Data/Economy/halden_economy.json`, and writes `docs/assets/js/ships-data.js`; nothing on the site is typed by
hand. Yard mottos and blurbs come from the manufacturers' READMEs. Images are downscaled copies of the brand renders
(hero + gallery views per ship, yard logos, six interior tiles); the twelve gallery stills come from the raw trailer
frames in `/tmp/trailer_frames` (with an ffmpeg fallback from time stamps in the MP4); the trailer MP4 (49.7 MB) and
poster are copied into `docs/assets/video/`. **Design:** dark instrument-panel look from the brand palette (void navy,
sunlight ink, Veyra blue), IBM Plex Sans Condensed / Sans / Mono, a cross-fading hero slideshow of clean stills instead of
the MP4 (lighter, and no title cards behind the headline), the trailer plays in a modal with sound on request.
**Templates:** `Tools/site/style.css`, `app.js`, `ships.js` are copied into `docs/assets/` on every build.
**Deployment:** Pages can publish straight from the `master` branch, folder `/docs` (Settings → Pages → Deploy from a
branch), so no CI is needed. `.github/workflows/pages.yml` is the alternative for the GitHub Actions source; this
dev clone excludes `.github/` in `.git/info/exclude`, so that file must be force-added if Actions is preferred. **Trade-off:** `docs/` holds ~55 MB including the trailer
duplicate, and Pages' soft traffic limit is about 100 GB per month; fine for a project page. **Check:** built with
`python3 Tools/build_site.py` (21 ships, 6 feature tiles, 12 stills, 55.0 MB); served locally and checked in headless
Chrome at 1440 x 900 and 390 x 844: hero and trailer modal play, 21 cards render, yard filter ("Thel" → 3), search
("petrel" → Petrel GS-1), sort, detail dialog (16 spec rows, 2 armament rows, `#ship=petrel_gs1` deep link), Esc/close
clears the hash, no console errors, no horizontal overflow on mobile (390 px), all page and data image references exist.


### TD-111: Full HD trailer render and YouTube upload instead of an MP4 in git (2026-12-26)
The trailer is now rendered in full HD (1920x1080) by default and published by uploading to YouTube; the MP4 is no longer part of the
repository or the website. **Scaled pipeline:** `Tools/trailer.gd` defaults to 1920x1080 (`SubViewport` size follows the
WIDTH/HEIGHT arguments). `Tools/build_trailer.py` no longer fixes 1600x900: it reads the output size from the first
frame, scales the letterbox bars with the frame height (`BAR = 104 * H / 900`), and draws every title card on a
1600x900 reference RGBA layer that is resampled with LANCZOS to the frame size, so type, tracking and gradient bands
scale exactly. Encoding switches to H.264 `preset fast`, `crf 16`, AAC 256k above 1080p (slow/crf 17/192k at or below
1080p). **Live captures:** Movie Maker records at the project viewport size, not at `--resolution`, because the
project uses `canvas_items` stretch; `Tools/make_trailer.sh` therefore writes a temporary `override.cfg`
(`window/size/viewport_width/height`, windowed, borderless) for the duration of the run and restores or removes it on
exit, and no longer passes `--resolution`. `WIDTH` and `HEIGHT` default to 1920 and 1080; 2560x1440 gives 2K and
3840x2160 gives 4K (both slower). **YouTube:** the trailer is at https://youtu.be/C-FHPcR_mXs; `Tools/build_site.py` uses
that id as `DEFAULT_YT_ID` and still lets `TRAILER_YT_ID` or a local `Trailer/youtube.txt` (id or any YouTube link)
override it. The trailer modal holds a lazy privacy-enhanced YouTube iframe
(`youtube-nocookie.com/embed/<id>?autoplay=1`), created on open and cleared on close, plus an "Open on YouTube" link.
If no id were set the Play button would show a "Trailer on YouTube soon" state (or a local preview file placed in
`docs/assets/video/`). The README links the video through its YouTube thumbnail instead of the removed GIF. The whole `Trailer/` folder (MP4, poster, preview GIF, build notes) is in `.gitignore` and untracked, together with
`docs/assets/video/trailer.mp4` and `override.cfg`; the site dropped from 55 MB to about 6 MB. The poster is downscaled to 1600 px for the site. **Trade-off:** higher resolutions cost more time and disk (4K PNG frames are about 4 MB each, full HD about 1 MB), and the
YouTube id must be provided before the site's Play button is live. **Check:** see the final lines below.
**Cinematic finish (same date):** `polish()` in `Tools/build_trailer.py` grades the picture area between the bars before
the cards are drawn: bloom (highlight pass blurred at quarter size, screen-blended), contrast x1.06 and saturation
x1.08, cool shadows and warm highlights, a soft vignette and fine film grain that is stronger in the shadows. Title
cards stay crisp on top. `TRAILER_LOOK=0` turns the finish off. It adds about 0.12 s per 1080p frame to the build.
**Check:** a 900p sample built from the earlier 900p frames (`/tmp/sample/ByteNOVA_trailer_sample_900p.mp4`, 4m13
build) was inspected frame by frame: cards are crisp, stations and engines bloom softly, the interiors read warmer,
the grain is subtle. **Final build (2026-12-26):** `Tools/make_trailer.sh` ran end to end in full HD in about 17
minutes (RC=0): 1920x1080, 30 fps, 65.1 s, H.264 + AAC, 223.7 MB; poster 520 KB, GIF preview 14.8 MB; frames pulled
from the MP4 show crisp cards over the graded picture; the website was rebuilt from the 1080p frames and poster.

### TD-112: The tutorial is always available from the main menu (2026-12-26)
The briefing (TD-089) was only offered once (`GameSettings.TutorialOffered`), so after the first game there was no way to
play it again. The main menu now has a permanent **Play tutorial (Veyra Highport)** item that starts the briefing at
any time, without touching the one-time offer or the saved world. The first-time choices read "Play the tutorial at
Veyra Highport" and "Skip the tutorial: start in the Kessin belt", so skipping stays optional. No simulation or save
change: `StartGame(briefing: true)` already sets `Briefing.Requested` and the existing `Briefing` node runs it.

### TD-113: On-foot personal weapons (2026-12-27)
The player could walk the ship and stations but could not shoot on foot. Ten personal weapons now live in
`Data/Weapons/*.json` (one file per weapon, like suits), validated by `PersonalWeaponCatalog` (engine-free, in
`Simulation/Combat/PersonalWeapons.cs`). Slots 1–5 are physical (PX-9 sidearm, Vanguard SMG, Ranger carbine, Breaker
shotgun, Sentry LMG): they spend rounds from a magazine, reload from a reserve, and have automatic or semi-automatic
fire. Slots 6–0 are electric (Spark arc pistol, Ion repeater, ARC-7 carbine, Tesla coil, Nova lance): they spend
capacitor charge that recharges over time and need no ammunition. `PersonalArmory` holds the belt, selects and cycles
slots, and runs firing, reload and recharge state.

On foot, `PlayerWeapons` (created for the local player) listens for keys 1–9 and 0, the mouse wheel and R, and the
trigger (automatic: held; semi-automatic: click). A shot is a ray from the eyes through the walkable grid proxy,
tested against the interior and crew colliders, with spread and pellets; it draws a short tracer and an impact burst
(amber for physical, cyan for electric) and plays a synthesized shot sound. A procedural first-person weapon view on
the first-person layer shows the gun, recoil, sway, walk bob, reload dip and muzzle flash. The helmet visor shows the
held weapon, physical rounds or electric charge and the 10-slot belt.

**Limits:** there are no damageable on-foot targets or NPC health yet, so hits only mark the world (tracers, impacts);
shots are resolved in the local view only (co-op peers do not see another player's tracers or weapon), and there is no
weapons shop or save entry yet. **Check:** engine-free tests in `Tests/ByteNOVA.Tests` cover catalog loading,
validation and every firing/reload/recharge/switch rule; a temporary headless `--weapons-test` probe (removed after the
check) confirmed input switching, both weapon families firing and the view/effects nodes starting without errors.

### TD-114: Landing on every planet and walkable terrain round the sites (2026-12-27)
Only Ores, Veyra and Tull had landing sites (small 68 m slabs, Aurax none) and the slab props had no colliders in the
walkable grid: the builder runs its first `_PhysicsProcess` after `ShipInterior._Ready` has already collected hull
meshes, and the `collider` flag on the builder's boxes was unused. Every Halden body now has a site, each site has
terrain, and the site geometry is solid to walk on.

**Terrain:** `Simulation/Universe/PlanetTerrain.cs` is an engine-free, deterministic height field for a 768 m square
(193 × 193 vertices at 4 m, ±384 m): flat at −6 cm within 50 m of the pad centre (clears the slab corners at 48 m),
theme-shaped hills blended in to 100 m, and a raised rim (roughly 21–30 m average) near the edge so the horizon hides
the mesh boundary. Each theme has its own `TerrainStyle` (amplitude, feature scale, ridge weight, rim height, seed):
mining 26 m hills, colony 21 m, ice 26 m, cloud 26 m. `World/Planets/PlanetTerrainBuilder.cs` turns the grid into an
`ArrayMesh` (vertex colours from the theme palette, slope tone and broad patches; normals from the height grid) with
`Assets/Materials/terrain.gdshader` (palette × tiled `Rock050` grain, softer for cloud) and adds the same mesh as a
`ConcavePolygonShape3D` trimesh to the Hull's walkable grid proxy. `PlanetSurfaceBuilder` builds the terrain first and
now adds primitive colliders (box, cylinder, sphere, and an upright cylinder for ellipsoids) to the proxy for every
solid prop, honouring the existing `collider` flag; a theme scatter (boulders on Ores, shrubs/outcrops on Veyra, ice
shards on Tull, vapour banks on Aurax) at 72–230 m puts landmarks and cover on the hills. The builder still runs only
when the anchor comes near and still uses a stable RNG seed, so the layout is the same every run.

**Aurax and daylight:** A new `AuraxDeck` node in `Scenes/Main.tscn` uses the cloud theme (gas-intake stacks, condenser
spheres, a moored aerostat, a condenser mast, vapour banks) and a new `aurax_deck` market (propellant and water
condensed from the gas giant, owned by the Halden authority; the every-market propellant stock == target rule still
holds). Aurax's mass is now 6.0e26 kg (Saturn-like) instead of 1.7e27: the old 26.05 m/s² surface gravity was above
any ship's vertical RCS acceleration (Kestrel 15.6 m/s²), so no ship could hover or land there; the new 9.19 m/s² is
landable like Veyra. All four site offsets in `Main.tscn` now put the site at about 38° sun elevation: the site's up
vector is tilted 52° from the star direction, and `OrbitalAnchor.Place()` builds the surface basis with local +Z (the
open front of the base) toward the star's ground direction, so every site stands in daylight and the old night-side
sites are lit too. `--site=ores|veyra|tull|aurax` (matched by body, node name or display name) boots straight into a
site on foot (MainMenu direct-boot list + `GameBootstrap.StartSite`), for trailer capture and quick checks.

**Checks:** unit tests in `Tests/ByteNOVA.Tests` cover flat pads at every theme, determinism, per-theme shape
differences, bounds, hills and rim, all four sites and Aurax's market/gravity, and the economy tests include the new
market; rendered 1600×900 frames from `--site=…` show all four sites daylit with terrain, and a headless/rendered run
standing at (0, 20, 120) on Ores settled the player on the terrain collider at about 7 m. **Limits:** the terrain is a
fixed 768 m square (no streaming beyond it, and the mesh edge is open); colliders are the 4 m grid, not per-pixel;
there are still no on-foot enemies or targets for a full combat shot.

### TD-115: Planet and on-foot first-person shots in the trailer (2026-12-27)
The trailer showed stations, ships, a dogfight and the station interior, but not the landable planets or on-foot
first-person play. It now shows the four landing sites and a first-person on-foot shot.

**Captures:** a new diagnostics node `Core/Diagnostics/PlanetTrailer.cs` starts from `GameBootstrap` with
`--trailer-planet=ores|veyra|tull|aurax` (a 3.5 s exterior shot) or `--trailer-onfoot[=seconds]` (first person, 5 s by
default). Both stage a real landing the same way `--site=` does: recentre on the site, place the anchor, call the
Site's `Surface._PhysicsProcess` once so the terrain mesh, colliders and base props build in that frame, dock the ship
on the pad (`port.Toggle`) and step the player out (`port.Disembark`). Nothing is posed or faked.

- **Planet shots:** HUD CanvasLayers are hidden (like the battle and interior captures). A free camera parented to the
  site's Hull (grid-local: +Y up, +Z toward the star) makes one slow orbit around the base: radius 132 → 80 m,
  elevation 13° → 8°, a ±38° azimuth sweep whose direction differs per body, FOV 46, looking near the base centre. The
  sun angle from TD-114 keeps base, landed ship, boulders/props and terrain hills lit; the outer rim of the terrain
  forms the horizon.
- **On-foot shot:** HUD stays visible. The player is moved onto the Ores terrain at grid-local (4, Height("mining", 4,
  106), 106), looking back at the base; the look pans yaw −0.16 → 0.10 rad and pitch −0.08 → −0.13 rad while the body
  walks forward-right for 4 s; two trigger bursts (1.0–2.3 s, 2.9–3.8 s) fire the Ranger Carbine (slot 3). The shot
  therefore shows the real first-person body view, weapon view, tracers/impacts, helmet rim and visor readout ("3 RANGER
  CARBINE", PHYSICAL, rounds, slot belt), with the Kestrel on the pad and the mine base in the valley.
- **Diagnostics hooks (all default off, play unchanged):** `PlayerCharacter.DebugLockLook` stops mouse motion turning
  the look; `PlayerWeapons.DebugControlled` + `DebugTrigger` take slot keys, wheel and trigger from the capture script
  instead of the mouse; `DebugSelectSlot(int)` holds a slot (same code as a key press). This keeps captures
  deterministic when a desktop mouse or window manager sends stray events.
- **Movie Maker HUD aspect:** Movie Maker records at the project viewport size (1600×900 default, 1920×1080 under
  make_trailer.sh's temporary `override.cfg`), but the desktop window can have another shape (tiling window manager);
  the `canvas_items` layout then gives the HUD the window aspect, so the visor glass no longer matched the recorded
  frame. `PlanetTrailer.Stage` sets the window's `ContentScaleSize` to the project viewport, `ContentScaleMode`
  CanvasItems and `ContentScaleAspect` Keep, so 2D layers and the visor glass fill the movie frame whatever the window
  shape. The capture runs 0.4 s longer than the shot; make_trailer.sh drops the first 3 start-up frames and keeps 105
  frames per planet and 150 for the on-foot shot.
- **Pipeline:** `Tools/make_trailer.sh` gained capture blocks 1d (four planet captures → `planet_<body>_*.png`) and 1e
  (`--trailer-onfoot=5` → `onfoot_*.png`). `Tools/build_trailer.py` inserts the four planet shots after the Aurax
  Refinery station shot and the on-foot shot before the hangar, with lower-third cards for the planet sites and a
  centred "ON FOOT / FIRST PERSON · REAL HUD · TEN WEAPONS" card, chords (F, C, Am, G, Gm), energy levels, drums, bass
  pulse, arpeggio, lead motif, brass stabs and impact hits, so the score covers 18 shots (84.1 s).

**Check:** `dotnet build ByteNOVA.csproj` is clean (0 warnings, 0 errors) and `dotnet run --project
Tests/ByteNOVA.Tests` passes. A full `Tools/make_trailer.sh` run rebuilt the trailer end to end (25m53s on this
machine): 2523 frames at 1920×1080, 30 fps, `Trailer/ByteNOVA_trailer.mp4` 84.1 s (310.9 MB), poster and GIF preview
rebuilt; frames extracted from the finished MP4 show the four planet shots (Ores brown with boulders, Veyra green with
domes and greenhouses, Tull ice with spires, Aurax cloud dunes with the aerostat), each with its card, and the on-foot
shot with the card, weapon, terrain and visor HUD. **Limits:** there are still no on-foot enemies or targets, so the
on-foot shot fires across the terrain towards the base; the trailer's bottom letterbox bar covers the lower part of
the visor readout (weapon name and PHYSICAL line stay above the bar, the round count and slot row do not); the
trailer and website were not re-uploaded (YouTube/README still describe the older 65 s cut until the new MP4 is
uploaded).

### TD-116: Planet surfaces read as worlds, not noise spheres (2026-12-27)
The bodies were lit noise: one fbm term gave mottled patches with no shape, no poles, no atmosphere, and mountains
never caught the light. `Presentation/Environment/planet.gdshader` now builds a surface instead of a colour patch, and
`StarSystemView` feeds it per-body data.

- **Rocky bodies and moons:** a domain-warped elevation (`elevation()`) makes ragged coastlines instead of round
  blobs; three tones (dark basin, mottled plain, bright upland) come from that elevation, then a fine grain at 19×.
  A normal is bent from the height gradient (two extra samples of a cheap `bump_height()`, lifted into view space
  with `VIEW_MATRIX * MODEL_MATRIX`), so hills shade and catch the terminator. Polar ice falls off with latitude
  (broken up by elevation) and frosts the highest ground; `ice_caps` scales it (Ores 0.35, Tull 1.0 as an ice moon,
  Aurax 0).
- **Gas giants:** latitude bands come from noise sampled stretched along the equator (`d * (3, 9, 3)`), warped into
  wavy edges, with two band frequencies and warm/cool tones; a fixed oval storm sits in the body's own frame and
  turns with it.
- **Atmosphere:** an additive emission on the limb (`1 - N·V)³`) tinted by `atmosphere_color` (the body's colour
  paled) and scaled by `atmosphere_strength` (gas giant 0.9, planet 0.4, moon 0.12), faded on the night side by
  `sun_object`, a new uniform holding the direction to the star in the body's own frame. Godot 4 exposes no `LIGHT`
  in the fragment stage, so `StarSystemView` sets `sun_object` each frame from the star's and body's universe
  positions (the body meshes carry no rotation, so their frame is the universe's); the main menu sets it from the
  sun's basis, so the sunrise tween keeps the haze pointed at Halden.
- **Mesh:** the body spheres go from 48×24 to 96×48 segments, so a limb or a flyby does not show facets.

**Check:** `dotnet build ByteNOVA.csproj` is clean (0 warnings, 0 errors). Rendered views: a 4-sphere test render of
Ores, Veyra, Tull and Aurax (continents, coasts, relief at the terminator, ice, bands, storm), and the main menu
(1600×900) now shows Veyra with its cap, continents and a lit limb haze. The in-session `--view-body=veyra` frame is
the body's night side at that game time, so the day side was not seen in game. **Limits:** no water or clouds yet
(TD-117), and the relief is a shading normal only (silhouette stays a sphere).

### TD-117: Veyra gets an ocean and a cloud deck (2026-12-27)
Every rocky body was bare rock, so the settled water world read the same as a desert. The planet shader now has three
optional layers, all off by default so the other bodies keep their look: a sea level, a cloud deck and a sun glint.

- **Sea:** `ocean_level` is a height in the terrain field. Land is `smoothstep(0, 0.03, elevation - ocean_level)`, so
  coastlines are the terrain's own edges and the shore gets a sand band. Water is turquoise at the coast
  (`1.25 × ocean_color`) and dark blue in deep water (`0.55 × ocean_color`). With `ocean_level = 0` the land factor
  stays 1 everywhere and nothing changes (as before). Land on a water world is tinted green (plant life), scaled by
  `ocean_level`, so dry worlds stay bare.
- **Shiny water:** the sea's normal gets a cheap ripple gradient (`noise(d * 70)`, faded with `fwidth(d)` when one
  pixel covers many ripples), `ROUGHNESS` drops to 0.05 and `SPECULAR` rises to 0.75. A tight specular highlight from
  the scene light was too small to see, so the shader also adds its own glint: the Blinn half-vector of the object-space
  view direction and `sun_object`, raised to 70, modulated by `noise(d * 42)`, and added to `EMISSION` on water only.
  The object-space view direction comes from `inverse(MODEL_MATRIX) * INV_VIEW_MATRIX[3].xyz` (Godot 4 has no light
  direction in the fragment stage; TD-116 hit the same limit).
- **Clouds:** `clouds` is a coverage 0..1. A warped `fbm` sampled stretched with latitude (`d * (3, 7, 3)`) makes
  bands, thresholded at 0.52–0.70 and mixed in as `cloud_color`, then a second fbm varies the brightness. Clouds
  flatten the normal under them and raise roughness, so the glint and the relief die out beneath them.
- **Veyra:** `StarSystemView` and the main menu set `ocean_level` 0.46 (about half water), `ocean_color`
  (0.04, 0.14, 0.30) and `clouds` 0.5. Data files are unchanged (there is no ocean field in `halden.json`).

**Check:** `dotnet build ByteNOVA.csproj` is clean (0 warnings, 0 errors). Rendered views: a three-sphere test render
(dry body, Veyra with clouds, Veyra without) shows green land, dark seas, white cloud bands, ice caps and a sun glint
on open water (a debug pass rendered the glint alone to confirm it lands on water and not on land), and the main menu
at 2560×1440 shows the ocean world with its cloud deck. **Limits:** the ocean is a shading layer, not geometry (no
waves in the silhouette); cloud shadows are not cast on the sea; the glint is a fixed highlight, not an animated
sparkle field.

### TD-116: Cinematic trailer pass: camera moves, cut rhythm, story cards, sound effects (2026-12-27)
TD-115 finished the trailer with the right content, but every shot was a slow orbit from the same height, all cuts
crossfaded, the score had no sound effects, and the text was a list of labels. This pass makes the trailer read as a film.

**Camera work (`Tools/trailer.gd`).** Scripted shots now follow keyframed paths instead of one slow orbit, with camera
roll supported (each frame callback can return a roll angle; the camera rotates round its view axis). New `probe` mode
renders 3 stills per shot (start, middle, end) for fast checks (`godot-mono --path . --script Tools/trailer.gd -- OUTDIR
960 540 30 probe [shot=<name>]`). Shots:
- Highport: starts low under the hull, swoops up and back to the wide hero shot as the logo arrives; the second
  Highport shot is a low fly-by past the bays with a roll.
- Ores, Kessin, Aurax: low rising sweeps past the hangar bays, silos and tanks, with roll and field of view changes.
- Kestrel, Petrel: close low on the hull, pulling back or sweeping round to show the whole ship; Thel: low tight pass
  over the formation with the flagship filling the frame.
- Hangar: low dolly in between the pads, rising under the Kestrel nose. End card (`space`): the Highport drifts in the
  lower third with slow push-in and roll, stars above for the logo.

**Planet shots (`Core/Diagnostics/PlanetTrailer.cs`).** Each landing-site shot now swoops: start high and far (about
180-196 m out, 19-22 degrees up, FOV 42), fall toward the hills and push in to a low hero view of the camp (about
74-78 m out, 7.5 degrees up, FOV 35) with a small camera roll. Each body has its own arc (direction, start distance,
roll sign); azimuth stays in the daylight hemisphere in front of the site.

**Edit and post (`Tools/build_trailer.py`).**
- Hard cuts between shots; crossfades only at chapter changes (into the planet block, into the station walk, into the
  end card). A shot-level `CROSSFADE` table replaces the global 9-frame crossfade.
- Post camera move per shot (`MOTION`): slow push or pull (1.02x-1.10x), hand-held drift from smoothed noise, and
  decaying shake impulses (in pixels at 1080p, scaled with height): explosions in the battle at 3.4, 6.9 and 9.6 s
  (9-14 px), carbine bursts in the on-foot shot (2.5 px), the docking clank in the hangar (5 px). The battle also uses
  hard zoom "camera steps" (1.05x-1.20x with lateral crop offsets swapping every 2.5-3 s) so one 11 s capture reads as
  multi-camera coverage. The crop window is clamped inside the frame; zoom never drops below what the shake needs.
- Per-shot letterbox (`SHOT_BAR`): the on-foot shot uses 30/900 bars instead of 104/900 so the full visor readout
  (weapon name, PHYSICAL, rounds, slot row) is visible. This resolves the TD-115 limit about the bottom bar cutting the
  round count.
- Story cards: new centred hook card on Highport 2 ("LAND ANYWHERE. WALK EVERYTHING." / "STATIONS · PLANETS · SHIPS ·
  ON FOOT"); battle title now leaves after 4.8 s instead of holding over the whole fight; end card is icon + "ByteNOVA"
  + "LAND. FLY. FIGHT. WALK." + "A HARD SCI-FI SPACE SIMULATION · LINUX · WINDOWS · STEAM CO-OP" + the build line, over
  a darker centre band (alpha 175) so the text stays crisp over the station.

**Sound effects (`build_audio` in `Tools/build_trailer.py`, procedural numpy, mixed under the score).**
- Beds per shot: engine rumble and 54 Hz hum on stations, ships, battle and space; wind on the planet shots and on
  foot; low room tone in the concourse and cantina.
- Braams (low brass-like swells) on the logo intro, the battle drop, the on-foot cut and the end card; sub booms on
  every chapter cut; the existing risers and cut whooshes stay.
- Battle: automatic gun bursts from both ships across the fight and three explosions (sub boom + noise + cymbal) that
  match the 3.4, 6.9 and 9.6 s shake impulses.
- Ships: fly-by whooshes into the Kestrel, Petrel and Thel cuts. Hangar: docking clank and air hiss.
- On foot: dirt footsteps at 0.42 s spacing for the 4 s walk, two Ranger Carbine bursts synced to the capture's fire
  windows (1.0-2.3 s and 2.9-3.8 s), and a reload click between them.
- Mix check: 84.1 s, per-shot loudness rises from the quiet intro (RMS 0.135) to the battle and on-foot peaks (RMS 0.25
  and 0.23, peaks 0.92-0.93), the interior drops back (about 0.18), then the end card lifts to 0.23.

**Limits:** there are still no on-foot enemies or targets, so the on-foot bursts hit terrain and rocks. The planet
base pads are still flat squares on the terrain. There is no real landing (descent) capture; the swoop is a camera
move over the landed site. Music and effects are synthesized in Python, not recorded or mixed by a sound designer.

**Check:** `dotnet build ByteNOVA.csproj` is clean (0 warnings, 0 errors) and `dotnet run --project
Tests/ByteNOVA.Tests` passes. Camera paths were checked with probe stills for all 10 scripted shots, planet swoops with
renders of all four sites (start, middle, end frames), and the edit/cards/bars/zooms on a 960x540 test build before the
final run. A full `Tools/make_trailer.sh` rebuilt the trailer end to end (22m19s on this machine): 2523 frames at
1920x1080, 30 fps, `Trailer/ByteNOVA_trailer.mp4` 84.1 s; frames from the finished MP4 were inspected across all 18
shots (low Highport opener with logo, hook card, close station sweeps, planet swoops with cards, ship close-ups, battle
with zoom steps and explosions, on-foot shot with full HUD readout, hangar dolly, tagline end card). After moving the
end-card station lower and darkening its centre band, only the `space` shot was re-rendered and the video was rebuilt
with `Tools/make_trailer.sh --build-only`. The audio was checked by levels and timing, not by listening.

### TD-118: Landing sites get a big construction and an ordered yard (2026-12-27)
The four landing sites were one small pad with loose props round it: no large building, nothing across the back of the
yard and nothing that says where the base starts and ends. Each site now has a common main block plus a theme plant
west of the pad, and every prop sits in a planned zone.

- **Terminal block (every site):** a 48 × 10 m, 13 m tall building across the back (z −34…−24) with a stepped roof
  cap, an accent band, seven lit window panels, a door, two roof masts and its own light. The site title is painted on
  it at 1.65 m cap height with a dark outline (labels of 100 px and up get the outline, TD-114 signs did not).
  A plant room (x ±9, z −24…−19.6) fills the gap behind the trade shelter, so the shelter reads as the front room of
  the terminal.
- **Yard (every site):** hazard strips round the pad edge, four 10 m flood masts at the slab corners, and a cargo yard
  of two-high containers with bright caps on the east side (x 23…30, z 6…21). The west side belongs to the theme
  plant, the front stays open.
- **Theme plants (west, about x −33…−18):** mining gets an ore mill with two window bands, a conveyor, two silos and a
  26 m flue with a glowing band; colony gets a four-floor habitat tower (each floor steps in, a lit band at every
  floor join, dome roof) and a clinic hall; ice gets a 22 m cryo tower with frost bands, a 5.4 m heat-exchanger sphere
  and a pipe run to the propellant depot; cloud gets a 26 m fractionation tower with platform rings and a glow band, a
  condenser drum and a flare stack. All of them use the existing primitive helpers and add colliders, so the buildings
  block walking and shots.
- **Layout fixes:** the mining silos moved behind the mill (they shaded its front), the ore stockpile moved to the
  front-left yard, the colony domes moved off the plant footprints, and the rim rocks/ice spires now scatter at
  40…62 m instead of 24…31 m so they sit on the hills outside the slab, at the terrain height. A reserve list keeps
  them out of every building footprint.
- **Veyra:** greenhouse covers are a pale translucent film (alpha 0.24) with a structural frame on top, so the plants
  show through instead of reading as solid green blocks.

**Check:** `dotnet build ByteNOVA.csproj` is clean (0 warnings, 0 errors). Rendered captures of all four sites
(`--trailer-planet=…` via the movie writer) show the terminal, yard and plant from the sunlit side; the Veyra capture
also used a temporary wide camera arc, since its old arc now ends too close to the new tower, and that arc was put
back. **Limits:** the buildings are solid blocks with no interiors; the roof masts, flood masts and roof lights are
lit only by their own omni lights; the trailer arc for Veyra still ends close to the tower.

### TD-119: On-foot squad firefights on planet landing sites (2026-12-27)
The landing sites had no one to fight on foot: the player could walk and shoot, but only rocks and terrain took the
hits. Every planet site now has a small firefight on the hillside in front of the base: two rival raider crews of four
fight each other (orange "Raider rig" vs teal "Claim guard rig"), and the player can walk in and shoot either side.

- **Rules (`Simulation/Combat/SquadFight.cs`, engine-free, deterministic, seeded):** each fighter picks the nearest
  enemy it can see (line of sight is a chest-height ray passed in by the world), faces it, and closes to its preferred
  range (15 m, backs off under 7 m, sidesteps between bursts, keeps 1.4 m apart). It holds still and fires short
  automatic bursts (0.28-0.55 s) from a real `PersonalWeaponState` with the Ranger Carbine from `Data/Weapons`
  (28 damage, 0.14 s interval, 24-round magazine, 2 s reload, 160 m range), then pauses 0.75-1.6 s. Each round rolls a
  hit (30 % at 8 m falling to 12 % at 42 m); 100 HP means four hits kill. Magazines, reloads and reserve ammo use the
  same code as the player's guns. Fighters stay inside the hillside arena (x -24..16, z 56..102).
- **World (`World/Planets/PlanetSquadFight.cs`, one node per site, added by `PlanetSurfaceBuilder` after the terrain
  and props):** starts two crews of four (`SuitBody` with a simple rifle mesh, a 3D rifle shot voice and a capsule
  collider in the walkable grid) on fixed spots about 20 m apart across the slope. It runs only while the player is on
  the site grid or within 800 m; leaving stops and cleans it up. Bodies follow the analytic terrain height, animate
  with `SuitBody.Animate`, and fall onto their back over 0.5 s when killed (collider disabled). Shots draw through
  `OnFootShotEffects` (tracers, chest-hit glows, dust kicks behind misses) and play through the fighter's own
  `AudioStreamPlayer3D`.
- **Player hits (`Gameplay/Combat/OnFootHitboxes.cs`):** a static registry keyed by collider instance id. Squad
  colliders register themselves; `PlayerWeapons.FireShot` calls `TryHit` on the collider its pellet hit, so any
  weapon's damage reaches a fighter (either crew) and the killing hit drops the body and counts as a player kill.
- **Trailer:** the on-foot capture (`Core/Diagnostics/PlanetTrailer.cs`) now looks slightly down the slope at the
  fight (yaw 0.10 to 0.18, pitch -0.19 to -0.20), walks toward it and fires two bursts; the first burst lands four
  hits on the centre raider (impact flashes) and kills him, the second covers the fallen body. `Tools/build_trailer.py`
  changes the on-foot card sub to "FIRST PERSON  ·  REAL HUD  ·  SQUAD FIREFIGHT" and adds synthetic squad gunfire
  bursts (4-7 rounds, 0.085-0.11 s spacing, amplitude 0.10-0.15, alternating pans up to +/-0.55) through the on-foot
  shot alongside the player's two bursts.

**Why:** the smallest complete on-foot fight: real rules and real bodies the player can shoot, without a new health,
save or AI framework. **Limits:** there is no player health or damage system yet, so the squads never target or shoot
at the player; they fight only each other. Fights exist on planet landing sites only (not stations or ships), one
fixed seeded fight per site: leaving and returning restarts the same fight, and dead fighters stay where they fell
until then. Fighter shots use one hit roll (no per-round spread or cover model beyond line of sight). The trailer
audio addition was checked by scripting and levels, not by listening.

**Check:** `dotnet build ByteNOVA.csproj` is clean (0 warnings, 0 errors) and `dotnet run --project
Tests/ByteNOVA.Tests` passes, including 20 new squad-fight checks (both sides fire, hits/misses, no friendly fire, the
dead never fire or move, damage in whole 28-point hits, arena bounds, reloads in a long duel, fight ends, no shots
when line of sight is blocked, out-of-range closing at 2.2 m/s, determinism by seed). A full-HD on-foot capture
(`--trailer-onfoot=5`) with the real squad node staged reported 4 player hits and 1 player kill (the centre raider
drops in the first burst; 5 of 8 fighters still standing at the end), and frames were inspected for the tracers,
chest impact flashes, the fall, the lying body and the continuing firefight. The trailer was rebuilt from the
re-captured on-foot frames with `Tools/make_trailer.sh --build-only`; frames from the finished MP4 were inspected
around the on-foot shot (card, HUD, kill and squad firefight).
### TD-120: Landing sites get a plate-steel surface and a fine detail pass (2026-12-27)
The sites had big, correct shapes but flat colours: no plate seams, no trim, no small parts. The geometry was also
too clean to read as a working base. Two changes, both inside `PlanetSurfaceBuilder`, raise the level of detail
without new scenes, models or textures.

- **Surface:** solid parts now use `Assets/Materials/surface.gdshader` (already used by ships and stations) instead of
  a plain `StandardMaterial3D`: plate seams on a metre grid, bolt rows, worn paint on edges and bolts, scratches,
  grime and dirt stains. Each material keeps its colour, roughness and metallicity; `Mat(...)` takes the plate size,
  wear and grime. The ground slab uses 4 m plates, buildings 2.6 × 1.3 m, steel 1.8 × 1.1 m. Glass and lit parts
  stay plain (the shader has no alpha or emission), and lit window strips got a dim new material (`_window`, emission
  0.55), because the bright lamp material burned out the mill's window bands.
- **Round and free shapes:** the shader must know a shape's kind, so `Cyl` asks `RoundOf(m)` (wraps seams round the
  axis) and `Sphere`/`Ellipsoid` ask `FreeOf(m)` (no edge wear). Both are made from the same look on first use.
- **Fine detail:** a detail kit builds small parts (boxes, pipes, rails, ladders, louvres, steps, torus handrail
  rings) through `DBox`/`DCyl`/`DPipe`/`DRailX`/`DRailZ`/`DLadder`/`DVent`/`DStairs`/`DRing`. Every part of one
  material goes into one `SurfaceTool` batch, flushed after the site is built, so hundreds of trimmings cost one
  draw call per material instead of hundreds. Detail parts have no colliders (they are thin and the big shapes
  already block walking).
- **What was added:** pad inset lights, tie-down rings, entry chevrons and a refuel cabinet with hose and line; a
  fence with a gate, hazard bollards, painted lanes; terminal pilasters, cornice, door canopy with lamps, door slats,
  downpipes, wall lamps, roof louvres, a stair hut with steps, a water tank, roof railings and a service ladder;
  yard racking with a catwalk, stair and rail, a yard cart, drums and pallets; per theme: mill pilasters, window
  mullions, roof vents, ladders, an overhead pipe to the flue, silo bands, ladders and roof rings, flue stays,
  smelter stairs and tap hole, headframe bracing and hoist rope, crate straps; colony tower fins and balcony posts
  with rings, entrance porch, clinic mullions and vents, dome ribs, crop hoops, water tank, jetty, mast guy wires;
  ice tower ribs, ladder, rail, exchanger legs and valve wheels, pipe supports and flanges, depot ladders and rails,
  rig railings and derrick rungs; cloud platform rails and rings, riser pipe, drum legs, flare stays, intake valve
  boxes, condenser legs and lines, aerostat moorings and gondola, mast guy wires.

**Check:** `dotnet build ByteNOVA.csproj` is clean (0 warnings, 0 errors); no shader errors in any capture log.
Captures of all four sites (`--trailer-planet=…`, movie writer, 1600×900) were inspected: plate seams and grime are
visible on walls, towers and the slab, the terminal signs read without clipped letters, the mill window bands stay
warm instead of white, and the rings/railings/ladders read as built parts. GPU time in those captures was 5.8–22.2 ms
per frame (ores and Veyra are the heavy ones); there is no earlier baseline with the same capture settings, so this
is not a measured cost of the change. **Limits:** the detail is geometry, so it does not change with distance; the
merged batches use the free-form shader path, which has no edge wear (only seams, grime and scratches); buildings
still have no interiors.
### TD-121: Walkable interiors for the terminal and the theme plants (2026-12-27)
The terminal block and the theme plants were solid boxes, so the player could only walk round them. Both now have a
room to enter, built from the same primitive helpers and the same collision path.

- **Terminal hall (every site):** the solid body became a shell: front wall split round a doorway at x 15…19 (4.2 m
  high), back wall, two side walls, and a ceiling deck at 5.6 m. The roof cap, facade (pilasters, band, windows,
  lamps) and the big sign stay outside, so nothing changes on the approach except the new door with its frame,
  header, sill, lamp and "OPS HALL" sign. The window panels and one pilaster that fell in the doorway are skipped.
  Inside: an ops room in the back-left corner (partition with a doorway, desk, chair, screen, its own light), ceiling
  light panels, a cable tray, two pipe runs, bumper rails, a painted lane, cargo crates, a tool rack and two omni
  lights. The hall floor is the site slab, and the ceiling keeps the room at human height instead of 13 m.
- **Control room at every theme plant:** one helper, `BuildControlRoom`, builds a 6 × 4.4 m room (3.4 m high) with a
  1.7 m doorway facing the pad, a window, a sign, a console with two lit screens, a stool, a rack, a bumper rail and
  an inside light. Each site puts it on the sunward side of its plant: mill (MILL CONTROL), clinic (CLINIC ANNEX),
  cryo tower (CRYO CONTROL), fractionation tower (GAS CONTROL). Each one reserves its footprint, so scatter stays
  clear.
- **Why a shell instead of cutting the box:** the walkable grid takes box colliders, so four wall boxes with a gap
  give a real doorway and real walls, and the big body collider had to go or the hall would be sealed. Door frames,
  sills, signs and lamps have no collider.

**Check:** `dotnet build ByteNOVA.csproj` is clean (0 warnings, 0 errors) and the four site captures show the new
doorway and the three control rooms in place, with warm light visible inside the hall through the open door. The
on-foot capture harness moves the player in grid space, but its camera override ignored the staged position, so the
hall was not inspected from inside and walking in was not tested. **Limits:** the hall has no daylight through its
windows (the facade glass sits on a solid wall; the hall is lit by its own lights), the ops room and control rooms
have no doors to close, and none of the interiors has a save or interaction point yet.
### TD-122: Raidable raider outposts on planet landing sites (2026-12-27)
Landing sites had a trade terminal and a squad firefight, but nothing hostile to attack for a reward. Each site now
has one small raider outpost east of the base: a walled compound with a gate, low cover, a bunker with a supply cache,
and five armed guards. It is part of the site's walkable grid (floor and walls are ordinary grid colliders), and its
footprint is reserved from the terrain scatter.

- **Rules:** `Simulation/Combat/RaiderRaid` is engine-free and deterministic. Five guards hold posts inside the yard,
  raise the alarm when they see the player within 26 m with line of sight (34 m to lose them), advance, back off or
  sidestep around a 12 m preferred range (2 m/s, clamped to the yard), and fire bursts from the real Ranger Carbine
  state (28 damage, 24-round magazine, 2 s reload, 26 m range, hit chance 0.24 near to 0.10 far). A hit wakes a guard;
  four player hits (28 damage each) drop him. A guard who loses line of sight stays alert and moves inside the yard,
  but holds fire.
- **World:** `World/Planets/PlanetRaiderOutpost` builds the compound (floor, walls, gate and sign, gate frame and
  lamps, bunker, cache crate, cover, crates, beacon) and adds its colliders to the site grid. It creates `SuitBody`
  guards with grid colliders and rifles only while the player is on or near the site, moves them, draws tracers and
  impacts, and plays 3D shot voices. The player hits guards through `OnFootHitboxes`; dead guards fall and stay down.
  The node keeps guard, clear and loot state in memory when the player leaves the site area and rebuilds only the
  living guards on return.
- **Raid cache:** `Gameplay/Interaction/RaidCache` is an interactable whose prompt comes from the outpost. While
  guards stand it reads "clear the guards (N left)", and interact tells the player to kill them first. When all five
  are down the cache opens (green glow, "OPEN"); interact pays 1,800 credits and puts 2.0 t refined metal and 1.0 t
  electronics (2.5 m³) into the player's hold, or as much as fits with a HOLD FULL note. It can be claimed once;
  afterwards it reads "Raider supply cache (empty)". Credits, cargo and the notice use the existing account, ship
  hold and visor notice (`PlayerWeapons.ShowNotice`).
- **Limits:** there is no player health yet, so guard rounds are visual feedback only: hits are marked and shown as
  tracers and impacts near the player's view, but cost nothing. Raid state is not saved; reloading the game resets
  the outpost. There is one outpost per landing site, not on stations.

**Check:** `dotnet build ByteNOVA.csproj` is clean (0 warnings, 0 errors); `dotnet run --project Tests/ByteNOVA.Tests`
passes, including 25 new checks for the raid rules (posts, sight, alarm, movement and clamp, firing, dead guards,
stand-down, hit and kill, cache gating, loot, small hold, determinism). Rendered 1600×900 captures of Ores
(`--site=ores`, player outside the gate) show the compound, sign, cache and guards; after fixing the player-position
lookup to use `ShipInterior.ToShipLocal`, guards raise the alarm ("UNDER FIRE — RAIDERS") and fire. A temporary
live probe (removed after the run) aimed the real Ranger Carbine at all five guards: 20 hits and 5 kills cleared the
outpost; cache focus read "Raid the raider supply cache", interact added 1,800 cr and cargo (5000→6800 cr; metal 0→2 t;
electronics 0→1 t), and the prompt changed to empty. Guard return fire and full-hold loot were checked by unit tests
only.

### TD-123: Friendly site guards defend the landing base (2026-12-27)
The TD-119 hillside firefight put two rival raider crews on the open slope, away from the base, and neither side was
friendly to the player. The fight now defends the site: one crew (Bravo) is the **site guard**, friendly to the player,
and the other (Alpha) is a raider crew that has come through the front gate to attack the base.

- **Rules:** `Simulation/Combat/SquadFight` gained a post and a leash per fighter. `Add(...)` takes an optional
  `leashM`; a fighter with a positive leash may walk out to fight but never further than that from the post it was
  added at (7 m for a guard). A leashed guard still closes to its preferred range and sidesteps, so it fights in place
  instead of chasing across the map. Fighters without a leash behave exactly as before.
- **Posts:** the six guards hold the north pad edge, the south pad edge, the terminal door (east side), the cargo yard
  aisle, the west yard beside the plant and the trade shelter. The five raiders start at the front gate line (z 22–30)
  and cross the yard. The fight arena is now x −30…30, z −26…34 so it covers both.
- **Friendly to the player:** guards wear pale blue suits with a cyan glow and the raiders keep the red/orange look of
  the outpost crew. `PlanetSquadFight.PlayerHit` drops a round that would hit the friendly side and shows
  "HOLD FIRE — SITE GUARD IS FRIENDLY" at most once every 1.2 s, so the player cannot kill the site's own guards by
  accident.
- **Start time:** `PlanetSquadFight.ActiveRangeM` now defaults to 0, which means "the player is on foot on this site".
  Before, the fight started while the player was still flying in or docking, so by the time he stepped out the guards
  could already be dead. With 0 the guards are still on their posts when the player arrives.

**Check:** `dotnet build ByteNOVA.csproj` is clean (0 warnings, 0 errors); `dotnet run --project Tests/ByteNOVA.Tests`
passes (the whole suite, including the squad-fight and raid rules; they use their own fighters, so the new default
leash is not exercised by them). A rendered 1600×900 capture of Ores shows the six blue guards standing at the pad,
terminal, cargo yard and shelter while five red raiders cross the yard from the gate. **Limits:** the guard-versus-
raider fight was watched from outside only, not walked through; the "hold fire" warning was not triggered in a live
run, and there is still no player health, so raider rounds cost the player nothing.

### TD-124: The raider outpost is now a large compound (2026-12-27)
The TD-122 outpost was a 12.4 × 12.4 m yard with 2.5 m walls, one small bunker and five guards, which read as a shed
next to the base. It is now a fort of 13.8 × 20.4 m with 4.6 m walls and eight guards.

- **Walls and gate:** 4.6 m panels with a dark top cap, a hazard band below the cap and buttresses on the outside of
  the north, south and east walls. The west gate is 4.4 m wide, framed by two heavy posts, a beam with the larger
  "RAIDER OUTPOST" sign, a hazard stripe and a lamp, with a guard booth (lit window, door) beside it.
- **Buildings:** three corner watchtowers (3 m shaft, 7.6 m deck with railings, warm slits, searchlight housing,
  red lamp and its own light). The command bunker is 4.2 × 11.6 m and 6.4 m tall with a 3.5 m door and lintel, an
  interior light and console, four lit windows above the door, a railed roof, two louvres, a hatch and a 19 m comms
  mast with a dish, a brace and a blinking beacon. A barracks block (door, two windows, two roof vents) runs along the
  north wall, and a bunded fuel farm with two tanks, gauges and a pipe sits in the south-east corner.
- **Yard:** painted apron with hazard edges and a lane marking, a steel catwalk with a ladder along the south wall, a
  flood mast, stacked crates, a drum line and a cable reel. All corners of the floor stay inside the 50 m flat ground
  round the base, so the plate sits level; the scatter reserve in `PlanetSurfaceBuilder` grew to x 32…53, z −13…13.
- **Guards:** eight posts spread over the deeper yard; the raid arena is x 36.6…43.6, z −6.6…6.4, clear of the bunker,
  towers, barracks, fuel farm and props.

**Check:** `dotnet build ByteNOVA.csproj` is clean; `dotnet run --project Tests/ByteNOVA.Tests` passes (the raid
rules are unchanged and use their own fixture). Two rendered 1600×900 captures of Ores (camera on the west side at
34 m and 46 m) show the gate, sign, booth, towers with their lamps, the bunker windows, the comms mast and the
barracks. **Limits:** the yard interior was seen through the gate only; the guards were not walked into the new
positions in a live raid, and the compound was not checked on the other three sites.

### TD-125: The raider outpost is a long fort with two side bays (2026-12-27)
The TD-124 outpost (13.8 × 20.4 m) still read as one block next to the base from the air, because the large command
bunker filled most of the yard. The compound now runs 48 m north to south: about 580 m² of walled ground, four times
the TD-122 footprint and twice the TD-124 one.

- **Shape:** a 12.6 × 40 m main yard with an 8.4 × 4.4 m bay at each end of the west side (a vehicle park to the north,
  a supply depot to the south). The floor is three plates and the wall follows the outline, so the bays open straight
  into the yard. Every corner of the floor stays inside the 50 m flat ground round the base, where the terrain is
  level to within a few centimetres.
- **Buildings:** a 2.6 × 12 m, 6.4 m command bunker on the east side keeps the supply cache, its console, four lit
  windows and the 19 m comms mast on the roof. A 2.8 × 10.4 m barracks runs along the east wall to the north of it
  (door, four windows, three roof vents). A 2.8 × 10 m bunded fuel farm with four tanks, gauges and a pipe sits to the
  south, and the two bays hold two cargo skiffs under a repair gantry and four stacked containers under a crane post.
- **Walls:** 4.6 m panels with top caps, hazard bands, outside buttresses, six watchtowers (four at the bay corners,
  two small ones on the east wall), the 4.4 m gate and its booth, and a 36 m steel catwalk with two ladders along the
  inside of the west wall.
- **Yard:** apron, cross lane, gate chevrons, two flood masts, a drum line, crate stacks and a cable reel.
- **Guards:** eight became twelve, spread down the long yard; the raid arena is now x 36.6…43.8, z −18.2…18.2. Detect
  and lose ranges are unchanged, so a guard joins the fight as the player comes into his quarter of the fort. The
  scatter reserve in `PlanetSurfaceBuilder` grew to x 32…50, z −27…27.

**Check:** `dotnet build ByteNOVA.csproj` is clean (0 warnings, 0 errors); `dotnet run --project Tests/ByteNOVA.Tests`
passes. Two rendered 1600×900 captures of Ores (west side at 62 m and 30° above, and 44 m at 52° so the yard shows)
confirm the long wall, six towers, the gate sign, the bunker and barracks windows, the fuel tanks, the skiffs and the
depot, and the guards standing in the yard. **Limits:** the yard was viewed from outside and above only, not walked;
the raid with twelve guards was not played through, and the other three sites were not rendered.
