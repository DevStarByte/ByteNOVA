using System.Collections.Generic;
using System.Linq;
using ByteNOVA.Gameplay.Player;
using ByteNOVA.Gameplay.Ships;
using ByteNOVA.Simulation.Ships;
using ByteNOVA.Simulation.Universe;
using ByteNOVA.World.Stations;
using Godot;

namespace ByteNOVA.World.Universe;

/// <summary>
/// The co-op host's bubbles (TD-092): splits a remote player's surroundings off into their own <see cref="Bubble"/> once
/// they are <see cref="SplitM"/> from the others in theirs (or their long-range drive takes them away), and merges two
/// bubbles whose players come within <see cref="MergeM"/>. Whatever is in world space goes with the player it is nearest
/// to; a station with everyone and every ship docked on it is in one bubble, the nearest. Only the host has this node.
/// </summary>
public partial class Bubbles : Node
{
    /// <summary>Far enough that nobody sees the seam (ships are replicated to 30 km), near enough that floats still hold: 4 mm at 60 km.</summary>
    public const double SplitM = 60_000, MergeM = 40_000;
    /// <summary>A station changes bubble only for one this much nearer, m.</summary>
    const double StationHysteresisM = 5_000;

    public static Bubbles? Current { get; private set; }

    [Export] public WorldOrigin Origin { get; set; } = null!;
    PlayerCharacter Local => Origin.Player;
    readonly List<PlayerCharacter> _remote = new();
    bool _arranging;

    public override void _EnterTree() { Current = this; ProcessPhysicsPriority = -15; } // after the clock, before gravity and anything that flies
    public override void _ExitTree() { if (Current == this) Current = null; }

    public override void _PhysicsProcess(double delta) => Arrange();

    /// <summary>A remote player's rig is in the world (in whichever bubble their vessel is).</summary>
    public void Join(PlayerCharacter who) { _remote.Add(who); Arrange(); }

    public void Leave(PlayerCharacter who)
    {
        _remote.Remove(who);
        foreach (var b in WorldOrigin.All) b.People.Remove(who);
        Arrange();
    }

    static bool Cruising(Node3D vessel) => vessel is ShipController { State.Drive.State: LongRangeDrive.DriveState.Cruising };

    /// <summary>Brings bubbles in line with where the players are now.</summary>
    public void Arrange()
    {
        if (_arranging || _remote.Count == 0 && WorldOrigin.All.Count == 1) return;
        _arranging = true;
        try { Rearrange(); }
        finally { _arranging = false; }
    }

    void Rearrange()
    {
        foreach (var who in _remote) Enlist(who);
        foreach (var who in _remote)
        {
            var bubble = WorldOrigin.Of(who.Vessel);
            var others = PeopleIn(bubble).Where(p => p != who && p.Vessel != who.Vessel).ToList();
            if (others.Count == 0) continue;
            var at = WorldOrigin.ToUniverse(who.Vessel);
            bool jump = Cruising(who.Vessel) || others.Any(o => Cruising(o.Vessel));
            // The first in a bubble keeps it; the others split off when far from every one of them who stays.
            if (!jump && (bubble.People.FirstOrDefault() is { } first && first.Vessel == who.Vessel
                          || others.Min(o => WorldOrigin.ToUniverse(o.Vessel).DistanceTo(at)) < SplitM)) continue;
            if (PeopleIn(bubble).Any(p => p == Local && p.Vessel == who.Vessel)) continue; // riding with the local player: the main bubble is theirs
            Split(bubble, who, takeSurroundings: !jump);
        }
        foreach (var bubble in WorldOrigin.All.Skip(1).ToList())
        {
            if (bubble.People.Count == 0) { Dissolve(bubble); continue; }
            var focus = bubble.People[0].Vessel;
            if (Cruising(focus)) continue;
            var at = WorldOrigin.ToUniverse(focus);
            var into = WorldOrigin.All.TakeWhile(b => b != bubble).FirstOrDefault(b =>
                PeopleIn(b).Select(p => p.Vessel).Any(v => v == focus || !Cruising(v) && WorldOrigin.ToUniverse(v).DistanceTo(at) < MergeM));
            if (into != null) Merge(bubble, into);
        }
        foreach (var node in GetTree().GetNodesInGroup(OrbitalAnchor.Group)) Settle((OrbitalAnchor)node);
        foreach (var who in _remote.Append(Local)) Enter(who, WorldOrigin.Of(who.Interior.Host)); // a body walks where its grid is
        foreach (var who in _remote) Enlist(who);
    }

    /// <summary>
    /// The first player of a bubble is about to be moved far away (a revival at a station): everyone else in it who isn't
    /// aboard the same vessel gets their own space first, with what is around them.
    /// </summary>
    public void LeaveBehind(Bubble bubble, UniversePosition goingTo)
    {
        if (bubble.Offset.DistanceTo(goingTo) < MergeM) return;
        var mover = Origin.FocusOf(bubble);
        foreach (var who in bubble.People.Where(p => p.Vessel != mover).ToList())
            if (WorldOrigin.Of(who.Vessel) == bubble) Split(bubble, who, takeSurroundings: true);
    }

    /// <summary>Moves a player's space to a place in the universe (their revival): on their own if they shared it.</summary>
    public void Relocate(PlayerCharacter who, UniversePosition at)
    {
        var bubble = WorldOrigin.Of(who.Vessel);
        if (who != Local && Origin.FocusOf(bubble) != who.Vessel && bubble.Offset.DistanceTo(at) >= MergeM)
        {
            Split(bubble, who, takeSurroundings: false);
            bubble = WorldOrigin.Of(who.Vessel);
        }
        if (Origin.FocusOf(bubble) == who.Vessel) Origin.Recenter(at, bubble);
    }

    IEnumerable<PlayerCharacter> PeopleIn(Bubble b) => b.IsMain ? b.People.Append(Local) : b.People;

    /// <summary>Lists a player with the bubble their vessel is in.</summary>
    static void Enlist(PlayerCharacter who)
    {
        var home = WorldOrigin.Of(who.Vessel);
        foreach (var b in WorldOrigin.All)
            if (b != home) b.People.Remove(who);
        if (!home.People.Contains(who)) home.People.Add(who);
    }

    void Split(Bubble from, PlayerCharacter who, bool takeSurroundings)
    {
        var focus = who.Vessel;
        var at = WorldOrigin.ToUniverse(focus);
        var world = new SubViewport { Name = "Bubble", OwnWorld3D = true, RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled, Size = new Vector2I(2, 2), GuiDisableInput = true };
        Origin.GetParent().AddChild(world);
        var bubble = new Bubble { Root = world, Offset = at, Frame = from.Frame, LastFocus = at, HasLast = true };
        WorldOrigin.Add(bubble, world);
        var stay = PeopleIn(from).Where(p => p.Vessel != focus).Select(p => p.Vessel).ToHashSet();
        var staying = stay.Select(v => WorldOrigin.ToUniverse(v)).ToList();
        Enter(focus, bubble);
        foreach (var p in from.People.Where(p => p.Vessel == focus).ToList()) { from.People.Remove(p); bubble.People.Add(p); }
        if (takeSurroundings)
            foreach (var node in GetTree().GetNodesInGroup(WorldOrigin.Group).OfType<Node3D>().ToList())
            {
                if (node == focus || stay.Contains(node) || Origin.IsParked(node) || WorldOrigin.Of(node) != from || node is ShipController { DockedAt: not null }) continue;
                var u = WorldOrigin.ToUniverse(node);
                if (u.DistanceTo(at) < Origin.ParkDistanceM && staying.All(s => s.DistanceTo(u) > u.DistanceTo(at))) Enter(node, bubble);
            }
        GD.Print($"[bubbles] {who.Name} has their own space now ({WorldOrigin.All.Count} in all)");
    }

    void Merge(Bubble from, Bubble into)
    {
        foreach (var p in from.People) into.People.Add(p);
        from.People.Clear();
        Close(from, node => Enter(node, into));
        GD.Print($"[bubbles] two spaces met ({WorldOrigin.All.Count} left)");
    }

    /// <summary>Nobody is there any more: what's left goes to a player near it, or is parked where it is.</summary>
    void Dissolve(Bubble bubble) => Close(bubble, node =>
    {
        var at = WorldOrigin.ToUniverse(node);
        var near = WorldOrigin.All.Where(b => b != bubble && b.Offset.DistanceTo(at) < Origin.ParkDistanceM * 0.9f).MinBy(b => b.Offset.DistanceTo(at));
        if (near != null) { Enter(node, near); return; }
        bool visible = node.Visible;
        Enter(node, WorldOrigin.Main);
        if (node is not OrbitalAnchor && node.IsInGroup(WorldOrigin.Group)) Origin.ParkAt(node, at, visible);
    });

    void Close(Bubble bubble, System.Action<Node3D> move)
    {
        Sectors?.Drop(bubble); // its rocks: the other bubble has loaded its own
        foreach (var node in bubble.Root.GetChildren().OfType<Node3D>().Where(n => !n.IsQueuedForDeletion()).ToList())
            if (Origin.IsParked(node)) Reparent(node, WorldOrigin.Main);
            else move(node);
        WorldOrigin.Remove(bubble);
        bubble.Root.QueueFree();
    }

    /// <summary>A station belongs to the bubble nearest to it, with the ships clamped to its pads.</summary>
    void Settle(OrbitalAnchor station)
    {
        var at = station.UniversePos;
        var now = WorldOrigin.Of(station);
        var home = WorldOrigin.Near(at, station.ParkDistanceM);
        if (home != null && home != now && now.Offset.DistanceTo(at) - home.Offset.DistanceTo(at) > StationHysteresisM) { Enter(station, home); now = home; }
        foreach (var port in GetTree().GetNodesInGroup(DockingPort.Group).OfType<DockingPort>())
            if (port.Docked is { } ship && port.Station == station && !Origin.IsParked(ship)) Enter(ship, now);
    }

    SectorStreamer? Sectors => GetTree().GetFirstNodeInGroup(SectorStreamer.GroupName) as SectorStreamer;

    /// <summary>
    /// Moves a node into a bubble, at the same place in the universe and with the same motion (velocities are re-expressed
    /// if the two bubbles' frames ride with different bodies). No-op if it is there.
    /// </summary>
    public static void Enter(Node3D node, Bubble to)
    {
        var from = WorldOrigin.Of(node);
        if (from == to || !node.IsInsideTree()) return;
        if (node is PlayerCharacter) { Reparent(node, to); return; } // walks in its grid's proxy: the same coordinates in every bubble
        var at = WorldOrigin.ToUniverse(node);
        var basis = node.GlobalBasis;
        var (linear, angular) = node is RigidBody3D b ? (b.LinearVelocity, b.AngularVelocity) : (node is CharacterBody3D c ? c.Velocity : default, default);
        if (from.Frame?.Id != to.Frame?.Id && node.GetTree().GetFirstNodeInGroup(GravityField.Group) is GravityField gravity)
            linear += gravity.FrameVelocity(from) - gravity.FrameVelocity(to);
        Reparent(node, to);
        node.GlobalTransform = new Transform3D(basis, WorldOrigin.ToWorld(at, to));
        if (node is RigidBody3D body) (body.LinearVelocity, body.AngularVelocity) = (linear, angular);
        else if (node is CharacterBody3D walker) walker.Velocity = linear;
        node.ResetPhysicsInterpolation();
        if (node is Asteroids.AsteroidField field && node.GetTree().GetFirstNodeInGroup(SectorStreamer.GroupName) is SectorStreamer sectors) sectors.Moved(field, from, to);
    }

    static void Reparent(Node3D node, Bubble to)
    {
        bool shifts = node.IsInGroup(WorldOrigin.Group), fights = node.IsInGroup(Gameplay.Combat.CombatWorld.ShipGroup);
        var place = node.GlobalTransform;
        node.GetParent().RemoveChild(node);
        node.Owner = null; // the scene file's owner isn't above it any more
        to.Root.AddChild(node, forceReadableName: true);
        node.GlobalTransform = place;
        // Coming back into the tree joins the groups again; a parked hull or a cruising ship was out of them on purpose.
        if (!shifts && node.IsInGroup(WorldOrigin.Group)) node.RemoveFromGroup(WorldOrigin.Group);
        if (!fights && node.IsInGroup(Gameplay.Combat.CombatWorld.ShipGroup)) node.RemoveFromGroup(Gameplay.Combat.CombatWorld.ShipGroup);
        node.ResetPhysicsInterpolation();
    }
}
