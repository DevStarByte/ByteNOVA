using System;
using ByteNOVA.Gameplay.Combat;
using ByteNOVA.Gameplay.Ships;
using ByteNOVA.Simulation.Ships;
using Godot;

namespace ByteNOVA.Networking.Replication;

/// <summary>
/// Station controls a seated co-op crew member sends the host as one byte (TD-086): the same keys the host's own
/// station input uses. The host applies one only if the crew member's seat role has that control (<see cref="CrewStations"/>).
/// </summary>
public static class CrewCommands
{
    static readonly (string Action, StationCommand Command)[] Keys =
    {
        ("power_balanced", StationCommand.PowerBalanced), ("power_shields", StationCommand.PowerShields), ("power_weapons", StationCommand.PowerWeapons),
        ("power_first_propulsion", StationCommand.FirstPropulsion), ("power_first_shields", StationCommand.FirstShields), ("power_first_systems", StationCommand.FirstSystems),
        ("lock_target", StationCommand.Lock), ("mode_nav", StationCommand.ModeNav), ("mode_scan", StationCommand.ModeScan),
        ("nav_next", StationCommand.NavNext), ("drive_toggle", StationCommand.DriveToggle), ("deploy_countermeasure", StationCommand.Decoy),
    };

    /// <summary>Client: the command this key press stands for at a seat of this role, if any.</summary>
    public static byte? FromInput(InputEvent e, StationRole role)
    {
        foreach (var (action, command) in Keys)
            if (e.IsActionPressed(action) && CrewStations.Allows(role, CrewStations.ControlOf(command))) return (byte)command;
        return null;
    }

    /// <summary>Host: applies a crew member's command to the shared ship. Unknown bytes and controls the role lacks are ignored.</summary>
    public static bool Apply(ShipController ship, CombatWorld combat, NavigationComputer? nav, StationRole role, byte value)
    {
        if (!Enum.IsDefined(typeof(StationCommand), value)) return false;
        var command = (StationCommand)value;
        if (!CrewStations.Allows(role, CrewStations.ControlOf(command))) return false;
        var s = ship.State;
        switch (command)
        {
            case StationCommand.PowerBalanced: s.PowerMode = PowerMode.Balanced; break;
            case StationCommand.PowerShields: s.PowerMode = PowerMode.Shields; break;
            case StationCommand.PowerWeapons: s.PowerMode = PowerMode.Weapons; break;
            case StationCommand.FirstPropulsion: s.PrioritisePower(PowerTier.Propulsion); break;
            case StationCommand.FirstShields: s.PrioritisePower(PowerTier.Shields); break;
            case StationCommand.FirstSystems: s.PrioritisePower(PowerTier.Systems); break;
            case StationCommand.Lock:
                if (s.Sensors.LockStatus != Simulation.Combat.LockStatus.None) s.Sensors.ClearLock();
                else combat.BeginLock(ship);
                break;
            case StationCommand.ModeNav: s.SetMode(s.Mode == ShipMode.Nav ? ShipMode.Flight : ShipMode.Nav); break;
            case StationCommand.ModeScan: s.SetMode(s.Mode == ShipMode.Scan ? ShipMode.Flight : ShipMode.Scan); break;
            case StationCommand.NavNext: nav?.SelectNext(); break;
            case StationCommand.DriveToggle: nav?.Toggle(); break;
            case StationCommand.Decoy: combat.DeployCountermeasure(ship); break;
        }
        return true;
    }
}
