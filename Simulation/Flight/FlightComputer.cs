using System;
using System.Numerics;

namespace ByteNOVA.Simulation.Flight;

// Ship-local frame follows the Godot convention: +X right, +Y up, -Z forward.
// Angular axes: +X pitch up, +Y yaw left, +Z roll left (right-hand rule).

/// <summary>Pilot intent, each axis in [-1, 1]. Translation.Z = -1 is full forward.</summary>
public readonly record struct FlightCommand(Vector3 Translation, Vector3 Rotation);

/// <summary>Ship kinematics in the ship frame plus current mass properties.</summary>
public readonly record struct FlightState(Vector3 LocalVelocity, Vector3 LocalAngularVelocity, float Mass, Vector3 Inertia, float Propellant);

/// <summary>Ship-local force (N) and torque (N·m) to apply this step, plus propellant burned (kg).</summary>
public readonly record struct FlightOutput(Vector3 Force, Vector3 Torque, float PropellantUsed);

/// <summary>
/// What the propulsion can deliver this tick (already reduced by damage and power shortfall).
/// Forward = main engines; Reverse/Lateral/Vertical/Torque = RCS. LeverArm converts RCS torque to thruster force.
/// </summary>
public readonly record struct FlightLimits(float Forward, float Reverse, float Lateral, float Vertical, Vector3 Torque,
                                           float MainIspS, float RcsIspS, float LeverArm);

/// <summary>Flight-assist tuning of a hull (data-driven, `assist` in the ship JSON).</summary>
public sealed class FlightAssistTuning
{
    public float MaxForwardSpeed { get; set; }
    public float MaxReverseSpeed { get; set; }
    public float MaxLateralSpeed { get; set; }
    public float MaxVerticalSpeed { get; set; }
    public float MaxPitchRateDeg { get; set; }
    public float MaxYawRateDeg { get; set; }
    public float MaxRollRateDeg { get; set; }
    /// <summary>Velocity-error gain (1/s) of the translational controller.</summary>
    public float LinearGain { get; set; }
    /// <summary>Rate-error gain (1/s) of the rotational controller.</summary>
    public float AngularGain { get; set; }
}

/// <summary>
/// 6-DoF flight control law: converts pilot commands into force and torque within the current limits.
/// Assist on (coupled): controls command a target velocity and the computer fires thrusters to hold it.
/// Assist off (decoupled): controls command raw thrust; the ship coasts on its momentum.
/// Rotation is always rate-commanded so the ship stays controllable with a mouse.
/// Integration of motion is done by the caller (Godot physics for the local bubble, TD-003).
/// </summary>
public static class FlightComputer
{
    public const float StandardGravity = 9.80665f;
    const float DegToRad = MathF.PI / 180f;

    public static FlightOutput Step(in FlightLimits limits, FlightAssistTuning fa, in FlightState state, in FlightCommand command, bool assist, float dt)
    {
        if (state.Propellant <= 0f || !(dt > 0f) || !float.IsFinite(dt)) return default;

        // Commands are a trust boundary (player, AI, later network): non-finite axes count as zero.
        var tr = Vector3.Clamp(Finite(command.Translation), -Vector3.One, Vector3.One);
        var rot = Vector3.Clamp(Finite(command.Rotation), -Vector3.One, Vector3.One);

        Vector3 force;
        if (assist)
        {
            var target = new Vector3(
                tr.X * fa.MaxLateralSpeed,
                tr.Y * fa.MaxVerticalSpeed,
                tr.Z * (tr.Z < 0f ? fa.MaxForwardSpeed : fa.MaxReverseSpeed));
            force = (target - state.LocalVelocity) * (fa.LinearGain * state.Mass);
        }
        else
        {
            force = new Vector3(tr.X * limits.Lateral, tr.Y * limits.Vertical, tr.Z * (tr.Z < 0f ? limits.Forward : limits.Reverse));
        }
        force = new Vector3(
            Math.Clamp(force.X, -limits.Lateral, limits.Lateral),
            Math.Clamp(force.Y, -limits.Vertical, limits.Vertical),
            Math.Clamp(force.Z, -limits.Forward, limits.Reverse));

        var targetRate = rot * new Vector3(fa.MaxPitchRateDeg, fa.MaxYawRateDeg, fa.MaxRollRateDeg) * DegToRad;
        var torque = state.Inertia * (targetRate - state.LocalAngularVelocity) * fa.AngularGain;
        torque = Vector3.Clamp(torque, -limits.Torque, limits.Torque);

        // Main engine provides forward thrust; everything else is RCS acting on the lever arm.
        float mainFlow = MathF.Max(0f, -force.Z) / (limits.MainIspS * StandardGravity);
        float rcsForce = MathF.Abs(force.X) + MathF.Abs(force.Y) + MathF.Max(0f, force.Z)
                         + (MathF.Abs(torque.X) + MathF.Abs(torque.Y) + MathF.Abs(torque.Z)) / limits.LeverArm;
        float used = (mainFlow + rcsForce / (limits.RcsIspS * StandardGravity)) * dt;

        if (used > state.Propellant)
        {
            // Tank runs dry mid-step: deliver only the impulse the remaining propellant can buy.
            float k = state.Propellant / used;
            return new FlightOutput(force * k, torque * k, state.Propellant);
        }
        return new FlightOutput(force, torque, used);
    }

    static Vector3 Finite(Vector3 v) => new(float.IsFinite(v.X) ? v.X : 0f, float.IsFinite(v.Y) ? v.Y : 0f, float.IsFinite(v.Z) ? v.Z : 0f);
}
