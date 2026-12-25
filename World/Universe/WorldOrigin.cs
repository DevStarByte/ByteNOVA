using System;
using System.Collections.Generic;
using System.Linq;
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
    /// <summary>World-space nodes farther than this are parked: exact universe position kept, hidden, frozen.</summary>
    [Export] public float ParkDistanceM { get; set; } = 150_000f;

    readonly Dictionary<Node3D, (UniversePosition At, bool WasVisible)> _parked = new();

    public bool IsParked(Node3D node) => _parked.ContainsKey(node);

    /// <summary>Where a world-space node is in the universe, exact for a parked one too.</summary>
    public UniversePosition UniverseOf(Node3D node) => _parked.TryGetValue(node, out var p) ? p.At : ToUniverse(node.GlobalPosition);

    /// <summary>Forget a parked node because something put it back into play itself (a pooled ship launched nearby).</summary>
    public void Release(Node3D node) => _parked.Remove(node);

    /// <summary>Where a parked node really is, or null if it's in play.</summary>
    public UniversePosition? ParkedAt(Node3D node) => _parked.TryGetValue(node, out var p) ? p.At : null;

    /// <summary>
    /// Puts a world-space node at a universe position (an AI ship dropping out of a jump): in play if it's near, else
    /// parked there, shown again when the player comes close. True if it's in play.
    /// </summary>
    public bool Place(Node3D node, UniversePosition at)
    {
        var local = ToWorld(at);
        if (local.Length() > ParkDistanceM * 0.9f)
        {
            _parked[node] = (at, true);
            node.Visible = false;
            node.ProcessMode = ProcessModeEnum.Disabled;
            return false;
        }
        _parked.Remove(node);
        node.GlobalPosition = local;
        node.ResetPhysicsInterpolation();
        node.Visible = true;
        node.ProcessMode = ProcessModeEnum.Inherit;
        return true;
    }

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

    /// <summary>Carries everything local along by this much (a moving reference frame; no nodes move).</summary>
    public static void Advance(UniversePosition by) => Offset += by;

    /// <summary>
    /// Re-centres the world on a far universe position in double precision (respawn): world-space nodes shift by the
    /// exact offset, so whatever ends up far is parked without float error.
    /// </summary>
    public void Recenter(UniversePosition at)
    {
        var d = at - Offset; // float only for the node shift; parking keeps far nodes exact
        ShiftBy(new Vector3(d.X, d.Y, d.Z));
        Offset = at;
    }

    public override void _PhysicsProcess(double delta)
    {
        var focus = Focus.GlobalPosition;
        if (focus.Length() > ThresholdM) ShiftBy(focus);
    }

    /// <summary>Moves the engine origin to <paramref name="worldPoint"/> (everything in world space shifts by -worldPoint).</summary>
    public void ShiftBy(Vector3 worldPoint)
    {
        var focus = Focus;
        foreach (var node in GetTree().GetNodesInGroup(Group))
        {
            var n = (Node3D)node;
            if (_parked.ContainsKey(n))
            {
                if (n.ProcessMode == ProcessModeEnum.Disabled || !n.Visible) continue; // still parked
                _parked.Remove(n); // put back into play by someone else (a reset or a launch)
            }
            var moved = n.GlobalPosition - worldPoint;
            if (n != focus && moved.Length() > ParkDistanceM)
            {
                // Far away: keep where it really is in double precision instead of a float that loses metres.
                _parked[n] = (ToUniverse(n.GlobalPosition), n.Visible);
                n.Visible = false;
                n.ProcessMode = ProcessModeEnum.Disabled; // physics bodies leave the simulation too
                continue;
            }
            n.GlobalPosition = moved;
            n.ResetPhysicsInterpolation(); // a 5 km jump must not be interpolated
        }
        Offset += new System.Numerics.Vector3(worldPoint.X, worldPoint.Y, worldPoint.Z);
        foreach (var (n, (at, wasVisible)) in _parked.ToList())
        {
            if (!IsInstanceValid(n)) { _parked.Remove(n); continue; } // freed while parked (a cleared wreck)
            var local = ToWorld(at);
            if (local.Length() > ParkDistanceM * 0.9f) continue; // hysteresis against flicker at the edge
            _parked.Remove(n);
            n.GlobalPosition = local;
            n.ResetPhysicsInterpolation();
            n.Visible = wasVisible;
            n.ProcessMode = ProcessModeEnum.Inherit;
        }
        Shifted?.Invoke(worldPoint);
    }

    /// <summary>What the origin follows: the player's ship, or their EVA body.</summary>
    public Node3D Focus => Player.State == PlayerCharacter.Mode.Eva ? Player.Eva : Player.Interior.Host;
}
