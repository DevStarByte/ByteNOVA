using ByteNOVA.Gameplay.Player;
using ByteNOVA.Gameplay.Ships;
using Godot;

namespace ByteNOVA.Gameplay.Interaction;

/// <summary>
/// Gantry beside a docking pad: a sign for the pad. Boarding is a walk (TD-083): up the ramp the docked ship lets down
/// from its airlock, nothing is skipped.
/// </summary>
public partial class BoardingGantry : Interactable
{
    [Export] public DockingPort Port { get; set; } = null!;

    public override void _Process(double delta) =>
        Prompt = Port.Docked is { } ship ? $"{ship.State.Definition.Model} on the pad: walk up its ramp to board" : "Pad empty";

    /// <summary>Diagnostics only: put the player aboard the docked ship at its hatch, as the gantry once did.</summary>
    public static void BoardNow(DockingPort port, PlayerCharacter player)
    {
        if (port.Docked is not { } ship) return;
        foreach (var hatch in ship.GetChildren())
            if (hatch is Airlock a) { player.MoveToGrid(ship.GetNode<ShipInterior>("Hull"), a.InnerStandPoint, Vector3.Forward); return; }
    }
}
