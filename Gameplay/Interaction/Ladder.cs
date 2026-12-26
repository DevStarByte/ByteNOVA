using Godot;

namespace ByteNOVA.Gameplay.Interaction;

/// <summary>
/// A ladder in a walkable grid (TD-083): a box (grid-local, centred on this node) inside which a body under gravity climbs
/// instead of walking. Forward climbs, back climbs down, and at the top forward carries you off onto the floor.
/// Place it as a child of the grid's host; the rails and rungs are drawn on its aft side.
/// </summary>
public partial class Ladder : Node3D
{
    public const string Group = "ladders";

    [Export] public Vector3 Size { get; set; } = new(0.8f, 3f, 0.8f);
    public const float ClimbSpeed = 1.1f;

    public override void _EnterTree() => AddToGroup(Group);

    public override void _Ready()
    {
        var steel = new StandardMaterial3D { AlbedoColor = new Color(0.55f, 0.57f, 0.6f), Metallic = 0.8f, Roughness = 0.4f };
        float back = Size.Z / 2f - 0.04f;
        foreach (float x in new[] { -0.22f, 0.22f })
            AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.04f, Size.Y, 0.04f) }, Position = new Vector3(x, 0f, back), MaterialOverride = steel });
        for (float y = -Size.Y / 2f + 0.3f; y < Size.Y / 2f; y += 0.3f)
            AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.44f, 0.03f, 0.03f) }, Position = new Vector3(0f, y, back), MaterialOverride = steel });
    }

    /// <summary>Near the top: a body centred this high (its host's frame) has its feet about level with the floor above, so walking carries it off.</summary>
    public bool AtTop(Vector3 hostLocal) => (Transform.AffineInverse() * hostLocal).Y > Size.Y / 2f - 1.3f;

    /// <summary>Near the bottom: a body centred this low can have its feet on the floor below.</summary>
    public bool AtFoot(Vector3 hostLocal) => (Transform.AffineInverse() * hostLocal).Y < 1.1f - Size.Y / 2f;

    /// <summary>Does this ladder's box hold a body centred at <paramref name="hostLocal"/> (its host's frame)?</summary>
    public bool Holds(Vector3 hostLocal)
    {
        var p = Transform.AffineInverse() * hostLocal;
        return Mathf.Abs(p.X) <= Size.X / 2f && Mathf.Abs(p.Y) <= Size.Y / 2f && Mathf.Abs(p.Z) <= Size.Z / 2f;
    }
}
