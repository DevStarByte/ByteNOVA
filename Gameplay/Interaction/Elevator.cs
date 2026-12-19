using ByteNOVA.Gameplay.Player;
using ByteNOVA.Gameplay.Ships;
using Godot;

namespace ByteNOVA.Gameplay.Interaction;

/// <summary>
/// A lift platform in a walkable grid, between the floor at its node (bottom) and <see cref="TopY"/> above it. The
/// platform is a moving body in the grid, so whoever stands on it is carried. Place the node at the bottom of the
/// shaft, as a child of the grid's host; <see cref="ElevatorButton"/>s call it.
/// </summary>
public partial class Elevator : Node3D
{
    [Export] public ShipInterior Grid { get; set; } = null!;
    [Export] public float TopY { get; set; } = 10f;
    [Export] public float SpeedMps { get; set; } = 2f;
    [Export] public Vector2 PlatformSize { get; set; } = new(2.3f, 2.3f);

    public float Height { get; private set; }
    public bool GoingUp { get; private set; }
    public bool AtTop => Height >= TopY - 0.01f;
    public bool AtBottom => Height <= 0.01f;

    MeshInstance3D _platform = null!;
    AnimatableBody3D _body = null!;
    Transform3D _baseLocal;
    Node3D? _rideButton; // rides along on the platform
    Vector3 _rideButtonBase;
    const float Thickness = 0.2f;

    public Node3D Platform => _platform;

    public override void _Ready()
    {
        var size = new Vector3(PlatformSize.X, Thickness, PlatformSize.Y);
        _platform = new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = size },
            MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.55f, 0.5f, 0.2f), Roughness = 0.7f },
        };
        AddChild(_platform);
        _baseLocal = Grid.Host.GlobalTransform.AffineInverse() * GlobalTransform;
        _body = Grid.AddMovingBody(new BoxShape3D { Size = size }, _baseLocal);
        _rideButton = GetNodeOrNull<Node3D>("RideButton");
        if (_rideButton != null) _rideButtonBase = _rideButton.Position;
        Place();
    }

    public void Request(int level) => GoingUp = level switch { 1 => true, 0 => false, _ => !GoingUp };

    public override void _PhysicsProcess(double delta)
    {
        Height = Mathf.MoveToward(Height, GoingUp ? TopY : 0f, SpeedMps * (float)delta);
        Place();
    }

    void Place()
    {
        var offset = new Vector3(0f, Height - Thickness * 0.5f, 0f); // platform top sits at floor level + Height
        _platform.Position = offset;
        if (_rideButton != null) _rideButton.Position = _rideButtonBase + new Vector3(0f, Height, 0f);
        _body.Transform = _baseLocal.Translated(offset);
    }
}
