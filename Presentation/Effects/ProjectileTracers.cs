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
    readonly StandardMaterial3D _plasma = new()
    {
        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
        AlbedoColor = new Color(0.55f, 0.85f, 1f),
        EmissionEnabled = true,
        Emission = new Color(0.4f, 0.75f, 1f),
        EmissionEnergyMultiplier = 6f,
    };
    /// <summary>Plasma bolts draw longer than ballistic tracers.</summary>
    [Export] public float BoltSeconds { get; set; } = 0.04f;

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
        DrawSurface(projectiles, energy: false);
        DrawSurface(projectiles, energy: true);
    }

    void DrawSurface(System.Collections.Generic.IReadOnlyList<Simulation.Combat.Projectile> projectiles, bool energy)
    {
        bool begun = false;
        foreach (var p in projectiles)
        {
            if (p.Energy != energy) continue;
            if (!begun) { _mesh.SurfaceBegin(Mesh.PrimitiveType.Lines, energy ? _plasma : _material); begun = true; }
            var head = new Vector3(p.Position.X, p.Position.Y, p.Position.Z);
            var tail = head - new Vector3(p.Velocity.X, p.Velocity.Y, p.Velocity.Z) * (energy ? BoltSeconds : TracerSeconds);
            _mesh.SurfaceAddVertex(head);
            _mesh.SurfaceAddVertex(tail);
        }
        if (begun) _mesh.SurfaceEnd();
    }
}
