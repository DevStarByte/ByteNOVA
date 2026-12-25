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
/// Bailing out (TD-083): a ship destroyed with the player out of it (on EVA, or aboard another vessel) is lost, not the
/// player. Its wreck drifts on with the cargo, and the suit's distress beacon calls the nearest friendly patrol, which
/// flies out, brings its hatch to the player and opens it. Aboard, the patrol takes the player to its base, where the
/// insurer's replacement waits on the pad. The beacon also calls while the player is out of an own ship that is adrift.
/// </summary>
public partial class PlayerRespawn : Node
{
    [Export] public ShipController Ship { get; set; } = null!;
    [Export] public CombatWorld Combat { get; set; } = null!;
    [Export] public float RespawnSeconds { get; set; } = 5f;
    [Export] public World.Universe.WorldOrigin Origin { get; set; } = null!;
    [Export] public PlayerCharacter Player { get; set; } = null!;
    [Export] public World.Economy.EconomyWorld Economy { get; set; } = null!;
    /// <summary>Whose money pays and earns: the company's, or a co-op player's own (TD-092).</summary>
    public Simulation.Economy.Account Account { get => _account ?? Economy.Account; set => _account = value; }
    Simulation.Economy.Account? _account;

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

    /// <summary>Wrecks left behind, drifting, with their cargo (saved).</summary>
    public IEnumerable<Wreck> Wrecks => GetTree().GetNodesInGroup(Wreck.Group).OfType<Wreck>().Where(w => !w.IsQueuedForDeletion());

    /// <summary>The own ship was destroyed with the player out of it: no ship until picked up (TD-083).</summary>
    public bool ShipLost { get; private set; }
    /// <summary>The patrol answering the suit's distress beacon, if any.</summary>
    public AiPilot? Rescuer { get; private set; }
    /// <summary>The suit's distress beacon is calling: the ship is lost, or the player is out of it while it is adrift.</summary>
    public bool BeaconOn => RespawnIn <= 0f && (ShipLost || Player.State == PlayerCharacter.Mode.Eva && Simulation.Economy.Salvage.Adrift(Ship.State));
    /// <summary>Patrols this close hear the beacon and come, m.</summary>
    public const float BeaconRangeM = 100_000f;
    /// <summary>Inside this range the rescuer stops patrol flying and makes its pickup approach, m.</summary>
    public const float ApproachRangeM = 2_000f;
    /// <summary>How far out of its hatch opening the rescuer holds a drifting person: inside the doorway, so they float in (TD-083), m.</summary>
    public const float PickupDepthM = 0.45f;
    /// <summary>Where it holds off a vessel the player is inside (they come out to it), m.</summary>
    public const float StandOffVesselM = 40f;

    bool _riding;
    uint _shipLayer, _shipMask;

    public override void _Ready() => Combat.ShipEventRaised += OnShipEvent;

    public override void _ExitTree() => Combat.ShipEventRaised -= OnShipEvent;

    void OnShipEvent(ShipController ship, ShipEvent e)
    {
        if (e.Kind != ShipEventKind.Destroyed) return;
        if (ship == Ship && !Aboard) Abandon();
        else if (ship == Ship) Die("SHIP DESTROYED");
        else if (Player.State == PlayerCharacter.Mode.OnFoot && Player.Interior.Host == ship) Die("LOST WITH THE SHIP"); // aboard another ship as it blew
        else if (e.SourceId >= 0 && e.SourceId == Combat.IdOf(Ship))
        {
            Kills++;
            if (Combat.Reputation.AreHostile(Authority, ship.Faction)) Account.Credits += PirateBounty; // the stations pay for their enemies
        }
    }

    /// <summary>The pilot died aboard an intact ship (suit oxygen ran out). Ends the life like a destroyed ship.</summary>
    public void PilotLost() => Die("PILOT LOST (HYPOXIA)");

    /// <summary>The player is in the own ship (seated or on its deck).</summary>
    /// <summary>A co-op client shows what the host says of its own life (TD-092).</summary>
    public void Mirror(float wakesInS, string cause) => (RespawnIn, LastCause) = (wakesInS, cause);

    bool Aboard => Player.State == PlayerCharacter.Mode.Seated || Player.State == PlayerCharacter.Mode.OnFoot && Player.Interior.Host == Ship;

    /// <summary>
    /// The own ship is given up with the player out of it: it leaves its wreck (with the cargo) where it is and goes out of
    /// play. Its node waits hidden, frozen and without collisions for the replacement.
    /// </summary>
    void Abandon()
    {
        if (ShipLost) return;
        ShipLost = true;
        var wreck = AddWreck(World.Universe.WorldOrigin.ToUniverse(Ship), Ship.GlobalBasis.GetRotationQuaternion(), Ship.LinearVelocity);
        wreck.AngularVelocity = Ship.AngularVelocity;
        Simulation.Economy.Salvage.MoveAll(Ship.State.Cargo, wreck.Hold, Economy.Data);
        Combat.SetFiring(Ship, false);
        (_shipLayer, _shipMask) = (Ship.CollisionLayer, Ship.CollisionMask);
        Ship.CollisionLayer = Ship.CollisionMask = 0;
        Ship.Visible = false;
        Ship.Freeze = true;
        GD.Print($"[evacuation] ship lost with the player out of it; wreck left with {wreck.Hold.UsedM3:0.##} m³ of cargo");
    }

    void Die(string cause)
    {
        if (RespawnIn > 0f) return; // already dead
        ReleaseRescuer();
        Deaths++;
        LastCause = cause;
        RespawnIn = RespawnSeconds;
    }

    public override void _PhysicsProcess(double delta)
    {
        if (RespawnIn <= 0f)
        {
            if (Ship.DockedAt?.Station is { } docked) LastDockedAt = docked.MarketId;
            Rescue();
            return;
        }
        Combat.SetFiring(Ship, false);
        RespawnIn -= (float)delta;
        if (RespawnIn > 0f) return;
        RespawnIn = 0f;
        Revive();
    }

    /// <summary>
    /// The distress beacon's pickup: the nearest friendly patrol flies out; inside <see cref="ApproachRangeM"/> it is
    /// flown to bring its hatch to the player and opens it; once the player is aboard it goes home to its base.
    /// </summary>
    void Rescue()
    {
        if (_riding)
        {
            if (Rescuer is not { } ride || !ride.Alive && ride.SupplyState != AiPilot.Supply.Docked) { _riding = false; Rescuer = null; return; } // its ship was lost (the player with it)
            if (ride.SupplyState == AiPilot.Supply.Docked) Revive(ride.Base?.MarketId, rescued: ride);
            return;
        }
        if (Rescuer is { } aboard && Player.State == PlayerCharacter.Mode.OnFoot && Player.Interior.Host == aboard.Ship) // picked up: home to its base
        {
            ReleaseRescuer(keep: true);
            aboard.ResupplyNow();
            _riding = true;
            GD.Print($"[evacuation] picked up by {aboard.Ship.Name}; heading for {(aboard.Base?.DisplayName ?? "its base")}");
            return;
        }
        if (!BeaconOn) { ReleaseRescuer(); return; }
        if (Rescuer is { } r && (!r.Alive || r.SupplyState != AiPilot.Supply.OnDuty)) ReleaseRescuer();
        var me = Player.State == PlayerCharacter.Mode.Eva ? Player.Eva.GlobalPosition : Player.Interior.Host.GlobalPosition;
        Rescuer ??= FindRescuer(me);
        if (Rescuer is not { } pilot) return;
        var ship = pilot.Ship;
        var hatch = ship.GetChildren().OfType<Interaction.Airlock>().FirstOrDefault();
        if (hatch == null) return;
        if (ship.GlobalPosition.DistanceTo(me) > ApproachRangeM) // far: its own pilot flies there
        {
            pilot.ProcessMode = ProcessModeEnum.Inherit;
            ship.FlightAssist = true;
            hatch.Unlocked = false;
            pilot.SteerTo = me;
            return;
        }
        // Pickup approach: its own pilot stands down and the ship is flown doorway first to the player. Its airlock cycles
        // out and the outer hatch opens; held inside the open doorway, the person floats in (no reel, no teleport).
        pilot.ProcessMode = ProcessModeEnum.Disabled;
        Combat.SetFiring(ship, false);
        hatch.Unlocked = true;
        if (hatch.Cycle is { State: Simulation.Ships.AirlockCycle.Phase.Pressurised } cycle) cycle.CycleOut();
        if (!hatch.OuterOpen) hatch.SetOuter(true);
        ship.FlightAssist = false; // decoupled: assist can't match someone in orbit far from its reference frame
        var basis = ship.GlobalBasis.Orthonormalized();
        bool eva = Player.State == PlayerCharacter.Mode.Eva;
        var doorway = ship.GlobalTransform * (hatch.OpeningCenter + hatch.OpeningNormal.Normalized() * PickupDepthM);
        var goal = eva ? me : me + (hatch.OuterWorldPoint - me).Normalized() * StandOffVesselM;
        var velocity = eva ? Player.Eva.Velocity : ((RigidBody3D)Player.Interior.Host).LinearVelocity;
        var toLocal = basis.Transposed();
        ship.Command = Evacuation.ApproachCommand(ToN(toLocal * (goal - doorway)), ToN(toLocal * (ship.LinearVelocity - velocity)), ship.State);
    }

    /// <summary>The nearest patrol in beacon range that is on duty and not hostile to the player.</summary>
    AiPilot? FindRescuer(Vector3 at) => GetTree().GetNodesInGroup(CombatWorld.ShipGroup).OfType<ShipController>()
        .Select(s => s.GetNodeOrNull<AiPilot>("AiPilot"))
        .Where(p => p != null && p.CanProcess() && p.Alive && p.SupplyState == AiPilot.Supply.OnDuty
                    && !Combat.Reputation.AreHostile(Simulation.Factions.Reputation.Player, p.Ship.Faction)
                    && World.Universe.WorldOrigin.Together(p.Ship, Player.Vessel) && p.Ship.GlobalPosition.DistanceTo(at) < BeaconRangeM)
        .MinBy(p => p!.Ship.GlobalPosition.DistanceTo(at));

    /// <summary>Hands the rescuer back to its own pilot (and forgets it unless <paramref name="keep"/>).</summary>
    void ReleaseRescuer(bool keep = false)
    {
        if (Rescuer is not { } pilot) return;
        pilot.SteerTo = null;
        pilot.ProcessMode = ProcessModeEnum.Inherit;
        pilot.Ship.FlightAssist = true; // its own pilot flies coupled
        foreach (var hatch in pilot.Ship.GetChildren().OfType<Interaction.Airlock>())
        {
            hatch.Unlocked = false;
            hatch.SetOuter(false);
            hatch.Cycle?.CycleIn(); // shut and back to pressure
        }
        if (!keep) Rescuer = null;
    }

    static System.Numerics.Vector3 ToN(Vector3 v) => new(v.X, v.Y, v.Z);

    /// <param name="at">Market id of where to come to: the last docked station by default, or where a rescuer took the player.</param>
    /// <param name="rescued">The patrol that picked the player up: no infirmary, the player steps off onto the deck.</param>
    void Revive(string? at = null, AiPilot? rescued = null)
    {
        if (rescued != null && !ShipLost) Abandon(); // the adrift ship left behind stays out there as a derelict
        var plan = Revival.Decide(at ?? LastDockedAt, Economy.Markets, _account == null ? Economy.Fleet : Enumerable.Empty<Simulation.Economy.Trader>(), Economy.Data);
        var station = Economy.Station(plan.Station);
        // The main pad if it is free (or this ship's own); in co-op a friend may stand on it, then a berth.
        var pads = station?.FindChildren("*", "", true, false).OfType<DockingPort>().ToList();
        var port = pads?.FirstOrDefault(p => (p.Docked == null || p.Docked == Ship) && p.Fits(Ship.State.Definition)) ?? pads?.FirstOrDefault();
        if (station == null || port == null) { GD.PushError($"[respawn] station '{plan.Station}' has no docking port"); return; }

        // The body left behind: the hulk drifts on as it was going, with the cargo still in its hold (a lost ship left it already).
        if (!ShipLost)
        {
            var wreck = AddWreck(World.Universe.WorldOrigin.ToUniverse(Ship), Ship.GlobalBasis.GetRotationQuaternion(), Ship.LinearVelocity);
            wreck.AngularVelocity = Ship.AngularVelocity;
            Simulation.Economy.Salvage.MoveAll(Ship.State.Cargo, wreck.Hold, Economy.Data);
        }
        RecoverShip();
        ReleaseRescuer();
        _riding = false;
        if (Player.State == PlayerCharacter.Mode.Seated) Player.StandUp();
        Player.ReturnAboard(); // out of the EVA body, if in one
        Player.Eva.Carry(null); // whatever was in hand is lost
        Ship.DockedAt?.Toggle(Ship);
        // A fleet ship taken over is a Kestrel (captains fly Kestrels, TD-063); otherwise the insurer replaces the hull flown (TD-086).
        if (plan.FleetShip != null && GetTree().GetFirstNodeInGroup(PlayerShipSwap.Group) is PlayerShipSwap swap && swap.Hulls.FirstOrDefault() is { } kestrel)
            swap.Board(kestrel); // retargets this node's Ship

        // The station may be an AU away: put it at the engine origin exactly.
        if (World.Universe.Bubbles.Current is { } spaces)
        {
            if (Player.Interior.Host != Ship) Player.MoveToGrid(Ship.GetNode<ShipInterior>("Hull"), Vector3.Zero, Vector3.Forward); // off the wreck or rescuer: that one stays
            spaces.Relocate(Player, station.UniversePos);
        }
        else Origin.Recenter(station.UniversePos);
        station.Call("_PhysicsProcess", 0.0); // place the station now
        World.Universe.Bubbles.Enter(Ship, World.Universe.WorldOrigin.Of(station));
        Ship.ResetToFactory(port.GlobalTransform); // the ship on the pad: fresh systems, empty hold
        Ship.LinearVelocity = port.StationVelocity;
        if (!port.Toggle(Ship)) GD.PushWarning("[respawn] the pad is taken: the ship waits beside it unclamped");
        if (plan.FleetShip != null) Economy.TakeOver(plan.FleetShip, Ship.State.Cargo);
        long fee = rescued != null ? plan.Fee - Economy.Data.MedicalFee : plan.Fee; // picked up alive: no treatment
        Account.Credits -= fee; // may go into debt, like captains' wages

        var bed = port.StationGrid.GetNodeOrNull<Node3D>("Infirmary");
        if (bed != null && rescued == null) Player.MoveToGrid(port.StationGrid, bed.Position, bed.Basis * Vector3.Forward);
        else port.Disembark(Player);

        LastRevival = (rescued != null ? $"set down at {station.DisplayName} by {rescued.Ship.Name}" : $"woke in the {station.DisplayName} infirmary")
                      + $", billed {fee:N0} cr; " + (plan.FleetShip != null ? $"took over {plan.FleetShip.Name}" : "insured replacement on the pad");
        GD.Print($"[respawn] {LastRevival}");
    }

    /// <summary>A lost ship's node comes back into play (replacement on a pad, or a loaded save).</summary>
    public void RecoverShip()
    {
        if (!ShipLost) return;
        ShipLost = false;
        (Ship.CollisionLayer, Ship.CollisionMask) = (_shipLayer, _shipMask);
        Ship.Freeze = false;
        Ship.Visible = true;
    }

    /// <summary>Leaves an empty hulk shaped like the player's ship at a universe position, drifting at <paramref name="velocity"/> (local frame).</summary>
    public Wreck AddWreck(UniversePosition at, Quaternion rotation, Vector3 velocity)
    {
        var wreck = Wreck.Of(Ship);
        wreck.Name = $"PlayerWreck{Wrecks.Count() + 1}";
        var space = World.Universe.WorldOrigin.Of(Ship);
        space.Root.AddChild(wreck, forceReadableName: true);
        wreck.GlobalTransform = new Transform3D(new Basis(rotation), World.Universe.WorldOrigin.ToWorld(at, space));
        wreck.LinearVelocity = velocity;
        return wreck;
    }

    /// <summary>Loading a save: its wrecks replace the current ones.</summary>
    public void ClearWrecks()
    {
        foreach (var w in Wrecks.ToList())
        {
            Origin.Release(w);
            w.QueueFree();
        }
    }
}
