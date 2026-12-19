using System;
using System.Collections.Generic;
using System.Linq;
using ByteNOVA.Simulation.Combat;
using Godot;

namespace ByteNOVA.World.Asteroids;

/// <summary>
/// Asteroid belt generated deterministically from a seed. Each rock is drawn through one MultiMesh and is solid:
/// a convex collider built from the same stretched mesh (ships bounce off and take impact damage), plus a conservative
/// sphere obstacle that stops rounds.
/// shortcut: one static field, no streaming; becomes a data-driven, streamed field in the universe phase.
/// </summary>
public partial class AsteroidField : MultiMeshInstance3D
{
    [Export] public int Count { get; set; } = 600;
    [Export] public float Radius { get; set; } = 4000f;
    [Export] public float ClearRadius { get; set; } = 200f;
    [Export] public float MinSize { get; set; } = 3f;
    [Export] public float MaxSize { get; set; } = 90f;
    [Export] public ulong Seed { get; set; } = 1337;

    readonly List<Obstacle> _obstacles = new();

    /// <summary>World-space round stoppers, one per rock (smallest-axis radius: rounds may graze elongated tips).</summary>
    public IReadOnlyList<Obstacle> Obstacles => _obstacles;

    readonly List<Obstacle> _bounds = new();
    /// <summary>Same rocks with their largest-axis radius: what pilots must steer clear of.</summary>
    public IReadOnlyList<Obstacle> Bounds => _bounds;

    public override void _ExitTree() => Universe.WorldOrigin.Shifted -= OnOriginShifted;

    void OnOriginShifted(Vector3 by)
    {
        var n = new System.Numerics.Vector3(by.X, by.Y, by.Z);
        for (int i = 0; i < _obstacles.Count; i++) _obstacles[i] = _obstacles[i] with { Center = _obstacles[i].Center - n };
        for (int i = 0; i < _bounds.Count; i++) _bounds[i] = _bounds[i] with { Center = _bounds[i].Center - n };
    }

    public override void _Ready()
    {
        AddToGroup(Universe.WorldOrigin.Group);
        Universe.WorldOrigin.Shifted += OnOriginShifted;
        var rng = new RandomNumberGenerator { Seed = Seed };
        var mesh = new SphereMesh
        {
            Radius = 1f, Height = 2f, RadialSegments = 10, Rings = 6,
            Material = new StandardMaterial3D { AlbedoColor = new Color(0.36f, 0.33f, 0.3f), Roughness = 0.95f },
        };
        var multimesh = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = mesh, InstanceCount = Count };
        var unitPoints = new HashSet<Vector3>(mesh.GetFaces()).ToArray();
        var body = new StaticBody3D { Name = "Colliders" };

        for (int i = 0; i < Count; i++)
        {
            Vector3 position;
            do
            {
                // Flattened belt.
                position = new Vector3(rng.RandfRange(-1, 1), rng.RandfRange(-0.25f, 0.25f), rng.RandfRange(-1, 1)) * Radius;
            } while (position.Length() < ClearRadius || position.Length() > Radius);

            float size = Mathf.Lerp(MinSize, MaxSize, Mathf.Pow(rng.Randf(), 3f)); // mostly small rocks
            var scale = new Vector3(rng.RandfRange(0.6f, 1.3f), rng.RandfRange(0.5f, 1f), rng.RandfRange(0.7f, 1.4f)) * size;
            var rotation = new Basis(new Quaternion(rng.Randfn(), rng.Randfn(), rng.Randfn(), rng.Randfn()).Normalized());
            var shape = rotation.Scaled(scale);
            multimesh.SetInstanceTransform(i, new Transform3D(shape, position));

            // Bake rotation and scale into the hull points: physics shapes can't take non-uniform scale.
            var points = new Vector3[unitPoints.Length];
            for (int p = 0; p < points.Length; p++) points[p] = shape * unitPoints[p];
            body.AddChild(new CollisionShape3D { Shape = new ConvexPolygonShape3D { Points = points }, Position = position });
            _obstacles.Add(new Obstacle(new System.Numerics.Vector3(position.X, position.Y, position.Z), MathF.Min(scale.X, MathF.Min(scale.Y, scale.Z))));
            _bounds.Add(new Obstacle(new System.Numerics.Vector3(position.X, position.Y, position.Z), MathF.Max(scale.X, MathF.Max(scale.Y, scale.Z))));
        }
        Multimesh = multimesh;
        AddChild(body);
    }
}
