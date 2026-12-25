using System.Collections.Generic;
using ByteNOVA.Gameplay.Combat;
using ByteNOVA.Gameplay.Ships;
using ByteNOVA.Simulation.Ships;
using Godot;

namespace ByteNOVA.Presentation.Effects;

/// <summary>
/// Visual combat feedback driven by ship events: shield ripple on absorbed hits, sparks on hull hits,
/// explosion + debris + flash when a ship is destroyed. Read-only consumer of <see cref="CombatWorld.ShipEventRaised"/>.
/// </summary>
public partial class ImpactEffects : Node3D
{
    [Export] public CombatWorld Combat { get; set; } = null!;
    [Export] public Shader ShieldShader { get; set; } = null!;
    [Export] public float ShieldFlashSeconds { get; set; } = 0.35f;
    /// <summary>Safety cap on live particle bursts (each frees itself when done).</summary>
    [Export] public int MaxBursts { get; set; } = 48;

    sealed class ShieldFlash
    {
        public required MeshInstance3D Mesh;
        public required ShaderMaterial Material;
        public required Vector3 Scale;
        public float Progress = 1f;
    }

    readonly Dictionary<ShipController, ShieldFlash> _shields = new();
    readonly SphereMesh _sparkMesh = new() { Radius = 0.04f, Height = 0.08f, RadialSegments = 4, Rings = 2 };
    readonly SphereMesh _fireMesh = new() { Radius = 0.5f, Height = 1f, RadialSegments = 12, Rings = 6 };
    readonly BoxMesh _debrisMesh = new() { Size = new Vector3(0.35f, 0.15f, 0.5f) };
    int _liveBursts;

    public override void _Ready()
    {
        TopLevel = true;
        GlobalTransform = Transform3D.Identity;
        PhysicsInterpolationMode = PhysicsInterpolationModeEnum.Off;
        _sparkMesh.Material = Unshaded();
        _fireMesh.Material = Unshaded();
        _debrisMesh.Material = new StandardMaterial3D { AlbedoColor = new Color(0.3f, 0.28f, 0.26f), Roughness = 0.8f, VertexColorUseAsAlbedo = true };
        Combat.ShipEventRaised += OnShipEvent;
        Combat.ObstacleHit += OnRockHit;
        Combat.MissileDetonated += OnMissileDetonated;
    }

    public override void _ExitTree()
    {
        Combat.ShipEventRaised -= OnShipEvent;
        Combat.ObstacleHit -= OnRockHit;
        Combat.MissileDetonated -= OnMissileDetonated;
    }

    /// <summary>Replays a host's effect on a co-op client (TD-079), where there is no local combat simulation.</summary>
    public void PlayShipEvent(ShipController ship, ShipEvent e) => OnShipEvent(ship, e);
    public void PlayMissile(Vector3 at, bool hit) => OnMissileDetonated(at, hit);
    public void PlayRockHit(Vector3 at) => OnRockHit(at);

    void OnMissileDetonated(Vector3 at, bool hit) =>
        Burst(at, 24, 0.7f, (10f, 40f), _fireMesh, new Color(1f, 0.85f, 0.5f), new Color(0.6f, 0.15f, 0.02f, 0f), scale: hit ? 4f : 2.5f);

    void OnRockHit(Vector3 at) =>
        Burst(at, 10, 0.6f, (2f, 9f), _sparkMesh, new Color(0.9f, 0.75f, 0.55f), new Color(0.4f, 0.35f, 0.3f, 0f), scale: 3f);

    public override void _Process(double delta)
    {
        foreach (var (ship, flash) in _shields)
        {
            if (!IsInstanceValid(flash.Mesh)) { _shields.Remove(ship); continue; } // went with its ship
            if (flash.Progress >= 1f) continue;
            flash.Progress = Mathf.Min(1f, flash.Progress + (float)delta / ShieldFlashSeconds);
            flash.Material.SetShaderParameter("progress", flash.Progress);
            flash.Mesh.Visible = flash.Progress < 1f;
        }
    }

    void OnShipEvent(ShipController ship, ShipEvent e)
    {
        var world = ship.GlobalTransform * new Vector3(e.LocalPoint.X, e.LocalPoint.Y, e.LocalPoint.Z);
        switch (e.Kind)
        {
            case ShipEventKind.ShieldHit:
                FlashShield(ship, e);
                break;
            case ShipEventKind.HullHit:
                Burst(world, amount: Mathf.Clamp((int)(e.Amount * 1.5f), 8, 32), lifetime: 0.45f, speed: (6f, 22f), _sparkMesh,
                      new Color(1f, 0.85f, 0.5f), new Color(1f, 0.3f, 0.05f, 0f));
                break;
            case ShipEventKind.Destroyed:
                Explode(ship.GlobalPosition, ship.State.Definition.Hull);
                break;
        }
    }

    void FlashShield(ShipController ship, ShipEvent e)
    {
        if (!_shields.TryGetValue(ship, out var flash))
        {
            var hull = ship.State.Definition.Hull;
            var scale = new Vector3(hull.Width, hull.Height, hull.Length) * 0.5f * 1.2f; // ellipsoid just outside the hull box
            var material = new ShaderMaterial { Shader = ShieldShader };
            var mesh = new MeshInstance3D
            {
                Mesh = new SphereMesh { Radius = 1f, Height = 2f, RadialSegments = 32, Rings = 16 },
                MaterialOverride = material,
                Scale = scale,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                Visible = false,
            };
            ship.AddChild(mesh); // follows the ship
            flash = new ShieldFlash { Mesh = mesh, Material = material, Scale = scale };
            _shields[ship] = flash;
        }
        // Hit direction in the unit sphere's model space (undo the ellipsoid scale).
        var local = new Vector3(e.LocalPoint.X, e.LocalPoint.Y, e.LocalPoint.Z) / flash.Scale;
        flash.Material.SetShaderParameter("hit_dir", local.LengthSquared() > 1e-6f ? local.Normalized() : Vector3.Forward);
        flash.Progress = 0f;
        flash.Material.SetShaderParameter("progress", 0f);
        flash.Mesh.Visible = true;
    }

    void Explode(Vector3 at, HullDefinition hull)
    {
        float size = Mathf.Max(hull.Width, Mathf.Max(hull.Height, hull.Length));
        // Fireball sized to read at combat range without swamping the view up close (3 m drone → ~1.5–3 m blobs).
        Burst(at, 32, 1.0f, (size * 2f, size * 5f), _fireMesh, new Color(1f, 0.85f, 0.5f), new Color(0.6f, 0.15f, 0.02f, 0f), scale: size * 0.8f);
        Burst(at, 28, 3.5f, (4f, 16f), _debrisMesh, new Color(0.5f, 0.45f, 0.4f), new Color(0.2f, 0.2f, 0.2f), scale: size * 0.5f, spin: true);

        var light = new OmniLight3D { LightColor = new Color(1f, 0.6f, 0.25f), LightEnergy = 12f, OmniRange = size * 25f, ShadowEnabled = false };
        AddChild(light);
        light.GlobalPosition = at;
        var tween = light.CreateTween();
        tween.TweenProperty(light, "light_energy", 0f, 0.8);
        tween.TweenCallback(Callable.From(light.QueueFree));
    }

    void Burst(Vector3 at, int amount, float lifetime, (float Min, float Max) speed, Mesh mesh, Color start, Color end,
               float scale = 1f, bool spin = false)
    {
        if (_liveBursts >= MaxBursts) return;
        var ramp = new Gradient();
        ramp.SetColor(0, start);
        ramp.SetColor(1, end);
        var particles = new CpuParticles3D
        {
            Mesh = mesh,
            Amount = amount,
            Lifetime = lifetime,
            OneShot = true,
            Explosiveness = 1f,
            EmissionShape = CpuParticles3D.EmissionShapeEnum.Sphere,
            EmissionSphereRadius = 0.2f * scale,
            Spread = 180f,
            Gravity = Vector3.Zero, // vacuum
            InitialVelocityMin = speed.Min,
            InitialVelocityMax = speed.Max,
            ScaleAmountMin = 0.6f * scale,
            ScaleAmountMax = 1.4f * scale,
            AngularVelocityMin = spin ? -360f : 0f,
            AngularVelocityMax = spin ? 360f : 0f,
            ColorRamp = ramp,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            // Emitting defaults to true and would fire at the origin on entering the tree: place first, then emit.
            Emitting = false,
            Position = at, // parent is a top-level node at the world origin
        };
        AddChild(particles);
        particles.Restart();
        _liveBursts++;
        GetTree().CreateTimer(lifetime + 0.2).Timeout += () =>
        {
            particles.QueueFree();
            _liveBursts--;
        };
    }

    static StandardMaterial3D Unshaded() => new()
    {
        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
        VertexColorUseAsAlbedo = true,
        Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
        BlendMode = BaseMaterial3D.BlendModeEnum.Add,
    };
}
