using System;
using System.Collections.Generic;
using System.Linq;
using ByteNOVA.Gameplay.Ships;
using ByteNOVA.Simulation.Agents;
using ByteNOVA.Simulation.Economy;
using ByteNOVA.Simulation.Mining;
using ByteNOVA.Simulation.Ships;
using ByteNOVA.Simulation.Universe;
using ByteNOVA.World.Universe;
using Godot;

namespace ByteNOVA.World.Agents;

/// <summary>
/// Agent LOD (TD-087): runs the NPC miners at three detail levels and moves them between levels. Every second it
/// classifies each miner: <see cref="AgentLevel.Full"/> where sector streaming says space is loaded (a pooled Kestrel
/// flown by a <see cref="MinerPilot"/> takes over, placed exactly where the coarse simulation has it), Coarse within
/// <see cref="AgentLod.CoarseRangeM"/> (the deterministic model ticked every second), else Abstract (the same model in
/// <see cref="AbstractStepS"/> steps). Time is owed per agent and paid in full before any level change, so nothing is
/// simulated twice or skipped; promotion and demotion hand over the same <see cref="ShipState"/> (cargo, propellant,
/// damage) with nothing copied. Streaming owns loading by place (<see cref="ISectorQuery"/>); this owns agents.
/// </summary>
public partial class AgentDirector : Node, IMinerWorld
{
    public const string Group = "agents";
    /// <summary>Abstract agents are stepped this often, game s.</summary>
    public const double AbstractStepS = 60;
    /// <summary>A full ship must have been outside loaded space this long before it is demoted (no flicker at the edge), s.</summary>
    public const double DemoteAfterS = 10;

    [Export] public Economy.EconomyWorld Economy { get; set; } = null!;
    [Export] public WorldOrigin Origin { get; set; } = null!;

    /// <summary>Sector streaming's answers; until the streamer exists, the master tree's single belt field (see <see cref="LocalSectors"/>).</summary>
    public ISectorQuery Sectors { get; set; } = null!;
    public EconomyData Data => Economy.Data;
    readonly List<MinerAgent> _miners = new();
    public IReadOnlyList<MinerAgent> Miners => _miners;
    readonly Dictionary<MinerAgent, double> _owed = new();
    readonly Dictionary<MinerAgent, double> _outsideFor = new();
    double _lodClock;
    public int Promotions { get; private set; }
    public int Demotions { get; private set; }
    public int Losses { get; private set; }
    /// <summary>How far the last promoted ship landed from where the model had it, m (float placement near the origin).</summary>
    public double LastPromotionErrorM { get; private set; }

    public IEnumerable<MinerPilot> Pilots => GetChildren().OfType<MinerPilot>();
    public MinerPilot? PilotOf(MinerAgent agent) => Pilots.FirstOrDefault(p => p.Agent == agent);
    /// <summary>The agent flying this ship, if any: streaming and others must leave its node alone.</summary>
    public bool Owns(ShipController ship) => Pilots.Any(p => p.Ship == ship && p.Agent != null);

    public override void _EnterTree() => AddToGroup(Group);

    public override void _Ready()
    {
        Sectors ??= new LocalSectors(GetTree(), Origin);
        Sectors.SectorLoaded += _ => _lodClock = 1; // classify now
        Sectors.SectorUnloaded += OnSectorUnloaded;
        Callable.From(Spawn).CallDeferred(); // after the stations and ships are ready
    }

    void Spawn()
    {
        int n = Data.Miners.Count;
        for (int i = 0; i < n; i++)
        {
            var d = Data.Miners[i];
            // Staggered first departures, so the claim's pad isn't a queue at the start.
            var miner = new MinerAgent(d.Name, d.Home, d.Field, NewShip(), Data.MinerCredits, DockPoint(d.Home), Data.DockSeconds * (i + 1) / Math.Max(1, n));
            _miners.Add(miner);
            _owed[miner] = 0;
        }
        SpawnFactions();
    }

    public override void _PhysicsProcess(double delta)
    {
        if (!(delta > 0)) return;
        _warOwed += delta;
        foreach (var m in _miners)
            if (m.Level != AgentLevel.Full) _owed[m] += delta; // physical ships live in real time; the rest are owed it
        _lodClock += delta;
        bool second = _lodClock >= 1;
        if (second)
        {
            _lodClock = Math.Min(_lodClock - 1, 1);
            Classify(delta);
            WarSecond();
        }
        foreach (var m in _miners)
        {
            if (m.Level == AgentLevel.Full) continue;
            double step = m.Level == AgentLevel.Coarse ? 1 : AbstractStepS;
            if (_owed[m] >= step) Pay(m);
        }
    }

    /// <summary>Simulates everything this agent is owed, now.</summary>
    void Pay(MinerAgent m)
    {
        double owed = _owed[m];
        _owed[m] = 0;
        if (owed > 0 && m.Level != AgentLevel.Full) m.Tick(owed, this, _miners);
    }

    UniversePosition Player => WorldOrigin.Offset; // the engine origin stays within a re-centring threshold of the player

    void Classify(double delta)
    {
        foreach (var m in _miners)
        {
            if (m.Level == AgentLevel.Full)
            {
                if (PilotOf(m) is not { } pilot) { m.Level = AgentLevel.Coarse; continue; }
                var at = Origin.UniverseOf(pilot.Ship);
                _outsideFor[m] = Sectors.IsLoaded(at) ? 0 : _outsideFor.GetValueOrDefault(m) + 1;
                if (_outsideFor[m] >= DemoteAfterS) Demote(m, at.DistanceTo(Player) <= AgentLod.CoarseRangeM ? AgentLevel.Coarse : AgentLevel.Abstract);
                continue;
            }
            Pay(m); // up to date before it may change level
            var want = AgentLod.Classify(m.Position, Player, Sectors, canFly: m.Phase != MinerAgent.MinerPhase.Docked);
            if (want == AgentLevel.Full && !Promote(m)) want = AgentLevel.Coarse; // no free ship: keep it coarse and close
            else if (want != AgentLevel.Full) m.Level = want;
        }
    }

    bool Promote(MinerAgent m)
    {
        var pilot = Pilots.FirstOrDefault(p => p.Agent == null);
        if (pilot == null) return false;
        var (at, velocity, facing) = m.Promote();
        pilot.Take(m, at, new Vector3(velocity.X, velocity.Y, velocity.Z), new Vector3(facing.X, facing.Y, facing.Z));
        LastPromotionErrorM = WorldOrigin.ToUniverse(pilot.Ship.GlobalPosition).DistanceTo(at);
        _outsideFor[m] = 0;
        Promotions++;
        return true;
    }

    /// <summary>Hands a physical miner back to the coarse or abstract model, from where the ship is.</summary>
    public void Demote(MinerAgent m, AgentLevel level)
    {
        if (PilotOf(m) is not { } pilot) return;
        var v = pilot.Ship.LinearVelocity;
        m.Demote(Origin.UniverseOf(pilot.Ship), new System.Numerics.Vector3(v.X, v.Y, v.Z), level);
        pilot.Release();
        _owed[m] = 0;
        Demotions++;
    }

    /// <summary>A pilot reports its miner docked: it leaves physics and waits out its turnaround in the model.</summary>
    public void Docked(MinerPilot pilot, MinerAgent m)
    {
        pilot.Release();
        m.Level = AgentLevel.Coarse;
        _owed[m] = 0;
    }

    /// <summary>A pilot reports its ship destroyed (its wreck keeps the cargo, TD-081).</summary>
    public void Lost(MinerPilot pilot, MinerAgent m)
    {
        pilot.Release();
        m.Lost(this);
        m.Level = AgentLevel.Coarse;
        _owed[m] = 0;
        Losses++;
    }

    void OnSectorUnloaded(string sectorId)
    {
        foreach (var m in _miners.Where(m => m.Level == AgentLevel.Full && m.FieldId == sectorId).ToList())
            Demote(m, AgentLevel.Coarse); // before the field's rocks and colliders go
    }

    // IMinerWorld

    public Market? Market(string id) => Economy.Market(id);

    /// <summary>Where traffic leaves and enters a hangar: 300 m out on the station's hangar axis, clear of the structure (TD-078).</summary>
    public static readonly Vector3 DockLocal = new(0f, 6f, 300f);

    public UniversePosition DockPoint(string marketId)
    {
        if (Economy.Station(marketId) is not { } station) return WorldOrigin.Offset;
        var offset = station.GlobalBasis * DockLocal;
        return station.UniversePos + new System.Numerics.Vector3(offset.X, offset.Y, offset.Z);
    }

    public void Stolen(string good, double tonnes)
    {
        Economy.PirateStash.Add(Data.Commodity(good), tonnes);
        Factions?.Stolen(tonnes);
    }

    public ShipState NewShip()
    {
        var reference = Pilots.First().Ship;
        return new ShipState(reference.State.Definition, reference.Catalog);
    }

    // Saves

    /// <summary>Every miner as it is now; physical ones from where their ship is.</summary>
    public List<MinerSave> Capture()
    {
        foreach (var m in _miners)
        {
            if (PilotOf(m) is { } pilot && m.Level == AgentLevel.Full)
            {
                var v = pilot.Ship.LinearVelocity;
                m.Sync(Origin.UniverseOf(pilot.Ship), new System.Numerics.Vector3(v.X, v.Y, v.Z));
            }
            else Pay(m);
        }
        return _miners.Select(m => m.Capture()).ToList();
    }

    /// <summary>Puts saved miners back (ships already deserialized and validated by the caller); a miner the save doesn't know starts fresh.</summary>
    public void Restore(IReadOnlyList<MinerSave> saved, IReadOnlyList<ShipState> ships)
    {
        foreach (var p in Pilots.Where(p => p.Agent != null).ToList()) p.Release();
        for (int i = 0; i < saved.Count; i++)
            if (_miners.FirstOrDefault(m => m.Name == saved[i].Name) is { } m) m.Restore(saved[i], ships[i], Data);
        foreach (var m in _miners) { _owed[m] = 0; _outsideFor[m] = 0; }
        _lodClock = 1;
    }

    /// <summary>One line per miner for diagnostics (autoplay, smoke test).</summary>
    public string Describe(MinerAgent m) =>
        $"{m.Name,-14} {m.Level,-8} {m.Phase,-8} rock {m.TargetRock,4}  hold {m.Hold.UsedM3,4:F1} m³  fuel {m.Ship.Propellant,5:F0} kg  hull {m.Ship.HullHealth:P0}  " +
        $"trips {m.Trips}  raided {m.TimesRaided}  credits {m.Account.Credits}  from player {m.Position.DistanceTo(Player) / 1000,8:F1} km";
}

/// <summary>
/// Stand-in for sector streaming (TD-084) until it lands: the master tree's static belt field(s) as AsteroidField nodes,
/// loaded within 100 km of the player (the streamer's bubble). Never raises the events: the fields never stream.
/// shortcut: replaced by SectorStreamer : ISectorQuery when bytenova-42's branch is merged.
/// </summary>
public sealed class LocalSectors : ISectorQuery
{
    public const double LoadM = 100_000;
    readonly SceneTree _tree;
    readonly WorldOrigin _origin;

    public LocalSectors(SceneTree tree, WorldOrigin origin) { _tree = tree; _origin = origin; }

    Asteroids.AsteroidField? Node(string fieldId) =>
        _tree.GetNodesInGroup(Asteroids.AsteroidField.Group).OfType<Asteroids.AsteroidField>().FirstOrDefault(f => f.FieldId == fieldId && f.Rocks != null);

    public bool IsLoaded(UniversePosition p) => p.DistanceTo(WorldOrigin.Offset) < LoadM;
    public RockField? Field(string fieldId) => Node(fieldId)?.Rocks;

    public UniversePosition RockPosition(string fieldId, int index)
    {
        var field = Node(fieldId) ?? throw new InvalidOperationException($"No field '{fieldId}'");
        var c = field.LocalObstacles[index].Center;
        var offset = field.GlobalBasis * new Vector3(c.X, c.Y, c.Z);
        return _origin.UniverseOf(field) + new System.Numerics.Vector3(offset.X, offset.Y, offset.Z);
    }

#pragma warning disable CS0067 // static fields: nothing streams yet
    public event Action<string>? SectorLoaded, SectorUnloaded;
#pragma warning restore CS0067
}
