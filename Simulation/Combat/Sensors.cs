using System;
using System.Collections.Generic;
using System.Numerics;
using ByteNOVA.Simulation.Ships;

namespace ByteNOVA.Simulation.Combat;

/// <summary>What sensors can see of another entity this tick (world frame).</summary>
public readonly record struct SensorTarget(int Id, Vector3 Position, Vector3 Velocity, float Signature);

public readonly record struct Contact(int Id, Vector3 Position, Vector3 Velocity, float Distance);

public enum LockStatus { None, Locking, Locked }

/// <summary>
/// One ship's sensor picture and lock computer. Detection: distance ≤ sensor range × target signature.
/// Locking needs the target inside the lock cone for the sensor's lock time; once locked it holds anywhere in range
/// (the cone check only applies while locking).
/// </summary>
public sealed class SensorPicture
{
    readonly List<Contact> _contacts = new();
    readonly ShipEventLog? _events;

    public SensorPicture(ShipEventLog? events = null) => _events = events;

    public IReadOnlyList<Contact> Contacts => _contacts;
    public int? LockTargetId { get; private set; }
    public LockStatus LockStatus { get; private set; }
    /// <summary>0..1 while locking, 1 when locked.</summary>
    public float LockProgress { get; private set; }

    public Contact? LockedContact => LockTargetId is { } id ? Find(id) : null;

    public void Update(int selfId, Vector3 position, Vector3 forward, float range, ReadOnlySpan<SensorTarget> targets,
                       float lockTimeS, float lockConeDeg, float dt)
    {
        _contacts.Clear();
        foreach (var target in targets)
        {
            if (target.Id == selfId) continue;
            float distance = Vector3.Distance(position, target.Position);
            if (distance <= range * target.Signature)
                _contacts.Add(new Contact(target.Id, target.Position, target.Velocity, distance));
        }

        if (LockTargetId is not { } lockId) return;
        var contact = Find(lockId);
        bool valid = contact is { } c && (LockStatus == LockStatus.Locked || InCone(position, forward, c.Position, lockConeDeg));
        if (!valid) { ClearLock(); return; }
        if (LockStatus == LockStatus.Locking && dt > 0f)
        {
            LockProgress = MathF.Min(1f, LockProgress + dt / lockTimeS);
            if (LockProgress >= 1f)
            {
                LockStatus = LockStatus.Locked;
                _events?.Add(new ShipEvent(ShipEventKind.LockAcquired, TargetId: lockId));
            }
        }
    }

    /// <summary>Starts locking the contact closest to the nose within the lock cone. Returns false if none qualifies.</summary>
    /// <param name="eligible">Optional filter on contact ids (e.g. hostiles only); null = any contact.</param>
    public bool BeginLock(Vector3 position, Vector3 forward, float lockConeDeg, Func<int, bool>? eligible = null)
    {
        Contact? best = null;
        float bestDot = -2f;
        foreach (var c in _contacts)
        {
            if (eligible != null && !eligible(c.Id)) continue;
            if (!InCone(position, forward, c.Position, lockConeDeg)) continue;
            float dot = Vector3.Dot(Vector3.Normalize(forward), Vector3.Normalize(c.Position - position));
            if (dot > bestDot) (best, bestDot) = (c, dot);
        }
        if (best is not { } chosen) return false;
        LockTargetId = chosen.Id;
        LockStatus = LockStatus.Locking;
        LockProgress = 0f;
        _events?.Add(new ShipEvent(ShipEventKind.LockStarted, TargetId: chosen.Id));
        return true;
    }

    /// <summary>A co-op client's sensors show the host's lock (TD-092).</summary>
    public void Mirror(int? targetId, LockStatus status, float progress) => (LockTargetId, LockStatus, LockProgress) = (targetId, status, progress);

    public void ClearLock()
    {
        if (LockTargetId is { } id) _events?.Add(new ShipEvent(ShipEventKind.LockLost, TargetId: id));
        LockTargetId = null;
        LockStatus = LockStatus.None;
        LockProgress = 0f;
    }

    Contact? Find(int id)
    {
        foreach (var c in _contacts) if (c.Id == id) return c;
        return null;
    }

    static bool InCone(Vector3 position, Vector3 forward, Vector3 target, float coneDeg)
    {
        var to = target - position;
        float length = to.Length();
        if (length < 1e-3f) return true;
        return Vector3.Dot(Vector3.Normalize(forward), to / length) >= MathF.Cos(coneDeg * MathF.PI / 180f);
    }
}

public static class Gunnery
{
    /// <summary>
    /// Where to aim so a projectile (inheriting the shooter's velocity) meets a constant-velocity target.
    /// Solves |r + v·t| = s·t for the smallest positive t (r, v relative to the shooter). Null if unreachable.
    /// </summary>
    public static Vector3? LeadPoint(Vector3 shooterPosition, Vector3 shooterVelocity, Vector3 targetPosition, Vector3 targetVelocity, float projectileSpeed)
    {
        var r = targetPosition - shooterPosition;
        var v = targetVelocity - shooterVelocity;
        float a = Vector3.Dot(v, v) - projectileSpeed * projectileSpeed;
        float b = 2f * Vector3.Dot(r, v);
        float c = Vector3.Dot(r, r);
        float t;
        if (MathF.Abs(a) < 1e-6f)
        {
            if (MathF.Abs(b) < 1e-6f) return null;
            t = -c / b;
        }
        else
        {
            float disc = b * b - 4f * a * c;
            if (disc < 0f) return null;
            float sq = MathF.Sqrt(disc);
            float t1 = (-b - sq) / (2f * a), t2 = (-b + sq) / (2f * a);
            t = MathF.Min(t1, t2) > 0f ? MathF.Min(t1, t2) : MathF.Max(t1, t2);
        }
        if (!(t > 0f)) return null;
        return shooterPosition + r + v * t; // aim point in the shooter's frame of motion, expressed as a world position
    }
}
