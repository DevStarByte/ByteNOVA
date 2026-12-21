using System.Collections.Generic;
using System.Linq;
using ByteNOVA.Simulation.Economy;

namespace ByteNOVA.Simulation.Crew;

/// <summary>
/// Where and how the player wakes after dying (TD-066): in the infirmary of the station they last docked at, or the home
/// station if that one is unknown. The wreck and its cargo stay where the ship died. The infirmary bills its treatment;
/// a fleet ship docked at that station becomes the player's ship, otherwise the hull insurer puts a replacement on the
/// pad and keeps its deductible.
/// </summary>
public static class Revival
{
    public const string HomeStation = "veyra_highport";

    /// <param name="FleetShip">The player's own ship docked at the station, taken over; null = insured replacement.</param>
    public sealed record Plan(string Station, Trader? FleetShip, long Fee);

    public static Plan Decide(string? lastDocked, IReadOnlyDictionary<string, Market> markets, IEnumerable<Trader> fleet, EconomyData data)
    {
        string station = lastDocked != null && markets.ContainsKey(lastDocked) ? lastDocked : HomeStation;
        var ship = fleet.FirstOrDefault(t => t.PlayerOwned && t.State == Trader.TraderState.Docked && t.Location == station);
        return new Plan(station, ship, data.MedicalFee + (ship == null ? data.InsuranceDeductible : 0));
    }
}
