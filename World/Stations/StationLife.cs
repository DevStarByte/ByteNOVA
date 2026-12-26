using System.Collections.Generic;
using System.Linq;
using ByteNOVA.Gameplay.Characters;
using ByteNOVA.Gameplay.Interaction;
using ByteNOVA.Gameplay.Ships;
using ByteNOVA.Simulation.Stations;
using Godot;
using NVector3 = System.Numerics.Vector3;

namespace ByteNOVA.World.Stations;

/// <summary>
/// The people on a station (TD-085): runs its <see cref="StationCrew"/> on game time while the player is near (on its
/// decks, or within <see cref="ActiveRangeM"/>), and only then: arriving, everyone is placed where their rota puts them.
/// Each person gets a body (<see cref="HumanBodies"/>) and a capsule in the walkable grid, so the player bumps into them
/// and they wait for the player. They open the hangar door on their way through, staff the counters, and docked
/// traders' crews walk in and out. Child of the station scene's root.
/// </summary>
public partial class StationLife : Node
{
    [Export] public ShipInterior Grid { get; set; } = null!;
    [Export] public string DataPath { get; set; } = "res://Data/Stations/halden_stations.json";
    [Export] public float ActiveRangeM { get; set; } = 2000f;

    static StationsData? _data;
    OrbitalAnchor? _station;
    StationCrew? _crew;
    readonly Dictionary<Npc, (IHumanBody Body, AnimatableBody3D Collider)> _bodies = new();
    List<TradeTerminal> _counters = new();

    public StationCrew? Crew => _crew;
    public bool Active { get; private set; }
    public OrbitalAnchor? Station => _station;

    public override void _Ready()
    {
        if (_data == null)
        {
            using var file = FileAccess.Open(DataPath, FileAccess.ModeFlags.Read);
            _data = StationsData.FromJson(file.GetAsText(), DataPath);
        }
        _station = GetParent().GetParent() as OrbitalAnchor;
        if (_station == null || _data.Roster(_station.MarketId) is not { } roster) { SetPhysicsProcess(false); return; }
        _crew = new StationCrew(_data.Graph(roster.Layout), roster);
        _counters = GetParent().FindChildren("*", "", true, false).OfType<TradeTerminal>().Where(t => t.Post != "").ToList();
        foreach (var c in _counters) c.Staffed = false; // until someone is seen behind them
    }

    Gameplay.Player.PlayerCharacter? Player => GetTree().CurrentScene?.GetNodeOrNull<Gameplay.Player.PlayerCharacter>("Player");
    Economy.EconomyWorld? Eco => GetTree().GetFirstNodeInGroup(Economy.EconomyWorld.Group) as Economy.EconomyWorld;

    bool PlayerNear(Gameplay.Player.PlayerCharacter? p) => p != null && _station!.GetChild<Node3D>(0).Visible
        && (p.Interior == Grid || p.Interior.Host.GlobalPosition.DistanceTo(Grid.Host.GlobalPosition) < ActiveRangeM);

    /// <summary>Visits added by hand (diagnostics: the smoke test walks a crew in).</summary>
    public List<Visit> ExtraVisits { get; } = new();

    IEnumerable<Visit> Visits()
    {
        foreach (var v in ExtraVisits) yield return v;
        if (Eco is not { } eco) yield break;
        foreach (var t in eco.Traders)
            if (t.State == Simulation.Economy.Trader.TraderState.Docked && t.Location == _station!.MarketId)
                yield return new Visit(t.Name, t.DockSeconds - t.SecondsLeft, t.SecondsLeft);
    }

    public override void _PhysicsProcess(double delta)
    {
        var crew = _crew!;
        var player = Player;
        double now = _station!.System.TimeS;
        bool near = PlayerNear(player);
        if (near != Active)
        {
            Active = near;
            if (near) { crew.Place(now); crew.SetVisitors(Visits(), place: true); }
            else StandDown();
        }
        if (!Active) { foreach (var c in _counters) c.Staffed = false; return; }

        crew.SetVisitors(Visits());
        Vector3? playerAt = player?.Interior == Grid ? Grid.ToShipLocal(player.GlobalPosition) : null;
        crew.Step(now, (float)delta, DoorOpen, p => playerAt is { } at && new Vector2(at.X - p.X, at.Z - p.Z).Length() < 0.55f && System.Math.Abs(at.Y - 0.95f - p.Y) < 1.5f);
        foreach (var n in _bodies.Keys.Where(n => !crew.People.Contains(n)).ToList()) Remove(n);
        foreach (var n in crew.People)
        {
            if (!_bodies.TryGetValue(n, out var b)) _bodies[n] = b = Spawn(n);
            var activity = ActivityOf(n);
            var basis = Basis.LookingAt(ToG(n.Facing) with { Y = 0 } is var f && f.LengthSquared() > 1e-6f ? f : Vector3.Forward, Vector3.Up);
            b.Body.Root.Transform = new Transform3D(basis, ToG(n.Position));
            b.Collider.Transform = new Transform3D(Basis.Identity, ToG(n.Position) + Vector3.Up * 0.9f);
            b.Collider.GetChild<CollisionShape3D>(0).Disabled = activity is BodyActivity.Sit or BodyActivity.Sleep;
            b.Body.Animate(basis.Inverse() * ToG(n.Velocity), activity, (float)delta);
        }
        foreach (var c in _counters)
        {
            c.Staffed = crew.OnPost(c.Post);
            // The clerk nods when someone steps up to the counter (TD-094).
            bool served = c.User != null;
            if (served && _served.Add(c) && crew.Graph.Has(c.Post) && crew.People.FirstOrDefault(n => n.Arrived && n.Node == crew.Graph[c.Post]) is { } clerk) { Emote(clerk, "nod"); PlayNpcVoice(clerk); }
            else if (!served) _served.Remove(c);
        }
    }

    readonly HashSet<TradeTerminal> _served = new();

    /// <summary>A person here plays an emote (a wave, a nod), if their body is drawn.</summary>
    public void Emote(Npc n, string id)
    {
        if (_bodies.TryGetValue(n, out var b)) b.Body.PlayEmote(id);
    }

    /// <summary>Plays this person's short voice line, if they have one (counter clerks greet the player).</summary>
    public void PlayNpcVoice(Npc n)
    {
        if (!_bodies.TryGetValue(n, out var b)) return;
        if (b.Body.Root.GetNodeOrNull<AudioStreamPlayer3D>("Voice") is { } v && v.Stream != null && !v.Playing)
            v.Play();
    }

    /// <summary>Back to the abstract rota: bodies gone, counters unstaffed.</summary>
    void StandDown()
    {
        Active = false;
        foreach (var n in _bodies.Keys.ToList()) Remove(n);
        foreach (var c in _counters) c.Staffed = false;
    }

    // A far station is switched off by its anchor (no more ticks to notice the player left): stand down then.
    public override void _Notification(int what)
    {
        if (what == NotificationDisabled && Active) StandDown();
    }

    /// <summary>Whether a named door is open; one shut in front of someone is opened (they press its button).</summary>
    bool DoorOpen(string name)
    {
        if (GetParent().GetNodeOrNull<Door>(name) is not { } door) return true;
        if (!door.Open) door.Toggle();
        return door.OpenFraction > 0.5f;
    }

    BodyActivity ActivityOf(Npc n)
    {
        if (n.Walking) return n.WaitingForDoor != null || n.Velocity == NVector3.Zero ? BodyActivity.Stand : BodyActivity.Walk;
        if (n.Activity == Activity.Sleep) return BodyActivity.Sleep;
        if (_crew!.Graph.IsSeat(n.Node)) return BodyActivity.Sit;
        return n.Activity == Activity.Duty && n.Role != "security" ? BodyActivity.Work : BodyActivity.Stand;
    }

    (IHumanBody, AnimatableBody3D) Spawn(Npc n)
    {
        uint hash = (uint)n.Name.GetHashCode();
        var clothing = n.Role switch
        {
            "clerk" => new Color(0.25f, 0.33f, 0.45f),
            "dock" => new Color(0.85f, 0.55f, 0.15f),
            "security" => new Color(0.12f, 0.14f, 0.18f),
            "medic" => new Color(0.9f, 0.92f, 0.94f),
            _ => new Color(0.35f, 0.45f, 0.3f), // a visiting crew's flight suit
        };
        var body = HumanBodies.Spawn(new BodyLook(1.62f + hash % 29 * 0.01f, clothing));
        body.Root.Name = n.Name.Replace(" ", "");
        Grid.AddChild(body.Root);
        var voice = new AudioStreamPlayer3D { Name = "Voice", MaxDistance = 10f, VolumeDb = -2f };
        body.Root.AddChild(voice);
        string vpath = $"res://Assets/Audio/Voice/npc/{n.Role}.wav";
        if (ResourceLoader.Exists(vpath)) voice.Stream = GD.Load<AudioStream>(vpath);
        var collider = Grid.AddMovingBody(new CapsuleShape3D { Radius = 0.28f, Height = 1.8f }, new Transform3D(Basis.Identity, ToG(n.Position) + Vector3.Up * 0.9f));
        return (body, collider);
    }

    void Remove(Npc n)
    {
        var (body, collider) = _bodies[n];
        body.Root.QueueFree();
        collider.QueueFree();
        _bodies.Remove(n);
    }

    /// <summary>The bodies drawn now (diagnostics).</summary>
    public int BodyCount => _bodies.Count;
    public Node3D? BodyOf(Npc n) => _bodies.TryGetValue(n, out var b) ? b.Body.Root : null;

    static Vector3 ToG(NVector3 v) => new(v.X, v.Y, v.Z);
}
