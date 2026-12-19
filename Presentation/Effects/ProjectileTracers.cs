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
    readonly StandardMaterial3D _flare = new()
    {
        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
        AlbedoColor = new Color(1f, 0.95f, 0.85f),
        EmissionEnabled = true,
        Emission = new Color(1f, 0.85f, 0.6f),
        EmissionEnergyMultiplier = 8f,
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
        if (projectiles.Count > 0)
        {
            DrawSurface(projectiles, energy: false);
            DrawSurface(projectiles, energy: true);
        }
        DrawOrdnance();
    }

    /// <summary>Missiles: a motor flare plus exhaust trail while burning. Decoys: bright star bursts.</summary>
    void DrawOrdnance()
    {
        var missiles = Combat.Missiles;
        var decoys = Combat.Decoys;
        if (missiles.Count == 0 && decoys.Count == 0) return;
        _mesh.SurfaceBegin(Mesh.PrimitiveType.Lines, _flare);
        foreach (var m in missiles)
        {
            var at = new Vector3(m.Position.X, m.Position.Y, m.Position.Z);
            var back = -new Vector3(m.Heading.X, m.Heading.Y, m.Heading.Z);
            _mesh.SurfaceAddVertex(at);
            _mesh.SurfaceAddVertex(at + back * (m.Burning ? 25f : 2f));
        }
        foreach (var d in decoys)
        {
            var at = new Vector3(d.Position.X, d.Position.Y, d.Position.Z);
            float r = 1.5f;
            foreach (var axis in new[] { Vector3.Right, Vector3.Up, Vector3.Back })
            {
                _mesh.SurfaceAddVertex(at - axis * r);
                _mesh.SurfaceAddVertex(at + axis * r);
            }
        }
        _mesh.SurfaceEnd();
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
