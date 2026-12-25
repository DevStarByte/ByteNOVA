using System;

namespace ByteNOVA.Simulation.Ships;

/// <summary>
/// In-system long-range drive (speculative tech: the one deliberate break from "believable propulsion", see TD-047).
/// After a spool-up the ship's speed grows exponentially from <see cref="StartSpeedMps"/>, is capped at
/// <see cref="LongRangeDriveDefinition.MaxSpeedMps"/>, and decays exponentially into the destination, so short hops take
/// seconds and crossing the system about two minutes.
/// </summary>
public sealed class LongRangeDrive
{
    public enum DriveState { Idle, Spooling, Cruising }

    public const float StartSpeedMps = 1000f;
    /// <summary>Close enough to snap onto the destination.</summary>
    public const double ArriveM = 1000;

    public ComponentState Component { get; }
    public LongRangeDriveDefinition Definition => (LongRangeDriveDefinition)Component.Definition;
    public DriveState State { get; private set; }
    public float SpoolLeftS { get; private set; }
    public double SpeedMps { get; private set; }

    /// <summary>Spool already done ahead of time (Nav mode), seconds at full efficiency.</summary>
    public float ChargeS { get; private set; }
    public bool Charged => ChargeS >= Definition.SpoolS;

    public LongRangeDrive(ComponentState component) => Component = component;

    /// <summary>Spools the idle drive ahead of a jump, so engaging later skips what is already done.</summary>
    public void Precharge(float dt)
    {
        if (State == DriveState.Idle && dt > 0f && float.IsFinite(dt) && Component.Efficiency > 0f)
            ChargeS = MathF.Min(Definition.SpoolS, ChargeS + dt * Component.Efficiency);
    }

    public void ResetCharge() => ChargeS = 0f;

    /// <summary>Flight time for a hop this long with an intact drive (same profile as flying it), s.</summary>
    public static double EstimateTripSeconds(LongRangeDriveDefinition drive, double distanceM) =>
        EstimateTripSeconds(drive, distanceM, drive.SpoolS, StartSpeedMps, drive.MaxSpeedMps);

    static double EstimateTripSeconds(LongRangeDriveDefinition drive, double distanceM, double spoolS, double speedMps, double maxSpeedMps)
    {
        if (!(distanceM > ArriveM)) return 0;
        double t = spoolS, v = speedMps, left = distanceM;
        const double step = 0.1;
        while (left > ArriveM && t < 1e6)
        {
            v = Math.Min(maxSpeedMps, Math.Min(v * Math.Exp(drive.RampPerS * step), drive.RampPerS * left));
            left -= v * step;
            t += step;
        }
        return t;
    }

    /// <summary>Time to arrive this far away from where this drive is now (idle, spooling or cruising, damage included), s; infinite if broken.</summary>
    public double EtaSeconds(double remainingM)
    {
        if (Component.Efficiency <= 0f) return double.PositiveInfinity;
        double max = Definition.MaxSpeedMps * Component.Efficiency;
        return State switch
        {
            DriveState.Idle => EstimateTripSeconds(Definition, remainingM, (Definition.SpoolS - ChargeS) / Component.Efficiency, StartSpeedMps, max),
            DriveState.Spooling => EstimateTripSeconds(Definition, remainingM, SpoolLeftS, StartSpeedMps, max),
            _ => EstimateTripSeconds(Definition, remainingM, 0, SpeedMps, max),
        };
    }

    /// <summary>Starts spooling toward a destination this far away. False if the drive is broken or the hop is too short.</summary>
    public bool Engage(double distanceM)
    {
        if (State != DriveState.Idle || Component.Efficiency <= 0f || distanceM < Definition.MinJumpM) return false;
        State = DriveState.Spooling;
        SpoolLeftS = (Definition.SpoolS - ChargeS) / Component.Efficiency;
        ChargeS = 0f;
        SpeedMps = 0;
        return true;
    }

    /// <summary>A co-op client's screens show the host's drive (TD-092).</summary>
    public void Mirror(DriveState state, double speedMps) => (State, SpeedMps) = (state, speedMps);

    public void Disengage()
    {
        State = DriveState.Idle;
        SpeedMps = 0;
    }

    /// <summary>Distance to move toward the destination this tick, metres. Returns to idle on arrival (or if the drive dies).</summary>
    public double Step(float dt, double remainingM)
    {
        if (!(dt > 0f) || !float.IsFinite(dt) || State == DriveState.Idle) return 0;
        if (Component.Efficiency <= 0f) { Disengage(); return 0; } // destroyed in flight: drop out where we are
        if (State == DriveState.Spooling)
        {
            SpoolLeftS -= dt;
            if (SpoolLeftS > 0f) return 0;
            State = DriveState.Cruising;
            SpeedMps = StartSpeedMps;
        }
        if (remainingM <= ArriveM)
        {
            Disengage();
            return Math.Max(0, remainingM);
        }
        double rate = Definition.RampPerS;
        double accelerating = SpeedMps * Math.Exp(rate * dt);
        double braking = rate * remainingM; // v = k·r: exponential approach
        SpeedMps = Math.Min(Definition.MaxSpeedMps * Component.Efficiency, Math.Min(accelerating, braking));
        return Math.Min(SpeedMps * dt, remainingM);
    }
}
