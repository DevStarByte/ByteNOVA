using ByteNOVA.Gameplay.Player;
using ByteNOVA.Gameplay.Ships;
using System.Linq;
using Godot;

namespace ByteNOVA.Gameplay.Interaction;

/// <summary>
/// A hatch between a ship's interior and space. Inside, interact to go out on EVA; outside, the EVA controller offers it
/// within reach of <see cref="OuterOffset"/>. Place the node at the inner handle (ship-local).
/// With <see cref="AirlockId"/> set it is the outer hatch of a cycling airlock (TD-086): it opens only once the chamber is
/// at vacuum (cycle it with the <see cref="AirlockPanel"/>), and from outside it starts the chamber pumping down.
/// shortcut: a plain hatch (no <see cref="AirlockId"/>, the Kestrel's) has no cycling time and loses no air.
/// </summary>
public partial class Airlock : Interactable
{
    public new const string Group = "airlocks";

    [Export] public ShipController Ship { get; set; } = null!;
    /// <summary>Ship-local point outside the hull where an EVA body appears and can re-enter.</summary>
    [Export] public Vector3 OuterOffset { get; set; }
    /// <summary>Ship-local point inside where a returning body stands (feet on the deck).</summary>
    [Export] public Vector3 InnerStandPoint { get; set; }
    /// <summary>The cycling airlock this hatch closes (ship data <c>cabin.airlocks</c>), or empty for a plain hatch.</summary>
    [Export] public string AirlockId { get; set; } = "";

    public Simulation.Ships.AirlockCycle? Cycle => AirlockId == "" ? null : Ship.State?.Airlocks.FirstOrDefault(a => a.Id == AirlockId);

    public Airlock() => Prompt = "Exit through the hatch (EVA)";

    public override void _Process(double delta) =>
        Prompt = Ship.DockedAt != null ? "Go down to the station deck"
               : Cycle is { OuterOpenable: false } ? "Outer hatch sealed: cycle the airlock first"
               : "Exit through the hatch (EVA)";

    public override void _EnterTree()
    {
        base._EnterTree();
        AddToGroup(Group);
    }

    public Vector3 OuterWorldPoint => Ship.GlobalTransform * OuterOffset;

    public override void Interact(PlayerCharacter player)
    {
        if (Ship.DockedAt is { } port) port.Disembark(player); // docked: the hatch opens onto the station deck
        else if (Cycle is not { OuterOpenable: false }) player.BeginEva(this);
    }

    /// <summary>From outside: in through the hatch. A cycling airlock that isn't at vacuum starts pumping down instead.</summary>
    public void Enter(PlayerCharacter player)
    {
        if (Cycle is { OuterOpenable: false } cycle) { cycle.CycleOut(); return; }
        player.EndEva(this);
    }
}
