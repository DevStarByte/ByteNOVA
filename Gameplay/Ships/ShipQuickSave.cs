using System;
using System.Collections.Generic;
using System.Linq;
using ByteNOVA.Gameplay.Player;
using ByteNOVA.Simulation.Persistence;
using ByteNOVA.Simulation.Ships;
using ByteNOVA.World.Universe;
using Godot;

namespace ByteNOVA.Gameplay.Ships;

/// <summary>
/// F5 saves the world, F6 loads it (world save v7, the character and their suits since TD-088; TD-060/065/066/075): game time, credits and cargo, every market and trader,
/// the ship's systems, the player's faction standings, where the ship is (universe position, rotation, velocity) or the
/// station it's docked at, the station the player last docked at (where they wake after dying) and the wrecks they left
/// (drifting, with their cargo).
/// Atomic write with a .bak fallback.
/// </summary>
public partial class ShipQuickSave : Node
{
    [Export] public ShipController Ship { get; set; } = null!;
    [Export] public string SavePath { get; set; } = "user://saves/world.json";
    [Export] public World.Economy.EconomyWorld Economy { get; set; } = null!;
    [Export] public StarSystemView System { get; set; } = null!;
    [Export] public WorldOrigin Origin { get; set; } = null!;
    [Export] public PlayerCharacter Player { get; set; } = null!;
    [Export] public PlayerRespawn Respawn { get; set; } = null!;

    World.Agents.AgentDirector? Agents => GetTree().GetFirstNodeInGroup(World.Agents.AgentDirector.Group) as World.Agents.AgentDirector;

    public override void _UnhandledInput(InputEvent e)
    {
        if (GetTree().Paused) return;
        if (e.IsActionPressed("quick_save")) Save();
        else if (e.IsActionPressed("quick_load")) Load();
    }

    /// <summary>Friends' ships as last loaded: played alone, the world keeps them for the next co-op session (TD-092).</summary>
    global::System.Collections.Generic.Dictionary<string, WorldSaveData.CoopPlayerSave>? _awayPlayers;

    public bool Save()
    {
        string path = ProjectSettings.GlobalizePath(SavePath);
        try
        {
            var q = Ship.GlobalBasis.GetRotationQuaternion();
            var at = WorldOrigin.ToUniverse(Ship);
            var save = new WorldSaveData
            {
                TimeS = System.TimeS,
                ShipJson = ShipSave.Serialize(Ship.State),
                ShipModel = Ship.State.Definition.Id,
                Position = new[] { at.X, at.Y, at.Z },
                Rotation = new[] { q.X, q.Y, q.Z, q.W },
                Velocity = new[] { Ship.LinearVelocity.X, Ship.LinearVelocity.Y, Ship.LinearVelocity.Z },
                DockedAt = Ship.DockedAt?.Station?.MarketId,
                Character = Player.Profile,
                LastDockedAt = Respawn.LastDockedAt,
                Derelicts = Respawn.Wrecks.Select(w =>
                {
                    var p = Origin.UniverseOf(w);
                    var r = w.GlobalBasis.GetRotationQuaternion();
                    return new WorldSaveData.WreckSave
                    {
                        Position = new[] { p.X, p.Y, p.Z }, Rotation = new[] { r.X, r.Y, r.Z, r.W },
                        Velocity = new[] { w.LinearVelocity.X, w.LinearVelocity.Y, w.LinearVelocity.Z }, Cargo = WorldSave.Holdings(w.Hold),
                        Faction = w.Faction, AgeS = w.AgeS,
                    };
                }).ToList(),
                Crates = GetTree().GetNodesInGroup(FloatingCrate.Group).OfType<FloatingCrate>().Where(c => !c.IsQueuedForDeletion()).Select(c =>
                {
                    var p = Origin.UniverseOf(c);
                    return new WorldSaveData.CrateSave
                    {
                        Position = new[] { p.X, p.Y, p.Z }, Velocity = new[] { c.LinearVelocity.X, c.LinearVelocity.Y, c.LinearVelocity.Z },
                        Good = c.Crate.Good, Tonnes = c.Crate.Tonnes,
                    };
                }).ToList(),
            };
            WorldSave.CaptureEconomy(save, Economy.Markets, Economy.Traders, Economy.Account, Ship.State.Cargo);
            save.Standings = Reputation.Capture();
            save.Contracts = Economy.Contracts.Capture();
            save.RocksCut = Sectors.Map.CaptureCut(); // every field with cut or scanned rocks, loaded or not (TD-084)
            save.RocksScanned = Sectors.Map.CaptureScanned();
            save.Miners = Agents?.Capture() ?? new();
            save.Factions = Agents?.CaptureFactions();
            save.CoopPlayers = Networking.Replication.CoopShips.Current?.Capture() ?? _awayPlayers;
            save.FleetAgents = Agents?.CaptureFleet() ?? new();
            save.PlayerStations = (GetTree().GetFirstNodeInGroup(World.Stations.StationConstructionWorld.Group) as World.Stations.StationConstructionWorld)?.Capture();
            ShipSave.WriteAtomic(path, WorldSave.Serialize(save));
            GD.Print($"[save] world saved to {path}");
            return true;
        }
        catch (Exception ex) when (ex is InvalidOperationException or global::System.IO.IOException or UnauthorizedAccessException)
        {
            GD.PushWarning($"[save] {ex.Message}");
            return false;
        }
    }

    public bool Load()
    {
        string path = ProjectSettings.GlobalizePath(SavePath);
        try
        {
            var save = WorldSave.Load(path);
            // Resolve everything that can fail before changing anything: a bad save must not leave a half-loaded world.
            // The hull the save was flying (TD-086): older saves fly the Kestrel, the first hull.
            var swap = GetTree().GetFirstNodeInGroup(PlayerShipSwap.Group) as PlayerShipSwap;
            var hull = swap == null ? Ship : (save.ShipModel is { } model ? swap.Hull(model) : swap.Hulls.FirstOrDefault())
                       ?? throw new InvalidOperationException($"Saved ship model '{save.ShipModel}' isn't flyable here");
            var state = ShipSave.Deserialize(save.ShipJson, hull.State.Definition, hull.Catalog);
            var stationBuild = GetTree().GetFirstNodeInGroup(World.Stations.StationConstructionWorld.Group) as World.Stations.StationConstructionWorld;
            stationBuild?.PrepareLoad(save.PlayerStations); // anchors and station markets exist before stock and docking are restored
            var station = save.DockedAt is { } id ? Economy.Station(id) : null;
            var port = station?.FindChildren("*", "", true, false).OfType<DockingPort>().FirstOrDefault();
            if (station != null && port == null) throw new InvalidOperationException($"Saved station '{save.DockedAt}' has no docking port");
            ShipState AnyModel(string json) // an AI ship's save, by its own model (a miner flies a Kestrel whatever the player flies)
            {
                string model = ShipSave.DefinitionIdOf(json);
                var refShip = swap?.Hulls.FirstOrDefault(h => h.State.Definition.Id == model) ?? Ship;
                return ShipSave.Deserialize(json, refShip.State.Definition, refShip.Catalog);
            }
            var minerShips = save.Miners.Select(m => AnyModel(m.ShipJson)).ToList();
            var fleetShips = save.FleetAgents.Select(f => AnyModel(f.ShipJson)).ToList();
            Sectors.Map.Validate(save.RocksCut); // check the rock records against the fields first
            var warships = (save.Factions?.Forces.SelectMany(f => f.Ships) ?? Enumerable.Empty<Simulation.Agents.WarshipSave>())
                .ToDictionary(w => w.Id, w => AnyModel(w.ShipJson));
            Ship.DockedAt?.Toggle(Ship);
            swap?.Board(hull); // retargets this node's Ship too
            Ship.ReplaceState(state);
            Economy.PrepareFleet(save);
            WorldSave.RestoreEconomy(save, Economy.Data, Economy.Markets, Economy.Traders, Economy.Account, Ship.State.Cargo);
            Reputation.Restore(save.Standings);
            Player.SetProfile(save.Character); // who you were and what you wore
            Economy.Contracts.Restore(save.Contracts);
            Sectors.Map.Restore(save.RocksCut, save.RocksScanned);
            foreach (var field in Sectors.AllNodes) field.RefreshAll();
            Agents?.Restore(save.Miners, minerShips); // after the rocks: miners pick up their cut where it is
            if (save.FleetAgents.Count > 0) Agents?.RestoreFleet(save.FleetAgents, fleetShips);
            if (save.Factions != null) Agents?.RestoreFactions(save.Factions, warships);
            System.SetTime(save.TimeS);
            Respawn.LastDockedAt = save.LastDockedAt;
            Respawn.ClearWrecks();
            foreach (var d in save.Derelicts)
            {
                var r = d.Rotation;
                var wreck = Respawn.AddWreck(new Simulation.Universe.UniversePosition(d.Position[0], d.Position[1], d.Position[2]),
                    new Quaternion(r[0], r[1], r[2], r[3]).Normalized(), new Vector3(d.Velocity[0], d.Velocity[1], d.Velocity[2]));
                WorldSave.Fill(wreck.Hold, d.Cargo, Economy.Data);
                wreck.Faction = d.Faction;
                wreck.AgeS = d.AgeS;
                if (d.Faction != Simulation.Factions.Reputation.Player) wreck.LifetimeS = Economy.Data.WreckLifetimeS;
            }
            foreach (var old in GetTree().GetNodesInGroup(FloatingCrate.Group).OfType<FloatingCrate>()) { Origin.Release(old); old.QueueFree(); }
            foreach (var c in save.Crates.Where(c => Economy.Data.Commodities.Any(g => g.Id == c.Good)))
            {
                var box = FloatingCrate.Make(new Simulation.Economy.Crate(c.Good, c.Tonnes), Economy.Data);
                GetParent().AddChild(box);
                box.GlobalPosition = WorldOrigin.ToWorld(new Simulation.Universe.UniversePosition(c.Position[0], c.Position[1], c.Position[2]));
                box.LinearVelocity = new Vector3(c.Velocity[0], c.Velocity[1], c.Velocity[2]);
            }

            if (station != null && port != null)
            {
                Origin.Recenter(station.UniversePos);
                station.Call("_PhysicsProcess", 0.0); // place the station now
                Ship.GlobalTransform = port.GlobalTransform;
                Ship.LinearVelocity = port.StationVelocity;
                port.Toggle(Ship);
            }
            else
            {
                Origin.Recenter(new Simulation.Universe.UniversePosition(save.Position[0], save.Position[1], save.Position[2]));
                var r = save.Rotation;
                Ship.GlobalTransform = new Transform3D(new Basis(new Quaternion(r[0], r[1], r[2], r[3]).Normalized()), Vector3.Zero);
                Ship.LinearVelocity = new Vector3(save.Velocity[0], save.Velocity[1], save.Velocity[2]);
            }
            Ship.AngularVelocity = Vector3.Zero;
            Ship.ResetPhysicsInterpolation();
            if (Player.State == PlayerCharacter.Mode.Eva) Player.ReturnAboard();
            else if (Player.State == PlayerCharacter.Mode.OnFoot && Player.Interior.Host != Ship) // was on a station's deck: back aboard
                Player.MoveToGrid(Ship.GetNode<ShipInterior>("Hull"), Ship.GetNode<ShipInterior>("Hull").SpawnPoint?.Position ?? Vector3.Zero, Vector3.Forward);
            _awayPlayers = save.CoopPlayers;
            Networking.Replication.CoopShips.Current?.Restore(save.CoopPlayers);
            GD.Print($"[save] world loaded from {path}");
            return true;
        }
        catch (Exception ex) when (ex is InvalidOperationException or global::System.IO.IOException or UnauthorizedAccessException or global::System.Text.Json.JsonException)
        {
            GD.PushWarning($"[save] {ex.Message}");
            return false;
        }
    }

    SectorStreamer Sectors => (SectorStreamer)GetTree().GetFirstNodeInGroup(SectorStreamer.GroupName);

    Simulation.Factions.Reputation Reputation => ((Gameplay.Combat.CombatWorld)GetTree().GetFirstNodeInGroup(Gameplay.Combat.CombatWorld.WorldGroup)).Reputation;
}
