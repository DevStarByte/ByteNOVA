using System;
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

        Check(_ship.LinearVelocity.Length() < 0.5f, $"flight assist stops the ship (|v|={_ship.LinearVelocity.Length():F3} m/s)");
        Check(_ship.AngularVelocity.Length() < 0.01f, $"flight assist stops rotation (|w|={_ship.AngularVelocity.Length():F4} rad/s)");
        // The player stood in the cabin through a 3 g burn: they must still be inside the hull.
        var player = GetNode<PlayerCharacter>("../Player");
        var local = player.Interior.ToShipLocal(player.GlobalPosition);
        Check(Mathf.Abs(local.X) < 1.6f && local.Y > -1.0f && local.Y < 1.2f && local.Z > -6f && local.Z < 4.5f,
              $"player stays inside the cabin during manoeuvres (ship-local {local})");
        GD.Print(_pass ? "SMOKE TEST PASSED" : "SMOKE TEST FAILED");
        GetTree().Quit(_pass ? 0 : 1);
        SetPhysicsProcess(false);
    }

    void Check(bool ok, string what)
    {
        GD.Print($"{(ok ? "PASS" : "FAIL")}  {what}");
        _pass &= ok;
    }
}
