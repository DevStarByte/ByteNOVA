using System.Collections.Generic;
using System.Linq;
using ByteNOVA.Gameplay.Combat;
using ByteNOVA.Gameplay.Player;
using ByteNOVA.Gameplay.Ships;

namespace ByteNOVA.Presentation.Cockpit;

/// <summary>A caution (amber) or warning (red) line.</summary>
public readonly record struct Caution(string Text, bool Danger);

/// <summary>
/// What is wrong right now (TD-089), worked out once for every surface that shows it: the ship's on the cockpit's warning
/// screen and master caution lamp, the suit's (oxygen, pressure, heat) on the helmet visor.
/// </summary>
public static class Warnings
{
    public static List<Caution> Ship(ShipController ship, CombatWorld? combat)
    {
        var s = ship.State;
        var list = new List<Caution>();
        if (s == null) return list;
        if (s.ShieldCapacity > 0f && s.ShieldCharge <= 0f) list.Add(new("SHIELDS DOWN", true));
        else if (s.ShieldCapacity > 0f && s.ShieldCharge < 0.25f * s.ShieldCapacity) list.Add(new("SHIELDS LOW", false));
        if (s.Brownout) list.Add(new("POWER BROWNOUT", false));
        if (s.Atmosphere is { } air)
        {
            foreach (var zone in air.Zones)
            {
                float kPa = zone.PressurePa / 1000f;
                if (kPa < 90f) list.Add(new($"{zone.Name.ToUpperInvariant()} {kPa:F0} kPa", kPa < 50f));
            }
            if (air.Breaches.Count > 0) list.Add(new($"HULL BREACH x{air.Breaches.Count}", true));
            if (s.Fires is { } fires)
                foreach (var zone in air.Zones)
                    if (fires.In(zone).Count() is > 0 and var n)
                        list.Add(new($"FIRE {zone.Name.ToUpperInvariant()}{(n > 1 ? $" x{n}" : "")}{(zone.Foul ? "  SMOKE" : "")}", true));
        }
        if (combat != null && combat.IncomingMissiles(ship) is (> 0, var nearest)) list.Add(new($"MISSILE {nearest:F0} m", true));
        if (s.HullHealth < 0.5f) list.Add(new("HULL DAMAGE", true));
        if (s.Thermal.Temperature > s.Definition.Hull.MaxTemperatureK * 0.9f) list.Add(new("OVERHEAT", true));
        float prop = s.Propellant / s.Definition.PropellantCapacityKg;
        if (prop < 0.15f) list.Add(new($"PROPELLANT {prop * 100f:F0} %", prop < 0.05f));
        return list;
    }

    /// <summary>The suit's own: oxygen, the pressure and heat around the wearer.</summary>
    public static List<Caution> Suit(PilotSuit suit, PlayerCharacter player)
    {
        var list = new List<Caution>();
        var o2 = suit.Oxygen;
        if (o2.HypoxiaS > 0f) list.Add(new("HYPOXIA", true));
        else if (o2.OnSuitSupply) list.Add(new($"SUIT O2 {(int)o2.RemainingS / 60}:{(int)o2.RemainingS % 60:D2}", o2.RemainingS < 60f));
        if (player.State == PlayerCharacter.Mode.Eva) list.Add(new("VACUUM  SUIT SEALED", false));
        else if (player.Interior?.Ship is { State.Atmosphere: { } air } ship)
        {
            float kPa = air.PressurePa / 1000f;
            if (kPa < 50f) list.Add(new($"AMBIENT {kPa:F0} kPa", kPa < 20f));
            if (ship.State.Thermal.Temperature > ship.State.Definition.Hull.MaxTemperatureK * 0.9f) list.Add(new($"AMBIENT HEAT {ship.State.Thermal.Temperature:F0} K", true));
        }
        return list;
    }
}
