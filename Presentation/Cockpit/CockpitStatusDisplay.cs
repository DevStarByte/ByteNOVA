using System.Text;
using ByteNOVA.Gameplay.Ships;
using ByteNOVA.Simulation.Ships;
using Godot;

namespace ByteNOVA.Presentation.Cockpit;

/// <summary>
/// Diegetic ship-status panel on the cockpit console: power, heat, shields, hull and each component's integrity.
/// Exists in the world (seen by looking at the console), read-only.
/// </summary>
public partial class CockpitStatusDisplay : Label3D
{
    [Export] public ShipController Ship { get; set; } = null!;
    [Export] public float RefreshInterval { get; set; } = 0.2f;

    static readonly Color Normal = new(0.55f, 0.9f, 1f);
    static readonly Color Alert = new(1f, 0.55f, 0.2f);
    readonly StringBuilder _text = new();
    double _sinceRefresh;

    public override void _Ready() =>
        Font = new SystemFont { FontNames = new[] { "JetBrains Mono", "DejaVu Sans Mono", "Liberation Mono", "monospace" } };

    public override void _Process(double delta)
    {
        _sinceRefresh += delta;
        if (_sinceRefresh < RefreshInterval || Ship.State == null) return;
        _sinceRefresh = 0;

        var s = Ship.State;
        bool alert = s.Power.Satisfaction < 1f || s.Thermal.Temperature > s.Definition.Hull.MaxTemperatureK * 0.9f;
        _text.Clear();
        _text.AppendLine($"PWR {s.Power.Delivered / 1e6f,4:F2}/{s.Power.Supply / 1e6f,4:F2} MW  {s.Power.Satisfaction,4:P0}");
        _text.AppendLine($"MODE {s.PowerMode.ToString().ToUpperInvariant()}  [1/2/3]");
        _text.AppendLine($"TMP {s.Thermal.Temperature,4:F0} K  MAX {s.Definition.Hull.MaxTemperatureK:F0}");
        _text.AppendLine($"SHD {s.ShieldCharge,4:F0}/{s.ShieldCapacity:F0}  HULL {s.HullHealth,4:P0}");
        foreach (var c in s.Components)
            _text.AppendLine($"{c.Slot.ToUpperInvariant(),-20}{(c.Destroyed ? "OFFLINE" : c.Health.ToString("P0")),8}");
        Text = _text.ToString();
        Modulate = alert || HasDamage(s) ? Alert : Normal;
    }

    static bool HasDamage(ShipState s)
    {
        foreach (var c in s.Components) if (c.Health < 1f) return true;
        return false;
    }
}
