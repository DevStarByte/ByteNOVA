using System.Linq;
using ByteNOVA.Gameplay.Player;
using ByteNOVA.Gameplay.Ships;
using ByteNOVA.Simulation.Ships;
using Godot;

namespace ByteNOVA.Gameplay.Interaction;

/// <summary>
/// Physical crew seat. Sitting in it hands the occupant the controls of its <see cref="Role"/> (TD-086): the pilot
/// seat flies the ship; a co-pilot, gunner or engineering seat gives that station's controls (<see cref="CrewStations"/>).
/// One occupant at a time: the local player, or a co-op crew member's body on the host.
/// </summary>
public partial class PilotSeat : Interactable
{
    [Export] public ShipController Ship { get; set; } = null!;
    /// <summary>Seated eye point, relative to this node (ship-local axes).</summary>
    [Export] public Vector3 EyeOffset { get; set; } = new(0f, 0.75f, 0.1f);
    /// <summary>Floor point where the occupant stands up, relative to this node.</summary>
    [Export] public Vector3 ExitOffset { get; set; } = new(0f, -0.45f, 1.3f);
    [Export] public StationRole Role { get; set; } = StationRole.Pilot;

    /// <summary>Who sits here: the local <see cref="PlayerCharacter"/> or a crew body (null = free).</summary>
    public Node? Occupant { get; private set; }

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

    /// <summary>This seat's index among its ship's seats, in scene order (0 = pilot); replicated to crew (TD-086).</summary>
    public int Index => Ship.GetChildren().OfType<PilotSeat>().ToList().IndexOf(this);

    public override void Interact(PlayerCharacter player)
    {
        // Someone else's helm: only its owner flies a player's ship. Its other stations are open to friends (TD-092).
        if (Role == StationRole.Pilot && PlayerCharacter.OwnerOf(Ship) is { } owner && owner != player) return;
        if (!TryOccupy(player)) return;
        player.Sit(this);
    }

    /// <summary>Takes the seat if it is free (or already this occupant's).</summary>
    public bool TryOccupy(Node who)
    {
        if (Occupant != null && Occupant != who && IsInstanceValid(Occupant)) return false;
        Occupant = who;
        return true;
    }

    public void Vacate() => Occupant = null;

    /// <summary>Seated eye transform in ship-local space, looking forward (-Z).</summary>
    public virtual Transform3D EyeShipLocal => new(ShipLocal.Basis, ShipLocal * EyeOffset);
    public Vector3 ExitShipLocal => ShipLocal * ExitOffset;

    protected Transform3D ShipLocal => Ship.GlobalTransform.AffineInverse() * GlobalTransform;
}
