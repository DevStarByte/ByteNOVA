using System;
using System.Collections.Generic;
using System.Numerics;
using ByteNOVA.Simulation.Ships;

namespace ByteNOVA.Simulation.Combat;

public struct Missile
{
    public Vector3 Position;
    public Vector3 Velocity;
    /// <summary>Unit thrust/seeker axis.</summary>
    public Vector3 Heading;
    public int OwnerId;
    /// <summary>Ship being homed on, or -1 once the seeker has lost it.</summary>
    public int TargetId;
    /// <summary>Decoy that seduced the seeker, or -1.</summary>
    public int DecoyId;
    public float Age;
    public float Damage, Acceleration, BurnTime, Lifetime, Fuse, SeekerCos;
    public readonly bool Burning => Age < BurnTime;
}

public struct Decoy
{
    public int Id;
    public int OwnerId;
    public Vector3 Position;
    public Vector3 Velocity;
    public float Age;
    public float Lifetime;
}

/// <summary>Something a seeker can home on: a ship's position and velocity this tick.</summary>
public readonly record struct MissileTrack(int Id, Vector3 Position, Vector3 Velocity);

/// <summary>A missile went off. TargetId -1: harmless (decoy, rock, or self-destruct at end of life).</summary>
public readonly record struct Detonation(int TargetId, int OwnerId, Vector3 Position, float Damage);

/// <summary>
/// Deterministic guided missiles and decoys. Guidance is proportional navigation (lateral acceleration ∝ closing speed ×
/// line-of-sight rate) with the rest of the motor's thrust spent closing along the line of sight. The proximity fuse is a
/// swept test in the target's frame, so fast closures cannot pass through the fuse radius between ticks.
/// Same inputs in the same order (including the seed) always give the same detonations.
/// </summary>
public sealed class MissileSystem
{
    public const float NavigationConstant = 4f;
    /// <summary>Floor on closing speed in the guidance law, so a just-launched missile still steers.</summary>
    public const float MinClosingSpeed = 200f;

    readonly List<Missile> _missiles = new();
    readonly List<Decoy> _decoys = new();
    readonly Random _rng;
    int _nextDecoyId;

    public MissileSystem(int seed = 1) => _rng = new Random(seed);

    public IReadOnlyList<Missile> Live => _missiles;
    public IReadOnlyList<Decoy> Decoys => _decoys;

    /// <summary>Floating-origin shift: every missile and decoy moves by -<paramref name="by"/>.</summary>
    public void Shift(Vector3 by)
    {
        for (int i = 0; i < _missiles.Count; i++) { var m = _missiles[i]; m.Position -= by; _missiles[i] = m; }
        for (int i = 0; i < _decoys.Count; i++) { var d = _decoys[i]; d.Position -= by; _decoys[i] = d; }
    }

    public void Launch(Vector3 position, Vector3 velocity, Vector3 heading, int ownerId, int targetId, MissileRackDefinition spec)
    {
        _missiles.Add(new Missile
        {
            Position = position,
            Velocity = velocity,
            Heading = heading.LengthSquared() > 1e-6f ? Vector3.Normalize(heading) : -Vector3.UnitZ,
            OwnerId = ownerId,
            TargetId = targetId,
            DecoyId = -1,
            Damage = spec.Damage,
            Acceleration = spec.AccelerationMps2,
            BurnTime = spec.BurnTimeS,
            Lifetime = spec.LifetimeS,
            Fuse = spec.ProximityFuseM,
            SeekerCos = MathF.Cos(spec.SeekerConeDeg * MathF.PI / 180f),
        });
    }

    /// <summary>
    /// Releases a decoy. Every missile homing on <paramref name="ownerId"/> whose seeker can see the decoy is seduced with
    /// probability <paramref name="effectiveness"/> (one roll per missile per decoy).
    /// </summary>
    public void DeployDecoy(int ownerId, Vector3 position, Vector3 velocity, float lifetime, float effectiveness)
    {
        var decoy = new Decoy { Id = _nextDecoyId++, OwnerId = ownerId, Position = position, Velocity = velocity, Lifetime = lifetime };
        _decoys.Add(decoy);
        for (int i = 0; i < _missiles.Count; i++)
        {
            var m = _missiles[i];
            if (m.TargetId != ownerId || m.DecoyId >= 0 || !Sees(m, position)) continue;
            if (_rng.NextSingle() < effectiveness) { m.DecoyId = decoy.Id; _missiles[i] = m; }
        }
    }

    /// <summary>Missiles homing on a ship (not seduced): count and nearest range, for warnings and AI.</summary>
    /// <summary>Where the nearest missile homing on this ship is (not decoyed), or null.</summary>
    public Vector3? NearestIncoming(int shipId, Vector3 shipPosition)
    {
        Vector3? at = null;
        float best = float.PositiveInfinity;
        foreach (var m in _missiles)
        {
            if (m.TargetId != shipId || m.DecoyId >= 0) continue;
            float d = Vector3.DistanceSquared(m.Position, shipPosition);
            if (d < best) (best, at) = (d, m.Position);
        }
        return at;
    }

    public (int Count, float NearestM) Incoming(int shipId, Vector3 shipPosition)
    {
        int count = 0;
        float nearest = float.PositiveInfinity;
        foreach (var m in _missiles)
        {
            if (m.TargetId != shipId || m.DecoyId >= 0) continue;
            count++;
            nearest = MathF.Min(nearest, Vector3.Distance(m.Position, shipPosition));
        }
        return (count, nearest);
    }

    public void Step(float dt, ReadOnlySpan<MissileTrack> ships, List<Detonation> detonations, ReadOnlySpan<Obstacle> obstacles = default)
    {
        if (!(dt > 0f) || !float.IsFinite(dt)) return;

        for (int i = _decoys.Count - 1; i >= 0; i--)
        {
            var d = _decoys[i];
            d.Age += dt;
            d.Position += d.Velocity * dt;
            if (d.Age >= d.Lifetime) _decoys.RemoveAt(i); else _decoys[i] = d;
        }

        for (int i = _missiles.Count - 1; i >= 0; i--)
        {
            var m = _missiles[i];
            m.Age += dt;
            bool hasTarget = TryTrack(m, ships, out var target);
            if (hasTarget && !Sees(m, target.Position)) { m.TargetId = -1; m.DecoyId = -1; hasTarget = false; } // seeker lost it

            if (m.Burning)
            {
                var accel = hasTarget ? Guidance(m, target) : m.Heading * m.Acceleration;
                if (accel.LengthSquared() > 1e-6f) m.Heading = Vector3.Normalize(accel);
                m.Velocity += accel * dt;
            }
            var from = m.Position;
            m.Position += m.Velocity * dt;

            if (hasTarget && FuseTriggers(from, m.Position, target, m.Fuse, dt, out var at))
            {
                detonations.Add(new Detonation(m.DecoyId >= 0 ? -1 : m.TargetId, m.OwnerId, at, m.DecoyId >= 0 ? 0f : m.Damage));
                _missiles.RemoveAt(i);
                continue;
            }
            bool rock = false;
            foreach (var o in obstacles)
            {
                if (!ProjectileSystem.SegmentHitsSphere(from, m.Position, o, out float t)) continue;
                detonations.Add(new Detonation(-1, m.OwnerId, Vector3.Lerp(from, m.Position, t), 0f));
                rock = true;
                break;
            }
            if (rock) { _missiles.RemoveAt(i); continue; }
            if (m.Age >= m.Lifetime)
            {
                detonations.Add(new Detonation(-1, m.OwnerId, m.Position, 0f)); // self-destruct
                _missiles.RemoveAt(i);
                continue;
            }
            _missiles[i] = m;
        }
    }

    bool TryTrack(in Missile m, ReadOnlySpan<MissileTrack> ships, out MissileTrack target)
    {
        if (m.DecoyId >= 0)
        {
            foreach (var d in _decoys)
                if (d.Id == m.DecoyId) { target = new MissileTrack(-1, d.Position, d.Velocity); return true; }
        }
        else if (m.TargetId >= 0)
        {
            foreach (var s in ships)
                if (s.Id == m.TargetId) { target = s; return true; }
        }
        target = default;
        return false;
    }

    static bool Sees(in Missile m, Vector3 point)
    {
        var to = point - m.Position;
        float len = to.Length();
        return len < 1e-3f || Vector3.Dot(to / len, m.Heading) >= m.SeekerCos;
    }

    /// <summary>Proportional navigation plus the remaining thrust along the line of sight.</summary>
    static Vector3 Guidance(in Missile m, in MissileTrack target)
    {
        var r = target.Position - m.Position;
        float r2 = r.LengthSquared();
        if (r2 < 1e-6f) return m.Heading * m.Acceleration;
        float range = MathF.Sqrt(r2);
        var los = r / range;
        var vRel = target.Velocity - m.Velocity;
        var losRate = Vector3.Cross(r, vRel) / r2;
        float closing = MathF.Max(MinClosingSpeed, -Vector3.Dot(los, vRel));
        var lateral = NavigationConstant * closing * Vector3.Cross(losRate, los);
        float lat = lateral.Length();
        float max = m.Acceleration;
        if (lat > max) { lateral *= max / lat; lat = max; }
        return lateral + los * MathF.Sqrt(max * max - lat * lat);
    }

    /// <summary>Closest approach over the tick, in the target's frame (target assumed to move uniformly within the tick).</summary>
    static bool FuseTriggers(Vector3 from, Vector3 to, in MissileTrack target, float fuse, float dt, out Vector3 at)
    {
        var a = from - (target.Position - target.Velocity * dt);
        var b = to - target.Position;
        var ab = b - a;
        float len2 = ab.LengthSquared();
        float t = len2 > 1e-9f ? Math.Clamp(-Vector3.Dot(a, ab) / len2, 0f, 1f) : 1f;
        var closest = a + ab * t;
        at = target.Position + closest;
        return closest.LengthSquared() <= fuse * fuse;
    }
}
