using ByteNOVA.Gameplay.Ships;
using ByteNOVA.Simulation.Flight;
using Godot;

namespace ByteNOVA.Core.Diagnostics;

/// <summary>
/// Cinematic trailer flythrough (<c>--trailer[=seconds]</c>): flies the player's ship through a scripted sequence
/// of poses in world space (no combat, no respawns) so the game can be captured as a trailer. Quits when done.
/// </summary>
public partial class TrailerAutoplay : Node
{
    public float DurationS { get; init; } = 60f;

    ShipController _ship = null!;
    Camera3D _cam = null!;
    float _time;
    Vector3 _start;
    int _leg;
    float _legStart;
    readonly (Vector3 Offset, float Duration)[] _legs = new[]
    {
        (new Vector3(0f, 0f, -1500f), 8f),
        (new Vector3(1200f, 400f, -800f), 8f),
        (new Vector3(0f, 800f, 0f), 6f),
        (new Vector3(-1000f, 200f, 1000f), 8f),
        (new Vector3(0f, 0f, 0f), 6f),
    };

    public override void _Ready()
    {
        _ship = GetParent().GetNode<ShipController>("PlayerShip");
        _start = _ship.GlobalPosition;
        _legStart = 0f;
        // Use an external orbiting camera so the trailer shows the ship, not the first-person cockpit.
        _cam = new Camera3D { Fov = 45f, Near = 0.1f, Far = 100000f };
        AddChild(_cam);
        _cam.MakeCurrent();
        GD.Print($"TRAILER: cinematic flythrough for {DurationS:F0} s");
    }

    public override void _PhysicsProcess(double delta)
    {
        _time += (float)delta;
        if (_time >= DurationS) { GetTree().Quit(0); return; }

        while (_leg < _legs.Length && _time - _legStart >= _legs[_leg].Duration)
        {
            _legStart = _time;
            _leg++;
        }
        if (_leg >= _legs.Length) { GetTree().Quit(0); return; }

        var target = _start + _legs[_leg].Offset;
        var toTarget = target - _ship.GlobalPosition;
        if (toTarget.Length() < 30f) toTarget = Vector3.Forward * 10f;

        var dir = toTarget.Normalized();
        // Fly toward the target with a gentle climb; keep some forward speed.
        _ship.Command = new FlightCommand
        {
            Translation = new System.Numerics.Vector3(dir.X * 0.4f, dir.Y * 0.4f, -0.6f),
        };
        _ship.FlightAssist = true;

        // Orbit the camera around the ship for a cinematic exterior view.
        float angle = _time * 0.4f;
        var offset = new Vector3(Mathf.Cos(angle) * 60f, 25f, Mathf.Sin(angle) * 60f);
        _cam.GlobalPosition = _ship.GlobalPosition + offset;
        _cam.LookAt(_ship.GlobalPosition, Vector3.Up);
    }
}