# ByteNOVA — System Status

Last updated: 2026-12-19 · Phases 1–2 complete · Godot 4.8.stable.mono · .NET SDK 11.0.100 (project targets net10.0)

Read this first when resuming work in a new session. Nothing is committed yet (branch `master` has no commits).

## Vision correction applied (first-person only)

| Step 1 item | Conflict | Resolution |
|---|---|---|
| `ShipCameraRig` chase camera, V toggle, orbit, zoom | Third-person view | Deleted with its input actions (TD-012) |
| Cockpit `Camera3D` bolted to the ship | Disembodied camera, no pilot body | Replaced by `PlayerEyes`, placed by `PlayerCharacter` |
| Solid box hull with canopy | No interior | Walkable shell: deck, walls, ceiling, bulkhead, console, window, pilot seat |
| Flight input always active | Flyable with nobody in the seat | Controls only while seated (TD-015) |
| `ShipFlightSpec` flat thrust numbers | Not modular | Replaced by component model; 6-DoF/assist math kept in `FlightComputer` (TD-016) |
| Screen-space HUD | Acceptable as helmet HUD | Kept; ship status also on the diegetic console display |

No ProjectNova naming exists in the repo; nothing to migrate.

## Works (verified)

| System | Verified by |
|---|---|
| Build: 0 warnings, 0 errors | `dotnet build ByteNOVA.csproj` |
| Data: ship + 8 component types from JSON, validation errors name file and field | tests (5) |
| Flight model: assist hold/stop, decoupled coasting, pitch-rate hold, propellant/mass | tests (5) |
| Invariants over 2000 random commands/states: limits respected, no NaN, propellant monotonic | tests (3) |
| Power: idle/full-burn supply, reactor damage → brownout → less thrust, no reactor → no thrust | tests (5) |
| Thermal: idle balance, full burn below max, radiator loss → overheat → component damage | tests (5) |
| Damage: shields first, overflow to hull + component, engine/RCS/sensor degradation, regen, destruction, repair | tests (10) |
| Ship flies under Godot physics with the component model (same figures as Step 1); power/heat simulated in-engine | smoke test |
| Player stays inside the cabin through a 3 g burn | smoke test |
| On-foot "Sit in pilot seat" prompt; diegetic console status display | rendered frames (temporary placement hook, removed) |

## Not verified

- **No human play-test.** Walking, sitting/standing, seated free look, F8/F9 damage keys and flight feel with damage have not
  been tried with real input. Do this first.
- Windows build/export (no export presets). `*.json` must go into the export include filter when presets are added.

## Known limitations

- Uniform brownout (no power priorities); one tick power lag at transitions.
- One lumped heat model; no compartments, coolant or per-component temperatures.
- Damage has no hit locations yet (debug key picks a random component); hull integrity has no effect besides destruction.
- Cargo and hardpoints carry data and integrity only (no cargo items, no weapons yet).
- Rotational inertial effects not felt by the walking character; single walkable ship; no doors/EVA.
- Asteroids/planet without collisions; no floating origin.
- `.github/` holds a release workflow copied from another project (Bytebloom/ByteRPG) that would fail here. Untouched; decide whether to adapt or remove.

## Next milestone: Phase 3 (combat foundation), awaiting review

1. Play-test Phase 2.
2. Power distribution console (priorities) + weapon capacitor.
3. First ballistic weapon on a hardpoint; projectile simulation and hit detection against hull sections → components.
4. Target drone / simple hostile AI; sensor contacts and lock.
5. First save/load slice for `ShipState`.

## Commands

```bash
dotnet build ByteNOVA.csproj
dotnet run --project Tests/ByteNOVA.Tests
godot-mono --headless --path . --import
godot-mono --headless --path . -- --smoke-test
godot-mono --path . --write-movie /tmp/frames/f.png --fixed-fps 30 --quit-after 60   # visual check
```
