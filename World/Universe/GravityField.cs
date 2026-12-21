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
    [Export] public StarSystemView System { get; set; } = null!;
    [Export] public PlayerCharacter Player { get; set; } = null!;

    /// <summary>The body the local frame rides with, or null (free fall around the star).</summary>
    public StarSystem.BodyDefinition? Frame { get; private set; }
    /// <summary>Gravity at the player, m/s² (world vector).</summary>
    public Vector3 Acceleration { get; private set; }
    /// <summary>Height above the frame body's surface at the player, m (∞ without a frame).</summary>
    public double AltitudeM { get; private set; } = double.PositiveInfinity;

    // Right after the star-system clock and before anything places itself from universe positions (stations, ships),
    // so time and the moving frame advance together within a tick.
    public override void _Ready() => ProcessPhysicsPriority = -10;

    UniversePosition _lastFocus;
    bool _hasLast;

    public override void _PhysicsProcess(double delta)
    {
        var system = System.System;
        double t = System.TimeS;
        var focusNode = Player.State == PlayerCharacter.Mode.Eva ? (Node3D)Player.Eva : Player.Interior.Host;
        var focus = WorldOrigin.ToUniverse(focusNode.GlobalPosition);
        var frame = system.DominantBody(focus, t);

        if (frame?.Id != Frame?.Id)
        {
            // Flown across a boundary: re-express local velocities in the new frame. A teleport or a long-range jump
            // skips this (the drive arrives matched to its destination; a respawn starts at rest).
            bool continuous = _hasLast && _lastFocus.DistanceTo(focus) < 100_000;
            if (continuous)
            {
                var change = ToGodot(FrameVelocity(frame, t)) - ToGodot(FrameVelocity(Frame, t));
                foreach (var node in GetTree().GetNodesInGroup(Gameplay.Combat.CombatWorld.ShipGroup)) ((ShipController)node).LinearVelocity -= change;
                foreach (var node in GetTree().GetNodesInGroup(Wreck.Group)) ((Wreck)node).LinearVelocity -= change;
                if (Player.Eva.Active) Player.Eva.Velocity -= change;
            }
            Frame = frame;
        }
        _lastFocus = focus;
        _hasLast = true;

        if (Frame == null)
        {
            Acceleration = Vector3.Zero;
            AltitudeM = double.PositiveInfinity;
            return;
        }

        // Ride with the body: everything local is carried along at its orbital velocity.
        var v = FrameVelocity(Frame, t);
        WorldOrigin.Advance(UniversePosition.Scale(v, delta));

        foreach (var node in GetTree().GetNodesInGroup(Gameplay.Combat.CombatWorld.ShipGroup))
        {
            var ship = (ShipController)node;
            if (!ship.Visible || ship.ProcessMode == ProcessModeEnum.Disabled) continue;
            var at = WorldOrigin.ToUniverse(ship.GlobalPosition);
            var g = ToGodot(system.GravityOf(Frame, at, t));
            ship.ApplyCentralForce(g * ship.Mass);
            if (!ship.State.Destroyed && system.PositionOf(Frame.Id, t).DistanceTo(at) < Frame.RadiusM)
                ship.State.ApplyDamage(1e9f); // hit the surface
        }
        foreach (var node in GetTree().GetNodesInGroup(Wreck.Group))
        {
            var wreck = (Wreck)node;
            if (wreck.ProcessMode == ProcessModeEnum.Disabled) continue; // parked
            wreck.ApplyCentralForce(ToGodot(system.GravityOf(Frame, WorldOrigin.ToUniverse(wreck.GlobalPosition), t)) * wreck.Mass);
        }
        if (Player.Eva.Active)
            Player.Eva.Velocity += ToGodot(system.GravityOf(Frame, WorldOrigin.ToUniverse(Player.Eva.GlobalPosition), t)) * (float)delta;

        Acceleration = ToGodot(system.GravityOf(Frame, focus, t));
        AltitudeM = system.PositionOf(Frame.Id, t).DistanceTo(focus) - Frame.RadiusM;
    }

    UniversePosition FrameVelocity(StarSystem.BodyDefinition? body, double t) => body == null ? default : System.System.VelocityOf(body.Id, t);

    static Vector3 ToGodot(UniversePosition v) => new((float)v.X, (float)v.Y, (float)v.Z);
}
