using ByteNOVA.Gameplay.Ships;
using Godot;

namespace ByteNOVA.Core.Diagnostics;

/// <summary>
/// Debug builds only: F8 hits a random component (shields absorb first), F9 repairs everything.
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
            var target = Ship.State.Components[_rng.RandiRange(0, Ship.State.Components.Count - 1)];
            Ship.State.ApplyDamage(HitDamage, target);
            GD.Print($"[debug] hit {target.Slot} for {HitDamage}: health {target.Health:P0}, shields {Ship.State.ShieldCharge:F0}");
        }
        else if (e.IsActionPressed("debug_repair"))
        {
            Ship.State.RepairAll();
            GD.Print("[debug] ship repaired");
        }
    }
}
