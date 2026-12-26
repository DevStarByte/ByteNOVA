using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using ByteNOVA.Simulation.Economy;
using ByteNOVA.Simulation.Ships;
using ByteNOVA.Simulation.Stations;

namespace ByteNOVA.Simulation.Persistence;

/// <summary>Everything the world needs to pick up where the player left off (version 7).</summary>
public sealed class WorldSaveData
{
    public int Version { get; set; }
    public double TimeS { get; set; }
    public long Credits { get; set; }
    /// <summary>The player's ship systems (<see cref="ShipSave"/> format).</summary>
    public string ShipJson { get; set; } = "";
    /// <summary>Added with TD-086: the definition id of the ship the player flies. Absent = the Kestrel (older saves).</summary>
    public string? ShipModel { get; set; }
    public Dictionary<string, double> Cargo { get; set; } = new();
    public Dictionary<string, Dictionary<string, double>> Markets { get; set; } = new();
    public List<TraderSave> Traders { get; set; } = new();
    /// <summary>Universe position of the ship, m (double).</summary>
    public double[] Position { get; set; } = { 0, 0, 0 };
    /// <summary>Ship rotation as a quaternion [x, y, z, w].</summary>
    public float[] Rotation { get; set; } = { 0, 0, 0, 1 };
    /// <summary>Ship velocity in the local frame it was saved in, m/s.</summary>
    public float[] Velocity { get; set; } = { 0, 0, 0 };
    /// <summary>Market id of the station the ship was docked at, if any.</summary>
    public string? DockedAt { get; set; }
    /// <summary>The player's standing per faction id (v2; a v1 save has none and starts from the faction data).</summary>
    public Dictionary<string, double> Standings { get; set; } = new();
    /// <summary>Market id of the station the player last docked at: where they wake after dying (v3, TD-066).</summary>
    public string? LastDockedAt { get; set; }
    /// <summary>v3 and v4 only: wrecks as [x, y, z, qx, qy, qz, qw]. Migrated into <see cref="Derelicts"/>; never written.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public List<double[]>? Wrecks { get; set; }
    /// <summary>Wrecks the player's deaths left behind, drifting, with the cargo still aboard (v5, TD-075).</summary>
    public List<WreckSave> Derelicts { get; set; } = new();
    /// <summary>Mass cut from rocks, kg, by field id and rock index (v4, TD-073).</summary>
    public Dictionary<string, Dictionary<int, double>> RocksCut { get; set; } = new();
    /// <summary>Rocks whose composition has been scanned, by field id (v4).</summary>
    public Dictionary<string, List<int>> RocksScanned { get; set; } = new();
    /// <summary>Contracts the player has accepted (v6, TD-080).</summary>
    public List<ByteNOVA.Simulation.Contracts.Contract> Contracts { get; set; } = new();
    /// <summary>Who the player is, the suit they wear and the suits they own (v7, TD-088).</summary>
    public Crew.CharacterProfile Character { get; set; } = new();

    public sealed class WreckSave
    {
        /// <summary>Universe position, m.</summary>
        public double[] Position { get; set; } = { 0, 0, 0 };
        /// <summary>Quaternion [x, y, z, w].</summary>
        public float[] Rotation { get; set; } = { 0, 0, 0, 1 };
        /// <summary>Drift velocity in the local frame it was saved in, m/s.</summary>
        public float[] Velocity { get; set; } = { 0, 0, 0 };
        public Dictionary<string, double> Cargo { get; set; } = new();
        /// <summary>Whose ship it was (v6, TD-081): the player's wrecks stay, an AI wreck is cleared in time.</summary>
        public string Faction { get; set; } = ByteNOVA.Simulation.Factions.Reputation.Player;
        /// <summary>Seconds in play so far (v6; AI wrecks).</summary>
        public double AgeS { get; set; }
    }

    /// <summary>NPC miners mid-cycle (TD-087; additive, no version change: a save without them starts the data's miners fresh).</summary>
    public List<ByteNOVA.Simulation.Agents.MinerSave> Miners { get; set; } = new();
    /// <summary>The factions' forces, money, heat and warships (TD-091; optional, no version change: absent, the data's forces start fresh).</summary>
    public ByteNOVA.Simulation.Agents.FactionWorldSave? Factions { get; set; }
    /// <summary>The player's ordered fleet ships and their orders (TD-097; optional, no version change: absent, they start docked with no order).</summary>
    public List<ByteNOVA.Simulation.Agents.FleetAgentSave> FleetAgents { get; set; } = new();

    /// <summary>Co-op players' own ships, by who they are ("steam:&lt;id&gt;"; TD-092; optional, no version change: absent, nobody has one yet).</summary>
    public Dictionary<string, CoopPlayerSave>? CoopPlayers { get; set; }

    /// <summary>What a co-op player owns in the host's world. It stays there while they are away.</summary>
    public sealed class CoopPlayerSave
    {
        public long Credits { get; set; }
        public string ShipModel { get; set; } = "";
        public string ShipJson { get; set; } = "";
        public Dictionary<string, double> Cargo { get; set; } = new();
        public double[] Position { get; set; } = { 0, 0, 0 };
        public float[] Rotation { get; set; } = { 0, 0, 0, 1 };
        public float[] Velocity { get; set; } = { 0, 0, 0 };
        /// <summary>Market id of the station it is docked at, if any.</summary>
        public string? DockedAt { get; set; }
        /// <summary>Where they wake after dying.</summary>
        public string? LastDockedAt { get; set; }

        /// <summary>Every number usable and the ship record readable JSON.</summary>
        [System.Text.Json.Serialization.JsonIgnore]
        public bool Valid
        {
            get
            {
                if (string.IsNullOrEmpty(ShipModel) || string.IsNullOrWhiteSpace(ShipJson) || Cargo is null || Cargo.Values.Any(v => !double.IsFinite(v) || v < 0)
                    || Position is not { Length: 3 } || Position.Any(v => !double.IsFinite(v)) || Rotation is not { Length: 4 } || Velocity is not { Length: 3 }
                    || Rotation.Concat(Velocity).Any(v => !float.IsFinite(v)) || !(Rotation.Sum(v => v * v) > 0.5f)) return false;
                try { using var _ = JsonDocument.Parse(ShipJson); return true; }
                catch (JsonException) { return false; }
            }
        }
    }

    /// <summary>The player's station, its orbit, modules, kits and chosen orbit (TD-100; optional v7 field: absent means no station).</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public StationProgramSave? PlayerStations { get; set; }

    /// <summary>Crates let go on EVA, drifting (v6, TD-081).</summary>
    public List<CrateSave> Crates { get; set; } = new();

    public sealed class CrateSave
    {
        public double[] Position { get; set; } = { 0, 0, 0 };
        public float[] Velocity { get; set; } = { 0, 0, 0 };
        public string Good { get; set; } = "";
        public double Tonnes { get; set; }
    }

    public sealed class TraderSave
    {
        public string Name { get; set; } = "";
        public Trader.TraderState State { get; set; }
        public string Location { get; set; } = "";
        public string? Destination { get; set; }
        public string? Carrying { get; set; }
        public double SecondsLeft { get; set; }
        public long Credits { get; set; }
        public Dictionary<string, double> Cargo { get; set; } = new();
        public bool RaidPending { get; set; }
        public bool PlayerOwned { get; set; }
        /// <summary>Definition id of its ship (optional, no version change: absent = a Kestrel).</summary>
        public string? Model { get; set; }
    }
}

/// <summary>World save: capture and restore the economy and player data; files go through <see cref="ShipSave.WriteAtomic"/>.</summary>
public static class WorldSave
{
    public const int CurrentVersion = 7;
    static readonly JsonSerializerOptions WriteOptions = new(DataJson.Options) { WriteIndented = true };

    public static void CaptureEconomy(WorldSaveData save, IReadOnlyDictionary<string, Market> markets, IEnumerable<Trader> traders, Account account, CargoHold playerCargo)
    {
        save.Credits = account.Credits;
        save.Cargo = Holdings(playerCargo);
        save.Markets = markets.ToDictionary(m => m.Key, m => m.Value.Goods.ToDictionary(g => g.Commodity, g => m.Value.Stock(g.Commodity)));
        save.Traders = traders.Select(t => new WorldSaveData.TraderSave
        {
            Name = t.Name, State = t.State, Location = t.Location, Destination = t.Destination, Carrying = t.Carrying,
            SecondsLeft = t.SecondsLeft, Credits = t.Account.Credits, Cargo = Holdings(t.Hold), RaidPending = t.RaidPending, PlayerOwned = t.PlayerOwned, Model = t.Model,
        }).ToList();
    }

    public static void RestoreEconomy(WorldSaveData save, EconomyData data, IReadOnlyDictionary<string, Market> markets, IEnumerable<Trader> traders, Account account, CargoHold playerCargo)
    {
        account.Credits = save.Credits;
        Fill(playerCargo, save.Cargo, data);
        foreach (var (id, stocks) in save.Markets)
            if (markets.TryGetValue(id, out var market))
                foreach (var (good, tonnes) in stocks) market.SetStock(good, tonnes);
        foreach (var t in traders)
        {
            if (save.Traders.FirstOrDefault(s => s.Name == t.Name) is not { } s || !markets.ContainsKey(s.Location)) continue;
            t.Restore(s.State, s.Location, s.Destination is { } d && markets.ContainsKey(d) ? d : null, s.Carrying, s.SecondsLeft,
                      t.PlayerOwned ? account.Credits : s.Credits, s.RaidPending); // a player-owned trader shares the player's account
            Fill(t.Hold, s.Cargo, data);
        }
    }

    public static string Serialize(WorldSaveData save)
    {
        save.Version = CurrentVersion;
        return JsonSerializer.Serialize(save, WriteOptions);
    }

    public static WorldSaveData Deserialize(string json)
    {
        var save = JsonSerializer.Deserialize<WorldSaveData>(json, DataJson.Options) ?? throw new InvalidOperationException("Empty world save");
        // Migrations, oldest first. v1 -> v2 (TD-065) adds faction standings (empty: the faction data's start values apply).
        if (save.Version == 1) save.Version = 2;
        // v2 -> v3 (TD-066): the player last docked where the save was docked, if anywhere; no wrecks yet.
        if (save.Version == 2) { save.LastDockedAt = save.DockedAt; save.Version = 3; }
        // v3 -> v4 (TD-073): no rock has been cut or scanned yet.
        if (save.Version == 3) save.Version = 4;
        // v4 -> v5 (TD-075): wrecks become derelicts that drift and keep cargo; an older wreck was at rest and empty.
        if (save.Version == 4)
        {
            if (save.Wrecks?.Any(w => w is not { Length: 7 }) == true) throw new InvalidOperationException("World save has a malformed wreck");
            save.Derelicts = (save.Wrecks ?? new()).Select(w => new WorldSaveData.WreckSave
            {
                Position = w[..3], Rotation = w[3..].Select(v => (float)v).ToArray(),
            }).ToList();
            save.Wrecks = null;
            save.Version = 5;
        }
        // v5 -> v6 (TD-080, TD-081): no contracts accepted yet; every wreck so far was the player's; no crate floats yet.
        if (save.Version == 5) save.Version = 6;
        // v6 -> v7 (TD-088): the default character in the starter flight suit, owning only that.
        if (save.Version == 6) { save.Character = new Crew.CharacterProfile(); save.Version = 7; }
        if (save.Version != CurrentVersion) throw new InvalidOperationException($"Unsupported world save version {save.Version} (expected {CurrentVersion})");
        if (save.Character is null) throw new InvalidOperationException("World save has no character");
        save.Character = save.Character.Sanitized(); // names, sizes and indices into range; suit ids are checked against the catalog on use
        if (save.Cargo is null || save.Markets is null || save.Traders is null || save.Standings is null || save.Contracts is null
            || save.RocksCut is null || save.RocksScanned is null || string.IsNullOrWhiteSpace(save.ShipJson)
            || save.Traders.Any(t => t is null || t.Location is null || t.Cargo is null || !Enum.IsDefined(t.State)
                || t.Cargo.Values.Any(v => !double.IsFinite(v) || v < 0))
            || save.Markets.Values.Any(m => m is null)
            || save.RocksCut.Values.Any(c => c is null) || save.RocksScanned.Values.Any(s => s is null || s.Any(i => i < 0)))
            throw new InvalidOperationException("World save has a missing or invalid record");
        try { using var _ = JsonDocument.Parse(save.ShipJson); }
        catch (JsonException e) { throw new InvalidOperationException("World save has an invalid ship record", e); }
        if (save.Contracts.Any(c => c is null || !Enum.IsDefined(c.Kind) || string.IsNullOrEmpty(c.Issuer) || string.IsNullOrEmpty(c.Target)
            || (c.Kind == ByteNOVA.Simulation.Contracts.ContractKind.Delivery && string.IsNullOrEmpty(c.Station))
            || !(c.Amount > 0) || !double.IsFinite(c.Progress) || !double.IsFinite(c.UntilS)))
            throw new InvalidOperationException("World save has an invalid contract");
        if (!double.IsFinite(save.TimeS) || save.TimeS < 0 || save.Position is not { Length: 3 } || save.Position.Any(v => !double.IsFinite(v))
            || save.Rotation is not { Length: 4 } || save.Velocity is not { Length: 3 } || save.Rotation.Concat(save.Velocity).Any(v => !float.IsFinite(v))
            || save.Derelicts is null || save.Derelicts.Any(d => d?.Position is not { Length: 3 } || d.Rotation is not { Length: 4 } || d.Velocity is not { Length: 3 }
                || d.Cargo is null || d.Faction is null || d.Position.Any(v => !double.IsFinite(v)) || d.Rotation.Concat(d.Velocity).Any(v => !float.IsFinite(v))
                || d.Cargo.Values.Any(v => !double.IsFinite(v) || v < 0) || !double.IsFinite(d.AgeS) || d.AgeS < 0)
            || save.Crates is null || save.Crates.Any(c => c?.Position is not { Length: 3 } || c.Velocity is not { Length: 3 } || c.Good is null || c.Position.Any(v => !double.IsFinite(v))
                || c.Velocity.Any(v => !float.IsFinite(v)) || !(c.Tonnes > 0) || !double.IsFinite(c.Tonnes))
            || save.Cargo.Values.Concat(save.Markets.Values.SelectMany(m => m.Values)).Any(v => !double.IsFinite(v) || v < 0)
            || save.Miners is null || save.Miners.Any(m => m is null || !m.Valid) || save.Factions is { Valid: false }
            || save.FleetAgents is null || save.FleetAgents.Any(f => f is null || !f.Valid)
            || save.Standings is null || save.Standings.Values.Any(v => !double.IsFinite(v)))
            throw new InvalidOperationException("World save has invalid numbers");
        // A friend's damaged record costs that friend's ship, never the host's world.
        if (save.CoopPlayers is { } players) save.CoopPlayers = players.Where(p => p.Value is { Valid: true }).ToDictionary(p => p.Key, p => p.Value);
        if (save.PlayerStations is { } stations
            && (stations.Sites is null || stations.Kits is null
                || stations.Sites.Any(s => s is null || string.IsNullOrWhiteSpace(s.Id) || string.IsNullOrWhiteSpace(s.Name)
                    || string.IsNullOrWhiteSpace(s.MarketId) || string.IsNullOrWhiteSpace(s.BodyId)
                    || !(s.OrbitRadiusM > 0) || !double.IsFinite(s.OrbitRadiusM) || !double.IsFinite(s.PhaseRad)
                    || s.Modules is null || s.Modules.Any(m => m is null || string.IsNullOrWhiteSpace(m.ModuleId)
                        || !Enum.IsDefined(m.Phase) || !(m.RemainingS >= 0) || !double.IsFinite(m.RemainingS)))
                || stations.Sites.Select(s => s.Id).Distinct().Count() != stations.Sites.Count
                || stations.Kits.Any(kv => string.IsNullOrWhiteSpace(kv.Key) || kv.Value <= 0)
                || stations.PlannedBodyId != null && (string.IsNullOrWhiteSpace(stations.PlannedBodyId) || !(stations.PlannedAltitudeM >= 0) || !double.IsFinite(stations.PlannedAltitudeM))))
            throw new InvalidOperationException("World save has an invalid station record");
        return save;
    }

    /// <summary>Reads a save, falling back to its <c>.bak</c> (written by <see cref="ShipSave.WriteAtomic"/>) if the file is damaged.</summary>
    public static WorldSaveData Load(string path)
    {
        Exception? mainError = null;
        foreach (var candidate in new[] { path, path + ".bak" })
        {
            try { return Deserialize(System.IO.File.ReadAllText(candidate)); }
            catch (Exception ex) when (ex is InvalidOperationException or JsonException or System.IO.IOException or UnauthorizedAccessException)
            {
                mainError ??= ex;
            }
        }
        throw new InvalidOperationException($"No usable world save at {path} or its backup", mainError);
    }

    public static Dictionary<string, double> Holdings(CargoHold hold) => hold.Goods.ToDictionary(id => id, hold.Tonnes);

    public static void Fill(CargoHold hold, Dictionary<string, double> goods, EconomyData data)
    {
        foreach (var id in hold.Goods.ToList()) hold.Remove(data.Commodity(id), hold.Tonnes(id));
        foreach (var (id, tonnes) in goods)
            if (data.Commodities.Any(c => c.Id == id) && tonnes > 0) hold.Add(data.Commodity(id), tonnes);
    }
}
