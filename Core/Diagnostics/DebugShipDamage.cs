using ByteNOVA.Gameplay.Ships;
using Godot;

namespace ByteNOVA.Core.Diagnostics;

/// <summary>
/// Debug builds only: F8 hits a random point on the hull (routed through hull sections, shields first), F9 repairs everything.
/// Lets damage consequences be play-tested before weapons exist.
/// </summary>
public partial class DebugShipDamage : Node
{
    [Export] public ShipController Ship { get; set; } = null!;
    [Export] public float HitDamage { get; set; } = 60f;

    readonly RandomNumberGenerator _rng = new();

    public override void _Ready()
    {
        if (!OS.IsDebugBuild()) QueueFree();
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (e.IsActionPressed("debug_damage"))
        {
            var hull = Ship.State.Definition.Hull;
            var point = new System.Numerics.Vector3(_rng.RandfRange(-0.5f, 0.5f) * hull.Width, _rng.RandfRange(-0.5f, 0.5f) * hull.Height,
                                                    _rng.RandfRange(-0.5f, 0.5f) * hull.Length);
            var target = Ship.State.ApplyHit(point, HitDamage);
            GD.Print($"[debug] hit at {point} → {target?.Slot ?? "structure"} ({target?.Health:P0}), shields {Ship.State.ShieldCharge:F0}, hull {Ship.State.HullHealth:P0}");
        }
        else if (e.IsActionPressed("debug_repair"))
        {
            Ship.State.RepairAll();
            GD.Print("[debug] ship repaired");
        }
    }
}
