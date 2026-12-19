using System;
using System.Linq;
using ByteNOVA.Gameplay.Player;
using ByteNOVA.Gameplay.Ships;
using ByteNOVA.Simulation.Flight;
using Godot;
using NVector3 = System.Numerics.Vector3;

namespace ByteNOVA.Core.Diagnostics;

/// <summary>
/// In-engine check that the ship flies under real Godot physics.
/// Run: godot-mono --headless -- --smoke-test   (exit code 0 = pass)
/// </summary>
public partial class FlightSmokeTest : Node
{
    ShipController _ship = null!;
    float _time;
    float _burnSpeed;
    bool _pass = true;
    ShipController? _drone;
    bool _lockChecked;
    readonly System.Collections.Generic.List<(ShipController Ship, Simulation.Ships.ShipEvent Event)> _events = new();
    Gameplay.Combat.CombatWorld _combat = null!;

    public override void _Ready()
    {
        _ship = GetNode<ShipController>("../PlayerShip");
        GetNode("../PlayerInput").ProcessMode = ProcessModeEnum.Disabled;
        _ship.FlightAssist = true; // nobody is seated, so the player character switched it off
        Engine.TimeScale = 4.0;
        ProcessPhysicsPriority = -1; // write the command before the ship consumes it
    }

    public override void _PhysicsProcess(double delta)
    {
        _time += (float)delta;
        if (_time < 2f)
        {
            _ship.Command = new FlightCommand(new NVector3(0, 0, -1), new NVector3(0.5f, 0, 0));
            return;
        }
        if (_burnSpeed == 0f)
        {
            _burnSpeed = -_ship.LocalVelocity.Z;
            Check(_burnSpeed > 40f, $"2 s forward burn reaches {_burnSpeed:F1} m/s forward");
            Check(_ship.LocalAngularVelocity.X > 0.3f, $"pitch command produces pitch rate {_ship.LocalAngularVelocity.X:F2} rad/s");
            float burned = _ship.State.Definition.PropellantCapacityKg - _ship.State.Propellant;
            Check(burned > 0f, $"propellant consumed ({burned:F2} kg)");
            Check(_ship.State.Power.Satisfaction == 1f && _ship.State.Thermal.HeatIn > 0f, $"power and heat simulated ({_ship.State.Power.Delivered / 1e6f:F2} MW, {_ship.State.Thermal.Temperature:F1} K)");
        }
        _ship.Command = default;
        if (_time < 14f) return;
        if (_drone == null)
        {
            Check(_ship.LinearVelocity.Length() < 0.5f, $"flight assist stops the ship (|v|={_ship.LinearVelocity.Length():F3} m/s)");
            Check(_ship.AngularVelocity.Length() < 0.01f, $"flight assist stops rotation (|w|={_ship.AngularVelocity.Length():F4} rad/s)");
            // The player stood in the cabin through a 3 g burn: they must still be inside the hull.
            var player = GetNode<PlayerCharacter>("../Player");
            var local = player.Interior.ToShipLocal(player.GlobalPosition);
            Check(Mathf.Abs(local.X) < 1.6f && local.Y > -1.0f && local.Y < 1.2f && local.Z > -6f && local.Z < 4.5f,
                  $"player stays inside the cabin during manoeuvres (ship-local {local})");
            StartCombat();
            return;
        }
        if (_time < 16.5f) return; // 2.5 s to complete the 2 s lock
        if (!_lockChecked)
        {
            _lockChecked = true;
            Check(_ship.State.Sensors.LockStatus == Simulation.Combat.LockStatus.Locked, "drone dead ahead gets locked within the lock time");
        }
        if (_time < 18f) { _combat.SetFiring(_ship, true); return; }

        _combat.SetFiring(_ship, false);
        var drone = _drone!.State;
        Check(drone.ShieldCharge < drone.ShieldCapacity || drone.HullIntegrity < drone.Definition.Hull.Integrity || drone.Destroyed,
              $"rounds reach the drone (shield {drone.ShieldCharge:F0}, hull {drone.HullHealth:P0})");
        Check(_ship.State.Weapons[0].Ammo < _ship.State.Weapons[0].Definition.AmmoCapacity && _ship.State.CapacitorCharge < _ship.State.CapacitorCapacity,
              "firing spends ammo and capacitor energy");
        Check(_ship.State.HullIntegrity == _ship.State.Definition.Hull.Integrity, "own rounds never hit the firing ship");

        int me = _combat.IdOf(_ship);
        int Count(ShipController ship, Simulation.Ships.ShipEventKind kind, bool byMe = false) =>
            _events.Count(x => x.Ship == ship && x.Event.Kind == kind && (!byMe || x.Event.SourceId == me));
        Check(Count(_ship, Simulation.Ships.ShipEventKind.LockStarted) == 1 && Count(_ship, Simulation.Ships.ShipEventKind.LockAcquired) == 1,
              "lock events reach presentation (started, acquired)");
        Check(Count(_ship, Simulation.Ships.ShipEventKind.WeaponFired) > 10, $"weapon-fired events reach presentation ({Count(_ship, Simulation.Ships.ShipEventKind.WeaponFired)})");
        int shieldHits = Count(_drone, Simulation.Ships.ShipEventKind.ShieldHit, byMe: true), hullHits = Count(_drone, Simulation.Ships.ShipEventKind.HullHit, byMe: true);
        Check(shieldHits > 0 && hullHits > 0, $"drone hit events are attributed to the player ({shieldHits} shield, {hullHits} hull)");
        Check(Count(_drone, Simulation.Ships.ShipEventKind.Destroyed) <= 1, $"Destroyed raised at most once ({Count(_drone, Simulation.Ships.ShipEventKind.Destroyed)})");
        Check(_drone.GetChildren().OfType<MeshInstance3D>().Any(m => m.MaterialOverride is ShaderMaterial),
              "shield ripple effect was built on the drone");
        GD.Print(_pass ? "SMOKE TEST PASSED" : "SMOKE TEST FAILED");
        GetTree().Quit(_pass ? 0 : 1);
        SetPhysicsProcess(false);
    }

    void StartCombat()
    {
        _combat = GetNode<Gameplay.Combat.CombatWorld>("../CombatWorld");
        _combat.ShipEventRaised += (ship, e) => _events.Add((ship, e));
        _drone = GetNode<ShipController>("../TargetDrone");
        _drone.GetNode("DroneBrain").ProcessMode = ProcessModeEnum.Disabled;
        _drone.Command = default;
        _drone.GlobalTransform = new Transform3D(Basis.Identity, _ship.GlobalTransform * new Vector3(0f, 0f, -400f));
        _drone.LinearVelocity = _ship.LinearVelocity;
        _drone.AngularVelocity = Vector3.Zero;
        _drone.ResetPhysicsInterpolation();
        _ship.State.UpdateSensors(_combat.IdOf(_ship), ToN(_ship.GlobalPosition), ToN(-_ship.GlobalBasis.Z),
            new[] { new Simulation.Combat.SensorTarget(_combat.IdOf(_drone), ToN(_drone.GlobalPosition), ToN(_drone.LinearVelocity), 1f) }, 0f);
        Check(_combat.BeginLock(_ship), "lock started on the drone");
    }

    static System.Numerics.Vector3 ToN(Vector3 v) => new(v.X, v.Y, v.Z);

    void Check(bool ok, string what)
    {
        GD.Print($"{(ok ? "PASS" : "FAIL")}  {what}");
        _pass &= ok;
    }
}
