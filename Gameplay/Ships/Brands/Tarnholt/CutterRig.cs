using System;
using ByteNOVA.Simulation.Ships;
using Godot;

namespace ByteNOVA.Gameplay.Ships.Brands.Tarnholt;

/// <summary>
/// Moves the Auger's cutter with the ship's real mining laser: the jaws open in Mining mode and bite while the beam cuts, their
/// rams follow, and the crusher's rolls turn under an amber light. Read-only. "Cutting" is read from the mode and the power
/// demand, which co-op clients are sent too, so everyone aboard sees the same.
/// </summary>
public partial class CutterRig : Node3D
{
    const double CheckS = 0.1;
    const float NearM = 300f, JawRadPerS = 0.3f, BiteRad = 0.16f, BiteHz = 0.35f, RollRadPerS = 1.6f, RollRadPerS2 = 0.8f;

    [Export] public ShipController Ship { get; set; } = null!;
    /// <summary>Per jaw: the claw (origin at its hinge), the ram's barrel (at its pin on the head) and its rod. Siblings, +Y out, +Z ahead.</summary>
    [Export] public Node3D[] Claws { get; set; } = Array.Empty<Node3D>();
    [Export] public Node3D[] Barrels { get; set; } = Array.Empty<Node3D>();
    [Export] public Node3D[] Rods { get; set; } = Array.Empty<Node3D>();
    /// <summary>The ram's eye on the claw, from the hinge.</summary>
    [Export] public Vector3 Eye { get; set; }
    /// <summary>How far the jaws turn in to close over the lens, rad.</summary>
    [Export] public float ClosedRad { get; set; } = 0.35f;
    /// <summary>Port roll, starboard roll: they turn inwards at the top.</summary>
    [Export] public Node3D[] Rolls { get; set; } = Array.Empty<Node3D>();
    [Export] public Light3D? CrusherLight { get; set; }

    static readonly Color Idle = new(0.85f, 0.93f, 1f), Running = new(1f, 0.55f, 0.15f);
    double _since;
    float _jaw = -1f, _roll, _bite;
    float _laserW = -1f;
    bool _open, _cutting, _near = true;

    /// <summary>How far the jaws are closed, rad, and how fast the rolls turn, rad/s (diagnostics).</summary>
    public float Jaw => _jaw;
    public float RollSpeed => _roll;

    public override void _Ready() { Pose(ClosedRad); Light(); }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        _since += delta;
        if (_since >= CheckS) { _since = 0; Look(); }
        if (!_near) return;

        _bite = _cutting && _open ? _bite + dt * BiteHz * Mathf.Tau : 0f;
        float target = !_open ? ClosedRad : BiteRad * 0.5f * (1f - Mathf.Cos(_bite));
        float jaw = Mathf.MoveToward(_jaw, target, JawRadPerS * dt);
        if (jaw != _jaw) Pose(jaw);

        bool turned = _roll > 0f;
        _roll = Mathf.MoveToward(_roll, _cutting ? RollRadPerS : 0f, RollRadPerS2 * dt);
        if (_roll > 0f)
            for (int i = 0; i < Rolls.Length; i++) Rolls[i].RotateZ((i == 0 ? -_roll : _roll) * dt);
        if (turned != _roll > 0f) Light();
    }

    void Look()
    {
        if (Ship.State is not { } state) return;
        _near = GetViewport().GetCamera3D() is { } camera && camera.GlobalPosition.DistanceSquaredTo(GlobalPosition) < NearM * NearM;
        if (!_near) return;
        if (_laserW < 0f) _laserW = state.MiningLaser?.PowerDrawW ?? 0f;
        bool power = state.Power.Supply > 0f && !state.Destroyed;
        if (power) _open = state.Mode == ShipMode.Mining; // without power the jaws stay where they are
        _cutting = power && state.Mode == ShipMode.Mining && _laserW > 0f && state.Power.TierDemand(PowerTier.Systems) >= _laserW;
    }

    void Pose(float jaw)
    {
        _jaw = jaw;
        for (int i = 0; i < Claws.Length; i++)
        {
            Claws[i].Rotation = new Vector3(jaw, 0f, 0f);
            var eye = Claws[i].Position + Eye.Rotated(Vector3.Right, jaw);
            var along = eye - Barrels[i].Position;
            var aim = new Vector3(Mathf.Atan2(-along.Y, along.Z), 0f, 0f);
            Barrels[i].Rotation = aim;
            Rods[i].Position = eye;
            Rods[i].Rotation = aim;
        }
    }

    void Light()
    {
        if (CrusherLight == null) return;
        CrusherLight.LightColor = _roll > 0f ? Running : Idle;
        CrusherLight.LightEnergy = _roll > 0f ? 1.8f : 0.7f;
    }
}
