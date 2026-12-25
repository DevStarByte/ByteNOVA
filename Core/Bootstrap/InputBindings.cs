using Godot;

namespace ByteNOVA.Core.Bootstrap;

/// <summary>
/// Default input actions, registered in code so they stay readable and reviewable.
/// Movement keys use physical positions (WASD works on QWERTZ/AZERTY); toggles use key labels.
/// </summary>
public static class InputBindings
{
    public static readonly (string Binding, string Description)[] OnFootHelp =
    {
        ("W A S D", "Walk"),
        ("Shift (hold)", "Run"),
        ("C", "Crouch / stand"),
        ("Space", "Jump"),
        ("Mouse", "Look"),
        ("F", "Interact"),
        ("F (hold)", "Repair at an access panel (lamp: red = damaged); seal a breach; spray a fire (extinguisher in hand)"),
        ("M", "Mute / unmute audio"),
        ("F2", "Show / hide your body"),
        ("Tab", "Raise / lower the wrist device (wheel: turn the page)"),
        ("B (hold)", "Emote wheel: point the mouse, release to play; Esc cancels, B again stops an emote"),
    };

    public static readonly (string Binding, string Description)[] EvaHelp =
    {
        ("W A S D", "Suit thrusters: forward / back / left / right"),
        ("Space / Ctrl", "Suit thrusters: up / down"),
        ("Q / E", "Roll"),
        ("Mouse", "Look (suit gyros turn you)"),
        ("Shift (hold)", "Match the ship's velocity"),
        ("F", "Enter through the hatch (the visor rings it)"),
        ("F2", "Show / hide your suit"),
        ("Tab", "Raise / lower the wrist device (wheel: turn the page)"),
    };

    public static readonly (string Binding, string Description)[] FlightHelp =
    {
        ("W / S", "Main engine / retro thrust"),
        ("A / D", "Lateral RCS"),
        ("Space / Ctrl", "Vertical RCS"),
        ("Mouse or arrow keys", "Pitch / yaw (virtual stick)"),
        ("Q / E", "Roll"),
        ("C", "Centre virtual stick"),
        ("Z", "Flight assist on/off"),
        ("1 / 2 / 3", "Power: balanced / shields / weapons"),
        ("Left mouse (hold)", "Fire selected weapon group"),
        ("T", "Lock target / release lock"),
        ("G", "Weapon group: all / guns / plasma"),
        ("R", "Launch missile at locked target"),
        ("X", "Release decoy (countermeasure)"),
        ("B / V / H", "Nav / Scan / Mining mode (press again: back to Flight, weapons live)"),
        ("H, then fire", "Mining mode: hold fire to cut the rock on the nose (laser reach 250 m); Scan mode: hold a rock on the nose to read its make-up"),
        ("N / J", "Nav mode: point the nose at a marker or N for next; J engages / drops out of the drive"),
        ("K", "Dock (inside a hangar, slower than 3 m/s) / release clamps"),
        ("P", "Station: place the core kit on the chosen orbit / deliver metal and electronics to your station within 10 km"),
        ("Right mouse (hold)", "Free look"),
        ("F", "Leave seat"),
        ("F5 / F6", "Save / load the world"),
        ("M", "Mute / unmute audio"),
        ("F8 / F9", "Debug: damage / repair ship"),
        ("F2", "Show / hide your body"),
        ("Tab", "Raise / lower the wrist device (wheel: turn the page)"),
    };

    public static void Register()
    {
        Add("thrust_forward", Phys(Key.W));
        Add("thrust_back", Phys(Key.S));
        Add("thrust_left", Phys(Key.A));
        Add("thrust_right", Phys(Key.D));
        Add("thrust_up", Phys(Key.Space));
        Add("thrust_down", Phys(Key.Ctrl));
        Add("roll_left", Phys(Key.Q));
        Add("roll_right", Phys(Key.E));
        Add("pitch_up", Phys(Key.Down));
        Add("pitch_down", Phys(Key.Up));
        Add("yaw_left", Phys(Key.Left));
        Add("yaw_right", Phys(Key.Right));
        Add("recenter_stick", Label(Key.C));
        Add("toggle_flight_assist", Label(Key.Z));
        Add("wrist", Label(Key.Tab));
        Add("emote_wheel", Label(Key.B)); // on foot and in passenger seats; at the controls B stays the nav mode
        Add("toggle_body", Label(Key.F2));
        Add("free_look", new InputEventMouseButton { ButtonIndex = MouseButton.Right });
        // On foot (same keys as flight; only one mode reads input at a time)
        Add("move_forward", Phys(Key.W));
        Add("move_back", Phys(Key.S));
        Add("move_left", Phys(Key.A));
        Add("move_right", Phys(Key.D));
        Add("jump", Phys(Key.Space));
        Add("sprint", Phys(Key.Shift));
        Add("crouch", Phys(Key.C));
        Add("interact", Label(Key.F));
        Add("fire_primary", new InputEventMouseButton { ButtonIndex = MouseButton.Left });
        Add("lock_target", Label(Key.T));
        Add("cycle_weapon_group", Label(Key.G));
        Add("launch_missile", Label(Key.R));
        Add("deploy_countermeasure", Label(Key.X));
        Add("nav_next", Label(Key.N));
        Add("drive_toggle", Label(Key.J));
        Add("mode_nav", Label(Key.B));
        Add("mode_scan", Label(Key.V));
        Add("mode_mining", Label(Key.H));
        Add("dock_toggle", Label(Key.K));
        Add("station_place", Label(Key.P));
        Add("quick_save", Label(Key.F5));
        Add("toggle_mute", Label(Key.M));
        Add("power_balanced", Phys(Key.Key1));
        Add("power_shields", Phys(Key.Key2));
        Add("power_weapons", Phys(Key.Key3));
        Add("power_first_propulsion", Phys(Key.Key4));
        Add("power_first_shields", Phys(Key.Key5));
        Add("power_first_systems", Phys(Key.Key6));
        Add("quick_load", Label(Key.F6));
        Add("debug_damage", Label(Key.F8));
        Add("debug_repair", Label(Key.F9));
    }

    static void Add(string action, InputEvent ev)
    {
        if (InputMap.HasAction(action)) return; // project.godot bindings win
        InputMap.AddAction(action);
        InputMap.ActionAddEvent(action, ev);
    }

    static InputEventKey Phys(Key key) => new() { PhysicalKeycode = key };
    static InputEventKey Label(Key key) => new() { Keycode = key };
}
