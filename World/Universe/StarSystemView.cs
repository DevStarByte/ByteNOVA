using System;
using System.Collections.Generic;
using ByteNOVA.Simulation.Universe;
using Godot;

namespace ByteNOVA.World.Universe;

/// <summary>
/// Shows the star system around the camera. Bodies beyond <see cref="RenderDistanceM"/> are drawn at that distance,
/// scaled to keep their true angular size (never smaller than <see cref="MinApparentDeg"/>, so planets stay visible
/// as discs). The sunlight points from the star. Also owns game time and puts the session at the system's start.
/// </summary>
public partial class StarSystemView : Node3D
{
    [Export] public string SystemPath { get; set; } = "res://Data/Systems/halden.json";
    [Export] public DirectionalLight3D Sun { get; set; } = null!;
    [Export] public float RenderDistanceM { get; set; } = 100_000f;
    [Export] public float MinApparentDeg { get; set; } = 0.06f;
    [Export] public Shader PlanetShader { get; set; } = null!;

    public StarSystem System { get; private set; } = null!;
    /// <summary>Game time, seconds since the session began.</summary>
    public double TimeS { get; private set; }

    /// <summary>Jump game time (loading a save); bodies are placed from it next frame.</summary>
    public void SetTime(double timeS) => TimeS = timeS;

    readonly List<(string Id, MeshInstance3D Mesh, double Radius)> _bodies = new();

    public override void _EnterTree()
    {
        using var file = FileAccess.Open(SystemPath, FileAccess.ModeFlags.Read);
        System = StarSystem.FromJson(file.GetAsText(), SystemPath);
        WorldOrigin.Reset(System.StartPosition); // before anyone reads universe positions in _Ready
    }

    public override void _Ready()
    {
        ProcessPhysicsPriority = -20; // the clock ticks before anything reads body positions (then GravityField moves the frame)
        TopLevel = true;
        var star = System.Star;
        Add(StarSystem.StarId, star, new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            AlbedoColor = new Color(star.Color[0], star.Color[1], star.Color[2]) * 1.5f,
        });
        for (int i = 0; i < System.Bodies.Count; i++)
        {
            var body = System.Bodies[i];
            var material = new ShaderMaterial { Shader = PlanetShader };
            material.SetShaderParameter("base_color", new Color(body.Color[0], body.Color[1], body.Color[2]));
            material.SetShaderParameter("gas_giant", body.Kind == "gas_giant");
            material.SetShaderParameter("seed", i * 17.3f);
            Add(body.Id, body, material);
        }
    }

    void Add(string id, StarSystem.BodyDefinition body, Material material)
    {
        var mesh = new MeshInstance3D
        {
            Mesh = new SphereMesh { Radius = 1f, Height = 2f, RadialSegments = 48, Rings = 24 },
            MaterialOverride = material,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        AddChild(mesh);
        _bodies.Add((id, mesh, body.RadiusM));
    }

    public override void _PhysicsProcess(double delta) => TimeS += delta;

    public override void _Process(double delta)
    {
        if (GetViewport().GetCamera3D() is not { } camera) return;
        var eye = WorldOrigin.ToUniverse(camera.GlobalPosition);
        foreach (var (id, mesh, radius) in _bodies)
        {
            var at = System.PositionOf(id, TimeS);
            double dx = at.X - eye.X, dy = at.Y - eye.Y, dz = at.Z - eye.Z;
            double distance = Math.Sqrt(dx * dx + dy * dy + dz * dz);
            var direction = new Vector3((float)(dx / distance), (float)(dy / distance), (float)(dz / distance));
            double drawAt = Math.Min(distance, RenderDistanceM);
            double scale = Math.Max(radius * drawAt / distance, drawAt * Math.Tan(MinApparentDeg * Math.PI / 180));
            mesh.GlobalPosition = camera.GlobalPosition + direction * (float)drawAt;
            mesh.Scale = Vector3.One * (float)scale;
            if (id == StarSystem.StarId && Sun != null)
                Sun.LookAt(Sun.GlobalPosition - direction, Mathf.Abs(direction.Y) > 0.99f ? Vector3.Right : Vector3.Up); // light travels away from the star
        }
    }
}
