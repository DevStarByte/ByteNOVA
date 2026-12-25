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

    /// <summary>Rudder pedals where the seated body's boots rest (TD-082), under the seated eye like the hands' grips.</summary>
    public override void _Ready()
    {
        var mat = new StandardMaterial3D { AlbedoColor = new Color(0.16f, 0.17f, 0.19f), Roughness = 0.6f, Metallic = 0.5f };
        foreach (var fromEye in new[] { SuitBody.PedalLFromEye, SuitBody.PedalRFromEye })
            AddChild(new MeshInstance3D
            {
                Name = fromEye.X < 0f ? "PedalL" : "PedalR",
                Mesh = new BoxMesh { Size = new Vector3(0.11f, 0.025f, 0.26f), Material = mat },
                Position = EyeOffset + fromEye + new Vector3(0f, -0.085f, -0.06f),
                Rotation = new Vector3(0.25f, 0f, 0f), // toes up, like the boot on it
            });
    }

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
