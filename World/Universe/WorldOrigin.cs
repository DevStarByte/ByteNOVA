using System;
using ByteNOVA.Gameplay.Player;
using ByteNOVA.Simulation.Universe;
using Godot;

namespace ByteNOVA.World.Universe;

/// <summary>
/// Floating origin. Godot positions are single precision, so the engine's (0,0,0) follows the player: when the player
/// gets <see cref="ThresholdM"/> from it, every node in <see cref="Group"/> moves back by that offset in one step and
/// <see cref="Offset"/> (the universe position of the engine origin) moves forward by it. Anything else that keeps world
/// positions (simulation lists, spawn points) listens to <see cref="Shifted"/>.
/// Ship interiors are unaffected: their grid proxies are top-level and ship-local by construction.
/// </summary>
public partial class WorldOrigin : Node
{
    /// <summary>Nodes whose global position is in world space and must move with a shift.</summary>
    public const string Group = "world_space";

    [Export] public PlayerCharacter Player { get; set; } = null!;
    [Export] public float ThresholdM { get; set; } = 5000f;

    /// <summary>Universe position of the engine's origin.</summary>
    public static UniversePosition Offset { get; private set; }
    /// <summary>Raised after a shift with the vector every world position was moved by (subtract it to follow).</summary>
    public static event Action<Vector3>? Shifted;

    public static UniversePosition ToUniverse(Vector3 world) => Offset + new System.Numerics.Vector3(world.X, world.Y, world.Z);

    public static Vector3 ToWorld(UniversePosition universe)
    {
        var local = universe - Offset;
        return new Vector3(local.X, local.Y, local.Z);
    }

    /// <summary>Puts the engine origin at a universe position (session start; no nodes move).</summary>
    public static void Reset(UniversePosition at) => Offset = at;

    public override void _PhysicsProcess(double delta)
    {
        var focus = Player.State == PlayerCharacter.Mode.Eva ? Player.Eva.GlobalPosition : Player.Interior.Ship.GlobalPosition;
        if (focus.Length() > ThresholdM) ShiftBy(focus);
    }

    /// <summary>Moves the engine origin to <paramref name="worldPoint"/> (everything in world space shifts by -worldPoint).</summary>
    public void ShiftBy(Vector3 worldPoint)
    {
        foreach (var node in GetTree().GetNodesInGroup(Group))
        {
            var n = (Node3D)node;
            n.GlobalPosition -= worldPoint;
            n.ResetPhysicsInterpolation(); // a 5 km jump must not be interpolated
        }
        Offset += new System.Numerics.Vector3(worldPoint.X, worldPoint.Y, worldPoint.Z);
        Shifted?.Invoke(worldPoint);
    }
}
