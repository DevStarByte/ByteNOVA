using System;
using System.Linq;
using ByteNOVA.Gameplay.Interaction;
using ByteNOVA.Gameplay.Player;
using ByteNOVA.Gameplay.Ships;
using ByteNOVA.Simulation.Crew;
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
    public float Pitch { get; private set; }
    public bool Crouching { get; private set; }
    public SuitBody Body => _body;
    /// <summary>Who this crew member is (sent by their client on boarding, sanitized).</summary>
    public Simulation.Crew.CharacterProfile Profile { get; init; } = new();
    /// <summary>The crew seat this body sits in (TD-086), or null when walking. Seated, the body stays at the seat.</summary>
    public PilotSeat? Seat { get; set; }
    /// <summary>A seated gunner's trigger (applied by the host each tick).</summary>
    public bool TurretTrigger { get; set; }

    Vector2 _move;
    bool _jump;
    uint _lastSeq;
    bool _anyInput;
    SuitBody _body = null!;
    Vector3 _reachShipLocal;
    float _reachS;

    /// <summary>Where the body's centre is in the ship's frame.</summary>
    public Vector3 ShipLocal => Grid.ToShipLocal(GlobalPosition);

    public override void _Ready()
    {
        CollisionLayer = ShipInterior.CharacterLayer;
        CollisionMask = ShipInterior.GridLayer;
        AddChild(new CollisionShape3D { Shape = new CapsuleShape3D { Radius = 0.3f, Height = 1.8f } });
        var spawn = (Grid.SpawnPoint?.Position ?? Vector3.Zero) + new Vector3(SpawnSide, 0f, 0f); // beside the host's spawn, not inside them
        GlobalPosition = Grid.ToProxy(spawn + Vector3.Up * 0.95f);
        _body = CrewBody.Create(Profile);
        AddChild(_body);
    }

    /// <summary>Latest input from the client. Older (reordered) packets are dropped; values are clamped.</summary>
    public void SetInput(uint seq, Vector2 move, float yaw, bool jump, float pitch = 0f, bool crouch = false)
    {
        if (_anyInput && (int)(seq - _lastSeq) <= 0) return;
        _anyInput = true;
        _lastSeq = seq;
        if (!float.IsFinite(move.X) || !float.IsFinite(move.Y) || !float.IsFinite(yaw) || !float.IsFinite(pitch)) return;
        _move = move.LimitLength(1f);
        Yaw = Mathf.Wrap(yaw, -Mathf.Pi, Mathf.Pi);
        Pitch = Math.Clamp(pitch, -1.5f, 1.5f);
        Crouching = crouch;
        _jump |= jump;
    }

    /// <summary>What clients are told about this body (position, look and pose).</summary>
    public ShipSnapshot.CrewEntry ToEntry()
    {
        var p = ShipLocal;
        bool reach = _reachS > 0f;
        return new ShipSnapshot.CrewEntry(PeerId, p.X, p.Y, p.Z, Yaw, true, (byte)_body.Pose, Pitch, 0, ShipSnapshot.NoSeat,
            reach, _reachShipLocal.X, _reachShipLocal.Y, _reachShipLocal.Z).WithLook(Profile);
    }

    public override void _PhysicsProcess(double delta)
    {
        if (Seat != null)
        {
            GlobalPosition = Grid.ToProxy(Seat.EyeShipLocal.Origin - new Vector3(0f, 0.75f, 0f)); // held in the seat
            Velocity = Vector3.Zero;
            return;
        }
        float dt = (float)delta;
        var felt = Grid.FeltAcceleration;
        var v = Velocity;
        bool weightless = Grid.BaseGravity < 0.1f;
        MotionMode = weightless ? MotionModeEnum.Floating : MotionModeEnum.Grounded;
        var wish = new Basis(Vector3.Up, Yaw) * new Vector3(_move.X, 0f, _move.Y) * WalkSpeed * (Crouching ? 0.45f : 1f);
        if (weightless) v = v.MoveToward(wish * 0.5f, FloatAcceleration * dt); // shortcut: crew float in the yaw plane only
        else if (IsOnFloor())
        {
            var horizontal = new Vector3(v.X, 0f, v.Z).MoveToward(wish, GroundAcceleration * dt);
            v = new Vector3(horizontal.X, _jump ? JumpSpeed : v.Y, horizontal.Z);
        }
        _jump = false;
        Velocity = v + felt * dt;
        MoveAndSlide();
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        _reachS = MathF.Max(0f, _reachS - dt);
        bool weightless = Grid.BaseGravity < 0.1f;
        _body.Pose = weightless ? SuitBody.Stance.Float : Crouching ? SuitBody.Stance.Crouch : SuitBody.Stance.Stand;
        _body.Pitch = Pitch;
        var ship = Grid.Host.GetGlobalTransformInterpolated();
        _body.GlobalTransform = CrewBody.Place(_body, ship, Grid.ToShipLocal(GetGlobalTransformInterpolated().Origin), Yaw);
        _body.Reach = _reachS > 0f ? _body.GlobalTransform.AffineInverse() * (ship * _reachShipLocal) : null;
        _body.Animate(dt, new Basis(Vector3.Up, Yaw).Inverse() * Velocity, IsOnFloor() && !weightless);
    }

    /// <summary>
    /// Interact (TD-086): seated, stand up beside the seat; otherwise take the nearest free crew seat within reach (not the
    /// pilot's: the host flies), else work the nearest door.
    /// </summary>
    public void Interact()
    {
        if (Seat is { } seat)
        {
            seat.Vacate();
            Seat = null;
            TurretTrigger = false;
            GlobalPosition = Grid.ToProxy(seat.ExitShipLocal + Vector3.Up * 0.95f);
            Velocity = Vector3.Zero;
            return;
        }
        var here = ShipLocal;
        var shipInverse = Grid.Host.GlobalTransform.AffineInverse();
        var free = Grid.Host.GetChildren().OfType<PilotSeat>()
            .Where(s => s.Role != Simulation.Ships.StationRole.Pilot && s.Occupant == null && (shipInverse * s.GlobalPosition).DistanceTo(here) <= DoorReachM)
            .OrderBy(s => (shipInverse * s.GlobalPosition).DistanceTo(here)).FirstOrDefault();
        if (free != null && free.TryOccupy(this)) { Seat = free; return; }
        ToggleNearestDoor();
    }

    public override void _ExitTree() { Seat?.Vacate(); Seat = null; }

    /// <summary>Opens or shuts the nearest door within reach.</summary>
    public bool ToggleNearestDoor()
    {
        var here = ShipLocal;
        var shipInverse = Grid.Host.GlobalTransform.AffineInverse();
        var door = Grid.Host.FindChildren("*", "", true, false).OfType<Door>()
            .Select(d => (Door: d, Distance: (shipInverse * d.GlobalPosition).DistanceTo(here)))
            .Where(d => d.Distance <= DoorReachM).OrderBy(d => d.Distance).Select(d => d.Door).FirstOrDefault();
        door?.Toggle();
        if (door != null) { _reachShipLocal = shipInverse * door.GlobalPosition; _reachS = 0.6f; } // the hand goes to the door control
        return door != null;
    }
}

/// <summary>Crew bodies seen by others: the same <see cref="SuitBody"/> the player sees of themself (TD-082).</summary>
public static class CrewBody
{
    /// <summary>Capsule centre above the feet, m (the 1.8 m crew/player capsule).</summary>
    public const float CentreHeight = 0.9f;

    /// <summary>Creates a crew body for this character in their own suit (an unknown suit id draws the starter suit).</summary>
    public static SuitBody Create(Simulation.Crew.CharacterProfile who) =>
        new(SuitLibrary.PlayerSuitOr(who.SuitId), who) { TopLevel = true };

    /// <summary>Redresses a body when a crew entry says they changed suits or look (rare: compare first).</summary>
    public static void Match(SuitBody body, ShipSnapshot.CrewEntry c)
    {
        var who = c.Look();
        if (body.Suit.Id != SuitLibrary.PlayerSuitOr(c.SuitId).Id) body.Dress(SuitLibrary.PlayerSuitOr(c.SuitId));
        var now = body.Who;
        if (now.HeightM != who.HeightM || MathF.Abs(now.Build - who.Build) > 0.003f || now.HeadShape != who.HeadShape || now.SkinTone != who.SkinTone
            || now.HairStyle != who.HairStyle || now.HairColor != who.HairColor)
            body.Shape(who);
    }

    /// <summary>World transform for a crew body whose capsule centre is <paramref name="centre"/> (ship-local) facing <paramref name="yaw"/>.</summary>
    public static Transform3D Place(SuitBody body, Transform3D ship, Vector3 centre, float yaw)
    {
        // Seated entries give the seat eye minus the standing eye height; everyone else the capsule centre.
        float eyeAbove = body.Pose == SuitBody.Stance.Seated ? 0.75f : body.Eye.Y - CentreHeight;
        return ship * new Transform3D(new Basis(Vector3.Up, yaw), centre + Vector3.Up * eyeAbove).TranslatedLocal(-body.Eye);
    }

    /// <summary>This body's emote as a crew entry carries it: id and host start time (none while blending out).</summary>
    public static ShipSnapshot.CrewEntry WithEmote(ShipSnapshot.CrewEntry c, SuitBody body, double hostTime) =>
        body.EmotePlaying && body.Emote is { } e ? c with { EmoteId = e.Id, EmoteStartS = hostTime - body.EmoteElapsed } : c;

    /// <summary>Plays (or stops) the emote a crew entry says, joining it as far in as the host is (TD-094).</summary>
    public static void MatchEmote(SuitBody body, ShipSnapshot.CrewEntry c, double hostNow)
    {
        if (EmoteLibrary.Catalog.Find(c.EmoteId) is not { } emote) { if (body.EmotePlaying) body.StopEmote(); return; }
        float elapsed = (float)(hostNow - c.EmoteStartS);
        if (EmoteRules.Finished(emote, elapsed)) return;
        bool playingIt = body.EmotePlaying && body.Emote?.Id == emote.Id;
        if (!playingIt || MathF.Abs(body.EmoteElapsed - elapsed) > 0.25f) body.PlayEmote(emote, elapsed); // start, or resync after a hitch
    }

    /// <summary>Applies a replicated crew entry's pose to a body (reach target arrives ship-local).</summary>
    public static void ApplyPose(SuitBody body, ShipSnapshot.CrewEntry c, Transform3D bodyToShip)
    {
        body.Pose = (SuitBody.Stance)Math.Min(c.Pose, ShipSnapshot.MaxPose);
        body.Pitch = c.Pitch;
        body.Carry = (SuitBody.CarryKind)Math.Min(c.Carry, ShipSnapshot.MaxCarry);
        body.Reach = c.HasReach ? bodyToShip.AffineInverse() * new Vector3(c.ReachX, c.ReachY, c.ReachZ) : null;
    }
}
