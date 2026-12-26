using System;
using ByteNOVA.Gameplay.Player;
using ByteNOVA.Networking;
using ByteNOVA.Networking.Replication;
using ByteNOVA.Presentation.Cockpit;
using ByteNOVA.Presentation.Diegetic;
using ByteNOVA.Simulation.Ships;
using Godot;

namespace ByteNOVA.Gameplay.Ships.Brands.Celandine;

/// <summary>
/// The Comfrey's trauma monitor: reads the suit of whoever is at the table (oxygen left, time without oxygen) and the air of
/// the compartment. It shows only what the simulation has, and treats nobody.
/// shortcut: a co-op client knows only its own suit, so it can't read a crewmate's; replicate suit data to lift it.
/// </summary>
public partial class VitalsMonitor : WorldScreen
{
    [Export] public ShipController Ship { get; set; } = null!;
    [Export] public Color Tint { get; set; } = Primary;
    [Export] public Color Background { get; set; } = new(0.01f, 0.03f, 0.05f);
    /// <summary>The table, on the deck in the ship's frame, and how close to it someone counts as the patient.</summary>
    [Export] public Vector3 Table { get; set; }
    [Export] public float ReachM { get; set; } = 1.2f;

    public override void _Ready()
    {
        Paint = Draw;
        base._Ready();
    }

    PlayerCharacter? Patient()
    {
        PlayerCharacter? best = null;
        float nearest = ReachM;
        foreach (var node in GetTree().GetNodesInGroup(PlayerCharacter.Group))
        {
            if (node is not PlayerCharacter { State: PlayerCharacter.Mode.OnFoot } p || p.Interior?.Host != Ship) continue;
            var at = p.Interior.ToShipLocal(p.GlobalPosition) - Table;
            float d = new Vector2(at.X, at.Z).Length();
            if (d < nearest) (best, nearest) = (p, d);
        }
        return best;
    }

    void Draw(MfdCanvas c)
    {
        var size = new Vector2(Resolution.X, Resolution.Y);
        var dim = new Color(Tint, 0.45f);
        c.DrawRect(new Rect2(Vector2.Zero, size), Background);
        c.DrawRect(new Rect2(new Vector2(4, 4), size - new Vector2(8, 8)), dim, filled: false, width: 2f);
        float split = size.X * 0.62f;
        c.DrawLine(new Vector2(split, 20), new Vector2(split, size.Y - 20), dim, 1f);

        if (Patient() is { } p)
        {
            Text(c, new Vector2(24, 44), p.Profile.Name.ToUpperInvariant(), Tint, 28);
            Text(c, new Vector2(24, 74), $"{p.Profile.HeightM:F2} m   {p.Profile.BodyMassKg:F0} kg", dim, 19);
            var suit = GetTree().CurrentScene?.GetNodeOrNull<PilotSuit>("PilotSuit");
            var oxygen = suit?.Player == p ? suit.Oxygen : RemotePlayer.Of(p)?.SuitAir?.Oxygen;
            if (oxygen == null) Text(c, new Vector2(24, 130), "NO SUIT LINK", dim, 24);
            else
            {
                float left = oxygen.CapacityS > 0f ? oxygen.RemainingS / oxygen.CapacityS : 0f, awake = 1f - oxygen.HypoxiaS / oxygen.ConsciousSeconds;
                Bar(c, 112, split, "SUIT O2", left, $"{oxygen.RemainingS / 60f:F0} min", left < 0.1f ? Danger : left < 0.25f ? Warn : Tint);
                Bar(c, 172, split, "CONSCIOUS", awake, $"{Mathf.Clamp(awake, 0f, 1f) * 100f:F0} %", awake < 0.5f ? Danger : awake < 1f ? Warn : Tint);
                Text(c, new Vector2(24, size.Y - 26), oxygen.HypoxiaS > 0f ? "HYPOXIA" : oxygen.OnSuitSupply ? "ON SUIT OXYGEN" : "BREATHING CABIN AIR",
                    oxygen.HypoxiaS > 0f ? Danger : oxygen.OnSuitSupply ? Warn : Tint, 22);
            }
        }
        else
        {
            Text(c, new Vector2(24, 44), "NO PATIENT", dim, 28);
            Text(c, new Vector2(24, 78), NetSession.IsClient ? "THIS SCREEN READS YOUR OWN SUIT ONLY" : "STAND AT THE TABLE", dim, 19);
        }

        if (Ship.State?.Atmosphere is not { } air) return;
        var zone = air.ZoneAt(new System.Numerics.Vector3(Table.X, Table.Y, Table.Z));
        float x = split + 22f, kPa = zone.PressurePa / 1000f, o2 = zone.OxygenPartialPressurePa / 1000f;
        Text(c, new Vector2(x, 44), "ROOM AIR", dim, 22);
        Text(c, new Vector2(x, 92), $"{kPa:F0} kPa", kPa < 50f ? Danger : kPa < 90f ? Warn : Tint, 28);
        Text(c, new Vector2(x, 136), $"O2 {o2:F1} kPa", zone.OxygenPartialPressurePa < CabinAtmosphere.HypoxicOxygenPa ? Danger : Tint, 24);
        bool smoke = zone.SmokeDensityKgPerM3 > CabinAtmosphere.SmokeLimitKgPerM3;
        Text(c, new Vector2(x, 180), smoke ? "SMOKE" : "CLEAR", smoke ? Danger : Tint, 24);
        Text(c, new Vector2(x, size.Y - 26), zone.Foul ? "DO NOT BREATHE" : "", Danger, 22);
    }

    static void Bar(MfdCanvas c, float y, float split, string label, float fraction, string value, Color color)
    {
        fraction = Math.Clamp(float.IsFinite(fraction) ? fraction : 0f, 0f, 1f);
        Text(c, new Vector2(24, y), label, color, 20);
        Text(c, new Vector2(split - 110, y), value, color, 20);
        c.DrawRect(new Rect2(24, y + 10, split - 48, 16), new Color(color, 0.15f));
        c.DrawRect(new Rect2(24, y + 10, (split - 48) * fraction, 16), color);
    }
}
