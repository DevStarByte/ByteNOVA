using System.Linq;
using ByteNOVA.Gameplay.Player;
using ByteNOVA.Gameplay.Ships;
using Godot;

namespace ByteNOVA.Gameplay.Interaction;

/// <summary>Gantry beside a docking pad: interact to go aboard the ship docked there (through its hatch).</summary>
public partial class BoardingGantry : Interactable
{
    [Export] public DockingPort Port { get; set; } = null!;

    public override void _Process(double delta) =>
        Prompt = Port.Docked is { } ship ? $"Board the {ship.State.Definition.Model}" : "Pad empty";

    public override void Interact(PlayerCharacter player)
    {
        if (Port.Docked is not { } ship) return;
        var hatch = ship.GetChildren().OfType<Airlock>().First(); // the Kestrel's dorsal hatch, the Petrel's airlock
        player.MoveToGrid(ship.GetNode<ShipInterior>("Hull"), hatch.InnerStandPoint, Vector3.Forward);
    }
}
