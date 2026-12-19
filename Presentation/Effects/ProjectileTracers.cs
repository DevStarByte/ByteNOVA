using ByteNOVA.Gameplay.Combat;
using Godot;

namespace ByteNOVA.Presentation.Effects;

/// <summary>Draws live projectiles as short glowing tracer lines. Read-only view of the combat simulation.</summary>
public partial class ProjectileTracers : MeshInstance3D
{
    [Export] public CombatWorld Combat { get; set; } = null!;
    /// <summary>Tracer length in seconds of flight.</summary>
    [Export] public float TracerSeconds { get; set; } = 0.015f;

    readonly ImmediateMesh _mesh = new();
    readonly StandardMaterial3D _material = new()
    {
        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
        AlbedoColor = new Color(1f, 0.75f, 0.35f),
        EmissionEnabled = true,
        Emission = new Color(1f, 0.6f, 0.2f),
        EmissionEnergyMultiplier = 4f,
    };

    public override void _Ready()
    {
        Mesh = _mesh;
        TopLevel = true;
        GlobalTransform = Transform3D.Identity;
        CastShadow = ShadowCastingSetting.Off;
        PhysicsInterpolationMode = PhysicsInterpolationModeEnum.Off;
    }

    public override void _Process(double delta)
    {
        // shortcut: positions are the latest physics tick (not interpolated); fine at tracer speeds.
        _mesh.ClearSurfaces();
        var projectiles = Combat.Projectiles;
        if (projectiles.Count == 0) return;
        _mesh.SurfaceBegin(Mesh.PrimitiveType.Lines, _material);
        foreach (var p in projectiles)
        {
            var head = new Vector3(p.Position.X, p.Position.Y, p.Position.Z);
            var tail = head - new Vector3(p.Velocity.X, p.Velocity.Y, p.Velocity.Z) * TracerSeconds;
            _mesh.SurfaceAddVertex(head);
            _mesh.SurfaceAddVertex(tail);
        }
        _mesh.SurfaceEnd();
    }
}
