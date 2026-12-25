using ByteNOVA.Gameplay.Interaction;
using ByteNOVA.Gameplay.Ships;
using System.Linq;
using ByteNOVA.Simulation.Crew;
using ByteNOVA.Simulation.Economy;
using Godot;

namespace ByteNOVA.Gameplay.Player;

/// <summary>
/// The player's body outside a ship: a floating capsule in world space (zero g, Newtonian), steered by the suit's
/// thruster pack, looking where the head points (suit gyros hold attitude). Collides with hulls and rocks.
/// </summary>
public partial class EvaController : CharacterBody3D
{
    public const string Group = "eva_suits";
    public override void _EnterTree() => AddToGroup(Group);

    [Export] public PlayerCharacter Player { get; set; } = null!;
    [Export] public Camera3D Eyes { get; set; } = null!;
    [Export] public float LookSensitivity { get; set; } = 0.0025f;
    [Export] public float RollRate { get; set; } = 1.2f;
    /// <summary>How close to a hatch's outer point the player must be to use it.</summary>
    [Export] public float HatchRange { get; set; } = 2.5f;

    /// <summary>The worn suit's thruster pack for this wearer (TD-088); set fresh (full) at each EVA start.</summary>
    public ManeuveringPack Pack { get; private set; } = new();
    public bool Active { get; private set; }
    /// <summary>The vessel the player left, a ship or a wreck (velocity reference, way back in).</summary>
    public RigidBody3D? Ship { get; private set; }
    /// <summary>A hatch in reach that opens: the own ship's, a wreck's or an adrift ship's (HUD prompt).</summary>
    public Airlock? NearHatch { get; private set; }
    /// <summary>The hatch in reach is the own ship's (stow a carried crate there).</summary>
    public bool NearOwnHatch => Player.HasShip && NearHatch?.Ship == Player.OwnShip;
    /// <summary>Read from input each tick unless <see cref="InputEnabled"/> is off (tests drive it directly).</summary>
    public Vector3 Command { get; set; }
    public bool MatchShip { get; set; }
    public bool InputEnabled { get; set; } = true;

    /// <summary>The crate in the player's hands, if any, inside or out (TD-083). Its mass slows the suit's thrusters.</summary>
    public Crate? Carried { get; private set; }
    /// <summary>Last salvage message for the HUD (empty hold, hold full).</summary>
    public string Notice { get; set; } = "";

    PlayerControls Controls => Player.Controls;
    Simulation.Ships.ShipState? _ownState;

    /// <summary>Takes a crate in hand (null: hands empty).</summary>
    public void Carry(Crate? crate)
    {
        Carried = crate;
        Pack.LoadKg = crate is { } c ? (float)(c.Tonnes * 1000) : 0f;
    }

    public override void _Ready()
    {
        MotionMode = MotionModeEnum.Floating;
        CollisionLayer = 1u << 3;
        CollisionMask = 1u; // hulls and rocks
        AddChild(new CollisionShape3D { Shape = new CapsuleShape3D { Radius = 0.35f, Height = 1.8f } });
        SetPhysicsProcess(false);
        Visible = false;
    }

    public void Begin(RigidBody3D vessel, Transform3D at, Vector3 velocity)
    {
        // Idle, this body may have been parked far off by the floating origin (a respawn's recentre): back into play.
        GetTree().CurrentScene.GetNodeOrNull<World.Universe.WorldOrigin>("WorldOrigin")?.Release(this);
        ProcessMode = ProcessModeEnum.Inherit;
        World.Universe.Bubbles.Enter(this, World.Universe.WorldOrigin.Of(vessel));
        Ship = vessel;
        _ownState = Player.OwnShip.State;
        GlobalTransform = at;
        Velocity = velocity;
        ResetPhysicsInterpolation();
        Pack = Player.Suit.PackFor(Player.Profile.BodyMassKg); // pack recharges from the ship's gas supply while aboard
        Active = true;
        Visible = true;
        SetPhysicsProcess(true);
    }

    /// <param name="keepCrate">In through a hatch the crate comes along; respawn or load: it is lost.</param>
    public void End(bool keepCrate = false)
    {
        Active = false;
        Visible = false;
        SetPhysicsProcess(false);
        Command = Vector3.Zero;
        MatchShip = false;
        NearHatch = null;
        if (!keepCrate) Carry(null);
        Notice = "";
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (!Controls.IsLocal || !Active || !InputEnabled || GetTree().Paused) return;
        if (e is InputEventMouseMotion m && Input.MouseMode == Input.MouseModeEnum.Captured)
        {
            var delta = m.Relative * (LookSensitivity * Core.Config.GameSettings.LookSensitivity);
            float pitchSign = Core.Config.GameSettings.InvertY ? 1f : -1f;
            var basis = GlobalBasis;
            basis = new Basis(basis.Y, -delta.X) * basis;            // yaw about the head's own up
            basis = new Basis(basis.X, pitchSign * delta.Y) * basis;  // pitch about its own right
            GlobalBasis = basis.Orthonormalized();
        }
        else if (e.IsActionPressed("interact") && !Networking.NetSession.IsClient) Interact(); // a client's press acts on the host
    }

    public override void _PhysicsProcess(double delta)
    {
        float dt = (float)delta;
        if (Ship == null) return;
        if (!Networking.NetSession.IsClient && Player.HasShip && Player.OwnShip.State != _ownState) { Player.ReturnAboard(); return; } // own ship respawned or loaded: the pilot is aboard too

        if (InputEnabled)
        {
            var move = Controls.Vector("move_left", "move_right", "move_forward", "move_back");
            float vertical = (Controls.Held("jump") ? 1f : 0f) - (Controls.Held("thrust_down") ? 1f : 0f);
            Command = new Vector3(move.X, vertical, move.Y);
            MatchShip = Controls.Held("sprint");
            float roll = Controls.Axis("roll_right", "roll_left") * RollRate * dt;
            if (roll != 0f) GlobalBasis = (new Basis(GlobalBasis.Z, roll) * GlobalBasis).Orthonormalized();
        }

        // Hatches are read at the start of this physics step, where this body is before it moves (Airlock.FrameOf).
        var before = GlobalPosition;
        NearHatch = FindHatch(before);
        foreach (var hatch in GetTree().GetNodesInGroup(Airlock.Group).OfType<Airlock>())
        {
            if (!hatch.OuterOpen || hatch.OpenFraction <= 0.5f || !hatch.OpensFor(Player.OwnShip) || hatch.OuterPointNow.DistanceTo(before) > 5f) continue;
            var local = Simulation.Crew.Handover.ToLocal(hatch.Frame, ToN(before), ToN(Velocity)).Position;
            if (!hatch.Doorway.CameIn(local)) continue;
            Player.EndEva(hatch, before); // floated into the doorway: onto the vessel's grid, same position and velocity
            return;
        }
        var q = GlobalBasis.GetRotationQuaternion();
        var dv = Pack.Step(ToN(Command), new System.Numerics.Quaternion(q.X, q.Y, q.Z, q.W), ToN(Velocity), MatchShip, ToN(ShipPointVelocity()), dt);
        Velocity += new Vector3(dv.X, dv.Y, dv.Z);
        MoveAndSlide();
    }

    /// <summary>
    /// F at a hatch's doorstep: with a crate at the own ship's, stow it through the hatch (or, with the hold full, let it go);
    /// otherwise open the hatch (a cycling airlock first pumps down), and float in through it. Away from hatches: take a
    /// floating crate in reach.
    /// </summary>
    public void Interact()
    {
        if (NearHatch != null)
        {
            if (Carried != null && NearOwnHatch) { if (!StowCrate()) { Notice = $"Hold full: let go of the {Carried.Value.Good}"; ReleaseCrate(); } }
            else NearHatch.Enter(Player);
        }
        else if (Carried == null) PickUpCrate();
    }

    /// <summary>Lets go of the crate: it floats on at the suit's velocity, a little ahead (TD-081).</summary>
    public FloatingCrate? ReleaseCrate()
    {
        if (Carried is not { } crate || Economy is not { } economy) return null;
        var box = FloatingCrate.Make(crate, economy.Data);
        GetParent().AddChild(box);
        box.GlobalPosition = GlobalPosition + GlobalBasis * new Vector3(0f, 0f, -1.2f);
        box.LinearVelocity = Velocity;
        Carry(null);
        return box;
    }

    /// <summary>Takes a floating crate in reach back into the hands. False if none is in reach.</summary>
    public bool PickUpCrate()
    {
        if (Carried != null) return false;
        foreach (var node in GetTree().GetNodesInGroup(FloatingCrate.Group))
        {
            if (node is not FloatingCrate box || !World.Universe.WorldOrigin.Together(this, box) || box.IsQueuedForDeletion() || !box.Visible || box.GlobalPosition.DistanceTo(GlobalPosition) >= HatchRange) continue;
            Carry(box.Crate);
            box.QueueFree();
            Notice = "";
            return true;
        }
        return false;
    }

    /// <summary>Stows the carried crate in the own ship's hold through the hatch in reach. False if there's no room.</summary>
    public bool StowCrate()
    {
        if (Carried is not { } crate || !NearOwnHatch || Economy is not { } economy) return false;
        if (!Salvage.Stow(Player.OwnShip.State.Cargo, crate, economy.Data)) return false;
        Carry(null);
        Notice = $"Stowed {crate.Tonnes:0.##} t of {crate.Good}";
        return true;
    }

    World.Economy.EconomyWorld? Economy => GetTree().GetFirstNodeInGroup(World.Economy.EconomyWorld.Group) as World.Economy.EconomyWorld;

    public override void _Process(double delta)
    {
        if (Active && Eyes != null) Eyes.GlobalTransform = GetGlobalTransformInterpolated().TranslatedLocal(new Vector3(0f, 0.65f, 0f));
    }

    /// <summary>Velocity of the ship's hull at the player's position (includes its rotation).</summary>
    public Vector3 ShipPointVelocity() =>
        Ship == null ? Vector3.Zero : Ship.LinearVelocity + Ship.AngularVelocity.Cross(GlobalPosition - Ship.GlobalPosition);

    Airlock? FindHatch(Vector3 at) => GetTree().GetNodesInGroup(Airlock.Group).OfType<Airlock>()
        .Where(h => World.Universe.WorldOrigin.Together(this, h) && h.OpensFor(Player.OwnShip) && h.OuterPointNow.DistanceTo(at) < HatchRange)
        .MinBy(h => h.OuterPointNow.DistanceTo(at));

    static System.Numerics.Vector3 ToN(Vector3 v) => new(v.X, v.Y, v.Z);
}
