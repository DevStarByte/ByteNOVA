using System;

namespace ByteNOVA.Simulation.Ships;

/// <summary>
/// An airlock chamber that cycles (TD-086): its own pressure zone, an inner pressure door to the rest of the ship and an
/// outer hatch to space. Out: the inner door shuts and locks, a pump draws the chamber's air back into the reserve down
/// to <see cref="AirlockDefinition.VentBelowPa"/>, the rest vents, and only then may the outer hatch open. In: the
/// outer hatch is shut, air from the reserve fills the chamber to nominal pressure and the inner door unlocks.
/// The pump and fill run on essential power. Without any (a dead ship) the manual valves still work (TD-083): pumping down
/// vents the chamber's air overboard at once, and cycling in unlocks the inner door so the chamber fills through it.
/// The outer hatch is a real door: it opens only at vacuum, and the chamber refills only once it is shut again.
/// </summary>
public sealed class AirlockCycle
{
    public enum Phase { Pressurised, PumpingDown, Vacuum, Repressurising }

    public string Id { get; }
    public CabinZone Zone { get; }
    public CabinDoor InnerDoor { get; }
    public AirlockDefinition Definition { get; }
    public Phase State { get; private set; }
    readonly CabinAtmosphere _air;

    public AirlockCycle(AirlockDefinition definition, CabinAtmosphere air)
    {
        Definition = definition;
        Id = definition.Id;
        _air = air;
        Zone = air.Zone(definition.Zone) ?? throw new InvalidOperationException($"Airlock '{definition.Id}': no zone '{definition.Zone}'");
        InnerDoor = air.Door(definition.InnerDoor) ?? throw new InvalidOperationException($"Airlock '{definition.Id}': no door '{definition.InnerDoor}'");
    }

    /// <summary>The outer hatch may open: the chamber is at vacuum.</summary>
    public bool OuterOpenable => State == Phase.Vacuum;
    /// <summary>The outer hatch stands open.</summary>
    public bool OuterOpen { get; private set; }

    /// <summary>
    /// Opens the outer hatch. False unless the chamber is at vacuum, or (<paramref name="outsidePressurised"/>, docked in a
    /// pressurised hangar) still at pressure: then there is nothing to cycle against.
    /// </summary>
    public bool OpenOuter(bool outsidePressurised = false) => OuterOpen = OuterOpenable || outsidePressurised && State == Phase.Pressurised;

    public void CloseOuter() => OuterOpen = false;

    /// <summary>Starts cycling out (inner door shuts and locks). False unless pressurised.</summary>
    public bool CycleOut()
    {
        if (State != Phase.Pressurised) return false;
        InnerDoor.Open = false;
        InnerDoor.Locked = true;
        State = Phase.PumpingDown;
        return true;
    }

    /// <summary>Starts cycling in from vacuum (refill). False unless at vacuum with the outer hatch shut.</summary>
    public bool CycleIn()
    {
        if (State != Phase.Vacuum || OuterOpen) return false;
        State = Phase.Repressurising;
        return true;
    }

    /// <param name="power">Essential-tier satisfaction, 0..1 (the pump's and valves' power).</param>
    public void Step(float dt, float power)
    {
        if (!(dt > 0f) || !float.IsFinite(dt)) return;
        power = Math.Clamp(power, 0f, 1f);
        switch (State)
        {
            case Phase.PumpingDown:
                if (InnerDoor.OpenFraction > 0f) return; // still closing
                if (Zone.PressurePa > Definition.VentBelowPa && power > 0f) { _air.PumpToReserve(Zone, Definition.PumpKgPerS * power * dt); return; }
                _air.Vent(Zone); // the last few kPa go overboard
                State = Phase.Vacuum;
                break;
            case Phase.Repressurising:
                if (power <= 0f) // manual: unlocked, the chamber fills from the cabin through the inner door
                {
                    InnerDoor.Locked = false;
                    State = Phase.Pressurised;
                    break;
                }
                _air.FillFromReserve(Zone, Definition.RepressKgPerS * power * dt);
                if (Zone.AirMassKg < Zone.NominalMassKg * 0.999f) return; // filling (an empty reserve holds it here, door locked)
                InnerDoor.Locked = false;
                State = Phase.Pressurised;
                break;
        }
        Zone.Cycling = State != Phase.Pressurised;
    }

    /// <summary>After a load: the chamber's air says where the cycle stands (an empty chamber waits at vacuum).</summary>
    public void Settle()
    {
        bool empty = Zone.PressurePa <= Definition.VentBelowPa;
        State = empty ? Phase.Vacuum : Phase.Pressurised;
        Zone.Cycling = empty;
        InnerDoor.Locked = empty;
        if (empty) InnerDoor.Open = false;
    }
}

/// <summary>Ship data: an airlock in the cabin (<c>cabin.airlocks</c>).</summary>
public sealed class AirlockDefinition
{
    public string Id { get; set; } = "";
    /// <summary>The chamber's pressure zone.</summary>
    public string Zone { get; set; } = "";
    /// <summary>The pressure door between the chamber and the ship.</summary>
    public string InnerDoor { get; set; } = "";
    public float PumpKgPerS { get; set; }
    /// <summary>Below this the pump stops and the rest is vented, Pa.</summary>
    public float VentBelowPa { get; set; } = 5000f;
    public float RepressKgPerS { get; set; }
}
