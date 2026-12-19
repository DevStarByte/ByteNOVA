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
    /// <summary>Deck "down" pull felt by crew walking inside, m/s² (0 = weightless). See TD-013.</summary>
    public float InteriorGravity { get; set; } = 9.81f;
    public FlightAssistTuning Assist { get; set; } = new();
    public List<ComponentMount> Components { get; set; } = new();

    public sealed class ComponentMount
    {
        public string Slot { get; set; } = "";
        public string Component { get; set; } = "";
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
        c.Positive(PropellantCapacityKg, "propellantCapacityKg");
        c.NonNegative(InteriorGravity, "interiorGravity");
        c.Positive(Assist.MaxForwardSpeed, "assist.maxForwardSpeed"); c.Positive(Assist.MaxReverseSpeed, "assist.maxReverseSpeed");
        c.Positive(Assist.MaxLateralSpeed, "assist.maxLateralSpeed"); c.Positive(Assist.MaxVerticalSpeed, "assist.maxVerticalSpeed");
        c.Positive(Assist.MaxPitchRateDeg, "assist.maxPitchRateDeg"); c.Positive(Assist.MaxYawRateDeg, "assist.maxYawRateDeg");
        c.Positive(Assist.MaxRollRateDeg, "assist.maxRollRateDeg");
        c.Positive(Assist.LinearGain, "assist.linearGain"); c.Positive(Assist.AngularGain, "assist.angularGain");
        if (Components.Any(m => string.IsNullOrWhiteSpace(m.Slot) || string.IsNullOrWhiteSpace(m.Component)))
            throw new InvalidOperationException($"{source}: every component mount needs 'slot' and 'component'");
        if (Components.Select(m => m.Slot).Distinct().Count() != Components.Count)
            throw new InvalidOperationException($"{source}: duplicate component slot");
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
}
