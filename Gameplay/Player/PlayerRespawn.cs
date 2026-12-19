using ByteNOVA.Gameplay.Combat;
using ByteNOVA.Gameplay.Ships;
using ByteNOVA.Simulation.Ships;
using Godot;

namespace ByteNOVA.Gameplay.Player;

/// <summary>
/// Keeps the game going when the player's ship is destroyed: after <see cref="RespawnSeconds"/> the ship comes back
/// factory-fresh at its start point, with the player still aboard (seated or standing, as they were).
/// Also keeps the session score (kills by the player's ship, deaths of the player's ship).
/// </summary>
public partial class PlayerRespawn : Node
{
    [Export] public ShipController Ship { get; set; } = null!;
    [Export] public CombatWorld Combat { get; set; } = null!;
    [Export] public float RespawnSeconds { get; set; } = 5f;

    public int Kills { get; private set; }
    public int Deaths { get; private set; }
    /// <summary>Seconds until respawn while the ship is destroyed, else 0.</summary>
    public float RespawnIn { get; private set; }

    Transform3D _spawn;

    public override void _Ready()
    {
        _spawn = Ship.GlobalTransform;
        Combat.ShipEventRaised += OnShipEvent;
    }

    public override void _ExitTree() => Combat.ShipEventRaised -= OnShipEvent;

    void OnShipEvent(ShipController ship, ShipEvent e)
    {
        if (e.Kind != ShipEventKind.Destroyed) return;
        if (ship == Ship)
        {
            Deaths++;
            RespawnIn = RespawnSeconds;
        }
        else if (e.SourceId >= 0 && e.SourceId == Combat.IdOf(Ship)) Kills++;
    }

    public override void _PhysicsProcess(double delta)
    {
        if (RespawnIn <= 0f) return;
        Combat.SetFiring(Ship, false);
        RespawnIn -= (float)delta;
        if (RespawnIn > 0f) return;
        RespawnIn = 0f;
        Ship.ResetToFactory(_spawn);
    }
}
