using System;
using System.Linq;
using ByteNOVA.Simulation.Crew;
using ByteNOVA.Gameplay.Interaction;
using ByteNOVA.Gameplay.Ships;
using Godot;

namespace ByteNOVA.Gameplay.Player;

/// <summary>
/// The player's body. The only gameplay camera is this character's eyes: walking, seated, (later) EVA.
/// On foot the body walks in its ship's grid proxy (ship-local space) and feels deck gravity plus the
/// ship's thrust acceleration. Seated, the view is the seat's eye point and the seat owns the controls.
/// </summary>
public partial class PlayerCharacter : CharacterBody3D
{
    public enum Mode { OnFoot, Seated, Eva }

    [Export] public ShipInterior Interior { get; set; } = null!;
    [Export] public PlayerShipInput FlightInput { get; set; } = null!;
    /// <summary>The camera; null on a co-op host's copy of a client's player (they look through their own).</summary>
    [Export] public Camera3D Eyes { get; set; } = null!;
    [Export] public EvaController Eva { get; set; } = null!;
    [Export] public float WalkSpeed { get; set; } = 3.2f;
    [Export] public float RunSpeed { get; set; } = 5.5f;
    [Export] public float GroundAcceleration { get; set; } = 30f;
    [Export] public float JumpSpeed { get; set; } = 3.2f;
    /// <summary>How quickly you can change speed when weightless, m/s².</summary>
    [Export] public float FloatAcceleration { get; set; } = 2.5f;
    [Export] public float LookSensitivity { get; set; } = 0.0025f;
    [Export] public float InteractRange { get; set; } = 1.8f;

    public Mode State { get; private set; } = Mode.OnFoot;
    public PilotSeat? Seat { get; private set; }
    /// <summary>What carries the player through space: the vessel or station they are in, or their suit on EVA.</summary>
    public Node3D Vessel => State == Mode.Eva ? Eva : Interior.Host;
    public Interactable? Focus { get; private set; }
    /// <summary>What drives this body: the local keyboard and mouse, or a client's (TD-092). Set before it enters the tree.</summary>
    public PlayerControls Controls { get; set; } = PlayerControls.Local;
    /// <summary>A screen (trade terminal) has the keyboard: no moving, looking or interacting.</summary>
    public bool InputLocked { get; set; }

    public const string Group = "players";
    public override void _EnterTree() => AddToGroup(Group);

    /// <summary>False for a co-op guest who has no ship yet: <see cref="OwnShip"/> is then the ship they came aboard, not theirs to fly (TD-092).</summary>
    public bool HasShip { get; set; } = true;

    /// <summary>The player whose ship this is, or null (an AI's, or nobody's).</summary>
    public static PlayerCharacter? OwnerOf(ShipController ship)
    {
        if (!ship.IsInsideTree()) return null;
        foreach (var node in ship.GetTree().GetNodesInGroup(Group))
            if (node is PlayerCharacter { HasShip: true } p && p.OwnShip == ship) return p;
        return null;
    }

    float _yaw, _pitch;      // on-foot look, ship-local
    Vector2 _freeLook;       // seated head turn
    float _bobPhase;
    bool _savedAssist = true;
    /// <summary>The player's own ship (where the session starts; seats, hatches and controls belong to it).</summary>
    public ShipController OwnShip { get; private set; } = null!;
    /// <summary>First-person spacesuit drawn from this character's eyes (F2 hides it).</summary>
    public FirstPersonBody? Body { get; private set; }
    public float LookYaw => _yaw;
    public float LookPitch => _pitch;
    /// <summary>Crouched (C toggles): eyes lower, slower walk. shortcut: the 1.8 m capsule stays, so crouching gets you under nothing; shrink it when low passages exist.</summary>
    public bool Crouching { get; set; }
    /// <summary>0 standing … 1 fully crouched, eased like the body's own crouch so camera and body stay together.</summary>
    public float CrouchBlend { get; private set; }
    /// <summary>Eye height above the body's centre right now (lower while crouched).</summary>
    public float CurrentEyeHeight => EyeAboveCentre(HeightScale, CrouchBlend) - (Body?.Body?.EmoteEyeDrop ?? 0f); // sitting on the deck (TD-094)
    /// <summary>Body size from the character (1 = 1.80 m).</summary>
    public float HeightScale => Profile.HeightM / 1.80f;

    /// <summary>Eye height above the 1.8 m capsule's centre for a body of this size, crouched by <paramref name="crouch"/> (0..1).</summary>
    public static float EyeAboveCentre(float heightScale, float crouch) =>
        SuitBody.EyeStand.Y * heightScale - Networking.Replication.CrewBody.CentreHeight - CrouchDrop * heightScale * crouch;

    /// <summary>Who the player is and what they wear (TD-088). The world save's character replaces it on load.</summary>
    public Simulation.Crew.CharacterProfile Profile { get; private set; } = null!;
    /// <summary>The suit worn now.</summary>
    public Simulation.Crew.SuitDefinition Suit => SuitLibrary.PlayerSuitOr(Profile.SuitId);
    /// <summary>Raised when the suit or the body changes (the body redresses, oxygen and pack follow).</summary>
    public event Action? OutfitChanged;
    float _suitSpeed = 1f;

    /// <summary>Changes into an owned suit (at a locker). Returns false for a suit the player doesn't own.</summary>
    public bool Wear(string suitId)
    {
        if (!Profile.OwnedSuits.Contains(suitId) || SuitLibrary.Catalog.Find(suitId) is not { NpcOnly: false }) return false;
        Profile.SuitId = suitId;
        SetProfile(Profile);
        return true;
    }

    /// <summary>Becomes this character (start of play, a loaded world save, a bought suit).</summary>
    public void SetProfile(Simulation.Crew.CharacterProfile profile)
    {
        Profile = profile.Sanitized(SuitLibrary.Catalog);
        if (Controls.IsLocal) PlayerProfile.Current = Profile;
        _suitSpeed = Suit.WalkSpeedFactorFor(Profile.BodyMassKg);
        OutfitChanged?.Invoke();
    }

    /// <summary>The seated eye for this body: shorter people sit with their eyes lower (the seat pan stays where it is).</summary>
    public Transform3D SeatedEyeShipLocal => Seat!.EyeShipLocal.TranslatedLocal(Vector3.Down * SuitBody.EyeSeated.Y * (1f - HeightScale));
    /// <summary>Diagnostics: walk input that replaces the keys (rendered walking views).</summary>
    public Vector2? DebugMove { get; set; }

    /// <summary>Diagnostics: set the on-foot look direction (rad).</summary>
    public void SetLook(float yaw, float pitch)
    {
        (_yaw, _pitch) = (yaw, Math.Clamp(pitch, -1.5f, 1.5f));
        if (State == Mode.Seated) (_freeLook, _holdFreeLook) = (new Vector2(yaw, pitch), true); // seated: a held free look
    }
    bool _holdFreeLook;

    /// <summary>Sitting down or standing up takes this long; the view moves with the head instead of snapping.</summary>
    public const float SeatMoveS = 0.7f;
    Transform3D _moveFrom;
    float _moveT = 1f;
    /// <summary>While sitting down or standing up: the eased eye point, upright (ship-local), for the body to follow.</summary>
    public Transform3D? TransitionEyeShipLocal { get; private set; }

    /// <summary>The view right now, ship-local (where the move to or from the seat starts).</summary>
    Transform3D CurrentView => Eyes == null ? Transform3D.Identity : Interior.Host.GlobalTransform.AffineInverse() * Eyes.GlobalTransform;
    /// <summary>How far the eyes drop crouching: the body's standing eye 1.65 m to crouched 1.12 m.</summary>
    public const float CrouchDrop = 0.53f;

    public override void _Ready()
    {
        OwnShip = Interior.Ship!;
        SetProfile(Controls.IsLocal ? PlayerProfile.Current : Profile);
        CollisionLayer = ShipInterior.CharacterLayer;
        CollisionMask = ShipInterior.GridLayer;
        if (Controls.IsLocal)
        {
            Eyes.PhysicsInterpolationMode = PhysicsInterpolationModeEnum.Off; // placed every frame from interpolated transforms
            Eyes.CullMask = 1u | FirstPersonBody.ViewLayer; // only this camera sees the player's own body
            Eyes.MakeCurrent();
            Body = new FirstPersonBody { Name = "FirstPersonBody", Player = this };
            Eyes.AddChild(Body);
        }
        var spawn = Interior.SpawnPoint?.Position ?? Vector3.Zero;
        GlobalPosition = Interior.ToProxy(spawn + Vector3.Up * 0.95f);
        ResetPhysicsInterpolation();
        LeaveControls();
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (!Controls.IsLocal || GetTree().Paused) return;
        if (State == Mode.Eva || InputLocked) return; // the EVA body handles input outside; a screen has the keyboard
        bool captured = Input.MouseMode == Input.MouseModeEnum.Captured;
        if (e is InputEventMouseMotion m && captured)
        {
            var delta = m.Relative * (LookSensitivity * Core.Config.GameSettings.LookSensitivity);
            float pitchDelta = Core.Config.GameSettings.InvertY ? delta.Y : -delta.Y;
            if (State == Mode.OnFoot)
            {
                _yaw -= delta.X;
                _pitch = Math.Clamp(_pitch + pitchDelta, -1.5f, 1.5f);
            }
            else if (Input.IsActionPressed("free_look"))
            {
                _freeLook = new Vector2(Math.Clamp(_freeLook.X - delta.X, -2.4f, 2.4f), Math.Clamp(_freeLook.Y + pitchDelta, -1.3f, 1.3f));
            }
        }
        else if (Press(a => e.IsActionPressed(a))) { }
        else if (!captured && e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left })
            Input.MouseMode = Input.MouseModeEnum.Captured;
    }

    /// <summary>A key went down (tells which action): crouch, or work what's in reach. True if it did something here.</summary>
    public bool Press(Func<string, bool> pressed)
    {
        if (State == Mode.Eva || InputLocked) return false;
        if (pressed("crouch") && State == Mode.OnFoot) { Crouching = !Crouching; return true; }
        if (!pressed("interact") || Networking.NetSession.IsClient) return false; // what a client does to the world happens on the host
        if (State == Mode.Seated) StandUp();
        else Focus?.Interact(this);
        return true;
    }

    public override void _PhysicsProcess(double delta)
    {
        if (State != Mode.OnFoot) return;
        float dt = (float)delta;

        var input = DebugMove ?? (InputLocked ? Vector2.Zero : Controls.Vector("move_left", "move_right", "move_forward", "move_back"));
        if (Crouching && Controls.Held("sprint")) Crouching = false; // sprinting stands you up
        float speed = (Crouching ? WalkSpeed * 0.45f : Controls.Held("sprint") ? RunSpeed : WalkSpeed) * _suitSpeed; // a heavy suit slows you

        // Felt acceleration in the grid frame: deck pull (none in space) minus the host's own thrust acceleration. Out of the
        // hull through a hatch there is no plating (TD-083): weightless in space, the station's pull when docked.
        var local = Interior.ToShipLocal(GlobalPosition);
        float g = GravityAt(local);
        var felt = Interior.FeltAcceleration + Vector3.Down * (g - Interior.BaseGravity);
        var v = Velocity;
        bool weightless = g < 0.1f;
        var ladder = weightless ? null : LadderAt(local);
        MotionMode = weightless || ladder != null ? MotionModeEnum.Floating : MotionModeEnum.Grounded;
        if (ladder != null)
        {
            // On a ladder: forward climbs, back climbs down; the hands hold you, so no fall. Forward also carries you off the top.
            // With the feet on the floor, back steps away from the ladder.
            bool atFoot = input.Y > 0f && ladder.AtFoot(local) && TestMove(GlobalTransform, Vector3.Down * 0.05f);
            var off = atFoot || ladder.AtTop(local) && input.Y < 0f ? new Basis(Vector3.Up, _yaw) * new Vector3(input.X, 0f, input.Y) * (WalkSpeed * 0.3f) : Vector3.Zero; // hands on the rungs until the top
            Velocity = new Vector3(off.X, -input.Y * Interaction.Ladder.ClimbSpeed, off.Z);
            MoveAndSlide();
            CrossThresholds();
            Focus = FindFocus();
            return;
        }
        if (weightless)
        {
            // Zero g: move in 3D where you look (suit micro-thrusters / pushing off), gently; thrust still throws you aft.
            float vertical = InputLocked ? 0f : (Controls.Held("jump") ? 1f : 0f) - (Controls.Held("thrust_down") ? 1f : 0f);
            var wish3 = Basis.FromEuler(new Vector3(_pitch, _yaw, 0f)) * new Vector3(input.X, vertical, input.Y);
            if (wish3.LengthSquared() > 1f) wish3 = wish3.Normalized();
            v = v.MoveToward(wish3 * speed * 0.5f, FloatAcceleration * Eva.Pack.Unloaded * dt); // a carried crate's inertia (TD-083)
        }
        else if (IsOnFloor())
        {
            var wish = new Basis(Vector3.Up, _yaw) * new Vector3(input.X, 0f, input.Y) * speed;
            var horizontal = new Vector3(v.X, 0f, v.Z).MoveToward(wish, GroundAcceleration * dt);
            v = new Vector3(horizontal.X, v.Y, horizontal.Z);
            if (Controls.JustPressed("jump")) v.Y = JumpSpeed;
            _bobPhase += horizontal.Length() * dt * 2.2f;
        }
        Velocity = v + felt * dt;
        if (!weightless && IsOnFloor()) StepUp(new Vector3(v.X, 0f, v.Z));
        MoveAndSlide();
        if (CrossThresholds()) return;

        Focus = FindFocus();
        if (Focus != null && !InputLocked && Controls.Held("interact") && !Networking.NetSession.IsClient) Focus.Hold(this, dt);
    }

    /// <summary>Feet lift over a low edge in the way, such as a hatch sill.</summary>
    void StepUp(Vector3 velocity)
    {
        const float height = 0.2f, reach = 0.08f;
        if (velocity.LengthSquared() < 0.01f) return;
        var ahead = velocity.Normalized() * reach;
        var at = GlobalTransform;
        var hit = new KinematicCollision3D();
        if (!TestMove(at, ahead, hit) || hit.GetNormal().Y > 0.7f) return; // free, or a slope that walking climbs by itself
        if (TestMove(at, Vector3.Up * height)) return;
        at = at.Translated(Vector3.Up * height);
        if (TestMove(at, ahead)) return; // a wall, not a step
        var floor = new KinematicCollision3D();
        if (TestMove(at.Translated(ahead), Vector3.Down * height, floor) && floor.GetNormal().Y > 0.7f)
            GlobalPosition += ahead + Vector3.Up * (height - floor.GetTravel().Length());
    }

    public override void _Process(double delta)
    {
        CrouchBlend = Mathf.MoveToward(CrouchBlend, Crouching && State == Mode.OnFoot ? 1f : 0f, (float)delta * 4f); // same rate as SuitBody
        if (Eyes == null || State == Mode.Eva) return; // the EVA body places the eyes
        Transform3D view;
        if (State == Mode.Seated && Seat != null)
        {
            if (!Controls.Held("free_look") && !_holdFreeLook)
                _freeLook = _freeLook.Lerp(Vector2.Zero, 1f - MathF.Exp(-8f * (float)delta));
            var eye = SeatedEyeShipLocal;
            view = new Transform3D(eye.Basis * Basis.FromEuler(new Vector3(_freeLook.Y, _freeLook.X, 0f)), eye.Origin);
        }
        else
        {
            float bob = IsOnFloor() ? MathF.Sin(_bobPhase * MathF.Tau) * 0.025f : 0f;
            var eye = Interior.ToShipLocal(GetGlobalTransformInterpolated().Origin) + Vector3.Up * (CurrentEyeHeight + bob);
            view = new Transform3D(Basis.FromEuler(new Vector3(_pitch, _yaw, 0f)), eye);
        }
        TransitionEyeShipLocal = null;
        if (_moveT < 1f && State != Mode.Eva)
        {
            _moveT = MathF.Min(1f, _moveT + (float)delta / SeatMoveS);
            float t = _moveT * _moveT * (3f - 2f * _moveT);
            var upright = State == Mode.Seated && Seat != null ? SeatedEyeShipLocal.Basis : new Basis(Vector3.Up, _yaw);
            var origin = _moveFrom.Origin.Lerp(view.Origin, t);
            view = new Transform3D(new Basis(_moveFrom.Basis.GetRotationQuaternion().Slerp(view.Basis.GetRotationQuaternion(), t)), origin);
            TransitionEyeShipLocal = new Transform3D(upright, origin);
        }
        Eyes.GlobalTransform = Interior.Host.GetGlobalTransformInterpolated() * view;
    }

    public void Sit(PilotSeat seat)
    {
        (_moveFrom, _moveT) = (CurrentView, 0f);
        Seat = seat;
        State = Mode.Seated;
        Crouching = false;
        Focus = null;
        Velocity = Vector3.Zero;
        _freeLook = Vector2.Zero;
        if (seat.Role == Simulation.Ships.StationRole.Pilot) seat.Ship.FlightAssist = _savedAssist; // other stations leave the helm as it is
        FlightInput.Seat = seat;
        if (OwnerOf(seat.Ship) != null) FlightInput.Ship = seat.Ship; // a friend's ship: this seat works its stations
        FlightInput.Active = true;
    }

    public void StandUp()
    {
        if (Seat == null) return;
        (_moveFrom, _moveT) = (CurrentView, 0f);
        GlobalPosition = Interior.ToProxy(Seat.ExitShipLocal + Vector3.Up * 0.95f);
        ResetPhysicsInterpolation(); // teleport: don't interpolate from the old position
        var forward = Seat.EyeShipLocal.Basis * Vector3.Forward;
        _yaw = MathF.Atan2(-forward.X, -forward.Z);
        _pitch = 0f;
        Velocity = Vector3.Zero;
        bool pilot = Seat.Role == Simulation.Ships.StationRole.Pilot;
        Seat.Vacate();
        Seat = null;
        State = Mode.OnFoot;
        if (pilot) LeaveControls();
        else FlightInput.Active = false; // another station: the helm stays as it was
        if (HasShip) FlightInput.Ship = OwnShip;
    }

    /// <summary>
    /// Out through a hatch (TD-083): the body leaves the vessel's grid where it stands and floats on in world space with the
    /// same position, velocity and view. No snap: called when it has walked out past the open hatch's doorstep.
    /// </summary>
    public void BeginEva(Airlock hatch)
    {
        if (State != Mode.OnFoot) return;
        var frame = Airlock.FrameOf(Interior.Host);
        var (p, v) = Handover.ToWorld(frame, ToN(Interior.ToShipLocal(GlobalPosition)), ToN(Velocity));
        var rotation = new Quaternion(frame.Rotation.X, frame.Rotation.Y, frame.Rotation.Z, frame.Rotation.W);
        var facing = new Basis(rotation) * Basis.FromEuler(new Vector3(_pitch, _yaw, 0f));
        State = Mode.Eva;
        Focus = null;
        Velocity = Vector3.Zero;
        Eva.Begin(hatch.Ship, new Transform3D(facing.Orthonormalized(), ToG(p)), ToG(v));
    }

    /// <summary>In the suit, outside, at this place in the world.</summary>
    public void Float(RigidBody3D left, Transform3D at, Vector3 velocity)
    {
        if (State == Mode.Seated) StandUp();
        State = Mode.Eva;
        Focus = null;
        Velocity = Vector3.Zero;
        Eva.Begin(left, at, velocity);
    }

    /// <summary>Puts a client's body where the host has it (TD-092): standing in a grid, its centre at this point, looking the way it did.</summary>
    public void StandOn(ShipInterior grid, Vector3 centreLocal)
    {
        if (State == Mode.Seated) StandUp();
        if (State == Mode.Eva)
        {
            var look = grid.Host.GlobalBasis.Inverse() * (Eva.GlobalBasis * Vector3.Forward);
            (_yaw, _pitch) = (MathF.Atan2(-look.X, -look.Z), 0f);
            Eva.End();
            State = Mode.OnFoot;
        }
        var (yaw, pitch) = (_yaw, _pitch);
        MoveToGrid(grid, centreLocal - Vector3.Up * 0.95f, Vector3.Forward);
        (_yaw, _pitch) = (yaw, pitch);
    }

    /// <summary>
    /// In through a hatch (TD-083): the body floating into the open doorway goes onto the vessel's grid at the same position
    /// and velocity, facing the way the head was looking (yaw only).
    /// </summary>
    /// <param name="at">The EVA body's world position at the start of this physics step (before it moved).</param>
    public void EndEva(Airlock hatch, Vector3 at)
    {
        if (State != Mode.Eva) return;
        var host = hatch.Ship;
        var (p, v) = Handover.ToLocal(hatch.Frame, ToN(at), ToN(Eva.Velocity));
        var lookShip = host.GlobalBasis.Inverse() * (Eva.GlobalBasis * Vector3.Forward);
        _yaw = MathF.Atan2(-lookShip.X, -lookShip.Z);
        _pitch = Math.Clamp(MathF.Asin(Math.Clamp(lookShip.Normalized().Y, -1f, 1f)), -1.5f, 1.5f);
        Eva.End(keepCrate: true);
        Interior = host.GetNode<ShipInterior>("Hull");
        GlobalPosition = Interior.ToProxy(ToG(p));
        ResetPhysicsInterpolation(); // the proxy moved, the view (from the host) did not
        Velocity = ToG(v);
        State = Mode.OnFoot;
    }

    /// <summary>Diagnostics and start-up only: put the body outside a hatch, at its doorstep, drifting with the vessel.</summary>
    public void PlaceOutside(Airlock hatch)
    {
        if (State == Mode.Seated) StandUp();
        if (State != Mode.OnFoot) return;
        var ship = hatch.Ship;
        var outside = hatch.OuterWorldPoint;
        var facing = ship.GlobalBasis * Basis.FromEuler(new Vector3(_pitch, _yaw, 0f));
        State = Mode.Eva;
        Focus = null;
        Velocity = Vector3.Zero;
        Eva.Begin(ship, new Transform3D(facing.Orthonormalized(), outside), ship.LinearVelocity + ship.AngularVelocity.Cross(outside - ship.GlobalPosition));
    }

    /// <summary>
    /// The body has crossed somewhere on foot (TD-083): out past an open hatch's doorstep into space, or between a docked
    /// ship's grid and the station deck on its ramp. True if it changed frame this tick.
    /// </summary>
    bool CrossThresholds()
    {
        var local = Interior.ToShipLocal(GlobalPosition);
        if (Interior.Host is RigidBody3D vessel)
        {
            foreach (var hatch in vessel.GetChildren().OfType<Airlock>())
            {
                if (hatch.Ramp is { } ramp)
                {
                    if (ramp.Over(ramp.ShipToStation * local, out float above) && above < Airlock.OnDeckBelow) { HandTo(ramp.Station, ramp.ShipToStation); return true; }
                }
                else if (hatch.OuterOpen && hatch.Doorway.SteppedOut(ToN(local)) && (vessel as ShipController)?.DockedAt == null) { BeginEva(hatch); return true; }
            }
            return false;
        }
        foreach (var node in GetTree().GetNodesInGroup(DockingPort.Group))
            if (node is DockingPort { Docked: { } ship } port && port.StationGrid == Interior)
                foreach (var hatch in ship.GetChildren().OfType<Airlock>())
                    if (hatch.Ramp is { } ramp && ramp.Over(local, out float above) && above > Airlock.OnRampAbove) { HandTo(ship.GetNode<ShipInterior>("Hull"), ramp.ShipToStation.AffineInverse()); return true; }
        return false;
    }

    /// <summary>
    /// Onto another grid where the body stands (a docked ship's ramp and the deck): <paramref name="toGrid"/> takes this
    /// grid's local frame to the other's. Both rest on one another, so position, velocity and view carry straight across.
    /// </summary>
    void HandTo(ShipInterior grid, Transform3D toGrid)
    {
        var look = toGrid.Basis * (new Basis(Vector3.Up, _yaw) * Vector3.Forward);
        _yaw = MathF.Atan2(-look.X, -look.Z);
        var local = toGrid * Interior.ToShipLocal(GlobalPosition);
        Velocity = toGrid.Basis * Velocity;
        Interior = grid;
        GlobalPosition = grid.ToProxy(local);
        ResetPhysicsInterpolation();
        Focus = null;
    }

    /// <summary>Deck pull where the body is: the grid's own inside the hull, none out through a hatch (the station's when docked).</summary>
    float GravityAt(Vector3 local)
    {
        if (Interior.Host is not RigidBody3D vessel) return Interior.BaseGravity;
        foreach (var hatch in vessel.GetChildren().OfType<Airlock>())
            if (hatch.Doorway.Outside(ToN(local)))
                return (vessel as ShipController)?.DockedAt?.StationGrid.BaseGravity ?? 0f;
        return Interior.BaseGravity;
    }

    Interaction.Ladder? LadderAt(Vector3 local) =>
        GetTree().GetNodesInGroup(Interaction.Ladder.Group).OfType<Interaction.Ladder>().FirstOrDefault(l => l.GetParent() == Interior.Host && l.Holds(local)); // a station host has 1,700 children

    static System.Numerics.Vector3 ToN(Vector3 v) => new(v.X, v.Y, v.Z);
    static Vector3 ToG(System.Numerics.Vector3 v) => new(v.X, v.Y, v.Z);

    /// <summary>Back aboard without a hatch (the ship respawned while the player was outside): spawn point.</summary>
    public void ReturnAboard()
    {
        if (State != Mode.Eva) return;
        Eva.End();
        Interior = OwnShip.GetNode<ShipInterior>("Hull");
        GlobalPosition = Interior.ToProxy((Interior.SpawnPoint?.Position ?? Vector3.Zero) + Vector3.Up * 0.95f);
        ResetPhysicsInterpolation();
        Velocity = Vector3.Zero;
        State = Mode.OnFoot;
    }

    /// <summary>Steps onto another walkable grid (ship to station deck and back), standing at a grid-local point.</summary>
    public void MoveToGrid(ShipInterior grid, Vector3 localStand, Vector3 lookLocal)
    {
        Interior = grid;
        GlobalPosition = grid.ToProxy(localStand + Vector3.Up * 0.95f);
        ResetPhysicsInterpolation();
        Velocity = Vector3.Zero;
        _yaw = MathF.Atan2(-lookLocal.X, -lookLocal.Z);
        _pitch = 0f;
        Focus = null;
    }

    /// <summary>Another hull becomes the player's own ship (TD-086). Standing aboard the old one, you stand in the new one.</summary>
    public void TakeShip(ShipController ship)
    {
        if (State == Mode.Seated) StandUp();
        bool aboard = State == Mode.OnFoot && Interior.Host == OwnShip;
        OwnShip = ship;
        ship.FlightAssist = false; // unattended: coasts
        if (aboard)
        {
            var hull = ship.GetNode<ShipInterior>("Hull");
            MoveToGrid(hull, hull.SpawnPoint?.Position ?? Vector3.Zero, Vector3.Forward);
        }
    }

    /// <summary>This ship is theirs from now on; they stay where they are and walk to it (TD-092).</summary>
    public void Adopt(ShipController ship)
    {
        if (State == Mode.Seated && Seat!.Role == Simulation.Ships.StationRole.Pilot) StandUp();
        (OwnShip, HasShip) = (ship, true);
        if (State != Mode.Seated) FlightInput.Ship = ship;
    }

    /// <summary>No ship of their own any more: a guest of this one.</summary>
    public void Disown(ShipController host)
    {
        if (State == Mode.Seated) StandUp();
        (OwnShip, HasShip) = (host, false);
        FlightInput.Ship = host;
    }

    /// <summary>Unattended ship coasts (assist off, so it doesn't brake) while still holding attitude.</summary>
    void LeaveControls()
    {
        if (!HasShip) { FlightInput.Active = false; return; } // a guest: the helm isn't theirs to leave
        _savedAssist = OwnShip.FlightAssist;
        OwnShip.FlightAssist = false;
        FlightInput.Active = false;
    }

    /// <summary>Looks again for what is in reach (after the look direction was set).</summary>
    public void Refocus() => Focus = State == Mode.OnFoot ? FindFocus() : null;

    Interactable? FindFocus()
    {
        var shipInverse = Interior.Host.GlobalTransform.AffineInverse();
        var eye = Interior.ToShipLocal(GlobalPosition) + Vector3.Up * CurrentEyeHeight;
        var look = Basis.FromEuler(new Vector3(_pitch, _yaw, 0f)) * Vector3.Forward;
        Interactable? best = null;
        float bestDot = 0.9f; // within ~25° of the view centre
        foreach (var node in GetTree().GetNodesInGroup(Interactable.Group))
        {
            var target = (Interactable)node;
            if (!Interior.Host.IsAncestorOf(target)) continue; // only things on the grid we stand on (not through a hull)
            var to = shipInverse * target.GlobalPosition - eye;
            float distance = to.Length();
            if (distance > InteractRange || distance < 0.01f) continue;
            float dot = look.Dot(to / distance);
            if (dot > bestDot) (best, bestDot) = (target, dot);
        }
        return best;
    }
}
