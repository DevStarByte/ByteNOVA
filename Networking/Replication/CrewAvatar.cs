using System;
using System.Linq;
using ByteNOVA.Gameplay.Interaction;
using ByteNOVA.Gameplay.Ships;
using Godot;

namespace ByteNOVA.Networking.Replication;

/// <summary>
/// A co-op crew member's body, simulated on the host (TD-077): it walks the ship's interior grid like the player does
/// (deck gravity, the ship's own acceleration, zero-g floating), driven only by the input its client sends. Clients
/// never move bodies themselves. Also draws the body inside the ship for whoever looks.
/// </summary>
public partial class CrewAvatar : CharacterBody3D
{
    public const float WalkSpeed = 3.2f;
    public const float GroundAcceleration = 30f;
    public const float JumpSpeed = 3.2f;
    public const float FloatAcceleration = 2.5f;
    public const float DoorReachM = 2f;

    public long PeerId { get; init; }
    /// <summary>Sideways offset from the ship's spawn point, m (crew stand side by side).</summary>
    public float SpawnSide { get; init; }
    public ShipInterior Grid { get; init; } = null!;
    public float Yaw { get; private set; }

    Vector2 _move;
    bool _jump;
    uint _lastSeq;
    bool _anyInput;
    PlayerModelRig _body = null!;
    float _animMoveSpeed;

    /// <summary>Where the body's centre is in the ship's frame.</summary>
    public Vector3 ShipLocal => Grid.ToShipLocal(GlobalPosition);

    public override void _Ready()
    {
        CollisionLayer = ShipInterior.CharacterLayer;
        CollisionMask = ShipInterior.GridLayer;
        AddChild(new CollisionShape3D { Shape = new CapsuleShape3D { Radius = 0.3f, Height = 1.8f } });
        var spawn = (Grid.SpawnPoint?.Position ?? Vector3.Zero) + new Vector3(SpawnSide, 0f, 0f); // beside the host's spawn, not inside them
        GlobalPosition = Grid.ToProxy(spawn + Vector3.Up * 0.95f);
        _body = CrewBody.Create(PeerId);
        AddChild(_body);
    }

    /// <summary>Latest input from the client. Older (reordered) packets are dropped; values are clamped.</summary>
    public void SetInput(uint seq, Vector2 move, float yaw, bool jump)
    {
        if (_anyInput && (int)(seq - _lastSeq) <= 0) return;
        _anyInput = true;
        _lastSeq = seq;
        if (!float.IsFinite(move.X) || !float.IsFinite(move.Y) || !float.IsFinite(yaw)) return;
        _move = move.LimitLength(1f);
        Yaw = Mathf.Wrap(yaw, -Mathf.Pi, Mathf.Pi);
        _jump |= jump;
    }

    public override void _PhysicsProcess(double delta)
    {
        float dt = (float)delta;
        var felt = Grid.FeltAcceleration;
        var v = Velocity;
        bool weightless = Grid.BaseGravity < 0.1f;
        MotionMode = weightless ? MotionModeEnum.Floating : MotionModeEnum.Grounded;
        var wish = new Basis(Vector3.Up, Yaw) * new Vector3(_move.X, 0f, _move.Y) * WalkSpeed;
        if (weightless) v = v.MoveToward(wish * 0.5f, FloatAcceleration * dt); // shortcut: crew float in the yaw plane only
        else if (IsOnFloor())
        {
            var horizontal = new Vector3(v.X, 0f, v.Z).MoveToward(wish, GroundAcceleration * dt);
            v = new Vector3(horizontal.X, _jump ? JumpSpeed : v.Y, horizontal.Z);
        }
        _jump = false;
        Velocity = v + felt * dt;
        MoveAndSlide();
        _animMoveSpeed = weightless ? new Vector3(v.X, 0f, v.Z).Length() : _move.Length() * WalkSpeed;
    }

    public override void _Process(double delta)
    {
        _body.GlobalTransform = Grid.Host.GetGlobalTransformInterpolated() * new Transform3D(new Basis(Vector3.Up, Yaw), ShipLocal);
        _body.Animate((float)delta, _animMoveSpeed, IsOnFloor(), Grid.BaseGravity < 0.1f);
    }

    /// <summary>Opens or shuts the nearest door within reach (the one interaction crew have in this slice).</summary>
    public bool ToggleNearestDoor()
    {
        var here = ShipLocal;
        var shipInverse = Grid.Host.GlobalTransform.AffineInverse();
        var door = Grid.Host.FindChildren("*", nameof(Door), true, false).OfType<Door>()
            .Select(d => (Door: d, Distance: (shipInverse * d.GlobalPosition).DistanceTo(here)))
            .Where(d => d.Distance <= DoorReachM).OrderBy(d => d.Distance).Select(d => d.Door).FirstOrDefault();
        door?.Toggle();
        return door != null;
    }
}

/// <summary>The stand-in body for crew seen by others (procedural spacesuit, no art asset yet).</summary>
public static class CrewBody
{
    /// <summary>Creates a crew model; <paramref name="peerId"/> picks a color variant so crew are distinguishable.</summary>
    public static PlayerModelRig Create(long peerId = 1) => PlayerModel.Build(PlayerModel.StyleFor(peerId));
}

/// <summary>Animated rig nodes for a procedural player model.</summary>
public sealed partial class PlayerModelRig : Node3D
{
    public Node3D Hips = null!;
    public Node3D Torso = null!;
    public Node3D Head = null!;
    public Node3D ArmL = null!;
    public Node3D ArmR = null!;
    public Node3D LegL = null!;
    public Node3D LegR = null!;
    public Node3D Pack = null!;

    float _phase;
    Vector3 _hipsBase;
    Vector3 _torsoBase;
    Vector3 _headBase;
    Vector3 _packBase;

    public void Configure(Node3D hips, Node3D torso, Node3D head, Node3D armL, Node3D armR, Node3D legL, Node3D legR, Node3D pack)
    {
        Hips = hips; Torso = torso; Head = head; ArmL = armL; ArmR = armR; LegL = legL; LegR = legR; Pack = pack;
        _hipsBase = Hips.Position; _torsoBase = Torso.Position; _headBase = Head.Position; _packBase = Pack.Position;
    }

    /// <summary>Drives a simple walk/idle/float animation from movement state (code-driven, no imported clips).</summary>
    public void Animate(float dt, float moveSpeed, bool onFloor, bool weightless)
    {
        float speed = Mathf.Clamp(moveSpeed / 3.2f, 0f, 1f);
        float walk = onFloor && !weightless ? speed : 0f;
        float bob = weightless ? 0.02f : (0.01f + walk * 0.035f);
        float swing = weightless ? 0.15f : walk * 0.7f;
        float freq = weightless ? 1.2f : (1.8f + walk * 5.5f);
        _phase += dt * freq * Mathf.Tau;

        float s = Mathf.Sin(_phase);
        float c = Mathf.Cos(_phase);

        Hips.Position = _hipsBase + new Vector3(0f, Mathf.Abs(s) * bob * 0.3f, 0f);
        Torso.Position = _torsoBase + new Vector3(0f, Mathf.Abs(s) * bob, 0f);
        Torso.Rotation = new Vector3(weightless ? -0.08f : walk * 0.06f, 0f, s * walk * 0.04f);
        Head.Position = _headBase + new Vector3(0f, Mathf.Abs(c) * bob * 0.5f, 0f);
        Head.Rotation = new Vector3(weightless ? -0.05f : walk * -0.05f, 0f, 0f);

        ArmL.Rotation = new Vector3(s * swing, 0f, 0.08f + (weightless ? 0.15f : 0f));
        ArmR.Rotation = new Vector3(-s * swing, 0f, -0.08f - (weightless ? 0.15f : 0f));
        LegL.Rotation = new Vector3(-s * swing * 0.9f, 0f, 0f);
        LegR.Rotation = new Vector3(s * swing * 0.9f, 0f, 0f);

        // Backpack bobs slightly; in zero-g let limbs drift outward a bit more.
        Pack.Position = _packBase + new Vector3(0f, Mathf.Abs(s) * bob * 0.4f, weightless ? 0.01f : 0f);
        if (weightless)
        {
            ArmL.Rotation = new Vector3(0.25f + s * 0.08f, 0f, 0.35f);
            ArmR.Rotation = new Vector3(0.25f - s * 0.08f, 0f, -0.35f);
            LegL.Rotation = new Vector3(0.10f - c * 0.05f, 0f, 0.06f);
            LegR.Rotation = new Vector3(-0.05f + c * 0.05f, 0f, -0.06f);
        }
    }
}

/// <summary>
/// Simple procedural player model: a spacesuited figure sized to match the 1.8 m character capsule.
/// Built from primitives so it works without imported art assets. Supports color variants.
/// </summary>
public static class PlayerModel
{
    public readonly record struct Style(Color Suit, Color Trim, Color Accent, Color VisorGlow, string Name);

    public static readonly Style[] Styles =
    {
        new(new Color(0.82f, 0.83f, 0.84f), new Color(0.18f, 0.20f, 0.24f), new Color(0.90f, 0.45f, 0.12f), new Color(0.20f, 0.55f, 0.80f), "Standard"),
        new(new Color(0.78f, 0.80f, 0.86f), new Color(0.16f, 0.22f, 0.30f), new Color(0.25f, 0.70f, 0.95f), new Color(0.25f, 0.70f, 0.95f), "Pilot"),
        new(new Color(0.86f, 0.80f, 0.72f), new Color(0.30f, 0.24f, 0.18f), new Color(0.95f, 0.72f, 0.20f), new Color(0.95f, 0.72f, 0.30f), "Engineer"),
        new(new Color(0.74f, 0.82f, 0.76f), new Color(0.18f, 0.28f, 0.22f), new Color(0.35f, 0.85f, 0.55f), new Color(0.35f, 0.85f, 0.60f), "Medic"),
        new(new Color(0.70f, 0.72f, 0.76f), new Color(0.22f, 0.18f, 0.20f), new Color(0.90f, 0.30f, 0.30f), new Color(0.95f, 0.35f, 0.35f), "Security"),
    };

    public static Style StyleFor(long peerId)
    {
        int index = (int)((ulong)(peerId < 0 ? -peerId : peerId) % (ulong)Styles.Length);
        return Styles[index];
    }

    public static PlayerModelRig Build(Style style)
    {
        var root = new PlayerModelRig { Name = $"PlayerModel_{style.Name}", TopLevel = true };

        var suit = new StandardMaterial3D { AlbedoColor = style.Suit, Roughness = 0.55f, Metallic = 0.15f };
        var trim = new StandardMaterial3D { AlbedoColor = style.Trim, Roughness = 0.7f, Metallic = 0.1f };
        var accent = new StandardMaterial3D { AlbedoColor = style.Accent, Roughness = 0.6f, Metallic = 0.05f };
        var visor = new StandardMaterial3D { AlbedoColor = new Color(0.08f, 0.12f, 0.16f), Roughness = 0.1f, Metallic = 0.6f, EmissionEnabled = true, Emission = style.VisorGlow, EmissionEnergyMultiplier = 0.35f };

        // Pivot nodes for animation (positions are local to the model root).
        var hips = new Node3D { Name = "Hips", Position = new Vector3(0f, -0.18f, 0f) };
        var torso = new Node3D { Name = "TorsoPivot", Position = new Vector3(0f, 0.02f, 0f) };
        var head = new Node3D { Name = "HeadPivot", Position = new Vector3(0f, 0.40f, 0f) };
        var armL = new Node3D { Name = "ArmLPivot", Position = new Vector3(-0.28f, 0.22f, 0f) };
        var armR = new Node3D { Name = "ArmRPivot", Position = new Vector3(0.28f, 0.22f, 0f) };
        var legL = new Node3D { Name = "LegLPivot", Position = new Vector3(-0.10f, -0.18f, 0f) };
        var legR = new Node3D { Name = "LegRPivot", Position = new Vector3(0.10f, -0.18f, 0f) };
        var pack = new Node3D { Name = "PackPivot", Position = new Vector3(0f, 0.06f, 0.18f) };
        root.AddChild(hips); root.AddChild(torso); root.AddChild(head);
        root.AddChild(armL); root.AddChild(armR); root.AddChild(legL); root.AddChild(legR); root.AddChild(pack);

        // Lower body / legs
        hips.AddChild(Part("Lower", new BoxMesh { Size = new Vector3(0.38f, 0.46f, 0.24f), Material = suit }, new Vector3(0f, -0.10f, 0f)));
        hips.AddChild(Part("Belt", new BoxMesh { Size = new Vector3(0.44f, 0.08f, 0.28f), Material = accent }, new Vector3(0f, 0.14f, 0f)));
        legL.AddChild(Part("LegL", new BoxMesh { Size = new Vector3(0.14f, 0.42f, 0.16f), Material = suit }, new Vector3(0f, -0.21f, 0f)));
        legL.AddChild(Part("BootL", new BoxMesh { Size = new Vector3(0.16f, 0.12f, 0.24f), Material = trim }, new Vector3(0f, -0.46f, 0.03f)));
        legR.AddChild(Part("LegR", new BoxMesh { Size = new Vector3(0.14f, 0.42f, 0.16f), Material = suit }, new Vector3(0f, -0.21f, 0f)));
        legR.AddChild(Part("BootR", new BoxMesh { Size = new Vector3(0.16f, 0.12f, 0.24f), Material = trim }, new Vector3(0f, -0.46f, 0.03f)));

        // Torso / gear
        torso.AddChild(Part("Torso", new BoxMesh { Size = new Vector3(0.42f, 0.48f, 0.26f), Material = suit }, new Vector3(0f, 0.12f, 0f)));
        torso.AddChild(Part("Shoulders", new BoxMesh { Size = new Vector3(0.56f, 0.14f, 0.26f), Material = trim }, new Vector3(0f, 0.36f, 0f)));
        torso.AddChild(Part("Badge", new BoxMesh { Size = new Vector3(0.10f, 0.05f, 0.02f), Material = accent }, new Vector3(0f, 0.20f, -0.14f)));
        pack.AddChild(Part("Pack", new BoxMesh { Size = new Vector3(0.30f, 0.38f, 0.16f), Material = trim }, Vector3.Zero));

        // Arms
        armL.AddChild(Part("ArmL", new BoxMesh { Size = new Vector3(0.12f, 0.34f, 0.14f), Material = suit }, new Vector3(0f, -0.17f, 0f)));
        armL.AddChild(Part("GloveL", new BoxMesh { Size = new Vector3(0.13f, 0.10f, 0.15f), Material = trim }, new Vector3(0f, -0.38f, 0f)));
        armR.AddChild(Part("ArmR", new BoxMesh { Size = new Vector3(0.12f, 0.34f, 0.14f), Material = suit }, new Vector3(0f, -0.17f, 0f)));
        armR.AddChild(Part("GloveR", new BoxMesh { Size = new Vector3(0.13f, 0.10f, 0.15f), Material = trim }, new Vector3(0f, -0.38f, 0f)));

        // Head
        head.AddChild(Part("Neck", new CylinderMesh { TopRadius = 0.10f, BottomRadius = 0.12f, Height = 0.08f, Material = trim }, new Vector3(0f, -0.08f, 0f)));
        head.AddChild(Part("Helmet", new SphereMesh { Radius = 0.20f, Height = 0.40f, Material = suit }, new Vector3(0f, 0.12f, 0f)));
        head.AddChild(Part("Visor", new BoxMesh { Size = new Vector3(0.26f, 0.14f, 0.10f), Material = visor }, new Vector3(0f, 0.14f, -0.14f)));

        root.Configure(hips, torso, head, armL, armR, legL, legR, pack);
        return root;
    }

    static MeshInstance3D Part(string name, Mesh mesh, Vector3 position) => new()
    {
        Name = name,
        Mesh = mesh,
        Position = position,
    };
}
