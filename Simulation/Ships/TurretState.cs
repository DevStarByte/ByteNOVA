using System;
using System.Numerics;

namespace ByteNOVA.Simulation.Ships;

/// <summary>
/// A fitted turret (TD-086): where it points now and where its gunner wants it, in the ship frame. Yaw turns about +Y
/// (positive = left, 0 = straight ahead along -Z), pitch is elevation (positive = up). <see cref="Step"/> slews toward
/// the aim at the drive's rate, scaled by the turret's health and the power it gets, the short way round within its limits.
/// </summary>
public sealed class TurretState
{
    public ComponentState Component { get; }
    public TurretDefinition Definition => (TurretDefinition)Component.Definition;
    /// <summary>Ship-local point the turret turns about.</summary>
    public Vector3 Pivot { get; }
    public float Yaw { get; private set; }
    public float Pitch { get; private set; }
    public float AimYaw { get; private set; }
    public float AimPitch { get; private set; }

    public TurretState(ComponentState component, Vector3 pivot)
    {
        Component = component;
        Pivot = pivot;
        Pitch = AimPitch = Math.Clamp(0f, MinPitch, MaxPitch);
    }

    float MinPitch => Definition.MinPitchDeg * MathF.PI / 180f;
    float MaxPitch => Definition.MaxPitchDeg * MathF.PI / 180f;
    float YawLimit => Definition.YawLimitDeg * MathF.PI / 180f;
    bool FullCircle => Definition.YawLimitDeg >= 180f;

    /// <summary>The gunner's demand, clamped to the turret's travel (non-finite input is ignored).</summary>
    public void Aim(float yaw, float pitch)
    {
        if (!float.IsFinite(yaw) || !float.IsFinite(pitch)) return;
        AimYaw = FullCircle ? Wrap(yaw) : Math.Clamp(yaw, -YawLimit, YawLimit);
        AimPitch = Math.Clamp(pitch, MinPitch, MaxPitch);
    }

    /// <summary>Aims along a ship-local direction.</summary>
    public void AimAlong(Vector3 shipDirection)
    {
        var (yaw, pitch) = AnglesOf(shipDirection);
        Aim(yaw, pitch);
    }

    /// <summary>
    /// An AI gunner's step: aims along a ship-local lead direction and says whether to fire (the guns are within
    /// <paramref name="toleranceRad"/> of it, the target is inside <paramref name="maxRangeM"/> and the turret works).
    /// </summary>
    public bool Track(Vector3 shipDirection, float rangeM, float maxRangeM, float toleranceRad = 0.01f)
    {
        AimAlong(shipDirection);
        var (yaw, pitch) = AnglesOf(shipDirection);
        bool reachable = MathF.Abs(AimPitch - pitch) < 1e-4f && MathF.Abs(MathF.IEEERemainder(AimYaw - yaw, MathF.Tau)) < 1e-4f; // not past a limit
        return reachable && rangeM <= maxRangeM && AimError <= toleranceRad && Component.Efficiency > 0f;
    }

    /// <summary>Slews toward the aim for <paramref name="dt"/> seconds at the rate the turret's health and power allow (0..1).</summary>
    public void Step(float dt, float power)
    {
        if (!(dt > 0f) || !float.IsFinite(dt)) return;
        float step = Definition.SlewRateDegPerS * MathF.PI / 180f * Component.Efficiency * Math.Clamp(power, 0f, 1f) * dt;
        float yawError = FullCircle ? Wrap(AimYaw - Yaw) : AimYaw - Yaw;
        Yaw = FullCircle ? Wrap(Yaw + Math.Clamp(yawError, -step, step)) : Yaw + Math.Clamp(yawError, -step, step);
        Pitch += Math.Clamp(AimPitch - Pitch, -step, step);
    }

    /// <summary>Replication (a co-op client's copy, TD-086): where the host's turret points.</summary>
    public void Restore(float yaw, float pitch)
    {
        if (!float.IsFinite(yaw) || !float.IsFinite(pitch)) return;
        Yaw = AimYaw = yaw;
        Pitch = AimPitch = pitch;
    }

    /// <summary>Ship-local unit direction the guns point along.</summary>
    public Vector3 Direction => DirectionOf(Yaw, Pitch);

    /// <summary>Angle between where the guns point and where the gunner aims, rad.</summary>
    public float AimError => MathF.Acos(Math.Clamp(Vector3.Dot(Direction, DirectionOf(AimYaw, AimPitch)), -1f, 1f));

    /// <summary>A point fixed to the turret (given at yaw 0, pitch 0), where it is now in the ship frame.</summary>
    public Vector3 Carry(Vector3 restPoint) => Pivot + Vector3.Transform(restPoint - Pivot, Rotation);

    /// <summary>The turret's rotation from rest: yaw about ship +Y, then pitch about the turret's own +X.</summary>
    public Quaternion Rotation => Quaternion.CreateFromAxisAngle(Vector3.UnitY, Yaw) * Quaternion.CreateFromAxisAngle(Vector3.UnitX, Pitch);

    public static Vector3 DirectionOf(float yaw, float pitch) =>
        new(-MathF.Sin(yaw) * MathF.Cos(pitch), MathF.Sin(pitch), -MathF.Cos(yaw) * MathF.Cos(pitch));

    public static (float Yaw, float Pitch) AnglesOf(Vector3 direction)
    {
        if (!(direction.LengthSquared() > 1e-12f) || !float.IsFinite(direction.X + direction.Y + direction.Z)) return (0f, 0f);
        var d = Vector3.Normalize(direction);
        return (MathF.Atan2(-d.X, -d.Z), MathF.Asin(Math.Clamp(d.Y, -1f, 1f)));
    }

    static float Wrap(float a) => a - MathF.Tau * MathF.Floor((a + MathF.PI) / MathF.Tau);
}
