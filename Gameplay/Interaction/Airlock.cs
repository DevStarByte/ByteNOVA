using ByteNOVA.Gameplay.Player;
using ByteNOVA.Gameplay.Ships;
using Godot;

namespace ByteNOVA.Gameplay.Interaction;

/// <summary>
/// A hatch between a vessel's interior and space: a ship's, or a wreck's (TD-083). Inside, interact to go out on EVA;
/// outside, the EVA controller offers it within reach of <see cref="OuterOffset"/>. Place the node at the inner handle (vessel-local).
/// shortcut: no cycling time and no air lost per use; the cabin atmosphere is untouched.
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

    /// <summary>Opened from inside for someone outside: a rescuer's hatch for the person it picks up (TD-083).</summary>
    public bool Unlocked { get; set; }

    public Airlock() => Prompt = "Exit through the hatch (EVA)";

    public override void _Process(double delta) =>
        Prompt = Ship is ShipController { DockedAt: not null } ? "Go down to the station deck" : "Exit through the hatch (EVA)";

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
        ShipController s when s == own => !s.State.Destroyed,
        ShipController s => Unlocked || Simulation.Economy.Salvage.Adrift(s.State),
        _ => false,
    };

    /// <summary>The vessel as the HUD names it.</summary>
    public string Label(ShipController own) => Ship switch
    {
        Wreck w => $"wrecked {w.Model}",
        ShipController s when s == own => s.State.Definition.Model,
        ShipController s => Unlocked ? $"rescuer's {s.State.Definition.Model}" : $"adrift {s.State.Definition.Model}",
        _ => Ship.Name,
    };

    public override void Interact(PlayerCharacter player)
    {
        if (Ship is ShipController { DockedAt: { } port }) port.Disembark(player); // docked: the hatch opens onto the station deck
        else player.BeginEva(this);
    }

    public void Enter(PlayerCharacter player) => player.EndEva(this);
}
