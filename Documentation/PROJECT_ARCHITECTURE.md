# ByteNOVA — Project Architecture

## Layers

```
Simulation   engine-free C# (System.Numerics, no Godot types). Pure rules: flight; later components, combat, economy, factions, persistence.
   ▲ commands            │ outputs / state
Gameplay     Godot nodes that own an entity's local representation: ships, ship interiors, the player character, interactables, seats.
   ▲                     │ read-only
Presentation helmet HUD and environment visuals. Never writes simulation state.
```

Rules:

- **Simulation never references Godot.** It builds and is tested without the engine (`Tests/ByteNOVA.Tests` compiles `Simulation/**` directly).
- **Authority writes commands, not state.** `ShipController.Command` is the only input to a ship. Whoever occupies the pilot seat (player now; NPC crew or a remote player later) produces `FlightCommand`s.
- **Controls live on physical stations.** `PlayerShipInput` is only active while the player sits in a `PilotSeat`. Future stations (weapons, engineering, comms) follow the same pattern: an `Interactable` in the interior that grants a control context to its occupant.
- **First-person only.** The single gameplay camera (`PlayerEyes`) is placed by `PlayerCharacter`. There is no camera rig and no third-person code.
- **Presentation is read-only.** The HUD observes; it never changes state.
- **Data-driven.** Ship characteristics live in `Data/Ships/*.json`, validated on load.

## Character in a moving ship: the ship grid

Walking inside a ship flying at 250 m/s with Godot's moving-platform physics is unreliable. Instead each ship has a
**grid proxy**: a stationary `StaticBody3D` (layer 2) placed far from play space at `ShipInterior.ProxyOrigin`, holding
convex colliders generated from the ship's own hull meshes. The player's `CharacterBody3D` (layer 3, mask 2) walks in this
proxy, i.e. in ship-local coordinates, and never touches world physics (layer 1).

```
ship-local position = proxy position − ProxyOrigin
camera (world)      = ship.GetGlobalTransformInterpolated() × ship-local eye transform
felt acceleration   = interiorGravity·down − ship thrust acceleration (ship frame)
```

- Interior and exterior cannot drift apart: collisions are generated from the same meshes that render the hull.
- Ship rotation needs no special handling (the proxy is in ship-local space). Rotational effects (centrifugal, Euler forces) are not modelled yet.
- Multiple ships: each needs a unique `ProxyOrigin`. A grid registry will hand these out when there is more than one walkable ship.
- Future: stations use the same mechanism; EVA moves the character out of a grid into world space (with floating origin, Phase 5); crossing an airlock transfers between grids.

## Folders (as implemented)

```
Core/
  Bootstrap/     GameBootstrap (main-scene root), InputBindings (default actions, per-mode help text)
  Diagnostics/   FlightSmokeTest (in-engine check, `-- --smoke-test`), DebugShipDamage (F8/F9, debug builds)
Simulation/
  Flight/        FlightComputer (6-DoF control law: command + limits → force/torque/propellant), FlightLimits, FlightAssistTuning
  Ships/         ShipDefinition + HullDefinition (ship JSON: mounts with positions, hull sections), ComponentDefinitions +
                 ComponentCatalog (component JSON), ComponentState, WeaponState, PowerBus (priority tiers), ThermalModel,
                 ShipState (tick pipeline, firing, hit routing, sensors), ShipSave (versioned JSON, atomic write),
                 ShipEvents (ShipEvent, bounded ShipEventLog)
  Combat/        ProjectileSystem (deterministic swept hits), SensorPicture (contacts + lock), Gunnery (lead point)
Gameplay/
  Ships/         ShipController (RigidBody3D bridge to ShipState), ShipInterior (hull shell + grid proxy), ShipQuickSave (F5/F6)
  Player/        PlayerCharacter (body, eyes, walk/seated modes, interaction focus), PlayerShipInput (pilot controls)
  Interaction/   Interactable (look-at + interact base), PilotSeat
  Combat/        CombatWorld (poses → projectiles/sensors, hit routing into ShipState), DroneBrain (target drone autopilot + respawn)
Presentation/
  Cockpit/       CockpitStatusDisplay (diegetic console panel), CockpitShake (trauma-based view shake on own-ship hits)
  Effects/       ProjectileTracers (tracer lines), ImpactEffects (shield ripple shader, sparks, explosion + debris + flash)
  Audio/         ProceduralSounds (synthesised PCM cues), CockpitAudio (event → cue, lock ticks, brownout hum, mute)
  HUD/           FlightHud (helmet HUD: on-foot prompt; seated flight telemetry and markers)
  Environment/   starfield.gdshader
World/
  Asteroids/     AsteroidField (seeded visual-only belt)
Data/Ships/      kestrel_mk1.json (hull, assist tuning, component mounts by slot)
Data/Ships/      target_drone.json
Data/Components/ halden_orbital_works.json (reactor, engine, RCS, radiators, shield, sensors, cargo, hardpoints, capacitor, AC-20 autocannon)
                 meridian_drone_systems.json (target drone parts)
Scenes/          Main.tscn, Ships/PlayerShip.tscn
Tests/           ByteNOVA.Tests (engine-free assert runner)
Documentation/
```

Folders appear with their first real class; no empty scaffolding.

## Frame and units

- SI units everywhere.
- Ship frame = Godot convention: +X right, +Y up, **−Z forward**. Angular: +X pitch up, +Y yaw left, +Z roll left.

## Scene composition

```
Main (GameBootstrap)
├─ WorldEnvironment, Sun, Planet, AsteroidField
├─ PlayerShip (ShipController, RigidBody3D, layer 1)
│  ├─ Hull (ShipInterior)  ← all hull/interior meshes; generates GridProxy at startup
│  │   └─ SpawnPoint
│  ├─ CabinLight
│  ├─ PilotSeat (Interactable)
│  └─ StatusDisplay (CockpitStatusDisplay, Label3D on the console)
├─ TargetDrone (ShipController + DroneBrain, no interior)
├─ CombatWorld, ProjectileTracers, ImpactEffects, CockpitShake, CockpitAudio, ShipQuickSave
├─ PlayerInput (PlayerShipInput)
├─ Player (PlayerCharacter, CharacterBody3D in the grid proxy)
├─ PlayerEyes (Camera3D, the only gameplay camera)
├─ DebugShipDamage
└─ HUD/FlightHud
```

## Per-tick data flow

Physics (60 Hz):
1. `PlayerShipInput` (if seated) → `ShipController.Command`.
2. `ShipController` → `ShipState.Step` → force/torque applied to the rigid body; mass and inertia updated.
   `ShipState.Step`: limits from component efficiency × last tick's power satisfaction → `FlightComputer` →
   propulsion load → power demand vs reactor supply (`PowerBus`) → shield regen → heat in vs radiator rejection ∝ T⁴
   (`ThermalModel`) → overheat damage.
3. `CombatWorld`: collects ship poses → spawns rounds for ships holding the trigger (`ShipState.TryFire`, gun convergence)
   → `ProjectileSystem.Step` → `ShipState.ApplyHit(localPoint)` (hull section → component) → `ShipState.UpdateSensors` (contacts, lock).
4. `PlayerCharacter` (if on foot) → walk input + felt acceleration → `MoveAndSlide` in the grid proxy; interaction focus updated.

Render frame:
5. `PlayerCharacter._Process` places `PlayerEyes` from the ship's interpolated transform and the seat eye / interpolated body position.
6. `CombatWorld` drains each ship's `ShipEventLog` and raises `ShipEventRaised` → `ImpactEffects`, `CockpitAudio`, `CockpitShake`, `FlightHud`.
7. `FlightHud` draws from current state (telemetry, warnings, contacts, lock, lead marker, hit pip); `ProjectileTracers` draws rounds;
   `CockpitShake` (process priority 100) adds shake on top of the eye transform the character placed.

## Planned (not implemented)

- Physical interfaces in the interior bound to components (repair points, breaker panel, power distribution console).
- `Simulation/Combat`: projectiles, hit detection against hull sections/components, damage. Simulated without presentation so distant battles can run at lower detail.
- Simulation detail levels for large ships: interior systems run full detail only when a crew member or player is aboard and nearby.
- `Simulation/Coordinates`: double-precision hierarchical positions + floating origin.
- `Networking/Abstractions` (Phase 11): command/replication interfaces; gameplay never calls Steam directly.
