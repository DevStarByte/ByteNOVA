# Ship manufacturers: how to add a brand and its ships

Every ship in ByteNOVA is built by a fictional manufacturer with its own design language, as car makers have.
Names, logos and shapes are our own: nothing copied from Star Citizen, other games, films or real companies.

| Manufacturer | Niche | Ships |
|---|---|---|
| Halden Orbital Works | sturdy general-purpose working ships | Kestrel Mk I, Petrel GS-1 |
| Tarnholt Heavy Works | heavy haulage and mining | Drover H-96, Auger M-80 |
| Averline Coachworks | elegant touring and exploration | Solenne; Longmere (in work) |
| Isenmark Arsenal | military | IM-7 Ravelin, IM-21 Barbican |
| Ruddock Yard | cheap, rugged frontier craft | Tinker, Bollard |
| Celandine Institute | science and medical | Comfrey RA-2, Eyebright SV-4 |
| Skerrow Speedworks | racing and fast couriers | Squall SR-1, Courant SC-2 |

## A brand has
- A name, a two-sentence history in the Halden system, a palette (hull, armour, accent, interior), and three shape rules
  you can recognise in silhouette from 500 m (Halden: boxy pressure hull, wrap-on armour, exposed engine drums).
- `Assets/Branding/Manufacturers/<brand>/`: its logo (`logo.svg`, and `logo.png` 1024 x 1024 with transparency) and a `README.md`
  in its own voice: history, design, palette, logo use, line-up with pictures. The logo is painted on its ships.
- Painted markings: brand name, model, registry. Interior style follows the brand too.

- Displays (optional): `CockpitMfd` has `Tint`, `Background`, `Bezel` and `Typeface`; `CanopyHud` has `Tint` and `Bezel`; `CabinLighting`
  has `Normal`. Set them in the ship's generator. Amber and red stay reserved for warnings, so don't pick a tint near them.
- Special features (optional): something only your ship has. Your own scripts go in `Gameplay/Ships/Brands/<Brand>/`; shared C# stays
  untouched. In-world only (no screen overlay), physically plausible, and safe in co-op: a feature that changes game state (cargo,
  damage, motion, credits) needs the lead's OK on a short plan first.

- Sounds: a gun of your own needs its own sound, `Assets/Audio/Guns/<weapon id>.wav` (mono, 16-bit, 44.1 kHz, under 0.5 s, first sample
  loud; heard through the hull, so more thump than crack). Synthesise it with your own script.
- Voice (premium brands only): `Assets/Audio/Startup/<ship id>.wav`, one short line the ship speaks when its systems start. Voices:
  `~/Develop/assets/tts` (Piper, offline, trained on public-domain recordings). Never imitate a real person or another game's ship.

## A ship is these files (one brand never edits another's)
- `Data/Ships/<id>.json`: same format as `petrel_gs1.json` / `kestrel_mk1.json` (cabin zones, doors, airlocks, seats, components, thrusters).
  Mass, thrust, heat, power and size must be plausible: metres, kilograms, newtons. File name = `id`.
- `Data/Components/<brand>.json` (optional): own drives, guns, reactors, only if the existing ones don't fit.
- `Tools/<brand>_<ship>.py` -> `Scenes/Ships/<Ship>.tscn`: a generator, never a hand-edited scene. Model: `Tools/petrel_scene.py`.
- `Assets/Models/<ship>/*.obj`: shaped hull parts from `Tools/meshes.py` (lofts, chamfers). Materials: `Tools/surfaces.py`.

## Rules
- Walkable: pilot seat, real interior, a real cycling airlock (no teleport exits), access panels reaching every component.
  Copy the script nodes from the Petrel (ShipController, ShipInterior `Hull`, PilotSeat, CockpitMfd, RepairPanel, CabinLighting,
  Airlock, AirlockPanel, Door, CabinBreaches, CabinFires, ExtinguisherStation, CargoAccess/FleetConsole where they fit).
- Every MeshInstance3D under `Hull` becomes a walking collider (use boxes and cylinders there: floors, walls, furniture).
  The visible shell and small detail go under a sibling Node3D `Fittings` (no colliders). Repeated parts: MultiMeshInstance3D.
  Keep doors, walkways (1.9 m headroom), hatches, canopy view, guns and thrusters clear.
- Must fit the hangar: mouth 50 m wide, 18 m high; pad 16 x 18 m. Up to about 40 m long, 24 m wide, 10 m high.
- Budget per ship: 350 draw calls, 200k triangles. Few small lights without shadows; one ReflectionProbe per main room.
- Ceiling strips follow the alarm light per ship only if both `strip_mat` and every BoxMesh using it have
  `resource_local_to_scene = true` (see `box()` in `Tools/petrel_scene.py`); without it one ship's alarm lights them all, or none.
- `Door` and `Airlock` take a `PanelMaterial` (a sub-resource from `surfaces.params()`), so hatches match the brand's paint.
- No HUD: information only on displays in the world.
- Do not edit `Scenes/Main.tscn`, `Data/Economy`, C#, `surface.gdshader`, `surfaces.py`, `meshes.py`, `Program.cs` or this table:
  the lead session registers ships (world, shipyard, docs) at merge. Need something there? Ask the lead.

## Registering a ship (lead session, at merge)
- `Scenes/Main.tscn`: an instance `Player<Ship>` parked far below the origin, and its path in `ShipSwap.Hulls`.
- `Data/Economy/halden_economy.json`: a `shipyard` offer with its price; then `python3 Tools/highport_scene.py` adds its showroom screen
  (it shows `Assets/Branding/Manufacturers/<first word of the maker's name, lower case>/logo.png`).

## Check before handing over
- `python3 Tools/<brand>_<ship>.py` has a self-check that no exterior part cuts into a cabin zone (as the Petrel's).
- `dotnet build ByteNOVA.csproj` has 0 warnings; `dotnet run --project Tests/ByteNOVA.Tests` passes (it picks up every file in Data/Ships).
- After new .obj files: `godot-mono --headless --path . --import`, then look at it: `Tools/preview.gd` (usage in the file). Front, rear, close,
  every room. Iterate at least three times on what you see: boxy silhouette, z-fighting, floating parts, light leaks, black rooms.
