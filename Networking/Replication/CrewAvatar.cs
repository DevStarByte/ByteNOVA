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
    /// <summary>The crew seat this body sits in (TD-086), or null when walking. Seated, the body stays at the seat.</summary>
    public PilotSeat? Seat { get; set; }
    /// <summary>A seated gunner's trigger (applied by the host each tick).</summary>
    public bool TurretTrigger { get; set; }

    Vector2 _move;
    bool _jump;
    uint _lastSeq;
    bool _anyInput;
    MeshInstance3D _body = null!;

    /// <summary>Where the body's centre is in the ship's frame.</summary>
    public Vector3 ShipLocal => Grid.ToShipLocal(GlobalPosition);

    public override void _Ready()
    {
        CollisionLayer = ShipInterior.CharacterLayer;
        CollisionMask = ShipInterior.GridLayer;
        AddChild(new CollisionShape3D { Shape = new CapsuleShape3D { Radius = 0.3f, Height = 1.8f } });
        var spawn = (Grid.SpawnPoint?.Position ?? Vector3.Zero) + new Vector3(SpawnSide, 0f, 0f); // beside the host's spawn, not inside them
        GlobalPosition = Grid.ToProxy(spawn + Vector3.Up * 0.95f);
        _body = CrewBody.Create();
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
    }

    public override void _Process(double delta) =>
        _body.GlobalTransform = Grid.Host.GetGlobalTransformInterpolated() * new Transform3D(new Basis(Vector3.Up, Yaw), ShipLocal);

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
        var door = Grid.Host.FindChildren("*", nameof(Door), true, false).OfType<Door>()
            .Select(d => (Door: d, Distance: (shipInverse * d.GlobalPosition).DistanceTo(here)))
            .Where(d => d.Distance <= DoorReachM).OrderBy(d => d.Distance).Select(d => d.Door).FirstOrDefault();
        door?.Toggle();
        return door != null;
    }
}

/// <summary>The plain stand-in body for crew seen by others (core before art: a capsule).</summary>
public static class CrewBody
{
    public static MeshInstance3D Create() => new()
    {
        TopLevel = true,
        Mesh = new CapsuleMesh { Radius = 0.3f, Height = 1.8f },
        MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.85f, 0.55f, 0.2f), Roughness = 0.8f },
    };
}
