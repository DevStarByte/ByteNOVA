using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using ByteNOVA.Simulation.Ships;

namespace ByteNOVA.Simulation.Crew;

/// <summary>
/// A spacesuit as data (Data/Suits/*.json, TD-088): what it weighs, how long its oxygen lasts, what its thruster pack can do,
/// how much it stops, which helmet systems it carries, and how it looks. The numbers drive <see cref="SuitOxygen"/>,
/// <see cref="ManeuveringPack"/> and walking speed; the look drives the suit layer over the body.
/// </summary>
public sealed class SuitDefinition
{
    /// <summary>The wearer the oxygen and pack figures are quoted for, kg (a 1.78 m adult of average build).</summary>
    public const float ReferenceWearerKg = 75f;

    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    /// <summary>Suit, helmet and pack, kg. Carried on foot (slower walking) and pushed by the pack on EVA.</summary>
    public float MassKg { get; set; }
    /// <summary>Oxygen for the reference wearer at rest, s. Bigger people breathe more.</summary>
    public float OxygenS { get; set; }
    /// <summary>Thruster pack force, N (0: no pack).</summary>
    public float PackThrustN { get; set; }
    /// <summary>Pack Δv with the reference wearer, m/s: the gas carried, as an impulse for that mass.</summary>
    public float PackDeltaVMps { get; set; }
    /// <summary>
    /// Fraction of an impact's energy the suit's plates and layers stop (0 soft fabric … 0.6 hard armour).
    /// shortcut: nothing hurts the body directly yet (only hypoxia), so this is read by no damage model; wire it when one lands.
    /// </summary>
    public float Armor { get; set; }
    /// <summary>A sealed helmet: needed for vacuum (EVA) and to breathe from the suit's own supply.</summary>
    public bool Helmet { get; set; } = true;
    /// <summary>The helmet projects onto the visor (TD-089 shows its readouts only with this).</summary>
    public bool VisorDisplay { get; set; } = true;
    /// <summary>A wrist device on the left forearm (TD-089's contracts/cargo screen).</summary>
    public bool WristDevice { get; set; } = true;
    /// <summary>Look: "light", "heavy" or "armored" pack and plating; "none" for clothing without a pack.</summary>
    public string Build { get; set; } = "light";
    public float[] SuitColor { get; set; } = { 0.8f, 0.8f, 0.8f };
    public float[] TrimColor { get; set; } = { 0.2f, 0.2f, 0.25f };
    public float[] AccentColor { get; set; } = { 0.9f, 0.5f, 0.1f };
    public float[] VisorColor { get; set; } = { 0.2f, 0.55f, 0.8f };
    /// <summary>Price at a suit vendor, credits (0: not for sale).</summary>
    public long Price { get; set; }
    /// <summary>Market ids of stations that sell it.</summary>
    public List<string> SoldAt { get; set; } = new();
    /// <summary>Not a player suit (station clothing for NPCs).</summary>
    public bool NpcOnly { get; set; }

    /// <summary>How long the oxygen lasts for a wearer of this mass: oxygen use scales with metabolic mass (Kleiber, mass^0.75).</summary>
    public float OxygenSecondsFor(float bodyKg) => OxygenS * MathF.Pow(ReferenceWearerKg / Math.Clamp(bodyKg, 30f, 200f), 0.75f);

    /// <summary>The pack for this wearer: the same thrust and gas push the wearer plus the suit.</summary>
    public ManeuveringPack PackFor(float bodyKg)
    {
        float total = Math.Clamp(bodyKg, 30f, 200f) + MassKg;
        float impulse = PackDeltaVMps * (ReferenceWearerKg + MassKg);
        return new ManeuveringPack(PackThrustN / total, impulse / total) { WearerMassKg = total };
    }

    /// <summary>
    /// Walking speed factor carrying the suit: unhindered up to a tenth of body mass, then slower, never below 60 %
    /// (a heavy EVA rig is a slow walk under deck gravity).
    /// </summary>
    public float WalkSpeedFactorFor(float bodyKg) =>
        Math.Clamp(1f - 0.9f * MathF.Max(0f, MassKg / Math.Clamp(bodyKg, 30f, 200f) - 0.1f), 0.6f, 1f);
}

/// <summary>All suits by id, from Data/Suits. Loading validates every figure (data is a trust boundary for saves too).</summary>
public sealed class SuitCatalog
{
    /// <summary>What a new character wears.</summary>
    public const string StarterSuit = "flight_suit";
    /// <summary>What station people wear (NPCs).</summary>
    public const string StationClothing = "station_coverall";

    readonly Dictionary<string, SuitDefinition> _suits = new();
    public IReadOnlyCollection<SuitDefinition> All => _suits.Values;
    public IEnumerable<SuitDefinition> PlayerSuits => _suits.Values.Where(s => !s.NpcOnly).OrderBy(s => s.Price);

    public SuitDefinition this[string id] => _suits.TryGetValue(id, out var s) ? s : throw new KeyNotFoundException($"Unknown suit '{id}'");
    public bool Contains(string id) => _suits.ContainsKey(id);
    public SuitDefinition? Find(string? id) => id != null && _suits.TryGetValue(id, out var s) ? s : null;

    public void AddJson(string json, string source)
    {
        var s = JsonSerializer.Deserialize<SuitDefinition>(json, DataJson.Options) ?? throw new InvalidOperationException($"{source}: empty suit");
        Validate(s, source);
        if (!_suits.TryAdd(s.Id, s)) throw new InvalidOperationException($"{source}: suit '{s.Id}' defined twice");
    }

    static void Validate(SuitDefinition s, string source)
    {
        static bool Fin(float v, float min, float max) => float.IsFinite(v) && v >= min && v <= max;
        static bool Rgb(float[]? c) => c is { Length: 3 } && c.All(v => Fin(v, 0f, 1f));
        string Bad(string what) => $"{source}: suit '{s.Id}' {what}";
        if (string.IsNullOrWhiteSpace(s.Id) || string.IsNullOrWhiteSpace(s.Name)) throw new InvalidOperationException($"{source}: a suit needs an id and a name");
        if (!Fin(s.MassKg, 0.5f, 150f)) throw new InvalidOperationException(Bad("massKg must be 0.5–150"));
        if (!Fin(s.OxygenS, 0f, 86_400f) || (s.Helmet && s.OxygenS < 60f)) throw new InvalidOperationException(Bad("oxygenS must be 0–86400 (at least 60 with a helmet)"));
        if (!Fin(s.PackThrustN, 0f, 2000f) || !Fin(s.PackDeltaVMps, 0f, 500f) || (s.PackThrustN > 0f) != (s.PackDeltaVMps > 0f))
            throw new InvalidOperationException(Bad("pack needs both packThrustN (0–2000) and packDeltaVMps (0–500), or neither"));
        if (s.PackThrustN > 0f && !s.Helmet) throw new InvalidOperationException(Bad("has a thruster pack but no helmet"));
        if (!Fin(s.Armor, 0f, 0.9f)) throw new InvalidOperationException(Bad("armor must be 0–0.9"));
        if (!s.Helmet && s.VisorDisplay) throw new InvalidOperationException(Bad("has a visor display but no helmet"));
        if (s.Build is not ("light" or "heavy" or "armored" or "none")) throw new InvalidOperationException(Bad("build must be light, heavy, armored or none"));
        if ((s.Build == "none") != (s.PackThrustN == 0f && !s.Helmet)) throw new InvalidOperationException(Bad("build 'none' is for clothing without helmet or pack (and only that)"));
        if (!Rgb(s.SuitColor) || !Rgb(s.TrimColor) || !Rgb(s.AccentColor) || !Rgb(s.VisorColor)) throw new InvalidOperationException(Bad("colours must be three 0–1 values"));
        if (s.Price < 0 || s.SoldAt == null || (s.SoldAt.Count > 0 && s.Price == 0) || (s.NpcOnly && s.SoldAt.Count > 0))
            throw new InvalidOperationException(Bad("needs a price where it's sold, and NPC clothing isn't sold"));
    }
}

public enum SuitPurchase { Bought, NotSoldHere, AlreadyOwned, NotEnoughCredits }

/// <summary>Buying a suit at a station outfitter: credits from the player's account, the suit into their lockers (TD-088).</summary>
public static class SuitShop
{
    public static SuitPurchase Buy(CharacterProfile who, SuitDefinition suit, Economy.Account account, string marketId)
    {
        if (suit.NpcOnly || suit.Price <= 0 || !suit.SoldAt.Contains(marketId)) return SuitPurchase.NotSoldHere;
        if (who.OwnedSuits.Contains(suit.Id)) return SuitPurchase.AlreadyOwned;
        if (account.Credits < suit.Price) return SuitPurchase.NotEnoughCredits;
        account.Credits -= suit.Price;
        who.OwnedSuits.Add(suit.Id);
        return SuitPurchase.Bought;
    }

    /// <summary>The owned suit after the one worn, in the order they were acquired (what a locker offers next).</summary>
    public static string NextOwned(CharacterProfile who)
    {
        var owned = who.OwnedSuits;
        int i = owned.IndexOf(who.SuitId);
        return owned.Count == 0 ? who.SuitId : owned[(i + 1) % owned.Count];
    }
}
