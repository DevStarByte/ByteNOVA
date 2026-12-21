using ByteNOVA.Gameplay.Player;
using ByteNOVA.Gameplay.Ships;
using ByteNOVA.Simulation.Ships;
using Godot;

namespace ByteNOVA.Gameplay.Interaction;

/// <summary>A fire as seen from inside: flames sized by its intensity, and the spot to spray with the extinguisher (hold F).</summary>
public partial class FirePoint : Interactable
{
    public ShipController Ship { get; set; } = null!;
    public ShipFire Fire { get; set; } = null!;
    public ExtinguisherStation? Extinguisher { get; set; }

    CpuParticles3D _flames = null!;
    OmniLight3D _glow = null!;
    float _time;

    public override void _Ready()
    {
        _flames = new CpuParticles3D
        {
            Amount = 48,
            Lifetime = 0.6f,
            EmissionShape = CpuParticles3D.EmissionShapeEnum.Sphere,
            EmissionSphereRadius = 0.15f,
            Direction = Vector3.Up,
            Spread = 15f,
            Gravity = new Vector3(0f, 1.5f, 0f), // hot gas rises (with deck gravity; in zero g it would ball up)
            InitialVelocityMin = 0.3f,
            InitialVelocityMax = 0.8f,
            ScaleAmountMin = 0.04f,
            ScaleAmountMax = 0.1f,
            Mesh = new SphereMesh
            {
                Radius = 1f, Height = 2f, RadialSegments = 6, Rings = 3,
                Material = new StandardMaterial3D
                {
                    ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                    Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                    VertexColorUseAsAlbedo = true,
                },
            },
            Color = new Color(1f, 0.55f, 0.15f, 0.8f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        AddChild(_flames);
        _glow = new OmniLight3D { LightColor = new Color(1f, 0.55f, 0.2f), OmniRange = 3f, ShadowEnabled = false };
        AddChild(_glow);
    }

    public override void _Process(double delta)
    {
        _time += (float)delta;
        float i = Fire.Intensity;
        _flames.Scale = Vector3.One * (0.5f + 1.5f * i);
        _glow.LightEnergy = i * (1.6f + 0.4f * Mathf.Sin(_time * 23f) * Mathf.Sin(_time * 7f)); // flicker
        Prompt = Extinguisher?.Carried == true
            ? $"Hold: spray the fire ({Fire.Component.Slot.Replace('_', ' ')}, CO₂ {Ship.State.ExtinguisherAgentKg:F1} kg)"
            : $"Fire ({Fire.Component.Slot.Replace('_', ' ')}): fetch the extinguisher";
    }

    public override void Hold(PlayerCharacter player, float dt)
    {
        if (Extinguisher?.Carried == true) Ship.State.SprayExtinguisher(Fire, dt);
    }
}
