using System;
using ByteNOVA.Gameplay.Ships;
using ByteNOVA.Simulation.Flight;
using ByteNOVA.Simulation.Ships;
using Godot;

namespace ByteNOVA.Gameplay.Player;

/// <summary>
/// Station controls: keyboard/mouse → the controls of the seat the player sits in (TD-086). Only <see cref="Active"/> while
/// seated; each control is honoured only if the seat's role has it (<see cref="CrewStations"/>). At the pilot seat the
/// mouse drives a virtual joystick whose offset is the rotation rate demand; at a turret it trains the turret.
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

    /// <summary>The seat the player works from (its role decides which controls apply); null = the pilot seat's role.</summary>
    public Interaction.PilotSeat? Seat { get; set; }
    public Simulation.Ships.StationRole Role => Seat?.Role ?? Simulation.Ships.StationRole.Pilot;
    /// <summary>Whether the current seat may work this control.</summary>
    public bool Allows(Simulation.Ships.StationControl control) => Active && Simulation.Ships.CrewStations.Allows(Role, control);
    Interaction.TurretSeat? Turret => Seat as Interaction.TurretSeat;
    /// <summary>Gunner's line of sight, ship frame (yaw left +, pitch up +), rad.</summary>
    Vector2 _turretAim;

    bool _active;
    public bool Active
    {
        get => _active;
        set
        {
            _active = value;
            VirtualStick = Vector2.Zero;
            if (Turret?.Turret is { } t) _turretAim = new Vector2(t.Yaw, t.Pitch);
            if (!value)
            {
                if (Role == Simulation.Ships.StationRole.Pilot) Ship.Command = default;
                Combat.SetFiring(Ship, false);
                if (Turret?.Turret is { } turret) Combat.SetTurretFiring(Ship, turret, false);
            }
        }
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (!Active || GetTree().Paused) return;
        if (e is InputEventMouseMotion motion)
        {
            if (Input.MouseMode != Input.MouseModeEnum.Captured || Input.IsActionPressed("free_look")) return;
            float invert = Core.Config.GameSettings.InvertY ? -1f : 1f;
            var d = new Vector2(motion.Relative.X, motion.Relative.Y * -invert) * Core.Config.GameSettings.LookSensitivity;
            if (Allows(StationControl.Flight)) VirtualStick = (VirtualStick + d * MouseSensitivity).LimitLength(1f);
            else if (Allows(StationControl.Turret) && Turret?.Turret is { } t)
            {
                // A geared hand crank of a sight: 0.0025 rad per pixel, the same feel as looking around on foot.
                _turretAim = new Vector2(Mathf.Wrap(_turretAim.X - d.X * 0.0025f, -Mathf.Pi, Mathf.Pi), Mathf.Clamp(_turretAim.Y + d.Y * 0.0025f, -1.5f, 1.5f));
                t.Aim(_turretAim.X, _turretAim.Y);
                _turretAim = new Vector2(t.AimYaw, t.AimPitch); // the turret's limits stop the crank
            }
            return;
        }
        bool Pressed(string action, StationControl control) => e.IsActionPressed(action) && Allows(control);
        if (Pressed("recenter_stick", StationControl.Flight)) VirtualStick = Vector2.Zero;
        else if (Pressed("toggle_flight_assist", StationControl.Flight)) Ship.FlightAssist = !Ship.FlightAssist;
        else if (Pressed("power_balanced", StationControl.Power)) Ship.State.PowerMode = PowerMode.Balanced;
        else if (Pressed("power_shields", StationControl.Power)) Ship.State.PowerMode = PowerMode.Shields;
        else if (Pressed("power_weapons", StationControl.Power)) Ship.State.PowerMode = PowerMode.Weapons;
        else if (Pressed("power_first_propulsion", StationControl.Power)) Ship.State.PrioritisePower(PowerTier.Propulsion);
        else if (Pressed("power_first_shields", StationControl.Power)) Ship.State.PrioritisePower(PowerTier.Shields);
        else if (Pressed("power_first_systems", StationControl.Power)) Ship.State.PrioritisePower(PowerTier.Systems);
        else if (Pressed("cycle_weapon_group", StationControl.FixedWeapons)) Ship.State.CycleWeaponGroup();
        else if (Pressed("mode_nav", StationControl.Mode)) ToggleMode(ShipMode.Nav);
        else if (Pressed("mode_scan", StationControl.Mode)) ToggleMode(ShipMode.Scan);
        else if (Pressed("mode_mining", StationControl.Mode)) ToggleMode(ShipMode.Mining);
        else if (Pressed("dock_toggle", StationControl.Dock)) NearestPort()?.Toggle(Ship);
        else if (Pressed("station_place", StationControl.Dock))
            (GetTree().GetFirstNodeInGroup(World.Stations.StationConstructionWorld.Group) as World.Stations.StationConstructionWorld)?.CockpitAction(Ship);
        else if (Pressed("launch_missile", StationControl.Missiles)) Combat.LaunchMissile(Ship);
        else if (Pressed("deploy_countermeasure", StationControl.Countermeasures)) Combat.DeployCountermeasure(Ship);
        else if (Pressed("lock_target", StationControl.Lock))
        {
            if (Ship.State.Sensors.LockStatus != Simulation.Combat.LockStatus.None) Ship.State.Sensors.ClearLock();
            else Combat.BeginLock(Ship);
        }
    }

    public override void _PhysicsProcess(double delta)
    {
        if (!Active) return;
        bool trigger = Input.MouseMode == Input.MouseModeEnum.Captured && Input.IsActionPressed("fire_primary");
        if (Turret?.Turret is { } turret) Combat.SetTurretFiring(Ship, turret, trigger && Allows(StationControl.Turret));
        if (!Allows(StationControl.Flight)) return; // other stations leave the helm alone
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

    void ToggleMode(ShipMode mode)
    {
        if (Ship.State.Mode == mode) mode = ShipMode.Flight;
        Ship.State.SetMode(mode);
    }
}
