using System;
using ByteNOVA.Gameplay.Combat;
using ByteNOVA.Gameplay.Ships;
using ByteNOVA.Simulation.Ships;
using Godot;

namespace ByteNOVA.Presentation.Cockpit;

/// <summary>
/// Shakes the player's view when their ship is hit (trauma model: impacts add trauma, shake ∝ trauma², trauma decays).
/// Runs after the player character has placed the eyes each frame and only adds a small rotation on top.
/// </summary>
public partial class CockpitShake : Node
{
    [Export] public CombatWorld Combat { get; set; } = null!;
    [Export] public ShipController Ship { get; set; } = null!;
    [Export] public Camera3D Eyes { get; set; } = null!;
    /// <summary>Peak rotation at full trauma, degrees (pitch, yaw, roll).</summary>
    [Export] public Vector3 MaxAngleDeg { get; set; } = new(1.4f, 1.4f, 2.2f);
    [Export] public float DecayPerSecond { get; set; } = 1.4f;

    float _trauma;
    float _time;

    public override void _Ready()
    {
        ProcessPriority = 100; // after PlayerCharacter (priority 0) positions the eyes
        Combat.ShipEventRaised += OnShipEvent;
    }

    public override void _ExitTree() => Combat.ShipEventRaised -= OnShipEvent;

    void OnShipEvent(ShipController ship, ShipEvent e)
    {
        if (ship != Ship) return;
        _trauma = MathF.Min(1f, _trauma + e.Kind switch
        {
            ShipEventKind.ShieldHit => e.Amount / 300f,
            ShipEventKind.ShieldsDown => 0.25f,
            ShipEventKind.HullHit => 0.15f + e.Amount / 80f,
            ShipEventKind.Destroyed => 1f,
            ShipEventKind.WeaponFired => 0.012f, // light recoil
            _ => 0f,
        });
    }

    public override void _Process(double delta)
    {
        _time += (float)delta;
        _trauma = MathF.Max(0f, _trauma - DecayPerSecond * (float)delta);
        if (_trauma <= 0f) return;
        float k = _trauma * _trauma * MathF.PI / 180f;
        var angles = new Vector3(
            MaxAngleDeg.X * k * Wobble(_time, 0f),
            MaxAngleDeg.Y * k * Wobble(_time, 1.7f),
            MaxAngleDeg.Z * k * Wobble(_time, 3.1f));
        Eyes.GlobalTransform *= new Transform3D(Basis.FromEuler(angles), Vector3.Zero);
    }

    /// <summary>Smooth pseudo-noise in [-1, 1] from incommensurate sines.</summary>
    static float Wobble(float t, float phase) =>
        (MathF.Sin(t * 37f + phase) + 0.6f * MathF.Sin(t * 61f + phase * 2.3f) + 0.3f * MathF.Sin(t * 89f + phase * 4.1f)) / 1.9f;
}
