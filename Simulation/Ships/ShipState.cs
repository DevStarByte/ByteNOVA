using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using ByteNOVA.Simulation.Flight;

namespace ByteNOVA.Simulation.Ships;

/// <summary>
/// Authoritative simulation state of one ship: components, hull, shields, propellant, power and heat.
/// <see cref="Step"/> runs one tick: component capability → flight control → power → heat → damage.
/// Engine-free; the Godot ShipController only feeds kinematics in and applies the returned force/torque.
/// </summary>
public sealed class ShipState
{
    public const float StartTemperatureK = 293f;

    public ShipDefinition Definition { get; }
    public IReadOnlyList<ComponentState> Components { get; }
    public float HullIntegrity { get; private set; }
    public float ShieldCharge { get; private set; }
    public float Propellant { get; private set; }
    public float DryMass { get; }
    public float Mass => DryMass + Propellant;
    public PowerBus Power { get; } = new();
    public ThermalModel Thermal { get; }
    public FlightLimits Limits { get; private set; }
    public FlightOutput LastOutput { get; private set; }
    public bool Destroyed => HullIntegrity <= 0f;

    readonly FlightLimits _nominal; // undamaged, fully powered

    public ShipState(ShipDefinition definition, ComponentCatalog catalog)
    {
        Definition = definition;
        Components = definition.Components.Select(m => new ComponentState(catalog.Get(m.Component), m.Slot)).ToList();
        if (!Components.Any(c => c.Definition is EngineDefinition) || !Components.Any(c => c.Definition is RcsDefinition) ||
            !Components.Any(c => c.Definition is ReactorDefinition))
            throw new InvalidOperationException($"Ship '{definition.Id}' needs at least one reactor, engine and RCS component");

        HullIntegrity = definition.Hull.Integrity;
        Propellant = definition.PropellantCapacityKg;
        DryMass = definition.Hull.StructureMassKg + Components.Sum(c => c.Definition.MassKg);
        Thermal = new ThermalModel(definition.Hull.HeatCapacityJPerK, StartTemperatureK);
        _nominal = ComputeLimits(powerSatisfaction: 1f, damaged: false);
        ShieldCharge = ShieldCapacity;
        Limits = _nominal;
    }

    public float ShieldCapacity => Sum<ShieldDefinition>((s, c) => s.Capacity * c.Efficiency);
    public float SensorRange => Sum<SensorDefinition>((s, c) => s.RangeM * c.Efficiency) * Power.Satisfaction;
    public float HullHealth => HullIntegrity / Definition.Hull.Integrity;

    /// <summary>One simulation tick. Velocities are in the ship frame.</summary>
    public FlightOutput Step(in FlightCommand command, bool assist, Vector3 localVelocity, Vector3 localAngularVelocity, float dt)
    {
        if (Destroyed || !(dt > 0f) || !float.IsFinite(dt)) return LastOutput = default;

        // 1. What propulsion can deliver now. Uses last tick's power satisfaction (one-tick lag between demand and supply).
        Limits = ComputeLimits(Power.Satisfaction, damaged: true);
        var flight = new FlightState(localVelocity, localAngularVelocity, Mass, Definition.InertiaFor(Mass), Propellant);
        var output = FlightComputer.Step(Limits, Definition.Assist, flight, command, assist, dt);
        Propellant = MathF.Max(0f, Propellant - output.PropellantUsed);
        LastOutput = output;

        // 2. Load of the propulsion relative to its rating.
        var f = output.Force;
        var t = output.Torque;
        float mainLoad = MathF.Max(0f, -f.Z) / _nominal.Forward;
        // shortcut: RCS load = sum of per-axis fractions (thrusters fire independently); per-thruster model comes with thruster damage.
        float rcsLoad = MathF.Min(1f, MathF.Abs(f.X) / _nominal.Lateral + MathF.Abs(f.Y) / _nominal.Vertical + MathF.Max(0f, f.Z) / _nominal.Reverse
                                      + MathF.Abs(t.X) / _nominal.Torque.X + MathF.Abs(t.Y) / _nominal.Torque.Y + MathF.Abs(t.Z) / _nominal.Torque.Z);

        // 3. Power: demand from consumers, supply from reactors.
        float demand = 0f, driveHeat = 0f, supply = 0f, reactorIdleHeat = 0f, reactorEfficiency = 1f;
        bool shieldsCharging = ShieldCharge < ShieldCapacity;
        foreach (var c in Components)
        {
            if (c.Destroyed) continue;
            switch (c.Definition)
            {
                case ReactorDefinition r:
                    supply += r.OutputW * c.Efficiency;
                    reactorIdleHeat += r.IdleHeatW;
                    reactorEfficiency = r.ConversionEfficiency; // shortcut: one conversion efficiency for all reactors
                    break;
                case EngineDefinition e:
                    demand += e.PowerDrawW * mainLoad;
                    driveHeat += e.DriveHeatW * mainLoad;
                    break;
                case RcsDefinition r:
                    demand += r.PowerDrawW * rcsLoad;
                    driveHeat += r.DriveHeatW * rcsLoad;
                    break;
                case ShieldDefinition s:
                    demand += s.PowerDrawW * (shieldsCharging ? 1f : 0.1f); // full shields only need upkeep
                    break;
                default:
                    demand += c.Definition.PowerDrawW;
                    break;
            }
        }
        Power.Resolve(supply, demand);

        // 4. Shields recharge with whatever power they got.
        float regen = Sum<ShieldDefinition>((s, c) => s.RegenPerSecond * c.Efficiency) * Power.Satisfaction;
        ShieldCharge = MathF.Min(ShieldCapacity, ShieldCharge + regen * dt);

        // 5. Heat: every delivered watt becomes heat, plus reactor waste, standby and drive heat; radiators reject ∝ T⁴.
        float delivered = Power.Delivered;
        float heatIn = delivered + delivered * (1f / reactorEfficiency - 1f) + reactorIdleHeat + driveHeat;
        float temperature = Thermal.Temperature;
        float heatOut = Sum<RadiatorDefinition>((r, c) =>
        {
            float ratio = temperature / r.ReferenceTemperatureK;
            return r.RejectionW * c.Efficiency * ratio * ratio * ratio * ratio;
        });
        Thermal.Step(heatIn, heatOut, dt);

        // 6. Overheating damages everything aboard.
        float excess = Thermal.Temperature - Definition.Hull.MaxTemperatureK;
        if (excess > 0f)
            foreach (var c in Components) c.Damage(Definition.Hull.OverheatDamagePerKelvinSecond * excess * dt);

        return output;
    }

    /// <summary>Incoming damage: shields absorb first, the rest hits the hull and (if given) the component at the impact point.</summary>
    public void ApplyDamage(float amount, ComponentState? component = null)
    {
        if (amount <= 0f) return;
        float absorbed = MathF.Min(ShieldCharge, amount);
        ShieldCharge -= absorbed;
        float rest = amount - absorbed;
        if (rest <= 0f) return;
        HullIntegrity = MathF.Max(0f, HullIntegrity - rest);
        component?.Damage(rest);
    }

    public void RepairAll()
    {
        foreach (var c in Components) c.Repair(c.Definition.Integrity);
        HullIntegrity = Definition.Hull.Integrity;
    }

    FlightLimits ComputeLimits(float powerSatisfaction, bool damaged)
    {
        float fwd = 0f, rev = 0f, lat = 0f, vert = 0f;
        var torque = Vector3.Zero;
        float mainIsp = 0f, rcsIsp = 0f;
        foreach (var c in Components)
        {
            float k = (damaged ? c.Efficiency : 1f) * powerSatisfaction;
            switch (c.Definition)
            {
                case EngineDefinition e:
                    fwd += e.ThrustN * k;
                    mainIsp = mainIsp > 0f ? mainIsp : e.IspS; // shortcut: first engine's Isp; thrust-weight it when ships mix engines
                    break;
                case RcsDefinition r:
                    rev += r.ReverseN * k; lat += r.LateralN * k; vert += r.VerticalN * k;
                    torque += new Vector3(r.PitchNm, r.YawNm, r.RollNm) * k;
                    rcsIsp = rcsIsp > 0f ? rcsIsp : r.IspS;
                    break;
            }
        }
        return new FlightLimits(fwd, rev, lat, vert, torque, mainIsp, rcsIsp, Definition.Hull.Length * 0.5f);
    }

    float Sum<T>(Func<T, ComponentState, float> value) where T : ComponentDefinition
    {
        float sum = 0f;
        foreach (var c in Components)
            if (c.Definition is T def) sum += value(def, c);
        return sum;
    }
}
