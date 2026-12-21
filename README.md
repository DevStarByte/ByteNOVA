# ByteNOVA

First-person hard sci-fi space simulation with a living, X4-style universe underneath, by DevStarByte.
Godot 4.8 Mono (.NET 10, C#), Forward+, Linux and Windows.

First-person only: you live in your ship, walk it, sit in its pilot seat and fly and fight from the cockpit.

**Current state:** Phases 1–2 done: flight model; first-person character in a walkable ship with a physical pilot seat;
component-based ship (power, heat, shields, hull, damage). Phase 3 in progress: guns, projectiles, target drone,
sensors and lock, ship save/load. See [Documentation/SYSTEM_STATUS.md](Documentation/SYSTEM_STATUS.md).

## Requirements

- Godot 4.8 **Mono** (`godot-mono`), the version this project is developed and tested with
- .NET SDK 10 or newer (`Godot.NET.Sdk/4.8.0` targets `net10.0`)

## Run

```bash
godot-mono --path . --import      # first time only
godot-mono --path .               # play
godot-mono --path . -e            # open the editor
```

Controls are shown in-game (F1 toggles the panel).
On foot: WASD walk, Shift run, Space jump, mouse look, F interact (look at the pilot seat and press F to sit).
Seated: W/S main engine/retro, A/D lateral, Space/Ctrl vertical, mouse = virtual stick (pitch/yaw), Q/E roll,
C centre stick, Z flight assist, hold right mouse = free look, F stand up. Esc releases the mouse.
Combat (seated): hold left mouse to fire, G cycles weapon group (all / wing guns / nose plasma cannon, which runs on
capacitor energy instead of ammo: 3 shots per full charge), Veyra Highport orbits Veyra at 4.1 km/s (once every 9.3 h); the drive drops you 3 km out, matched to its orbit; fly into the hangar, slow below 3 m/s and press K to
dock. Leave the seat and use the hatch to walk down onto the deck; the gantry by the pad takes you back aboard; K
(seated) releases the clamps. Inside: open the door in the hangar's back wall (F), follow the corridor to the operations
room, and take the lift (buttons by the shaft) up to the observation deck facing Veyra. The trade terminal in the operations
room buys and sells goods (B / V, Shift ×5) into your docked ship's 8 m³ hold; you start with 5,000 cr. Highport sells
food, water and electronics cheaply and pays well for ore and metal; the Ores Mining Outpost is the reverse.
You can mine too: in the belt, V (Scan) with a rock on the nose for a second reads its ore and ice; H (Mining mode,
weapons safe) and hold fire within 250 m to cut it with the 1 MW mining laser. Ore and ice go straight into the hold
(about 0.6 kg/s of yield from a rich rock: realistic, slow); sell them at any market that buys them. Six
independent traders work the same routes on game time (the operations screen lists who is docked and inbound), so
prices move as they buy and sell. Kessin Claim, a mining claim 7 km from your start, sells ore cheaply but every route out of the belt
crosses the pirates' hunting ground: traders get raided (their cargo never arrives), which you'll see on the station
screens and in the prices. Near you, a raid is live: a trader leaving the claim gets jammed at its jump point and sends a
MAYDAY (top of the HUD); the pirates come for it. Destroy them before they spend 20 s alongside and the trader
escapes with its cargo. A rescue pays 1,500 cr, and stations pay 750 cr for every pirate you destroy. With 24,000 cr, press H at a trade terminal to buy a
second Kestrel with a captain who trades for you with your credits (60 cr/h pay); its profits and raid losses are yours. Near a planet or moon its gravity pulls on you (the HUD GRAVITY line shows altitude and g); flight assist holds you in
place, with it off you fall or orbit; hitting the surface destroys the ship. N picks a destination (the belt field, Ores, Veyra, Tull, Aurax, Veyra Highport), J engages the long-range drive (1.5 AU takes about
2.5 minutes; J again drops out). R launches a guided missile at the locked target, X drops a decoy (a missile homing on you shows MISSILE and chirps;
drop a few decoys), T to lock the target nearest the nose (diamonds = lead markers: amber guns, blue plasma), F5/F6 save/load the world (time, credits, cargo, markets, traders, your ship and where it is).
M mutes audio. Hits show shield ripples/sparks, a hit-confirm pip on the reticle and cockpit shake; warnings blink top centre.
You start in the asteroid belt of the Halden system, 2.6 AU from its star; the planets Ores, Veyra (with its moon
Tull) and the gas giant Aurax orbit on real Kepler periods and show at their true size in the sky.
Your start field is quiet; a pirate den lies 22–27 km down the belt (roughly straight ahead): three Kestrels (the same
ship you fly, AI at the controls) patrol it, attack what they detect and chase up to 15 km from home; a destroyed
pirate is replaced after 90 s. Keys 1/2/3 (seated) set power priority presets: balanced / shields / weapons; 4/5/6 put engines / shields / systems first (the power screen on the console shows the order).
If your ship is destroyed it respawns at the start after 5 s with you aboard; kills and deaths show in the seated HUD.
Asteroids are solid: ramming one hurts (gentle bumps are free, 100 m/s is fatal), and they stop rounds, so use them as cover.
Hull hits in the cabin punch breaches: air vents (hiss, mist, CABIN kPa warning) and your suit switches to its own
10 minutes of oxygen below 50 kPa. Walk to the mist and hold F at the hole to seal it; life support then refills the cabin.
EVA: look up at the hatch in the cabin ceiling (aft of the seat) and press F to go outside. WASD/Space/Ctrl fire the
suit thrusters (Newtonian, 40 m/s of Δv), Q/E roll, hold Shift to match the ship's velocity; the circle marks the hatch,
F there takes you back in. Your suit oxygen runs while you're out.
Damaged? Leave the seat and hold F at an access panel (engineering at the back, wing panels on the side walls, avionics
on the console; a red lamp means something there needs work) to field-repair components up to 60 %.
Debug builds: F8 hits a random hull point, F9 repairs the ship. Ship status is on the cockpit console display.

## Build and test

```bash
dotnet build ByteNOVA.csproj                         # compile game assembly
dotnet run --project Tests/ByteNOVA.Tests            # engine-free simulation tests (flight, power, heat, damage, invariants)
godot-mono --headless --path . -- --smoke-test       # in-engine flight + combat smoke test, exit code 0 = pass
godot-mono --path . -- --seated                      # start in the pilot seat (quick testing)
godot-mono --path . -- --seated --dump-mfd           # also save the view and each cockpit display to user://mfd_*.png after 3 s
godot-mono --path . -- --breach                      # debug: start with a hole in the cabin wall (try sealing it)
godot-mono --path . -- --fire                        # debug: start with the shield generator under the cabin deck on fire
godot-mono --path . -- --eva                         # start outside on EVA, on the roof by the hatch
godot-mono --path . -- --docked                      # start docked at Veyra Highport, standing on the hangar deck
godot-mono --path . -- --docked --trade              # ...with the trade terminal open
godot-mono --path . -- --docked --stand=0,10,-74     # diagnostics: stand at a grid-local point (here: observation deck)
godot-mono --path . -- --view-body=veyra --dump-mfd  # diagnostics: zoomed snapshot of a star-system body
godot-mono --headless --fixed-fps 60 -- --autoplay=180  # balance probe: AI flies your ship, prints the fight every 15 s
```

## Assets

Textures are CC0 from ambientCG (`Assets/Textures/SOURCES.md`). A local library is kept outside the repo:
`cd ~/assets/ambientcg-downloader && ACG_ONLY='^(MetalPlates|Rock)\d' .venv/bin/python main.py` fetches only the named
families (the `ACG_ONLY` filter is a local addition; without it the script downloads all ~49 GB at 1K). Copy only the
maps a material needs into `Assets/Textures/<Id>/`; set mipmaps on, and normal maps as normal maps, in their `.import`.

## Documentation

| Document | Contents |
|---|---|
| [GAME_DESIGN_DOCUMENT](Documentation/GAME_DESIGN_DOCUMENT.md) | Vision, pillars, gameplay systems |
| [PROJECT_ARCHITECTURE](Documentation/PROJECT_ARCHITECTURE.md) | Layers, folders, data flow |
| [DEVELOPMENT_ROADMAP](Documentation/DEVELOPMENT_ROADMAP.md) | Phases 1–9 and deliverables |
| [TECHNICAL_DECISIONS](Documentation/TECHNICAL_DECISIONS.md) | Decision log with trade-offs |
| [SYSTEM_STATUS](Documentation/SYSTEM_STATUS.md) | What actually works today; session hand-off |
