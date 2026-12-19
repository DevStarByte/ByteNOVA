# ByteNOVA — Game Design Document

Living document. Describes the intended game; [SYSTEM_STATUS.md](SYSTEM_STATUS.md) says what exists.

## Design principle

**The player does not control a spaceship from a strategy interface. The player physically lives inside the
spaceship, pilots it, fights in it, maintains it and explores the universe through it.**
Every major system must reinforce this.

## Core identity

ByteNOVA is a **first-person**, immersive, hard-science-fiction space simulation.

- The *player experience* is physical, first-person presence (inspired by Star Citizen): walking ships and stations, sitting in real cockpits, flying and fighting by hand, repairing components, EVA.
- The *universe underneath* is a living simulation (inspired by X4: Foundations): dynamic economy, autonomous NPCs, factions and corporations, industrial production, logistics, fleets, territorial conflict, persistence.
- ByteNOVA is **not** a strategy game with an optional first-person mode. It is first-person throughout.

## First-person only

- The only gameplay camera is the player character's eyes: on foot, seated, in EVA.
- No third-person camera, no external ship-follow camera, no top-down gameplay view, no perspective switching.
  (Non-gameplay views such as photo mode or replays are a separate, later decision.)
- Ships are flown from physically existing seats and control stations; leaving the seat means standing up in the cabin.
- Head movement: free look while seated (hold right mouse), head bob while walking. Body animation comes with character art.

## Design pillars

1. **Physical presence:** every action happens in the world, at a place, with your body.
2. **Ship combat as a central pillar:** first-person cockpit combat rewarding positioning, situational awareness, energy management, aim and piloting skill.
3. **Scientific consistency:** Newtonian 6DOF flight, inertia, propellant, power and heat, analytic orbital mechanics.
4. **Systems with consequences:** ship components have state; damage is felt from inside the ship.
5. **Living universe:** NPCs, factions and economy act whether or not the player is watching.
6. **Player freedom:** no fixed profession; pilot, trader, miner, mercenary, industrialist, fleet commander.
7. **Seamless world:** no loading screens between walking, flying, docking and exploring in ordinary play.
8. **Persistence:** one persistent universe state, independent of the visual scene.
9. **Scalable architecture:** works for a one-seat fighter and a crewed capital ship, single-player and host-authoritative multiplayer.

## Walkable ships

Every player-accessible ship has a physical interior that matches its exterior. Depending on size and role:
cockpit and pilot/co-pilot seats, navigation and comms stations, engineering and power management, weapons stations,
crew quarters, cargo bays, medical bay, hangars, airlocks, maintenance access to components.

Players can walk freely through the ship (including while it manoeuvres, feeling its acceleration), enter and leave
seats physically, operate systems through physical interfaces (seats, consoles, panels, terminals), use doors,
hatches and elevators, inspect and repair damaged components, and experience damage and failures from inside.
Small ships are compact but follow the same rules. Large ships have multiple functional stations for crew (NPC or human).
A cockpit with a menu pretending to be an interior is not acceptable.

## Ship combat

Experienced from the cockpit. Foundation to build:

- 6DOF Newtonian flight with flight assist and manual (decoupled) thruster control
- Target acquisition and tracking; radar and sensor systems (passive/active, signatures)
- Weapon groups; ballistic and energy weapons; projectile simulation and hit detection; missiles and countermeasures
- Shields, hull damage, component-level damage
- Power distribution and heat generation/thermal management as the combat energy economy
- Electronic warfare (later)

Damage has interior consequences: damaged engines/thrusters reduce manoeuvrability, damaged power limits available
energy, damaged cooling causes overheating, damaged sensors degrade targeting, hull breaches create depressurised and
dangerous compartments, critical damage can force evacuation (EVA, escape pods).
Capital ships and fighters fill different tactical roles; large battles are observable and explorable from your own ship.

## Flight model (implemented foundation)

- Momentum is conserved; thrust is the only way to change velocity. Per-hull mass, inertia, per-axis thrust/torque, main-engine and RCS specific impulse.
- **Flight assist ON (coupled):** controls request a ship-frame target velocity; the computer fires thrusters to reach and hold it.
- **Flight assist OFF (decoupled):** controls command raw thrust; the ship coasts. Rotation stays rate-commanded.
- Propellant mass flow `ṁ = F / (Isp·g₀)`; mass drops as tanks empty.
- An unattended ship coasts with attitude hold; flight controls only work from an occupied pilot seat.

## Physical immersion beyond the ship

Walk stations, hangars, shipyards, markets and industrial facilities; board and leave ships through physical entrances;
EVA outside ships and stations; explore planets on foot; meet NPCs in person.
Menus and HUD elements are fine where they complement the physical world (complex management, helmet HUD),
but a physical interaction is preferred wherever it makes sense.

## The X4-inspired universe, through first-person

- Economy: commodities move through real supply chains (mining → refining → components → equipment → ships); stations have inventories, production queues and dynamic prices. The player trades through terminals, contracts and physical markets.
- NPCs and factions: traders, miners, pirates, militaries, corporations with territory and goals; their activity is visible as ships, stations and battles in the world.
- Empire: the player can own stations, hire crews, command fleets. Fleet commands go through physical terminals, comms and ship computers.
- Simulation levels: full (near the player), reduced (distant), abstract (economic/strategic), with consistent hand-off.

## Spacecraft

Data-driven definitions (`Data/Ships/*.json`): identity, manufacturer, model, class, mass, dimensions, propulsion,
interior gravity, and later components, slots, hardpoints, crew stations.
Classes: interceptor, light/heavy fighter, explorer, miner, cargo, industrial, corvette, frigate, destroyer, cruiser, capital.

## Multiplayer (future)

Player-hosted via Steam (lobbies, invites, Steam Networking Sockets), host-authoritative. Multiplayer crews share the same
physical stations and systems as NPC crew.

## Visual direction

Grounded, functional, physically plausible: industrial ship design, cinematic lighting, PBR materials.
UI reads as helmet and ship instrumentation, moving onto physical cockpit displays over time.
Only original or properly licensed assets.

## Open design questions

- **Interior gravity (decided, TD-053):** zero g in space (ships, EVA, stations); gravity only from thrust and planetary surfaces; spin rings possible later.
  Hard sci-fi alternatives: magnetic boots on small ships, spin gravity on large ones, true zero-g movement. Decide before Phase 4 (EVA/zero-g).
