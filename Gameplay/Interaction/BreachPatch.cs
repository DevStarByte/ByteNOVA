using ByteNOVA.Gameplay.Player;
using ByteNOVA.Gameplay.Ships;
using ByteNOVA.Simulation.Ships;
using Godot;

namespace ByteNOVA.Gameplay.Interaction;

/// <summary>A hull breach as seen from inside: venting air, and a spot to hold interact on to seal it.</summary>
public partial class BreachPatch : Interactable
{
    /// <summary>Sealant applied per second of work, m² (15 cm²/s: a missile hole takes a few seconds).</summary>
    public const float SealRateM2PerS = 0.0015f;

    public ShipController Ship { get; set; } = null!;
    public Breach Breach { get; set; } = null!;
    CpuParticles3D _vent = null!;
    MeshInstance3D _hole = null!;

    public override void _Ready()
    {
        _hole = new MeshInstance3D
        {
            Mesh = new SphereMesh { Radius = 1f, Height = 2f, RadialSegments = 12, Rings = 6 },
            MaterialOverride = new StandardMaterial3D
            {
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                AlbedoColor = new Color(1f, 0.35f, 0.15f),
            },
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        AddChild(_hole);
        _vent = new CpuParticles3D
        {
            Amount = 40,
            Lifetime = 0.5f,
            EmissionShape = CpuParticles3D.EmissionShapeEnum.Sphere,
            EmissionSphereRadius = 0.6f,
            Gravity = Vector3.Zero,
            RadialAccelMin = -14f, // mist rushes into the hole
            RadialAccelMax = -10f,
            ScaleAmountMin = 0.02f,
            ScaleAmountMax = 0.05f,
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
            Color = new Color(0.85f, 0.9f, 0.95f, 0.35f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        AddChild(_vent);
    }

    public override void _Process(double delta)
    {
        var air = Ship.State.Atmosphere;
        float cm2 = Breach.AreaM2 * 1e4f;
        Prompt = $"Hold: seal hull breach ({cm2:F0} cm²)";
        _hole.Scale = Vector3.One * Mathf.Clamp(0.03f + Mathf.Sqrt(Breach.AreaM2) * 0.6f, 0.03f, 0.15f);
        _vent.Emitting = air != null && Breach.Zone.PressurePa > 2000f;
    }

    public override void Hold(PlayerCharacter player, float dt) =>
        Ship.State.Atmosphere?.Seal(Breach, SealRateM2PerS * dt);
}
