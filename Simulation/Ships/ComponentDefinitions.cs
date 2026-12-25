using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ByteNOVA.Simulation.Ships;

/// <summary>
/// Data-driven ship component, loaded from Data/Components/*.json (a JSON array per file, `type` selects the kind).
/// SI units: kg, W, N, N·m, s, m, K. Integrity is in hit points.
/// </summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
[JsonDerivedType(typeof(ReactorDefinition), "reactor")]
[JsonDerivedType(typeof(EngineDefinition), "engine")]
[JsonDerivedType(typeof(RcsDefinition), "rcs")]
[JsonDerivedType(typeof(RadiatorDefinition), "radiator")]
[JsonDerivedType(typeof(ShieldDefinition), "shield")]
[JsonDerivedType(typeof(SensorDefinition), "sensor")]
[JsonDerivedType(typeof(CargoDefinition), "cargo")]
[JsonDerivedType(typeof(HardpointDefinition), "hardpoint")]
[JsonDerivedType(typeof(TurretDefinition), "turret")]
[JsonDerivedType(typeof(CapacitorDefinition), "capacitor")]
[JsonDerivedType(typeof(WeaponDefinition), "weapon")]
[JsonDerivedType(typeof(MissileRackDefinition), "missile_rack")]
[JsonDerivedType(typeof(CountermeasureDefinition), "countermeasure")]
[JsonDerivedType(typeof(LifeSupportDefinition), "life_support")]
[JsonDerivedType(typeof(LongRangeDriveDefinition), "long_range_drive")]
[JsonDerivedType(typeof(MiningLaserDefinition), "mining_laser")]
public abstract class ComponentDefinition
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public float MassKg { get; set; }
    public float Integrity { get; set; }
    /// <summary>Electrical draw at full load, W. Every consumed watt ends up as heat.</summary>
    public float PowerDrawW { get; set; }

    public virtual void Validate(Check check)
    {
        if (string.IsNullOrWhiteSpace(Id)) throw new InvalidOperationException($"{check.Source}: component without 'id'");
        check.Positive(MassKg, "massKg");
        check.Positive(Integrity, "integrity");
        check.NonNegative(PowerDrawW, "powerDrawW");
    }
}

public sealed class ReactorDefinition : ComponentDefinition
{
    public float OutputW { get; set; }
    /// <summary>Electrical output / thermal power. Waste heat = delivered · (1/eff − 1).</summary>
    public float ConversionEfficiency { get; set; }
    /// <summary>Containment and standby heat, always present while the reactor works.</summary>
    public float IdleHeatW { get; set; }

    public override void Validate(Check check)
    {
        base.Validate(check);
        check.Positive(OutputW, "outputW");
        check.Positive(ConversionEfficiency, "conversionEfficiency");
        if (ConversionEfficiency > 1f) throw new InvalidOperationException($"{check.Source}: 'conversionEfficiency' must be <= 1");
        check.NonNegative(IdleHeatW, "idleHeatW");
    }
}

public sealed class EngineDefinition : ComponentDefinition
{
    public float ThrustN { get; set; }
    public float IspS { get; set; }
    /// <summary>Drive heat absorbed by the ship at full thrust (on top of electrical heat), W.</summary>
    public float DriveHeatW { get; set; }

    public override void Validate(Check check)
    {
        base.Validate(check);
        check.Positive(ThrustN, "thrustN");
        check.Positive(IspS, "ispS");
        check.NonNegative(DriveHeatW, "driveHeatW");
    }
}

public sealed class RcsDefinition : ComponentDefinition
{
    public float ReverseN { get; set; }
    public float LateralN { get; set; }
    public float VerticalN { get; set; }
    public float PitchNm { get; set; }
    public float YawNm { get; set; }
    public float RollNm { get; set; }
    public float IspS { get; set; }
    public float DriveHeatW { get; set; }

    public override void Validate(Check check)
    {
        base.Validate(check);
        check.Positive(ReverseN, "reverseN"); check.Positive(LateralN, "lateralN"); check.Positive(VerticalN, "verticalN");
        check.Positive(PitchNm, "pitchNm"); check.Positive(YawNm, "yawNm"); check.Positive(RollNm, "rollNm");
        check.Positive(IspS, "ispS");
        check.NonNegative(DriveHeatW, "driveHeatW");
    }
}

public sealed class RadiatorDefinition : ComponentDefinition
{
    /// <summary>Heat rejected at <see cref="ReferenceTemperatureK"/>; scales with (T/Tref)⁴ (Stefan–Boltzmann).</summary>
    public float RejectionW { get; set; }
    public float ReferenceTemperatureK { get; set; }

    public override void Validate(Check check)
    {
        base.Validate(check);
        check.Positive(RejectionW, "rejectionW");
        check.Positive(ReferenceTemperatureK, "referenceTemperatureK");
    }
}

public sealed class ShieldDefinition : ComponentDefinition
{
    public float Capacity { get; set; }
    public float RegenPerSecond { get; set; }

    public override void Validate(Check check)
    {
        base.Validate(check);
        check.Positive(Capacity, "capacity");
        check.Positive(RegenPerSecond, "regenPerSecond");
    }
}

public sealed class SensorDefinition : ComponentDefinition
{
    /// <summary>Detection range against a signature-1.0 target.</summary>
    public float RangeM { get; set; }
    public float LockTimeS { get; set; }
    /// <summary>Half-angle around the nose in which a lock can be started.</summary>
    public float LockConeDeg { get; set; }
    /// <summary>Scan mode: detection range multiplier (full receiver gain plus active pings).</summary>
    public float ScanRangeFactor { get; set; } = 3f;
    /// <summary>Scan mode: own signature multiplier (the pings are loud).</summary>
    public float ScanSignatureFactor { get; set; } = 2f;

    public override void Validate(Check check)
    {
        base.Validate(check);
        check.Positive(RangeM, "rangeM");
        check.Positive(ScanRangeFactor, "scanRangeFactor");
        check.Positive(ScanSignatureFactor, "scanSignatureFactor");
        check.Positive(LockTimeS, "lockTimeS");
        check.Positive(LockConeDeg, "lockConeDeg");
    }
}

/// <summary>
/// Rock-cutting laser (TD-073): spalls rock by heating its surface (thermal spallation). Draws its power from the Systems
/// tier in Mining mode; <see cref="BeamEfficiency"/> of it leaves as the beam, the rest is heat aboard.
/// </summary>
public sealed class MiningLaserDefinition : ComponentDefinition
{
    /// <summary>Beam power per electrical watt (wall-plug efficiency).</summary>
    public float BeamEfficiency { get; set; }
    /// <summary>Beam energy to spall and free one kg of rock, J/kg.</summary>
    public float SpecificEnergyJPerKg { get; set; }
    /// <summary>Farthest a spot stays tight enough to cut, m.</summary>
    public float RangeM { get; set; }

    public override void Validate(Check check)
    {
        base.Validate(check);
        check.Positive(PowerDrawW, "powerDrawW");
        check.Positive(BeamEfficiency, "beamEfficiency");
        if (BeamEfficiency > 1f) throw new System.InvalidOperationException($"{Id}: beamEfficiency can't exceed 1");
        check.Positive(SpecificEnergyJPerKg, "specificEnergyJPerKg");
        check.Positive(RangeM, "rangeM");
    }
}

/// <summary>Weapon energy store. Charges from the power bus (Systems tier) at <see cref="ComponentDefinition.PowerDrawW"/>.</summary>
public sealed class CapacitorDefinition : ComponentDefinition
{
    public float CapacityJ { get; set; }

    public override void Validate(Check check)
    {
        base.Validate(check);
        check.Positive(CapacityJ, "capacityJ");
        check.Positive(PowerDrawW, "powerDrawW");
    }
}

/// <summary>
/// Projectile weapon fitted to a hardpoint of at least its size: ballistic (magazine, <see cref="AmmoCapacity"/> &gt; 0)
/// or energy-fed (<see cref="AmmoCapacity"/> = 0: every shot comes from the capacitor alone).
/// </summary>
public sealed class WeaponDefinition : ComponentDefinition
{
    public int Size { get; set; }
    public float MuzzleVelocityMps { get; set; }
    public float FireIntervalS { get; set; }
    public float Damage { get; set; }
    /// <summary>Capacitor energy per shot (firing coils, feed).</summary>
    public float EnergyPerShotJ { get; set; }
    /// <summary>Heat dumped into the ship per shot.</summary>
    public float HeatPerShotJ { get; set; }
    /// <summary>Rounds per magazine; 0 means an energy weapon that needs no ammunition.</summary>
    public int AmmoCapacity { get; set; }
    public float ProjectileLifetimeS { get; set; }
    public bool UsesAmmo => AmmoCapacity > 0;

    public override void Validate(Check check)
    {
        base.Validate(check);
        if (Size < 1) throw new InvalidOperationException($"{check.Source}: 'size' must be >= 1 (was {Size})");
        if (AmmoCapacity < 0) throw new InvalidOperationException($"{check.Source}: 'ammoCapacity' must be >= 0 (was {AmmoCapacity})");
        if (!UsesAmmo && EnergyPerShotJ <= 0f) throw new InvalidOperationException($"{check.Source}: an energy weapon (ammoCapacity 0) needs 'energyPerShotJ' > 0");
        check.Positive(MuzzleVelocityMps, "muzzleVelocityMps");
        check.Positive(FireIntervalS, "fireIntervalS");
        check.Positive(Damage, "damage");
        check.NonNegative(EnergyPerShotJ, "energyPerShotJ");
        check.NonNegative(HeatPerShotJ, "heatPerShotJ");
        check.Positive(ProjectileLifetimeS, "projectileLifetimeS");
    }
}

/// <summary>Internal missile bay: guided missiles launched at the locked target (proportional navigation, proximity fuse).</summary>
public sealed class MissileRackDefinition : ComponentDefinition
{
    public int Missiles { get; set; }
    public float LaunchIntervalS { get; set; }
    public float MaxLaunchRangeM { get; set; }
    /// <summary>Warhead damage, delivered through shields then hull at the detonation point.</summary>
    public float Damage { get; set; }
    public float AccelerationMps2 { get; set; }
    public float BurnTimeS { get; set; }
    public float LifetimeS { get; set; }
    public float ProximityFuseM { get; set; }
    /// <summary>Half-angle the seeker can see around the missile's heading; a target outside it is lost.</summary>
    public float SeekerConeDeg { get; set; }

    public override void Validate(Check check)
    {
        base.Validate(check);
        if (Missiles < 1) throw new InvalidOperationException($"{check.Source}: 'missiles' must be >= 1 (was {Missiles})");
        check.Positive(LaunchIntervalS, "launchIntervalS");
        check.Positive(MaxLaunchRangeM, "maxLaunchRangeM");
        check.Positive(Damage, "damage");
        check.Positive(AccelerationMps2, "accelerationMps2");
        check.Positive(BurnTimeS, "burnTimeS");
        check.Positive(LifetimeS, "lifetimeS");
        check.Positive(ProximityFuseM, "proximityFuseM");
        if (!(SeekerConeDeg > 0f && SeekerConeDeg <= 90f)) throw new InvalidOperationException($"{check.Source}: 'seekerConeDeg' must be in (0, 90]");
    }
}

/// <summary>Decoy dispenser: each decoy may seduce missiles homing on the ship (chance = <see cref="Effectiveness"/>).</summary>
public sealed class CountermeasureDefinition : ComponentDefinition
{
    public int Charges { get; set; }
    public float IntervalS { get; set; }
    public float DecoyLifetimeS { get; set; }
    public float Effectiveness { get; set; }

    public override void Validate(Check check)
    {
        base.Validate(check);
        if (Charges < 1) throw new InvalidOperationException($"{check.Source}: 'charges' must be >= 1 (was {Charges})");
        check.Positive(IntervalS, "intervalS");
        check.Positive(DecoyLifetimeS, "decoyLifetimeS");
        if (!(Effectiveness >= 0f && Effectiveness <= 1f)) throw new InvalidOperationException($"{check.Source}: 'effectiveness' must be in [0, 1]");
    }
}

/// <summary>Cabin air plant: refills the cabin from a stored reserve (essential power tier).</summary>
public sealed class LifeSupportDefinition : ComponentDefinition
{
    public float AirReserveKg { get; set; }
    public float FlowKgPerS { get; set; }

    public override void Validate(Check check)
    {
        base.Validate(check);
        check.NonNegative(AirReserveKg, "airReserveKg");
        check.Positive(FlowKgPerS, "flowKgPerS");
    }
}

/// <summary>In-system long-range drive (see <see cref="LongRangeDrive"/>).</summary>
public sealed class LongRangeDriveDefinition : ComponentDefinition
{
    public double MaxSpeedMps { get; set; }
    public float SpoolS { get; set; }
    /// <summary>e-folding rate of the speed ramp and of the braking approach, 1/s.</summary>
    public double RampPerS { get; set; }
    /// <summary>Shorter hops are for the main engines.</summary>
    public double MinJumpM { get; set; }

    public override void Validate(Check check)
    {
        base.Validate(check);
        if (!(MaxSpeedMps > LongRangeDrive.StartSpeedMps)) throw new InvalidOperationException($"{check.Source}: 'maxSpeedMps' must exceed {LongRangeDrive.StartSpeedMps}");
        check.Positive(SpoolS, "spoolS");
        if (!(RampPerS > 0)) throw new InvalidOperationException($"{check.Source}: 'rampPerS' must be > 0");
        if (!(MinJumpM >= 0)) throw new InvalidOperationException($"{check.Source}: 'minJumpM' must be >= 0");
    }
}

public sealed class CargoDefinition : ComponentDefinition
{
    public float CapacityM3 { get; set; }

    public override void Validate(Check check)
    {
        base.Validate(check);
        check.Positive(CapacityM3, "capacityM3");
    }
}

/// <summary>Weapon mount point. Weapons themselves arrive with combat (roadmap Phase 3).</summary>
public class HardpointDefinition : ComponentDefinition
{
    public int Size { get; set; }

    public override void Validate(Check check)
    {
        base.Validate(check);
        if (Size < 1) throw new InvalidOperationException($"{check.Source}: 'size' must be >= 1 (was {Size})");
    }
}

/// <summary>
/// A powered weapon mount that trains its weapon in yaw and pitch (TD-086): slews at <see cref="SlewRateDegPerS"/>
/// (scaled by its health and the Systems power tier) within its pitch and yaw limits. Aimed by a gunner at its seat
/// (or an AI gunner); see <see cref="TurretState"/>.
/// </summary>
public sealed class TurretDefinition : HardpointDefinition
{
    public float SlewRateDegPerS { get; set; }
    public float MinPitchDeg { get; set; }
    public float MaxPitchDeg { get; set; }
    /// <summary>Yaw travel each side of straight ahead; 180 = all the way round.</summary>
    public float YawLimitDeg { get; set; } = 180f;

    public override void Validate(Check check)
    {
        base.Validate(check);
        check.Positive(SlewRateDegPerS, "slewRateDegPerS");
        if (!(MinPitchDeg >= -90f && MinPitchDeg < MaxPitchDeg && MaxPitchDeg <= 90f))
            throw new InvalidOperationException($"{check.Source}: turret needs -90 <= minPitchDeg < maxPitchDeg <= 90");
        if (!(YawLimitDeg > 0f && YawLimitDeg <= 180f)) throw new InvalidOperationException($"{check.Source}: 'yawLimitDeg' must be in (0, 180]");
    }
}

/// <summary>Validation helper that names the file and field in errors.</summary>
public readonly record struct Check(string Source)
{
    public void Positive(float v, string name)
    {
        if (!(v > 0f) || float.IsInfinity(v)) throw new InvalidOperationException($"{Source}: '{name}' must be > 0 (was {v})");
    }

    public void NonNegative(float v, string name)
    {
        if (!(v >= 0f) || float.IsInfinity(v)) throw new InvalidOperationException($"{Source}: '{name}' must be >= 0 (was {v})");
    }
}

/// <summary>All known component definitions, by id.</summary>
public sealed class ComponentCatalog
{
    readonly Dictionary<string, ComponentDefinition> _byId = new();

    public void AddJson(string json, string source)
    {
        var list = JsonSerializer.Deserialize<List<ComponentDefinition>>(json, DataJson.Options)
                   ?? throw new InvalidOperationException($"{source}: expected a JSON array of components");
        foreach (var def in list)
        {
            def.Validate(new Check($"{source} [{def.Id}]"));
            if (!_byId.TryAdd(def.Id, def)) throw new InvalidOperationException($"{source}: duplicate component id '{def.Id}'");
        }
    }

    public ComponentDefinition Get(string id) =>
        _byId.TryGetValue(id, out var def) ? def : throw new InvalidOperationException($"Unknown component '{id}'");
}

public static class DataJson
{
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web) { AllowOutOfOrderMetadataProperties = true };
}
