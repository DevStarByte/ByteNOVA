using System.Linq;
using ByteNOVA.Simulation.Ships;

namespace ByteNOVA.Simulation.Economy;

/// <summary>A crate carried by hand: one commodity, at most <see cref="Salvage.CrateTonnes"/>.</summary>
public readonly record struct Crate(string Good, double Tonnes);

/// <summary>
/// Salvage and boarding (TD-075, TD-083): cargo is taken from a wreck's or an adrift ship's hold one crate at a time, by a
/// person who went in through its hatch, and stowed at the hatch (or the hold) of their own ship.
/// </summary>
public static class Salvage
{
    /// <summary>A crate a suited person can handle in zero g, t: its weight is gone, its 500 kg of inertia isn't.</summary>
    public const double CrateTonnes = 0.5;

    /// <summary>Can be boarded: wrecked, or still whole but adrift (no working engine, or no working reactor).</summary>
    public static bool Adrift(ShipState s) =>
        s.Destroyed || !s.Components.Any(c => c.Definition is EngineDefinition && !c.Destroyed)
                    || !s.Components.Any(c => c.Definition is ReactorDefinition && !c.Destroyed);

    /// <summary>What one person lifts and carries under weight, N (about 25 kg at 1 g).</summary>
    public const double LiftLimitN = 250;

    /// <summary>
    /// The most one person carries by hand at deck gravity <paramref name="gravity"/> (m/s², TD-083): a 0.5 t crate weightless,
    /// only what they can lift under weight.
    /// </summary>
    public static double CrateTonnesAt(double gravity) =>
        !(gravity > 0) ? CrateTonnes : System.Math.Min(CrateTonnes, LiftLimitN / gravity / 1000);

    /// <summary>Takes one crate (at most <paramref name="maxTonnes"/>) of the most plentiful good; null if the hold is empty.</summary>
    public static Crate? TakeCrate(CargoHold from, EconomyData data, double maxTonnes = CrateTonnes)
    {
        var good = from.Goods.OrderByDescending(from.Tonnes).ThenBy(g => g).FirstOrDefault();
        if (good == null) return null;
        double tonnes = System.Math.Min(maxTonnes, from.Tonnes(good));
        from.Remove(data.Commodity(good), tonnes);
        return new Crate(good, tonnes);
    }

    /// <summary>Stows a crate in a hold. False (and nothing changes) if it doesn't fit.</summary>
    public static bool Stow(CargoHold into, Crate crate, EconomyData data)
    {
        var good = data.Commodity(crate.Good);
        if (crate.Tonnes * good.VolumePerTonneM3 > into.FreeM3 + 1e-9) return false;
        into.Add(good, crate.Tonnes);
        return true;
    }

    /// <summary>
    /// Loads a pirate ship setting out (TD-081): first what the den has stolen (as much as fits), then a little of its own
    /// trade from <see cref="EconomyData.PirateLoot"/>.
    /// </summary>
    public static void StockPirate(CargoHold hold, CargoHold denStash, EconomyData data, System.Random rng)
    {
        foreach (var id in denStash.Goods.ToList())
        {
            var good = data.Commodity(id);
            double tonnes = System.Math.Min(denStash.Tonnes(id), hold.FreeM3 / good.VolumePerTonneM3);
            if (tonnes <= 0) continue;
            denStash.Remove(good, tonnes);
            hold.Add(good, tonnes);
        }
        var loot = data.PirateLoot;
        if (loot.Goods.Count == 0) return;
        var own = data.Commodity(loot.Goods[rng.Next(loot.Goods.Count)]);
        double take = System.Math.Min(loot.MinTonnes + rng.NextDouble() * (loot.MaxTonnes - loot.MinTonnes), hold.FreeM3 / own.VolumePerTonneM3);
        if (take > 0) hold.Add(own, take);
    }

    /// <summary>Moves a whole hold's contents into another (a dying ship's cargo stays in its wreck).</summary>
    public static void MoveAll(CargoHold from, CargoHold into, EconomyData data)
    {
        foreach (var id in from.Goods.ToList())
        {
            var good = data.Commodity(id);
            double tonnes = from.Tonnes(id);
            into.Add(good, tonnes);
            from.Remove(good, tonnes);
        }
    }
}
