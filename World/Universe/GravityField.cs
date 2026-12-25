using ByteNOVA.Gameplay.Player;
using ByteNOVA.Gameplay.Ships;
using ByteNOVA.Simulation.Universe;
using Godot;

namespace ByteNOVA.World.Universe;

/// <summary>
/// Gravity with patched frames. Inside a body's sphere of influence the local world rides with that body (the floating
/// origin advances at the body's orbital velocity) and ships and the EVA body feel its pull; between the planets the
/// local frame falls freely around the star, so nothing is felt. Crossing a boundary under one's own power converts
/// velocities into the new frame. Below a body's surface a ship is destroyed (no landing yet).
/// </summary>
public partial class GravityField : Node
{
    public const string Group = "gravity_field";

    [Export] public StarSystemView System { get; set; } = null!;
    [Export] public PlayerCharacter Player { get; set; } = null!;
    [Export] public WorldOrigin Origin { get; set; } = null!;

    /// <summary>The body the local player's frame rides with, or null (free fall around the star).</summary>
    public StarSystem.BodyDefinition? Frame => WorldOrigin.Main.Frame;
    /// <summary>Gravity at the player, m/s² (world vector).</summary>
    public Vector3 Acceleration { get; private set; }
    /// <summary>Height above the frame body's surface at the player, m (∞ without a frame).</summary>
    public double AltitudeM { get; private set; } = double.PositiveInfinity;

    // Right after the star-system clock and before anything places itself from universe positions (stations, ships),
    // so time and the moving frame advance together within a tick.
    public override void _Ready()
    {
        AddToGroup(Group);
        ProcessPhysicsPriority = -10;
    }

    public override void _PhysicsProcess(double delta)
    {
        foreach (var bubble in WorldOrigin.All) Step(bubble, delta);
    }

    /// <summary>Ships, wrecks and suits in this bubble: what gravity pulls on.</summary>
    global::System.Collections.Generic.IEnumerable<T> In<T>(string group, Bubble bubble) where T : Node
    {
        foreach (var node in GetTree().GetNodesInGroup(group))
            if (node is T t && WorldOrigin.Of(t) == bubble) yield return t;
    }

    void Step(Bubble bubble, double delta)
    {
        if (Origin.FocusOf(bubble) is not { } focusNode) return;
        var system = System.System;
        double t = System.TimeS;
        var focus = WorldOrigin.ToUniverse(focusNode);
        var frame = system.DominantBody(focus, t);

        if (frame?.Id != bubble.Frame?.Id)
        {
            // Flown across a boundary: re-express local velocities in the new frame. A teleport or a long-range jump
            // skips this (the drive arrives matched to its destination; a respawn starts at rest).
            bool continuous = bubble.HasLast && bubble.LastFocus.DistanceTo(focus) < 100_000;
            if (continuous)
            {
                var change = ToGodot(FrameVelocity(frame, t)) - ToGodot(FrameVelocity(bubble.Frame, t));
                foreach (var ship in In<ShipController>(Gameplay.Combat.CombatWorld.ShipGroup, bubble)) ship.LinearVelocity -= change;
                foreach (var wreck in In<Wreck>(Wreck.Group, bubble)) wreck.LinearVelocity -= change;
                foreach (var suit in In<EvaController>(EvaController.Group, bubble)) if (suit.Active) suit.Velocity -= change;
            }
            bubble.Frame = frame;
        }
        bubble.LastFocus = focus;
        bubble.HasLast = true;

        if (bubble.Frame == null)
        {
            if (!bubble.IsMain) return;
            Acceleration = Vector3.Zero;
            AltitudeM = double.PositiveInfinity;
            return;
        }

        // Ride with the body: everything local is carried along at its orbital velocity.
        bubble.Offset += UniversePosition.Scale(FrameVelocity(bubble.Frame, t), delta);

        foreach (var ship in In<ShipController>(Gameplay.Combat.CombatWorld.ShipGroup, bubble))
        {
            if (!ship.Visible || ship.ProcessMode == ProcessModeEnum.Disabled) continue;
            var at = WorldOrigin.ToUniverse(ship);
            ship.ApplyCentralForce(ToGodot(system.GravityOf(bubble.Frame, at, t)) * ship.Mass);
            if (!ship.State.Destroyed && system.PositionOf(bubble.Frame.Id, t).DistanceTo(at) < bubble.Frame.RadiusM)
                ship.State.ApplyDamage(1e9f); // hit the surface
        }
        foreach (var wreck in In<Wreck>(Wreck.Group, bubble))
        {
            if (wreck.ProcessMode == ProcessModeEnum.Disabled) continue; // parked
            wreck.ApplyCentralForce(ToGodot(system.GravityOf(bubble.Frame, WorldOrigin.ToUniverse(wreck), t)) * wreck.Mass);
        }
        foreach (var suit in In<EvaController>(EvaController.Group, bubble))
            if (suit.Active) suit.Velocity += ToGodot(system.GravityOf(bubble.Frame, WorldOrigin.ToUniverse(suit), t)) * (float)delta;

        if (!bubble.IsMain) return;
        Acceleration = ToGodot(system.GravityOf(bubble.Frame, focus, t));
        AltitudeM = system.PositionOf(bubble.Frame.Id, t).DistanceTo(focus) - bubble.Frame.RadiusM;
    }

    /// <summary>How fast a bubble's frame moves through the system, m/s.</summary>
    public Vector3 FrameVelocity(Bubble bubble) => ToGodot(FrameVelocity(bubble.Frame, System.TimeS));

    UniversePosition FrameVelocity(StarSystem.BodyDefinition? body, double t) => body == null ? default : System.System.VelocityOf(body.Id, t);

    static Vector3 ToGodot(UniversePosition v) => new((float)v.X, (float)v.Y, (float)v.Z);
}
