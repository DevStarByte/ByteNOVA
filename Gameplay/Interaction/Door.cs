using ByteNOVA.Gameplay.Player;
using ByteNOVA.Gameplay.Ships;
using Godot;

namespace ByteNOVA.Gameplay.Interaction;

/// <summary>
/// A sliding door in a walkable grid: F opens or closes it; the panel slides up into the frame. Its collider lives in
/// the grid, so a closed door really blocks the way. Place the node at the doorway's centre, as a child of the grid's host.
/// </summary>
public partial class Door : Interactable
{
    [Export] public ShipInterior Grid { get; set; } = null!;
    [Export] public Vector3 Size { get; set; } = new(3f, 3f, 0.2f);
    [Export] public float OpenSeconds { get; set; } = 1.2f;

    public bool Open { get; private set; }
    /// <summary>0 = shut, 1 = fully open.</summary>
    public float OpenFraction { get; private set; }

    MeshInstance3D _panel = null!;
    CollisionShape3D _collider = null!;

    public override void _Ready()
    {
        _panel = new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = Size },
            MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.25f, 0.27f, 0.3f), Metallic = 0.6f, Roughness = 0.5f },
        };
        AddChild(_panel);
        var local = Grid.Host.GlobalTransform.AffineInverse() * GlobalTransform;
        _collider = Grid.AddCollider(new BoxShape3D { Size = Size }, local);
    }

    public override void Interact(PlayerCharacter player) => Open = !Open;

    public override void _Process(double delta)
    {
        float step = (float)delta / OpenSeconds;
        OpenFraction = Mathf.Clamp(OpenFraction + (Open ? step : -step), 0f, 1f);
        _panel.Position = new Vector3(0f, OpenFraction * Size.Y * 0.95f, 0f);
        _collider.Disabled = OpenFraction > 0.5f; // passable once it's half open
        Prompt = Open ? "Close door" : "Open door";
    }
}
