using System.Collections.Generic;
using System.Linq;
using ByteNOVA.Gameplay.Interaction;
using ByteNOVA.Simulation.Economy;
using Godot;

namespace ByteNOVA.Gameplay.Ships;

/// <summary>
/// The hulk of a dead ship (TD-066/TD-075): a burnt copy of its hull that drifts on with the velocity it died with, and
/// keeps its cargo hold. Its hatches still open by hand, so a suited player can take the cargo out crate by crate.
/// Gravity pulls it like a ship (<see cref="World.Universe.GravityField"/>); it parks with the floating origin when far.
/// </summary>
public partial class Wreck : RigidBody3D
{
    public const string Group = "wrecks";

    public CargoHold Hold { get; private set; } = null!;
    /// <summary>Hatch outer points, wreck-local (from the ship's airlocks).</summary>
    public IReadOnlyList<Vector3> Hatches { get; private set; } = new List<Vector3>();
    /// <summary>Whose ship it was: the player's own, so taking from it is no theft.</summary>
    public string Faction { get; private set; } = Simulation.Factions.Reputation.Player;
    public string Model { get; private set; } = "";

    public IEnumerable<Vector3> HatchWorldPoints => Hatches.Select(h => GlobalTransform * h);

    /// <summary>A hulk shaped like <paramref name="ship"/>, empty, with the ship's mass and hold size. Add it to the tree, then place it.</summary>
    public static Wreck Of(ShipController ship)
    {
        var wreck = new Wreck
        {
            Hold = new CargoHold(ship.State.Cargo.CapacityM3),
            Hatches = ship.GetChildren().OfType<Airlock>().Select(a => a.OuterOffset).ToList(),
            Faction = ship.Faction,
            Model = ship.State.Definition.Model,
            Mass = ship.Mass,
            GravityScale = 0f, // gravity comes from the star system, like for ships
            LinearDampMode = DampMode.Replace, LinearDamp = 0f,
            AngularDampMode = DampMode.Replace, AngularDamp = 0f,
            CanSleep = false,
        };
        var scorched = new StandardMaterial3D { AlbedoColor = new Color(0.08f, 0.07f, 0.065f), Roughness = 0.95f };
        var toShip = ship.GlobalTransform.AffineInverse();
        var outside = ship.GetNodeOrNull("Hull/Exterior") ?? ship.GetNode("Hull"); // the hulk is seen from outside
        foreach (var mesh in outside.FindChildren("*", "MeshInstance3D", true, false).OfType<MeshInstance3D>())
            wreck.AddChild(new MeshInstance3D { Mesh = mesh.Mesh, Transform = toShip * mesh.GlobalTransform, MaterialOverride = scorched });
        foreach (var shape in ship.GetChildren().OfType<CollisionShape3D>())
            wreck.AddChild(new CollisionShape3D { Shape = shape.Shape, Transform = shape.Transform });
        return wreck;
    }

    public override void _EnterTree()
    {
        AddToGroup(Group);
        AddToGroup(World.Universe.WorldOrigin.Group); // shifts with the floating origin, parks when far
    }
}
