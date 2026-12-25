using System;
using ByteNOVA.Networking;
using ByteNOVA.Networking.Replication;
using Godot;

namespace ByteNOVA.Gameplay.Player;

/// <summary>
/// The player's own spacesuit, drawn in first person like Star Citizen: look down to see your chest, legs and boots;
/// seated, your gloved hands rest on the throttle and stick; on EVA your arms and legs float with the suit.
/// Uses the same procedural Pilot suit style as <see cref="PlayerModel"/> so what others see matches what you wear.
/// Everything lives on a dedicated visual layer that only <c>PlayerEyes</c> sees (never cockpit MFDs or other cameras).
/// F2 hides or shows the body.
/// </summary>
public partial class FirstPersonBody : Node3D
{
    /// <summary>Visual layer 20: the local player's body, plus this bit on the camera and scene lights.</summary>
    public const uint ViewLayer = 1u << 19;

    const float UpperArm = 0.34f, Forearm = 0.34f, Thigh = 0.40f, Shin = 0.38f;

    [Export] public PlayerCharacter Player { get; set; } = null!;
    public bool Enabled { get; private set; } = true;

    Camera3D _eyes = null!;
    Node3D _root = null!, _pelvis = null!, _torso = null!;
    Limb _upperArmL = null!, _upperArmR = null!, _forearmL = null!, _forearmR = null!;
    Limb _thighL = null!, _thighR = null!, _shinL = null!, _shinR = null!;
    Node3D _handL = null!, _handR = null!, _bootL = null!, _bootR = null!;
    MeshInstance3D _kneeL = null!, _kneeR = null!, _cuffL = null!, _cuffR = null!;
    MeshInstance3D _nozzleL = null!, _nozzleR = null!;
    StandardMaterial3D _thrusterMat = null!;

    float _time, _phase, _walkBlend;
    Vector3? _lastOwnLocal;
    NetSync? _sync;

    /// <summary>NetSync is added by GameBootstrap after the scene's children are ready, so resolve it lazily.</summary>
    NetSync? Sync => _sync ??= GetParent().GetParent()?.GetNodeOrNull<NetSync>("NetSync");

    public override void _Ready()
    {
        ProcessPriority = 10; // after PlayerCharacter / EvaController place the eyes
        _eyes = (Camera3D)GetParent();
        Build();
        EnableViewLayerOnLights();
        GetTree().NodeAdded += OnNodeAdded;
    }

    public override void _ExitTree() => GetTree().NodeAdded -= OnNodeAdded;

    public override void _UnhandledInput(InputEvent e)
    {
        if (!GetTree().Paused && e.IsActionPressed("toggle_body")) Toggle();
    }

    public void Toggle()
    {
        Enabled = !Enabled;
        Visible = Enabled;
    }

    public override void _Process(double delta)
    {
        if (!Enabled || Player == null) return;
        float dt = (float)delta;
        _time += dt;
        PlaceRoot(Player.State);
        Pose pose = Player.State switch
        {
            PlayerCharacter.Mode.Seated => SeatedPose(),
            PlayerCharacter.Mode.Eva => EvaPose(),
            _ => OnFootPose(dt),
        };
        Apply(pose);
    }

    // ---------------------------------------------------------------- placement

    /// <summary>Anchors the suit to the body/seat in world space, counter-rotating head pitch and free look.</summary>
    void PlaceRoot(PlayerCharacter.Mode mode)
    {
        Transform3D desired;
        if (NetSession.IsClient)
        {
            // The client's camera rides a replicated crew body; derive the deck-upright frame from its look angles.
            float yaw = Sync?.ClientYaw ?? 0f;
            float pitch = Sync?.ClientPitch ?? 0f;
            var shipBasis = _eyes.GlobalBasis * Basis.FromEuler(new Vector3(pitch, yaw, 0f)).Inverse();
            desired = new Transform3D(shipBasis * new Basis(Vector3.Up, yaw), _eyes.GlobalTransform.Origin);
        }
        else if (mode == PlayerCharacter.Mode.Seated && Player.Seat != null)
        {
            desired = Player.Interior.Host.GetGlobalTransformInterpolated() * Player.Seat.EyeShipLocal;
        }
        else if (mode == PlayerCharacter.Mode.Eva)
        {
            desired = Player.Eva.GetGlobalTransformInterpolated().TranslatedLocal(new Vector3(0f, 0.65f, 0f));
        }
        else
        {
            var host = Player.Interior.Host.GetGlobalTransformInterpolated();
            // Un-bobbed eye point so walking head bob moves the view against a steady body.
            var anchor = Player.Interior.ToShipLocal(Player.GetGlobalTransformInterpolated().Origin) + Vector3.Up * Player.EyeHeight;
            desired = new Transform3D(host.Basis * new Basis(Vector3.Up, Player.LookYaw), host * anchor);
        }
        _root.GlobalTransform = desired;
    }

    // ---------------------------------------------------------------- poses (eye-local: +X right, +Y up, -Z forward)

    readonly record struct Pose(
        Vector3 Hips, Vector3 Chest, Vector3 ShoulderL, Vector3 ShoulderR,
        Vector3 HipL, Vector3 HipR, Vector3 HandL, Vector3 HandR,
        Vector3 AnkleL, Vector3 AnkleR, Vector3 ArmPoleL, Vector3 ArmPoleR,
        Vector3 LegPoleL, Vector3 LegPoleR, bool Thrusting);

    Pose OnFootPose(float dt)
    {
        bool weightless = Player.Interior.BaseGravity < 0.1f;
        float speed;
        if (NetSession.IsClient)
        {
            // The client's Player node is disabled; measure walking from the replicated own crew position.
            var now = Sync?.OwnCrewLocal;
            speed = now is { } a && _lastOwnLocal is { } b
                ? new Vector2(a.X - b.X, a.Z - b.Z).Length() / Mathf.Max(dt, 1e-4f)
                : 0f;
            _lastOwnLocal = now;
        }
        else speed = new Vector3(Player.Velocity.X, 0f, Player.Velocity.Z).Length();
        float target = weightless ? 0f : Mathf.Clamp(speed / Player.WalkSpeed, 0f, 1f);
        _walkBlend = Mathf.MoveToward(_walkBlend, target, dt * 4f);
        _phase += dt * (1.2f + speed * 1.5f) * Mathf.Tau;
        float s = Mathf.Sin(_phase) * _walkBlend;
        float drift = weightless ? MathF.Sin(_time * 1.1f) : 0f;

        var hips = new Vector3(0f, -0.88f, 0.05f - 0.03f * _walkBlend);
        var chest = new Vector3(0f, -0.51f, 0.04f - 0.05f * _walkBlend);
        var handL = new Vector3(-0.32f, -0.38f, -0.54f - s * 0.09f);
        var handR = new Vector3(0.32f, -0.38f, -0.54f + s * 0.09f);
        var ankleL = new Vector3(-0.13f, -1.62f + MathF.Max(0f, s) * 0.07f, 0.02f - s * 0.24f);
        var ankleR = new Vector3(0.13f, -1.62f + MathF.Max(0f, -s) * 0.07f, 0.02f + s * 0.24f);
        if (weightless)
        {
            handL = new Vector3(-0.38f, -0.38f + drift * 0.05f, -0.34f);
            handR = new Vector3(0.38f, -0.38f - drift * 0.05f, -0.34f);
            ankleL = new Vector3(-0.19f, -1.52f + drift * 0.05f, -drift * 0.08f);
            ankleR = new Vector3(0.19f, -1.52f - drift * 0.05f, drift * 0.08f);
        }
        return new Pose(
            hips, chest, chest + new Vector3(-0.27f, 0.21f, 0f), chest + new Vector3(0.27f, 0.21f, 0f),
            hips + new Vector3(-0.13f, -0.02f, 0f), hips + new Vector3(0.13f, -0.02f, 0f),
            handL, handR, ankleL, ankleR,
            new Vector3(-0.25f, -1f, 0.35f), new Vector3(0.25f, -1f, 0.35f),
            Vector3.Forward, Vector3.Forward, false);
    }

    Pose SeatedPose()
    {
        // Hands follow the real Kestrel controls: left throttle at (-0.85,-0.49,-0.15), right stick at (0.85,-0.45,-0.12).
        var stick = Player.FlightInput.VirtualStick;
        float throttle = Input.GetAxis("thrust_forward", "thrust_back");
        var hips = new Vector3(0f, -0.78f, -0.05f);
        var chest = new Vector3(0f, -0.50f, 0.02f);
        return new Pose(
            hips, chest, chest + new Vector3(-0.27f, 0.22f, 0.02f), chest + new Vector3(0.27f, 0.22f, 0.02f),
            hips + new Vector3(-0.13f, -0.02f, 0f), hips + new Vector3(0.13f, -0.02f, 0f),
            new Vector3(-0.54f, -0.40f, -0.55f - throttle * 0.06f),
            new Vector3(0.54f + stick.X * 0.04f, -0.40f + stick.Y * 0.04f, -0.55f),
            new Vector3(-0.16f, -0.92f, -0.78f), new Vector3(0.16f, -0.92f, -0.78f),
            new Vector3(-0.3f, -1f, 0.2f), new Vector3(0.3f, -1f, 0.2f),
            new Vector3(0f, -0.2f, -1f), new Vector3(0f, -0.2f, -1f), false);
    }

    Pose EvaPose()
    {
        float drift = MathF.Sin(_time * 1.2f);
        float sway = MathF.Cos(_time * 0.8f);
        var hips = new Vector3(0f, -0.85f, 0.06f);
        var chest = new Vector3(0f, -0.48f + drift * 0.01f, 0.05f);
        return new Pose(
            hips, chest, chest + new Vector3(-0.28f, 0.20f, 0.02f), chest + new Vector3(0.28f, 0.20f, 0.02f),
            hips + new Vector3(-0.13f, -0.02f, 0f), hips + new Vector3(0.13f, -0.02f, 0f),
            new Vector3(-0.44f, -0.30f + drift * 0.05f, -0.36f - sway * 0.03f),
            new Vector3(0.44f, -0.30f - drift * 0.05f, -0.36f + sway * 0.03f),
            new Vector3(-0.19f, -1.52f + drift * 0.06f, -sway * 0.08f),
            new Vector3(0.19f, -1.52f - drift * 0.06f, sway * 0.08f),
            new Vector3(-0.6f, -1f, 0.2f), new Vector3(0.6f, -1f, 0.2f),
            Vector3.Forward, Vector3.Forward, Player.Eva.Command.LengthSquared() > 0.01f);
    }

    // ---------------------------------------------------------------- articulation

    void Apply(Pose p)
    {
        var world = _root.GlobalBasis;
        _pelvis.GlobalTransform = new Transform3D(world, _root.GlobalTransform * p.Hips);
        var torsoBasis = world * AlignY((p.ShoulderL + p.ShoulderR) * 0.5f - p.Chest);
        _torso.GlobalTransform = new Transform3D(torsoBasis, _root.GlobalTransform * p.Chest);

        var elbowL = Joint(p.ShoulderL, p.HandL, UpperArm, Forearm, p.ArmPoleL);
        var elbowR = Joint(p.ShoulderR, p.HandR, UpperArm, Forearm, p.ArmPoleR);
        _upperArmL.Set(p.ShoulderL, elbowL);
        _upperArmR.Set(p.ShoulderR, elbowR);
        _forearmL.Set(elbowL, p.HandL);
        _forearmR.Set(elbowR, p.HandR);
        PlaceRing(_cuffL, elbowL, p.HandL, 0.86f);
        PlaceRing(_cuffR, elbowR, p.HandR, 0.86f);
        _handL.GlobalTransform = new Transform3D(world * AlignY(p.HandL - elbowL), _root.GlobalTransform * p.HandL);
        _handR.GlobalTransform = new Transform3D(world * AlignY(p.HandR - elbowR), _root.GlobalTransform * p.HandR);

        var kneeL = Joint(p.HipL, p.AnkleL, Thigh, Shin, p.LegPoleL);
        var kneeR = Joint(p.HipR, p.AnkleR, Thigh, Shin, p.LegPoleR);
        _thighL.Set(p.HipL, kneeL);
        _thighR.Set(p.HipR, kneeR);
        _shinL.Set(kneeL, p.AnkleL);
        _shinR.Set(kneeR, p.AnkleR);
        _kneeL.GlobalTransform = new Transform3D(world, _root.GlobalTransform * (kneeL + new Vector3(0f, 0f, -0.07f)));
        _kneeR.GlobalTransform = new Transform3D(world, _root.GlobalTransform * (kneeR + new Vector3(0f, 0f, -0.07f)));
        _bootL.GlobalTransform = new Transform3D(world, _root.GlobalTransform * p.AnkleL);
        _bootR.GlobalTransform = new Transform3D(world, _root.GlobalTransform * p.AnkleR);

        _thrusterMat.EmissionEnergyMultiplier = p.Thrusting ? 3.0f : 0.2f;
        _nozzleL.Visible = _nozzleR.Visible = Player.State == PlayerCharacter.Mode.Eva;
    }

    /// <summary>Two-bone IK: returns the elbow or knee on the side of <paramref name="pole"/>.</summary>
    static Vector3 Joint(Vector3 from, Vector3 to, float upper, float lower, Vector3 pole)
    {
        Vector3 delta = to - from;
        float reach = delta.Length();
        if (reach < 0.001f) return from + Vector3.Down * upper;
        float d = Mathf.Clamp(reach, 0.001f, upper + lower - 0.001f);
        Vector3 dir = delta / reach;
        float a = (upper * upper - lower * lower + d * d) / (2f * d);
        float h = Mathf.Sqrt(Mathf.Max(0f, upper * upper - a * a));
        var side = pole - dir * pole.Dot(dir);
        if (side.LengthSquared() < 1e-6f) side = Vector3.Up - dir * dir.Y;
        return from + dir * a + side.Normalized() * h;
    }

    /// <summary>Rotation aligning the mesh's local +Y with <paramref name="dir"/>.</summary>
    static Basis AlignY(Vector3 dir)
    {
        dir = dir.Normalized();
        float angle = Vector3.Up.AngleTo(dir);
        var axis = Vector3.Up.Cross(dir);
        return axis.LengthSquared() < 1e-8f
            ? (dir.Y > 0f ? Basis.Identity : new Basis(Vector3.Right, Mathf.Pi))
            : new Basis(axis.Normalized(), angle);
    }

    /// <summary>Places a ring or cuff a fraction <paramref name="t"/> along a limb from <paramref name="from"/> to <paramref name="to"/>.</summary>
    static void PlaceRing(MeshInstance3D mesh, Vector3 from, Vector3 to, float t)
    {
        mesh.Position = from.Lerp(to, t);
        mesh.Basis = AlignY(from - to);
    }

    // ---------------------------------------------------------------- build

    void Build()
    {
        // Match the suit other peers see for this player's replicated crew body.
        var style = PlayerModel.StyleFor(Multiplayer.GetUniqueId());
        var suit = MakeMaterial(style.Suit, 0.55f, 0.15f);
        var trim = MakeMaterial(style.Trim, 0.7f, 0.25f);
        var accent = MakeMaterial(style.Accent, 0.4f, 0.1f, 0.35f);
        var rubber = MakeMaterial(new Color(0.08f, 0.09f, 0.11f), 0.9f, 0.05f);
        var metal = MakeMaterial(new Color(0.45f, 0.48f, 0.52f), 0.35f, 0.8f);
        _thrusterMat = MakeMaterial(style.VisorGlow, 0.3f, 0.1f, 0.2f);

        _root = new Node3D { Name = "BodyRoot" };
        AddChild(_root);
        _pelvis = new Node3D { Name = "Pelvis" };
        _torso = new Node3D { Name = "Torso" };
        _root.AddChild(_pelvis);
        _root.AddChild(_torso);

        // Hips, belt and utility pouches
        Mesh(_pelvis, "Lower", new BoxMesh { Size = new Vector3(0.38f, 0.22f, 0.25f), Material = suit }, new Vector3(0f, -0.02f, 0f));
        Mesh(_pelvis, "Belt", new BoxMesh { Size = new Vector3(0.42f, 0.07f, 0.28f), Material = trim }, new Vector3(0f, 0.10f, 0f));
        Mesh(_pelvis, "Buckle", new BoxMesh { Size = new Vector3(0.08f, 0.05f, 0.02f), Material = metal }, new Vector3(0f, 0.10f, -0.15f));
        for (int side = -1; side <= 1; side += 2)
            Mesh(_pelvis, $"Pouch{side}", new BoxMesh { Size = new Vector3(0.09f, 0.11f, 0.07f), Material = trim },
                new Vector3(side * 0.21f, 0.02f, 0.01f));

        // Chest, shoulder pads, collar and life-support pack
        Mesh(_torso, "Chest", new BoxMesh { Size = new Vector3(0.42f, 0.46f, 0.26f), Material = suit }, Vector3.Zero);
        Mesh(_torso, "ChestPlate", new BoxMesh { Size = new Vector3(0.30f, 0.24f, 0.04f), Material = trim }, new Vector3(0f, 0.04f, -0.14f));
        Mesh(_torso, "ChestStatus", new BoxMesh { Size = new Vector3(0.10f, 0.035f, 0.015f), Material = accent }, new Vector3(-0.09f, 0.11f, -0.165f));
        Mesh(_torso, "Collar", new CylinderMesh { TopRadius = 0.115f, BottomRadius = 0.135f, Height = 0.08f, Material = rubber }, new Vector3(0f, 0.28f, 0f));
        Mesh(_torso, "Pack", new BoxMesh { Size = new Vector3(0.30f, 0.36f, 0.15f), Material = trim }, new Vector3(0f, 0.02f, 0.20f));
        Mesh(_torso, "PackStripe", new BoxMesh { Size = new Vector3(0.04f, 0.28f, 0.01f), Material = accent }, new Vector3(0f, 0.02f, 0.28f));
        for (int side = -1; side <= 1; side += 2)
        {
            Mesh(_torso, $"ShoulderPad{side}", new SphereMesh { Radius = 0.095f, Height = 0.19f, Material = trim },
                new Vector3(side * 0.25f, 0.21f, 0f));
            Mesh(_torso, $"ShoulderStripe{side}", new BoxMesh { Size = new Vector3(0.02f, 0.10f, 0.14f), Material = accent },
                new Vector3(side * 0.31f, 0.21f, 0f));
            var nozzle = Mesh(_torso, $"PackNozzle{side}", new CylinderMesh { TopRadius = 0.035f, BottomRadius = 0.05f, Height = 0.09f, Material = _thrusterMat },
                new Vector3(side * 0.09f, -0.19f, 0.21f));
            if (side < 0) _nozzleL = nozzle; else _nozzleR = nozzle;
        }

        // Articulated limbs
        _upperArmL = new Limb(_root, "UpperArmL", 0.065f, UpperArm, suit);
        _upperArmR = new Limb(_root, "UpperArmR", 0.065f, UpperArm, suit);
        _forearmL = new Limb(_root, "ForearmL", 0.056f, Forearm, suit);
        _forearmR = new Limb(_root, "ForearmR", 0.056f, Forearm, suit);
        _thighL = new Limb(_root, "ThighL", 0.085f, Thigh, suit);
        _thighR = new Limb(_root, "ThighR", 0.085f, Thigh, suit);
        _shinL = new Limb(_root, "ShinL", 0.072f, Shin, suit);
        _shinR = new Limb(_root, "ShinR", 0.072f, Shin, suit);

        _cuffL = Ring(_root, "CuffL", 0.064f, 0.055f, trim);
        _cuffR = Ring(_root, "CuffR", 0.064f, 0.055f, trim);
        _kneeL = Mesh(_root, "KneePadL", new BoxMesh { Size = new Vector3(0.13f, 0.11f, 0.06f), Material = trim }, Vector3.Zero);
        _kneeR = Mesh(_root, "KneePadR", new BoxMesh { Size = new Vector3(0.13f, 0.11f, 0.06f), Material = trim }, Vector3.Zero);

        _handL = BuildGlove("GloveL", suit, trim, rubber, accent);
        _handR = BuildGlove("GloveR", suit, trim, rubber, accent);
        _root.AddChild(_handL);
        _root.AddChild(_handR);
        _bootL = BuildBoot("BootL", trim, rubber, accent);
        _bootR = BuildBoot("BootR", trim, rubber, accent);
        _root.AddChild(_bootL);
        _root.AddChild(_bootR);
    }

    Node3D BuildGlove(string name, Material suit, Material trim, Material rubber, Material accent)
    {
        var hand = new Node3D { Name = name };
        Mesh(hand, "Palm", new BoxMesh { Size = new Vector3(0.105f, 0.11f, 0.075f), Material = rubber }, new Vector3(0f, 0.02f, 0f));
        Mesh(hand, "Back", new BoxMesh { Size = new Vector3(0.095f, 0.06f, 0.065f), Material = suit }, new Vector3(0f, 0f, -0.01f));
        Mesh(hand, "WristStrip", new BoxMesh { Size = new Vector3(0.10f, 0.02f, 0.075f), Material = accent }, new Vector3(0f, -0.04f, 0f));
        for (int i = -1; i <= 1; i++)
            Mesh(hand, $"Finger{i}", new BoxMesh { Size = new Vector3(0.026f, 0.075f, 0.032f), Material = rubber },
                new Vector3(i * 0.031f, 0.095f, 0f));
        Mesh(hand, "Thumb", new BoxMesh { Size = new Vector3(0.028f, 0.06f, 0.032f), Material = trim },
            new Vector3(-0.062f, 0.045f, -0.02f));
        return hand;
    }

    Node3D BuildBoot(string name, Material trim, Material rubber, Material accent)
    {
        var boot = new Node3D { Name = name };
        Mesh(boot, "Upper", new BoxMesh { Size = new Vector3(0.15f, 0.13f, 0.18f), Material = rubber }, new Vector3(0f, -0.05f, -0.04f));
        Mesh(boot, "Toe", new BoxMesh { Size = new Vector3(0.145f, 0.10f, 0.14f), Material = trim }, new Vector3(0f, -0.07f, -0.15f));
        Mesh(boot, "Sole", new BoxMesh { Size = new Vector3(0.16f, 0.03f, 0.32f), Material = rubber }, new Vector3(0f, -0.12f, -0.09f));
        Mesh(boot, "Trim", new BoxMesh { Size = new Vector3(0.152f, 0.02f, 0.04f), Material = accent }, new Vector3(0f, -0.03f, -0.12f));
        return boot;
    }

    static StandardMaterial3D MakeMaterial(Color color, float roughness, float metallic, float emission = 0f) => new()
    {
        AlbedoColor = color,
        Roughness = roughness,
        Metallic = metallic,
        // A touch of self-lighting keeps the suit readable in a dark cabin or unlit shadow.
        EmissionEnabled = true,
        Emission = color,
        EmissionEnergyMultiplier = emission > 0f ? emission : 0.06f,
    };

    MeshInstance3D Mesh(Node3D parent, string name, Godot.Mesh mesh, Vector3 position)
    {
        var part = new MeshInstance3D
        {
            Name = name,
            Mesh = mesh,
            Position = position,
            Layers = ViewLayer,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        parent.AddChild(part);
        return part;
    }

    MeshInstance3D Ring(Node3D parent, string name, float radius, float height, Material material) =>
        Mesh(parent, name, new CylinderMesh { TopRadius = radius, BottomRadius = radius, Height = height, RadialSegments = 12, Material = material }, Vector3.Zero);

    /// <summary>Bones that stay on the dedicated first-person layer and never cast shadows into the cabin.</summary>
    sealed class Limb
    {
        public readonly MeshInstance3D Mesh;
        public Limb(Node3D parent, string name, float radius, float length, Material material)
        {
            Mesh = new MeshInstance3D
            {
                Name = name,
                Mesh = new CapsuleMesh { Radius = radius, Height = length, RadialSegments = 10, Rings = 6, Material = material },
                Layers = ViewLayer,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            };
            parent.AddChild(Mesh);
        }
        public void Set(Vector3 from, Vector3 to)
        {
            Mesh.Position = (from + to) * 0.5f;
            Mesh.Basis = AlignY(from - to);
        }
    }

    // ---------------------------------------------------------------- visibility

    /// <summary>Lights normally render layer 1 only; include the body's layer so the suit is lit by the scene.</summary>
    void EnableViewLayerOnLights()
    {
        foreach (var node in GetTree().Root.FindChildren("*", nameof(Light3D), true, false))
            if (node is Light3D light) light.LightCullMask |= ViewLayer;
    }

    void OnNodeAdded(Node node)
    {
        if (node is Light3D light) light.LightCullMask |= ViewLayer;
    }
}
