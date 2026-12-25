using System.Linq;
using Godot;

namespace ByteNOVA.Gameplay.Ships;

/// <summary>
/// Turns a turret's head with its simulated yaw and pitch (TD-086), and projects the gunner's reflector sight (a lit
/// ring and pip on the sight glass ahead of the gunner's eye, along the guns' line of fire). Place it at the turret's
/// pivot with the head's meshes as children; it carries the first of its ship's turrets.
/// </summary>
public partial class TurretView : Node3D
{
    [Export] public ShipController Ship { get; set; } = null!;
    [Export] public int TurretIndex { get; set; }
    /// <summary>The seat whose gunner looks through the sight.</summary>
    [Export] public Interaction.TurretSeat? Seat { get; set; }
    /// <summary>How far ahead of the gunner's eye the sight glass sits, m.</summary>
    [Export] public float SightDistanceM { get; set; } = 0.55f;

    Node3D _sight = null!;

    public override void _Ready()
    {
        Seat ??= Ship.GetChildren().OfType<Interaction.TurretSeat>().FirstOrDefault(s => s.TurretIndex == TurretIndex);
        var lit = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = new Color(1f, 0.45f, 0.2f, 0.85f),
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha, NoDepthTest = true, CullMode = BaseMaterial3D.CullModeEnum.Disabled,
        };
        _sight = new Node3D { Name = "ReflectorSight", TopLevel = true };
        _sight.AddChild(new MeshInstance3D { Mesh = new TorusMesh { InnerRadius = 0.028f, OuterRadius = 0.031f, Rings = 32, RingSegments = 4 }, MaterialOverride = lit, RotationDegrees = new Vector3(90f, 0f, 0f) });
        _sight.AddChild(new MeshInstance3D { Mesh = new SphereMesh { Radius = 0.0018f, Height = 0.0036f, RadialSegments = 8, Rings = 4 }, MaterialOverride = lit });
        foreach (var (x, y) in new[] { (1f, 0f), (-1f, 0f), (0f, 1f), (0f, -1f) }) // range ticks
            _sight.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(x != 0 ? 0.01f : 0.0012f, y != 0 ? 0.01f : 0.0012f, 0.0005f) }, MaterialOverride = lit, Position = new Vector3(x, y, 0f) * 0.04f });
        AddChild(_sight);
    }

    public override void _Process(double delta)
    {
        if (Ship.State?.Turrets.ElementAtOrDefault(TurretIndex) is not { } turret) return;
        var q = turret.Rotation;
        Quaternion = new Quaternion(q.X, q.Y, q.Z, q.W);
        bool manned = Seat?.Occupant != null && turret.Component.Efficiency > 0f;
        _sight.Visible = manned;
        if (!manned || Seat == null) return;
        var eye = Ship.GetGlobalTransformInterpolated() * Seat.EyeShipLocal;
        _sight.GlobalTransform = new Transform3D(eye.Basis, eye.Origin - eye.Basis.Z * SightDistanceM);
    }
}
