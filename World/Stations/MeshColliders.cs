using Godot;

namespace ByteNOVA.World.Stations;

/// <summary>
/// Solid structure: one convex collider per mesh below this body (visual and collision come from the same meshes).
/// Pushes what it touches with its real velocity as it moves (orbits).
/// </summary>
public partial class MeshColliders : AnimatableBody3D
{
    Transform3D _placed;

    public override void _Ready()
    {
        var toBody = GlobalTransform.AffineInverse();
        foreach (var node in FindChildren("*", nameof(MeshInstance3D)))
        {
            var mesh = (MeshInstance3D)node;
            if (mesh.Mesh != null) AddChild(new CollisionShape3D { Shape = Gameplay.Ships.ShipInterior.ShapeFor(mesh.Mesh), Transform = toBody * mesh.GlobalTransform });
        }
        // Static to the physics server: a kinematic body's shapes are each swept along the tick's motion (~270 m in
        // orbit) and paired with one another, 10 ms a tick for a station. So the pose is handed over here instead.
        PhysicsServer3D.BodySetMode(GetRid(), PhysicsServer3D.BodyMode.Static);
        SetNotifyTransform(false);
        _placed = GlobalTransform;
        PhysicsServer3D.BodySetState(GetRid(), PhysicsServer3D.BodyState.Transform, _placed);
    }

    public override void _EnterTree() => GetTree().PhysicsFrame += Follow;
    public override void _ExitTree() => GetTree().PhysicsFrame -= Follow;

    /// <summary>
    /// Start of a tick, before anything moves: the pose the last tick gave this node, like the ships' bodies (a kinematic
    /// body gets there in the step itself).
    /// </summary>
    void Follow()
    {
        var now = GlobalTransform;
        if (now == _placed) return;
        PhysicsServer3D.BodySetState(GetRid(), PhysicsServer3D.BodyState.LinearVelocity, (now.Origin - _placed.Origin) * Engine.PhysicsTicksPerSecond);
        PhysicsServer3D.BodySetState(GetRid(), PhysicsServer3D.BodyState.Transform, now);
        _placed = now;
    }
}
