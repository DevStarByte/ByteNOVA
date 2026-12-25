using Godot;

namespace ByteNOVA.Gameplay.Ships;

/// <summary>
/// A walkable grid: a ship's (or station's) physical shell, walkable from inside. Its MeshInstance3D children are the hull you see;
/// at startup each one also gets a matching collider in a stationary "ship grid" proxy, so crew walk
/// in ship-local space while the real ship flies at any speed (see TD-013). Visual and collision geometry
/// come from the same meshes, so interior and exterior cannot drift apart.
/// </summary>
public partial class ShipInterior : Node3D
{
    public const uint GridLayer = 1u << 1;      // interior colliders in the proxy
    public const uint CharacterLayer = 1u << 2; // crew bodies walking in the proxy

    /// <summary>Where this grid's proxy sits in the physics world: unique per grid, on its own collision layer.</summary>
    public Vector3 ProxyOrigin { get; private set; }

    static int _nextProxySlot; // shortcut: never reuses slots of freed ships; fine until ships spawn/despawn at scale
    [Export] public Marker3D? SpawnPoint { get; set; }

    /// <summary>What the grid belongs to: a ship, or a station's body.</summary>
    public Node3D Host { get; private set; } = null!;
    /// <summary>The ship, if the host is one (null on a station).</summary>
    public ShipController? Ship => Host as ShipController;
    /// <summary>Artificial deck gravity when the host isn't a ship (a ship takes it from its data), m/s² (TD-056; 0 = weightless).</summary>
    [Export] public float DeckGravity { get; set; } = 9.81f;

    /// <summary>Gravity built into the grid itself (not counting thrust): 0 = weightless. A ship's plating needs power (TD-083).</summary>
    public float BaseGravity => Ship is { } ship ? ship.State.InteriorGravity : DeckGravity;

    /// <summary>What crew walking here feel in the grid frame: deck pull minus the host's own thrust acceleration.</summary>
    public Vector3 FeltAcceleration => Ship is { } ship
        ? Vector3.Down * BaseGravity - ship.LocalAcceleration
        : Vector3.Down * DeckGravity;

    // Hull meshes must be unscaled: collision shapes inherit their transform, and physics rejects non-uniform scale.
    public override void _Ready()
    {
        Host = GetParent<Node3D>();
        // Near the origin: at y = -10 km floats resolve only ~1 mm, coarser than the 0.4 mm contact margin, and walking
        // bodies locked up mid-cabin. Grids are on their own collision layers, so they needn't be far from anything.
        ProxyOrigin = new Vector3(0f, -500f, 300f * _nextProxySlot++);
        var body = new StaticBody3D { Name = "GridProxy", TopLevel = true, CollisionLayer = GridLayer, CollisionMask = 0 };
        AddChild(body);
        _proxy = body;
        body.GlobalTransform = new Transform3D(Basis.Identity, ProxyOrigin);

        var toShip = Host.GlobalTransform.AffineInverse();
        foreach (var node in FindChildren("*", nameof(MeshInstance3D)))
        {
            var mesh = (MeshInstance3D)node;
            if (mesh.Mesh == null) continue;
            body.AddChild(new CollisionShape3D { Shape = ShapeFor(mesh.Mesh), Transform = toShip * mesh.GlobalTransform });
        }
    }

    StaticBody3D _proxy = null!;

    /// <summary>Exact primitive shapes for primitive meshes (boxes, cylinders), a convex hull otherwise.</summary>
    public static Shape3D ShapeFor(Mesh mesh) => mesh switch
    {
        BoxMesh box => new BoxShape3D { Size = box.Size },
        CylinderMesh c => new CylinderShape3D { Radius = Mathf.Max(c.TopRadius, c.BottomRadius), Height = c.Height },
        _ => mesh.CreateConvexShape(),
    };

    /// <summary>Adds a walkable collider at a grid-local transform (things that change: doors). Returns it to switch on/off.</summary>
    public CollisionShape3D AddCollider(Shape3D shape, Transform3D local)
    {
        var collider = new CollisionShape3D { Shape = shape, Transform = local };
        _proxy.AddChild(collider);
        return collider;
    }

    /// <summary>Adds a moving body to the walkable grid (lifts); move it with <see cref="AnimatableBody3D"/> grid-local transforms.</summary>
    public AnimatableBody3D AddMovingBody(Shape3D shape, Transform3D local)
    {
        var body = new AnimatableBody3D { CollisionLayer = GridLayer, CollisionMask = 0, Transform = local };
        body.AddChild(new CollisionShape3D { Shape = shape });
        _proxy.AddChild(body);
        return body;
    }

    public Vector3 ToShipLocal(Vector3 proxyPosition) => proxyPosition - ProxyOrigin;
    public Vector3 ToProxy(Vector3 shipLocal) => shipLocal + ProxyOrigin;
}
