using System;
using System.Numerics;

namespace ByteNOVA.Simulation.Crew;

/// <summary>
/// EVA suit thruster pack: small Newtonian thrust along the wearer's own axes from a fixed Δv budget (cold gas).
/// "Match" spends Δv to null velocity relative to a reference (the ship the wearer left) without overshooting.
/// </summary>
public sealed class ManeuveringPack
{
    public float AccelerationMps2 { get; }
    public float DeltaVCapacityMps { get; }
    public float RemainingDeltaV { get; private set; }
    /// <summary>The suited person with the pack, kg: what <see cref="AccelerationMps2"/> and the Δv are rated for.</summary>
    public const float SuitedMassKg = 140f;
    /// <summary>The suited wearer this pack's figures are for, kg (<see cref="SuitDefinition.PackFor"/> sets it per suit and body).</summary>
    public float WearerMassKg { get; init; } = SuitedMassKg;
    /// <summary>Something held (a crate), kg: the same thrust and gas move more mass, so less acceleration and Δv.</summary>
    public float LoadKg { get; set; }
    /// <summary>Suited mass over suited mass plus load: how much of the unloaded acceleration is left.</summary>
    public float Unloaded => WearerMassKg / (WearerMassKg + MathF.Max(0f, LoadKg));

    public ManeuveringPack(float accelerationMps2 = 1.2f, float deltaVCapacityMps = 40f)
    {
        AccelerationMps2 = accelerationMps2;
        DeltaVCapacityMps = deltaVCapacityMps;
        RemainingDeltaV = deltaVCapacityMps;
    }

    /// <summary>
    /// Velocity change for one tick. <paramref name="localCommand"/> is in the wearer's frame (-Z forward, length ≤ 1);
    /// with <paramref name="match"/> the pack instead thrusts toward <paramref name="referenceVelocity"/>.
    /// </summary>
    public Vector3 Step(Vector3 localCommand, Quaternion orientation, Vector3 velocity, bool match, Vector3 referenceVelocity, float dt)
    {
        if (!(dt > 0f) || !float.IsFinite(dt) || RemainingDeltaV <= 0f) return Vector3.Zero;
        float k = Unloaded; // RemainingDeltaV is counted for the unloaded suit
        float budget = MathF.Min(AccelerationMps2 * k * dt, RemainingDeltaV * k);
        Vector3 dv;
        if (match)
        {
            var error = referenceVelocity - velocity;
            float length = error.Length();
            if (!(length > 1e-4f)) return Vector3.Zero;
            dv = error / length * MathF.Min(length, budget);
        }
        else
        {
            if (!float.IsFinite(localCommand.X) || !float.IsFinite(localCommand.Y) || !float.IsFinite(localCommand.Z)) return Vector3.Zero;
            float length = localCommand.Length();
            if (length < 1e-4f) return Vector3.Zero;
            if (length > 1f) localCommand /= length;
            dv = Vector3.Transform(localCommand, orientation) * budget;
        }
        RemainingDeltaV = MathF.Max(0f, RemainingDeltaV - dv.Length() / k);
        return dv;
    }

    /// <summary>What the host says is left (a co-op client's own pack only runs ahead of it, TD-092).</summary>
    public void Mirror(float remainingDeltaV) => RemainingDeltaV = Math.Clamp(remainingDeltaV, 0f, DeltaVCapacityMps);

    public void Refill() => RemainingDeltaV = DeltaVCapacityMps;
}
