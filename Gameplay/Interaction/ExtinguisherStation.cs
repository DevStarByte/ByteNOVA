using ByteNOVA.Gameplay.Player;
using ByteNOVA.Gameplay.Ships;
using Godot;

namespace ByteNOVA.Gameplay.Interaction;

/// <summary>
/// The hand extinguisher's wall bracket: F takes it (the wall mesh disappears) or puts it back. While carried, holding F
/// at a fire sprays it. The charge lives in the ship state (<c>ShipState.ExtinguisherAgentKg</c>), so it is saved.
/// </summary>
public partial class ExtinguisherStation : Interactable
{
    [Export] public ShipController Ship { get; set; } = null!;
    /// <summary>The extinguisher on the wall.</summary>
    [Export] public Node3D? Mesh { get; set; }

    public bool Carried { get; private set; }

    public override void Interact(PlayerCharacter player)
    {
        Carried = !Carried;
        if (Mesh != null) Mesh.Visible = !Carried;
    }

    public override void _Process(double delta)
    {
        float kg = Ship.State?.ExtinguisherAgentKg ?? 0f;
        Prompt = Carried ? "Put the extinguisher back" : $"Take the extinguisher (CO₂ {kg:F1} kg)";
    }
}
