using System;
using System.Collections.Generic;
using System.Linq;
using ByteNOVA.Simulation.Economy;
using ByteNOVA.Simulation.Mining;
using ByteNOVA.Simulation.Ships;
using ByteNOVA.Simulation.Universe;
using NVector3 = System.Numerics.Vector3;

namespace ByteNOVA.Simulation.Agents;

/// <summary>What a fleet ship needs from the world, engine-free (the game's director and the unit tests both provide it).</summary>
public interface IFleetWorld : IMinerWorld
{
    /// <summary>The player's account: a fleet ship's purchases and sales go through it (TD-097).</summary>
    Account PlayerAccount { get; }
    IReadOnlyDictionary<string, Market> Markets { get; }
    UniversePosition PlayerPosition { get; }
    NVector3 PlayerVelocity { get; }
    /// <summary>A report from a fleet ship (arrived, sold, docked, ...) for the comms display.</summary>
    void Report(string ship, string message);
}

/// <summary>
/// A player-owned fleet ship executing one order (TD-097). Coarse and abstract simulation are one deterministic model:
/// legs are analytic (as <see cref="MinerAgent.Leg"/>), mining is linear in time and legs step from event to event.
/// The ship's <see cref="Ship"/> is the same <see cref="ShipState"/> the physical ship flies with (promotion/demotion),
/// and its hold is <see cref="Ship"/>.Cargo; all money goes to/from the player's <see cref="Account"/>.
/// </summary>
public sealed class FleetAgent
{
    public enum FleetStage
    {
        Idle, AtOrigin, ToOrigin, ToDest, AtDest, ToField, Mining, ToSell, Selling,
        ToPoint, Holding, ToDock, Docked,
    }

    public const double CruiseMps = 150;
    public const double EscortHoldM = 150;
    public const double EscortMaxMps = 300;
    const double G0 = 9.80665;

    public string Name { get; }
    public ShipState Ship { get; private set; }
    public CargoHold Hold => Ship.Cargo;
    public Account Account { get; }
    public FleetOrder Order { get; private set; } = new(FleetOrderKind.None);
    public FleetStage Stage { get; private set; } = FleetStage.Idle;
    public AgentLevel Level { get; set; } = AgentLevel.Abstract;
    public UniversePosition Position { get; private set; }
    public string? DockedMarket { get; private set; }
    public int TargetRock { get; private set; } = -1;
    public UniversePosition? TargetRockPosition { get; private set; }
    public long TotalProfit { get; private set; }
    public int Trips { get; private set; }
    public double MinedKg { get; private set; }

    // Current leg (same profile as MinerAgent).
    public UniversePosition LegFrom { get; private set; }
    public UniversePosition LegTo { get; private set; }
    public double LegV0 { get; private set; }
    public double LegCruise { get; private set; }
    public double LegAccel { get; private set; }
    public double LegElapsed { get; private set; }
    NVector3 _pursuitVelocity;
    long _tripCost;

    public FleetAgent(string name, ShipState ship, Account account, UniversePosition at, string? dockedMarket = null)
    {
        Name = name; Ship = ship; Account = account; Position = at; DockedMarket = dockedMarket;
        LegFrom = at; LegTo = at;
    }

    public MinerAgent.Leg CurrentLeg => new(LegFrom.DistanceTo(LegTo), LegV0, LegCruise, LegAccel);
    public bool Flying => Stage is FleetStage.ToOrigin or FleetStage.ToDest or FleetStage.ToField or FleetStage.ToSell or FleetStage.ToPoint or FleetStage.ToDock;
    public NVector3 Velocity => Flying ? Direction(LegFrom, LegTo) * (float)CurrentLeg.SpeedAt(LegElapsed) : _pursuitVelocity;

    /// <summary>Gives this ship a new order; it starts from where it is now (and whether it is docked).</summary>
    public void Issue(FleetOrder order, IFleetWorld world)
    {
        Order = order;
        TotalProfit = 0;
        TargetRock = -1;
        TargetRockPosition = null;
        _pursuitVelocity = NVector3.Zero;
        switch (order.Kind)
        {
            case FleetOrderKind.TradeRoute:
                if (DockedMarket == order.A) { Stage = FleetStage.AtOrigin; Settle(world); }
                else { Stage = FleetStage.ToOrigin; PlanLeg(Position, world.DockPoint(order.A), 0); }
                break;
            case FleetOrderKind.MineAndSell:
                Stage = FleetStage.ToField;
                if (!GoToRock(world, 0)) { Stage = FleetStage.Idle; }
                break;
            case FleetOrderKind.Escort:
                Stage = FleetStage.Holding;
                break;
            case FleetOrderKind.ComeTo:
                Stage = FleetStage.ToPoint;
                PlanLeg(Position, order.Point ?? world.PlayerPosition, 0);
                break;
            case FleetOrderKind.DockWait:
                string market = order.A;
                if (market == "" || world.Market(market) == null)
                    market = NearestMarket(world, Position);
                if (market != "") { DockWaitMarket = market; Stage = FleetStage.ToDock; PlanLeg(Position, world.DockPoint(market), 0); }
                else Stage = FleetStage.Idle;
                break;
            default:
                Stage = FleetStage.Idle;
                break;
        }
        world.Report(Name, $"Order received: {order.Describe()}.");
    }

    string DockWaitMarket = "";

    static string NearestMarket(IFleetWorld world, UniversePosition at)
    {
        string best = ""; double bestD = double.PositiveInfinity;
        foreach (var id in world.Markets.Keys.OrderBy(k => k, StringComparer.Ordinal))
        {
            double d = at.DistanceTo(world.DockPoint(id));
            if (d < bestD) (best, bestD) = (id, d);
        }
        return best;
    }

    /// <summary>Coarse or abstract simulation: advances by <paramref name="dt"/>, from event to event.</summary>
    public void Tick(double dt, IFleetWorld world)
    {
        if (!(dt > 0) || !double.IsFinite(dt)) return;
        for (int guard = 0; dt > 1e-9 && guard < 64; guard++) dt -= Step(dt, world);
    }

    double Step(double dt, IFleetWorld world)
    {
        switch (Stage)
        {
            case FleetStage.Idle:
            case FleetStage.Docked:
                _pursuitVelocity = NVector3.Zero;
                return dt;
            case FleetStage.Holding:
                if (Order.Kind == FleetOrderKind.Escort) { Pursue(dt, world); return dt; }
                _pursuitVelocity = NVector3.Zero;
                return dt;
            case FleetStage.AtOrigin:
            case FleetStage.AtDest:
            case FleetStage.Selling:
                Settle(world);
                return 0;
            case FleetStage.Mining:
                return Mine(dt, world);
            default:
            {
                var leg = CurrentLeg;
                double left = leg.Duration - LegElapsed;
                if (left > dt) { LegElapsed += dt; Position = Along(LegFrom, LegTo, leg.DistanceAt(LegElapsed)); return dt; }
                LegElapsed = leg.Duration;
                Position = LegTo;
                Arrive(world);
                return Math.Max(0, left);
            }
        }
    }

    void Pursue(double dt, IFleetWorld world)
    {
        var target = world.PlayerPosition;
        var to = target - Position;
        double d = to.Length();
        if (d <= EscortHoldM) { _pursuitVelocity = world.PlayerVelocity * 0f; return; }
        var dir = Direction(Position, target);
        double speed = Math.Min(EscortMaxMps, Math.Max(1, (d - EscortHoldM) * 0.25));
        _pursuitVelocity = dir * (float)speed;
        Position = Along(Position, target, speed * dt);
    }

    /// <summary>Handles arrival at the end of the current leg (also called by the physical pilot).</summary>
    public void Arrive(IFleetWorld world)
    {
        switch (Stage)
        {
            case FleetStage.ToOrigin:
                DockedMarket = Order.A;
                Position = world.DockPoint(Order.A);
                Stage = FleetStage.AtOrigin;
                break;
            case FleetStage.ToDest:
                DockedMarket = Order.B;
                Position = world.DockPoint(Order.B);
                Stage = FleetStage.AtDest;
                break;
            case FleetStage.ToSell:
                DockedMarket = Order.B;
                Position = world.DockPoint(Order.B);
                Stage = FleetStage.Selling;
                break;
            case FleetStage.ToField:
                Stage = FleetStage.Mining;
                break;
            case FleetStage.ToPoint:
                Position = LegTo;
                Stage = FleetStage.Holding;
                _pursuitVelocity = NVector3.Zero;
                world.Report(Name, "Arrived at your position.");
                break;
            case FleetStage.ToDock:
                DockedMarket = DockWaitMarket;
                Position = world.DockPoint(DockWaitMarket);
                Stage = FleetStage.Docked;
                _pursuitVelocity = NVector3.Zero;
                world.Report(Name, $"Docked at {DockWaitMarket}. Waiting for orders.");
                break;
        }
    }

    /// <summary>Called when the physical ship reaches its leg (or on a zero-time stage): advances until it is flying or holding.</summary>
    public void ArriveFromPilot(IFleetWorld world)
    {
        if (Flying) Arrive(world);
        Settle(world);
    }

    /// <summary>Runs the zero-time stages (buy/sell at a market) until the ship has a leg to fly or is holding/docked.</summary>
    public void Settle(IFleetWorld world)
    {
        for (int guard = 0; guard < 8; guard++)
        {
            if (Stage == FleetStage.AtOrigin) ExecuteBuy(world);
            else if (Stage == FleetStage.AtDest) ExecuteSell(world, backToOrigin: true);
            else if (Stage == FleetStage.Selling) ExecuteSell(world, backToOrigin: false);
            else return;
        }
    }

    void ExecuteBuy(IFleetWorld world)
    {
        var from = world.Market(Order.A);
        var to = world.Market(Order.B);
        if (from == null || to == null) { Stage = FleetStage.Idle; world.Report(Name, "No market at the route's end."); return; }
        if (Hold.Goods.Any()) // sell leftovers first
            SellAll(from, world.Data);
        (CommodityDefinition Good, double Tonnes, long Cost)? best = null;
        double bestProfit = 0;
        foreach (var g in from.Goods)
        {
            var good = world.Data.Commodity(g.Commodity);
            if (!to.Trades(good.Id)) continue;
            long ask = from.AskPrice(good.Id), bid = to.BidPrice(good.Id);
            if (bid < ask * 1.05) continue;
            double roomAt = Math.Max(0, to.Goods.First(x => x.Commodity == good.Id).Capacity - to.Stock(good.Id));
            double tonnes = Math.Floor(Math.Min(Math.Min(from.Stock(good.Id), Hold.FreeM3 / good.VolumePerTonneM3), Math.Min(roomAt, Account.Credits / (double)Math.Max(1, ask))));
            while (tonnes >= 1 && from.BuyCost(good.Id, tonnes) > Account.Credits) tonnes--;
            if (tonnes < 1) continue;
            long cost = from.BuyCost(good.Id, tonnes);
            double profit = to.SellRevenue(good.Id, tonnes) - cost;
            if (profit > bestProfit) { best = (good, tonnes, cost); bestProfit = profit; }
        }
        if (best is { } pick && Trade.Buy(from, Hold, Account, pick.Good, pick.Tonnes) == TradeResult.Ok)
        {
            _tripCost = pick.Cost;
            Stage = FleetStage.ToDest;
            PlanLeg(Position, world.DockPoint(Order.B), 0);
            world.Report(Name, $"Loaded {pick.Tonnes:0} t of {pick.Good.Name.ToLowerInvariant()} at {Order.A} for {pick.Cost:N0} cr; bound for {Order.B}.");
            return;
        }
        Stage = FleetStage.Idle;
        world.Report(Name, $"Nothing pays on {Order.A} -> {Order.B} right now. Waiting for orders.");
    }

    void ExecuteSell(IFleetWorld world, bool backToOrigin)
    {
        var market = world.Market(Order.B);
        if (market != null)
        {
            long revenue = SellAll(market, world.Data);
            long profit = revenue - (backToOrigin ? _tripCost : 0);
            TotalProfit += profit;
            Trips++;
            world.Report(Name, $"Sold at {Order.B} for {revenue:N0} cr (trip profit {profit:+,0;-0} cr, account {Account.Credits:N0} cr).");
        }
        if (backToOrigin)
        {
            Stage = FleetStage.ToOrigin;
            PlanLeg(Position, world.DockPoint(Order.A), 0);
        }
        else
        {
            Stage = FleetStage.ToField;
            if (!GoToRock(world, 0))
            {
                Stage = FleetStage.Idle;
                world.Report(Name, $"No workable rock left in {Order.A}.");
            }
        }
    }

    long SellAll(Market market, EconomyData data)
    {
        long revenue = 0;
        foreach (var id in Hold.Goods.ToList())
        {
            if (!market.Trades(id)) continue;
            double room = Math.Max(0, market.Goods.First(g => g.Commodity == id).Capacity - market.Stock(id));
            double tonnes = Math.Min(Hold.Tonnes(id), room);
            if (tonnes > 1e-9)
            {
                long before = Account.Credits;
                if (Trade.Sell(market, Hold, Account, data.Commodity(id), tonnes) == TradeResult.Ok) revenue += Account.Credits - before;
            }
        }
        return revenue;
    }

    bool GoToRock(IFleetWorld world, double v0)
    {
        var field = world.Sectors.Field(Order.A);
        var market = world.Market(Order.B);
        if (field == null || market == null) return false;
        var value = field.Belt.Yields.ToDictionary(y => y.Commodity, y => market.Trades(y.Commodity) ? market.MidPrice(y.Commodity) / 1000.0 : 0);
        int best = -1; double bestScore = 0;
        foreach (var rock in field.Rocks)
        {
            if (rock.MassKg < MinerAgent.MinRockKg) continue;
            double perKg = rock.Fractions.Sum(f => f.Value * value.GetValueOrDefault(f.Key));
            double score = perKg / (1 + world.Sectors.RockPosition(Order.A, rock.Index).DistanceTo(Position) / MinerAgent.ScoreDistanceM);
            if (score > bestScore) (best, bestScore) = (rock.Index, score);
        }
        if (best < 0) return false;
        TargetRock = best;
        var centre = world.Sectors.RockPosition(Order.A, best);
        TargetRockPosition = centre;
        double radius = MinerAgent.BoundFactor * Math.Cbrt(3 * field.Rocks[best].InitialMassKg / field.Belt.DensityKgPerM3 / (4 * Math.PI));
        var away = Direction(centre, Position);
        if (away == NVector3.Zero) away = NVector3.UnitY;
        Stage = FleetStage.ToField;
        PlanLeg(Position, centre + away * (float)(radius + MinerAgent.StandoffM), v0);
        return true;
    }

    public double CutRateKgPerS => Ship.Destroyed ? 0 : Ship.Components
        .Where(c => !c.Destroyed && c.Definition is MiningLaserDefinition)
        .Sum(c => { var l = (MiningLaserDefinition)c.Definition; return (double)l.PowerDrawW * l.BeamEfficiency * c.Efficiency / l.SpecificEnergyJPerKg; });

    double Mine(double dt, IFleetWorld world)
    {
        var field = world.Sectors.Field(Order.A);
        double rate = CutRateKgPerS;
        var rock = field != null && TargetRock >= 0 && TargetRock < field.Rocks.Count ? field.Rocks[TargetRock] : null;
        if (field == null || rock == null || rock.Depleted || !(rate > 0))
        {
            EndMining(world);
            return 0;
        }
        double m3PerKg = rock.Fractions.Sum(f => f.Value * world.Data.Commodity(f.Key).VolumePerTonneM3 / 1000.0);
        double untilFull = m3PerKg > 0 ? Math.Max(0, Hold.FreeM3) / (m3PerKg * rate) : double.PositiveInfinity;
        double step = Math.Min(dt, Math.Min(untilFull, rock.MassKg / rate));
        MinedKg += field.Cut(TargetRock, rate * step, Hold, world.Data.Commodity).Values.Sum();
        if (step < dt || rock.Depleted || Hold.FreeM3 < m3PerKg * rate * 0.5) EndMining(world);
        return step;
    }

    /// <summary>The hold is full or the rock is gone: head to the selling market.</summary>
    public void EndMining(IFleetWorld world)
    {
        TargetRock = -1;
        TargetRockPosition = null;
        Stage = FleetStage.ToSell;
        PlanLeg(Position, world.DockPoint(Order.B), 0);
        world.Report(Name, $"Hold full; carrying the load to {Order.B}.");
    }

    /// <summary>Physical ship reports it docked (DockWait): stays docked until a new order.</summary>
    public void DockAt(string market) => DockedMarket = market;

    /// <summary>The physical ship was destroyed: the captain is lost, the fleet ship waits for a replacement.</summary>
    public void Lost(IFleetWorld world)
    {
        Stage = FleetStage.Idle;
        _pursuitVelocity = NVector3.Zero;
        world.Report(Name, "Ship destroyed. Captain lost.");
    }

    /// <summary>Promotion to full: the pose and state the coarse model has now.</summary>
    public (UniversePosition At, NVector3 Velocity, NVector3 Facing) Promote()
    {
        Level = AgentLevel.Full;
        var facing = Stage == FleetStage.Mining && TargetRockPosition is { } rock ? Direction(Position, rock)
            : Flying ? Direction(LegFrom, LegTo)
            : _pursuitVelocity != NVector3.Zero ? _pursuitVelocity : Direction(LegFrom, LegTo);
        return (Position, Velocity, facing);
    }

    public void Demote(UniversePosition at, NVector3 velocity, AgentLevel level)
    {
        Sync(at, velocity);
        Level = level;
    }

    /// <summary>Re-bases the current leg (or pursuit) on the physical ship's state.</summary>
    public void Sync(UniversePosition at, NVector3 velocity)
    {
        Position = at;
        if (Flying && Stage != FleetStage.ToPoint)
        {
            double v0 = Math.Max(0, NVector3.Dot(velocity, Direction(at, LegTo)));
            PlanLeg(at, LegTo, v0);
        }
        else _pursuitVelocity = velocity;
    }

    void PlanLeg(UniversePosition from, UniversePosition to, double v0)
    {
        LegFrom = from; LegTo = to; LegV0 = v0; LegElapsed = 0;
        Position = from;
        var limits = Ship.Limits;
        double mass = Ship.Mass, accel = mass > 0 ? limits.Reverse / mass : 0;
        double isp = new[] { limits.MainIspS, limits.RcsIspS }.Where(i => i > 0).DefaultIfEmpty(0f).Min();
        double ve = isp * G0, distance = from.DistanceTo(to);
        if (!(accel > 0) || !(ve > 0) || Ship.Propellant <= 0) { LegCruise = MinerAgent.TowMps; LegAccel = MinerAgent.TowAccel; LegV0 = Math.Min(v0, MinerAgent.TowMps); return; }
        double cruise = CruiseMps;
        double need = mass * (1 - Math.Exp(-new MinerAgent.Leg(distance, v0, cruise, accel).DeltaV / ve));
        if (need > Ship.Propellant)
        {
            double dvMax = -ve * Math.Log(Math.Max(1e-9, 1 - Ship.Propellant / mass));
            cruise = Math.Max(1, (dvMax - v0) / 2);
            need = Math.Min(Ship.Propellant, mass * (1 - Math.Exp(-new MinerAgent.Leg(distance, v0, cruise, accel).DeltaV / ve)));
        }
        if (Level != AgentLevel.Full) Ship.ConsumePropellant((float)need);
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

    public FleetAgentSave Capture() => new()
    {
        Name = Name, OrderKind = Order.Kind, OrderA = Order.A, OrderB = Order.B,
        TargetPoint = Order.Point is { } p ? new[] { p.X, p.Y, p.Z } : null,
        Stage = Stage, Position = P(Position), DockedMarket = DockedMarket, DockWaitMarket = DockWaitMarket,
        TargetRock = TargetRock, TargetRockPosition = TargetRockPosition is { } r ? P(r) : null,
        LegFrom = P(LegFrom), LegTo = P(LegTo), LegV0 = LegV0, LegCruise = LegCruise, LegAccel = LegAccel, LegElapsed = LegElapsed,
        TotalProfit = TotalProfit, Trips = Trips, MinedKg = MinedKg, TripCost = _tripCost,
        ShipJson = ShipSave.Serialize(Ship),
    };

    public void Restore(FleetAgentSave s, ShipState ship, EconomyData data)
    {
        Ship = ship;
        Order = new FleetOrder(s.OrderKind, s.OrderA, s.OrderB, s.TargetPoint is { Length: 3 } p ? new UniversePosition(p[0], p[1], p[2]) : null);
        Stage = s.Stage; Position = U(s.Position); DockedMarket = s.DockedMarket; DockWaitMarket = s.DockWaitMarket ?? "";
        TargetRock = s.TargetRock; TargetRockPosition = s.TargetRockPosition is { Length: 3 } r ? new UniversePosition(r[0], r[1], r[2]) : null;
        LegFrom = U(s.LegFrom); LegTo = U(s.LegTo); LegV0 = s.LegV0; LegCruise = s.LegCruise; LegAccel = s.LegAccel; LegElapsed = s.LegElapsed;
        TotalProfit = s.TotalProfit; Trips = s.Trips; MinedKg = s.MinedKg; _tripCost = s.TripCost;
        _pursuitVelocity = NVector3.Zero;
        Level = AgentLevel.Abstract;
    }

    static double[] P(UniversePosition p) => new[] { p.X, p.Y, p.Z };
    static UniversePosition U(double[] p) => new(p[0], p[1], p[2]);
}

/// <summary>A fleet ship and its order in the world save (optional; no version bump).</summary>
public sealed class FleetAgentSave
{
    public string Name { get; set; } = "";
    public FleetOrderKind OrderKind { get; set; }
    public string OrderA { get; set; } = "";
    public string OrderB { get; set; } = "";
    public double[]? TargetPoint { get; set; }
    public FleetAgent.FleetStage Stage { get; set; }
    public double[] Position { get; set; } = { 0, 0, 0 };
    public string? DockedMarket { get; set; }
    public string? DockWaitMarket { get; set; }
    public int TargetRock { get; set; } = -1;
    public double[]? TargetRockPosition { get; set; }
    public double[] LegFrom { get; set; } = { 0, 0, 0 };
    public double[] LegTo { get; set; } = { 0, 0, 0 };
    public double LegV0 { get; set; }
    public double LegCruise { get; set; }
    public double LegAccel { get; set; }
    public double LegElapsed { get; set; }
    public long TotalProfit { get; set; }
    public int Trips { get; set; }
    public double MinedKg { get; set; }
    public long TripCost { get; set; }
    public string ShipJson { get; set; } = "";

    public bool Valid =>
        !string.IsNullOrEmpty(Name) && Enum.IsDefined(OrderKind) && Enum.IsDefined(Stage)
        && new[] { Position, LegFrom, LegTo }.All(p => p is { Length: 3 } && p.All(double.IsFinite))
        && (TargetPoint == null || TargetPoint is { Length: 3 } && TargetPoint.All(double.IsFinite))
        && (TargetRockPosition == null || TargetRockPosition is { Length: 3 } && TargetRockPosition.All(double.IsFinite))
        && new[] { LegV0, LegCruise, LegAccel, LegElapsed, MinedKg }.All(v => double.IsFinite(v) && v >= 0)
        && ShipJson != null && TripCost >= 0;
}
