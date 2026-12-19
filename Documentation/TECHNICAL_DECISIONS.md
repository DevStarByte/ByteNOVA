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
