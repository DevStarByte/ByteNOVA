using ByteNOVA.Gameplay.Player;
using ByteNOVA.Gameplay.Ships;
using Godot;

namespace ByteNOVA.Gameplay.Interaction;

/// <summary>
/// A sliding door in a walkable grid: F opens or closes it; the panel slides up into the frame. Its collider lives in
/// the grid, so a closed door really blocks the way. Place the node at the doorway's centre, as a child of the grid's host.
/// With <see cref="Ship"/> and <see cref="PressureDoorId"/> set it is a pressure door: the ship's atmosphere owns its state
/// (it seals the zones and can shut itself on a breach, TD-070) and this node only shows and commands it.
/// </summary>
public partial class Door : Interactable
{
    [Export] public ShipInterior Grid { get; set; } = null!;
    [Export] public Vector3 Size { get; set; } = new(3f, 3f, 0.2f);
    [Export] public float OpenSeconds { get; set; } = 1.2f;
    /// <summary>Which way the panel slides open (local axis; up into the frame, or sideways into a bulkhead).</summary>
    [Export] public Vector3 SlideAxis { get; set; } = Vector3.Up;
    [Export] public ShipController? Ship { get; set; }
    [Export] public string PressureDoorId { get; set; } = "";
    /// <summary>The panel's surface; empty = plain interior panelling.</summary>
    [Export] public Material? PanelMaterial { get; set; }

    bool _open;
    float _fraction;
    Simulation.Ships.CabinDoor? PressureDoor => Ship?.State?.Atmosphere?.Door(PressureDoorId);

    public bool Open => PressureDoor?.Open ?? _open;
    /// <summary>0 = shut, 1 = fully open.</summary>
    public float OpenFraction => PressureDoor?.OpenFraction ?? _fraction;

    MeshInstance3D _panel = null!;
    CollisionShape3D _collider = null!;

    public override void _Ready()
    {
        _panel = new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = Size },
            MaterialOverride = PanelMaterial ?? GD.Load<Material>("res://Assets/Materials/interior_panels.tres"),
        };
        AddChild(_panel);
        var local = Grid.Host.GlobalTransform.AffineInverse() * GlobalTransform;
        _collider = Grid.AddCollider(new BoxShape3D { Size = Size }, local);
    }

    public override void Interact(PlayerCharacter player) => Toggle();

    /// <summary>Opens a shut door or shuts an open one (whoever asks: the player, or co-op crew via the host).</summary>
    public void Toggle()
    {
        if (PressureDoor is { } door) door.Open = !door.Open;
        else _open = !_open;
    }

    public override void _Process(double delta)
    {
        float step = (float)delta / OpenSeconds;
        _fraction = Mathf.Clamp(_fraction + (_open ? step : -step), 0f, 1f);
        var axis = SlideAxis.Normalized();
        _panel.Position = axis * OpenFraction * Mathf.Abs(axis.Dot(Size)) * 0.95f;
        _collider.Disabled = OpenFraction > 0.5f; // passable once it's half open
        Prompt = Open ? "Close door" : "Open door";
    }
}
