using System;
using System.Collections.Generic;
using System.Linq;
using ByteNOVA.Gameplay.Combat;
using ByteNOVA.Gameplay.Player;
using ByteNOVA.Gameplay.Ships;
using ByteNOVA.Simulation.Economy;
using ByteNOVA.Simulation.Persistence;
using ByteNOVA.Simulation.Ships;
using ByteNOVA.Simulation.Universe;
using ByteNOVA.World.Stations;
using ByteNOVA.World.Universe;
using Godot;

namespace ByteNOVA.Networking.Replication;

/// <summary>
/// The co-op players' own ships, on the host (TD-092). A newcomer signs for a starter Kestrel at any station's shipyard
/// kiosk (once, like the host's own start), and buys the yard's ships from their own account. A ship stays in the world
/// while its owner is away, and in the host's world save, keyed by who they are (their Steam id).
/// </summary>
public partial class CoopShips : Node
{
    public static CoopShips? Current { get; private set; }

    /// <summary>What one player owns here.</summary>
    public sealed class Holding
    {
        public ShipController Ship = null!;
        public Account Account = null!;
        public string? LastDockedAt;
        public RemotePlayer? Online;
    }

    public CombatWorld Combat { get; init; } = null!;
    readonly Dictionary<string, Holding> _holdings = new();
    public IReadOnlyDictionary<string, Holding> Holdings => _holdings;

    World.Economy.EconomyWorld Economy => (World.Economy.EconomyWorld)GetTree().GetFirstNodeInGroup(World.Economy.EconomyWorld.Group);
    PlayerShipSwap Swap => (PlayerShipSwap)GetTree().GetFirstNodeInGroup(PlayerShipSwap.Group);

    public override void _EnterTree() => Current = this;
    public override void _ExitTree() { if (Current == this) Current = null; }

    /// <summary>A player is back: their ship is theirs to fly again.</summary>
    public Holding? Return(RemotePlayer who)
    {
        if (!_holdings.TryGetValue(who.Key, out var mine) || mine.Online != null) return null;
        mine.Online = who;
        return mine;
    }

    /// <summary>Gone: the ship stays where it is, holding station.</summary>
    public void Away(RemotePlayer who)
    {
        if (!_holdings.TryGetValue(who.Key, out var mine) || mine.Online != who) return;
        mine.LastDockedAt = who.Respawn?.LastDockedAt ?? mine.LastDockedAt;
        mine.Online = null;
        mine.Ship.Command = default;
        mine.Ship.FlightAssist = true;
        Combat.SetFiring(mine.Ship, false);
    }

    /// <summary>
    /// At a yard's kiosk: signs a newcomer's starter ship over, or sells the yard's offer for the player's own credits (their
    /// old ship is taken in payment at the fleet price). Returns what happened; nothing is charged unless it worked.
    /// </summary>
    public string Trade(RemotePlayer who, OrbitalAnchor station, ShipOffer? offer)
    {
        if (!_holdings.TryGetValue(who.Key, out var mine))
        {
            if (FreePad(station, Swap.Hulls[0].State.Definition) is not { } berth) return "Every berth is taken. Come back when one is free.";
            mine = new Holding { Ship = Spawn(Swap.Hulls[0], station), Account = new Account(Economy.StartingCredits), LastDockedAt = station.MarketId, Online = who };
            _holdings[who.Key] = mine;
            Dock(mine.Ship, berth);
            who.Give(mine);
            return $"Signed. Your {mine.Ship.State.Definition.Model} is on the pad.";
        }
        if (mine.Online != who) return "Someone here already goes by that name."; // only without Steam ids (ENet)
        if (offer == null) return "No ships for sale here.";
        if (Swap.Hulls.FirstOrDefault(h => h.State.Definition.Id == offer.Ship) is not { } model) return "Yard closed.";
        var old = mine.Ship;
        if (old.State.Definition.Id == offer.Ship) return $"You already fly a {old.State.Definition.Model}.";
        if (old.DockedAt?.Station != station) return "Dock your ship here to trade it in.";
        if (FreePad(station, model.State.Definition) is not { } pad) return $"No free pad for a {model.State.Definition.Model}.";
        long value = Economy.Data.FleetShipPrice;
        if (mine.Account.Credits + value < offer.Price) return $"Not enough credits ({mine.Account.Credits:N0} + {value:N0} trade-in of {offer.Price:N0}).";
        mine.Account.Credits += value;
        if (!Shipyard.Buy(mine.Account, offer, station.MarketId)) { mine.Account.Credits -= value; return "Not sold here."; }
        mine.Ship = Spawn(model, station);
        Dock(mine.Ship, pad);
        Salvage.MoveAll(old.State.Cargo, mine.Ship.State.Cargo, Economy.Data);
        who.Give(mine);
        old.DockedAt?.Toggle(old);
        Swap.Park(old); // shortcut: a traded-in hull stays in the scene, hidden, because combat ids must stay stable; reuse them if yards get busy
        return $"Sold. Your {mine.Ship.State.Definition.Model} is on the pad.";
    }

    /// <summary>A free pad this ship fits on; the smallest that does, so big pads stay free for big ships.</summary>
    public static DockingPort? FreePad(OrbitalAnchor station, ShipDefinition ship) =>
        station.FindChildren("*", "", true, false).OfType<DockingPort>().Where(p => p.Docked == null && p.Fits(ship)).MinBy(p => p.MaxWidthM);

    static void Dock(ShipController ship, DockingPort pad)
    {
        ship.GlobalTransform = pad.GlobalTransform;
        ship.LinearVelocity = pad.StationVelocity;
        ship.ResetPhysicsInterpolation();
        if (!pad.Toggle(ship)) GD.PushWarning($"[coop] {ship.Name} could not be clamped onto {pad.Name}");
    }

    /// <summary>A docked ship was parked with its station out of everyone's sight; the station has orbited on since: back onto the pad.</summary>
    public override void _PhysicsProcess(double delta)
    {
        foreach (var h in _holdings.Values)
            if (h.Ship.DockedAt is { } pad && pad.IsVisibleInTree() && Origin.IsParked(h.Ship)) Origin.Place(h.Ship, WorldOrigin.ToUniverse(pad));
    }

    WorldOrigin Origin => GetNode<WorldOrigin>("/root/Main/WorldOrigin");

    ShipController Spawn(ShipController like, Node near)
    {
        var ship = GD.Load<PackedScene>(like.SceneFilePath).Instantiate<ShipController>();
        ship.Name = $"CoopShip{Combat.Ships.Count}";
        ship.DefinitionPath = like.DefinitionPath;
        ship.Faction = Simulation.Factions.Reputation.Player;
        WorldOrigin.Of(near).Root.AddChild(ship, forceReadableName: true);
        Combat.Register(ship);
        return ship;
    }

    // ---------------------------------------------------------------- world save

    public Dictionary<string, WorldSaveData.CoopPlayerSave> Capture()
    {
        var origin = Origin;
        return _holdings.ToDictionary(h => h.Key, h =>
        {
            var (ship, at, q) = (h.Value.Ship, origin.UniverseOf(h.Value.Ship), h.Value.Ship.GlobalBasis.GetRotationQuaternion());
            return new WorldSaveData.CoopPlayerSave
            {
                Credits = h.Value.Account.Credits, ShipModel = ship.State.Definition.Id, ShipJson = ShipSave.Serialize(ship.State), Cargo = WorldSave.Holdings(ship.State.Cargo),
                Position = new[] { at.X, at.Y, at.Z }, Rotation = new[] { q.X, q.Y, q.Z, q.W },
                Velocity = new[] { ship.LinearVelocity.X, ship.LinearVelocity.Y, ship.LinearVelocity.Z },
                DockedAt = ship.DockedAt?.Station?.MarketId, LastDockedAt = h.Value.Online?.Respawn?.LastDockedAt ?? h.Value.LastDockedAt,
            };
        });
    }

    /// <summary>
    /// The ships as the save has them; ones it doesn't know leave the world. Players online move with their ship. A record
    /// this build can't read (a model it doesn't have) is skipped with a warning.
    /// </summary>
    public void Restore(Dictionary<string, WorldSaveData.CoopPlayerSave>? saved)
    {
        saved ??= new();
        foreach (var h in _holdings.Values) h.Ship.DockedAt?.Toggle(h.Ship);
        foreach (var gone in _holdings.Keys.Where(k => !saved.ContainsKey(k)).ToList())
        {
            _holdings[gone].Online?.BecomeGuest();
            Swap.Park(_holdings[gone].Ship);
            _holdings.Remove(gone);
        }
        foreach (var (key, s) in saved)
        {
            var model = Swap.Hulls.FirstOrDefault(h => h.State.Definition.Id == s.ShipModel);
            ShipState state;
            try { state = ShipSave.Deserialize(s.ShipJson, (model ?? throw new InvalidOperationException($"unknown ship '{s.ShipModel}'")).State.Definition, model.Catalog); }
            catch (Exception ex) when (ex is InvalidOperationException or System.Text.Json.JsonException) { GD.PushWarning($"[coop] {key}'s ship not loaded: {ex.Message}"); continue; }
            var mine = _holdings.GetValueOrDefault(key);
            if (mine == null || mine.Ship.State.Definition.Id != s.ShipModel)
            {
                if (mine != null) Swap.Park(mine.Ship);
                mine = _holdings[key] = new Holding { Ship = Spawn(model, this), Online = mine?.Online };
            }
            mine.Account = new Account(s.Credits);
            mine.LastDockedAt = s.LastDockedAt;
            mine.Ship.ReplaceState(state);
            WorldSave.Fill(state.Cargo, s.Cargo, Economy.Data);
            var station = s.DockedAt is { } id ? Economy.Station(id) : null;
            var pad = station != null ? FreePad(station, state.Definition) : null;
            mine.Ship.GlobalBasis = new Basis(new Quaternion(s.Rotation[0], s.Rotation[1], s.Rotation[2], s.Rotation[3]).Normalized());
            mine.Ship.LinearVelocity = new Vector3(s.Velocity[0], s.Velocity[1], s.Velocity[2]);
            mine.Ship.AngularVelocity = Vector3.Zero;
            pad?.Clamp(mine.Ship);
            // Far from everyone it is parked, exactly there; docked, it goes onto its pad when the station is in play.
            Origin.Place(mine.Ship, station != null ? station.UniversePos : new UniversePosition(s.Position[0], s.Position[1], s.Position[2]));
            mine.Online?.Give(mine);
        }
    }
}
