using System;
using System.Linq;
using ByteNOVA.Gameplay.Interaction;
using ByteNOVA.Networking;
using ByteNOVA.Networking.Replication;
using Godot;

namespace ByteNOVA.Gameplay.Player;

/// <summary>
/// The player's own body seen from the eyes (TD-082): one <see cref="SuitBody"/> (the same model co-op crew see) placed so its
/// eye point is the camera. Look down to see your chest, legs and boots walking; seated, your gloved hands are on the
/// throttle and stick and your boots on the pedals; holding interact reaches for the thing in focus; the extinguisher and EVA
/// crates sit in your hands; on EVA the body floats with the pack. The helmet itself only casts a shadow; its rim is drawn at the
/// corners of the view. The body is on a visual layer only <c>PlayerEyes</c> renders (no MFD or other camera sees it) and casts
/// shadows into the cabin. F2 hides or shows it.
/// </summary>
public partial class FirstPersonBody : Node3D
{
    /// <summary>Visual layer 20: the local player's body, plus this bit on the camera and scene lights.</summary>
    public const uint ViewLayer = 1u << 19;
    /// <summary>A tap on interact reaches for this long; holding it keeps the hand there.</summary>
    const float TapReachS = 0.45f;

    [Export] public PlayerCharacter Player { get; set; } = null!;
    public bool Enabled { get; private set; } = true;
    public SuitBody Body { get; private set; } = null!;
    /// <summary>Where the hand is reaching, ship-local (host replicates it to crew views), or null.</summary>
    public Vector3? ReachShipLocal { get; private set; }
    /// <summary>
    /// Visor projection mount: the visor's centre in front of the eyes (-Z = view direction, +Y up), riding the camera so a
    /// projection stays put in the visor whatever the head does. Children render on the first-person layer if given it.
    /// </summary>
    public Node3D VisorMount { get; private set; } = null!;
    /// <summary>The worn suit has a sealed helmet (every player suit does today).</summary>
    public bool HelmetOn => Player.Suit.Helmet;
    /// <summary>The helmet projects onto its visor (TD-089 draws its projection only then).</summary>
    public bool VisorDisplay => Player.Suit.VisorDisplay;
    /// <summary>The suit has a wrist device (TD-089's wrist screen).</summary>
    public bool WristDevice => Player.Suit.WristDevice;
    /// <summary>Raise or lower the left wrist to read its display (<see cref="SuitBody.WristMount"/>).</summary>
    public void RaiseWrist(bool up) => Body.RaiseWrist = up;

    Camera3D _eyes = null!;
    Node3D _rim = null!;
    ExtinguisherStation[] _extinguishers = Array.Empty<ExtinguisherStation>();
    float _tapReach;
    Interactable? _reachFor;
    Vector3? _lastOwnLocal;
    NetSync? _sync;

    /// <summary>NetSync is added by GameBootstrap after the scene's children are ready, so resolve it lazily.</summary>
    public NetSync? Sync => _sync ??= GetParent().GetParent()?.GetNodeOrNull<NetSync>("NetSync");
    /// <summary>The body's velocity in its own frame last frame, m/s (emote rules: walking ends most emotes).</summary>
    public Vector3 LastLocalVelocity { get; private set; }
    /// <summary>The emote wheel and what plays on this body (TD-094).</summary>
    public EmoteController Emotes { get; private set; } = null!;

    public override void _Ready()
    {
        ProcessPriority = 10; // after PlayerCharacter / EvaController place the eyes
        _eyes = (Camera3D)GetParent();
        Body = new SuitBody(Player.Suit, Player.Profile, firstPerson: true, layers: ViewLayer) { TopLevel = true };
        AddChild(Body);
        Player.OutfitChanged += Redress;
        BuildRim();
        Emotes = new EmoteController { Name = "Emotes", Fp = this };
        AddChild(Emotes);
        VisorMount = new Node3D { Name = "VisorMount", Position = new Vector3(0f, 0f, -0.09f) };
        AddChild(VisorMount);
        EnableViewLayerOnLights();
        GetTree().NodeAdded += OnNodeAdded;
        _extinguishers = Player.OwnShip.FindChildren("*", "", true, false).OfType<ExtinguisherStation>().ToArray();
    }

    public override void _ExitTree()
    {
        GetTree().NodeAdded -= OnNodeAdded;
        Player.OutfitChanged -= Redress;
    }

    /// <summary>Changed suits (locker) or became another character (a loaded save): redress and reshape the body.</summary>
    void Redress()
    {
        Body.Shape(Player.Profile);
        Body.Dress(Player.Suit);
    }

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
        if (Player == null) return;
        float dt = (float)delta;
        UpdateRim();
        if (!Enabled) return;
        var mode = Player.State;
        bool client = NetSession.IsClient;
        bool weightless = mode == PlayerCharacter.Mode.OnFoot && Player.Interior.BaseGravity < 0.1f;
        Body.Pose = mode switch
        {
            PlayerCharacter.Mode.Seated => SuitBody.Stance.Seated,
            PlayerCharacter.Mode.Eva => SuitBody.Stance.Float,
            _ when weightless => SuitBody.Stance.Float,
            _ when (client ? Sync?.ClientCrouching : Player.Crouching) == true => SuitBody.Stance.Crouch,
            _ => SuitBody.Stance.Stand,
        };
        Body.Pitch = mode == PlayerCharacter.Mode.OnFoot ? (client ? Sync?.ClientPitch ?? 0f : Player.LookPitch) : 0f;
        Body.Thrusting = mode == PlayerCharacter.Mode.Eva && Player.Eva.Command.LengthSquared() > 0.01f;
        Body.Stick = Player.FlightInput.VirtualStick;
        Body.Throttle = mode == PlayerCharacter.Mode.Seated ? -Input.GetAxis("thrust_forward", "thrust_back") : 0f;
        Body.Carry = mode == PlayerCharacter.Mode.Eva && Player.Eva.Carried != null ? SuitBody.CarryKind.Crate
            : mode != PlayerCharacter.Mode.Eva && _extinguishers.Any(x => x.Carried) ? SuitBody.CarryKind.Extinguisher
            : SuitBody.CarryKind.None;

        Body.GlobalTransform = EyeFrame(mode, client).TranslatedLocal(-Body.Eye);
        UpdateReach(dt, mode);
        LastLocalVelocity = LocalVelocity(mode, client, dt);
        Body.Animate(dt, LastLocalVelocity, mode != PlayerCharacter.Mode.OnFoot || client || Player.IsOnFloor());
    }

    /// <summary>The un-bobbed eye point, upright on the deck (yaw only), in world space.</summary>
    Transform3D EyeFrame(PlayerCharacter.Mode mode, bool client)
    {
        if (client)
        {
            // The client's camera rides a replicated crew body; derive the deck-upright frame from its look angles.
            float yaw = Sync?.ClientYaw ?? 0f, pitch = Sync?.ClientPitch ?? 0f;
            var shipBasis = _eyes.GlobalBasis * Basis.FromEuler(new Vector3(pitch, yaw, 0f)).Inverse();
            return new Transform3D(shipBasis * new Basis(Vector3.Up, yaw), _eyes.GlobalTransform.Origin);
        }
        if (Player.TransitionEyeShipLocal is { } moving) // sitting down / standing up: the body follows the moving head
            return Player.Interior.Host.GetGlobalTransformInterpolated() * moving;
        if (mode == PlayerCharacter.Mode.Seated && Player.Seat != null)
            return Player.Interior.Host.GetGlobalTransformInterpolated() * Player.SeatedEyeShipLocal;
        if (mode == PlayerCharacter.Mode.Eva)
            return Player.Eva.GetGlobalTransformInterpolated().TranslatedLocal(new Vector3(0f, 0.65f, 0f));
        var host = Player.Interior.Host.GetGlobalTransformInterpolated();
        // Un-bobbed eye point so walking head bob moves the view against a steady body.
        var anchor = Player.Interior.ToShipLocal(Player.GetGlobalTransformInterpolated().Origin) + Vector3.Up * Player.CurrentEyeHeight;
        return new Transform3D(host.Basis * new Basis(Vector3.Up, Player.LookYaw), host * anchor);
    }

    Vector3 LocalVelocity(PlayerCharacter.Mode mode, bool client, float dt)
    {
        if (mode != PlayerCharacter.Mode.OnFoot) return Vector3.Zero;
        if (client)
        {
            // The client's Player node is disabled; measure walking from the replicated own crew position.
            var now = Sync?.OwnCrewLocal;
            var v = now is { } a && _lastOwnLocal is { } b ? (a - b) / Mathf.Max(dt, 1e-4f) : Vector3.Zero;
            _lastOwnLocal = now;
            return new Basis(Vector3.Up, Sync?.ClientYaw ?? 0f).Inverse() * v;
        }
        return new Basis(Vector3.Up, Player.LookYaw).Inverse() * Player.Velocity;
    }

    /// <summary>The hand goes to what you are using: held while interact is held on it, a short reach for a tap.</summary>
    void UpdateReach(float dt, PlayerCharacter.Mode mode)
    {
        var focus = mode == PlayerCharacter.Mode.OnFoot && !Player.InputLocked ? Player.Focus : null;
        if (focus != null && Input.IsActionJustPressed("interact")) { _tapReach = TapReachS; _reachFor = focus; }
        _tapReach = MathF.Max(0f, _tapReach - dt);
        if (focus != null && Input.IsActionPressed("interact")) _reachFor = focus;
        else if (_tapReach <= 0f) _reachFor = null;
        if (_reachFor == null || !IsInstanceValid(_reachFor))
        {
            Body.Reach = null;
            ReachShipLocal = null;
            return;
        }
        Body.Reach = Body.GlobalTransform.AffineInverse() * _reachFor.GlobalPosition;
        ReachShipLocal = Player.Interior.Host.GlobalTransform.AffineInverse() * _reachFor.GlobalPosition;
    }

    // ---------------------------------------------------------------- helmet rim

    /// <summary>The helmet's visor frame: a dark ring that just covers the corners of the view (you never see the helmet's inside).</summary>
    void BuildRim()
    {
        _rim = new Node3D { Name = "HelmetRim" };
        AddChild(_rim); // this node sits at the camera's origin
        var ring = new MeshInstance3D
        {
            Name = "Rim",
            Mesh = new TorusMesh
            {
                InnerRadius = 1f, OuterRadius = 1.35f, Rings = 48, RingSegments = 8,
                Material = new StandardMaterial3D { AlbedoColor = new Color(0.05f, 0.055f, 0.06f), Roughness = 0.8f },
            },
            Rotation = new Vector3(Mathf.Pi / 2f, 0f, 0f), // ring faces the eye
            Layers = ViewLayer,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        _rim.AddChild(ring);
    }

    void UpdateRim()
    {
        _rim.Visible = Enabled;
        const float d = 0.08f;  // just beyond the camera's 0.05 m near plane
        const float k = 1.38f;  // an ellipse at √2 just touches the corners; 1.38 trims them
        float half = d * MathF.Tan(Mathf.DegToRad(_eyes.Fov) * 0.5f);
        var size = GetViewport().GetVisibleRect().Size;
        float aspect = size.Y > 0f ? size.X / size.Y : 16f / 9f;
        _rim.Transform = new Transform3D(Basis.FromScale(new Vector3(half * aspect * k, half * k, half * k)), new Vector3(0f, 0f, -d));
    }

    // ---------------------------------------------------------------- visibility

    /// <summary>Lights normally render layer 1 only; include the body's layer so the suit is lit and shadowed by the scene.</summary>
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
