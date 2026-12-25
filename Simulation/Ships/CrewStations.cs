namespace ByteNOVA.Simulation.Ships;

/// <summary>What a crew seat is for (TD-086).</summary>
public enum StationRole : byte { Pilot, CoPilot, Gunner, Engineer }

/// <summary>A ship control a seated crew member may or may not work from their station.</summary>
public enum StationControl
{
    Flight, FixedWeapons, Missiles, Countermeasures, Lock, Mode, Nav, Dock, Power, Turret,
}

/// <summary>A station control as one command (what co-op crew send the host, TD-086).</summary>
public enum StationCommand : byte
{
    PowerBalanced, PowerShields, PowerWeapons, FirstPropulsion, FirstShields, FirstSystems,
    Lock, ModeNav, ModeScan, NavNext, DriveToggle, Decoy,
}

/// <summary>
/// Which controls each station has (TD-086). The pilot keeps everything a one-seat ship needs (the Kestrel has only a
/// pilot seat) except a turret; the co-pilot runs sensors and lock, operating mode, navigation, power and decoys; the
/// gunner has only the turret; the engineer has power. Two seats may share a control (the pilot and co-pilot both lock):
/// each acts on the same ship state, so the last input wins, as with shared controls in a real cockpit.
/// </summary>
public static class CrewStations
{
    public static bool Allows(StationRole role, StationControl control) => role switch
    {
        StationRole.Pilot => control != StationControl.Turret,
        StationRole.CoPilot => control is StationControl.Lock or StationControl.Mode or StationControl.Nav or StationControl.Power or StationControl.Countermeasures,
        StationRole.Gunner => control == StationControl.Turret,
        StationRole.Engineer => control == StationControl.Power,
        _ => false,
    };

    /// <summary>The control a command works (the host checks the sender's seat has it).</summary>
    public static StationControl ControlOf(StationCommand command) => command switch
    {
        <= StationCommand.FirstSystems => StationControl.Power,
        StationCommand.Lock => StationControl.Lock,
        StationCommand.ModeNav or StationCommand.ModeScan => StationControl.Mode,
        StationCommand.NavNext or StationCommand.DriveToggle => StationControl.Nav,
        _ => StationControl.Countermeasures,
    };
}
