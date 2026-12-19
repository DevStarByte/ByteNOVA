using ByteNOVA.Gameplay.Ships;
using ByteNOVA.Simulation.Flight;
using Godot;
using NVector3 = System.Numerics.Vector3;

namespace ByteNOVA.Gameplay.Combat;

/// <summary>
/// Target-drone autopilot: flies a slow, wide circle through its own flight computer (same physics as any ship).
/// When destroyed it goes dark and respawns repaired at its start point after <see cref="RespawnSeconds"/>.
/// </summary>
public partial class DroneBrain : Node
{
    [Export] public ShipController Ship { get; set; } = null!;
    [Export(PropertyHint.Range, "-1,1")] public float Throttle { get; set; } = -0.5f;   // -Z is forward
    [Export(PropertyHint.Range, "-1,1")] public float YawRate { get; set; } = 0.25f;
    [Export] public float RespawnSeconds { get; set; } = 8f;

    Transform3D _spawn;
    double _deadFor;

    public override void _Ready() => _spawn = Ship.GlobalTransform;

    public override void _PhysicsProcess(double delta)
    {
        if (!Ship.State.Destroyed)
        {
            Ship.Command = new FlightCommand(new NVector3(0f, 0f, Throttle), new NVector3(0f, YawRate, 0f));
            return;
        }

        if (Ship.Visible)
        {
            Ship.Visible = false;
            Ship.Command = default;
            _deadFor = 0;
        }
        _deadFor += delta;
        if (_deadFor < RespawnSeconds) return;

        Ship.State.RepairAll();
        Ship.GlobalTransform = _spawn;
        Ship.LinearVelocity = Vector3.Zero;
        Ship.AngularVelocity = Vector3.Zero;
        Ship.ResetPhysicsInterpolation();
        Ship.Visible = true;
    }
}
