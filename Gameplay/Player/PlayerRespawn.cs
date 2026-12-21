using System.Collections.Generic;
using System.Linq;
using ByteNOVA.Gameplay.Combat;
using ByteNOVA.Gameplay.Ships;
using ByteNOVA.Simulation.Crew;
using ByteNOVA.Simulation.Ships;
using ByteNOVA.Simulation.Universe;
using Godot;

namespace ByteNOVA.Gameplay.Player;

/// <summary>
/// When the player dies (ship destroyed, or the pilot lost to hypoxia), the wreck stays where it died with its cargo, and
/// after <see cref="RespawnSeconds"/> the player wakes in the infirmary of the station they last docked at (TD-066,
/// <see cref="Revival"/>). The ship on that station's pad is a fleet ship that was docked there, or the insurer's
/// replacement; the infirmary and the insurer bill the player's account.
/// Also keeps the session score (kills by the player's ship, deaths of the player).
/// </summary>
public partial class PlayerRespawn : Node
{
    [Export] public ShipController Ship { get; set; } = null!;
    [Export] public CombatWorld Combat { get; set; } = null!;
    [Export] public float RespawnSeconds { get; set; } = 5f;
    [Export] public World.Universe.WorldOrigin Origin { get; set; } = null!;
    [Export] public PlayerCharacter Player { get; set; } = null!;
    [Export] public World.Economy.EconomyWorld Economy { get; set; } = null!;

    public int Kills { get; private set; }
    /// <summary>Credits the stations pay per pirate (any ship hostile to <see cref="Authority"/>) destroyed.</summary>
    public const long PirateBounty = 750;
    /// <summary>The faction that runs the stations and pays bounties.</summary>
    public const string Authority = "halden_authority";
    public int Deaths { get; private set; }
    /// <summary>Seconds until the player wakes while dead, else 0.</summary>
    public float RespawnIn { get; private set; }
    /// <summary>Why the last life ended: "SHIP DESTROYED" or "PILOT LOST (HYPOXIA)".</summary>
    public string LastCause { get; private set; } = "SHIP DESTROYED";
    /// <summary>Market id of the station the player last docked at (saved); null = never, wake at the home station.</summary>
    public string? LastDockedAt { get; set; }
    /// <summary>What the last revival did, for the log.</summary>
    public string LastRevival { get; private set; } = "";

    /// <summary>Wrecks left behind: universe position and rotation (saved).</summary>
    public IEnumerable<(UniversePosition At, Quaternion Rotation)> Wrecks => _wrecks.Select(w => (w.At, w.Rotation));
    readonly List<(UniversePosition At, Quaternion Rotation, Node3D Node)> _wrecks = new();
    (UniversePosition At, Quaternion Rotation) _diedAt;

    public override void _Ready() => Combat.ShipEventRaised += OnShipEvent;

    public override void _ExitTree() => Combat.ShipEventRaised -= OnShipEvent;

    void OnShipEvent(ShipController ship, ShipEvent e)
    {
        if (e.Kind != ShipEventKind.Destroyed) return;
        if (ship == Ship) Die("SHIP DESTROYED");
        else if (e.SourceId >= 0 && e.SourceId == Combat.IdOf(Ship))
        {
            Kills++;
            if (Combat.Reputation.AreHostile(Authority, ship.Faction)) Economy.Account.Credits += PirateBounty; // the stations pay for their enemies
        }
    }

    /// <summary>The pilot died aboard an intact ship (suit oxygen ran out). Ends the life like a destroyed ship.</summary>
    public void PilotLost() => Die("PILOT LOST (HYPOXIA)");

    void Die(string cause)
    {
        if (RespawnIn > 0f) return; // already dead
        Deaths++;
        LastCause = cause;
        RespawnIn = RespawnSeconds;
        _diedAt = (World.Universe.WorldOrigin.ToUniverse(Ship.GlobalPosition), Ship.GlobalBasis.GetRotationQuaternion());
    }

    public override void _PhysicsProcess(double delta)
    {
        if (RespawnIn <= 0f)
        {
            if (Ship.DockedAt?.Station is { } docked) LastDockedAt = docked.MarketId;
            return;
        }
        Combat.SetFiring(Ship, false);
        RespawnIn -= (float)delta;
        if (RespawnIn > 0f) return;
        RespawnIn = 0f;
        Revive();
    }

    void Revive()
    {
        var plan = Revival.Decide(LastDockedAt, Economy.Markets, Economy.Fleet, Economy.Data);
        var station = Economy.Station(plan.Station);
        var port = station?.FindChildren("*", "", true, false).OfType<DockingPort>().FirstOrDefault();
        if (station == null || port == null) { GD.PushError($"[respawn] station '{plan.Station}' has no docking port"); return; }

        // The body left behind: the hulk (and the cargo aboard it) stays where the player died.
        AddWreck(_diedAt.At, _diedAt.Rotation);
        if (Player.State == PlayerCharacter.Mode.Seated) Player.StandUp();
        Player.ReturnAboard(); // out of the EVA body, if in one
        Ship.DockedAt?.Toggle(Ship);

        Origin.Recenter(station.UniversePos); // the station may be an AU away: put it at the engine origin exactly
        station.Call("_PhysicsProcess", 0.0); // place the station now
        Ship.ResetToFactory(port.GlobalTransform); // the ship on the pad: fresh systems, empty hold
        Ship.LinearVelocity = port.StationVelocity;
        if (!port.Toggle(Ship)) GD.PushWarning("[respawn] the pad is taken: the ship waits beside it unclamped");
        if (plan.FleetShip != null) Economy.TakeOver(plan.FleetShip, Ship.State.Cargo);
        Economy.Account.Credits -= plan.Fee; // may go into debt, like captains' wages

        var bed = port.StationGrid.GetNodeOrNull<Node3D>("Infirmary");
        if (bed != null) Player.MoveToGrid(port.StationGrid, bed.Position, bed.Basis * Vector3.Forward);
        else port.Disembark(Player);

        LastRevival = $"woke in the {station.DisplayName} infirmary, billed {plan.Fee:N0} cr; " +
                      (plan.FleetShip != null ? $"took over {plan.FleetShip.Name}" : "insured replacement on the pad");
        GD.Print($"[respawn] {LastRevival}");
    }

    /// <summary>Leaves a hulk of the player's ship at a universe position.</summary>
    // shortcut: the wreck holds its position in the local frame (no drift, no orbit) and can't be salvaged; upgrade with salvage.
    public void AddWreck(UniversePosition at, Quaternion rotation)
    {
        var wreck = new StaticBody3D { Name = $"PlayerWreck{_wrecks.Count + 1}" };
        var scorched = new StandardMaterial3D { AlbedoColor = new Color(0.08f, 0.07f, 0.065f), Roughness = 0.95f };
        var toShip = Ship.GlobalTransform.AffineInverse();
        var outside = Ship.GetNodeOrNull("Hull/Exterior") ?? Ship.GetNode("Hull"); // the hulk is seen from outside
        foreach (var mesh in outside.FindChildren("*", "MeshInstance3D", true, false).OfType<MeshInstance3D>())
            wreck.AddChild(new MeshInstance3D { Mesh = mesh.Mesh, Transform = toShip * mesh.GlobalTransform, MaterialOverride = scorched });
        foreach (var shape in Ship.GetChildren().OfType<CollisionShape3D>())
            wreck.AddChild(new CollisionShape3D { Shape = shape.Shape, Transform = shape.Transform });
        GetParent().AddChild(wreck);
        wreck.GlobalTransform = new Transform3D(new Basis(rotation), World.Universe.WorldOrigin.ToWorld(at));
        wreck.AddToGroup(World.Universe.WorldOrigin.Group); // shifts with the floating origin, parks when far
        _wrecks.Add((at, rotation, wreck));
    }

    /// <summary>Loading a save: its wrecks replace the current ones.</summary>
    public void ClearWrecks()
    {
        foreach (var w in _wrecks)
        {
            Origin.Release(w.Node);
            w.Node.QueueFree();
        }
        _wrecks.Clear();
    }
}
