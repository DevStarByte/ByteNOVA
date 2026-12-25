using ByteNOVA.Gameplay.Player;
using ByteNOVA.Gameplay.Ships;
using System.Linq;
using Godot;

namespace ByteNOVA.Gameplay.Interaction;

/// <summary>
/// A hatch between a vessel's interior and space: a ship's, or a wreck's (TD-083). Inside, interact to go out on EVA;
/// outside, the EVA controller offers it within reach of <see cref="OuterOffset"/>. Place the node at the inner handle (vessel-local).
/// With <see cref="AirlockId"/> set it is the outer hatch of a cycling airlock (TD-086): it opens only once the chamber is
/// at vacuum (cycle it with the <see cref="AirlockPanel"/>), and from outside it starts the chamber pumping down.
/// shortcut: a plain hatch (no <see cref="AirlockId"/>, the Kestrel's) has no cycling time and loses no air.
/// </summary>
public partial class Airlock : Interactable
{
    public new const string Group = "airlocks";

    /// <summary>The vessel: a <see cref="ShipController"/> or a <see cref="Wreck"/>.</summary>
    [Export] public RigidBody3D Ship { get; set; } = null!;
    /// <summary>Vessel-local point outside the hull where an EVA body appears and can re-enter.</summary>
    [Export] public Vector3 OuterOffset { get; set; }
    /// <summary>Vessel-local point inside where a returning body stands (feet on the deck).</summary>
    [Export] public Vector3 InnerStandPoint { get; set; }
    /// <summary>The cycling airlock this hatch closes (ship data <c>cabin.airlocks</c>), or empty for a plain hatch.</summary>
    [Export] public string AirlockId { get; set; } = "";

    public Simulation.Ships.AirlockCycle? Cycle => AirlockId == "" || Ship is not ShipController s ? null : s.State.Airlocks.FirstOrDefault(a => a.Id == AirlockId);

    /// <summary>Opened from inside for someone outside: a rescuer's hatch for the person it picks up (TD-083).</summary>
    public bool Unlocked { get; set; }

    public Airlock() => Prompt = "Exit through the hatch (EVA)";

    public override void _Process(double delta) =>
        Prompt = Ship is ShipController { DockedAt: not null } ? "Go down to the station deck"
               : Cycle is { OuterOpenable: false } ? "Outer hatch sealed: cycle the airlock first"
               : "Exit through the hatch (EVA)";

    public override void _EnterTree()
    {
        base._EnterTree();
        AddToGroup(Group);
    }

    public Vector3 OuterWorldPoint => Ship.GlobalTransform * OuterOffset;

    /// <summary>
    /// Opens from outside for someone whose own ship is <paramref name="own"/>: their own ship while it is whole and in
    /// play, a wreck, or a ship adrift (no working engine or reactor: nobody can fly it away, TD-075).
    /// </summary>
    public bool OpensFor(ShipController own) => Ship.Visible && Ship switch
    {
        Wreck => true,
        ShipController s when s == own || PlayerCharacter.OwnerOf(s) != null => !s.State.Destroyed, // friends' ships open to each other (TD-092)
        ShipController s => Unlocked || Simulation.Economy.Salvage.Adrift(s.State),
        _ => false,
    };

    /// <summary>The vessel as the HUD names it.</summary>
    public string Label(ShipController own) => Ship switch
    {
        Wreck w => $"wrecked {w.Model}",
        ShipController s when s == own => s.State.Definition.Model,
        ShipController s when PlayerCharacter.OwnerOf(s) is { } friend => $"{friend.Name}'s {s.State.Definition.Model}",
        ShipController s => Unlocked ? $"rescuer's {s.State.Definition.Model}" : $"adrift {s.State.Definition.Model}",
        _ => Ship.Name,
    };

    public override void Interact(PlayerCharacter player)
    {
        if (Ship is ShipController { DockedAt: { } port }) port.Disembark(player); // docked: the hatch opens onto the station deck
        else if (Cycle is not { OuterOpenable: false }) player.BeginEva(this);
    }

    /// <summary>From outside: in through the hatch. A cycling airlock that isn't at vacuum starts pumping down instead.</summary>
    public void Enter(PlayerCharacter player)
    {
        if (Cycle is { OuterOpenable: false } cycle) { cycle.CycleOut(); return; }
        player.EndEva(this);
    }
}
