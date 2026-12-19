using System.Collections.Generic;
using System.Numerics;

namespace ByteNOVA.Simulation.Ships;

public enum ShipEventKind
{
    /// <summary>Shields absorbed (part of) a hit. Amount = damage absorbed.</summary>
    ShieldHit,
    /// <summary>Damage reached the hull. Amount = hull damage; Slot = component hit, if any.</summary>
    HullHit,
    /// <summary>Shield charge was knocked to zero by damage.</summary>
    ShieldsDown,
    /// <summary>Hull integrity reached zero. Raised once.</summary>
    Destroyed,
    /// <summary>A weapon fired. Slot = weapon slot, LocalPoint = muzzle.</summary>
    WeaponFired,
    LockStarted,
    LockAcquired,
    LockLost,
    /// <summary>The power bus started (or stopped) shedding load or throttling propulsion.</summary>
    BrownoutStarted,
    BrownoutEnded,
    /// <summary>A missile left a rack. Slot = rack slot, LocalPoint = launch point, TargetId = target ship id.</summary>
    MissileLaunched,
    /// <summary>A decoy was released. Slot = dispenser slot.</summary>
    CountermeasureDeployed,
}

/// <summary>
/// Something presentation may want to show or play. LocalPoint is ship-local. SourceId is the attacking ship's id for hits
/// (-1 when unknown), TargetId the contact id for lock events.
/// </summary>
public readonly record struct ShipEvent(ShipEventKind Kind, Vector3 LocalPoint = default, float Amount = 0f, string? Slot = null,
                                        int SourceId = -1, int TargetId = -1);

/// <summary>Bounded event buffer owned by a ship. The consumer drains it once per tick.</summary>
public sealed class ShipEventLog
{
    /// <summary>Upper bound so an undrained ship (headless sim, tests) can't grow without limit; oldest events are dropped.</summary>
    public const int Capacity = 256;

    readonly List<ShipEvent> _events = new();

    public IReadOnlyList<ShipEvent> Pending => _events;

    public void Add(in ShipEvent e)
    {
        if (_events.Count >= Capacity) _events.RemoveAt(0);
        _events.Add(e);
    }

    /// <summary>Copies pending events into <paramref name="into"/> and clears the buffer.</summary>
    public void DrainTo(List<ShipEvent> into)
    {
        into.AddRange(_events);
        _events.Clear();
    }
}
