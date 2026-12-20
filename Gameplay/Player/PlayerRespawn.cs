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
    [Export] public World.Universe.WorldOrigin Origin { get; set; } = null!;

    public int Kills { get; private set; }
    /// <summary>Credits the stations pay per pirate destroyed.</summary>
    public const long PirateBounty = 750;
    public int Deaths { get; private set; }
    /// <summary>Seconds until respawn while the ship is destroyed, else 0.</summary>
    public float RespawnIn { get; private set; }
    /// <summary>Why the last life ended: "SHIP DESTROYED" or "PILOT LOST (HYPOXIA)".</summary>
    public string LastCause { get; private set; } = "SHIP DESTROYED";

    Simulation.Universe.UniversePosition _spawnAt; // universe position: exact however far the player roams
    Basis _spawnBasis;

    public override void _Ready()
    {
        _spawnAt = World.Universe.WorldOrigin.ToUniverse(Ship.GlobalPosition);
        _spawnBasis = Ship.GlobalBasis;
        Combat.ShipEventRaised += OnShipEvent;
    }

    public override void _ExitTree() => Combat.ShipEventRaised -= OnShipEvent;

    void OnShipEvent(ShipController ship, ShipEvent e)
    {
        if (e.Kind != ShipEventKind.Destroyed) return;
        if (ship == Ship)
        {
            if (RespawnIn > 0f) return; // already dead (pilot lost first)
            Deaths++;
            LastCause = "SHIP DESTROYED";
            RespawnIn = RespawnSeconds;
        }
        else if (e.SourceId >= 0 && e.SourceId == Combat.IdOf(Ship))
        {
            Kills++;
            if (ship.Faction == CombatWorld.Pirates && GetTree().GetFirstNodeInGroup(World.Economy.EconomyWorld.Group) is World.Economy.EconomyWorld eco)
                eco.Account.Credits += PirateBounty; // stations pay for pirates
        }
    }

    /// <summary>The pilot died aboard an intact ship (suit oxygen ran out). Ends the life like a destroyed ship.</summary>
    public void PilotLost()
    {
        if (RespawnIn > 0f) return;
        Deaths++;
        LastCause = "PILOT LOST (HYPOXIA)";
        RespawnIn = RespawnSeconds;
    }

    public override void _PhysicsProcess(double delta)
    {
        if (RespawnIn <= 0f) return;
        Combat.SetFiring(Ship, false);
        RespawnIn -= (float)delta;
        if (RespawnIn > 0f) return;
        RespawnIn = 0f;
        Origin.Recenter(_spawnAt); // the spawn may be an AU away: put it at the engine origin exactly
        Ship.ResetToFactory(new Transform3D(_spawnBasis, Vector3.Zero));
    }
}
