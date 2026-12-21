using System.Linq;
using ByteNOVA.Simulation.Ships;

namespace ByteNOVA.Simulation.Economy;

/// <summary>A crate carried by hand: one commodity, at most <see cref="Salvage.CrateTonnes"/>.</summary>
public readonly record struct Crate(string Good, double Tonnes);

/// <summary>
/// Salvage and boarding (TD-075): cargo is taken from a wreck or an adrift ship one crate at a time, by a suited person
/// at its hatch, and stowed at the hatch of their own ship.
/// </summary>
public static class Salvage
{
    /// <summary>A crate a suited person can handle in zero g, t: its weight is gone, its 500 kg of inertia isn't.</summary>
    public const double CrateTonnes = 0.5;

    /// <summary>Can be boarded: wrecked, or still whole but adrift (no working engine, or no working reactor).</summary>
    public static bool Adrift(ShipState s) =>
        s.Destroyed || !s.Components.Any(c => c.Definition is EngineDefinition && !c.Destroyed)
                    || !s.Components.Any(c => c.Definition is ReactorDefinition && !c.Destroyed);

    /// <summary>Takes one crate of the most plentiful good; null if the hold is empty.</summary>
    public static Crate? TakeCrate(CargoHold from, EconomyData data)
    {
        var good = from.Goods.OrderByDescending(from.Tonnes).ThenBy(g => g).FirstOrDefault();
        if (good == null) return null;
        double tonnes = System.Math.Min(CrateTonnes, from.Tonnes(good));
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
