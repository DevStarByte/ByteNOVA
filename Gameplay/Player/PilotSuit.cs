using ByteNOVA.Gameplay.Ships;
using ByteNOVA.Simulation.Crew;
using ByteNOVA.Simulation.Ships;
using Godot;

namespace ByteNOVA.Gameplay.Player;

/// <summary>
/// The player's flight suit: breathes cabin air while it is breathable, its own oxygen otherwise. If that runs out the
/// pilot blacks out and is lost, which ends the life like a destroyed ship does.
/// </summary>
public partial class PilotSuit : Node
{
    [Export] public ShipController Ship { get; set; } = null!;
    [Export] public PlayerRespawn Respawn { get; set; } = null!;
    [Export] public PlayerCharacter Player { get; set; } = null!;
    [Export] public float OxygenSeconds { get; set; } = 600f;

    public SuitOxygen Oxygen { get; private set; } = null!;
    ShipState? _state;

    public override void _Ready() => Oxygen = new SuitOxygen(OxygenSeconds);

    public override void _PhysicsProcess(double delta)
    {
        if (Ship.State != _state) { _state = Ship.State; Oxygen.Reset(); } // respawned or loaded: fresh suit
        if (Respawn.RespawnIn > 0f) return;
        float ambient = Player.State == PlayerCharacter.Mode.Eva ? 0f // vacuum outside
            : Ship.State.Atmosphere is not { } air ? 0f
            : Player.State == PlayerCharacter.Mode.Seated && Player.Seat is { } seat ? air.PressureAt(ToNumerics(seat.EyeShipLocal.Origin))
            : Player.Interior.Host == Ship ? air.PressureAt(ToNumerics(Player.Interior.ToShipLocal(Player.GlobalPosition))) // the zone you're in
            : air.PressurePa;
        Oxygen.Step((float)delta, ambient);
        if (Oxygen.Incapacitated) Respawn.PilotLost();
    
    static System.Numerics.Vector3 ToNumerics(Vector3 v) => new(v.X, v.Y, v.Z);
}
}
