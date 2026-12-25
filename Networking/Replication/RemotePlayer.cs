using System;
using System.Collections.Generic;
using System.Linq;
using ByteNOVA.Gameplay.Interaction;
using ByteNOVA.Gameplay.Player;
using ByteNOVA.Gameplay.Ships;
using ByteNOVA.Simulation.Crew;
using ByteNOVA.World.Universe;
using Godot;

namespace ByteNOVA.Networking.Replication;

/// <summary>
/// A client's player on the host (TD-092): the same <see cref="PlayerCharacter"/>, helm and suit the host's own player
/// has, driven by the input the client sends, one frame of it per tick. Clients never move anything themselves. Without
/// a ship of their own they are a guest aboard the host's (they walk, sit at its crew stations and go on EVA).
/// </summary>
public partial class RemotePlayer : Node
{
    /// <summary>Frames kept ready against jitter; with more than <see cref="MaxQueued"/> waiting the oldest are skipped.</summary>
    const int KeepQueued = 2, MaxQueued = 8;
    /// <summary>A key press waits this long for the input frame it was made in, s.</summary>
    const double PressWaitS = 0.5;
    const int MaxPresses = 16;

    public long PeerId { get; init; }
    /// <summary>Who they are across sessions: what the transport vouches for, else (ENet) their character's name.</summary>
    public string Key { get; init; } = "";
    /// <summary>Host systems of their own ship; none while they are a guest.</summary>
    public PlayerRespawn? Respawn { get; private set; }
    public PilotSuit? SuitAir { get; private set; }
    public NavigationComputer? Nav { get; private set; }
    public MiningLaser? Laser { get; private set; }
    public CoopShips.Holding? Mine { get; private set; }
    /// <summary>The co-op player this body belongs to, or null (the host's own).</summary>
    public static RemotePlayer? Of(PlayerCharacter player) => player.GetTree().GetNodesInGroup("remote_players").OfType<RemotePlayer>().FirstOrDefault(r => r.Player == player);
    /// <summary>Sideways offset from the ship's spawn point, m (crew stand side by side).</summary>
    public float SpawnSide { get; init; }
    public CharacterProfile Profile { get; init; } = new();
    /// <summary>The ship they come aboard as a guest.</summary>
    public ShipInterior Aboard { get; init; } = null!;
    public Gameplay.Combat.CombatWorld Combat { get; init; } = null!;

    public PlayerCharacter Player { get; private set; } = null!;
    public PlayerShipInput Helm { get; private set; } = null!;
    public EvaController Suit { get; private set; } = null!;
    readonly RemoteControls _controls = new();
    readonly SortedList<uint, InputPacket.Frame> _queue = new();
    readonly Queue<(uint Seq, string Action, double Until)> _presses = new();
    double _time;
    SuitBody _body = null!;

    /// <summary>The last input frame simulated (the client replays what came after it).</summary>
    public uint AckSeq { get; private set; }
    bool _any;

    public SuitBody Body => _body;
    public PilotSeat? Seat => Player.Seat;
    /// <summary>The body's centre in the frame of the grid it is on.</summary>
    public Vector3 ShipLocal => Seat != null ? Seat.EyeShipLocal.Origin - new Vector3(0f, 0.75f, 0f) : Player.Interior.ToShipLocal(Player.GlobalPosition);

    public override void _Ready()
    {
        AddToGroup("remote_players");
        ProcessPhysicsPriority = -5; // controls are in place before body and helm read them
        var world = Aboard.Host.GetParent();
        string name = $"Crew{PeerId}";
        Helm = new PlayerShipInput { Name = name + "Helm", Ship = Aboard.Ship!, Combat = Combat, Controls = _controls };
        Suit = new EvaController { Name = name + "Suit" };
        Player = new PlayerCharacter { Name = name, Interior = Aboard, FlightInput = Helm, Eva = Suit, Controls = _controls, HasShip = false };
        Suit.Player = Player;
        Player.AddChild(new CollisionShape3D { Shape = new CapsuleShape3D { Radius = 0.3f, Height = 1.8f } });
        Player.SetProfile(Profile);
        AddChild(Helm);
        world.AddChild(Suit);
        Suit.AddToGroup(WorldOrigin.Group);
        world.AddChild(Player);
        if (CoopShips.Current?.Return(this) is { } mine) // back again: aboard their own ship, where they left it
        {
            Give(mine);
            var hull = mine.Ship.GetNode<ShipInterior>("Hull");
            Player.MoveToGrid(hull, hull.SpawnPoint?.Position ?? Vector3.Zero, Vector3.Forward);
        }
        else Player.GlobalPosition += new Vector3(SpawnSide, 0f, 0f); // beside the host's spawn, not inside them
        Player.ResetPhysicsInterpolation();
        _body = CrewBody.Create(Player.Profile);
        AddChild(_body);
        Player.OutfitChanged += Redress;
        Bubbles.Current?.Join(Player);
    }

    /// <summary>This ship is theirs: helm, revival, suit air, navigation and laser serve it from now on.</summary>
    public void Give(CoopShips.Holding mine)
    {
        bool first = Mine == null;
        Mine = mine;
        Player.Adopt(mine.Ship);
        var main = GetNode("/root/Main");
        var economy = main.GetNode<World.Economy.EconomyWorld>("EconomyWorld");
        if (first)
        {
            Respawn = new PlayerRespawn { Name = "Respawn", Ship = mine.Ship, Combat = Combat, Origin = main.GetNode<WorldOrigin>("WorldOrigin"), Player = Player, Economy = economy };
            SuitAir = new PilotSuit { Name = "SuitAir", Ship = mine.Ship, Respawn = Respawn, Player = Player };
            Laser = new MiningLaser { Name = "Laser", Ship = mine.Ship, Economy = economy };
            AddChild(Respawn); AddChild(SuitAir); AddChild(Laser);
        }
        else (Respawn!.Ship, SuitAir!.Ship, Laser!.Ship) = (mine.Ship, mine.Ship, mine.Ship);
        Respawn.Account = mine.Account;
        Respawn.LastDockedAt = mine.LastDockedAt;
        if (Nav?.Ship == mine.Ship) return;
        Nav?.QueueFree(); // a computer belongs to its ship's cockpit
        Nav = new NavigationComputer { Name = "Nav", Ship = mine.Ship, PilotInput = Helm, System = main.GetNode<StarSystemView>("StarSystem"), Origin = main.GetNode<WorldOrigin>("WorldOrigin") };
        AddChild(Nav);
    }

    /// <summary>Their ship isn't in the world any more (a loaded save doesn't have it): a guest again.</summary>
    public void BecomeGuest()
    {
        Player.Disown(Aboard.Ship!);
        foreach (var node in new Node?[] { Respawn, SuitAir, Laser, Nav }) node?.QueueFree();
        (Respawn, SuitAir, Laser, Nav, Mine) = (null, null, null, null, null);
    }

    void Redress() { _body.Dress(Player.Suit); _body.Shape(Player.Profile); }

    /// <summary>Input from the client, possibly repeated or out of order; frames already simulated are dropped.</summary>
    public void Receive(InputPacket.Frame f)
    {
        if (_any && (int)(f.Seq - AckSeq) <= 0) return;
        _queue[f.Seq] = f;
        while (_queue.Count > MaxQueued) Skip();
    }

    void Skip() { _any = true; AckSeq = _queue.Keys[0]; _queue.RemoveAt(0); }

    /// <summary>A key press, made in input frame <paramref name="seq"/>: it takes effect with that frame, where the client was looking then.</summary>
    public void Press(uint seq, string action)
    {
        if (_presses.Count < MaxPresses) _presses.Enqueue((seq, action, _time + PressWaitS));
    }

    public override void _PhysicsProcess(double delta)
    {
        _time += delta;
        if (_queue.Count > 0)
        {
            if (_queue.Count > MaxQueued - KeepQueued) Skip(); // catch up gently after a burst
            var f = _queue.Values[0];
            _queue.RemoveAt(0);
            (_any, AckSeq) = (true, f.Seq);
            Apply(f);
        }
        // Nothing arrived in time: what was held stays held.
        while (_presses.TryPeek(out var press) && ((int)(press.Seq - AckSeq) <= 0 || _time >= press.Until))
        {
            _presses.Dequeue();
            Player.Refocus();
            if (Player.State == PlayerCharacter.Mode.Eva) { if (press.Action == "interact") Suit.Interact(); }
            else if (press.Action is "nav_next" or "drive_toggle") Navigate(press.Action);
            else if (!Player.Press(a => a == press.Action)) Helm.Press(a => a == press.Action);
        }
    }

    /// <summary>The navigation computer of the ship they sit in, if their seat works it.</summary>
    void Navigate(string action)
    {
        if (!Helm.Allows(Simulation.Ships.StationControl.Nav)) return;
        var nav = GetTree().GetNodesInGroup(NavigationComputer.Group).OfType<NavigationComputer>().FirstOrDefault(n => n.Ship == Helm.Ship);
        if (action == "nav_next") nav?.SelectNext();
        else nav?.Toggle();
    }

    void Apply(in InputPacket.Frame f)
    {
        _controls.Step(f.Held);
        switch (Player.State)
        {
            case PlayerCharacter.Mode.OnFoot:
                Player.SetLook(Mathf.Wrap(f.Look.X, -Mathf.Pi, Mathf.Pi), f.Look.Y);
                Player.Crouching = f.Crouch;
                break;
            case PlayerCharacter.Mode.Seated:
                Helm.SetPointer(new Vector2(f.Stick.X, f.Stick.Y), new Vector2(f.Aim.X, f.Aim.Y));
                break;
            case PlayerCharacter.Mode.Eva:
                Suit.GlobalBasis = new Basis(new Quaternion(f.Suit.X, f.Suit.Y, f.Suit.Z, f.Suit.W).Normalized());
                break;
        }
    }

    public override void _Process(double delta)
    {
        var host = Player.Interior.Host;
        _body.Visible = WorldOrigin.Of(Player.Vessel).IsMain; // elsewhere nobody on this machine sees it
        bool eva = Player.State == PlayerCharacter.Mode.Eva, weightless = eva || Player.Interior.BaseGravity < 0.1f;
        _body.Pose = Seat != null ? SuitBody.Stance.Seated : weightless ? SuitBody.Stance.Float : Player.Crouching ? SuitBody.Stance.Crouch : SuitBody.Stance.Stand;
        _body.Pitch = Player.State == PlayerCharacter.Mode.OnFoot ? Player.LookPitch : 0f;
        _body.Carry = Suit.Carried == null ? SuitBody.CarryKind.None : _body.Carry;
        if (eva) _body.GlobalTransform = Suit.GetGlobalTransformInterpolated().TranslatedLocal(new Vector3(0f, 0.65f, 0f) - _body.Eye);
        else
        {
            var at = Seat != null ? ShipLocal : Player.Interior.ToShipLocal(Player.GetGlobalTransformInterpolated().Origin);
            _body.GlobalTransform = CrewBody.Place(_body, host.GetGlobalTransformInterpolated(), at, Seat != null ? 0f : Player.LookYaw);
        }
        _body.Animate((float)delta, new Basis(Vector3.Up, Player.LookYaw).Inverse() * Player.Velocity, Player.IsOnFloor() && !weightless);
    }

    /// <summary>What clients are told about this body (position, look and pose).</summary>
    public ShipSnapshot.CrewEntry ToEntry()
    {
        var p = ShipLocal;
        return new ShipSnapshot.CrewEntry(PeerId, p.X, p.Y, p.Z, Seat != null ? 0f : Player.LookYaw, true, (byte)_body.Pose, _body.Pitch, (byte)_body.Carry)
            .WithLook(Player.Profile);
    }

    public override void _ExitTree()
    {
        Player.OutfitChanged -= Redress;
        if (Seat is { Ship: { } ship } seat)
        {
            if (seat is TurretSeat { Turret: { } t }) Combat.SetTurretFiring(ship, t, false);
            seat.Vacate();
        }
        CoopShips.Current?.Away(this);
        Bubbles.Current?.Leave(Player);
        Player.QueueFree();
        Suit.QueueFree();
    }
}
