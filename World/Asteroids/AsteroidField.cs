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
    [Export] public Material? RockMaterial { get; set; }
    /// <summary>Off for a field that rides on something else (a station's anchor moves it; the floating origin must not too).</summary>
    [Export] public bool FloatingOrigin { get; set; } = true;
    /// <summary>Belt composition data (Data/Asteroids/*.json); empty: the rocks hold nothing worth mining.</summary>
    [Export(PropertyHint.File, "*.json")] public string BeltPath { get; set; } = "";
    /// <summary>Key for this field's rocks in the world save.</summary>
    [Export] public string FieldId { get; set; } = "";

    /// <summary>What each rock holds and how much has been cut (TD-073); null if the field isn't mineable.</summary>
    public Simulation.Mining.RockField? Rocks { get; private set; }
    readonly List<Transform3D> _baseTransforms = new();
    readonly List<CollisionShape3D> _colliders = new();
    readonly List<(float Obstacle, float Bound)> _radii = new();

    public const string Group = "asteroid_fields";

    public override void _EnterTree() => AddToGroup(Group);

    readonly List<Obstacle> _obstacles = new();

    /// <summary>Round stoppers relative to the field, one per rock (smallest-axis radius: rounds may graze elongated tips).</summary>
    public IReadOnlyList<Obstacle> LocalObstacles => _obstacles;

    readonly List<Obstacle> _bounds = new();
    /// <summary>Same rocks with their largest-axis radius: what pilots must steer clear of.</summary>
    public IReadOnlyList<Obstacle> LocalBounds => _bounds;

    public override void _Ready()
    {
        if (FloatingOrigin) AddToGroup(Universe.WorldOrigin.Group);
        var rng = new RandomNumberGenerator { Seed = Seed };
        var mesh = new SphereMesh
        {
            Radius = 1f, Height = 2f, RadialSegments = 10, Rings = 6,
            Material = RockMaterial ?? new StandardMaterial3D { AlbedoColor = new Color(0.36f, 0.33f, 0.3f), Roughness = 0.95f },
        };
        var multimesh = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = mesh, InstanceCount = Count };
        var unitPoints = new HashSet<Vector3>(mesh.GetFaces()).ToArray();
        var body = new StaticBody3D { Name = "Colliders" };
        var volumes = new List<double>();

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
            _baseTransforms.Add(new Transform3D(shape, position));
            volumes.Add(Simulation.Mining.RockField.EllipsoidVolume(scale.X, scale.Y, scale.Z));

            // Bake rotation and scale into the hull points: physics shapes can't take non-uniform scale.
            var points = new Vector3[unitPoints.Length];
            for (int p = 0; p < points.Length; p++) points[p] = shape * unitPoints[p];
            var collider = new CollisionShape3D { Shape = new ConvexPolygonShape3D { Points = points }, Position = position };
            body.AddChild(collider);
            _colliders.Add(collider);
            _obstacles.Add(new Obstacle(new System.Numerics.Vector3(position.X, position.Y, position.Z), MathF.Min(scale.X, MathF.Min(scale.Y, scale.Z))));
            _bounds.Add(new Obstacle(new System.Numerics.Vector3(position.X, position.Y, position.Z), MathF.Max(scale.X, MathF.Max(scale.Y, scale.Z))));
            _radii.Add((_obstacles[^1].Radius, _bounds[^1].Radius));
        }
        Multimesh = multimesh;
        AddChild(body);
        if (!string.IsNullOrEmpty(BeltPath))
        {
            var belt = Simulation.Mining.BeltDefinition.FromJson(FileAccess.GetFileAsString(BeltPath), BeltPath);
            Rocks = new Simulation.Mining.RockField(belt, Seed, volumes);
        }
    }

    /// <summary>
    /// Shows a rock's depletion: it shrinks with the mass left (∝ size³), and when cut away entirely its collider and
    /// round stopper go too. shortcut: a part-cut rock keeps its full collider until it is gone.
    /// </summary>
    public void RefreshRock(int index)
    {
        if (Rocks == null || index < 0 || index >= _baseTransforms.Count) return;
        var rock = Rocks.Rocks[index];
        var t = _baseTransforms[index];
        Multimesh.SetInstanceTransform(index, new Transform3D(t.Basis.Scaled(Vector3.One * rock.SizeScale), t.Origin));
        _colliders[index].Disabled = rock.Depleted;
        _obstacles[index] = _obstacles[index] with { Radius = rock.Depleted ? 0f : _radii[index].Obstacle };
        _bounds[index] = _bounds[index] with { Radius = rock.Depleted ? 0f : _radii[index].Bound };
    }

    public void RefreshAll()
    {
        if (Rocks == null) return;
        for (int i = 0; i < Rocks.Rocks.Count; i++) RefreshRock(i);
    }
}
