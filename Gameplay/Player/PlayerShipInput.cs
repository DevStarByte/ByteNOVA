using System;
using ByteNOVA.Gameplay.Ships;
using ByteNOVA.Simulation.Flight;
using Godot;

namespace ByteNOVA.Gameplay.Player;

/// <summary>
/// Pilot controls: keyboard/mouse → <see cref="FlightCommand"/>. Only <see cref="Active"/> while the
/// player sits in the pilot seat. Mouse drives a virtual joystick whose offset is the rotation rate demand.
/// </summary>
public partial class PlayerShipInput : Node
{
    [Export] public ShipController Ship { get; set; } = null!;
    [Export] public Combat.CombatWorld Combat { get; set; } = null!;
    /// <summary>Stick travel per pixel of mouse motion (stick radius = 1).</summary>
    [Export] public float MouseSensitivity { get; set; } = 0.003f;
    [Export] public float StickDeadzone { get; set; } = 0.05f;

    /// <summary>X = yaw right, Y = pitch up, length ≤ 1.</summary>
    public Vector2 VirtualStick { get; private set; }

    bool _active;
    public bool Active
    {
        get => _active;
        set
        {
            _active = value;
            VirtualStick = Vector2.Zero;
            if (!value)
            {
                Ship.Command = default;
                Combat.SetFiring(Ship, false);
            }
        }
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (!Active || GetTree().Paused) return;
        if (e is InputEventMouseMotion motion)
        {
            if (Input.MouseMode == Input.MouseModeEnum.Captured && !Input.IsActionPressed("free_look"))
            {
                float invert = Core.Config.GameSettings.InvertY ? -1f : 1f;
                VirtualStick = (VirtualStick + new Vector2(motion.Relative.X, motion.Relative.Y * -invert) * (MouseSensitivity * Core.Config.GameSettings.LookSensitivity)).LimitLength(1f);
            }
        }
        else if (e.IsActionPressed("recenter_stick")) VirtualStick = Vector2.Zero;
        else if (e.IsActionPressed("toggle_flight_assist")) Ship.FlightAssist = !Ship.FlightAssist;
        else if (e.IsActionPressed("power_balanced")) Ship.State.PowerMode = Simulation.Ships.PowerMode.Balanced;
        else if (e.IsActionPressed("power_shields")) Ship.State.PowerMode = Simulation.Ships.PowerMode.Shields;
        else if (e.IsActionPressed("power_weapons")) Ship.State.PowerMode = Simulation.Ships.PowerMode.Weapons;
        else if (e.IsActionPressed("power_first_propulsion")) Ship.State.PrioritisePower(Simulation.Ships.PowerTier.Propulsion);
        else if (e.IsActionPressed("power_first_shields")) Ship.State.PrioritisePower(Simulation.Ships.PowerTier.Shields);
        else if (e.IsActionPressed("power_first_systems")) Ship.State.PrioritisePower(Simulation.Ships.PowerTier.Systems);
        else if (e.IsActionPressed("cycle_weapon_group")) Ship.State.CycleWeaponGroup();
        else if (e.IsActionPressed("mode_nav")) ToggleMode(Simulation.Ships.ShipMode.Nav);
        else if (e.IsActionPressed("mode_scan")) ToggleMode(Simulation.Ships.ShipMode.Scan);
        else if (e.IsActionPressed("mode_mining")) ToggleMode(Simulation.Ships.ShipMode.Mining);
        else if (e.IsActionPressed("dock_toggle")) NearestPort()?.Toggle(Ship);
        else if (e.IsActionPressed("launch_missile")) Combat.LaunchMissile(Ship);
        else if (e.IsActionPressed("deploy_countermeasure")) Combat.DeployCountermeasure(Ship);
        else if (e.IsActionPressed("lock_target"))
        {
            if (Ship.State.Sensors.LockStatus != Simulation.Combat.LockStatus.None) Ship.State.Sensors.ClearLock();
            else Combat.BeginLock(Ship);
        }
    }

    public override void _PhysicsProcess(double delta)
    {
        if (!Active) return;
        bool trigger = Input.MouseMode == Input.MouseModeEnum.Captured && Input.IsActionPressed("fire_primary");
        Combat.SetFiring(Ship, trigger);
        Ship.State.MiningLaserOn = trigger; // cuts only in Mining mode
        var stick = VirtualStick.Length() < StickDeadzone ? Vector2.Zero : VirtualStick;
        float pitchUp = Math.Clamp(stick.Y + Input.GetAxis("pitch_down", "pitch_up"), -1f, 1f);
        float yawRight = Math.Clamp(stick.X + Input.GetAxis("yaw_left", "yaw_right"), -1f, 1f);
        float rollRight = Input.GetAxis("roll_left", "roll_right");

        Ship.Command = new FlightCommand(
            new(Input.GetAxis("thrust_left", "thrust_right"), Input.GetAxis("thrust_down", "thrust_up"), Input.GetAxis("thrust_forward", "thrust_back")),
            new(pitchUp, -yawRight, -rollRight)); // +Y is yaw left, +Z is roll left in the ship frame
    }

    /// <summary>The pad we're clamped to, else the nearest pad in docking range.</summary>
    public Ships.DockingPort? NearestPort()
    {
        if (Ship.DockedAt != null) return Ship.DockedAt;
        Ships.DockingPort? best = null;
        foreach (var node in GetTree().GetNodesInGroup(Ships.DockingPort.Group))
            if (node is Ships.DockingPort port && port.InRange(Ship) && (best == null || port.GlobalPosition.DistanceTo(Ship.GlobalPosition) < best.GlobalPosition.DistanceTo(Ship.GlobalPosition)))
                best = port;
        return best;
    }

    void ToggleMode(Simulation.Ships.ShipMode mode)
    {
        if (Ship.State.Mode == mode) mode = Simulation.Ships.ShipMode.Flight;
        Ship.State.SetMode(mode);
    }
}
