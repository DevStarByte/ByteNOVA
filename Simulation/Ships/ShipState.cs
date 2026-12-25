using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using ByteNOVA.Simulation.Combat;
using ByteNOVA.Simulation.Flight;

namespace ByteNOVA.Simulation.Ships;

/// <summary>
/// Authoritative simulation state of one ship: components, hull, shields, propellant, power, heat, capacitor, weapons, sensors.
/// <see cref="Step"/> runs one tick: component capability → flight control → prioritised power → shields/capacitor → heat → damage.
/// Engine-free; the Godot ShipController only feeds kinematics in and applies the returned force/torque.
/// </summary>
public sealed class ShipState
{
    public const float StartTemperatureK = 293f;

    public ShipDefinition Definition { get; }
    public IReadOnlyList<ComponentState> Components { get; }
    public IReadOnlyList<WeaponState> Weapons { get; }
    public IReadOnlyList<MissileRackState> MissileRacks { get; }
    public IReadOnlyList<CountermeasureState> Countermeasures { get; }
    /// <summary>Turrets and their gunners' aim (TD-086).</summary>
    public IReadOnlyList<TurretState> Turrets { get; }
    /// <summary>Airlock chambers that cycle (TD-086).</summary>
    public IReadOnlyList<AirlockCycle> Airlocks { get; } = Array.Empty<AirlockCycle>();
    /// <summary>The ship's long-range drive, if fitted.</summary>
    public LongRangeDrive? Drive { get; }
    public float HullIntegrity { get; private set; }
    public float ShieldCharge { get; private set; }
    public float CapacitorCharge { get; private set; }
    public float Propellant { get; private set; }
    public float DryMass { get; }
    public float Mass => DryMass + Propellant + Cargo.MassKg;
    /// <summary>The ship's hold (volume from its cargo racks).</summary>
    public Economy.CargoHold Cargo { get; }
    public PowerBus Power { get; } = new();
    public ThermalModel Thermal { get; }
    public SensorPicture Sensors { get; }
    public ShipEventLog Events { get; } = new();
    /// <summary>Cabin air, or null for an unpressurised ship.</summary>
    public CabinAtmosphere? Atmosphere { get; }
    /// <summary>Fires aboard (TD-072); null without a pressurised cabin (nothing to burn in).</summary>
    public ShipFires? Fires { get; }
    public float ExtinguisherAgentKg { get; private set; }
    /// <summary>World-space position of the ship's origin (added with save v2).</summary>
    public Vector3 Position { get; set; }
    /// <summary>World-space orientation of the ship (added with save v2).</summary>
    public Quaternion Rotation { get; set; } = Quaternion.Identity;
    /// <summary>World-space linear velocity (added with save v2).</summary>
    public Vector3 LinearVelocity { get; set; }
    /// <summary>World-space angular velocity in radians per second (added with save v2).</summary>
    public Vector3 AngularVelocity { get; set; }

    /// <summary>One hit taking this share of a powered component's integrity sets it alight (shorted, arcing).</summary>
    public const float HeavyHitFraction = 0.3f;
    /// <summary>Overheat beyond the hull limit, integrated (K·s), that sets the weakest powered component alight.</summary>
    public const float OverheatIgnitionKs = 300f;
    /// <summary>A damaged powered component (below <see cref="FaultHealth"/>) under brownout this long faults and catches fire, s.</summary>
    public const float FaultIgnitionS = 30f;
    public const float FaultHealth = 0.75f;
    public const float ExtinguisherSprayKgPerS = 0.5f;
    float _overheatExposure;
    readonly Dictionary<ComponentState, float> _faultExposure = new();
    /// <summary>True while the power bus sheds load or propulsion is throttled for lack of power.</summary>
    public bool Brownout { get; private set; }
    public FlightLimits Limits { get; private set; }
    public FlightOutput LastOutput { get; private set; }
    public bool Destroyed => HullIntegrity <= 0f;
    /// <summary>Pilot's power distribution choice (applies when demand exceeds supply).</summary>
    readonly PowerTier[] _powerOrder = PowerBus.ServeOrder(Ships.PowerMode.Balanced).ToArray();
    /// <summary>The pilot's power priorities: the order the bus serves the tiers in, Essential always first (TD-068).</summary>
    public ReadOnlySpan<PowerTier> PowerOrder => _powerOrder;

    public void SetPowerOrder(ReadOnlySpan<PowerTier> order)
    {
        if (!PowerBus.IsServeOrder(order)) throw new ArgumentException("Power serve order must list every tier once, Essential first", nameof(order));
        order.CopyTo(_powerOrder);
    }

    /// <summary>Puts a tier first among the pilot-set ones (Essential stays ahead of everything), the rest keep their order.</summary>
    public void PrioritisePower(PowerTier tier)
    {
        int i = Array.IndexOf(_powerOrder, tier);
        if (i <= 1) return;
        Array.Copy(_powerOrder, 1, _powerOrder, 2, i - 1);
        _powerOrder[1] = tier;
    }

    /// <summary>The preset the current order matches (null: a custom order); setting one applies its order (keys 1/2/3).</summary>
    public PowerMode? PowerMode
    {
        get
        {
            foreach (var mode in Enum.GetValues<Ships.PowerMode>())
                if (PowerBus.ServeOrder(mode).SequenceEqual(_powerOrder)) return mode;
            return null;
        }
        set { if (value is { } mode) SetPowerOrder(PowerBus.ServeOrder(mode)); }
    }
    /// <summary>Operating mode: Flight (weapons live), Nav (weapons safe, drive spools), Scan (weapons safe, sensors at full gain).</summary>
    public ShipMode Mode { get; private set; } = ShipMode.Flight;

    /// <summary>The pilot holds the trigger (it cuts only in Mining mode, TD-073).</summary>
    public bool MiningLaserOn { get; set; }
    public MiningLaserDefinition? MiningLaser => Components.FirstOrDefault(c => c.Definition is MiningLaserDefinition)?.Definition as MiningLaserDefinition;
    /// <summary>Beam power leaving the ship last tick, W.</summary>
    public float LaserBeamW { get; private set; }
    /// <summary>Rock the beam can free per second right now, kg/s (0 when off).</summary>
    public float LaserCutKgPerS { get; private set; }

    readonly FlightLimits _nominal; // undamaged, fully powered
    readonly float _propulsionMaxDraw; // engines + RCS at full load
    readonly Dictionary<string, Vector3> _mountPositions;
    readonly float[] _tierDemand = new float[PowerBus.TierCount];
    float _pendingHeatJ;            // weapon heat since the last tick

    public ShipState(ShipDefinition definition, ComponentCatalog catalog)
    {
        Definition = definition;
        Sensors = new SensorPicture(Events);
        var components = definition.Components.Select(m => new ComponentState(catalog.Get(m.Component), m.Slot)).ToList();
        Components = components;
        if (!components.Any(c => c.Definition is EngineDefinition) || !components.Any(c => c.Definition is RcsDefinition) ||
            !components.Any(c => c.Definition is ReactorDefinition))
            throw new InvalidOperationException($"Ship '{definition.Id}' needs at least one reactor, engine and RCS component");

        _mountPositions = definition.Components.ToDictionary(m => m.Slot, m => m.LocalPosition);
        Weapons = BuildWeapons(definition, components);
        Turrets = components.Where(c => c.Definition is TurretDefinition).Select(c => new TurretState(c, _mountPositions[c.Slot])).ToList();
        foreach (var w in Weapons) w.Turret = Turrets.FirstOrDefault(t => t.Component == w.Hardpoint);
        MissileRacks = components.Where(c => c.Definition is MissileRackDefinition).Select(c => new MissileRackState(c, _mountPositions[c.Slot])).ToList();
        Countermeasures = components.Where(c => c.Definition is CountermeasureDefinition).Select(c => new CountermeasureState(c, _mountPositions[c.Slot])).ToList();
        if (components.FirstOrDefault(c => c.Definition is LongRangeDriveDefinition) is { } drive) Drive = new LongRangeDrive(drive);

        HullIntegrity = definition.Hull.Integrity;
        Propellant = definition.PropellantCapacityKg;
        DryMass = definition.Hull.StructureMassKg + components.Sum(c => c.Definition.MassKg);
        Cargo = new Economy.CargoHold(components.Sum(c => c.Definition is CargoDefinition cargo ? cargo.CapacityM3 : 0f));
        Thermal = new ThermalModel(definition.Hull.HeatCapacityJPerK, StartTemperatureK);
        _nominal = ComputeLimits(powerFraction: 1f, damaged: false);
        _propulsionMaxDraw = components.Where(c => c.Definition is EngineDefinition or RcsDefinition).Sum(c => c.Definition.PowerDrawW);
        Power.Resolve(components.Sum(c => c.Definition is ReactorDefinition r ? r.OutputW : 0f), ReadOnlySpan<float>.Empty);
        ShieldCharge = ShieldCapacity;
        CapacitorCharge = CapacitorCapacity;
        Limits = _nominal;
        if (definition.Cabin is { } cabin)
            Atmosphere = CabinAtmosphere.From(cabin, Sum<LifeSupportDefinition>((l, _) => l.AirReserveKg));
        if (Atmosphere is { } air)
            Fires = new ShipFires(components.Where(c => SectionAt(_mountPositions[c.Slot]) is { Pressurized: true }).Select(c =>
            {
                var mount = _mountPositions[c.Slot];
                var zone = air.ZoneAt(mount);
                return new ShipFires.Fuel(c, zone, mount, Vector3.Clamp(mount, zone.Min, zone.Max));
            }).ToList());
        ExtinguisherAgentKg = definition.ExtinguisherAgentKg;
        if (Atmosphere != null && definition.Cabin is { Airlocks.Count: > 0 } withLocks)
            Airlocks = withLocks.Airlocks.Select(a => new AirlockCycle(a, Atmosphere)).ToList();
    }

    bool LaserFiring => MiningLaserOn && Mode == ShipMode.Mining && !Destroyed;

    static bool Powered(ComponentState c) => !c.Destroyed && c.Definition.PowerDrawW > 0f;

    /// <summary>Sprays the hand extinguisher at a fire for <paramref name="dt"/> seconds. Returns true if the fire went out.</summary>
    public bool SprayExtinguisher(ShipFire fire, float dt)
    {
        if (Fires == null || !(dt > 0f) || !float.IsFinite(dt) || ExtinguisherAgentKg <= 0f) return false;
        float kg = MathF.Min(ExtinguisherAgentKg, ExtinguisherSprayKgPerS * dt);
        ExtinguisherAgentKg -= kg;
        return Fires.Spray(fire, kg);
    }

    /// <summary>Breach opened per hit point of hull damage in a pressurised section, m² (a 12-damage round ≈ 2.4 cm²).</summary>
    public const float BreachAreaPerDamage = 2e-5f;
    /// <summary>Hull damage below this per hit only dents the pressure hull.</summary>
    public const float MinBreachDamage = 5f;

    public float ShieldCapacity => Sum<ShieldDefinition>((s, c) => s.Capacity * c.Efficiency);
    public float CapacitorCapacity => Sum<CapacitorDefinition>((d, c) => d.CapacityJ * c.Efficiency);
    public float SensorRange => Sum<SensorDefinition>((s, c) => s.RangeM * c.Efficiency) * Power.TierSatisfaction(PowerTier.Systems)
                                * (Mode == ShipMode.Scan ? Sensor?.ScanRangeFactor ?? 1f : 1f);
    /// <summary>How visible this ship is to other sensors (hull signature, louder while scanning).</summary>
    public float Signature => Definition.Hull.Signature * (Mode == ShipMode.Scan ? Sensor?.ScanSignatureFactor ?? 1f : 1f);

    /// <summary>Switches operating mode. Refused while the long-range drive is spooling or cruising.</summary>
    public bool SetMode(ShipMode mode)
    {
        if (mode == Mode) return true;
        if (Drive is { State: not LongRangeDrive.DriveState.Idle }) return false;
        Mode = mode;
        Drive?.ResetCharge();
        return true;
    }

    /// <summary>Engages the long-range drive toward a point this far away. Only in Nav mode.</summary>
    public bool EngageDrive(double distanceM) => Mode == ShipMode.Nav && Drive?.Engage(distanceM) == true;
    public float HullHealth => HullIntegrity / Definition.Hull.Integrity;
    /// <summary>
    /// Deck gravity the crew feel now, m/s² (TD-083): the plating runs on the Essential bus, so it fades with that tier's
    /// supply and is gone in a dead or destroyed ship (weightless).
    /// </summary>
    public float InteriorGravity => Destroyed || Power.Supply <= 0f ? 0f : Definition.InteriorGravity * Power.TierSatisfaction(PowerTier.Essential);
    public Vector3 MountPosition(string slot) => _mountPositions[slot];
    SensorDefinition? Sensor => Components.FirstOrDefault(c => c.Definition is SensorDefinition && !c.Destroyed)?.Definition as SensorDefinition;

    /// <summary>One simulation tick. Velocities are in the ship frame.</summary>
    public FlightOutput Step(in FlightCommand command, bool assist, Vector3 localVelocity, Vector3 localAngularVelocity, float dt)
    {
        if (Destroyed || !(dt > 0f) || !float.IsFinite(dt)) return LastOutput = default;

        // 1. What propulsion can deliver now: sized from the power left for the propulsion tier last tick (one-tick lag).
        //    Using availability, not the tier's own satisfaction, avoids a thrust → demand → shortfall → no-thrust oscillation.
        // shortcut: conservative, assumes engines and RCS may all run flat out at once.
        float propulsionPower = _propulsionMaxDraw <= 0f ? 1f : MathF.Min(1f, Power.TierAvailable(PowerTier.Propulsion) / _propulsionMaxDraw);
        Limits = ComputeLimits(propulsionPower, damaged: true);
        bool throttled = propulsionPower < 0.999f;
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

        // 3. Power: demand per priority tier, supply from reactors.
        Array.Clear(_tierDemand);
        float driveHeat = 0f, supply = 0f, reactorIdleHeat = 0f, reactorEfficiency = 1f;
        bool shieldsCharging = ShieldCharge < ShieldCapacity;
        bool capacitorCharging = Mode == ShipMode.Flight && CapacitorCharge < CapacitorCapacity; // weapons safed: no recharge draw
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
                    _tierDemand[(int)PowerTier.Propulsion] += e.PowerDrawW * mainLoad;
                    driveHeat += e.DriveHeatW * mainLoad;
                    break;
                case RcsDefinition r:
                    _tierDemand[(int)PowerTier.Propulsion] += r.PowerDrawW * rcsLoad;
                    driveHeat += r.DriveHeatW * rcsLoad;
                    break;
                case ShieldDefinition s:
                    _tierDemand[(int)PowerTier.Shields] += s.PowerDrawW * (shieldsCharging ? 1f : 0.1f); // full shields only need upkeep
                    break;
                case CapacitorDefinition cap:
                    _tierDemand[(int)PowerTier.Systems] += capacitorCharging ? cap.PowerDrawW : 0f;
                    break;
                case MiningLaserDefinition:
                    _tierDemand[(int)PowerTier.Systems] += LaserFiring ? c.Definition.PowerDrawW : 0f;
                    break;
                case SensorDefinition or WeaponDefinition or TurretDefinition:
                    _tierDemand[(int)PowerTier.Systems] += c.Definition.PowerDrawW;
                    break;
                default:
                    _tierDemand[(int)PowerTier.Essential] += c.Definition.PowerDrawW;
                    break;
            }
        }
        Power.Resolve(supply, _tierDemand, _powerOrder);
        bool brownout = throttled || Power.Satisfaction < 0.999f;
        if (brownout != Brownout) Events.Add(new ShipEvent(brownout ? ShipEventKind.BrownoutStarted : ShipEventKind.BrownoutEnded));
        Brownout = brownout;

        // 4. Shields and capacitor charge with whatever power their tier got.
        float regen = Sum<ShieldDefinition>((s, c) => s.RegenPerSecond * c.Efficiency) * Power.TierSatisfaction(PowerTier.Shields);
        ShieldCharge = MathF.Min(ShieldCapacity, ShieldCharge + regen * dt);
        float charge = capacitorCharging ? Sum<CapacitorDefinition>((d, c) => c.Destroyed ? 0f : d.PowerDrawW) * Power.TierSatisfaction(PowerTier.Systems) : 0f;
        if (Mode == ShipMode.Nav) Drive?.Precharge(dt);
        CapacitorCharge = MathF.Min(CapacitorCapacity, CapacitorCharge + charge * dt);
        foreach (var w in Weapons) w.Cooldown = MathF.Max(0f, w.Cooldown - dt);
        foreach (var r in MissileRacks) r.Cooldown = MathF.Max(0f, r.Cooldown - dt);
        foreach (var c in Countermeasures) c.Cooldown = MathF.Max(0f, c.Cooldown - dt);
        foreach (var turret in Turrets) turret.Step(dt, Power.TierSatisfaction(PowerTier.Systems));

        // 4b. Mining laser: what its tier delivered, times its health, leaves as the beam.
        LaserBeamW = 0f; LaserCutKgPerS = 0f;
        if (LaserFiring)
            foreach (var c in Components)
                if (!c.Destroyed && c.Definition is MiningLaserDefinition laser)
                {
                    float beam = laser.PowerDrawW * Power.TierSatisfaction(PowerTier.Systems) * laser.BeamEfficiency * c.Efficiency;
                    LaserBeamW += beam;
                    LaserCutKgPerS += beam / laser.SpecificEnergyJPerKg;
                }

        // 5. Heat: every delivered watt becomes heat, plus reactor waste, standby, drive, weapon heat and fires; radiators reject ∝ T⁴.
        float delivered = Power.Delivered;
        float fireHeat = Fires?.Step(dt) ?? 0f;
        float heatIn = delivered - LaserBeamW + delivered * (1f / reactorEfficiency - 1f) + reactorIdleHeat + driveHeat + _pendingHeatJ / dt + fireHeat; // the beam's energy leaves the ship
        _pendingHeatJ = 0f;
        float temperature = Thermal.Temperature;
        float heatOut = Sum<RadiatorDefinition>((r, c) =>
        {
            float ratio = temperature / r.ReferenceTemperatureK;
            return r.RejectionW * c.Efficiency * ratio * ratio * ratio * ratio;
        });
        Thermal.Step(heatIn, heatOut, dt);
        Atmosphere?.Step(dt, Sum<LifeSupportDefinition>((l, c) => l.FlowKgPerS * c.Efficiency) * Power.TierSatisfaction(PowerTier.Essential));
        foreach (var airlock in Airlocks) airlock.Step(dt, Power.TierSatisfaction(PowerTier.Essential));

        // 6. Overheating damages everything aboard.
        float excess = Thermal.Temperature - Definition.Hull.MaxTemperatureK;
        if (excess > 0f)
            foreach (var c in Components) c.Damage(Definition.Hull.OverheatDamagePerKelvinSecond * excess * dt);
        if (Fires != null && !Destroyed) Ignitions(excess, dt);

        return output;
    }

    /// <summary>
    /// Fires the weapon if it is intact, loaded, off cooldown and the capacitor holds a shot's energy.
    /// The caller spawns the projectile at <see cref="WeaponState.Muzzle"/> when this returns true.
    /// </summary>
    public bool TryFire(WeaponState weapon)
    {
        var def = weapon.Definition;
        float efficiency = weapon.Efficiency;
        if (Destroyed || Mode != ShipMode.Flight || (weapon.Turret == null && !IsSelected(weapon)) || efficiency <= 0f || (def.UsesAmmo && weapon.Ammo <= 0) || weapon.Cooldown > 0f
            || CapacitorCharge < def.EnergyPerShotJ) return false;
        if (def.UsesAmmo) weapon.Ammo--;
        weapon.Cooldown = def.FireIntervalS / efficiency;
        CapacitorCharge -= def.EnergyPerShotJ;
        _pendingHeatJ += def.HeatPerShotJ;
        Events.Add(new ShipEvent(ShipEventKind.WeaponFired, weapon.Muzzle, Slot: weapon.Component.Slot));
        return true;
    }

    public int MissilesLeft => MissileRacks.Sum(r => r.Missiles);
    public int DecoysLeft => Countermeasures.Sum(c => c.Charges);

    /// <summary>
    /// Launches one missile at the locked target if a working rack has one ready and the target is within launch range.
    /// The caller spawns the missile at <see cref="MissileRackState.Muzzle"/> when this returns the rack.
    /// </summary>
    public MissileRackState? TryLaunchMissile()
    {
        if (Destroyed || Mode != ShipMode.Flight || Sensors.LockStatus != Combat.LockStatus.Locked || Sensors.LockedContact is not { } target) return null;
        foreach (var rack in MissileRacks)
        {
            float efficiency = rack.Component.Efficiency;
            if (efficiency <= 0f || rack.Missiles <= 0 || rack.Cooldown > 0f || target.Distance > rack.Definition.MaxLaunchRangeM) continue;
            rack.Missiles--;
            rack.Cooldown = rack.Definition.LaunchIntervalS / efficiency;
            Events.Add(new ShipEvent(ShipEventKind.MissileLaunched, rack.Muzzle, Slot: rack.Component.Slot, TargetId: target.Id));
            return rack;
        }
        return null;
    }

    /// <summary>Releases a decoy from the first working dispenser that is ready. The caller spawns the decoy.</summary>
    public CountermeasureState? TryDeployCountermeasure()
    {
        if (Destroyed) return null;
        foreach (var d in Countermeasures)
        {
            float efficiency = d.Component.Efficiency;
            if (efficiency <= 0f || d.Charges <= 0 || d.Cooldown > 0f) continue;
            d.Charges--;
            d.Cooldown = d.Definition.IntervalS / efficiency;
            Events.Add(new ShipEvent(ShipEventKind.CountermeasureDeployed, d.Mount, Slot: d.Component.Slot));
            return d;
        }
        return null;
    }

    /// <summary>Fire group the trigger fires: 0 = all weapons, otherwise only weapons whose <see cref="WeaponState.Group"/> matches.</summary>
    public int WeaponGroup { get; set; }

    /// <summary>The pilot's trigger fires this weapon: a fixed gun in the selected group (turret guns belong to their gunner).</summary>
    public bool IsSelected(WeaponState weapon) => weapon.Turret == null && (WeaponGroup == 0 || weapon.Group == WeaponGroup);

    /// <summary>Cycles all → group 1 → group 2 → all.</summary>
    public void CycleWeaponGroup() => WeaponGroup = (WeaponGroup + 1) % 3;

    /// <summary>
    /// Muzzle velocity to lead targets with: the slowest selected weapon that can fire, since a slower round needs more
    /// lead (null when nothing selected can fire).
    /// </summary>
    public float? AimMuzzleVelocity
    {
        get
        {
            float? best = null;
            foreach (var w in Weapons)
                if (IsSelected(w) && w.Efficiency > 0f && (!w.Definition.UsesAmmo || w.Ammo > 0))
                    best = MathF.Min(best ?? float.MaxValue, w.Definition.MuzzleVelocityMps);
            return best;
        }
    }

    /// <summary>Closest range guns will converge at; nearer than this the fire lines would cross at extreme angles.</summary>
    public const float MinConvergenceM = 50f;

    /// <summary>
    /// Ship-local unit fire direction of a weapon. A turret's guns point where the turret does. Fixed guns converge on a point ahead of the nose: at
    /// <paramref name="convergenceM"/> when given (e.g. the locked target's range), otherwise at the ship's default
    /// <see cref="ShipDefinition.WeaponConvergenceM"/>.
    /// </summary>
    public Vector3 FireDirection(WeaponState weapon, float? convergenceM = null)
    {
        if (weapon.Turret is { } turret) return turret.Direction;
        float range = convergenceM is { } c && float.IsFinite(c) ? MathF.Max(MinConvergenceM, c) : Definition.WeaponConvergenceM;
        return Vector3.Normalize(new Vector3(0f, 0f, -range) - weapon.Muzzle);
    }

    /// <summary>Updates contacts and lock. Positions/velocities in the world frame; forward is the ship's nose direction.</summary>
    public void UpdateSensors(int selfId, Vector3 position, Vector3 forward, ReadOnlySpan<SensorTarget> targets, float dt)
    {
        var sensor = Sensor;
        Sensors.Update(selfId, position, forward, Destroyed ? 0f : SensorRange, targets, sensor?.LockTimeS ?? 1f, sensor?.LockConeDeg ?? 0f, dt);
    }

    public bool BeginLock(Vector3 position, Vector3 forward, Func<int, bool>? eligible = null) =>
        Sensor is { } s && Sensors.BeginLock(position, forward, s.LockConeDeg, eligible);

    /// <summary>Incoming damage: shields absorb first, the rest hits the hull and (if given) the component at the impact point.</summary>
    public void ApplyDamage(float amount, ComponentState? component = null) =>
        ApplyDamage(amount, component, component != null ? _mountPositions[component.Slot] : Vector3.Zero, sourceId: -1);

    void ApplyDamage(float amount, ComponentState? component, Vector3 localPoint, int sourceId)
    {
        if (!(amount > 0f) || !float.IsFinite(amount) || Destroyed) return;
        float absorbed = MathF.Min(ShieldCharge, amount);
        if (absorbed > 0f)
        {
            ShieldCharge -= absorbed;
            Events.Add(new ShipEvent(ShipEventKind.ShieldHit, localPoint, absorbed, SourceId: sourceId));
            if (ShieldCharge <= 0f) Events.Add(new ShipEvent(ShipEventKind.ShieldsDown, localPoint, SourceId: sourceId));
        }
        float rest = amount - absorbed;
        if (rest <= 0f) return;
        HullIntegrity = MathF.Max(0f, HullIntegrity - rest);
        bool powered = component != null && Powered(component);
        component?.Damage(rest);
        if (powered && Fires != null && rest >= HeavyHitFraction * component!.Definition.Integrity) Fires.Ignite(component);
        if (Atmosphere != null && rest >= MinBreachDamage && SectionAt(localPoint) is { Pressurized: true })
        {
            var cabin = Definition.Cabin!;
            Atmosphere.AddBreach(Vector3.Clamp(localPoint, cabin.MinV, cabin.MaxV), rest * BreachAreaPerDamage);
        }
        Events.Add(new ShipEvent(ShipEventKind.HullHit, localPoint, rest, component?.Slot, sourceId));
        if (Destroyed) Events.Add(new ShipEvent(ShipEventKind.Destroyed, localPoint, SourceId: sourceId));
    }

    /// <summary>
    /// Damage at a ship-local impact point: the hull section containing it (or the nearest one) picks the closest of its
    /// components. Returns the component that took the hit, or null if it only hit hull structure.
    /// </summary>
    public ComponentState? ApplyHit(Vector3 localPoint, float damage, int sourceId = -1)
    {
        var target = ComponentAt(localPoint);
        ApplyDamage(damage, target, localPoint, sourceId);
        return target;
    }

    /// <summary>The hull section containing a ship-local point, or the nearest one.</summary>
    public ShipDefinition.HullSection? SectionAt(Vector3 localPoint) =>
        Definition.HullSections.Count == 0 ? null : Definition.HullSections.MinBy(s => s.DistanceTo(localPoint));

    public ComponentState? ComponentAt(Vector3 localPoint)
    {
        if (SectionAt(localPoint) is not { } section) return null;
        string? slot = section.Slots.MinBy(s => Vector3.DistanceSquared(_mountPositions[s], localPoint));
        return slot == null ? null : Components.First(c => c.Slot == slot);
    }

    /// <summary>
    /// Fraction of a component's integrity a crew can restore in the field (hand tools, no spares). Enough to bring a
    /// destroyed component back to full function (<see cref="ComponentState.FullEfficiencyHealth"/>), not to factory condition.
    /// </summary>
    public const float FieldRepairLimit = 0.6f;

    /// <summary>
    /// Field repair by someone working on the component: restores up to <paramref name="hitPoints"/>, never above
    /// <see cref="FieldRepairLimit"/>. Returns the integrity restored (0 if nothing to do or the ship is wrecked).
    /// </summary>
    public float FieldRepair(ComponentState component, float hitPoints)
    {
        float limit = component.Definition.Integrity * FieldRepairLimit;
        if (Destroyed || !(hitPoints > 0f) || component.Integrity >= limit - 1e-3f) return 0f;
        float amount = MathF.Min(hitPoints, limit - component.Integrity);
        component.Repair(amount);
        return amount;
    }

    // Dock services (TD-078): each fills up to the definition's limit, at most the amount given, and returns what it added.

    public float PropellantNeededKg => Definition.PropellantCapacityKg - Propellant;
    public float Refuel(float kg)
    {
        float added = Math.Clamp(kg, 0f, PropellantNeededKg);
        Propellant += added;
        return added;
    }

    /// <summary>Propellant burned outside the flight model (an NPC's coarse leg, TD-087), at most what is in the tank; returns the kg burned.</summary>
    public float ConsumePropellant(float kg)
    {
        float used = Math.Clamp(kg, 0f, Propellant);
        Propellant -= used;
        return used;
    }

    public int RoundsNeeded => Weapons.Where(w => w.Definition.UsesAmmo).Sum(w => w.Definition.AmmoCapacity - w.Ammo);
    public int Rearm(int rounds)
    {
        int left = Math.Max(0, rounds);
        foreach (var w in Weapons.Where(w => w.Definition.UsesAmmo))
        {
            int n = Math.Min(left, w.Definition.AmmoCapacity - w.Ammo);
            w.Ammo += n;
            left -= n;
        }
        return Math.Max(0, rounds) - left;
    }

    public int MissilesNeeded => MissileRacks.Sum(r => r.Definition.Missiles - r.Missiles);
    public int ReloadMissiles(int missiles)
    {
        int left = Math.Max(0, missiles);
        foreach (var r in MissileRacks)
        {
            int n = Math.Min(left, r.Definition.Missiles - r.Missiles);
            r.Missiles += n;
            left -= n;
        }
        return Math.Max(0, missiles) - left;
    }

    public int DecoysNeeded => Countermeasures.Sum(c => c.Definition.Charges - c.Charges);
    public int ReloadDecoys(int decoys)
    {
        int left = Math.Max(0, decoys);
        foreach (var c in Countermeasures)
        {
            int n = Math.Min(left, c.Definition.Charges - c.Charges);
            c.Charges += n;
            left -= n;
        }
        return Math.Max(0, decoys) - left;
    }

    public float ExtinguisherNeededKg => Definition.ExtinguisherAgentKg - ExtinguisherAgentKg;
    public float RefillExtinguisher(float kg)
    {
        float added = Math.Clamp(kg, 0f, ExtinguisherNeededKg);
        ExtinguisherAgentKg += added;
        return added;
    }

    /// <summary>Integrity a dock can restore: the hull and every component back to factory condition.</summary>
    public float RepairNeededHp => Definition.Hull.Integrity - HullIntegrity + Components.Sum(c => c.Definition.Integrity - c.Integrity);

    /// <summary>
    /// Dock repair with spares and tools (field repair stops at <see cref="FieldRepairLimit"/>): up to
    /// <paramref name="hitPoints"/>, the hull first, then the worst components. A wreck can't be repaired.
    /// </summary>
    public float DockRepair(float hitPoints)
    {
        if (Destroyed) return 0f;
        float left = MathF.Max(0f, hitPoints);
        float hull = MathF.Min(left, Definition.Hull.Integrity - HullIntegrity);
        HullIntegrity += hull;
        left -= hull;
        foreach (var c in Components.OrderBy(c => c.Health))
        {
            float n = MathF.Min(left, c.Definition.Integrity - c.Integrity);
            c.Repair(n);
            left -= n;
        }
        return MathF.Max(0f, hitPoints) - left;
    }

    public void RepairAll()
    {
        foreach (var c in Components) c.Repair(c.Definition.Integrity);
        HullIntegrity = Definition.Hull.Integrity;
        Atmosphere?.Restore(Atmosphere.NominalMassKg, Atmosphere.ReserveKg, Array.Empty<(Vector3, float)>());
        Fires?.Clear();
        ExtinguisherAgentKg = Definition.ExtinguisherAgentKg;
        _overheatExposure = 0f;
        _faultExposure.Clear();
    }

    /// <summary>Fires from real causes: sustained overheating, or an electrical fault in a damaged component under brownout.</summary>
    void Ignitions(float overheatK, float dt)
    {
        var fires = Fires!;
        _overheatExposure = overheatK > 0f ? _overheatExposure + overheatK * dt : MathF.Max(0f, _overheatExposure - 10f * dt);
        if (_overheatExposure >= OverheatIgnitionKs)
        {
            _overheatExposure = 0f;
            var weakest = fires.Burnable.Where(f => Powered(f.Component) && !fires.IsBurning(f.Component)).OrderBy(f => f.Component.Health).FirstOrDefault();
            if (weakest.Component != null) fires.Ignite(weakest.Component);
        }
        foreach (var fuel in fires.Burnable)
        {
            var c = fuel.Component;
            bool fault = Brownout && Powered(c) && c.Health < FaultHealth && !fires.IsBurning(c);
            float exposure = fault ? _faultExposure.GetValueOrDefault(c) + dt : 0f;
            if (exposure >= FaultIgnitionS) { exposure = 0f; fires.Ignite(c); }
            _faultExposure[c] = exposure;
        }
    }

    internal void RestoreFires(float extinguisherAgentKg, IEnumerable<(string Slot, float Intensity, float FuelKg)> fires)
    {
        ExtinguisherAgentKg = Math.Clamp(extinguisherAgentKg, 0f, Definition.ExtinguisherAgentKg);
        if (Fires == null) return;
        Fires.Clear();
        foreach (var (slot, intensity, fuel) in fires)
            if (Components.FirstOrDefault(c => c.Slot == slot) is { } c) Fires.Ignite(c, intensity, fuel);
    }

    /// <summary>A co-op client's screens show the host's component health (0..255 each), rounds, missiles, decoys and weapon group (TD-092).</summary>
    public void Mirror(ReadOnlySpan<byte> health, ReadOnlySpan<ushort> stores)
    {
        if (health.Length == Components.Count) for (int i = 0; i < health.Length; i++) Components[i].SetIntegrity(health[i] / 255f * Components[i].Definition.Integrity);
        if (stores.Length != Weapons.Count + MissileRacks.Count + Countermeasures.Count + 1) return;
        int at = 0;
        foreach (var w in Weapons) w.Ammo = Math.Min(stores[at++], w.Definition.AmmoCapacity);
        foreach (var r in MissileRacks) r.Missiles = Math.Min(stores[at++], r.Definition.Missiles);
        foreach (var c in Countermeasures) c.Charges = Math.Min(stores[at++], c.Definition.Charges);
        WeaponGroup = stores[at] % 3;
    }

    /// <summary>What <see cref="Mirror"/> takes.</summary>
    public (byte[] Health, ushort[] Stores) Mirrored() =>
        (Components.Select(c => (byte)MathF.Ceiling(Math.Clamp(c.Health, 0f, 1f) * 255f)).ToArray(),
         Weapons.Select(w => w.Ammo).Concat(MissileRacks.Select(r => r.Missiles)).Concat(Countermeasures.Select(c => c.Charges)).Append(WeaponGroup).Select(n => (ushort)Math.Clamp(n, 0, ushort.MaxValue)).ToArray());

    /// <summary>Restores persisted values (used by <see cref="ShipSave"/>). Values are clamped to the definition's limits.</summary>
    internal void Restore(float hull, float shield, float capacitor, float propellant, float temperatureK)
    {
        HullIntegrity = Math.Clamp(hull, 0f, Definition.Hull.Integrity);
        Propellant = Math.Clamp(propellant, 0f, Definition.PropellantCapacityKg);
        Thermal.Reset(temperatureK);
        ShieldCharge = Math.Clamp(shield, 0f, ShieldCapacity);         // after component integrity is restored
        CapacitorCharge = Math.Clamp(capacitor, 0f, CapacitorCapacity);
    }

    FlightLimits ComputeLimits(float powerFraction, bool damaged)
    {
        float fwd = 0f, rev = 0f, lat = 0f, vert = 0f;
        var torque = Vector3.Zero;
        float mainIsp = 0f, rcsIsp = 0f;
        foreach (var c in Components)
        {
            float k = (damaged ? c.Efficiency : 1f) * powerFraction;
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

    static List<WeaponState> BuildWeapons(ShipDefinition definition, List<ComponentState> components)
    {
        var weapons = new List<WeaponState>();
        foreach (var mount in definition.Components)
        {
            var component = components.First(c => c.Slot == mount.Slot);
            if (component.Definition is not WeaponDefinition weapon) continue;
            var hardpoint = components.FirstOrDefault(c => c.Slot == mount.Hardpoint);
            if (hardpoint?.Definition is not HardpointDefinition hp)
                throw new InvalidOperationException($"Ship '{definition.Id}': weapon '{mount.Slot}' needs 'hardpoint' naming a hardpoint slot");
            if (weapon.Size > hp.Size)
                throw new InvalidOperationException($"Ship '{definition.Id}': size-{weapon.Size} weapon '{mount.Slot}' doesn't fit size-{hp.Size} hardpoint '{hardpoint.Slot}'");
            if (weapons.Any(w => w.Hardpoint == hardpoint))
                throw new InvalidOperationException($"Ship '{definition.Id}': hardpoint '{hardpoint.Slot}' carries two weapons");
            if (mount.Group is < 1 or > 2)
                throw new InvalidOperationException($"Ship '{definition.Id}': weapon '{mount.Slot}' group must be 1 or 2 (was {mount.Group})");
            weapons.Add(new WeaponState(component, hardpoint, mount.LocalPosition, mount.Group));
        }
        return weapons;
    }

    float Sum<T>(Func<T, ComponentState, float> value) where T : ComponentDefinition
    {
        float sum = 0f;
        foreach (var c in Components)
            if (c.Definition is T def) sum += value(def, c);
        return sum;
    }
}
