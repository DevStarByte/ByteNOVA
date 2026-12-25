using System;
using System.Collections.Generic;
using System.Linq;
using ByteNOVA.Simulation.Economy;
using ByteNOVA.Simulation.Factions;
using ByteNOVA.Simulation.Ships;
using ByteNOVA.Simulation.Universe;
using NVector3 = System.Numerics.Vector3;

namespace ByteNOVA.Simulation.Agents;

/// <summary>A faction's armed forces (faction data <c>forces</c>, TD-091): fleet size, money, where it lives and patrols.</summary>
public sealed class ForcesDefinition
{
    /// <summary>"authority" (patrols, escorts, strikes on dens) or "pirates" (hunts traffic in raid zones, lies low).</summary>
    public string Doctrine { get; set; } = "";
    public int StartShips { get; set; }
    public int MaxShips { get; set; }
    /// <summary>A new warship, cr (paid from the treasury: nothing is built from thin air).</summary>
    public long ShipCost { get; set; }
    /// <summary>How long a yard takes to deliver it, game s.</summary>
    public double BuildS { get; set; }
    public long StartTreasury { get; set; }
    /// <summary>Taxes and dues, cr per game hour (the authority's stations; pirates live on fenced loot instead).</summary>
    public double IncomePerHour { get; set; }
    /// <summary>Crew, maintenance and refits per ship, cr per game hour.</summary>
    public double UpkeepPerShipHour { get; set; }
    /// <summary>Where its ships are based (the authority's base point, the pirates' den), universe m.</summary>
    public double[] Home { get; set; } = { 0, 0, 0 };
    /// <summary>The authority's default patrol beat, universe m (flown back and forth).</summary>
    public List<double[]> Beat { get; set; } = new();
    /// <summary>Pirates: what a fence pays for stolen goods, as a share of their base price.</summary>
    public double FenceFraction { get; set; }

    public bool Valid =>
        Doctrine is "authority" or "pirates" && StartShips >= 0 && MaxShips >= Math.Max(1, StartShips) && ShipCost > 0 && BuildS > 0 && StartTreasury >= 0
        && IncomePerHour >= 0 && UpkeepPerShipHour >= 0 && Home is { Length: 3 } && Home.All(double.IsFinite)
        && Beat.All(p => p is { Length: 3 } && p.All(double.IsFinite)) && FenceFraction is >= 0 and <= 1;
}

public enum WarshipTask { Home, Patrol, Hunt, Escort, Strike }

/// <summary>
/// One armed AI ship (pirate or patrol) at any detail level (TD-091). Coarse and abstract it flies analytic legs
/// (<see cref="MinerAgent.Leg"/>) between the points of its task: the beat, a loop round its hunting zone, its home, the
/// den it strikes. At full detail an AI pilot flies the same <see cref="ShipState"/>. Refits are the faction's
/// logistics (TD-078), so the coarse model doesn't burn propellant.
/// </summary>
public sealed class WarshipAgent
{
    public const double CruiseMps = 150, Accel = 3;
    /// <summary>Legs longer than this are long-range drive jumps (TD-071), timed by the drive, m.</summary>
    public const double JumpM = 100_000;
    /// <summary>The drive's trip time for a distance (null: no drive, every leg is flown).</summary>
    public Func<double, double>? Drive { get; set; }
    /// <summary>The current leg is a jump of this many seconds (0: flown).</summary>
    public double LegJumpS { get; private set; }
    /// <summary>Cruising on the drive: out of physics and out of combat (TD-071), so it isn't promoted.</summary>
    public bool Jumping => LegJumpS > 0 && LegElapsed < LegJumpS;
    /// <summary>Loop radius round a hunting zone's centre or a home, m.</summary>
    public const double LoopM = 3000;

    public string Id { get; }
    public string Faction { get; }
    public ShipState Ship { get; set; }
    public AgentLevel Level { get; set; } = AgentLevel.Abstract;
    public WarshipTask Task { get; private set; } = WarshipTask.Home;
    /// <summary>The task's place: its zone's centre, the den, the beat's first point.</summary>
    public UniversePosition Anchor { get; private set; }
    public string? Zone { get; private set; }
    public UniversePosition Position { get; private set; }
    public UniversePosition LegFrom { get; private set; }
    public UniversePosition LegTo { get; private set; }
    public double LegV0 { get; private set; }
    public double LegElapsed { get; private set; }
    int _waypoint;
    IReadOnlyList<UniversePosition> _beat = Array.Empty<UniversePosition>();
    /// <summary>The patrol beat being flown (empty for other tasks).</summary>
    public IReadOnlyList<UniversePosition> Beat => _beat;

    public WarshipAgent(string id, string faction, ShipState ship, UniversePosition at)
    {
        Id = id; Faction = faction; Ship = ship; Position = at; LegFrom = at; LegTo = at; Anchor = at;
    }

    public MinerAgent.Leg CurrentLeg => new(LegFrom.DistanceTo(LegTo), LegV0, CruiseMps, Accel);
    double Duration => LegJumpS > 0 ? LegJumpS : CurrentLeg.Duration;
    double DistanceAt(double t) => LegJumpS > 0 ? LegFrom.DistanceTo(LegTo) * Math.Clamp(t / LegJumpS, 0, 1) : CurrentLeg.DistanceAt(t);
    /// <summary>At its task's place (a strike has arrived at the den).</summary>
    public bool OnStation => LegElapsed >= Duration && Position.DistanceTo(Anchor) <= LoopM * 1.5;
    public NVector3 Velocity => LegJumpS > 0 ? NVector3.Zero : Dir(LegFrom, LegTo) * (float)CurrentLeg.SpeedAt(LegElapsed);

    /// <summary>A new task: flies from where it is (with the speed it has) to the task's first point.</summary>
    public void Assign(WarshipTask task, UniversePosition anchor, string? zone = null, IReadOnlyList<UniversePosition>? beat = null)
    {
        if (task == Task && zone == Zone && anchor == Anchor) return;
        Task = task; Anchor = anchor; Zone = zone; _beat = beat ?? Array.Empty<UniversePosition>(); _waypoint = 0;
        Plan(Position, NextPoint(), Math.Max(0, NVector3.Dot(Velocity, Dir(Position, NextPoint()))));
    }

    public void Tick(double dt)
    {
        if (!(dt > 0) || !double.IsFinite(dt)) return;
        for (int guard = 0; dt > 1e-9 && guard < 64; guard++)
        {
            double left = Duration - LegElapsed;
            if (left > dt) { LegElapsed += dt; Position = Along(LegFrom, LegTo, DistanceAt(LegElapsed)); return; }
            LegElapsed = Duration;
            Position = LegTo;
            dt -= Math.Max(0, left);
            if (Task is WarshipTask.Home or WarshipTask.Strike || LegFrom.DistanceTo(LegTo) < 1) return; // holds where it is
            _waypoint++;
            Plan(Position, NextPoint(), 0);
        }
    }

    /// <summary>Re-bases on the physical ship (demotion, saves): carries on from its spot with the speed it has toward its point.</summary>
    public void Sync(UniversePosition at, NVector3 velocity) => Plan(at, LegTo, Math.Max(0, NVector3.Dot(velocity, Dir(at, LegTo))));

    UniversePosition NextPoint()
    {
        if (Task == WarshipTask.Patrol && _beat.Count > 1)
        {
            int n = _beat.Count, i = _waypoint % (2 * n - 2); // back and forth
            return _beat[i < n ? i : 2 * n - 2 - i];
        }
        if (Task is WarshipTask.Home or WarshipTask.Strike) return Anchor;
        double angle = 2 * Math.PI * (_waypoint % 6) / 6; // a loop round the anchor, as AiPilot patrols round home
        return new UniversePosition(Anchor.X + Math.Cos(angle) * LoopM, Anchor.Y, Anchor.Z + Math.Sin(angle) * LoopM);
    }

    void Plan(UniversePosition from, UniversePosition to, double v0)
    {
        LegFrom = from; LegTo = to; LegV0 = v0; LegElapsed = 0; Position = from;
        double d = from.DistanceTo(to);
        LegJumpS = d > JumpM && Drive != null ? Math.Max(1, Drive(d)) : 0;
    }

    internal static NVector3 Dir(UniversePosition a, UniversePosition b)
    {
        double d = a.DistanceTo(b);
        return d > 1e-9 ? new NVector3((float)((b.X - a.X) / d), (float)((b.Y - a.Y) / d), (float)((b.Z - a.Z) / d)) : NVector3.Zero;
    }

    static UniversePosition Along(UniversePosition a, UniversePosition b, double s)
    {
        double d = a.DistanceTo(b);
        if (d <= 1e-9) return b;
        double f = Math.Clamp(s / d, 0, 1);
        return new UniversePosition(a.X + (b.X - a.X) * f, a.Y + (b.Y - a.Y) * f, a.Z + (b.Z - a.Z) * f);
    }

    public WarshipSave Capture() => new()
    {
        Id = Id, Faction = Faction, Task = Task, Anchor = P(Anchor), Zone = Zone, Position = P(Position), LegFrom = P(LegFrom), LegTo = P(LegTo),
        LegV0 = LegV0, LegElapsed = LegElapsed, LegJumpS = LegJumpS, Waypoint = _waypoint, Beat = _beat.Select(P).ToList(), ShipJson = ShipSave.Serialize(Ship),
        Cargo = Ship.Cargo.Goods.ToDictionary(g => g, Ship.Cargo.Tonnes),
    };

    public static WarshipAgent Restore(WarshipSave s, ShipState ship, EconomyData data)
    {
        var a = new WarshipAgent(s.Id, s.Faction, ship, U(s.Position))
        {
            Task = s.Task, Anchor = U(s.Anchor), Zone = s.Zone, LegFrom = U(s.LegFrom), LegTo = U(s.LegTo), LegV0 = s.LegV0, LegElapsed = s.LegElapsed,
            _waypoint = s.Waypoint, _beat = s.Beat.Select(U).ToList(), LegJumpS = s.LegJumpS,
        };
        Persistence.WorldSave.Fill(ship.Cargo, s.Cargo, data);
        return a;
    }

    static double[] P(UniversePosition p) => new[] { p.X, p.Y, p.Z };
    static UniversePosition U(double[] p) => new(p[0], p[1], p[2]);
}

public sealed class WarshipSave
{
    public string Id { get; set; } = "";
    public string Faction { get; set; } = "";
    public WarshipTask Task { get; set; }
    public double[] Anchor { get; set; } = { 0, 0, 0 };
    public string? Zone { get; set; }
    public double[] Position { get; set; } = { 0, 0, 0 };
    public double[] LegFrom { get; set; } = { 0, 0, 0 };
    public double[] LegTo { get; set; } = { 0, 0, 0 };
    public double LegV0 { get; set; }
    public double LegElapsed { get; set; }
    public double LegJumpS { get; set; }
    public int Waypoint { get; set; }
    public List<double[]> Beat { get; set; } = new();
    public string ShipJson { get; set; } = "";
    public Dictionary<string, double> Cargo { get; set; } = new();

    public bool Valid =>
        !string.IsNullOrEmpty(Id) && !string.IsNullOrEmpty(Faction) && Enum.IsDefined(Task) && ShipJson != null && Cargo != null && Beat != null
        && new[] { Anchor, Position, LegFrom, LegTo }.Concat(Beat).All(p => p is { Length: 3 } && p.All(double.IsFinite))
        && double.IsFinite(LegV0) && LegV0 >= 0 && double.IsFinite(LegJumpS) && LegJumpS >= 0 && double.IsFinite(LegElapsed) && LegElapsed >= 0 && Waypoint >= 0
        && Cargo.Values.All(v => double.IsFinite(v) && v >= 0);
}

public enum Posture { Normal, LieLow, Strike }

/// <summary>A faction's forces at run time: its ships, money, yard and posture.</summary>
public sealed class FactionForces
{
    public string Id { get; }
    public ForcesDefinition Definition { get; }
    public List<WarshipAgent> Ships { get; } = new();
    public double Treasury { get; set; }
    public int Built { get; set; }
    public int Lost { get; set; }
    public int Kills { get; set; }
    /// <summary>Seconds until the ship in the yard is delivered; negative: nothing building.</summary>
    public double BuildLeftS { get; set; } = -1;
    public Posture Posture { get; set; }
    public double PostureUntilS { get; set; }
    public int NextShipNumber { get; set; }

    public FactionForces(string id, ForcesDefinition definition) { Id = id; Definition = definition; Treasury = definition.StartTreasury; }
    /// <summary>Every ship it ever had is still flying or was lost: start + built − lost = flying.</summary>
    public bool BooksBalance => Definition.StartShips + Built - Lost == Ships.Count;
}

/// <summary>What the faction world needs from the game (or the tests): a fresh ship, and who is flying physically.</summary>
public interface IFactionHost
{
    ShipState NewShip();
    /// <summary>A fresh warship for a faction's fleet; defaults to the host's standard ship.</summary>
    ShipState NewWarship(string faction) => NewShip();
    /// <summary>The pirates' den stash (TD-081): raids fill it, the fence and new ships empty it.</summary>
    CargoHold PirateStash { get; }
    /// <summary>The long-range drive's trip time for a distance, s (TD-071).</summary>
    double TripSeconds(double distanceM);
}

/// <summary>
/// The factions' war (TD-091), engine-free and deterministic. Every game hour each faction is paid (taxes; the pirates fence
/// their stash), pays upkeep, and buys a ship when it can afford one and has room (delivered after the yard time). Raid heat
/// per zone (raids, decaying over half a day) steers both sides: the authority sends its patrols to the hottest zone, escorts
/// traffic through it, and strikes the den when it is clearly stronger and its data says it fights the pirates; pirates
/// hunt in the zone patrols cover least, lie low when outgunned or after a strike, and rebuild from loot. Raids where nobody
/// watches are encounters between these agents (<see cref="Raid"/>); where the player is, they are physical (TD-062).
/// Losses are real: a ship lost is gone from its faction until a new one is paid for.
/// </summary>
public sealed class FactionWorld
{
    public const double StrategyStepS = 3600, HeatHalfLifeS = 12 * 3600, LieLowS = 6 * 3600;
    /// <summary>Raid heat in a zone above which the authority escorts traffic through it.</summary>
    public const double EscortHeat = 1.5;
    /// <summary>Total raid heat above which the authority considers a strike on the den.</summary>
    public const double StrikeHeat = 3;
    /// <summary>An escort cuts a raid's chance to this share, and fights if it comes anyway.</summary>
    public const double EscortFactor = 0.3;

    readonly EconomyData _eco;
    readonly IReadOnlyList<FactionDefinition> _factions;
    readonly IFactionHost _host;
    readonly Dictionary<string, FactionForces> _forces = new();
    readonly Dictionary<string, double> _heat = new();
    readonly List<(double At, string Text)> _news = new();
    ulong _rng = 0x5EED_F00D_1234_5678UL;
    double _strategyClock;
    public double Now { get; private set; }

    public IReadOnlyDictionary<string, FactionForces> Forces => _forces;
    public IReadOnlyDictionary<string, double> Heat => _heat;
    public IEnumerable<(double At, string Text)> News => _news;
    public FactionForces? Authority => _forces.Values.FirstOrDefault(f => f.Definition.Doctrine == "authority");
    public FactionForces? Pirates => _forces.Values.FirstOrDefault(f => f.Definition.Doctrine == "pirates");
    public IEnumerable<WarshipAgent> Ships => _forces.Values.SelectMany(f => f.Ships);

    // Books (TD-091): goods the pirates took, fenced, and cargo lost with ships destroyed out of sight.
    public double StolenTonnes { get; private set; }
    public double FencedTonnes { get; private set; }
    public double LostCargoTonnes { get; private set; }
    /// <summary>Stolen goods loaded from the den into new pirate ships.</summary>
    public double LoadedTonnes { get; private set; }
    public int Raids { get; private set; }
    public int RaidsBeaten { get; private set; }
    public int Strikes { get; private set; }

    /// <summary>Raised when a warship is lost out of sight (the director frees nothing: abstract ships have no node).</summary>
    public event Action<WarshipAgent>? ShipLost;
    /// <summary>Raised when a yard delivers a new warship.</summary>
    public event Action<WarshipAgent>? ShipBuilt;

    public FactionWorld(IEnumerable<FactionDefinition> factions, EconomyData eco, IFactionHost host, IReadOnlyDictionary<string, IReadOnlyList<UniversePosition>>? startPositions = null)
    {
        _eco = eco; _factions = factions.ToList(); _host = host;
        foreach (var f in _factions.Where(f => f.Forces != null))
        {
            var forces = new FactionForces(f.Id, f.Forces!);
            _forces[f.Id] = forces;
            var starts = startPositions?.GetValueOrDefault(f.Id);
            for (int i = 0; i < f.Forces!.StartShips; i++)
                forces.Ships.Add(NewAgent(forces, starts != null && i < starts.Count ? starts[i] : U(f.Forces.Home)));
        }
        foreach (var z in eco.RaidZones) _heat[z.Name] = 0;
        Decide(); // first orders
    }

    WarshipAgent NewAgent(FactionForces forces, UniversePosition at)
    {
        var ship = _host.NewWarship(forces.Id);
        if (forces.Definition.Doctrine == "pirates") // sets out with the stash (TD-081)
        {
            double before = _host.PirateStash.Goods.Sum(_host.PirateStash.Tonnes);
            Salvage.StockPirate(ship.Cargo, _host.PirateStash, _eco, new Random((int)(Next() * int.MaxValue)));
            LoadedTonnes += before - _host.PirateStash.Goods.Sum(_host.PirateStash.Tonnes);
        }
        return new WarshipAgent($"{forces.Id}-{++forces.NextShipNumber}", forces.Id, ship, at) { Drive = _host.TripSeconds };
    }

    bool Hostile(string a, string b) =>
        _factions.Any(f => f.Id == a && f.HostileTo.Contains(b)) || _factions.Any(f => f.Id == b && f.HostileTo.Contains(a));

    /// <summary>Moves coarse and abstract warships (full ones are flown physically) and runs the hourly strategy.</summary>
    Func<WarshipAgent, bool> _physical = _ => false;
    /// <summary>Flown physically right now: out-of-sight encounters never take such a ship (the player would see it vanish).</summary>
    bool Physical(WarshipAgent s) => _physical(s);

    public void Tick(double dt, Func<WarshipAgent, bool>? physical = null)
    {
        if (!(dt > 0) || !double.IsFinite(dt)) return;
        _physical = physical ?? (_ => false);
        Now += dt;
        foreach (var s in Ships) if (physical?.Invoke(s) != true) s.Tick(dt);
        foreach (var f in _forces.Values)
            if (f.BuildLeftS >= 0 && (f.BuildLeftS -= dt) < 0)
            {
                var ship = NewAgent(f, U(f.Definition.Home));
                f.Ships.Add(ship);
                f.Built++;
                Say($"{Name(f.Id)}: a new ship joins the fleet ({f.Ships.Count} flying).");
                ShipBuilt?.Invoke(ship);
                Decide();
            }
        if (Authority is { Posture: Posture.Strike } a && a.Ships.Where(s => s.Task == WarshipTask.Strike).ToList() is { Count: > 0 } strikers
            && strikers.All(s => s.OnStation || physical?.Invoke(s) == true) && strikers.Any(s => s.OnStation))
            ResolveStrike(a, strikers.Where(s => physical?.Invoke(s) != true).ToList());
        _strategyClock += dt;
        while (_strategyClock >= StrategyStepS)
        {
            _strategyClock -= StrategyStepS;
            Economy(StrategyStepS / 3600);
            Decide();
        }
    }

    void Economy(double hours)
    {
        foreach (var (z, h) in _heat.ToList()) _heat[z] = h * Math.Pow(0.5, hours * 3600 / HeatHalfLifeS);
        foreach (var f in _forces.Values)
        {
            f.Treasury += f.Definition.IncomePerHour * hours - f.Definition.UpkeepPerShipHour * f.Ships.Count * hours;
            if (f.Definition.Doctrine == "pirates") // the fence buys what the den holds
                foreach (var id in _host.PirateStash.Goods.ToList())
                {
                    double t = _host.PirateStash.Tonnes(id);
                    f.Treasury += t * _eco.Commodity(id).BasePrice * f.Definition.FenceFraction;
                    FencedTonnes += t;
                    _host.PirateStash.Remove(_eco.Commodity(id), t);
                }
            if (f.BuildLeftS < 0 && f.Ships.Count < f.Definition.MaxShips && f.Treasury >= f.Definition.ShipCost)
            {
                f.Treasury -= f.Definition.ShipCost;
                f.BuildLeftS = f.Definition.BuildS;
            }
        }
    }

    /// <summary>Both sides' orders from strength, heat and the data's hostility.</summary>
    void Decide()
    {
        var a = Authority; var p = Pirates;
        int auth = a?.Ships.Count ?? 0, pir = p?.Ships.Count ?? 0;
        var zones = _eco.RaidZones;
        if (a != null)
        {
            bool canStrike = p != null && Hostile(a.Id, p.Id) && pir > 0 && auth >= pir + 1 && _heat.Values.Sum() >= StrikeHeat;
            if (a.Posture == Posture.Strike && (pir == 0 || Now >= a.PostureUntilS)) a.Posture = Posture.Normal; // done, or called off
            if (a.Posture != Posture.Strike && canStrike)
            {
                a.Posture = Posture.Strike;
                a.PostureUntilS = Now + LieLowS;
                Say($"{Name(a.Id)}: strike on the pirate den ordered ({auth} ships against {pir}).");
            }
            var beat = a.Definition.Beat.Select(U).ToList();
            // Patrols spread over the zones that have seen raids, hottest first; with none, they fly the beat.
            var hot = zones.Where(z => _heat[z.Name] > 0.5).OrderByDescending(z => _heat[z.Name]).ThenBy(z => z.Name).ToList();
            for (int i = 0; i < a.Ships.Count; i++)
            {
                var s = a.Ships[i];
                if (a.Posture == Posture.Strike && p != null) s.Assign(WarshipTask.Strike, U(p.Definition.Home));
                else if (hot.Count > 0 && hot[i % hot.Count] is var z) s.Assign(WarshipTask.Patrol, ZoneCentre(z), z.Name, new[] { U(a.Definition.Home), ZoneCentre(z) });
                else s.Assign(WarshipTask.Patrol, beat.FirstOrDefault(U(a.Definition.Home)), null, beat);
            }
        }
        if (p != null)
        {
            // Lying low costs: with less than a day's upkeep in the chest, hunger sends them hunting whatever the odds.
            bool hungry = p.Treasury < p.Definition.UpkeepPerShipHour * pir * 24;
            if (p.Posture == Posture.LieLow && (Now >= p.PostureUntilS || hungry))
            {
                p.Posture = Posture.Normal;
                if (hungry) Say($"{Name(p.Id)}: short of money, they are out hunting again.");
            }
            if (p.Posture == Posture.Normal && auth >= pir + 2 && pir > 0 && !hungry)
            {
                p.Posture = Posture.LieLow;
                p.PostureUntilS = Now + LieLowS;
                Say($"{Name(p.Id)}: outgunned, they lie low in the den.");
            }
            // Hunt where patrols cover least (ties: the first zone in the data).
            var zone = zones.OrderBy(z => a?.Ships.Count(s => s.Zone == z.Name) ?? 0).FirstOrDefault();
            foreach (var s in p.Ships)
                if (p.Posture == Posture.LieLow || zone == null) s.Assign(WarshipTask.Home, U(p.Definition.Home));
                else s.Assign(WarshipTask.Hunt, ZoneCentre(zone), zone.Name);
        }
    }

    static UniversePosition ZoneCentre(EconomyData.RaidZone z) => new(z.Center[0], z.Center[1], z.Center[2]);

    /// <summary>
    /// A trip from a to b out of the player's sight (a trader, hauler or miner): for every raid zone it crosses, the pirates
    /// hunting there may come (more of them, likelier; patrols there make it less likely; an escort cuts it to a third and
    /// fights). True if the cargo is taken. Deterministic in the world's own stream.
    /// </summary>
    public bool Raid(UniversePosition a, UniversePosition b, string victim)
    {
        var pirates = Pirates;
        if (pirates == null || pirates.Posture == Posture.LieLow) return false;
        foreach (var zone in _eco.RaidZones.Where(z => z.Covers(a, b)))
        {
            var raiders = pirates.Ships.Where(s => s.Task == WarshipTask.Hunt && s.Zone == zone.Name).ToList();
            if (raiders.Count == 0) continue;
            var patrols = Authority?.Ships.Where(s => s.Zone == zone.Name && s.Task == WarshipTask.Patrol).ToList() ?? new();
            bool escorted = patrols.Count > 0 && _heat[zone.Name] >= EscortHeat;
            double chance = zone.ChancePerPass * Math.Min(1, raiders.Count / 2.0) * (1 - patrols.Count / (double)(patrols.Count + raiders.Count + 1))
                            * (escorted ? EscortFactor : 1);
            if (Next() >= chance) continue;
            if (escorted) // the escort fights: a raider may die, the escort may die, the raid may be beaten off
            {
                var r = raiders.Where(x => !Physical(x)).ToList(); var e = patrols.Where(x => !Physical(x)).ToList();
                if (Next() < 0.4 && r.Count > 0) Lose(r[(int)(Next() * r.Count) % r.Count], Authority!.Id, $"escort of {victim}");
                if (Next() < 0.2 && e.Count > 0) Lose(e[(int)(Next() * e.Count) % e.Count], pirates.Id, $"escorting {victim}");
                if (Next() >= 0.3) { RaidsBeaten++; Say($"{victim}: raiders beaten off by its Authority escort in {zone.Name}."); continue; }
            }
            _heat[zone.Name] += 1;
            Raids++;
            Say($"{victim}: raided in {zone.Name}, cargo taken.");
            return true;
        }
        return false;
    }

    /// <summary>The odds a trip from a to b out of sight is raided right now (what traders weigh when they plan), no side effects.</summary>
    public double RaidRisk(UniversePosition a, UniversePosition b)
    {
        var pirates = Pirates;
        if (pirates == null || pirates.Posture == Posture.LieLow) return 0;
        double safe = 1;
        foreach (var zone in _eco.RaidZones.Where(z => z.Covers(a, b)))
        {
            int raiders = pirates.Ships.Count(s => s.Task == WarshipTask.Hunt && s.Zone == zone.Name);
            if (raiders == 0) continue;
            int patrols = Authority?.Ships.Count(s => s.Zone == zone.Name && s.Task == WarshipTask.Patrol) ?? 0;
            bool escorted = patrols > 0 && _heat[zone.Name] >= EscortHeat;
            double chance = zone.ChancePerPass * Math.Min(1, raiders / 2.0) * (1 - patrols / (double)(patrols + raiders + 1)) * (escorted ? EscortFactor * 0.3 : 1);
            safe *= 1 - chance;
        }
        return 1 - safe;
    }

    /// <summary>The pirates took this (the victim reports what it lost).</summary>
    public void Stolen(double tonnes) => StolenTonnes += tonnes;

    void ResolveStrike(FactionForces a, List<WarshipAgent> strikers)
    {
        var p = Pirates!;
        Strikes++;
        // Exchanges at the den: each side loses a ship in proportion to the other's numbers (the den's guns add one). Once half
        // their ships are gone the rest scatter into the belt, so a strike hurts the pirates without wiping them out.
        int rounds = (p.Ships.Count + 1) / 2;
        for (int round = 0; round < rounds && strikers.Count > 0 && p.Ships.Any(x => !Physical(x)); round++)
        {
            int atk = strikers.Count, def = p.Ships.Count + 1;
            var defenders = p.Ships.Where(x => !Physical(x)).ToList();
            if (Next() < atk / (double)(atk + def) && defenders.Count > 0) Lose(defenders[(int)(Next() * defenders.Count) % defenders.Count], a.Id, "the strike on the den");
            if (Next() < def / (double)(atk + def) * 0.5 && strikers.Count > 0)
            {
                var lost = strikers[(int)(Next() * strikers.Count) % strikers.Count];
                strikers.Remove(lost);
                Lose(lost, p.Id, "the strike on the den");
            }
        }
        a.Posture = Posture.Normal;
        foreach (var z in _heat.Keys.ToList()) _heat[z] = 0;
        p.Posture = Posture.LieLow;
        p.PostureUntilS = Now + LieLowS;
        Say($"{Name(a.Id)}: strike on the den over: {p.Ships.Count} pirate ships left, {a.Ships.Count} patrols.");
        Decide();
    }

    /// <summary>A warship is lost (physically destroyed, or in an encounter out of sight). Its cargo goes with it.</summary>
    public void Lose(WarshipAgent ship, string? by, string where, bool physical = false)
    {
        if (!_forces.TryGetValue(ship.Faction, out var f) || !f.Ships.Remove(ship)) return;
        f.Lost++;
        if (by != null && _forces.TryGetValue(by, out var killer)) killer.Kills++;
        if (!physical) LostCargoTonnes += ship.Ship.Cargo.Goods.Sum(ship.Ship.Cargo.Tonnes); // a physical wreck keeps it (TD-081)
        Say($"{Name(f.Id)}: lost a ship in {where} ({f.Ships.Count} left).");
        ShipLost?.Invoke(ship);
        Decide();
    }

    /// <summary>How strong the pirates are, for bounties (TD-080): ships flying.</summary>
    public int PirateShips => Pirates?.Ships.Count ?? 0;

    string Name(string id) => _factions.FirstOrDefault(f => f.Id == id)?.Name ?? id;

    void Say(string text)
    {
        _news.Add((Now, text));
        if (_news.Count > 12) _news.RemoveAt(0);
    }

    double Next()
    {
        ulong z = _rng += 0x9E3779B97F4A7C15UL;
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
        return ((z ^ (z >> 31)) >> 11) * (1.0 / (1UL << 53));
    }

    static UniversePosition U(double[] p) => new(p[0], p[1], p[2]);

    // Saves (optional fields: no save version of their own).

    public FactionWorldSave Capture() => new()
    {
        Now = Now, StrategyClock = _strategyClock, Rng = _rng, Heat = new(_heat), StolenTonnes = StolenTonnes, FencedTonnes = FencedTonnes,
        LostCargoTonnes = LostCargoTonnes, LoadedTonnes = LoadedTonnes, Raids = Raids, RaidsBeaten = RaidsBeaten, Strikes = Strikes,
        News = _news.Select(n => new FactionWorldSave.NewsSave { At = n.At, Text = n.Text }).ToList(),
        Forces = _forces.Values.Select(f => new FactionWorldSave.ForcesSave
        {
            Id = f.Id, Treasury = f.Treasury, Built = f.Built, Lost = f.Lost, Kills = f.Kills, BuildLeftS = f.BuildLeftS, Posture = f.Posture,
            PostureUntilS = f.PostureUntilS, NextShipNumber = f.NextShipNumber, Ships = f.Ships.Select(s => s.Capture()).ToList(),
        }).ToList(),
    };

    /// <summary>Restores a validated save; ship states come deserialized from the caller (who checked them first).</summary>
    public void Restore(FactionWorldSave s, Func<WarshipSave, ShipState> ship)
    {
        Now = s.Now; _strategyClock = s.StrategyClock; _rng = s.Rng; StolenTonnes = s.StolenTonnes; FencedTonnes = s.FencedTonnes;
        LostCargoTonnes = s.LostCargoTonnes; LoadedTonnes = s.LoadedTonnes; Raids = s.Raids; RaidsBeaten = s.RaidsBeaten; Strikes = s.Strikes;
        foreach (var z in _heat.Keys.ToList()) _heat[z] = s.Heat.GetValueOrDefault(z);
        _news.Clear();
        _news.AddRange(s.News.Select(n => (n.At, n.Text)));
        foreach (var fs in s.Forces)
        {
            if (!_forces.TryGetValue(fs.Id, out var f)) continue;
            f.Treasury = fs.Treasury; f.Built = fs.Built; f.Lost = fs.Lost; f.Kills = fs.Kills; f.BuildLeftS = fs.BuildLeftS;
            f.Posture = fs.Posture; f.PostureUntilS = fs.PostureUntilS; f.NextShipNumber = fs.NextShipNumber;
            f.Ships.Clear();
            f.Ships.AddRange(fs.Ships.Select(w => { var a = WarshipAgent.Restore(w, ship(w), _eco); a.Drive = _host.TripSeconds; return a; }));
        }
    }
}

public sealed class FactionWorldSave
{
    public double Now { get; set; }
    public double StrategyClock { get; set; }
    public ulong Rng { get; set; }
    public Dictionary<string, double> Heat { get; set; } = new();
    public double StolenTonnes { get; set; }
    public double FencedTonnes { get; set; }
    public double LostCargoTonnes { get; set; }
    public double LoadedTonnes { get; set; }
    public int Raids { get; set; }
    public int RaidsBeaten { get; set; }
    public int Strikes { get; set; }
    public List<NewsSave> News { get; set; } = new();
    public List<ForcesSave> Forces { get; set; } = new();

    public sealed class NewsSave { public double At { get; set; } public string Text { get; set; } = ""; }

    public sealed class ForcesSave
    {
        public string Id { get; set; } = "";
        public double Treasury { get; set; }
        public int Built { get; set; }
        public int Lost { get; set; }
        public int Kills { get; set; }
        public double BuildLeftS { get; set; }
        public Posture Posture { get; set; }
        public double PostureUntilS { get; set; }
        public int NextShipNumber { get; set; }
        public List<WarshipSave> Ships { get; set; } = new();
    }

    public bool Valid =>
        new[] { Now, StrategyClock, StolenTonnes, FencedTonnes, LostCargoTonnes }.All(v => double.IsFinite(v) && v >= 0)
        && Heat != null && Heat.Values.All(v => double.IsFinite(v) && v >= 0) && News != null && Forces != null
        && Forces.All(f => f != null && double.IsFinite(f.Treasury) && double.IsFinite(f.BuildLeftS) && double.IsFinite(f.PostureUntilS)
                           && f.Built >= 0 && f.Lost >= 0 && f.Kills >= 0 && Enum.IsDefined(f.Posture) && f.Ships != null && f.Ships.All(w => w != null && w.Valid));
}
