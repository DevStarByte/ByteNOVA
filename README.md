<h1 align="center">ByteNOVA</h1>

<p align="center">
  <em>First-person hard sci-fi space simulation with a living, X4-style universe underneath.</em><br>
  By <a href="https://github.com/DevStarByte">DevStarByte</a> · Godot 4.8 Mono · .NET 10 · Forward+ · Linux &amp; Windows
</p>

<p align="center">
  <a href="https://godotengine.org"><img src="https://img.shields.io/badge/Godot-4.8%20Mono-478CBF?logo=godotengine&logoColor=white" alt="Godot 4.8 Mono"></a>
  <a href="https://dotnet.microsoft.com"><img src="https://img.shields.io/badge/.NET-10-512BD4?logo=dotnet&logoColor=white" alt=".NET 10"></a>
  <a href="https://store.steampowered.com/"><img src="https://img.shields.io/badge/Co--op-Steam%20P2P-1b2838?logo=steam&logoColor=white" alt="Steam co-op"></a>
  <img src="https://img.shields.io/badge/Platform-Linux%20%7C%20Windows-2d2d2d" alt="Platform Linux or Windows">
</p>

## Trailer

<p align="center">
  <a href="https://youtu.be/QxXtlRUO9bU">
    <img src="https://i.ytimg.com/vi/QxXtlRUO9bU/maxresdefault.jpg" alt="ByteNOVA trailer on YouTube" width="100%">
  </a>
</p>

<p align="center">
  <a href="https://youtu.be/QxXtlRUO9bU"><b>Watch the ByteNOVA trailer on YouTube</b></a> (65 s, full HD, with sound)
</p>

The trailer is rendered from the real game scenes, not from concept art: Veyra Highport and its west wing, Ores Mining
Outpost, Kessin Claim, Aurax Refinery, the Kestrel, the Petrel, the Thel trio, a live dogfight in the belt (a Petrel GS-1
against a Redwake Mako and a Thel Nym, flown by the game's own AI pilots, with guns, tracers and shields), the inside of
Veyra Highport (the concourse operations board and the Long Haul cantina) and the Highport hangar with two ships on the
pads.

When a ship or a station changes, rebuild the trailer with `Tools/make_trailer.sh`; it renders in full HD (1920 x 1080)
by default and writes the MP4, poster and GIF preview into `Trailer/` for the YouTube upload. The `Trailer/` folder is
local only and is not tracked in git. The [website](https://devstarbyte.github.io/ByteNOVA/) plays the trailer from
YouTube and shows frames from it.

## Website

**https://devstarbyte.github.io/ByteNOVA/** hosts the project site (GitHub Pages, served from the `docs/` folder on
`master`). It has an intro page with the trailer and the screens, a walk through the ship interiors and stations, and a
shipyard list of all 21 ships: filter by yard, search, sort, and open any hull for its full game specification (hull
size, mass, integrity, reactor, drive, shield, sensor, cargo, weapons, walkable zones and shipyard price) with extra
views of its cabin and exterior.

The site is generated, not hand-written: `python3 Tools/build_site.py` reads `Data/Ships`, `Data/Components`, the
economy file, the brand renders and the trailer, and writes `docs/` (templates in `Tools/site/`). The trailer player
embeds the YouTube video (`QxXtlRUO9bU`, the default in `Tools/build_site.py`; override it with `TRAILER_YT_ID` or a
local `Trailer/youtube.txt`); the MP4 never goes into the site or the repository. Publish it once in
the repository settings: Settings -> Pages -> Source: **Deploy from a branch**, branch `master`, folder `/docs`. There
is also a workflow (`.github/workflows/pages.yml`) for the **GitHub Actions** source; it needs `.github/` to be
tracked by git.

---

You live in your ship. You walk it, sit in its pilot seat, and fly and fight from the cockpit. Underneath, an X4-style living universe keeps trading, mining and fighting on game time.

**Current state:** Phases 1–2 done: flight model; first-person character in a walkable ship with a physical pilot seat; component-based ship (power, heat, shields, hull, damage). Phase 3 in progress: guns, projectiles, target drone, sensors and lock, ship save/load. See [Documentation/SYSTEM_STATUS.md](Documentation/SYSTEM_STATUS.md).

## In the cockpit

<p align="center">
  <img src="Assets/Branding/gameplay.gif" alt="ByteNOVA gameplay" width="60%">
</p>

| | |
|---|---|
| ![Flying](Assets/Branding/discord/flying.png) | ![Docked](Assets/Branding/discord/docked.png) |
| Flying | Docked at Veyra Highport |
| ![EVA](Assets/Branding/discord/eva.png) | ![Co-op](Assets/Branding/discord/coop.png) |
| EVA on the hull | Co-op crew aboard |

## Ships

<p align="center">
  <img src="Assets/Branding/banner.gif" alt="ByteNOVA ship showcase" width="80%">
</p>

Click a manufacturer for its story, its ships and their lore. The full list is in
[Documentation/SHIP_MANUFACTURERS.md](Documentation/SHIP_MANUFACTURERS.md).

### [Halden Orbital Works](Assets/Branding/Manufacturers/halden/README.md)

<p align="center">
  <img src="Assets/Branding/Manufacturers/halden/logo.png" alt="Halden mark" width="64">
</p>

| Kestrel Mk I: first ship | Petrel GS-1: gunship and freighter |
|---|---|
| ![Kestrel Mk I](Assets/Branding/Manufacturers/halden/kestrel.jpg) | ![Petrel GS-1](Assets/Branding/Manufacturers/halden/petrel.jpg) |

### [Tarnholt Heavy Works](Assets/Branding/Manufacturers/tarnholt/README.md)

<p align="center">
  <img src="Assets/Branding/Manufacturers/tarnholt/logo.png" alt="Tarnholt mark" width="64">
</p>

| Drover H-96: heavy hauler | Auger M-80: mining ship |
|---|---|
| ![Drover H-96](Assets/Branding/Manufacturers/tarnholt/drover.jpg) | ![Auger M-80](Assets/Branding/Manufacturers/tarnholt/auger.jpg) |

### [Averline Coachworks](Assets/Branding/Manufacturers/averline/README.md)

<p align="center">
  <img src="Assets/Branding/Manufacturers/averline/logo.png" alt="Averline mark" width="64">
</p>

| Solenne: elegant tourer | Longmere: long-range explorer |
|---|---|
| ![Solenne](Assets/Branding/Manufacturers/averline/solenne.jpg) | ![Longmere](Assets/Branding/Manufacturers/averline/longmere.jpg) |

### [Isenmark Arsenal](Assets/Branding/Manufacturers/isenmark/README.md)

<p align="center">
  <img src="Assets/Branding/Manufacturers/isenmark/logo.png" alt="Isenmark mark" width="64">
</p>

| IM-7 Ravelin: fighter | IM-21 Barbican: gunboat |
|---|---|
| ![IM-7 Ravelin](Assets/Branding/Manufacturers/isenmark/ravelin.jpg) | ![IM-21 Barbican](Assets/Branding/Manufacturers/isenmark/barbican.jpg) |

### [Ruddock Yard](Assets/Branding/Manufacturers/ruddock/README.md)

<p align="center">
  <img src="Assets/Branding/Manufacturers/ruddock/logo.png" alt="Ruddock mark" width="64">
</p>

| Tinker: starter ship | Bollard: salvage and rescue tug |
|---|---|
| ![Tinker](Assets/Branding/Manufacturers/ruddock/tinker.jpg) | ![Bollard](Assets/Branding/Manufacturers/ruddock/bollard.jpg) |

### [Celandine Institute](Assets/Branding/Manufacturers/celandine/README.md)

<p align="center">
  <img src="Assets/Branding/Manufacturers/celandine/logo.png" alt="Celandine mark" width="64">
</p>

| Comfrey RA-2: ambulance | Eyebright SV-4: survey ship |
|---|---|
| ![Comfrey RA-2](Assets/Branding/Manufacturers/celandine/comfrey.jpg) | ![Eyebright SV-4](Assets/Branding/Manufacturers/celandine/eyebright.jpg) |

### [Skerrow Speedworks](Assets/Branding/Manufacturers/skerrow/README.md)

<p align="center">
  <img src="Assets/Branding/Manufacturers/skerrow/logo.png" alt="Skerrow mark" width="64">
</p>

| Squall SR-1: racer | Courant SC-2: fast courier |
|---|---|
| ![Squall SR-1](Assets/Branding/Manufacturers/skerrow/squall_hero.jpg) | ![Courant SC-2](Assets/Branding/Manufacturers/skerrow/courant_hero.jpg) |

## Requirements

- Godot 4.8 **Mono** (`godot-mono`), the version this project is developed and tested with
- .NET SDK 10 or newer (`Godot.NET.Sdk/4.8.0` targets `net10.0`)

## Run

```bash
godot-mono --path . --import      # first time only
godot-mono --path .               # play
godot-mono --path . -e            # open the editor
```

## Controls

The game shows the controls in its own panel (F1 toggles it). Esc releases the mouse.

**On foot**

- WASD walk, Shift run, Space jump, mouse look
- F interact: look at the pilot seat and press F to sit

**Seated (flight)**

- W/S main engine / retro, A/D lateral, Space/Ctrl vertical
- Mouse = virtual stick (pitch/yaw), Q/E roll, C centre stick
- Z flight assist, hold right mouse = free look, F stand up
- 1/2/3 power priority presets: balanced / shields / weapons; 4/5/6 put engines / shields / systems first (the power screen on the console shows the order)

**Combat**

- Hold left mouse to fire, G cycles weapon group (all / wing guns / nose plasma cannon, which runs on capacitor energy instead of ammo: 3 shots per full charge)
- T locks the target nearest the nose (diamonds = lead markers: amber guns, blue plasma), R launches a guided missile at the locked target
- X drops a decoy (a missile homing on you shows MISSILE and chirps; drop a few decoys)
- Hits show shield ripples/sparks, a hit-confirm pip on the reticle and cockpit shake; warnings blink top centre

**Docking and stations**

- Veyra Highport orbits Veyra at 4.1 km/s (once every 9.3 h); the drive drops you 3 km out, matched to its orbit
- Fly into the hangar, slow below 3 m/s and press K to dock; K (seated) releases the clamps
- Leave the seat and use the hatch to walk down onto the deck; the gantry by the pad takes you back aboard
- Inside: open the door in the hangar's back wall (F), follow the corridor to the operations room, and take the lift (buttons by the shaft) up to the observation deck facing Veyra
- The trade terminal in the operations room buys and sells goods (B / V, Shift ×5) into your docked ship's 8 m³ hold; you start with 5,000 cr
- Highport sells food, water and electronics cheaply and pays well for ore and metal; the Ores Mining Outpost is the reverse
- With 24,000 cr, press H at a trade terminal to buy a second Kestrel with a captain who trades for you with your credits (60 cr/h pay); its profits and raid losses are yours

**Mining, trading and the pirates**

- In the belt, V (Scan) with a rock on the nose for a second reads its ore and ice; H (Mining mode, weapons safe) and hold fire within 250 m to cut it with the 1 MW mining laser
- Ore and ice go straight into the hold (about 0.6 kg/s of yield from a rich rock: realistic, slow); sell them at any market that buys them
- Six independent traders work the same routes on game time (the operations screen lists who is docked and inbound), so prices move as they buy and sell
- Kessin Claim, a mining claim 7 km from your start, sells ore cheaply, but every route out of the belt crosses the pirates' hunting ground: traders get raided (their cargo never arrives), which you see on the station screens and in the prices
- Near you a raid is live: a trader leaving the claim gets jammed at its jump point and sends a MAYDAY (top of the HUD); the pirates come for it. Destroy them before they spend 20 s alongside and the trader escapes with its cargo
- A rescue pays 1,500 cr, and stations pay 750 cr for every pirate you destroy
- Your start field is quiet; a pirate den lies 22–27 km down the belt (roughly straight ahead): three Kestrels (the same ship you fly, AI at the controls) patrol it, attack what they detect and chase up to 15 km from home; a destroyed pirate is replaced after 90 s

**Planets, travel and landing**

- You start in the asteroid belt of the Halden system, 2.6 AU from its star; the planets Ores, Veyra (with its moon Tull) and the gas giant Aurax orbit on real Kepler periods and show at their true size in the sky
- Near a planet or moon its gravity pulls on you (the HUD GRAVITY line shows altitude and g); flight assist holds you in place, with it off you fall or orbit; hitting the surface destroys the ship
- You can land on the rocky worlds: Ores, Veyra and Tull each have a surface site with a landing pad, a walkable base and a trade terminal, and each makes different goods (Ores Minehead smelts ore, Veyra Downs grows food, Tull Cryoworks makes propellant)
- N picks a destination (the belt field, Ores, Veyra, Tull, Aurax, Veyra Highport and the surface sites), J engages the long-range drive (1.5 AU takes about 2.5 minutes; J again drops out)
- For a surface site the drive stops 600 m above the pad: fly down, slow below 4 m/s and hold K to land; leave the seat and use the hatch to walk the base, and K again launches

**Damage, EVA and repair**

- If your ship is destroyed it respawns at the start after 5 s with you aboard; kills and deaths show in the seated HUD
- Asteroids are solid: ramming one hurts (gentle bumps are free, 100 m/s is fatal), and they stop rounds, so use them as cover
- Hull hits in the cabin punch breaches: air vents (hiss, mist, CABIN kPa warning) and your suit switches to its own 10 minutes of oxygen below 50 kPa; walk to the mist and hold F at the hole to seal it, and life support then refills the cabin
- EVA: look up at the hatch in the cabin ceiling (aft of the seat) and press F to go outside; WASD/Space/Ctrl fire the suit thrusters (Newtonian, 40 m/s of Δv), Q/E roll, hold Shift to match the ship's velocity; the circle marks the hatch, F there takes you back in
- Your suit oxygen runs while you are out
- Damaged? Leave the seat and hold F at an access panel (engineering at the back, wing panels on the side walls, avionics on the console; a red lamp means something there needs work) to field-repair components up to 60 %
- Debug builds: F8 hits a random hull point, F9 repairs the ship. Ship status is on the cockpit console display

**Saving and sound**

- F5/F6 save/load the world (time, credits, cargo, markets, traders, your ship and where it is)
- M mutes audio

## Build and test

```bash
./Tools/build_release.sh                             # release exports: build/linux and build/windows (needs Godot 4.8 Mono export templates)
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
godot-mono --headless --path . -- --shipyard-test        # buys, boards, sits in and wrecks every ship the yard sells, exit code 0 = pass
godot-mono --headless --path . -- --net-test             # co-op over ENet on localhost: host + a client process, exit code 0 = pass
godot-mono --headless --path . -- --steam-selftest       # Steam (needs the Steam client running): AppID 480, relays, lobby, P2P peer loopback
godot-mono --path . -- --host-enet[=port]                # debug co-op without Steam: host by address (default port 24597)
godot-mono --path . -- --join-enet=192.168.1.20[:port]   # ...and join it from another machine on the LAN
godot-mono --path . -- --steam-host                      # host co-op over Steam straight away (same as the menu's Host co-op)
godot-mono --path . -- --steam-join=<lobby id>           # join a Steam lobby by id (the host's banner shows it)
```

### Make the trailer

```bash
Tools/make_trailer.sh                # render the shots, capture the battle and station interior, then build the full HD MP4, poster and GIF preview (needs a display, Python with numpy and Pillow, ffmpeg)
Tools/make_trailer.sh --build-only   # reuse the frames in /tmp/trailer_frames and only build the video, poster and GIF
Tools/make_trailer.sh --help         # options and environment variables
```

The `Trailer/` outputs are local only (ignored by git). `Tools/make_trailer.sh --help` lists the options; `WIDTH` and
`HEIGHT` select the resolution (`1920x1080` default, `2560x1440`, `3840x2160`), `TRAILER_LOOK=0` turns the cinematic
finish off, and `--help` also shows the single-shot preview commands in the script header and in TD-107 to TD-111.

### Make the website

```bash
python3 Tools/build_site.py          # rebuild docs/ from the ship data, components, renders, stills and the YouTube trailer id (needs Pillow and ffmpeg)
```

Preview locally: `python3 -m http.server 8765 --directory docs`, then open http://localhost:8765/.
To publish on GitHub Pages, set Settings → Pages → Build and deployment once: **Deploy from a branch**, branch
`master`, folder `/docs` (no workflow needed). See TD-110 in
[Documentation/TECHNICAL_DECISIONS.md](Documentation/TECHNICAL_DECISIONS.md).

## Co-op over Steam (first slice, TD-077)

One player hosts; up to three friends join as crew in the host's Kestrel. The host runs the whole world and flies;
crew walk the ship, open and shut the cockpit door, and see the ship move, the other ships nearby and the ship's state on
their HUD and the cockpit screens. Saves are the host's only. Development uses Steam's shared test app **Spacewar
(AppID 480)**, so Steam shows you as "playing Spacewar".

**Two PCs, two Steam accounts: step by step**

1. On **both** PCs: Steam running and logged in (each with its own account), the two accounts are Steam friends,
   Godot 4.8 Mono and the .NET 10 SDK installed, and this repository checked out **at the same commit** (the lobby
   refuses a different build).
2. On **both** PCs, from the repository folder: `godot-mono --headless --path . -- --steam-selftest`. Expect each step
   to say PASS and the last line `STEAM SELFTEST PASSED`. It checks Steam starts as AppID 480, Steam's relay network is
   reachable, a lobby can be created, and our Steam transport carries the game's replication. The final INFO line
   about a P2P connection to yourself doesn't count.
3. **PC A (host):** `godot-mono --path .`, then **Host co-op (Steam)** in the main menu. The game starts. Top left you
   should see `CO-OP HOST  STEAM LOBBY <number>  ·  0 CREW ABOARD`.
4. **PC B (crew):** `godot-mono --path .`, then **Join co-op (Steam)**. The screen lists friends who are in a lobby;
   click **Join <host's name>**. Other ways in, all with ByteNOVA already running on PC B:
   - accept PC A's invite in Steam chat (PC A presses F3, which needs the Steam overlay; see the note below);
   - pick **Join game** on PC A in your Steam friends list;
   - start with `godot-mono --path . -- --steam-join=<number from PC A's banner>`.
5. **What you should see:**
   - On PC B: you stand inside PC A's Kestrel, beside where PC A started. Top left reads
     `CO-OP CREW  STEAM LOBBY … · HOST <name>`, with the ship's mode, speed, hull, shields, power and cabin pressures.
     WASD walks, Space jumps, mouse looks, and F next to the cockpit door opens or shuts it.
   - On PC A: the banner says `1 CREW ABOARD`, and an orange capsule (PC B) moves when PC B walks.
   - When PC A sits in the pilot seat and flies (K releases the docking clamps, W thrusts), PC B sees the ship move
     through the windows, and the cockpit screens and HUD values change.
6. **Leaving:**
   - PC B: Esc → **Quit to main menu**. On PC A the capsule disappears and the banner goes back to 0 crew.
   - PC A: Esc → **Quit to main menu**. PC B returns to its main menu with "The host ended the game".

Notes: Steam handles NAT and relays, so no ports need opening. An invite accepted while ByteNOVA is **not** running would
start Spacewar itself (that's what AppID 480 is), so start ByteNOVA first. The in-game Steam overlay (needed only for
F3 invites) appears only when the game is started through Steam. Running from a terminal, use the Join co-op list,
"Join game" or the lobby id instead. For an exported build add `--steam-appid=480` (the project's `steam_appid.txt`
is for runs from source and isn't exported).

## Assets

Textures are CC0 from ambientCG (`Assets/Textures/SOURCES.md`). A local library is kept outside the repo:
`cd ~/Develop/assets/ambientcg-downloader && ACG_ONLY='^(MetalPlates|Rock)\\d' .venv/bin/python main.py` fetches only the named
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
| [Ship manufacturers](Documentation/SHIP_MANUFACTURERS.md) | The 21 ships, their yards and lore |
| [Website](docs/index.html) | Generated project site (source: `Tools/build_site.py`, `Tools/site/`) published with GitHub Pages |
