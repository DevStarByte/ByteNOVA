using System;
using System.Collections.Generic;
using System.Linq;
using ByteNOVA.Simulation.Economy;
using ByteNOVA.Simulation.Mining;
using ByteNOVA.Simulation.Ships;
using ByteNOVA.Simulation.Universe;
using NVector3 = System.Numerics.Vector3;

namespace ByteNOVA.Simulation.Agents;

/// <summary>What a miner needs from the world, engine-free (the game's director and the unit tests both provide it).</summary>
public interface IMinerWorld
{
    EconomyData Data { get; }
    ISectorQuery Sectors { get; }
    Market? Market(string id);
    /// <summary>Where a ship leaves and enters a station's hangar right now: clear of the structure on the hangar axis.</summary>
    UniversePosition DockPoint(string marketId);
    /// <summary>Pirates took this from a miner (into the den's stash, TD-081).</summary>
    void Stolen(string good, double tonnes);
    /// <summary>A factory-fresh ship of the type miners fly (a Kestrel with its ML-1 laser, TD-032).</summary>
    ShipState NewShip();
    /// <summary>Is this trip out of the player's sight raided? (an encounter with the pirates hunting there, TD-091)</summary>
    bool Raided(UniversePosition from, UniversePosition to, string victim);
}

/// <summary>
/// An NPC miner (TD-087): undocks from its home station, flies to the richest free rock of its belt field that is not
/// too far, cuts it with its own mining laser into its own hold until the hold is full (a depleted rock sends it to the
/// next one), flies home, sells the ore and ice there, buys the dock's service (repair, propellant) with its own money and
/// goes out again. Its <see cref="Ship"/> is the same <see cref="ShipState"/> object the physical ship flies with, so cargo,
/// propellant and damage carry over between detail levels with nothing copied.
/// Coarse and abstract simulation are one deterministic model: legs are analytic (accelerate, cruise, brake at the ship's
/// own braking acceleration), mining is linear in time, and <see cref="Tick"/> steps from event to event, so one big
/// step gives the same result as many small ones. Full simulation is the physical ship (MinerPilot), which reports the
/// same phase changes through <see cref="BeginMining"/>, <see cref="EndMining"/> and <see cref="Arrive"/>.
/// </summary>
public sealed class MinerAgent
{
    public enum MinerPhase { Docked, Outbound, Mining, Inbound }

    /// <summary>Cruise speed between rocks and the station, as station traffic flies (TD-059), m/s.</summary>
    public const double CruiseMps = 75;
    /// <summary>Hold this far off a rock's bounding radius: inside the laser's 250 m reach, m.</summary>
    public const double StandoffM = 100;
    /// <summary>The bounding radius of a rock relative to its volume-equivalent sphere (belt rocks are stretched up to ~1.6×).</summary>
    public const double BoundFactor = 1.6;
    /// <summary>Rocks are scored by value per kg ÷ (1 + distance / this): nearer rocks win unless a far one is much richer, m.</summary>
    public const double ScoreDistanceM = 10_000;
    /// <summary>Not worth flying to a rock with less left than this, kg.</summary>
    public const double MinRockKg = 5_000;
    /// <summary>A lost ship is replaced at home by the miner's company after this, s.</summary>
    public const double ReplaceS = 7200;
    public const double IdleRetryS = 1800;
    /// <summary>A ship that can't move under its own power (engines out, tank dry) is brought in by a station tug.</summary>
    public const double TowMps = 20, TowAccel = 0.5;
    const double G0 = 9.80665;

    public string Name { get; }
    public string Home { get; }
    public string FieldId { get; }
    public ShipState Ship { get; private set; }
    public CargoHold Hold => Ship.Cargo;
    public Account Account { get; }
    public MinerPhase Phase { get; private set; } = MinerPhase.Docked;
    public AgentLevel Level { get; set; } = AgentLevel.Abstract;
    /// <summary>Where it is: the leg's position for coarse and abstract simulation, the physical ship's while full.</summary>
    public UniversePosition Position { get; private set; }
    public int TargetRock { get; private set; } = -1;
    public double SecondsLeft { get; private set; }
    /// <summary>This trip home will be (was) raided: pirates take the cargo (abstract raids, TD-061).</summary>
    public bool RaidPending { get; private set; }
    public int TimesRaided { get; private set; }
    public int Trips { get; private set; }
    public double MinedKg { get; private set; }
    /// <summary>A tug is bringing it in.</summary>
    public bool Towed { get; private set; }

    // The current leg: from, to, speed along it at the start, and the profile it was planned with.
    public UniversePosition LegFrom { get; private set; }
    public UniversePosition LegTo { get; private set; }
    public double LegV0 { get; private set; }
    public double LegCruise { get; private set; }
    public double LegAccel { get; private set; }
    public double LegElapsed { get; private set; }

    public MinerAgent(string name, string home, string fieldId, ShipState ship, long credits, UniversePosition dock, double dockSeconds)
    {
        Name = name;
        Home = home;
        FieldId = fieldId;
        Ship = ship;
        Account = new Account(credits);
        Position = dock;
        SecondsLeft = dockSeconds;
    }

    public Leg CurrentLeg => new(LegFrom.DistanceTo(LegTo), LegV0, LegCruise, LegAccel);
    public bool Flying => Phase is MinerPhase.Outbound or MinerPhase.Inbound;

    /// <summary>Velocity along the leg right now (zero while mining or docked), m/s, in the belt's frame.</summary>
    public NVector3 Velocity => Flying ? Direction(LegFrom, LegTo) * (float)CurrentLeg.SpeedAt(LegElapsed) : NVector3.Zero;

    /// <summary>Coarse or abstract simulation: advances by <paramref name="dt"/>, from event to event.</summary>
    public void Tick(double dt, IMinerWorld world, IReadOnlyList<MinerAgent> fleet)
    {
        if (!(dt > 0) || !double.IsFinite(dt)) return;
        for (int guard = 0; dt > 1e-9 && guard < 64; guard++) dt -= Step(dt, world, fleet);
    }

    double Step(double dt, IMinerWorld world, IReadOnlyList<MinerAgent> fleet)
    {
        switch (Phase)
        {
            case MinerPhase.Docked:
                if (SecondsLeft > dt) { SecondsLeft -= dt; return dt; }
                double waited = Math.Max(0, SecondsLeft);
                SecondsLeft = 0;
                Depart(world, fleet);
                return waited;
            case MinerPhase.Outbound:
            case MinerPhase.Inbound:
            {
                var leg = CurrentLeg;
                double left = leg.Duration - LegElapsed;
                if (left > dt) { LegElapsed += dt; Position = Along(LegFrom, LegTo, leg.DistanceAt(LegElapsed)); return dt; }
                LegElapsed = leg.Duration;
                Position = LegTo;
                if (Phase == MinerPhase.Outbound) BeginMining(); else Arrive(world);
                return Math.Max(0, left);
            }
            default: // mining
            {
                var field = world.Sectors.Field(FieldId);
                double rate = CutRateKgPerS;
                if (field == null || TargetRock < 0 || TargetRock >= field.Rocks.Count || field.Rocks[TargetRock].Depleted || !(rate > 0))
                {
                    EndMining(world, fleet);
                    return 0;
                }
                var rock = field.Rocks[TargetRock];
                double m3PerKg = rock.Fractions.Sum(f => f.Value * world.Data.Commodity(f.Key).VolumePerTonneM3 / 1000.0);
                double untilFull = m3PerKg > 0 ? Math.Max(0, Hold.FreeM3) / (m3PerKg * rate) : double.PositiveInfinity;
                double step = Math.Min(dt, Math.Min(untilFull, rock.MassKg / rate));
                MinedKg += field.Cut(TargetRock, rate * step, Hold, world.Data.Commodity).Values.Sum();
                if (step < dt || rock.Depleted || Hold.FreeM3 < m3PerKg * rate * 0.5) EndMining(world, fleet); // full: less than half a second's cut left
                return step;
            }
        }
    }

    /// <summary>What the ship's mining lasers free at full Systems power, kg of rock per second (as ShipState computes it in Mining mode).</summary>
    public double CutRateKgPerS => Ship.Destroyed ? 0 : Ship.Components
        .Where(c => !c.Destroyed && c.Definition is MiningLaserDefinition)
        .Sum(c => { var l = (MiningLaserDefinition)c.Definition; return (double)l.PowerDrawW * l.BeamEfficiency * c.Efficiency / l.SpecificEnergyJPerKg; });

    void Depart(IMinerWorld world, IReadOnlyList<MinerAgent> fleet)
    {
        var from = world.DockPoint(Home);
        Position = from;
        SellAll(world); // the station may have room again
        // A hold the station couldn't take stays aboard: wait for room instead of flying out full.
        if (Ship.Destroyed || Hold.FreeM3 < 0.05 * Hold.CapacityM3 || !GoToRock(from, 0, world, fleet)) SecondsLeft = IdleRetryS;
    }

    void SellAll(IMinerWorld world)
    {
        if (world.Market(Home) is not { } market) return;
        foreach (var id in Hold.Goods.ToList())
        {
            double tonnes = Math.Min(Hold.Tonnes(id), market.Trades(id) ? market.Room(id) : 0);
            if (tonnes > 1e-9) Trade.Sell(market, Hold, Account, world.Data.Commodity(id), tonnes);
        }
    }

    /// <summary>At the rock (or the physical ship reports it holds station there).</summary>
    public void BeginMining()
    {
        Phase = MinerPhase.Mining;
        Towed = false;
    }

    /// <summary>The hold is full or the rock gone: the next rock, else home.</summary>
    public void EndMining(IMinerWorld world, IReadOnlyList<MinerAgent> fleet)
    {
        var field = world.Sectors.Field(FieldId);
        bool full = field != null && TargetRock >= 0 && TargetRock < field.Rocks.Count && !field.Rocks[TargetRock].Depleted || Hold.FreeM3 < 0.05 * Hold.CapacityM3;
        if (!full && GoToRock(Position, 0, world, fleet)) return;
        HeadHome(world, 0);
    }

    void HeadHome(IMinerWorld world, double v0)
    {
        TargetRock = -1;
        PlanLeg(Position, world.DockPoint(Home), v0);
        Phase = MinerPhase.Inbound;
        // Where nobody watches, pirates are a roll on the way (TD-061); near the player they are physical.
        RaidPending = Level != AgentLevel.Full && Hold.UsedM3 > 1e-9 && world.Raided(LegFrom, LegTo, Name);
    }

    /// <summary>Docked at home (or the physical ship flew into the hangar): sell, buy service, turn around.</summary>
    public void Arrive(IMinerWorld world)
    {
        Phase = MinerPhase.Docked;
        Position = world.DockPoint(Home);
        Towed = false;
        TargetRock = -1;
        var data = world.Data;
        if (RaidPending)
        {
            foreach (var id in Hold.Goods.ToList())
            {
                world.Stolen(id, Hold.Tonnes(id));
                Hold.Remove(data.Commodity(id), Hold.Tonnes(id));
            }
            RaidPending = false;
            TimesRaided++;
        }
        SellAll(world);
        if (world.Market(Home) is { } market) ShipService.Buy(Ship, market, Account, data); // repair first, then propellant, at the station's prices
        Trips++;
        SecondsLeft = data.DockSeconds;
    }

    /// <summary>The physical ship was destroyed (its wreck keeps the cargo): the company sends a new ship from home later.</summary>
    public void Lost(IMinerWorld world)
    {
        Ship = world.NewShip();
        Phase = MinerPhase.Docked;
        Position = world.DockPoint(Home);
        SecondsLeft = ReplaceS;
        TargetRock = -1;
        RaidPending = false;
        Towed = false;
    }

    /// <summary>Promotion to full: the pose the coarse simulation has now. The physical world decides about pirates from here.</summary>
    public (UniversePosition At, NVector3 Velocity, NVector3 Facing) Promote()
    {
        RaidPending = false;
        Level = AgentLevel.Full;
        var facing = Phase == MinerPhase.Mining && TargetRockPosition is { } rock ? Direction(Position, rock) : Direction(LegFrom, LegTo);
        return (Position, Velocity, facing);
    }

    /// <summary>
    /// Demotion from full (or a save while full): carries on from where the physical ship is. A leg is re-planned from
    /// there with the speed it already has toward the goal; mining goes on from the spot.
    /// </summary>
    public void Demote(UniversePosition at, NVector3 velocity, AgentLevel level)
    {
        Sync(at, velocity);
        Level = level;
    }

    /// <summary>Re-bases the current leg (or the mining spot) on the physical ship's state without changing level.</summary>
    public void Sync(UniversePosition at, NVector3 velocity)
    {
        Position = at;
        if (!Flying) return;
        double v0 = Math.Max(0, NVector3.Dot(velocity, Direction(at, LegTo)));
        PlanLeg(at, LegTo, v0);
    }

    UniversePosition? TargetRockPosition { get; set; }

    /// <summary>Picks the best free rock and plans the leg to stand off it. False if there is none worth the trip.</summary>
    bool GoToRock(UniversePosition from, double v0, IMinerWorld world, IReadOnlyList<MinerAgent> fleet)
    {
        var field = world.Sectors.Field(FieldId);
        var market = world.Market(Home);
        if (field == null || market == null) return false;
        var value = field.Belt.Yields.ToDictionary(y => y.Commodity, y => market.Trades(y.Commodity) ? market.MidPrice(y.Commodity) / 1000.0 : 0);
        var taken = fleet.Where(m => m != this && m.FieldId == FieldId && m.Phase is MinerPhase.Outbound or MinerPhase.Mining).Select(m => m.TargetRock).ToHashSet();
        int best = -1;
        double bestScore = 0;
        foreach (var rock in field.Rocks)
        {
            if (rock.MassKg < MinRockKg || taken.Contains(rock.Index)) continue;
            double perKg = rock.Fractions.Sum(f => f.Value * value.GetValueOrDefault(f.Key));
            double score = perKg / (1 + world.Sectors.RockPosition(FieldId, rock.Index).DistanceTo(from) / ScoreDistanceM);
            if (score > bestScore) (best, bestScore) = (rock.Index, score);
        }
        if (best < 0) return false;
        TargetRock = best;
        var centre = world.Sectors.RockPosition(FieldId, best);
        TargetRockPosition = centre;
        double radius = BoundFactor * Math.Cbrt(3 * field.Rocks[best].InitialMassKg / field.Belt.DensityKgPerM3 / (4 * Math.PI));
        var away = Direction(centre, from);
        if (away == NVector3.Zero) away = NVector3.UnitY;
        PlanLeg(from, centre + away * (float)(radius + StandoffM), v0);
        Phase = MinerPhase.Outbound;
        return true;
    }

    /// <summary>The rock being flown to or cut, if any (its centre).</summary>
    public UniversePosition? RockAt(IMinerWorld world) => TargetRock >= 0 ? world.Sectors.RockPosition(FieldId, TargetRock) : null;

    /// <summary>Plans a leg and pays its propellant up front (accelerating and braking, rocket equation, at the ship's Isp).</summary>
    void PlanLeg(UniversePosition from, UniversePosition to, double v0)
    {
        LegFrom = from; LegTo = to; LegV0 = v0; LegElapsed = 0;
        Position = from;
        var limits = Ship.Limits;
        double mass = Ship.Mass, accel = mass > 0 ? limits.Reverse / mass : 0; // braking without turning is the weakest axis
        double isp = new[] { limits.MainIspS, limits.RcsIspS }.Where(i => i > 0).DefaultIfEmpty(0f).Min();
        double ve = isp * G0, distance = from.DistanceTo(to);
        Towed = !(accel > 0) || !(ve > 0) || Ship.Propellant <= 0;
        if (Towed) { LegCruise = TowMps; LegAccel = TowAccel; LegV0 = Math.Min(v0, TowMps); return; }
        double cruise = CruiseMps;
        double need = mass * (1 - Math.Exp(-new Leg(distance, v0, cruise, accel).DeltaV / ve));
        if (need > Ship.Propellant) // not enough for the full profile: fly slower on what is left
        {
            double dvMax = -ve * Math.Log(Math.Max(1e-9, 1 - Ship.Propellant / mass));
            cruise = Math.Max(1, (dvMax - v0) / 2);
            need = Math.Min(Ship.Propellant, mass * (1 - Math.Exp(-new Leg(distance, v0, cruise, accel).DeltaV / ve)));
        }
        if (Level != AgentLevel.Full) Ship.ConsumePropellant((float)need); // a physical ship burns its own as it flies
        LegCruise = cruise;
        LegAccel = accel;
    }


    static NVector3 Direction(UniversePosition from, UniversePosition to)
    {
        double d = from.DistanceTo(to);
        return d > 1e-9 ? new NVector3((float)((to.X - from.X) / d), (float)((to.Y - from.Y) / d), (float)((to.Z - from.Z) / d)) : NVector3.Zero;
    }

    static UniversePosition Along(UniversePosition from, UniversePosition to, double s)
    {
        double d = from.DistanceTo(to);
        if (d <= 1e-9) return to;
        double f = Math.Clamp(s / d, 0, 1);
        return new UniversePosition(from.X + (to.X - from.X) * f, from.Y + (to.Y - from.Y) * f, from.Z + (to.Z - from.Z) * f);
    }

    public MinerSave Capture() => new()
    {
        Name = Name, Phase = Phase, Position = P(Position), TargetRock = TargetRock, SecondsLeft = SecondsLeft, Credits = Account.Credits,
        Cargo = Hold.Goods.ToDictionary(id => id, Hold.Tonnes), ShipJson = ShipSave.Serialize(Ship), RaidPending = RaidPending,
        TimesRaided = TimesRaided, Trips = Trips, MinedKg = MinedKg, Towed = Towed,
        LegFrom = P(LegFrom), LegTo = P(LegTo), LegV0 = LegV0, LegCruise = LegCruise, LegAccel = LegAccel, LegElapsed = LegElapsed,
        TargetRockPosition = TargetRockPosition is { } r ? P(r) : null,
    };

    /// <summary>Restores a captured miner (validated by <see cref="MinerSave.Valid"/>); the ship state comes from its own save.</summary>
    public void Restore(MinerSave s, ShipState ship, EconomyData data)
    {
        Ship = ship;
        Persistence.WorldSave.Fill(Hold, s.Cargo, data);
        Phase = s.Phase; Position = U(s.Position); TargetRock = s.TargetRock; SecondsLeft = s.SecondsLeft; Account.Credits = s.Credits;
        RaidPending = s.RaidPending; TimesRaided = s.TimesRaided; Trips = s.Trips; MinedKg = s.MinedKg; Towed = s.Towed;
        LegFrom = U(s.LegFrom); LegTo = U(s.LegTo); LegV0 = s.LegV0; LegCruise = s.LegCruise; LegAccel = s.LegAccel; LegElapsed = s.LegElapsed;
        TargetRockPosition = s.TargetRockPosition is { } r ? U(r) : null;
        Level = AgentLevel.Abstract; // the director re-classifies on its next tick
    }

    static double[] P(UniversePosition p) => new[] { p.X, p.Y, p.Z };
    static UniversePosition U(double[] p) => new(p[0], p[1], p[2]);

    /// <summary>
    /// An analytic straight leg ending at rest: from <see cref="V0"/> to the peak speed (at most the cruise) at
    /// <see cref="Accel"/>, cruise, then brake. A start too fast to stop in time brakes harder, evenly.
    /// </summary>
    public readonly record struct Leg(double Distance, double V0, double Cruise, double Accel)
    {
        double Peak => V0 * V0 / (2 * Accel) >= Distance ? V0
            : (Math.Abs(Cruise * Cruise - V0 * V0) + Cruise * Cruise) / (2 * Accel) <= Distance ? Cruise
            : Math.Min(Math.Sqrt(Accel * Distance + V0 * V0 / 2), Math.Max(Cruise, V0));
        bool BrakeOnly => V0 * V0 / (2 * Accel) >= Distance;
        double T1 => BrakeOnly ? 0 : Math.Abs(Peak - V0) / Accel;
        double D1 => BrakeOnly ? 0 : Math.Abs(Peak * Peak - V0 * V0) / (2 * Accel);
        double D3 => BrakeOnly ? Distance : Peak * Peak / (2 * Accel);
        double T3 => BrakeOnly ? (V0 > 0 ? 2 * Distance / V0 : 0) : Peak / Accel;
        double Tc => BrakeOnly || Peak <= 0 ? 0 : Math.Max(0, Distance - D1 - D3) / Peak;

        public double Duration => Distance <= 0 ? 0 : T1 + Tc + T3;
        /// <summary>Speed change the profile needs (what the rocket equation is paid for), m/s.</summary>
        public double DeltaV => Distance <= 0 ? V0 : BrakeOnly ? V0 : Math.Abs(Peak - V0) + Peak;

        public double SpeedAt(double t)
        {
            if (Distance <= 0 || t >= Duration) return 0;
            if (BrakeOnly) return V0 * (1 - t / T3);
            if (t < T1) return V0 + Math.Sign(Peak - V0) * Accel * t;
            if (t < T1 + Tc) return Peak;
            return Math.Max(0, Peak - Accel * (t - T1 - Tc));
        }

        public double DistanceAt(double t)
        {
            if (Distance <= 0) return 0;
            if (t >= Duration) return Distance;
            if (t <= 0) return 0;
            if (BrakeOnly) return V0 * t - V0 / T3 * t * t / 2;
            if (t < T1) return V0 * t + Math.Sign(Peak - V0) * Accel * t * t / 2;
            if (t < T1 + Tc) return D1 + Peak * (t - T1);
            double u = t - T1 - Tc;
            return Math.Min(Distance, D1 + Peak * Tc + Peak * u - Accel * u * u / 2);
        }
    }
}

/// <summary>A miner in the world save (no save version change: an older save has none and the data's miners start fresh).</summary>
public sealed class MinerSave
{
    public string Name { get; set; } = "";
    public MinerAgent.MinerPhase Phase { get; set; }
    public double[] Position { get; set; } = { 0, 0, 0 };
    public int TargetRock { get; set; } = -1;
    public double[]? TargetRockPosition { get; set; }
    public double SecondsLeft { get; set; }
    public long Credits { get; set; }
    public Dictionary<string, double> Cargo { get; set; } = new();
    public string ShipJson { get; set; } = "";
    public bool RaidPending { get; set; }
    public int TimesRaided { get; set; }
    public int Trips { get; set; }
    public double MinedKg { get; set; }
    public bool Towed { get; set; }
    public double[] LegFrom { get; set; } = { 0, 0, 0 };
    public double[] LegTo { get; set; } = { 0, 0, 0 };
    public double LegV0 { get; set; }
    public double LegCruise { get; set; }
    public double LegAccel { get; set; }
    public double LegElapsed { get; set; }

    public bool Valid =>
        !string.IsNullOrEmpty(Name) && Enum.IsDefined(Phase) && Cargo != null && ShipJson != null
        && new[] { Position, LegFrom, LegTo }.All(p => p is { Length: 3 } && p.All(double.IsFinite))
        && (TargetRockPosition == null || TargetRockPosition is { Length: 3 } && TargetRockPosition.All(double.IsFinite))
        && new[] { SecondsLeft, LegV0, LegCruise, LegAccel, LegElapsed, MinedKg }.All(v => double.IsFinite(v) && v >= 0)
        && Cargo.Values.All(v => double.IsFinite(v) && v >= 0);
}
