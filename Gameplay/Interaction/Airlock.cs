using ByteNOVA.Gameplay.Player;
using ByteNOVA.Gameplay.Ships;
using Godot;

namespace ByteNOVA.Gameplay.Interaction;

/// <summary>
/// A hatch between a ship's interior and space. Inside, interact to go out on EVA; outside, the EVA controller offers it
/// within reach of <see cref="OuterOffset"/>. Place the node at the inner handle (ship-local).
/// shortcut: no cycling time and no air lost per use; the cabin atmosphere is untouched.
/// </summary>
public partial class Airlock : Interactable
{
    public new const string Group = "airlocks";

    [Export] public ShipController Ship { get; set; } = null!;
    /// <summary>Ship-local point outside the hull where an EVA body appears and can re-enter.</summary>
    [Export] public Vector3 OuterOffset { get; set; }
    /// <summary>Ship-local point inside where a returning body stands (feet on the deck).</summary>
    [Export] public Vector3 InnerStandPoint { get; set; }

    public Airlock() => Prompt = "Exit through the hatch (EVA)";

    public override void _Process(double delta) =>
        Prompt = Ship.DockedAt != null ? "Go down to the station deck" : "Exit through the hatch (EVA)";

    public override void _EnterTree()
    {
        base._EnterTree();
        AddToGroup(Group);
    }

    public Vector3 OuterWorldPoint => Ship.GlobalTransform * OuterOffset;

    public override void Interact(PlayerCharacter player)
    {
        if (Ship.DockedAt is { } port) port.Disembark(player); // docked: the hatch opens onto the station deck
        else player.BeginEva(this);
    }

    public void Enter(PlayerCharacter player) => player.EndEva(this);
}
