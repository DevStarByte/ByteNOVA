# ByteNOVA

You live in your ship. You walk it, sit in its pilot seat, and fly and fight from the cockpit. Underneath, a living
star system keeps trading, mining and fighting on game time.

[![ByteNOVA trailer on YouTube](https://i.ytimg.com/vi/C-FHPcR_mXs/maxresdefault.jpg)](https://youtu.be/C-FHPcR_mXs)

[Watch the trailer on YouTube](https://youtu.be/C-FHPcR_mXs): 84 seconds, full HD, with sound. The shots come from the
real game, not from concept art: Veyra Highport and its hangar, Ores Mining Outpost, Kessin Claim and Aurax Refinery, the
Kestrel and the Petrel, a live dogfight against Redwake and Thel raiders in the belt, the Highport concourse and the
Long Haul cantina.

ByteNOVA is a first-person hard sci-fi space simulation in development on Godot 4.8 (.NET 10) for Linux and Windows.
The [project site](https://devstarbyte.github.io/ByteNOVA/) shows the trailer, the screens and all 21 ships, and every
ship opens its full specification.

## What you can do today

| | |
|---|---|
| **Fly** | Newtonian flight with flight assist, planets on real orbits, gravity, a long-range drive between bodies, and landing pads with terrain on every planet: Ores, Veyra, Tull and Aurax. |
| **Fight** | Autocannon, a plasma cannon, guided missiles and decoys. Pirates raid the belt; authority patrols answer maydays and strike the pirate den. |
| **Live aboard** | Walk the Kestrel and the Petrel from the cockpit to the airlock. Sit down, stand up while the ship coasts, and feel the thrust under your feet. |
| **Survive a hit** | Hull breaches vent the air; fires spread; brownouts shed systems. Seal a breach by hand, put out a fire, repair at an access panel, or go outside in a suit on EVA. |
| **Board and salvage** | Take the airlock outside, cross to a drifting wreck on suit thrusters, and carry its crates into your own hold. A destroyed pirate leaves a wreck with its loot. |
| **Trade and mine** | Buy and sell at station markets, cut ore and ice from belt rocks, take delivery and bounty contracts, and hire a captain to trade for you. |
| **Build** | Buy a construction kit, place a core on an orbit you pick, deliver metal and electronics, and grow your own station with its own market and production. |
| **Walk the stations** | Veyra Highport and the three system stations have walkable concourses, a staffed exchange and contracts desk, an infirmary, the cantina and the machine shop, and crews who work 12-hour shifts. |
| **Bring crew** | Host up to three friends in your ship over Steam. Each crew member has their own body and suit, walks the ship, and can even fly their own ship alongside you. |
| **Command** | Give fleet orders from in-world comms consoles: trade, mine and sell, escort, come to me, dock and wait. |

See [SYSTEM_STATUS.md](Documentation/SYSTEM_STATUS.md) for what is verified today and
[DEVELOPMENT_ROADMAP.md](Documentation/DEVELOPMENT_ROADMAP.md) for what comes next.

## Screens

| | |
|---|---|
| ![Veyra Highport above Veyra](docs/assets/img/stills/highport.jpg) | ![The Highport hangar deck](docs/assets/img/stills/hangar.jpg) |
| Veyra Highport, on its orbit around Veyra | The hangar deck: land, step out, walk aboard |
| ![The Highport concourse and its operations board](docs/assets/img/stills/concourse.jpg) | ![The Long Haul cantina](docs/assets/img/stills/cantina.jpg) |
| The concourse and its operations board | The Long Haul cantina |
| ![A Petrel GS-1 against raiders in the belt](docs/assets/img/stills/battle.jpg) | ![Kestrel Mk I](docs/assets/img/stills/kestrel.jpg) |
| Raiders in the belt, flown by the game's own AI | Kestrel Mk I, your first ship |

## Ships

Nine yards build 21 ships. You start in the Kestrel Mk I; the others are sold at the Veyra Highport shipyard kiosk.
Open any ship on the [shipyard page](https://devstarbyte.github.io/ByteNOVA/ships.html) for its full game
specification. The full list with lore is in [SHIP_MANUFACTURERS.md](Documentation/SHIP_MANUFACTURERS.md).

| Yard | Ships |
|---|---|
| [Halden Orbital Works](Assets/Branding/Manufacturers/halden/README.md): built to be worked | [Kestrel Mk I](https://devstarbyte.github.io/ByteNOVA/ships.html#ship=kestrel_mk1), [Petrel GS-1](https://devstarbyte.github.io/ByteNOVA/ships.html#ship=petrel_gs1) |
| [Tarnholt Heavy Works](Assets/Branding/Manufacturers/tarnholt/README.md): heavy haulage and mining | [Drover H-96](https://devstarbyte.github.io/ByteNOVA/ships.html#ship=tarnholt_drover), [Auger M-80](https://devstarbyte.github.io/ByteNOVA/ships.html#ship=tarnholt_auger) |
| [Averline Coachworks](Assets/Branding/Manufacturers/averline/README.md): touring and exploration | [Longmere](https://devstarbyte.github.io/ByteNOVA/ships.html#ship=averline_longmere), [Solenne](https://devstarbyte.github.io/ByteNOVA/ships.html#ship=averline_solenne) |
| [Isenmark Arsenal](Assets/Branding/Manufacturers/isenmark/README.md): fighters and patrol craft | [IM-7 Ravelin](https://devstarbyte.github.io/ByteNOVA/ships.html#ship=im7_ravelin), [IM-21 Barbican](https://devstarbyte.github.io/ByteNOVA/ships.html#ship=im21_barbican) |
| [Ruddock Yard](Assets/Branding/Manufacturers/ruddock/README.md): cheap, rugged frontier craft | [Tinker](https://devstarbyte.github.io/ByteNOVA/ships.html#ship=ruddock_tinker), [Dray](https://devstarbyte.github.io/ByteNOVA/ships.html#ship=ruddock_dray), [Bollard](https://devstarbyte.github.io/ByteNOVA/ships.html#ship=ruddock_bollard) |
| [Celandine Institute](Assets/Branding/Manufacturers/celandine/README.md): science and medical | [Comfrey RA-2](https://devstarbyte.github.io/ByteNOVA/ships.html#ship=comfrey_ra2), [Eyebright SV-4](https://devstarbyte.github.io/ByteNOVA/ships.html#ship=eyebright_sv4) |
| [Skerrow Speedworks](Assets/Branding/Manufacturers/skerrow/README.md): racing and fast couriers | [Squall SR-1](https://devstarbyte.github.io/ByteNOVA/ships.html#ship=squall_sr1), [Courant SC-2](https://devstarbyte.github.io/ByteNOVA/ships.html#ship=courant_sc2) |
| [Redwake Breakers](Assets/Branding/Manufacturers/redwake/README.md): pirate raiders and rebuilt prize hulls | [Mako](https://devstarbyte.github.io/ByteNOVA/ships.html#ship=redwake_mako), [Lamprey](https://devstarbyte.github.io/ByteNOVA/ships.html#ship=redwake_lamprey), [Barracuda](https://devstarbyte.github.io/ByteNOVA/ships.html#ship=redwake_barracuda) |
| [Thel Hivewrights](Assets/Branding/Manufacturers/thel/README.md): living bio-ships | [Nym](https://devstarbyte.github.io/ByteNOVA/ships.html#ship=thel_nym), [Vesh](https://devstarbyte.github.io/ByteNOVA/ships.html#ship=thel_vesh), [Orru](https://devstarbyte.github.io/ByteNOVA/ships.html#ship=thel_orru) |

## Run it

- Godot 4.8 **Mono** (`godot-mono`), the version this project is developed and tested with
- .NET SDK 10 or newer (`Godot.NET.Sdk/4.8.0` targets `net10.0`)

```bash
godot-mono --path . --import      # first time only
godot-mono --path .               # play
godot-mono --path . -e            # open the editor
```

`./Tools/build_release.sh` exports Linux and Windows release builds into `build/` (it needs the Godot 4.8 Mono export
templates).

<details>
<summary><strong>How to play</strong></summary>

The game shows the controls in its own panel (F1 toggles it). Esc releases the mouse.

**On foot**

- WASD walk, Shift run, Space jump, mouse look
- F interact: look at the pilot seat and press F to sit
- Left mouse fires the held weapon (hold for automatic weapons, click for semi-automatic); R reloads a physical weapon
- 1–5 select physical weapons (sidearm, SMG, carbine, shotgun, LMG); 6–9 and 0 select electric weapons (arc pistol, repeater, carbine, Tesla coil, Nova lance); mouse wheel cycles weapons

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
- You can land on every planet and moon: Ores, Veyra, Tull and the gas giant Aurax each have a surface site with a landing pad, a walkable base, a trade terminal and open terrain round it (hills, rocks and a raised horizon to hide the edge), and each makes different goods (Ores Minehead smelts ore, Veyra Downs grows food, Tull Cryoworks makes propellant, Aurax Cloud Deck condenses propellant and water)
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

</details>

<details>
<summary><strong>Build, test and debug</strong></summary>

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
godot-mono --path . -- --site=aurax                   # start landed on a planet site's pad on foot (ores, veyra, tull or aurax)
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

</details>

<details>
<summary><strong>Make the trailer and the website</strong></summary>

**Trailer.** When a ship or a station changes, rebuild the trailer with `Tools/make_trailer.sh`. It renders from the real game scenes in full HD (1920 x 1080) by default and writes the MP4, poster and GIF preview into `Trailer/` for the YouTube upload. The build has camera moves and hard cuts, post camera push/shake, story cards and a procedural soundtrack with sound effects (TD-116). The `Trailer/` folder is local only and is not tracked in git; the website plays the trailer from YouTube.

```bash
Tools/make_trailer.sh                # render the shots, capture the battle, station interior, planet landing sites and on-foot shot, then build the full HD MP4, poster and GIF preview (needs a display, Python with numpy and Pillow, ffmpeg)
Tools/make_trailer.sh --build-only   # reuse the frames in /tmp/trailer_frames and only build the video, poster and GIF
Tools/make_trailer.sh --help         # options and environment variables
```

`Tools/make_trailer.sh --help` lists the options. `WIDTH` and `HEIGHT` select the resolution (`1920x1080` default,
`2560x1440`, `3840x2160`), `TRAILER_LOOK=0` turns the cinematic finish off, and `--help` also shows the single-shot
preview commands in the script header and in TD-107 to TD-116.

**Website.** **https://devstarbyte.github.io/ByteNOVA/** hosts the project site (GitHub Pages, served from the `docs/`
folder on `master`). The site is generated, not hand-written: `Tools/build_site.py` reads `Data/Ships`,
`Data/Components`, the economy file, the brand renders and the trailer, and writes `docs/` (templates in `Tools/site/`).
The trailer player embeds the YouTube video (`C-FHPcR_mXs`, the default in `Tools/build_site.py`; override it with
`TRAILER_YT_ID` or a local `Trailer/youtube.txt`); the MP4 never goes into the site or the repository.

```bash
python3 Tools/build_site.py          # rebuild docs/ from the ship data, components, renders, stills and the YouTube trailer id (needs Pillow and ffmpeg)
```

Preview locally: `python3 -m http.server 8765 --directory docs`, then open http://localhost:8765/. To publish, set
Settings → Pages → Build and deployment to **Deploy from a branch**, branch `master`, folder `/docs`. There is also a
workflow (`.github/workflows/pages.yml`) for the **GitHub Actions** source; it needs `.github/` to be tracked by git.
See TD-110 in [TECHNICAL_DECISIONS.md](Documentation/TECHNICAL_DECISIONS.md).

</details>

<details>
<summary><strong>Co-op over Steam</strong></summary>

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

</details>

<details>
<summary><strong>Assets</strong></summary>

Textures are CC0 from ambientCG (`Assets/Textures/SOURCES.md`). A local library is kept outside the repo:
`cd ~/Develop/assets/ambientcg-downloader && ACG_ONLY='^(MetalPlates|Rock)\\d' .venv/bin/python main.py` fetches only the named
families (the `ACG_ONLY` filter is a local addition; without it the script downloads all ~49 GB at 1K). Copy only the
maps a material needs into `Assets/Textures/<Id>/`; set mipmaps on, and normal maps as normal maps, in their `.import`.

</details>

## Documentation

| Document | Contents |
|---|---|
| [GAME_DESIGN_DOCUMENT](Documentation/GAME_DESIGN_DOCUMENT.md) | Vision, pillars, gameplay systems |
| [PROJECT_ARCHITECTURE](Documentation/PROJECT_ARCHITECTURE.md) | Layers, folders, data flow |
| [DEVELOPMENT_ROADMAP](Documentation/DEVELOPMENT_ROADMAP.md) | Phases 1–11 and deliverables |
| [TECHNICAL_DECISIONS](Documentation/TECHNICAL_DECISIONS.md) | Decision log with trade-offs |
| [SYSTEM_STATUS](Documentation/SYSTEM_STATUS.md) | What actually works today; session hand-off |
| [Ship manufacturers](Documentation/SHIP_MANUFACTURERS.md) | The 21 ships, their yards and lore |
| [Website](docs/index.html) | Generated project site (source: `Tools/build_site.py`, `Tools/site/`) published with GitHub Pages |
