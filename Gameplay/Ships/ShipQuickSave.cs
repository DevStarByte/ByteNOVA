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
/// F5 saves the world, F6 loads it (world save v4, TD-060/065/066/075): game time, credits and cargo, every market and trader,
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

    public bool Save()
    {
        string path = ProjectSettings.GlobalizePath(SavePath);
        try
        {
            var q = Ship.GlobalBasis.GetRotationQuaternion();
            var at = WorldOrigin.ToUniverse(Ship.GlobalPosition);
            var save = new WorldSaveData
            {
                TimeS = System.TimeS,
                ShipJson = ShipSave.Serialize(Ship.State),
                Position = new[] { at.X, at.Y, at.Z },
                Rotation = new[] { q.X, q.Y, q.Z, q.W },
                Velocity = new[] { Ship.LinearVelocity.X, Ship.LinearVelocity.Y, Ship.LinearVelocity.Z },
                DockedAt = Ship.DockedAt?.Station?.MarketId,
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
            save.Miners = Agents?.Capture() ?? new();
            save.Factions = Agents?.CaptureFactions();
            foreach (var field in MineableFields())
            {
                save.RocksCut[field.FieldId] = field.Rocks!.CaptureCut();
                save.RocksScanned[field.FieldId] = field.Rocks.Scanned.OrderBy(i => i).ToList();
            }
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
            var state = ShipSave.Deserialize(save.ShipJson, Ship.State.Definition, Ship.Catalog);
            var station = save.DockedAt is { } id ? Economy.Station(id) : null;
            var port = station?.FindChildren("*", "", true, false).OfType<DockingPort>().FirstOrDefault();
            if (station != null && port == null) throw new InvalidOperationException($"Saved station '{save.DockedAt}' has no docking port");
            var minerShips = save.Miners.Select(m => ShipSave.Deserialize(m.ShipJson, Ship.State.Definition, Ship.Catalog)).ToList();
            var warships = (save.Factions?.Forces.SelectMany(f => f.Ships) ?? Enumerable.Empty<Simulation.Agents.WarshipSave>())
                .ToDictionary(w => w.Id, w => ShipSave.Deserialize(w.ShipJson, Ship.State.Definition, Ship.Catalog));
            var fields = MineableFields().ToList();
            foreach (var field in fields) // check the rock records against a scratch copy first
                new Simulation.Mining.RockField(field.Rocks!.Belt, field.Seed, field.Rocks.Rocks.Select(r => r.InitialMassKg / field.Rocks.Belt.DensityKgPerM3).ToList())
                    .RestoreCut(save.RocksCut.GetValueOrDefault(field.FieldId) ?? new());
            Ship.DockedAt?.Toggle(Ship);
            Ship.ReplaceState(state);
            Economy.PrepareFleet(save);
            WorldSave.RestoreEconomy(save, Economy.Data, Economy.Markets, Economy.Traders, Economy.Account, Ship.State.Cargo);
            Reputation.Restore(save.Standings);
            Economy.Contracts.Restore(save.Contracts);
            foreach (var field in fields)
            {
                field.Rocks!.RestoreCut(save.RocksCut.GetValueOrDefault(field.FieldId) ?? new());
                field.Rocks.RestoreScanned(save.RocksScanned.GetValueOrDefault(field.FieldId) ?? new());
                field.RefreshAll();
            }
            Agents?.Restore(save.Miners, minerShips); // after the rocks: miners pick up their cut where it is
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
            GD.Print($"[save] world loaded from {path}");
            return true;
        }
        catch (Exception ex) when (ex is InvalidOperationException or global::System.IO.IOException or UnauthorizedAccessException or global::System.Text.Json.JsonException)
        {
            GD.PushWarning($"[save] {ex.Message}");
            return false;
        }
    }

    System.Collections.Generic.IEnumerable<World.Asteroids.AsteroidField> MineableFields() =>
        GetTree().GetNodesInGroup(World.Asteroids.AsteroidField.Group).OfType<World.Asteroids.AsteroidField>().Where(f => f.Rocks != null && f.FieldId != "");

    Simulation.Factions.Reputation Reputation => ((Gameplay.Combat.CombatWorld)GetTree().GetFirstNodeInGroup(Gameplay.Combat.CombatWorld.WorldGroup)).Reputation;
}
