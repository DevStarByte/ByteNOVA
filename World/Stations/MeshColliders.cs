using Godot;

namespace ByteNOVA.World.Stations;

/// <summary>
/// Solid structure: one convex collider per mesh below this body (visual and collision come from the same meshes).
/// Kinematic, so a moving (orbiting) station pushes what it touches with its real velocity.
/// </summary>
public partial class MeshColliders : AnimatableBody3D
{
    public override void _Ready()
    {
        var toBody = GlobalTransform.AffineInverse();
        foreach (var node in FindChildren("*", nameof(MeshInstance3D)))
        {
            var mesh = (MeshInstance3D)node;
            if (mesh.Mesh != null) AddChild(new CollisionShape3D { Shape = Gameplay.Ships.ShipInterior.ShapeFor(mesh.Mesh), Transform = toBody * mesh.GlobalTransform });
        }
    }
}
