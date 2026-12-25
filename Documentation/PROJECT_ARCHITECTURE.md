# ByteNOVA — Project Architecture

## Layers

```
Simulation   engine-free C# (System.Numerics, no Godot types). Pure rules: flight; later components, combat, economy, factions, persistence.
   ▲ commands            │ outputs / state
Gameplay     Godot nodes that own an entity's local representation: ships, ship interiors, the player character, interactables, seats.
   ▲                     │ read-only
Presentation: in-world displays (visor, canopy HUD glass, cockpit screens, wrist, terminals; no screen-space HUD, TD-089) and environment visuals. Never writes simulation state.
```

Rules:

- **Simulation never references Godot.** It builds and is tested without the engine (`Tests/ByteNOVA.Tests` compiles `Simulation/**` directly).
- **AI flies only player-flyable ships** (TD-032): an AI ship is the same scene and data with `AiPilot` writing the controls.
- **Authority writes commands, not state.** `ShipController.Command` is the only input to a ship. Whoever occupies the pilot seat (player now; NPC crew or a remote player later) produces `FlightCommand`s.
- **Controls live on physical stations.** `PlayerShipInput` is only active while the player sits in a `PilotSeat`. Future stations (weapons, engineering, comms) follow the same pattern: an `Interactable` in the interior that grants a control context to its occupant.
- **First-person only.** The single gameplay camera (`PlayerEyes`) is placed by `PlayerCharacter`. There is no camera rig and no third-person code.
- **Presentation is read-only.** Displays observe; they never change state.
- **No screen-space HUD (TD-089).** Information lives on surfaces in the world: the helmet visor, the canopy HUD glass, cockpit screens, the wrist device, terminals and signs. The only canvas layer is the menus.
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
- Multiple ships: each `ShipInterior` takes the next proxy slot at startup (1 km apart below play space).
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
                 ShipEvents (ShipEvent, bounded ShipEventLog), OrdnanceState (missile racks, decoy dispensers),
                 CabinAtmosphere (cabin air, breaches, choked-flow venting, life-support refill)
  Combat/        ProjectileSystem (deterministic swept hits), SensorPicture (contacts + lock), Gunnery (lead point),
                 MissileSystem (guided missiles, decoys), CombatPilot (AI pilot: decides the same controls a human has)
  Crew/          SuitOxygen (suit supply, hypoxia, incapacitation)
  Stations/      StationCrew (TD-085: station layouts as route graphs, rotas, NPCs walking routes, trader crews), NavGraph, Rota,
                 StationModules + StationConstruction (TD-100: player station data, orbit, material/build-time program, optional save)
Gameplay/
  Ships/         ShipController (RigidBody3D bridge to ShipState), ShipInterior (hull shell + grid proxy), ShipQuickSave (F5/F6),
                 CabinBreaches (one BreachPatch per open breach)
  Player/        PlayerCharacter (body, eyes, walk/seated modes, interaction focus, hold-to-use), PlayerShipInput (pilot controls),
                 PlayerRespawn (ship destroyed or pilot lost → respawn, score), PilotSuit (suit oxygen against cabin pressure)
  Interaction/   Interactable (look-at + interact/hold base), PilotSeat, RepairPanel (field repair), BreachPatch (seal a hole),
                 CounterTerminal (staffed concourse counter, page drawn on its own in-world screen)
  Characters/    HumanBody (IHumanBody spawn interface for NPC bodies; PlaceholderBody until TD-082's body replaces it)
  Combat/        CombatWorld (poses → projectiles/sensors, hit routing into ShipState), AiPilot (CombatPilot at a ship's controls + respawn)
Presentation/
  Cockpit/       CockpitMfd (physical screens: systems, radar, damage pages via SubViewport; renders only when a camera is near),
                 MfdCanvas, CockpitShake (trauma-based view shake on own-ship hits)
  Effects/       ProjectileTracers (tracer lines), ImpactEffects (shield ripple shader, sparks, explosion + debris + flash)
  Audio/         ProceduralSounds (synthesised PCM cues), CockpitAudio (event → cue, lock ticks, brownout hum, mute)
  Diegetic/      WorldScreen (a 2D page on a quad in the world, with eye-to-glass projection), VisorDisplay (helmet visor),
                 CanopyHud (cockpit combiner glass), WristDevice (suit wrist pages), CrewVisor (co-op client's visor)
  Cockpit/ adds  Warnings (ship and suit cautions), MasterCaution (lamp + chime); CockpitMfd page Caution (glare-shield strip)
  Environment/   starfield.gdshader
World/
  Asteroids/     AsteroidField (seeded belt: MultiMesh visuals, convex colliders, round-stopping obstacles)
  Stations/      ConcourseBuilder (concourse, infirmary, mess, crew quarters as walkable boxes), StationLife (NPCs near the player),
                 StationConstructionWorld (TD-100: player station orbit anchor, own market, walkable hull/pad/terminal from a built core)
Gameplay/Tutorial/ Briefing (the optional one-time briefing in Highport's infirmary, TD-089)
Data/Stations/   halden_stations.json (station layout route points and links, staff rosters per station)
Data/StationModules/ core, habitat, docking_ring, storage, solar_radiator, smelter (TD-100: kit price, build time, materials, goods, recipe)
Data/Ships/      kestrel_mk1.json (hull, assist tuning, component mounts by slot)
Data/Components/ halden_orbital_works.json (reactor, engine, RCS, radiators, shield, sensors, cargo, hardpoints, capacitor, AC-20 autocannon)
Scenes/          Main.tscn, Ships/Kestrel.tscn (one ship scene; flown by the player or an AiPilot)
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
├─ PlayerShip (Kestrel.tscn: ShipController, RigidBody3D, layer 1)
│  ├─ Hull (ShipInterior)  ← all hull/interior meshes; generates GridProxy at startup
│  │   └─ SpawnPoint
│  ├─ CabinLight
│  ├─ PilotSeat (Interactable)
│  └─ MfdLeft / MfdRight / MfdCenter (CockpitMfd: systems, radar, damage)
├─ EnemyShip (Kestrel.tscn instance + AiPilot child: same ship, AI at the controls)
├─ CombatWorld, ProjectileTracers, ImpactEffects, CockpitShake, CockpitAudio, ShipQuickSave
├─ PlayerInput (PlayerShipInput)
├─ Player (PlayerCharacter, CharacterBody3D in the grid proxy)
├─ PlayerEyes (Camera3D, the only gameplay camera)
├─ DebugShipDamage
├─ Visor (VisorDisplay), Wrist (WristDevice)
└─ Menus/PauseMenu (CanvasLayer: the only screen-space UI)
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
6. `CombatWorld` drains each ship's `ShipEventLog` and raises `ShipEventRaised` → `ImpactEffects`, `CockpitAudio`, `CockpitShake`, `VisorDisplay`.
7. The visor draws from current state (contacts, lock, lead marker, hit pip, suit warnings), the canopy glass the flight markers and status, the cockpit screens telemetry and cautions; `ProjectileTracers` draws rounds;
   `CockpitShake` (process priority 100) adds shake on top of the eye transform the character placed.

## Networking (TD-077)

- `Networking/Abstractions/INetTransport`: hands over a ready `MultiplayerPeer`. Gameplay only sees Godot's
  MultiplayerAPI and these interfaces, never Steam.
- `Networking/Transports/EnetTransport`: ENet by address, for tests and LAN debugging.
- `Networking/Steam/`: Steamworks.NET.
  - `SteamService`: init as AppID 480, callbacks, native library resolution.
  - `SteamTransport`: friends-only lobby, join, invite.
  - `SteamMultiplayerPeer`: a `MultiplayerPeerExtension` over Steam Networking Sockets P2P with a HELLO/WELCOME handshake.
  - `SteamInvites`: invite and "Join game" callbacks, friends in lobbies.
- `Presentation/Menus/LoadingScreen` (TD-099): menu to world, single player and co-op; threaded read and instantiate.
- `Networking/Discord/` (TD-090): Rich Presence over the local Discord IPC (DiscordRichPresence package).
  - `DiscordRules`: engine-free presence text, small image per state, Steam lobby join secret, ask-to-join rule.
  - `DiscordPresence`: autoload; state every 5 s, party + join secret (host) while in a Steam lobby, `ACTIVITY_JOIN`
    starts a Steam join like `--steam-join`. Off headless and with `--no-discord`. App id in `GameSettings.DiscordAppId`.
- `Networking/NetSession`: under the tree root. Installs the peer, switches scenes, ends sessions with a message.
- `Networking/Replication`:
  - `ShipSnapshot`: engine-free, validated binary format: universe positions, ShipState essentials, crew, nearby ships.
  - `NetSync`: at /root/Main/NetSync on every peer; the host's half builds one snapshot per client.
  - `NetSync.Client`: the client's half; `Prediction` (engine-free) corrects its own body, suit and ship (TD-092).
  - `RemotePlayer`: a client's player on the host, the same rig as the host's own; `CoopShips`: their ships and accounts.
- `Networking/LagSimulator`: a bad line for tests (`--net-lag`).
- `World/Universe/Bubbles`: on the host, one physics space per separated group of players.
- Host authority: the host runs everything; clients send input. A client simulates only its own body, suit and ship ahead
  of the host's answer; the scene's player ship plays the vessel it is in, other ships are `NetPuppet`s.

## Planned (not implemented)

- Physical interfaces in the interior bound to components (breaker panel; a walk-up power console: the pilot's power order is set from the seat on the cockpit power screen, TD-068).
- `Simulation/Combat`: projectiles, hit detection against hull sections/components, damage. Simulated without presentation so distant battles can run at lower detail.
- Simulation detail levels for large ships: interior systems run full detail only when a crew member or player is aboard and nearby.
- `Simulation/Coordinates`: double-precision hierarchical positions + floating origin.
