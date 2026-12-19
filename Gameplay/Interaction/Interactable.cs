using ByteNOVA.Gameplay.Player;
using Godot;

namespace ByteNOVA.Gameplay.Interaction;

/// <summary>
/// Something in the world the player can use by looking at it and pressing interact.
/// Place the node at the point the player should aim at. Subclasses define what happens.
/// </summary>
public partial class Interactable : Node3D
{
    public const string Group = "interactables";

    [Export] public string Prompt { get; set; } = "Use";

    public override void _EnterTree() => AddToGroup(Group);

    public virtual void Interact(PlayerCharacter player) { }

    /// <summary>Called every physics tick while the player holds interact on this (for work that takes time).</summary>
    public virtual void Hold(PlayerCharacter player, float dt) { }
}
