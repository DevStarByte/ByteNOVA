# ByteNOVA — System Status

Last updated: 2026-12-19 · Phases 1–2 complete, Phase 3 (combat) first slice done · Godot 4.8.stable.mono · .NET SDK 11.0.100 (targets net10.0)

Read this first when resuming work in a new session.

## Git

- `6f8b5fa` initial commit (Steps 1–2), `f1be2b4` degenerate-tick guards. Step 3 is **uncommitted** in the working tree, awaiting review.
- `.github/` (release pipeline copied from another project) is excluded via `.git/info/exclude`; files left on disk (TD-027).

## Works (verified)

| System | Verified by |
|---|---|
| Build: 0 warnings, 0 errors | `dotnet build ByteNOVA.csproj` |
| Data, flight model, invariants, degenerate ticks (dt 0/neg/NaN/∞, NaN commands) | unit tests |
| Power tiers: brownout serves essential + propulsion, sheds shields then sensors/weapons; damaged reactor throttles thrust; dead reactor stays dark (no oscillation) | unit tests |
| Capacitor: shot drain, empty stops fire, recharge at rated power | unit tests |
| Weapons: cooldown, ammo, damage slows refire, destroyed hardpoint stops gun, oversized weapon rejected, shot heat, gun convergence | unit tests |
| Projectiles: hit rotated box, surface hit point, no tunnelling at 1000 m/tick, lifetime, miss, owner exclusion, determinism, lead-point intercept | unit tests |
| Hit routing: wing/engine/nose sections → nearest component, outside → nearest section, hull always damaged, shields first | unit tests |
| Sensors/lock: range × signature, integrity-scaled range, cone selection, lock timing, hold/break rules | unit tests |
| Save v1: full round trip, identical re-serialisation, `.bak` on overwrite, no temp left, corrupt → backup, version/model/slot/NaN rejection | unit tests |
| Flight + walking inside the ship under Godot physics | smoke test |
| In-engine combat: lock the drone, fire, rounds damage it, ammo/capacitor spent, no self-hits | smoke test |
| Seated HUD lock bracket, range, target shield/hull readout | rendered frames |

Totals: 89 unit checks across 13 sections, 12 smoke checks.

## Playtest readiness review (done before Step 3)

- Seat exit: zeroes the flight command and trigger, restores flight assist on re-entry, resets the virtual stick. Standing up now resets physics interpolation (no streak).
- HUD redraws every frame; console display every 0.2 s.
- Every tick path guards dt ≤ 0, NaN and ∞; non-finite commands become zero; all divisions have validated non-zero denominators.

## Not verified

- **No human play-test.** Firing with the mouse, T lock, F5/F6 and the lead marker in real flight are untested by hand.
- Movie captures under the tiling window manager crop the HUD (the window is taller than the capture), so the telemetry panel isn't in the frames; the code path was confirmed by instrumentation.
- Windows build/export.

## Known limitations

- Ship save v1 does not include pose/velocity, projectiles or locks.
- Projectile sweep ignores target motion within a tick; tracers are not interpolated.
- Propulsion power sizing is conservative (assumes engines + RCS at full draw together).
- Drone is a slow circling target with no evasion or return fire; it respawns 8 s after destruction.
- No hit/explosion effects or audio; the destroyed drone simply disappears.
- Earlier limitations still apply: single walkable ship, no doors/EVA, no floating origin, placeholder art.

## Next (after review)

1. Play-test Step 3 by hand.
2. Physical power-distribution console (player-set priorities).
3. Hit/explosion effects and damage feedback inside the cockpit.
4. Drone that evades and shoots back; missiles/countermeasures.
5. Save v2 with pose/velocity once a universe save exists.

## Commands

```bash
dotnet build ByteNOVA.csproj
dotnet run --project Tests/ByteNOVA.Tests
godot-mono --headless --path . --import
godot-mono --headless --path . -- --smoke-test
godot-mono --path . --write-movie /tmp/frames/f.png --fixed-fps 30 --quit-after 60   # visual check
```
