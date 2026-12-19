using Godot;

namespace ByteNOVA.World.Asteroids;

/// <summary>
/// Visual-only asteroid belt, generated deterministically from a seed so motion and speed can be perceived.
/// shortcut: no collisions and no streaming; becomes a data-driven, streamed field in Phase 3.
/// </summary>
public partial class AsteroidField : MultiMeshInstance3D
{
    [Export] public int Count { get; set; } = 600;
    [Export] public float Radius { get; set; } = 4000f;
    [Export] public float ClearRadius { get; set; } = 200f;
    [Export] public float MinSize { get; set; } = 3f;
    [Export] public float MaxSize { get; set; } = 90f;
    [Export] public ulong Seed { get; set; } = 1337;

    public override void _Ready()
    {
        var rng = new RandomNumberGenerator { Seed = Seed };
        var mesh = new SphereMesh
        {
            Radius = 1f, Height = 2f, RadialSegments = 10, Rings = 6,
            Material = new StandardMaterial3D { AlbedoColor = new Color(0.36f, 0.33f, 0.3f), Roughness = 0.95f },
        };
        var multimesh = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = mesh, InstanceCount = Count };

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
            multimesh.SetInstanceTransform(i, new Transform3D(rotation.Scaled(scale), position));
        }
        Multimesh = multimesh;
    }
}
