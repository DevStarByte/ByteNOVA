using System;
using System.Collections.Generic;
using System.Numerics;

namespace ByteNOVA.Simulation.Combat;

public struct Projectile
{
    public Vector3 Position;
    public Vector3 Velocity;
    public float Damage;
    public float Age;
    public float Lifetime;
    public int OwnerId;
    /// <summary>Energy bolt rather than a ballistic round (presentation only).</summary>
    public bool Energy;
}

/// <summary>Something projectiles can hit: an oriented box (the hull bounds) at its world pose as the tick starts, and how it moves.</summary>
public readonly record struct HitTarget(int Id, Vector3 Position, Quaternion Rotation, Vector3 HalfExtents, Vector3 Velocity = default);

/// <summary>A sphere rounds stop at (rocks) or AI pilots steer around (rocks, ships, stations); Velocity only matters for steering.</summary>
public readonly record struct Obstacle(Vector3 Center, float Radius, Vector3 Velocity = default);

/// <summary>A projectile impact. LocalPoint is in the target's frame (ship-local), ready for hull-section routing.</summary>
public readonly record struct ProjectileHit(int TargetId, int OwnerId, Vector3 LocalPoint, float Damage);

/// <summary>
/// Deterministic ballistic projectiles: straight-line Newtonian flight, swept segment-vs-box hit tests so fast rounds
/// cannot tunnel through thin targets. Same inputs in the same order always give the same hits.
/// The sweep is relative to the target's own motion: in orbit a ship covers several of its lengths in one tick.
/// shortcut: a target's rotation within a tick is ignored, and rocks count as standing still.
/// </summary>
public sealed class ProjectileSystem
{
    readonly List<Projectile> _live = new();

    public IReadOnlyList<Projectile> Live => _live;

    public void Spawn(in Projectile projectile) => _live.Add(projectile);

    /// <summary>Floating-origin shift: every round moves by -<paramref name="by"/>.</summary>
    public void Shift(Vector3 by)
    {
        for (int i = 0; i < _live.Count; i++) { var p = _live[i]; p.Position -= by; _live[i] = p; }
    }

    public void Clear() => _live.Clear();

    /// <param name="obstacleHits">World points where rounds struck an obstacle (for effects); optional.</param>
    // shortcut: every round tests every obstacle (600 rocks × tens of rounds is cheap); add a spatial grid for big fields.
    public void Step(float dt, ReadOnlySpan<HitTarget> targets, List<ProjectileHit> hits,
                     ReadOnlySpan<Obstacle> obstacles = default, List<Vector3>? obstacleHits = null)
    {
        if (!(dt > 0f) || !float.IsFinite(dt)) return;
        for (int i = _live.Count - 1; i >= 0; i--)
        {
            var p = _live[i];
            var from = p.Position;
            var to = from + p.Velocity * dt;

            float bestT = float.MaxValue;
            int bestTarget = -1;
            Vector3 bestLocal = default;
            foreach (var target in targets)
            {
                if (target.Id == p.OwnerId) continue;
                if (SegmentHitsBox(from, to - target.Velocity * dt, target, out float t, out var local) && t < bestT)
                    (bestT, bestTarget, bestLocal) = (t, target.Id, local);
            }

            float bestObstacleT = float.MaxValue;
            foreach (var obstacle in obstacles)
                if (SegmentHitsSphere(from, to, obstacle, out float t) && t < bestObstacleT) bestObstacleT = t;
            if (bestObstacleT < bestT)
            {
                obstacleHits?.Add(from + (to - from) * bestObstacleT);
                _live.RemoveAt(i);
                continue;
            }

            if (bestTarget >= 0)
            {
                hits.Add(new ProjectileHit(bestTarget, p.OwnerId, bestLocal, p.Damage));
                _live.RemoveAt(i);
                continue;
            }

            p.Position = to;
            p.Age += dt;
            if (p.Age >= p.Lifetime) _live.RemoveAt(i);
            else _live[i] = p;
        }
    }

    /// <summary>First intersection t ∈ [0, 1] of segment [from, to] with a sphere (a segment starting inside counts at t = 0).</summary>
    public static bool SegmentHitsSphere(Vector3 from, Vector3 to, in Obstacle sphere, out float t)
    {
        var d = to - from;
        var m = from - sphere.Center;
        float c = Vector3.Dot(m, m) - sphere.Radius * sphere.Radius;
        t = 0f;
        if (c <= 0f) return true;
        float a = Vector3.Dot(d, d);
        float b = Vector3.Dot(m, d);
        if (a < 1e-12f || b > 0f) return false; // not moving, or moving away
        float disc = b * b - a * c;
        if (disc < 0f) return false;
        t = (-b - MathF.Sqrt(disc)) / a;
        return t <= 1f;
    }

    /// <summary>Slab test of segment [from, to] against the target's oriented box. t ∈ [0, 1] along the segment.</summary>
    public static bool SegmentHitsBox(Vector3 from, Vector3 to, in HitTarget target, out float t, out Vector3 localHit)
    {
        var inverse = Quaternion.Conjugate(target.Rotation);
        var a = Vector3.Transform(from - target.Position, inverse);
        var b = Vector3.Transform(to - target.Position, inverse);
        var d = b - a;
        float tMin = 0f, tMax = 1f;
        for (int axis = 0; axis < 3; axis++)
        {
            float start = a[axis], dir = d[axis], half = target.HalfExtents[axis];
            if (MathF.Abs(dir) < 1e-9f)
            {
                if (start < -half || start > half) { t = 0f; localHit = default; return false; }
                continue;
            }
            float t1 = (-half - start) / dir, t2 = (half - start) / dir;
            if (t1 > t2) (t1, t2) = (t2, t1);
            tMin = MathF.Max(tMin, t1);
            tMax = MathF.Min(tMax, t2);
            if (tMin > tMax) { t = 0f; localHit = default; return false; }
        }
        t = tMin;
        localHit = a + d * tMin;
        return true;
    }
}
