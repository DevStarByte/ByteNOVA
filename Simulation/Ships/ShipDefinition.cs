using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Text.Json;
using ByteNOVA.Simulation.Flight;

namespace ByteNOVA.Simulation.Ships;

/// <summary>A ship model: hull, flight-assist tuning and the components fitted to it. Loaded from Data/Ships/*.json.</summary>
public sealed class ShipDefinition
{
    public string Id { get; set; } = "";
    public string Manufacturer { get; set; } = "";
    public string Model { get; set; } = "";
    public string Classification { get; set; } = "";
    public HullDefinition Hull { get; set; } = new();
    public float PropellantCapacityKg { get; set; }
    /// <summary>Artificial deck gravity felt by crew inside, m/s² (TD-056; 0 = weightless).</summary>
    public float InteriorGravity { get; set; } = 9.81f;
    /// <summary>CO₂ in the hand extinguisher aboard, kg (0: none).</summary>
    public float ExtinguisherAgentKg { get; set; }
    public FlightAssistTuning Assist { get; set; } = new();
    /// <summary>Distance ahead of the nose where all fixed guns' fire lines cross, m.</summary>
    public float WeaponConvergenceM { get; set; } = 600f;
    public List<ComponentMount> Components { get; set; } = new();
    /// <summary>Pressurised crew compartment, or null for an unpressurised hull.</summary>
    public CabinDefinition? Cabin { get; set; }

    public sealed class CabinDefinition
    {
        public float VolumeM3 { get; set; }
        /// <summary>Walkable interior box [x, y, z] (ship frame): breaches are reachable on its surface.</summary>
        public float[] Min { get; set; } = { 0f, 0f, 0f };
        public float[] Max { get; set; } = { 0f, 0f, 0f };
        public Vector3 MinV => new(Min[0], Min[1], Min[2]);
        public Vector3 MaxV => new(Max[0], Max[1], Max[2]);
        /// <summary>Pressure compartments (TD-070); none = the whole cabin is one.</summary>
        public List<ZoneDefinition>? Zones { get; set; }
        public List<DoorDefinition> Doors { get; set; } = new();
        /// <summary>Airlock chambers that cycle (TD-086); none = the hatch costs no air (TD-043).</summary>
        public List<AirlockDefinition> Airlocks { get; set; } = new();
    }

    public sealed class ZoneDefinition
    {
        public string Id { get; set; } = "";
        public string Name { get; set; } = "";
        public float VolumeM3 { get; set; }
        public float[] Min { get; set; } = { 0f, 0f, 0f };
        public float[] Max { get; set; } = { 0f, 0f, 0f };
        public Vector3 MinV => new(Min[0], Min[1], Min[2]);
        public Vector3 MaxV => new(Max[0], Max[1], Max[2]);
    }

    /// <summary>A pressure door between two zones.</summary>
    public sealed class DoorDefinition
    {
        public string Id { get; set; } = "";
        /// <summary>The two zone ids it joins.</summary>
        public string[] Zones { get; set; } = Array.Empty<string>();
        /// <summary>Clear opening, m².</summary>
        public float AreaM2 { get; set; }
        public float OpenS { get; set; } = 1.2f;
        public bool AutoClose { get; set; }
        /// <summary>Open when the ship is new.</summary>
        public bool Open { get; set; } = true;
    }
    /// <summary>Ship-local boxes that route hits to the components inside them.</summary>
    public List<HullSection> HullSections { get; set; } = new();

    public sealed class ComponentMount
    {
        public string Slot { get; set; } = "";
        public string Component { get; set; } = "";
        /// <summary>Ship-local mount point [x, y, z] (muzzle for weapons, damage locus for everything else).</summary>
        public float[] Position { get; set; } = { 0f, 0f, 0f };
        /// <summary>Weapons only: slot of the hardpoint the weapon is fitted to.</summary>
        public string? Hardpoint { get; set; }
        /// <summary>Weapons only: fire group (1 or 2) the trigger selects with the group key.</summary>
        public int Group { get; set; } = 1;

        public Vector3 LocalPosition => new(Position[0], Position[1], Position[2]);
    }

    public sealed class HullSection
    {
        public string Name { get; set; } = "";
        public float[] Min { get; set; } = { 0f, 0f, 0f };
        public float[] Max { get; set; } = { 0f, 0f, 0f };
        public List<string> Slots { get; set; } = new();
        /// <summary>Part of the pressure hull: hull damage here opens breaches into the cabin.</summary>
        public bool Pressurized { get; set; }

        public Vector3 MinV => new(Min[0], Min[1], Min[2]);
        public Vector3 MaxV => new(Max[0], Max[1], Max[2]);
        public float DistanceTo(Vector3 p) => Vector3.Distance(p, Vector3.Clamp(p, MinV, MaxV));
    }

    /// <summary>Principal moments of inertia (pitch=X, yaw=Y, roll=Z) of a uniform box with the hull's dimensions.</summary>
    public Vector3 InertiaFor(float mass)
    {
        // shortcut: uniform-box approximation; replace with per-component mass distribution when layouts matter.
        float w2 = Hull.Width * Hull.Width, h2 = Hull.Height * Hull.Height, l2 = Hull.Length * Hull.Length;
        return mass / 12f * new Vector3(h2 + l2, w2 + l2, w2 + h2);
    }

    public static ShipDefinition FromJson(string json, string source)
    {
        var def = JsonSerializer.Deserialize<ShipDefinition>(json, DataJson.Options)
                  ?? throw new InvalidOperationException($"{source}: empty ship definition");
        def.Validate(source);
        return def;
    }

    void Validate(string source)
    {
        var c = new Check(source);
        c.Positive(Hull.StructureMassKg, "hull.structureMassKg");
        c.Positive(Hull.Integrity, "hull.integrity");
        c.Positive(Hull.Width, "hull.width"); c.Positive(Hull.Height, "hull.height"); c.Positive(Hull.Length, "hull.length");
        c.Positive(Hull.HeatCapacityJPerK, "hull.heatCapacityJPerK");
        c.Positive(Hull.MaxTemperatureK, "hull.maxTemperatureK");
        c.NonNegative(Hull.OverheatDamagePerKelvinSecond, "hull.overheatDamagePerKelvinSecond");
        c.Positive(Hull.Signature, "hull.signature");
        c.Positive(PropellantCapacityKg, "propellantCapacityKg");
        c.NonNegative(InteriorGravity, "interiorGravity");
        c.NonNegative(ExtinguisherAgentKg, "extinguisherAgentKg");
        c.Positive(WeaponConvergenceM, "weaponConvergenceM");
        c.Positive(Assist.MaxForwardSpeed, "assist.maxForwardSpeed"); c.Positive(Assist.MaxReverseSpeed, "assist.maxReverseSpeed");
        c.Positive(Assist.MaxLateralSpeed, "assist.maxLateralSpeed"); c.Positive(Assist.MaxVerticalSpeed, "assist.maxVerticalSpeed");
        c.Positive(Assist.MaxPitchRateDeg, "assist.maxPitchRateDeg"); c.Positive(Assist.MaxYawRateDeg, "assist.maxYawRateDeg");
        c.Positive(Assist.MaxRollRateDeg, "assist.maxRollRateDeg");
        c.Positive(Assist.LinearGain, "assist.linearGain"); c.Positive(Assist.AngularGain, "assist.angularGain");
        if (Components.Any(m => string.IsNullOrWhiteSpace(m.Slot) || string.IsNullOrWhiteSpace(m.Component)))
            throw new InvalidOperationException($"{source}: every component mount needs 'slot' and 'component'");
        if (Components.Select(m => m.Slot).Distinct().Count() != Components.Count)
            throw new InvalidOperationException($"{source}: duplicate component slot");
        if (Components.Any(m => m.Position is not { Length: 3 } || m.Position.Any(v => !float.IsFinite(v))))
            throw new InvalidOperationException($"{source}: component 'position' must be [x, y, z]");
        if (Cabin != null)
        {
            c.Positive(Cabin.VolumeM3, "cabin.volumeM3");
            if (Cabin.Min is not { Length: 3 } || Cabin.Max is not { Length: 3 } || Cabin.Min.Zip(Cabin.Max).Any(p => !(p.First < p.Second)))
                throw new InvalidOperationException($"{source}: cabin needs min < max as [x, y, z]");
            var zoneIds = new HashSet<string>();
            foreach (var zone in Cabin.Zones ?? new())
            {
                c.Positive(zone.VolumeM3, $"cabin zone '{zone.Id}' volumeM3");
                if (string.IsNullOrWhiteSpace(zone.Id) || !zoneIds.Add(zone.Id))
                    throw new InvalidOperationException($"{source}: every cabin zone needs a unique 'id'");
                if (zone.Min is not { Length: 3 } || zone.Max is not { Length: 3 } || zone.Min.Zip(zone.Max).Any(p => !(p.First < p.Second)))
                    throw new InvalidOperationException($"{source}: cabin zone '{zone.Id}' needs min < max as [x, y, z]");
            }
            foreach (var door in Cabin.Doors)
            {
                c.Positive(door.AreaM2, $"cabin door '{door.Id}' areaM2");
                c.Positive(door.OpenS, $"cabin door '{door.Id}' openS");
                if (door.Zones is not { Length: 2 } || door.Zones[0] == door.Zones[1] || !door.Zones.All(zoneIds.Contains))
                    throw new InvalidOperationException($"{source}: cabin door '{door.Id}' must join two different listed zones");
            }
            foreach (var airlock in Cabin.Airlocks)
            {
                c.Positive(airlock.PumpKgPerS, $"airlock '{airlock.Id}' pumpKgPerS");
                c.Positive(airlock.RepressKgPerS, $"airlock '{airlock.Id}' repressKgPerS");
                c.Positive(airlock.VentBelowPa, $"airlock '{airlock.Id}' ventBelowPa");
                if (!zoneIds.Contains(airlock.Zone) || Cabin.Doors.FirstOrDefault(d => d.Id == airlock.InnerDoor) is not { } inner || !inner.Zones.Contains(airlock.Zone))
                    throw new InvalidOperationException($"{source}: airlock '{airlock.Id}' needs a listed zone and an inner door into it");
            }
        }
        else if (HullSections.Any(s => s.Pressurized))
            throw new InvalidOperationException($"{source}: pressurized hull sections need a 'cabin'");
        var slots = Components.Select(m => m.Slot).ToHashSet();
        foreach (var section in HullSections)
        {
            if (section.Min is not { Length: 3 } || section.Max is not { Length: 3 } || section.Min.Zip(section.Max).Any(p => !(p.First < p.Second)))
                throw new InvalidOperationException($"{source}: hull section '{section.Name}' needs min < max as [x, y, z]");
            if (section.Slots.FirstOrDefault(s => !slots.Contains(s)) is { } unknown)
                throw new InvalidOperationException($"{source}: hull section '{section.Name}' references unknown slot '{unknown}'");
        }
    }
}

public sealed class HullDefinition
{
    public float StructureMassKg { get; set; }
    public float Integrity { get; set; }
    public float Width { get; set; }
    public float Height { get; set; }
    public float Length { get; set; }
    /// <summary>Lumped heat capacity of the ship, J/K.</summary>
    public float HeatCapacityJPerK { get; set; }
    public float MaxTemperatureK { get; set; }
    /// <summary>Integrity every component loses per second per kelvin above <see cref="MaxTemperatureK"/>.</summary>
    public float OverheatDamagePerKelvinSecond { get; set; }
    /// <summary>Sensor signature multiplier: detection range against this hull = sensor range × signature.</summary>
    public float Signature { get; set; } = 1f;
}
