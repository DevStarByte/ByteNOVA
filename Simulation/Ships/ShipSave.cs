using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text.Json;

namespace ByteNOVA.Simulation.Ships;

/// <summary>Persisted form of a <see cref="ShipState"/>. Bump <see cref="ShipSave.CurrentVersion"/> on any schema change.</summary>
public sealed class ShipSaveData
{
    public int Version { get; set; }
    public string DefinitionId { get; set; } = "";
    public float HullIntegrity { get; set; }
    public float ShieldCharge { get; set; }
    public float CapacitorCharge { get; set; }
    public float Propellant { get; set; }
    public float TemperatureK { get; set; }
    /// <summary>Added after v1 shipped; older saves without it load as Balanced.</summary>
    public PowerMode PowerMode { get; set; }
    /// <summary>Added with TD-068: the pilot's serve order, by tier. Absent = the <see cref="PowerMode"/> preset's order.</summary>
    public PowerTier[]? PowerOrder { get; set; }
    /// <summary>Added with v2: ship-local pose and velocity. Absent in v1 = zero position, identity rotation, zero velocity.</summary>
    public float[]? Position { get; set; }
    /// <summary>Added with v2: quaternion (x, y, z, w).</summary>
    public float[]? Rotation { get; set; }
    /// <summary>Added with v2: linear velocity in world units per second.</summary>
    public float[]? LinearVelocity { get; set; }
    /// <summary>Added with v2: angular velocity in radians per second.</summary>
    public float[]? AngularVelocity { get; set; }
    public List<ComponentSave> Components { get; set; } = new();
    public List<WeaponSave> Weapons { get; set; } = new();
    /// <summary>Added after v1 shipped: missiles left per rack and decoys per dispenser, by slot. Absent = factory-full.</summary>
    public Dictionary<string, int>? Ordnance { get; set; }
    /// <summary>Added after v1 shipped: cabin air, reserve and open breaches. Absent = pressurised and sealed.</summary>
    public CabinSave? Cabin { get; set; }

    public sealed class CabinSave
    {
        public float AirMassKg { get; set; }
        public float ReserveKg { get; set; }
        public List<BreachSave> Breaches { get; set; } = new();
        /// <summary>Added with TD-070: air per zone and door states, in definition order. Absent = air shared by volume, doors as built.</summary>
        public List<float>? ZoneAirKg { get; set; }
        public List<bool>? DoorsOpen { get; set; }
        /// <summary>Added with TD-072: oxygen and combustion products per zone. Absent = fresh air.</summary>
        public List<float>? ZoneOxygenKg { get; set; }
        public List<float>? ZoneSmokeKg { get; set; }
    }

    /// <summary>Added with TD-072: fires burning, by component slot. Absent = none.</summary>
    public List<FireSave>? Fires { get; set; }
    /// <summary>Added with TD-072. Absent = a full extinguisher.</summary>
    public float? ExtinguisherAgentKg { get; set; }

    public sealed class FireSave
    {
        public string Slot { get; set; } = "";
        public float Intensity { get; set; }
        public float FuelKg { get; set; }
    }

    public sealed class BreachSave
    {
        public float[] Point { get; set; } = { 0f, 0f, 0f };
        public float AreaM2 { get; set; }
    }

    public sealed class ComponentSave
    {
        public string Slot { get; set; } = "";
        public float Integrity { get; set; }
    }

    public sealed class WeaponSave
    {
        public string Slot { get; set; } = "";
        public int Ammo { get; set; }
        public float Cooldown { get; set; }
    }
}

/// <summary>
/// Versioned JSON save/load of ship state with atomic writes and a backup fallback.
/// Saves ship-system state only; world pose, velocity, projectiles and sensor locks are not persisted (v1).
/// v2 adds pose/velocity so a universe save can restore the ship's transform and motion.
/// </summary>
public static class ShipSave
{
    public const int CurrentVersion = 2;
    static readonly JsonSerializerOptions WriteOptions = new(DataJson.Options) { WriteIndented = true };

    /// <summary>The model a saved ship state is for (for choosing the definition to load it with).</summary>
    public static string DefinitionIdOf(string json) =>
        (JsonSerializer.Deserialize<ShipSaveData>(json, DataJson.Options) ?? throw new InvalidOperationException("Empty ship save")).DefinitionId;

    public static string Serialize(ShipState ship) => JsonSerializer.Serialize(new ShipSaveData
    {
        Version = CurrentVersion,
        DefinitionId = ship.Definition.Id,
        HullIntegrity = ship.HullIntegrity,
        ShieldCharge = ship.ShieldCharge,
        CapacitorCharge = ship.CapacitorCharge,
        Propellant = ship.Propellant,
        TemperatureK = ship.Thermal.Temperature,
        PowerMode = ship.PowerMode ?? PowerMode.Balanced, // a custom order is in PowerOrder; this is for older builds
        PowerOrder = ship.PowerOrder.ToArray(),
        Position = new[] { ship.Position.X, ship.Position.Y, ship.Position.Z },
        Rotation = new[] { ship.Rotation.X, ship.Rotation.Y, ship.Rotation.Z, ship.Rotation.W },
        LinearVelocity = new[] { ship.LinearVelocity.X, ship.LinearVelocity.Y, ship.LinearVelocity.Z },
        AngularVelocity = new[] { ship.AngularVelocity.X, ship.AngularVelocity.Y, ship.AngularVelocity.Z },
        Components = ship.Components.Select(c => new ShipSaveData.ComponentSave { Slot = c.Slot, Integrity = c.Integrity }).ToList(),
        Weapons = ship.Weapons.Select(w => new ShipSaveData.WeaponSave { Slot = w.Component.Slot, Ammo = w.Ammo, Cooldown = w.Cooldown }).ToList(),
        Ordnance = ship.MissileRacks.Select(r => (r.Component.Slot, r.Missiles))
                       .Concat(ship.Countermeasures.Select(c => (c.Component.Slot, c.Charges)))
                       .ToDictionary(x => x.Item1, x => x.Item2),
        Cabin = ship.Atmosphere is { } air ? new ShipSaveData.CabinSave
        {
            AirMassKg = air.AirMassKg,
            ReserveKg = air.ReserveKg,
            Breaches = air.Breaches.Select(b => new ShipSaveData.BreachSave { Point = new[] { b.LocalPoint.X, b.LocalPoint.Y, b.LocalPoint.Z }, AreaM2 = b.AreaM2 }).ToList(),
            ZoneAirKg = air.Zones.Select(z => z.AirMassKg).ToList(),
            DoorsOpen = air.Doors.Select(d => d.Open).ToList(),
            ZoneOxygenKg = air.Zones.Select(z => z.OxygenKg).ToList(),
            ZoneSmokeKg = air.Zones.Select(z => z.SmokeKg).ToList(),
        } : null,
        Fires = ship.Fires?.Fires.Select(f => new ShipSaveData.FireSave { Slot = f.Component.Slot, Intensity = f.Intensity, FuelKg = f.FuelKg }).ToList(),
        ExtinguisherAgentKg = ship.ExtinguisherAgentKg,
    }, WriteOptions);

    /// <summary>Builds a ship from its definition and applies the save. Throws on version, definition or slot mismatch.</summary>
    public static ShipState Deserialize(string json, ShipDefinition definition, ComponentCatalog catalog)
    {
        var data = JsonSerializer.Deserialize<ShipSaveData>(json, DataJson.Options) ?? throw new InvalidOperationException("Empty ship save");
        // Migration point: upgrade older versions here before applying. v1 is the first format; v2 adds pose/velocity.
        if (data.Version < 1 || data.Version > CurrentVersion)
            throw new InvalidOperationException($"Unsupported ship save version {data.Version} (expected 1-{CurrentVersion})");
        if (data.DefinitionId != definition.Id)
            throw new InvalidOperationException($"Save is for ship '{data.DefinitionId}', not '{definition.Id}'");
        if (data.Components is null || data.Weapons is null ||
            data.Components.Any(c => c is null) || data.Weapons.Any(w => w is null) ||
            data.Cabin is { Breaches: null } || data.Cabin?.Breaches.Any(b => b is null) == true ||
            data.Fires?.Any(f => f is null) == true)
            throw new InvalidOperationException("Ship save has a missing or invalid record");
        if (!AllFinite(data))
            throw new InvalidOperationException("Ship save contains non-finite numbers");

        if (data.Position is { } p && p.Length != 3) throw new InvalidOperationException("Ship save position must have 3 components");
        if (data.Rotation is { } r && r.Length != 4) throw new InvalidOperationException("Ship save rotation must have 4 components");
        if (data.LinearVelocity is { } v && v.Length != 3) throw new InvalidOperationException("Ship save linear velocity must have 3 components");
        if (data.AngularVelocity is { } a && a.Length != 3) throw new InvalidOperationException("Ship save angular velocity must have 3 components");

        var ship = new ShipState(definition, catalog);
        foreach (var saved in data.Components)
        {
            var component = ship.Components.FirstOrDefault(c => c.Slot == saved.Slot)
                            ?? throw new InvalidOperationException($"Save references unknown slot '{saved.Slot}'");
            component.SetIntegrity(saved.Integrity);
        }
        foreach (var saved in data.Weapons)
        {
            var weapon = ship.Weapons.FirstOrDefault(w => w.Component.Slot == saved.Slot)
                         ?? throw new InvalidOperationException($"Save references unknown weapon slot '{saved.Slot}'");
            weapon.Ammo = Math.Clamp(saved.Ammo, 0, weapon.Definition.AmmoCapacity);
            weapon.Cooldown = Math.Clamp(saved.Cooldown, 0f, weapon.Definition.FireIntervalS * 10f);
        }
        foreach (var (slot, count) in data.Ordnance ?? new Dictionary<string, int>())
        {
            if (ship.MissileRacks.FirstOrDefault(r => r.Component.Slot == slot) is { } rack)
                rack.Missiles = Math.Clamp(count, 0, rack.Definition.Missiles);
            else if (ship.Countermeasures.FirstOrDefault(c => c.Component.Slot == slot) is { } dispenser)
                dispenser.Charges = Math.Clamp(count, 0, dispenser.Definition.Charges);
            else throw new InvalidOperationException($"Save references unknown ordnance slot '{slot}'");
        }
        if (data.Cabin is { } cabin && ship.Atmosphere is { } atmosphere)
        {
            if (!float.IsFinite(cabin.AirMassKg) || !float.IsFinite(cabin.ReserveKg) ||
                cabin.Breaches.Any(b => b.Point is not { Length: 3 } || b.Point.Any(v => !float.IsFinite(v)) || !float.IsFinite(b.AreaM2))
                || cabin.ZoneAirKg?.Any(v => !float.IsFinite(v)) == true || cabin.ZoneOxygenKg?.Any(v => !float.IsFinite(v)) == true
                || cabin.ZoneSmokeKg?.Any(v => !float.IsFinite(v)) == true)
                throw new InvalidOperationException("Ship save has an invalid cabin record");
            // A zone layout that no longer matches the definition (the ship was rebuilt): share the air out instead.
            var zoneAir = cabin.ZoneAirKg?.Count == atmosphere.Zones.Count ? cabin.ZoneAirKg : null;
            var doorsOpen = cabin.DoorsOpen?.Count == atmosphere.Doors.Count ? cabin.DoorsOpen : null;
            var zoneO2 = zoneAir != null && cabin.ZoneOxygenKg?.Count == atmosphere.Zones.Count ? cabin.ZoneOxygenKg : null;
            var zoneSmoke = zoneAir != null && cabin.ZoneSmokeKg?.Count == atmosphere.Zones.Count ? cabin.ZoneSmokeKg : null;
            atmosphere.Restore(cabin.AirMassKg, cabin.ReserveKg,
                               cabin.Breaches.Select(b => (new System.Numerics.Vector3(b.Point[0], b.Point[1], b.Point[2]), b.AreaM2)), zoneAir, doorsOpen, zoneO2, zoneSmoke);
        }
        if (!Enum.IsDefined(data.PowerMode)) throw new InvalidOperationException($"Unknown power mode {(int)data.PowerMode}");
        ship.PowerMode = data.PowerMode;
        if (data.PowerOrder is { } order)
        {
            if (!PowerBus.IsServeOrder(order)) throw new InvalidOperationException("Ship save has an invalid power order");
            ship.SetPowerOrder(order);
        }
        if (data.Fires?.Any(f => !float.IsFinite(f.Intensity) || !float.IsFinite(f.FuelKg) || ship.Components.All(c => c.Slot != f.Slot)) == true
            || data.ExtinguisherAgentKg is { } agent && !float.IsFinite(agent))
            throw new InvalidOperationException("Ship save has an invalid fire record");
        ship.RestoreFires(data.ExtinguisherAgentKg ?? ship.Definition.ExtinguisherAgentKg,
                          (data.Fires ?? new()).Select(f => (f.Slot, f.Intensity, f.FuelKg)));
        ship.Restore(data.HullIntegrity, data.ShieldCharge, data.CapacitorCharge, data.Propellant, data.TemperatureK);

        // v2 pose/velocity; v1 saves leave these at their defaults (zero position, identity rotation, zero velocity).
        if (data.Position is { Length: 3 } pos) ship.Position = new Vector3(pos[0], pos[1], pos[2]);
        if (data.Rotation is { Length: 4 } rot) ship.Rotation = new Quaternion(rot[0], rot[1], rot[2], rot[3]);
        if (data.LinearVelocity is { Length: 3 } lin) ship.LinearVelocity = new Vector3(lin[0], lin[1], lin[2]);
        if (data.AngularVelocity is { Length: 3 } ang) ship.AngularVelocity = new Vector3(ang[0], ang[1], ang[2]);

        return ship;
    }

    /// <summary>
    /// Writes via a flushed temp file and an atomic rename; the previous file is kept as <c>path.bak</c>.
    /// A crash mid-write leaves either the old or the new file, never a torn one.
    /// </summary>
    public static void WriteAtomic(string path, string contents)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        string temp = path + ".tmp";
        using (var stream = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
        using (var writer = new StreamWriter(stream))
        {
            writer.Write(contents);
            writer.Flush();
            stream.Flush(flushToDisk: true);
        }
        if (File.Exists(path)) File.Copy(path, path + ".bak", overwrite: true);
        File.Move(temp, path, overwrite: true);
    }

    /// <summary>Loads the save, falling back to the backup if the main file is missing, unreadable or invalid.</summary>
    public static ShipState Load(string path, ShipDefinition definition, ComponentCatalog catalog)
    {
        Exception? mainError = null;
        foreach (var candidate in new[] { path, path + ".bak" })
        {
            try
            {
                return Deserialize(File.ReadAllText(candidate), definition, catalog);
            }
            catch (Exception e) when (e is IOException or JsonException or InvalidOperationException or UnauthorizedAccessException)
            {
                mainError ??= e;
            }
        }
        throw new InvalidOperationException($"No valid ship save at '{path}' or its backup", mainError);
    }

    static bool AllFinite(ShipSaveData d) =>
        float.IsFinite(d.HullIntegrity) && float.IsFinite(d.ShieldCharge) && float.IsFinite(d.CapacitorCharge) &&
        float.IsFinite(d.Propellant) && float.IsFinite(d.TemperatureK) &&
        d.Components.All(c => float.IsFinite(c.Integrity)) && d.Weapons.All(w => float.IsFinite(w.Cooldown)) &&
        (d.Position ?? Array.Empty<float>()).All(float.IsFinite) &&
        (d.Rotation ?? Array.Empty<float>()).All(float.IsFinite) &&
        (d.LinearVelocity ?? Array.Empty<float>()).All(float.IsFinite) &&
        (d.AngularVelocity ?? Array.Empty<float>()).All(float.IsFinite);
}
