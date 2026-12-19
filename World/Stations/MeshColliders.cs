using Godot;

namespace ByteNOVA.World.Stations;

/// <summary>Solid structure: one convex collider per mesh below this body (visual and collision come from the same meshes).</summary>
public partial class MeshColliders : StaticBody3D
{
    public override void _Ready()
    {
        var toBody = GlobalTransform.AffineInverse();
        foreach (var node in FindChildren("*", nameof(MeshInstance3D)))
        {
            var mesh = (MeshInstance3D)node;
            if (mesh.Mesh != null) AddChild(new CollisionShape3D { Shape = mesh.Mesh.CreateConvexShape(), Transform = toBody * mesh.GlobalTransform });
        }
    }
}
