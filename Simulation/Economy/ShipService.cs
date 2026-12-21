using System;
using System.Collections.Generic;
using ByteNOVA.Simulation.Ships;

namespace ByteNOVA.Simulation.Economy;

/// <summary>What a station charges for what isn't a traded good (economy data, <c>services</c>), cr.</summary>
public sealed class ServicePrices
{
    public double RepairPerHp { get; set; } = 6;
    public double AmmoPerRound { get; set; } = 2;
    public double Missile { get; set; } = 1800;
    public double Decoy { get; set; } = 120;
    public double ExtinguisherPerKg { get; set; } = 40;

    public bool Valid => RepairPerHp >= 0 && AmmoPerRound >= 0 && Missile >= 0 && Decoy >= 0 && ExtinguisherPerKg >= 0;
}

/// <summary>One line of a docked ship's service: how much it needs (or got) and what that costs.</summary>
public readonly record struct ServiceLine(string Item, double Amount, string Unit, long Cost);

/// <summary>
/// Docked services (TD-078): dock repair (to factory condition, past field repair's limit), propellant at the station
/// market's price (a traded good, taken from its stock), ammunition, missiles, decoys and extinguisher agent at the
/// station's service prices. Bought in that order, as far as the credits go.
/// </summary>
public static class ShipService
{
    public const string Propellant = "propellant";

    /// <summary>What a full service would cost here (propellant only as far as the station has it).</summary>
    public static List<ServiceLine> Quote(ShipState ship, Market market, EconomyData data) => Run(ship, market, data, null);

    /// <summary>Buys the full service, line by line, as far as the account allows. Returns what was done and paid.</summary>
    public static List<ServiceLine> Buy(ShipState ship, Market market, Account account, EconomyData data) => Run(ship, market, data, account);

    /// <summary>A faction's own logistics refit a ship at its base (no market, no money): everything back to full.</summary>
    public static void Refit(ShipState ship)
    {
        ship.DockRepair(float.MaxValue);
        ship.Refuel(float.MaxValue);
        ship.Rearm(int.MaxValue);
        ship.ReloadMissiles(int.MaxValue);
        ship.ReloadDecoys(int.MaxValue);
        ship.RefillExtinguisher(float.MaxValue);
    }

    static List<ServiceLine> Run(ShipState ship, Market market, EconomyData data, Account? account)
    {
        var lines = new List<ServiceLine>();
        var p = data.Services;
        // Each line: how much is needed, the unit price, whole units or not, and how to apply it.
        void Line(string item, string unit, double needed, double unitPrice, bool whole, Func<double, double> apply)
        {
            if (!(needed > 1e-6)) return;
            double amount = needed;
            if (account != null && unitPrice > 0)
            {
                double affordable = account.Credits / unitPrice;
                amount = Math.Min(amount, whole ? Math.Floor(affordable) : affordable);
            }
            if (whole) amount = Math.Floor(amount);
            if (!(amount > 1e-6)) { lines.Add(new ServiceLine(item, 0, unit, 0)); return; }
            long cost = (long)Math.Ceiling(amount * unitPrice);
            if (account != null)
            {
                if (cost > account.Credits) cost = account.Credits; // rounding: never more than is there
                amount = apply(amount);
                account.Credits -= cost;
            }
            lines.Add(new ServiceLine(item, amount, unit, cost));
        }

        Line("Hull and component repair", "hp", ship.Destroyed ? 0 : ship.RepairNeededHp, p.RepairPerHp, false, a => ship.DockRepair((float)a));
        if (market.Trades(Propellant))
        {
            double tonnes = Math.Min(ship.PropellantNeededKg / 1000.0, market.Stock(Propellant));
            Line("Propellant", "t", tonnes, market.AskPrice(Propellant), false, t =>
            {
                market.Change(Propellant, -t);
                return ship.Refuel((float)(t * 1000)) / 1000.0;
            });
        }
        Line("Ammunition", "rounds", ship.RoundsNeeded, p.AmmoPerRound, true, n => ship.Rearm((int)n));
        Line("Missiles", "", ship.MissilesNeeded, p.Missile, true, n => ship.ReloadMissiles((int)n));
        Line("Decoys", "", ship.DecoysNeeded, p.Decoy, true, n => ship.ReloadDecoys((int)n));
        Line("Extinguisher agent", "kg", ship.ExtinguisherNeededKg, p.ExtinguisherPerKg, false, kg => ship.RefillExtinguisher((float)kg));
        return lines;
    }
}
