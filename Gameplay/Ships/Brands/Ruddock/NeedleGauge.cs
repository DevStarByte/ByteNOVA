using Godot;

namespace ByteNOVA.Gameplay.Ships.Brands.Ruddock;

/// <summary>
/// The needle of a Ruddock steam gauge: a real reading of the ship it is bolted to, on a dial that sweeps 270° clockwise
/// from lower left. Read-only, so it shows the same on a co-op client. It rests unless a camera is close.
/// </summary>
public partial class NeedleGauge : Node3D
{
    public enum Reading { Fuel, Air, Heat, Charge, Hold }

    [Export] public ShipController Ship { get; set; } = null!;
    [Export] public Reading Reads { get; set; }

    const float SweepRad = 1.5f * Mathf.Pi, ReadEveryS = 0.2f, NearM = 6f, ColdK = 250f;

    Node3D _needle = null!;
    float _shown, _target;
    double _sinceRead;

    public override void _Ready()
    {
        _needle = new Node3D();
        _needle.AddChild(new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(0.004f, 0.046f, 0.002f) },
            Position = new Vector3(0f, 0.014f, 0.025f),
            MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.05f, 0.04f, 0.035f), Roughness = 0.6f },
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        });
        AddChild(_needle);
        Turn();
    }

    public override void _Process(double delta)
    {
        _sinceRead += delta;
        if (_sinceRead >= ReadEveryS)
        {
            _sinceRead = 0;
            if (Ship.State != null && GetViewport().GetCamera3D() is { } camera && camera.GlobalPosition.DistanceSquaredTo(GlobalPosition) < NearM * NearM) _target = Read();
        }
        if (Mathf.Abs(_target - _shown) < 0.001f) return;
        _shown = Mathf.Lerp(_shown, _target, 1f - Mathf.Exp(-4f * (float)delta)); // a damped needle, not a digital jump
        Turn();
    }

    void Turn() => _needle.Rotation = new Vector3(0f, 0f, SweepRad * (0.5f - _shown));

    /// <summary>0 (lower left) to 1 (lower right).</summary>
    float Read()
    {
        var s = Ship.State;
        float value = Reads switch
        {
            Reading.Fuel => s.Propellant / s.Definition.PropellantCapacityKg,
            Reading.Air => (s.Atmosphere?.PressurePa ?? 0f) / (1.5f * Simulation.Ships.CabinAtmosphere.NominalPressurePa), // normal pressure sits at two thirds
            Reading.Heat => (s.Thermal.Temperature - ColdK) / (s.Definition.Hull.MaxTemperatureK - ColdK),
            Reading.Charge => s.CapacitorCharge / s.CapacitorCapacity,
            _ => (float)(s.Cargo.UsedM3 / s.Cargo.CapacityM3),
        };
        return float.IsFinite(value) ? Mathf.Clamp(value, 0f, 1f) : 0f;
    }
}
