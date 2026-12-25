using System;
using System.Numerics;

namespace ByteNOVA.Gameplay.Player;

/// <summary>
/// Engine-free body kinematics for <see cref="SuitBody"/> (unit-tested): two-bone IK for arms and legs, and a gait whose
/// phase advances with distance walked, so a stance foot stays put on the deck at any speed.
/// Body-local frame: +X right, +Y up, -Z forward; metres; feet on the floor at Y = 0.
/// </summary>
public static class BodyMath
{
    // Segment lengths for a 1.80 m adult (ankle height 0.09 m; hip joint ≈ 0.95 m with straight legs).
    public const float UpperArm = 0.30f, Forearm = 0.28f, Thigh = 0.44f, Shin = 0.43f, AnkleHeight = 0.09f;

    /// <summary>
    /// Two-bone IK: the middle joint (elbow or knee) for a chain from <paramref name="root"/> toward <paramref name="target"/>,
    /// bent toward <paramref name="pole"/>. A target out of reach straightens the chain toward it.
    /// </summary>
    public static Vector3 SolveJoint(Vector3 root, Vector3 target, float upper, float lower, Vector3 pole)
    {
        var delta = target - root;
        float reach = delta.Length();
        if (reach < 1e-4f) return root - Vector3.UnitY * upper;
        var dir = delta / reach;
        float d = Math.Clamp(reach, MathF.Abs(upper - lower) + 1e-4f, upper + lower - 1e-4f);
        float a = (upper * upper - lower * lower + d * d) / (2f * d); // along the chain to the joint's foot point
        float h = MathF.Sqrt(MathF.Max(0f, upper * upper - a * a));
        var side = pole - dir * Vector3.Dot(pole, dir);
        if (side.LengthSquared() < 1e-8f) side = Vector3.UnitY - dir * dir.Y;
        if (side.LengthSquared() < 1e-8f) side = Vector3.UnitZ;
        return root + dir * a + Vector3.Normalize(side) * h;
    }

    /// <summary>Where the end of the chain actually lands (the target, or the nearest reachable point toward it).</summary>
    public static Vector3 Reachable(Vector3 root, Vector3 target, float upper, float lower)
    {
        var delta = target - root;
        float reach = delta.Length();
        float max = upper + lower - 1e-4f;
        return reach <= max || reach < 1e-6f ? target : root + delta * (max / reach);
    }

    /// <summary>
    /// Stride length (one full cycle, two steps) for a ground speed: about 1.4 m at a 1.3 m/s stroll, 2.6 m at a 5.5 m/s run.
    /// </summary>
    public static float StrideLength(float speed) => Math.Clamp(0.85f + 0.32f * speed, 0.9f, 2.8f);

    /// <summary>
    /// Fraction of the cycle a foot spends on the deck. It is limited so the planted foot never travels further than
    /// <paramref name="maxHalfStance"/> ahead of or behind the hip (what the leg can reach). Faster gaits get a flight phase (running).
    /// </summary>
    public static float StanceFraction(float stride, float maxHalfStance = 0.36f) =>
        Math.Clamp(2f * maxHalfStance / MathF.Max(stride, 1e-3f), 0.22f, 0.62f);

    /// <summary>
    /// One foot over a gait cycle. <paramref name="phase"/> runs from 0 to 1: the foot touches down ahead of the hip at 0, is planted
    /// for <paramref name="stance"/> of the cycle while the body passes over it (it moves back exactly as far as the body moves forward),
    /// then swings forward with a lift. Returns the offset along the direction of travel (+ = ahead of the hip) and the lift.
    /// </summary>
    public static (float Along, float Lift) Foot(float phase, float stride, float stance, float liftHeight)
    {
        phase -= MathF.Floor(phase);
        float half = stride * stance * 0.5f;
        if (phase < stance) return (half - stride * phase, 0f);
        float s = (phase - stance) / (1f - stance); // 0..1 through the swing
        float eased = s * s * (3f - 2f * s);
        return (-half + 2f * half * eased, liftHeight * MathF.Sin(MathF.PI * s));
    }

    /// <summary>Gait state: phase advances by distance over stride, so planted feet never slide.</summary>
    public struct Gait
    {
        public float Phase;
        /// <summary>0 standing … 1 fully in the cycle; blends feet back to their rest spots when stopping.</summary>
        public float Blend;

        public void Advance(float dt, float speed)
        {
            Phase = (Phase + speed * dt / StrideLength(speed)) % 1f;
            float target = Math.Clamp(speed / 0.6f, 0f, 1f);
            float rate = dt * 5f;
            Blend = Blend < target ? MathF.Min(target, Blend + rate) : MathF.Max(target, Blend - rate);
        }
    }

    /// <summary>
    /// How far the hips shift back (m) as the head pitches down (rad, negative = down): bending at the waist the way you lean
    /// to see your boots, so the eye ends up ahead of the chest.
    /// </summary>
    public static float WaistLean(float pitch) => Math.Clamp(-pitch, 0f, 1.2f) / 1.2f * 0.16f;
}
