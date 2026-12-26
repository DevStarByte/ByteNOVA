using ByteNOVA.Gameplay.Ships;
using ByteNOVA.Simulation.Ships;
using Godot;

namespace ByteNOVA.Presentation.Cockpit;

/// <summary>
/// The cabin light shows the ship's condition without a screen: steady warm light normally, flicker in a brownout,
/// pulsing red emergency light on a breach, low cabin pressure or a critical hull, dim red when there is no power,
/// and a hard red strobe when the ship should be abandoned (TD-083).
/// </summary>
public partial class CabinLighting : OmniLight3D
{
    [Export] public ShipController Ship { get; set; } = null!;
    /// <summary>The cabin's ceiling light strips: they glow with this light's colour and strength.</summary>
    [Export] public StandardMaterial3D? Strips { get; set; }

    /// <summary>The cabin light in normal running; alarms are red in every ship.</summary>
    [Export] public Color Normal { get; set; } = new(1f, 0.9f, 0.78f);

    static readonly Color Emergency = new(1f, 0.12f, 0.08f);
    float _baseEnergy;
    float _time;
    uint _noise = 0x2545F491u;

    public override void _Ready() => _baseEnergy = LightEnergy;

    public override void _Process(double delta)
    {
        var s = Ship.State;
        if (s == null) return;
        _time += (float)delta;
        bool noPower = s.Power.Supply <= 0f;
        bool alert = s.Destroyed || s.HullHealth < 0.5f || s.Fires?.Fires.Count > 0 ||
                     s.Atmosphere is { } air && (air.Breaches.Count > 0 || air.PressurePa < 0.9f * CabinAtmosphere.NominalPressurePa);
        if (Simulation.Crew.Evacuation.Doomed(s) != null && !noPower)
        {
            LightColor = Emergency; // abandon ship: on/off strobe, unmistakable from the pulsing alert
            LightEnergy = _baseEnergy * (Mathf.PosMod(_time * 2.5f, 1f) < 0.5f ? 1.2f : 0.05f);
        }
        else if (noPower)
        {
            LightColor = Emergency;
            LightEnergy = _baseEnergy * 0.25f; // battery-backed emergency strip
        }
        else if (alert)
        {
            LightColor = Emergency;
            LightEnergy = _baseEnergy * (0.55f + 0.45f * Mathf.Sin(_time * Mathf.Tau * 0.8f));
        }
        else
        {
            LightColor = Normal;
            LightEnergy = _baseEnergy;
        }
        if (s.Brownout && !noPower && Next() < 0.25f) LightEnergy *= 0.3f + 0.5f * Next(); // unsteady supply
        if (Strips != null)
        {
            Strips.Emission = LightColor;
            Strips.EmissionEnergyMultiplier = 2f * LightEnergy / _baseEnergy;
        }
    }

    float Next()
    {
        _noise ^= _noise << 13; _noise ^= _noise >> 17; _noise ^= _noise << 5;
        return (_noise & 0xFFFFFF) / (float)0x1000000;
    }
}
