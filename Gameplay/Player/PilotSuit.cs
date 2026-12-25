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
    public SuitOxygen Oxygen { get; private set; } = null!;
    ShipState? _state;
    (string Suit, float BodyKg) _outfit;

    /// <summary>Oxygen as the suit worn carries it for this wearer (TD-088): a bigger tank lasts longer, a bigger body breathes more.</summary>
    void Fit()
    {
        _outfit = (Player.Suit.Id, Player.Profile.BodyMassKg);
        Oxygen = new SuitOxygen(Player.Suit.OxygenSecondsFor(Player.Profile.BodyMassKg));
    }

    public override void _Ready() => Fit();

    public override void _PhysicsProcess(double delta)
    {
        if (_outfit != (Player.Suit.Id, Player.Profile.BodyMassKg)) Fit(); // changed suits at a locker: that suit's full tank
        if (Ship.State != _state) { _state = Ship.State; Oxygen.Reset(); } // respawned or loaded: fresh suit
        if (Respawn.RespawnIn > 0f) return;
        // The air of the vessel you are in (TD-083): EVA and wrecks (holed hulls) are vacuum, a station deck is at pressure.
        var host = Player.State == PlayerCharacter.Mode.Seated ? Ship : Player.Interior.Host;
        var air = Player.State == PlayerCharacter.Mode.Eva ? null : (host as ShipController)?.State.Atmosphere;
        var zone = air == null ? null
            : Player.State == PlayerCharacter.Mode.Seated && Player.Seat is { } seat ? air.ZoneAt(ToNumerics(seat.EyeShipLocal.Origin))
            : air.ZoneAt(ToNumerics(Player.Interior.ToShipLocal(Player.GlobalPosition))); // the zone you're in
        float ambient = zone?.PressurePa ?? air?.PressurePa
                        ?? (Player.State != PlayerCharacter.Mode.Eva && host is not (ShipController or Wreck) ? CabinAtmosphere.NominalPressurePa : 0f);
        Oxygen.Step((float)delta, ambient, zone?.Foul == true);
        if (Oxygen.Incapacitated) Respawn.PilotLost();
    
    static System.Numerics.Vector3 ToNumerics(Vector3 v) => new(v.X, v.Y, v.Z);
}
}
