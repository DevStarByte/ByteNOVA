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
    public UniversePosition UniverseOf(Node3D node) => _parked.TryGetValue(node, out var p) ? p.At : ToUniverse(node);

    /// <summary>Forget a parked node because something put it back into play itself (a pooled ship launched nearby).</summary>
    public void Release(Node3D node) => _parked.Remove(node);

    /// <summary>Parks a node at its universe position (nobody is near it any more); shown again as it was when someone comes close.</summary>
    internal void ParkAt(Node3D node, UniversePosition at, bool visible)
    {
        _parked[node] = (at, visible);
        node.Visible = false;
        node.ProcessMode = ProcessModeEnum.Disabled;
    }

    /// <summary>Where a parked node really is, or null if it's in play.</summary>
    public UniversePosition? ParkedAt(Node3D node) => _parked.TryGetValue(node, out var p) ? p.At : null;

    /// <summary>
    /// Puts a world-space node at a universe position (an AI ship dropping out of a jump): in play if it's near, else
    /// parked there, shown again when the player comes close. True if it's in play.
    /// </summary>
    public bool Place(Node3D node, UniversePosition at)
    {
        if (Near(at, ParkDistanceM * 0.9f) is not { } bubble)
        {
            _parked[node] = (at, true);
            node.Visible = false;
            node.ProcessMode = ProcessModeEnum.Disabled;
            return false;
        }
        _parked.Remove(node);
        Bubbles.Enter(node, bubble);
        node.GlobalPosition = ToWorld(at, bubble);
        node.ResetPhysicsInterpolation();
        node.Visible = true;
        node.ProcessMode = ProcessModeEnum.Inherit;
        return true;
    }

    /// <summary>The game scene's own bubble, round the local player: the only one except on a co-op host (TD-092).</summary>
    public static Bubble Main { get; private set; } = new();
    /// <summary>Every bubble, the main one first.</summary>
    public static IReadOnlyList<Bubble> All => _all;
    static readonly List<Bubble> _all = new() { Main };
    static readonly Dictionary<ulong, Bubble> _byViewport = new();

    /// <summary>Universe position of the main bubble's engine origin.</summary>
    public static UniversePosition Offset { get => Main.Offset; private set => Main.Offset = value; }
    /// <summary>Raised after a shift with the bubble and the vector every world position in it was moved by (subtract it to follow).</summary>
    public static event Action<Bubble, Vector3>? Shifted;

    /// <summary>The bubble a node is in (by the physics world it lives in).</summary>
    public static Bubble Of(Node node) =>
        _byViewport.Count > 0 && node.IsInsideTree() && _byViewport.TryGetValue(node.GetViewport().GetInstanceId(), out var b) ? b : Main;

    /// <summary>In the same bubble: only then do their world positions and velocities compare.</summary>
    public static bool Together(Node a, Node b) => _byViewport.Count == 0 || Of(a) == Of(b);

    /// <summary>Where a node in play is in the universe.</summary>
    public static UniversePosition ToUniverse(Node3D node) => ToUniverse(node.GlobalPosition, Of(node));
    public static UniversePosition ToUniverse(Vector3 world, Bubble bubble) => bubble.Offset + new System.Numerics.Vector3(world.X, world.Y, world.Z);
    /// <summary>A main-bubble position in the universe.</summary>
    public static UniversePosition ToUniverse(Vector3 world) => ToUniverse(world, Main);

    public static Vector3 ToWorld(UniversePosition universe, Bubble bubble)
    {
        var local = universe - bubble.Offset;
        return new Vector3(local.X, local.Y, local.Z);
    }
    /// <summary>A universe position in the coordinates of the bubble this node is in.</summary>
    public static Vector3 ToWorld(UniversePosition universe, Node near) => ToWorld(universe, Of(near));
    /// <summary>A universe position in main-bubble coordinates.</summary>
    public static Vector3 ToWorld(UniversePosition universe) => ToWorld(universe, Main);

    /// <summary>The bubble whose origin is nearest to a universe position, if one is within <paramref name="rangeM"/>.</summary>
    public static Bubble? Near(UniversePosition at, double rangeM)
    {
        Bubble? best = null;
        foreach (var b in _all)
            if (b.Offset.DistanceTo(at) is var d && d <= rangeM) (best, rangeM) = (b, d);
        return best;
    }

    /// <summary>The nearest player group's origin (it stays within a re-centring threshold of its player).</summary>
    public static UniversePosition NearestOffset(UniversePosition at) =>
        _all.Count == 1 ? Main.Offset : _all.MinBy(b => b.Offset.DistanceTo(at))!.Offset;

    /// <summary>Puts the engine origin at a universe position (session start; no nodes move, no other bubbles yet).</summary>
    public static void Reset(UniversePosition at)
    {
        _all.RemoveAll(b => b != Main);
        _byViewport.Clear();
        Main = _all[0] = new Bubble { Offset = at, Root = Main.Root };
    }

    internal static void Add(Bubble bubble, SubViewport viewport) { _all.Add(bubble); _byViewport[viewport.GetInstanceId()] = bubble; }
    internal static void Remove(Bubble bubble) { _all.Remove(bubble); _byViewport.Remove(bubble.Root.GetInstanceId()); }

    public override void _EnterTree() => Main.Root = GetParent();

    /// <summary>
    /// Re-centres the world on a far universe position in double precision (respawn): world-space nodes shift by the
    /// exact offset, so whatever ends up far is parked without float error.
    /// </summary>
    public void Recenter(UniversePosition at) => Recenter(at, Main);

    public void Recenter(UniversePosition at, Bubble bubble)
    {
        Bubbles.Current?.LeaveBehind(bubble, at); // other players in this bubble stay where they are
        var d = at - bubble.Offset; // float only for the node shift; parking keeps far nodes exact
        ShiftBy(new Vector3(d.X, d.Y, d.Z), bubble);
        bubble.Offset = at;
        if (Bubbles.Current is not { } spaces) return;
        // The shift carried the traveller's own ship off with everything else. Whoever re-centres places it next, but which
        // players share a space is decided now, by where it is going.
        if (FocusOf(bubble) is Gameplay.Ships.ShipController ship && PlayerCharacter.OwnerOf(ship) != null)
        {
            ship.GlobalPosition = Vector3.Zero;
            ship.ResetPhysicsInterpolation();
        }
        spaces.Arrange();
    }

    public override void _PhysicsProcess(double delta)
    {
        foreach (var bubble in _all)
            if (FocusOf(bubble) is { } node && node.GlobalPosition is var focus && focus.Length() > ThresholdM) ShiftBy(focus, bubble);
    }

    /// <summary>Moves the main engine origin to <paramref name="worldPoint"/> (everything in world space shifts by -worldPoint).</summary>
    public void ShiftBy(Vector3 worldPoint) => ShiftBy(worldPoint, Main);

    public void ShiftBy(Vector3 worldPoint, Bubble bubble)
    {
        var focus = FocusOf(bubble);
        foreach (var node in GetTree().GetNodesInGroup(Group))
        {
            var n = (Node3D)node;
            if (Of(n) != bubble) continue;
            if (_parked.ContainsKey(n))
            {
                if (n.ProcessMode == ProcessModeEnum.Disabled || !n.Visible) continue; // still parked
                _parked.Remove(n); // put back into play by someone else (a reset or a launch)
            }
            var moved = n.GlobalPosition - worldPoint;
            if (n != focus && moved.Length() > ParkDistanceM)
            {
                // Far away: keep where it really is in double precision instead of a float that loses metres.
                _parked[n] = (ToUniverse(n), n.Visible);
                n.Visible = false;
                n.ProcessMode = ProcessModeEnum.Disabled; // physics bodies leave the simulation too
                continue;
            }
            n.GlobalPosition = moved;
            n.ResetPhysicsInterpolation(); // a 5 km jump must not be interpolated
        }
        bubble.Offset += new System.Numerics.Vector3(worldPoint.X, worldPoint.Y, worldPoint.Z);
        foreach (var (n, (at, wasVisible)) in _parked.ToList())
        {
            if (!IsInstanceValid(n)) { _parked.Remove(n); continue; } // freed while parked (a cleared wreck)
            if (Near(at, ParkDistanceM * 0.9f) is not { } home) continue; // hysteresis against flicker at the edge
            _parked.Remove(n);
            Bubbles.Enter(n, home);
            n.GlobalPosition = ToWorld(at, home);
            n.ResetPhysicsInterpolation();
            n.Visible = wasVisible;
            n.ProcessMode = ProcessModeEnum.Inherit;
        }
        Shifted?.Invoke(bubble, worldPoint);
    }

    /// <summary>What the main origin follows: the player's ship, or their EVA body.</summary>
    public Node3D Focus => Player.Vessel;
    public Node3D? FocusOf(Bubble bubble) => bubble.IsMain ? Focus : bubble.People.FirstOrDefault()?.Vessel;
}
