using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using ByteNOVA.Simulation.Ships;

namespace ByteNOVA.Simulation.Factions;

/// <summary>A faction: who it is, which stations it runs, who it fights, and how the player's deeds move standing.</summary>
public sealed class FactionDefinition
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    /// <summary>The player's standing with this faction at the start, −100…100.</summary>
    public double PlayerStanding { get; set; }
    /// <summary>Market ids of the stations this faction runs.</summary>
    public List<string> Markets { get; set; } = new();
    /// <summary>Factions this one fights on sight (made mutual on load).</summary>
    public List<string> HostileTo { get; set; } = new();
    /// <summary>Standing changes (faction id → delta) when the player opens fire on one of this faction's ships.</summary>
    public Dictionary<string, double> Attacked { get; set; } = new();
    /// <summary>… when the player destroys one of its ships.</summary>
    public Dictionary<string, double> Destroyed { get; set; } = new();
    /// <summary>… when the player saves one of its ships from a raid.</summary>
    public Dictionary<string, double> Rescued { get; set; } = new();
    /// <summary>Standing changes when the player takes a crate of cargo from one of this faction's ships (TD-075).</summary>
    public Dictionary<string, double> Robbed { get; set; } = new();
    /// <summary>How well this faction's pilots fly and fight (null: <see cref="PilotSkill"/> defaults).</summary>
    public PilotSkill? Pilot { get; set; }
    /// <summary>Its armed forces, if it has any (TD-091): fleet, money, base, patrol beat.</summary>
    public Agents.ForcesDefinition? Forces { get; set; }
}

/// <summary>An AI pilot's skill: aim, how quickly it reacts to threats, and how readily it evades.</summary>
public sealed class PilotSkill
{
    /// <summary>How far the aim wanders around the lead point, degrees.</summary>
    public float AimErrorDeg { get; set; } = 0.4f;
    /// <summary>How long a threat lasts before the pilot reacts; also added to its look-ahead for obstacles, s.</summary>
    public float ReactionS { get; set; } = 0.3f;
    /// <summary>Chance (0–1) a threat gets an evasive maneuver; also scales jinking.</summary>
    public float Evasion { get; set; } = 0.8f;

    public void ApplyTo(Combat.CombatPilot pilot)
    {
        pilot.AimWobbleDeg = AimErrorDeg;
        pilot.ReactionS = ReactionS;
        pilot.Evasion = Evasion;
        pilot.JinkAmplitude = 0.7f * Evasion;
    }
}

/// <summary>Data/Factions/*.json.</summary>
public sealed class FactionData
{
    /// <summary>Below this standing a faction treats the player as hostile.</summary>
    public double HostileBelow { get; set; } = -25;
    /// <summary>At or above this standing a faction counts the player as a friend.</summary>
    public double FriendlyAbove { get; set; } = 25;
    /// <summary>Repeated fire on the same ship within this time counts as one attack, s.</summary>
    public double AttackMemoryS { get; set; } = 60;
    public List<FactionDefinition> Factions { get; set; } = new();

    public static FactionData FromJson(string json, string source)
    {
        var data = JsonSerializer.Deserialize<FactionData>(json, DataJson.Options) ?? throw new InvalidOperationException($"{source}: empty faction data");
        var ids = new HashSet<string>();
        foreach (var f in data.Factions)
            if (string.IsNullOrWhiteSpace(f.Id) || f.Id == Reputation.Player || !ids.Add(f.Id) || !double.IsFinite(f.PlayerStanding))
                throw new InvalidOperationException($"{source}: faction '{f.Id}' needs a unique id (not '{Reputation.Player}') and a finite playerStanding");
        foreach (var f in data.Factions)
            if (f.HostileTo.Concat(f.Attacked.Keys).Concat(f.Destroyed.Keys).Concat(f.Rescued.Keys).Concat(f.Robbed.Keys).FirstOrDefault(id => !ids.Contains(id)) is { } unknown)
                throw new InvalidOperationException($"{source}: faction '{f.Id}' refers to unknown faction '{unknown}'");
        if (data.Factions.FirstOrDefault(f => f.Pilot is { } p && !(p.AimErrorDeg >= 0 && p.AimErrorDeg < 20 && p.ReactionS >= 0 && p.ReactionS < 10 && p.Evasion >= 0 && p.Evasion <= 1)) is { } clumsy)
            throw new InvalidOperationException($"{source}: faction '{clumsy.Id}' pilot skill out of range (aimErrorDeg 0–20, reactionS 0–10, evasion 0–1)");
        if (data.Factions.FirstOrDefault(f => f.Forces is { Valid: false }) is { } unarmed)
            throw new InvalidOperationException($"{source}: faction '{unarmed.Id}' forces are invalid (doctrine authority|pirates, ships, cost, yard time, money, home, beat, fence 0–1)");
        if (data.Factions.SelectMany(f => f.Markets).GroupBy(m => m).FirstOrDefault(g => g.Count() > 1) is { } shared)
            throw new InvalidOperationException($"{source}: market '{shared.Key}' belongs to more than one faction");
        return data;
    }
}

/// <summary>
/// The player's standing with every faction, and who is hostile to whom. Factions fight each other as their data says;
/// with the player it follows standing. Standing moves on what the player does to a faction's ships.
/// </summary>
public sealed class Reputation
{
    /// <summary>The player's own faction id (on the player's ship).</summary>
    public const string Player = "player";
    public const double Min = -100, Max = 100;

    readonly FactionData _data;
    readonly Dictionary<string, FactionDefinition> _byId;
    readonly Dictionary<string, double> _standing;
    readonly Dictionary<int, double> _lastAttack = new(); // ship id → game time of the attack that counted

    public Reputation(FactionData data)
    {
        _data = data;
        _byId = data.Factions.ToDictionary(f => f.Id);
        _standing = data.Factions.ToDictionary(f => f.Id, f => Math.Clamp(f.PlayerStanding, Min, Max));
    }

    public IEnumerable<FactionDefinition> Factions => _data.Factions;
    public FactionDefinition? Faction(string id) => _byId.GetValueOrDefault(id);
    /// <summary>The skill of a faction's pilots (defaults for a faction without data, or the player's stand-in).</summary>
    public PilotSkill PilotSkill(string faction) => Faction(faction)?.Pilot ?? new PilotSkill();
    /// <summary>The faction that runs a station's market, if any.</summary>
    public FactionDefinition? MarketOwner(string marketId) => _data.Factions.FirstOrDefault(f => f.Markets.Contains(marketId));

    /// <summary>The player's standing with a faction; 0 for one not in the data.</summary>
    public double Standing(string faction) => _standing.GetValueOrDefault(faction);

    public bool AreHostile(string a, string b)
    {
        if (a == b) return false;
        if (a == Player) return Standing(b) < _data.HostileBelow && _byId.ContainsKey(b);
        if (b == Player) return AreHostile(b, a);
        return _byId.TryGetValue(a, out var fa) && fa.HostileTo.Contains(b) || _byId.TryGetValue(b, out var fb) && fb.HostileTo.Contains(a);
    }

    /// <summary>How a faction sees the player, for labels: HOSTILE, NEUTRAL or FRIENDLY.</summary>
    public string Attitude(string faction) =>
        AreHostile(Player, faction) ? "HOSTILE" : _byId.ContainsKey(faction) && Standing(faction) >= _data.FriendlyAbove ? "FRIENDLY" : "NEUTRAL";

    /// <summary>The player hit a ship. Counts once per ship per <see cref="FactionData.AttackMemoryS"/>; returns whether it counted.</summary>
    public bool PlayerAttacked(string faction, int shipId, double timeS)
    {
        if (_lastAttack.TryGetValue(shipId, out var at) && timeS - at < _data.AttackMemoryS) return false;
        _lastAttack[shipId] = timeS;
        Apply(Faction(faction)?.Attacked);
        return true;
    }

    public void PlayerDestroyed(string faction, int shipId)
    {
        _lastAttack.Remove(shipId); // ids are reused when a ship respawns
        Apply(Faction(faction)?.Destroyed);
    }

    public void PlayerRescued(string faction) => Apply(Faction(faction)?.Rescued);

    /// <summary>A direct change of the player's standing with one faction (a contract done or failed).</summary>
    public void Adjust(string faction, double delta)
    {
        if (_standing.TryGetValue(faction, out var v)) _standing[faction] = Math.Clamp(v + delta, Min, Max);
    }

    /// <summary>The player took a crate from one of the faction's ships (each crate counts).</summary>
    public void PlayerRobbed(string faction) => Apply(Faction(faction)?.Robbed);

    void Apply(Dictionary<string, double>? deltas)
    {
        if (deltas == null) return;
        foreach (var (id, d) in deltas) _standing[id] = Math.Clamp(_standing[id] + d, Min, Max);
    }

    /// <summary>Standings for the world save.</summary>
    public Dictionary<string, double> Capture() => new(_standing);

    /// <summary>Takes saved standings for factions that still exist; the rest keep their start values.</summary>
    public void Restore(IReadOnlyDictionary<string, double> saved)
    {
        foreach (var f in _data.Factions) _standing[f.Id] = Math.Clamp(f.PlayerStanding, Min, Max);
        foreach (var (id, v) in saved)
            if (_standing.ContainsKey(id) && double.IsFinite(v)) _standing[id] = Math.Clamp(v, Min, Max);
        _lastAttack.Clear();
    }
}
