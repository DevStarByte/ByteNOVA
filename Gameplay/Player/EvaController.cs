using System;
using ByteNOVA.Gameplay.Interaction;
using ByteNOVA.Gameplay.Ships;
using ByteNOVA.Simulation.Crew;
using Godot;

namespace ByteNOVA.Gameplay.Player;

/// <summary>
/// The player's body outside a ship: a floating capsule in world space (zero g, Newtonian), steered by the suit's
/// thruster pack, looking where the head points (suit gyros hold attitude). Collides with hulls and rocks.
/// </summary>
public partial class EvaController : CharacterBody3D
{
    [Export] public PlayerCharacter Player { get; set; } = null!;
    [Export] public Camera3D Eyes { get; set; } = null!;
    [Export] public float LookSensitivity { get; set; } = 0.0025f;
    [Export] public float RollRate { get; set; } = 1.2f;
    /// <summary>How close to a hatch's outer point the player must be to use it.</summary>
    [Export] public float HatchRange { get; set; } = 2.5f;

    public ManeuveringPack Pack { get; } = new();
    public bool Active { get; private set; }
    /// <summary>The ship the player left (velocity reference, way back in).</summary>
    public ShipController? Ship { get; private set; }
    /// <summary>Hatch in reach, if any (HUD prompt).</summary>
    public Airlock? NearHatch { get; private set; }
    /// <summary>Read from input each tick unless <see cref="InputEnabled"/> is off (tests drive it directly).</summary>
    public Vector3 Command { get; set; }
    public bool MatchShip { get; set; }
    public bool InputEnabled { get; set; } = true;

    Simulation.Ships.ShipState? _shipState;

    public override void _Ready()
    {
        MotionMode = MotionModeEnum.Floating;
        CollisionLayer = 1u << 3;
        CollisionMask = 1u; // hulls and rocks
        AddChild(new CollisionShape3D { Shape = new CapsuleShape3D { Radius = 0.35f, Height = 1.8f } });
        SetPhysicsProcess(false);
        Visible = false;
    }

    public void Begin(ShipController ship, Transform3D at, Vector3 velocity)
    {
        Ship = ship;
        _shipState = ship.State;
        GlobalTransform = at;
        Velocity = velocity;
        ResetPhysicsInterpolation();
        Pack.Refill(); // pack recharges from the ship's gas supply while aboard
        Active = true;
        Visible = true;
        SetPhysicsProcess(true);
    }

    public void End()
    {
        Active = false;
        Visible = false;
        SetPhysicsProcess(false);
        Command = Vector3.Zero;
        MatchShip = false;
        NearHatch = null;
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (!Active || !InputEnabled || GetTree().Paused) return;
        if (e is InputEventMouseMotion m && Input.MouseMode == Input.MouseModeEnum.Captured)
        {
            var delta = m.Relative * (LookSensitivity * Core.Config.GameSettings.LookSensitivity);
            float pitchSign = Core.Config.GameSettings.InvertY ? 1f : -1f;
            var basis = GlobalBasis;
            basis = new Basis(basis.Y, -delta.X) * basis;            // yaw about the head's own up
            basis = new Basis(basis.X, pitchSign * delta.Y) * basis;  // pitch about its own right
            GlobalBasis = basis.Orthonormalized();
        }
        else if (e.IsActionPressed("interact") && NearHatch != null) NearHatch.Enter(Player);
    }

    public override void _PhysicsProcess(double delta)
    {
        float dt = (float)delta;
        if (Ship == null) return;
        if (Ship.State != _shipState) { Player.ReturnAboard(); return; } // ship respawned: the pilot respawns aboard too

        if (InputEnabled)
        {
            var move = Input.GetVector("move_left", "move_right", "move_forward", "move_back");
            float vertical = (Input.IsActionPressed("jump") ? 1f : 0f) - (Input.IsActionPressed("thrust_down") ? 1f : 0f);
            Command = new Vector3(move.X, vertical, move.Y);
            MatchShip = Input.IsActionPressed("sprint");
            float roll = Input.GetAxis("roll_right", "roll_left") * RollRate * dt;
            if (roll != 0f) GlobalBasis = (new Basis(GlobalBasis.Z, roll) * GlobalBasis).Orthonormalized();
        }

        var q = GlobalBasis.GetRotationQuaternion();
        var dv = Pack.Step(ToN(Command), new System.Numerics.Quaternion(q.X, q.Y, q.Z, q.W), ToN(Velocity), MatchShip, ToN(ShipPointVelocity()), dt);
        Velocity += new Vector3(dv.X, dv.Y, dv.Z);
        MoveAndSlide();
        NearHatch = FindHatch();
    }

    public override void _Process(double delta)
    {
        if (Active) Eyes.GlobalTransform = GetGlobalTransformInterpolated().TranslatedLocal(new Vector3(0f, 0.65f, 0f));
    }

    /// <summary>Velocity of the ship's hull at the player's position (includes its rotation).</summary>
    public Vector3 ShipPointVelocity() =>
        Ship == null ? Vector3.Zero : Ship.LinearVelocity + Ship.AngularVelocity.Cross(GlobalPosition - Ship.GlobalPosition);

    Airlock? FindHatch()
    {
        foreach (var node in GetTree().GetNodesInGroup(Airlock.Group))
        {
            var hatch = (Airlock)node;
            if (hatch.Ship == Player.OwnShip && hatch.OuterWorldPoint.DistanceTo(GlobalPosition) < HatchRange) return hatch;
        }
        return null;
    }

    static System.Numerics.Vector3 ToN(Vector3 v) => new(v.X, v.Y, v.Z);
}
