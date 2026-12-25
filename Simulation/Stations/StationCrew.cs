using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Text.Json;
using ByteNOVA.Simulation.Ships;

namespace ByteNOVA.Simulation.Stations;

/// <summary>A station layout's walkable routes: named points on the decks (station-local, metres) and straight links between them.</summary>
public sealed class LayoutDefinition
{
    public string Id { get; set; } = "";
    /// <summary>Each point: [x, y, z], or [x, y, z, yaw°] for where someone standing there faces (0 = -Z, 90 = -X).</summary>
    public Dictionary<string, float[]> Nodes { get; set; } = new();
    /// <summary>Each link: [from, to] or [from, to, door node name] when a door stands in the way.</summary>
    public List<string[]> Links { get; set; } = new();
    /// <summary>Points where people sit (benches, mess seats).</summary>
    public List<string> Seats { get; set; } = new();
}

/// <summary>One person who lives and works on a station (TD-085).</summary>
public sealed class StaffDefinition
{
    public string Name { get; set; } = "";
    /// <summary>clerk, dock, security or medic (what they wear and how they stand at work).</summary>
    public string Role { get; set; } = "";
    /// <summary>Station hour the shift starts, 0–24.</summary>
    public double ShiftStart { get; set; }
    public double ShiftHours { get; set; } = 12;
    /// <summary>Where they work: one post, or rounds visited in turn.</summary>
    public List<string> Duty { get; set; } = new();
    /// <summary>Time at each rounds point, s.</summary>
    public double DwellS { get; set; } = 600;
    public string Bed { get; set; } = "";
    public string Seat { get; set; } = "";
    public string Leisure { get; set; } = "";
}

/// <summary>Who lives on one station, and where its visitors (trader crews) come in and go.</summary>
public sealed class StationRoster
{
    public string Market { get; set; } = "";
    public string Layout { get; set; } = "";
    /// <summary>Where a visiting ship's crew walk in from (and back to).</summary>
    public string Berth { get; set; } = "";
    /// <summary>Where visitors go: the first at the exchange counter, the rest to sit or wait.</summary>
    public List<string> VisitorSpots { get; set; } = new();
    public List<StaffDefinition> Staff { get; set; } = new();
}

public sealed class StationsData
{
    public List<LayoutDefinition> Layouts { get; set; } = new();
    public List<StationRoster> Stations { get; set; } = new();

    public StationRoster? Roster(string market) => Stations.FirstOrDefault(s => s.Market == market);
    public NavGraph Graph(string layout) => new(Layouts.First(l => l.Id == layout));

    public static StationsData FromJson(string json, string source)
    {
        var data = JsonSerializer.Deserialize<StationsData>(json, DataJson.Options) ?? throw new InvalidOperationException($"{source}: empty station data");
        var graphs = new Dictionary<string, NavGraph>();
        foreach (var l in data.Layouts)
        {
            if (string.IsNullOrWhiteSpace(l.Id) || graphs.ContainsKey(l.Id)) throw new InvalidOperationException($"{source}: layout needs a unique id");
            graphs[l.Id] = new NavGraph(l, source);
            if (l.Seats.FirstOrDefault(id => !graphs[l.Id].Has(id)) is { } seat) throw new InvalidOperationException($"{source}: layout '{l.Id}' seat '{seat}' is no point");
            if (!graphs[l.Id].Connected) throw new InvalidOperationException($"{source}: layout '{l.Id}' has points no route reaches");
        }
        foreach (var s in data.Stations)
        {
            if (!graphs.TryGetValue(s.Layout, out var g)) throw new InvalidOperationException($"{source}: station '{s.Market}' uses unknown layout '{s.Layout}'");
            if (s.VisitorSpots.Count == 0) throw new InvalidOperationException($"{source}: station '{s.Market}' needs visitor spots");
            foreach (var p in s.Staff)
                if (p.Duty.Count == 0 || !(p.ShiftHours > 0 && p.ShiftHours <= 18) || !(p.ShiftStart >= 0 && p.ShiftStart < 24) || !(p.DwellS > 0)
                    || p.Role is not ("clerk" or "dock" or "security" or "medic"))
                    throw new InvalidOperationException($"{source}: '{p.Name}' needs a duty, a role, shiftStart 0–24, shiftHours 0–18 and dwellS > 0");
            foreach (var id in s.Staff.SelectMany(p => p.Duty.Append(p.Bed).Append(p.Seat).Append(p.Leisure)).Concat(s.VisitorSpots).Append(s.Berth))
                if (!g.Has(id)) throw new InvalidOperationException($"{source}: station '{s.Market}' refers to unknown point '{id}'");
        }
        return data;
    }
}

/// <summary>The routes of a layout as a graph; shortest routes by Dijkstra (a few dozen points).</summary>
public sealed class NavGraph
{
    public readonly record struct Link(int To, float Length, string? Door);

    readonly List<string> _ids = new();
    readonly List<Vector3> _positions = new();
    readonly List<Vector3?> _facings = new();
    readonly List<List<Link>> _links = new();
    readonly Dictionary<string, int> _index = new();
    readonly HashSet<int> _seats = new();

    public NavGraph(LayoutDefinition layout, string source = "layout")
    {
        foreach (var (id, p) in layout.Nodes)
        {
            if (p is not { Length: 3 or 4 } || !p.All(float.IsFinite)) throw new InvalidOperationException($"{source}: point '{id}' needs [x, y, z] or [x, y, z, yaw]");
            _index[id] = _ids.Count;
            _ids.Add(id);
            _positions.Add(new Vector3(p[0], p[1], p[2]));
            _facings.Add(p.Length == 4 ? new Vector3(-MathF.Sin(p[3] * MathF.PI / 180), 0, -MathF.Cos(p[3] * MathF.PI / 180)) : null);
            _links.Add(new List<Link>());
        }
        foreach (var l in layout.Links)
        {
            if (l is not { Length: 2 or 3 } || !_index.TryGetValue(l[0], out int a) || !_index.TryGetValue(l[1], out int b) || a == b)
                throw new InvalidOperationException($"{source}: bad link [{string.Join(", ", l ?? Array.Empty<string>())}]");
            float length = Vector3.Distance(_positions[a], _positions[b]);
            string? door = l.Length == 3 ? l[2] : null;
            _links[a].Add(new Link(b, length, door));
            _links[b].Add(new Link(a, length, door));
        }
        foreach (var seat in layout.Seats) if (_index.TryGetValue(seat, out int n)) _seats.Add(n);
    }

    public int Count => _ids.Count;
    public bool Has(string id) => _index.ContainsKey(id);
    public int this[string id] => _index[id];
    public string Id(int node) => _ids[node];
    public Vector3 Position(int node) => _positions[node];
    public IReadOnlyList<Link> Links(int node) => _links[node];
    /// <summary>Which way someone standing at the point faces, if the layout says (a seat, a counter, a bed).</summary>
    public Vector3? Facing(int node) => _facings[node];
    public bool IsSeat(int node) => _seats.Contains(node);
    public string? DoorBetween(int a, int b) => _links[a].FirstOrDefault(l => l.To == b).Door;

    public bool Connected => Count == 0 || Enumerable.Range(0, Count).All(n => Route(0, n) != null);

    /// <summary>Points from <paramref name="from"/> to <paramref name="to"/> inclusive along the shortest route; null if none.</summary>
    public List<int>? Route(int from, int to)
    {
        var dist = Enumerable.Repeat(float.PositiveInfinity, Count).ToArray();
        var prev = Enumerable.Repeat(-1, Count).ToArray();
        var queue = new PriorityQueue<int, float>();
        dist[from] = 0;
        queue.Enqueue(from, 0);
        while (queue.TryDequeue(out int n, out float d))
        {
            if (n == to) break;
            if (d > dist[n]) continue;
            foreach (var l in _links[n])
                if (d + l.Length < dist[l.To]) { dist[l.To] = d + l.Length; prev[l.To] = n; queue.Enqueue(l.To, dist[l.To]); }
        }
        if (float.IsPositiveInfinity(dist[to])) return null;
        var route = new List<int>();
        for (int n = to; n != -1; n = prev[n]) route.Add(n);
        route.Reverse();
        return route;
    }

    public float Length(IReadOnlyList<int> route)
    {
        float s = 0;
        for (int i = 1; i < route.Count; i++) s += Vector3.Distance(_positions[route[i - 1]], _positions[route[i]]);
        return s;
    }
}

public enum Activity { Duty, Meal, Leisure, Sleep, Visit, Leaving }

/// <summary>
/// A 12-hour two-crew rota like an offshore platform's: shift, then a meal, an hour off, eight hours' sleep, breakfast and an
/// hour before the next shift. Two people on opposite shifts share a bed, seat and spot ("hot bunking") without ever meeting there.
/// </summary>
public static class Rota
{
    public static double HourOfDay(double timeS) => ((timeS / 3600.0) % 24 + 24) % 24;

    public static Activity At(StaffDefinition p, double timeS)
    {
        double h = ((HourOfDay(timeS) - p.ShiftStart) % 24 + 24) % 24; // hours since the shift started
        double off = 24 - p.ShiftHours, sleep = off - 4;
        if (h < p.ShiftHours) return Activity.Duty;
        h -= p.ShiftHours;
        if (h < 1) return Activity.Meal;
        if (h < 2) return Activity.Leisure;
        if (h < 2 + sleep) return Activity.Sleep;
        return h < 3 + sleep ? Activity.Meal : Activity.Leisure;
    }
}

/// <summary>Someone on the station: staff, or a visiting ship's crew. Walks the layout's routes at walking pace.</summary>
public sealed class Npc
{
    public required string Name { get; init; }
    public required string Role { get; init; }
    public StaffDefinition? Staff { get; init; }
    public Vector3 Position { get; internal set; }
    public Vector3 Velocity { get; internal set; }
    public Activity Activity { get; internal set; }
    /// <summary>The point last reached (where it stands when not walking).</summary>
    public int Node { get; internal set; }
    public int Goal { get; internal set; } = -1;
    /// <summary>A shut door it's waiting at (its name), else null.</summary>
    public string? WaitingForDoor { get; internal set; }
    internal readonly Queue<int> Path = new();
    public bool Walking => Path.Count > 0;
    /// <summary>Standing at its goal.</summary>
    public bool Arrived => Path.Count == 0 && Node == Goal;
    /// <summary>Which way it faces (walking direction, or kept from the last step), station-local.</summary>
    public Vector3 Facing { get; internal set; } = -Vector3.UnitZ;
}

/// <summary>A visiting ship's crew as the station sees them: how long the ship has been in, and how long until it leaves, s.</summary>
public readonly record struct Visit(string Name, double DockedForS, double LeavesInS);

/// <summary>
/// Everyone on one station (TD-085): staff on their rota and trader crews while their ship is in, walking routes between
/// their posts, beds, the mess and the concourse. Engine-free; whoever runs it ticks it only while the player is near.
/// </summary>
public sealed class StationCrew
{
    public const float WalkSpeed = 1.3f;
    /// <summary>A docked ship's crew walk in this long after it docked (clamping, shutdown), s.</summary>
    public const double ArriveAfterS = 120;
    /// <summary>They head back to the ship this long before it leaves, s.</summary>
    public const double LeaveBeforeS = 180;
    /// <summary>Time a visitor spends at the exchange counter before sitting down, s.</summary>
    public const double TradingS = 300;

    public NavGraph Graph { get; }
    public StationRoster Roster { get; }
    readonly List<Npc> _staff;
    readonly Dictionary<string, Npc> _visitors = new();

    public StationCrew(NavGraph graph, StationRoster roster)
    {
        Graph = graph;
        Roster = roster;
        _staff = roster.Staff.Select(p => new Npc { Name = p.Name, Role = p.Role, Staff = p }).ToList();
    }

    public IEnumerable<Npc> People => _staff.Concat(_visitors.Values);
    readonly Dictionary<Npc, int> _held = new();

    /// <summary>Calls someone off their rota to a point (a briefing) until <see cref="Release"/>; they walk there on duty.</summary>
    public void Hold(Npc n, string point) => _held[n] = Graph[point];
    public void Release(Npc n) => _held.Remove(n);
    public IEnumerable<Npc> Visitors => _visitors.Values;

    /// <summary>Someone is on duty standing at this post (a staffed counter).</summary>
    public bool OnPost(string post) => Graph.Has(post) && _staff.Any(n => n.Activity == Activity.Duty && n.Arrived && n.Node == Graph[post]);

    (Activity, int) GoalOf(Npc n, double now)
    {
        if (_held.TryGetValue(n, out int held)) return (Activity.Duty, held);
        var p = n.Staff!;
        var a = Rota.At(p, now);
        string spot = a switch
        {
            Activity.Duty => p.Duty[(int)(Math.Floor(now / p.DwellS) % p.Duty.Count + p.Duty.Count) % p.Duty.Count],
            Activity.Meal => p.Seat,
            Activity.Sleep => p.Bed,
            _ => p.Leisure,
        };
        return (a, Graph[spot]);
    }

    (Activity, int) GoalOf(Visit v, int index)
    {
        if (v.LeavesInS < LeaveBeforeS) return (Activity.Leaving, Graph[Roster.Berth]);
        int spots = Roster.VisitorSpots.Count;
        bool trading = v.DockedForS - ArriveAfterS < TradingS || spots == 1;
        return (Activity.Visit, Graph[Roster.VisitorSpots[trading ? 0 : 1 + index % (spots - 1)]]);
    }

    /// <summary>Puts everyone where they are meant to be now (the player just came near): nobody walks in from nowhere.</summary>
    public void Place(double now)
    {
        foreach (var n in _staff)
        {
            var (a, goal) = GoalOf(n, now);
            Teleport(n, a, goal);
        }
    }

    void Teleport(Npc n, Activity a, int node)
    {
        n.Position = Graph.Position(node);
        n.Path.Clear();
        n.Activity = a;
        n.Goal = n.Node = node;
        n.Velocity = Vector3.Zero;
        n.WaitingForDoor = null;
    }

    /// <summary>
    /// The ships in at this station now. A new one's crew walk in from the berth (or, with <paramref name="place"/>, are
    /// already where they'd be); a ship gone takes its crew with it. Visitors leaving and back at the berth are removed.
    /// </summary>
    public void SetVisitors(IEnumerable<Visit> visits, bool place = false)
    {
        var present = visits.Where(v => v.DockedForS >= ArriveAfterS).ToList();
        foreach (var gone in _visitors.Keys.Where(k => present.All(v => v.Name != k)).ToList()) _visitors.Remove(gone);
        int i = 0;
        foreach (var v in present)
        {
            var (a, goal) = GoalOf(v, i++);
            if (!_visitors.TryGetValue(v.Name, out var n))
            {
                if (a == Activity.Leaving && !place) continue; // walked back aboard already
                n = new Npc { Name = v.Name, Role = "visitor" };
                _visitors[v.Name] = n;
                Teleport(n, a, place ? goal : Graph[Roster.Berth]);
            }
            n.Activity = a;
            Head(n, goal);
            if (a == Activity.Leaving && n.Arrived && !place) _visitors.Remove(v.Name); // aboard
        }
    }

    /// <summary>Re-plan toward a new goal (from the point it's walking to, if mid-link).</summary>
    void Head(Npc n, int goal)
    {
        if (n.Goal == goal) return;
        n.Goal = goal;
        int from = n.Walking ? n.Path.Peek() : n.Node;
        var route = Graph.Route(from, goal) ?? new List<int> { from };
        n.Path.Clear();
        if (from != n.Node || n.Walking) n.Path.Enqueue(from);
        foreach (var p in route.Skip(1)) n.Path.Enqueue(p);
    }

    /// <summary>
    /// One tick. <paramref name="doorOpen"/> tells whether a named door is open (a walker waits at a shut one and says so in
    /// <see cref="Npc.WaitingForDoor"/>); <paramref name="blocked"/> says someone (the player) stands at a point: walkers wait.
    /// </summary>
    public void Step(double now, float dt, Func<string, bool> doorOpen, Func<Vector3, bool>? blocked = null)
    {
        if (!(dt > 0) || !float.IsFinite(dt)) return;
        foreach (var n in _staff)
        {
            var (a, goal) = GoalOf(n, now);
            n.Activity = a;
            Head(n, goal);
        }
        foreach (var n in People) Walk(n, dt, doorOpen, blocked);
    }

    void Walk(Npc n, float dt, Func<string, bool> doorOpen, Func<Vector3, bool>? blocked)
    {
        n.Velocity = Vector3.Zero;
        n.WaitingForDoor = null;
        if (n.Path.Count == 0)
        {
            n.Position = Graph.Position(n.Node);
            if (Graph.Facing(n.Node) is { } face) n.Facing = face;
            return;
        }
        int next = n.Path.Peek();
        if (Graph.DoorBetween(n.Node, next) is { } door && !doorOpen(door) && Vector3.Distance(n.Position, Graph.Position(n.Node)) < 0.01f)
        {
            n.WaitingForDoor = door;
            return;
        }
        var to = Graph.Position(next) - n.Position;
        float d = to.Length();
        var dir = d > 1e-4f ? to / d : n.Facing;
        n.Facing = dir;
        if (blocked?.Invoke(n.Position + dir * 0.7f) == true) return;
        float step = WalkSpeed * dt;
        if (step >= d)
        {
            n.Position = Graph.Position(next);
            n.Node = next;
            n.Path.Dequeue();
        }
        else n.Position += dir * step;
        n.Velocity = dir * WalkSpeed;
    }
}
