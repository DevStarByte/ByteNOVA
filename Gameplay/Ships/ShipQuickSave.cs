using System;
using ByteNOVA.Simulation.Ships;
using Godot;

namespace ByteNOVA.Gameplay.Ships;

/// <summary>
/// F5 saves the ship's system state, F6 loads it (save format v1: components, hull, shields, heat, capacitor, weapons).
/// Pose and velocity are not part of v1, so loading keeps the ship where it is.
/// </summary>
public partial class ShipQuickSave : Node
{
    [Export] public ShipController Ship { get; set; } = null!;
    [Export] public string SavePath { get; set; } = "user://saves/player_ship.json";

    public override void _UnhandledInput(InputEvent e)
    {
        if (GetTree().Paused) return;
        string path = ProjectSettings.GlobalizePath(SavePath);
        try
        {
            if (e.IsActionPressed("quick_save"))
            {
                ShipSave.WriteAtomic(path, ShipSave.Serialize(Ship.State));
                GD.Print($"[save] ship saved to {path}");
            }
            else if (e.IsActionPressed("quick_load"))
            {
                Ship.ReplaceState(ShipSave.Load(path, Ship.State.Definition, Ship.Catalog));
                GD.Print($"[save] ship loaded from {path}");
            }
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.IO.IOException or UnauthorizedAccessException)
        {
            GD.PushWarning($"[save] {ex.Message}");
        }
    }
}
