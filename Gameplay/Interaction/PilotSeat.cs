using ByteNOVA.Gameplay.Player;
using ByteNOVA.Gameplay.Ships;
using Godot;

namespace ByteNOVA.Gameplay.Interaction;

/// <summary>Physical pilot seat. Sitting in it hands the ship's flight controls to the occupant.</summary>
public partial class PilotSeat : Interactable
{
    [Export] public ShipController Ship { get; set; } = null!;
    /// <summary>Seated eye point, relative to this node (ship-local axes).</summary>
    [Export] public Vector3 EyeOffset { get; set; } = new(0f, 0.75f, 0.1f);
    /// <summary>Floor point where the occupant stands up, relative to this node.</summary>
    [Export] public Vector3 ExitOffset { get; set; } = new(0f, -0.45f, 1.3f);

    public PlayerCharacter? Occupant { get; private set; }

    public PilotSeat() => Prompt = "Sit in pilot seat";

    public override void Interact(PlayerCharacter player)
    {
        if (Occupant != null) return;
        Occupant = player;
        player.Sit(this);
    }

    public void Vacate() => Occupant = null;

    /// <summary>Seated eye transform in ship-local space, looking forward (-Z).</summary>
    public Transform3D EyeShipLocal => new(ShipLocal.Basis, ShipLocal * EyeOffset);
    public Vector3 ExitShipLocal => ShipLocal * ExitOffset;

    Transform3D ShipLocal => Ship.GlobalTransform.AffineInverse() * GlobalTransform;
}
