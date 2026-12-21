using ByteNOVA.Gameplay.Ships;
using ByteNOVA.Networking.Replication;
using Godot;

namespace ByteNOVA.Presentation.HUD;

/// <summary>A co-op client's HUD (TD-077): the shared ship's state as the host reports it, and the crew's controls.</summary>
public partial class CrewHud : Control
{
    public NetSync Sync { get; set; } = null!;
    public ShipController Ship { get; set; } = null!;

    static readonly Color Primary = new(0.55f, 0.9f, 1f, 0.95f);
    static readonly Color Warn = new(1f, 0.68f, 0.25f, 0.95f);
    readonly Font _font = new SystemFont { FontNames = new[] { "JetBrains Mono", "DejaVu Sans Mono", "Liberation Mono", "monospace" } };

    public override void _Ready()
    {
        SetAnchorsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;
    }

    public override void _Process(double delta) => QueueRedraw();

    public override void _Draw()
    {
        var snap = Sync.Latest;
        var lines = new System.Collections.Generic.List<(string, Color)>();
        if (snap == null) lines.Add(("CO-OP  WAITING FOR THE HOST'S SHIP...", Warn));
        else
        {
            var s = Ship.State;
            float speed = new Vector3(snap.Velocity[0], snap.Velocity[1], snap.Velocity[2]).Length();
            lines.Add(($"CO-OP CREW  {Networking.NetSession.Current?.Transport.Status}", Primary));
            lines.Add(($"SHIP      {s.Definition.Id.ToUpperInvariant()}  MODE {s.Mode.ToString().ToUpperInvariant()}  {(snap.Docked ? "DOCKED" : $"SPEED {speed:F1} m/s")}", Primary));
            lines.Add(($"HULL      {s.HullHealth * 100f:F0} %   SHIELD {s.ShieldCharge:F0}   TEMP {s.Thermal.Temperature:F0} K", s.HullHealth < 0.5f ? Warn : Primary));
            lines.Add(($"POWER     {s.Power.Delivered / 1e6f:F2} MW of {s.Power.Supply / 1e6f:F2} MW   PROPELLANT {s.Propellant:F0} kg", s.Power.Satisfaction < 0.999f ? Warn : Primary));
            if (s.Atmosphere is { } air)
            {
                var text = "CABIN    ";
                foreach (var z in air.Zones) text += $" {z.Name.ToUpperInvariant()} {z.PressurePa / 1000f:F0} kPa";
                lines.Add((text, air.PressurePa < 90_000f ? Warn : Primary));
            }
            if (Sync.OwnCrewLocal == null) lines.Add(("BOARDING...", Warn));
        }
        lines.Add(("WASD WALK  SPACE JUMP  F DOOR  ESC MENU  (THE HOST FLIES; YOU ARE CREW)", new Color(Primary, 0.5f)));
        float y = 40f;
        foreach (var (text, color) in lines) { DrawString(_font, new Vector2(24, y), text, fontSize: 16, modulate: color); y += 22f; }
    }
}
