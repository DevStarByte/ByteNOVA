using System.Collections.Generic;
using System.Linq;
using ByteNOVA.Gameplay.Interaction;
using ByteNOVA.Simulation.Economy;
using Godot;

namespace ByteNOVA.Gameplay.Ships;

/// <summary>
/// The hulk of a dead ship (TD-066/TD-075): a burnt copy of its hull that drifts on with the velocity it died with, and
/// keeps its cargo hold. Its hatches still open by hand, and inside it is walkable (TD-083): its own grid, weightless
/// (no power for the plating) and in vacuum (a hull that was destroyed is holed), with the cargo bay hatch on its deck.
/// Gravity pulls it like a ship (<see cref="World.Universe.GravityField"/>); it parks with the floating origin when far.
/// </summary>
public partial class Wreck : RigidBody3D
{
    public const string Group = "wrecks";

    public CargoHold Hold { get; private set; } = null!;
    /// <summary>Hatch outer points, wreck-local (from the ship's airlocks).</summary>
    public IEnumerable<Vector3> Hatches => GetChildren().OfType<Airlock>().Select(a => a.OuterOffset);
    /// <summary>Whose ship it was: the player's own, so taking from it is no theft.</summary>
    public string Faction { get; set; } = Simulation.Factions.Reputation.Player;
    /// <summary>Bounding radius, m (AI hazard).</summary>
    public float RadiusM { get; private set; }
    /// <summary>Seconds in play before salvage crews clear it; null = stays (the player's own wrecks).</summary>
    public double? LifetimeS { get; set; }
    /// <summary>Seconds in play so far (a parked wreck doesn't age).</summary>
    public double AgeS { get; set; }
    public string Model { get; private set; } = "";

    public IEnumerable<Vector3> HatchWorldPoints => Hatches.Select(h => GlobalTransform * h);

    /// <summary>
    /// A hulk shaped like <paramref name="ship"/>, inside and out, empty, with the ship's mass and hold size, its hatches and
    /// cargo bay hatch. Add it to the tree, then place it.
    /// </summary>
    public static Wreck Of(ShipController ship)
    {
        var wreck = new Wreck
        {
            Hold = new CargoHold(ship.State.Cargo.CapacityM3),
            Faction = ship.Faction,
            Model = ship.State.Definition.Model,
            RadiusM = 0.5f * new Vector3(ship.State.Definition.Hull.Width, ship.State.Definition.Hull.Height, ship.State.Definition.Hull.Length).Length(),
            Mass = ship.Mass,
            GravityScale = 0f, // gravity comes from the star system, like for ships
            LinearDampMode = DampMode.Replace, LinearDamp = 0f,
            AngularDampMode = DampMode.Replace, AngularDamp = 0f,
            CanSleep = false,
        };
        var scorched = new StandardMaterial3D { AlbedoColor = new Color(0.08f, 0.07f, 0.065f), Roughness = 0.95f };
        var toShip = ship.GlobalTransform.AffineInverse();
        // The whole hull, cabin included, as the wreck's own walkable grid: weightless, nothing powered.
        var grid = new ShipInterior { Name = "Hull", DeckGravity = 0f };
        wreck.AddChild(grid);
        foreach (var mesh in ship.GetNode("Hull").FindChildren("*", "MeshInstance3D", true, false).OfType<MeshInstance3D>())
            if (mesh.Mesh != null) grid.AddChild(new MeshInstance3D { Mesh = mesh.Mesh, Visible = mesh.Visible, Transform = toShip * mesh.GlobalTransform, MaterialOverride = scorched });
        // The outer shell and small parts: only seen, so beside the grid, where they get no colliders. Its lights stay dead.
        foreach (var part in ship.GetNodeOrNull("Fittings")?.FindChildren("*", "GeometryInstance3D", true, false) ?? new())
        {
            GeometryInstance3D? copy = part switch
            {
                MeshInstance3D m => new MeshInstance3D { Mesh = m.Mesh },
                MultiMeshInstance3D m => new MultiMeshInstance3D { Multimesh = m.Multimesh },
                _ => null, // painted lettering burns off
            };
            if (copy == null) continue;
            copy.Transform = toShip * ((Node3D)part).GlobalTransform;
            copy.MaterialOverride = scorched;
            wreck.AddChild(copy);
        }
        foreach (var shape in ship.GetChildren().OfType<CollisionShape3D>())
            wreck.AddChild(new CollisionShape3D { Shape = shape.Shape, Transform = shape.Transform });
        foreach (var hatch in ship.GetChildren().OfType<Airlock>())
            wreck.AddChild(new Airlock
            {
                Ship = wreck, Transform = hatch.Transform, OuterOffset = hatch.OuterOffset, InnerStandPoint = hatch.InnerStandPoint,
                OpeningCenter = hatch.OpeningCenter, OpeningNormal = hatch.OpeningNormal, OpeningSize = hatch.OpeningSize,
                StartsOpen = true, // a hulk's hatches stand open (blown or forced): float straight in
            });
        foreach (var bay in ship.GetChildren().OfType<CargoAccess>())
            wreck.AddChild(new CargoAccess { Ship = wreck, Transform = bay.Transform });
        return wreck;
    }

    /// <summary>
    /// An AI ship dies (TD-081): its hulk drifts on with <paramref name="cargo"/> (its own hold, or for a trader the trader's)
    /// and is cleared after <see cref="EconomyData.WreckLifetimeS"/>; past <see cref="EconomyData.WreckCap"/> the oldest AI wreck goes.
    /// </summary>
    public static Wreck Leave(ShipController ship, CargoHold cargo, EconomyData data)
    {
        var wreck = Of(ship);
        wreck.LifetimeS = data.WreckLifetimeS;
        ship.GetParent().AddChild(wreck);
        wreck.GlobalTransform = ship.GlobalTransform;
        wreck.LinearVelocity = ship.LinearVelocity;
        wreck.AngularVelocity = ship.AngularVelocity;
        wreck.AddCollisionExceptionWith(ship); // the dead ship's body lingers hidden until its replacement: don't shove apart
        Salvage.MoveAll(cargo, wreck.Hold, data);
        var ai = wreck.GetTree().GetNodesInGroup(Group).OfType<Wreck>().Where(w => w.LifetimeS != null && !w.IsQueuedForDeletion()).OrderByDescending(w => w.AgeS).ToList();
        foreach (var old in ai.Take(ai.Count - data.WreckCap)) old.Clear();
        return wreck;
    }

    public override void _PhysicsProcess(double delta)
    {
        AgeS += delta;
        if (AgeS > LifetimeS) Clear();
    }

    void Clear()
    {
        QueueFree(); // a parked one is dropped by WorldOrigin once freed
    }

    public override void _EnterTree()
    {
        AddToGroup(Group);
        AddToGroup(World.Universe.WorldOrigin.Group); // shifts with the floating origin, parks when far
    }
}
