using ByteNOVA.Gameplay.Player;
using Godot;

namespace ByteNOVA.Gameplay.Interaction;

/// <summary>Elevator call/ride button: level 0 = bottom, 1 = top, -1 = toggle (on the platform).</summary>
public partial class ElevatorButton : Interactable
{
    [Export] public Elevator Lift { get; set; } = null!;
    [Export] public int Level { get; set; } = -1;

    public override void _Process(double delta) => Prompt = Level switch
    {
        1 => Lift.AtTop ? "Elevator is here" : "Call elevator up",
        0 => Lift.AtBottom ? "Elevator is here" : "Call elevator down",
        _ => Lift.GoingUp ? "Ride down" : "Ride up",
    };

    public override void Interact(PlayerCharacter player) => Lift.Request(Level);
}
