using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using ByteNOVA.Gameplay.Combat;
using ByteNOVA.Gameplay.Interaction;
using ByteNOVA.Gameplay.Player;
using ByteNOVA.Gameplay.Ships;
using ByteNOVA.Simulation.Flight;
using ByteNOVA.Simulation.Ships;
using Godot;
using NVector3 = System.Numerics.Vector3;

namespace ByteNOVA.Core.Diagnostics;

/// <summary>
/// In-engine check of every ship Highport's yard sells: it has a screen, is bought there and clamped on the pad, the player
/// stands on its deck and sits in its pilot seat, every component is on an access panel, it has a hatch, and its wreck
/// keeps the outer shell. Then it is used: the airlock cycles, the player walks out to the hangar deck and back in, and
/// (<see cref="Fly"/>) it undocks, flies, turns and fires.
/// Run: godot-mono --headless --path . --fixed-fps 10 -- --shipyard-test [--ship=im21_barbican]   (exit code 0 = pass)
/// --fixed-fps 10 runs the same 1/60 s physics steps as fast as the machine can; --ship checks one ship, so several can run at once.
/// </summary>
public partial class ShipyardProbe : Node
{
    bool _pass = true;

    void Check(bool ok, string what)
    {
        GD.Print($"{(ok ? "PASS" : "FAIL")}  {what}");
        _pass &= ok;
    }

    public override async void _Ready()
    {
        try { await Run(); }
        catch (Exception e) { Check(false, $"stopped by {e}"); }
        GD.Print(_pass ? "SHIPYARD TEST PASSED" : "SHIPYARD TEST FAILED");
        GetTree().Quit(_pass ? 0 : 1);
    }

    async Task Wait(double s) => await ToSignal(GetTree().CreateTimer(s, processInPhysics: true), SceneTreeTimer.SignalName.Timeout);

    async Task Run()
    {
        await Wait(0.5);
        var player = GetNode<PlayerCharacter>("../Player");
        var eco = GetNode<World.Economy.EconomyWorld>("../EconomyWorld");
        var station = GetNode<World.Stations.OrbitalAnchor>("../VeyraHighport");
        var port = station.GetNode<DockingPort>("Highport/DockingPort");
        GetNode<World.Universe.WorldOrigin>("../WorldOrigin").Recenter(station.UniversePos);
        station.Call("_PhysicsProcess", 0.0);
        player.OwnShip.GlobalTransform = port.GlobalTransform;
        player.OwnShip.LinearVelocity = port.StationVelocity;
        port.Toggle(player.OwnShip);
        port.Disembark(player);
        await Wait(0.5);
        var offers = eco.Data.Shipyard.Where(o => o.Stations.Contains(station.MarketId)).ToList();
        if (OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--ship=")) is { } only)
        {
            offers = offers.Where(o => o.Ship == only["--ship=".Length..]).ToList();
            Check(offers.Count > 0, $"{only}: is on sale");
        }
        GetNode("../PlayerInput").ProcessMode = ProcessModeEnum.Disabled; // the checks hold the stick and the trigger
        var screens = station.FindChildren("*", "", true, false).OfType<ShipyardKiosk>().ToList();
        foreach (var offer in offers)
        {
            var screen = screens.FirstOrDefault(k => k.ShipId == offer.Ship) ?? (offer == offers[0] ? screens.FirstOrDefault(k => k.ShipId == "") : null);
            Check(screen != null, $"{offer.Ship}: has a screen in the yard");
            if (screen == null) continue;
            eco.Account.Credits = offer.Price;
            var old = player.OwnShip.State;
            string note = screen.Buy(player, offer);
            var ship = player.OwnShip;
            Check(ship.State.Definition.Id == offer.Ship && port.Docked == ship && eco.Account.Credits == 0, $"{offer.Ship}: bought and clamped on the pad ({note})");
            if (ship.State.Definition.Id != offer.Ship) continue;
            var traded = eco.Fleet.Last();
            Check(traded.Model == old.Definition.Id && traded.Hold.CapacityM3 == old.Cargo.CapacityM3 && note.Contains(traded.Name), $"{old.Definition.Id}: traded in, it joins the fleet as itself ({traded.Name}, {traded.Hold.CapacityM3:0.#} m³)");

            var hull = ship.GetNode<ShipInterior>("Hull");
            var spawn = hull.SpawnPoint?.Position ?? Vector3.Zero;
            player.MoveToGrid(hull, spawn, Vector3.Forward);
            await Wait(1.5);
            var stands = hull.ToShipLocal(player.GlobalPosition);
            Check(player.IsOnFloor() && stands.DistanceTo(spawn) < 1.5f, $"{offer.Ship}: the player stands on its deck ({stands} from {spawn})");

            var seat = ship.GetChildren().OfType<PilotSeat>().FirstOrDefault(s => s.Role == StationRole.Pilot);
            seat?.Interact(player);
            await Wait(1.0);
            Check(player.State == PlayerCharacter.Mode.Seated && seat!.Occupant != null, $"{offer.Ship}: the pilot seat takes the player");
            player.StandUp();
            player.MoveToGrid(hull, spawn, Vector3.Forward);

            var reachable = ship.GetChildren().OfType<RepairPanel>().SelectMany(p => p.Slots).ToHashSet();
            var missing = ship.State.Components.Select(c => c.Slot).Where(c => !reachable.Contains(c)).ToList();
            Check(missing.Count == 0, $"{offer.Ship}: access panels reach all {ship.State.Components.Count} components{(missing.Count > 0 ? ", but not " + string.Join(", ", missing) : "")}");
            Check(ship.GetChildren().OfType<Airlock>().Any(), $"{offer.Ship}: has an outer hatch");

            var wreck = Wreck.Of(ship);
            Check(wreck.GetChildren().OfType<GeometryInstance3D>().Any(g => g is MeshInstance3D or MultiMeshInstance3D), $"{offer.Ship}: its wreck keeps the outer shell");
            wreck.Free();

            await CycleAirlock(ship);
            await WalkOutAndBack(player, ship, port);
            foreach (var ladder in ship.GetChildren().OfType<Ladder>()) await Climb(player, ship, ladder);
            await Fly(player, ship, port);
            CheckHeat(ship);

            // Back on the pad for the next one.
            if (player.State == PlayerCharacter.Mode.Seated) player.StandUp();
            GetNode<World.Universe.WorldOrigin>("../WorldOrigin").Recenter(station.UniversePos);
            station.Call("_PhysicsProcess", 0.0);
            ship.ResetToFactory(port.GlobalTransform);
            ship.LinearVelocity = port.StationVelocity;
            port.Toggle(ship);
            port.Disembark(player);
            await Wait(0.3);
        }
        if (!OS.GetCmdlineUserArgs().Any(a => a.StartsWith("--ship="))) await Fleet(player, eco, station, port); // needs ships traded in along the way
    }

    /// <summary>The traded-in ships keep their model in space, through a save and when the player takes one over after dying.</summary>
    async System.Threading.Tasks.Task Fleet(PlayerCharacter player, World.Economy.EconomyWorld eco, World.Stations.OrbitalAnchor station, DockingPort port)
    {
        var agents = (World.Agents.AgentDirector)GetTree().GetFirstNodeInGroup(World.Agents.AgentDirector.Group);
        var traffic = GetNode<World.Economy.TrafficController>("../TrafficController");
        var mine = eco.Fleet.First(t => t.Model == "ruddock_tinker");

        Check(traffic.Launch(station, false, mine.Name, mine), "a traffic ship is free");
        var seen = traffic.Pilots.First(p => p.TraderName == mine.Name).Ship;
        Check(seen.State.Definition.Id == mine.Model && seen.Visible, $"{mine.Name} leaves the station as a {seen.State.Definition.Model}");

        Check(!agents.IssueFleetOrder(mine.Name, "mine at field kessin_belt and sell at kessin_claim"), "a ship without a mining laser refuses to mine");
        agents.PlaceFleet(mine.Name, World.Universe.WorldOrigin.ToUniverse(port) + new Simulation.Universe.UniversePosition(0, 5000, 0));
        Check(agents.IssueFleetOrder(mine.Name, "come to my position"), $"{mine.Name} takes an order");
        await Wait(2.5);
        var agent = agents.FleetAgentByName(mine.Name)!;
        var flown = agents.FleetPilotOf(agent)?.Ship;
        Check(flown != null && flown.State.Definition.Id == mine.Model && ReferenceEquals(flown.State, agent.Ship) && flown.Visible, $"on orders it flies in space as a {flown?.State.Definition.Model ?? "nothing"} ({agent.Level}, {agent.Stage})");

        var save = GetNode<ShipQuickSave>("../ShipQuickSave");
        save.SavePath = "user://saves/shipyard_test.json"; // never the player's own save
        string Models() => string.Join(", ", eco.Fleet.Select(t => $"{t.Name}={t.Model}/{t.Hold.CapacityM3:0.#}"));
        string before = Models();
        Check(save.Save() && save.Load() && Models() == before, $"the fleet comes back from a save as it was ({Models()})");
        Check(agents.FleetAgentByName(mine.Name)?.Ship.Definition.Id == mine.Model, "and so does the ship with orders");

        foreach (var other in eco.Fleet.Where(t => t.Model != "ruddock_tinker").ToList()) eco.TakeOver(other, new Simulation.Economy.CargoHold(1e6)); // only the Tinker waits here
        player.OwnShip.State.ApplyHit(System.Numerics.Vector3.Zero, 1e9f);
        await Wait(GetNode<PlayerRespawn>("../PlayerRespawn").RespawnSeconds + 1.5);
        Check(player.OwnShip.State.Definition.Id == "ruddock_tinker" && port.Docked == player.OwnShip && !eco.Fleet.Any(), $"after dying the player takes over the Tinker docked there ({GetNode<PlayerRespawn>("../PlayerRespawn").LastRevival})");

        string path = ProjectSettings.GlobalizePath(save.SavePath);
        System.IO.File.WriteAllText(path, System.Text.RegularExpressions.Regex.Replace(System.IO.File.ReadAllText(path), @",\s*""model"": ""[a-z0-9_]+""", ""));
        var kestrel = player.GetParent().GetNode<PlayerShipSwap>("ShipSwap").Hulls[0].State;
        Check(save.Load() && eco.Fleet.Any() && eco.Fleet.All(t => t.Model == kestrel.Definition.Id && t.Hold.CapacityM3 == kestrel.Cargo.CapacityM3), "a save from before models loads its fleet as Kestrels");
    }

    const float Cell = 0.15f;

    static string Id(ShipController ship) => ship.State.Definition.Id;
    static Vector3 G(NVector3 v) => new(v.X, v.Y, v.Z);
    static Vector3 Local(PlayerCharacter p) => p.Interior.ToShipLocal(p.GlobalPosition);
    static Vector3 Flat(Vector3 v) => new(v.X, 0f, v.Z);
    async Task Tick() => await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);

    /// <summary>Waits until <paramref name="done"/>, at most this many simulated seconds. Returns how long it took, or null.</summary>
    async Task<float?> Until(Func<bool> done, float atMost)
    {
        float t = 0f;
        for (; t < atMost; t += (float)GetPhysicsProcessDeltaTime())
        {
            if (done()) return t;
            await Tick();
        }
        return done() ? t : null;
    }

    async Task CycleAirlock(ShipController ship)
    {
        foreach (var hatch in ship.GetChildren().OfType<Airlock>())
        {
            if (hatch.Cycle is not { } cycle) continue;
            Check(cycle.CycleOut(), $"{Id(ship)}: its airlock starts pumping down");
            var down = await Until(() => cycle.State == AirlockCycle.Phase.Vacuum, 60f);
            Check(down != null && cycle.InnerDoor.OpenFraction == 0f && cycle.InnerDoor.Locked, $"{Id(ship)}: the airlock reaches vacuum behind a locked inner door ({down:F0} s)");
            cycle.CycleIn();
            var up = await Until(() => cycle.State == AirlockCycle.Phase.Pressurised, 60f);
            Check(up != null && !cycle.InnerDoor.Locked, $"{Id(ship)}: the airlock is back at pressure and unlocks ({up:F0} s)");
        }
    }

    // ---- Walking ----

    /// <summary>
    /// A way across this deck to a point, found with the player's own body against the walkable grid: 15 cm steps at the
    /// height it stands. Empty = no way. Ladders are kept clear of: a body in one climbs instead of walking.
    /// </summary>
    List<Vector3> FindWay(PlayerCharacter player, Vector3 to)
    {
        var from = Local(player);
        var space = GetViewport().World3D.DirectSpaceState;
        var shape = player.GetNode<CollisionShape3D>("CollisionShape3D").Shape;
        var ladders = player.Interior.Host.GetChildren().OfType<Ladder>().ToList();
        Vector3 At(Vector2I c) => new(from.X + c.X * Cell, from.Y + 0.04f, from.Z + c.Y * Cell);
        bool Free(Vector2I c) => !ladders.Any(l => l.Holds(At(c))) && space.IntersectShape(new PhysicsShapeQueryParameters3D
        {
            Shape = shape, Transform = new Transform3D(Basis.Identity, player.Interior.ToProxy(At(c))), CollisionMask = ShipInterior.GridLayer,
        }, 1).Count == 0;
        var goal = new Vector2I(Mathf.RoundToInt((to.X - from.X) / Cell), Mathf.RoundToInt((to.Z - from.Z) / Cell));
        var cameFrom = new Dictionary<Vector2I, Vector2I> { [Vector2I.Zero] = Vector2I.Zero };
        var queue = new Queue<Vector2I>(new[] { Vector2I.Zero });
        while (queue.Count > 0 && cameFrom.Count < 40_000)
        {
            var c = queue.Dequeue();
            if (c == goal)
            {
                var way = new List<Vector3> { to };
                for (; c != Vector2I.Zero; c = cameFrom[c]) way.Add(At(c));
                way.Reverse();
                return way;
            }
            foreach (var step in new[] { Vector2I.Left, Vector2I.Right, Vector2I.Up, Vector2I.Down })
                if (!cameFrom.ContainsKey(c + step) && Free(c + step)) { cameFrom[c + step] = c; queue.Enqueue(c + step); }
        }
        return new List<Vector3>();
    }

    /// <summary>Turns toward a grid-local point and holds "forward".</summary>
    static void Face(PlayerCharacter player, Vector3 target)
    {
        var to = target - Local(player);
        player.SetLook(Mathf.Atan2(-to.X, -to.Z), 0f);
        player.DebugMove = new Vector2(0f, -1f);
    }

    /// <summary>Walks these grid-local points in turn. False if it doesn't arrive (it says where it stuck).</summary>
    async Task<bool> Walk(PlayerCharacter player, IReadOnlyList<Vector3> way)
    {
        foreach (var point in way)
        {
            var reached = await Until(() =>
            {
                Face(player, point);
                return Flat(Local(player) - point).Length() < 0.12f;
            }, 4f);
            if (reached != null) continue;
            player.DebugMove = null;
            GD.Print($"      stuck at {Local(player)} on the way to {point}");
            return false;
        }
        player.DebugMove = null;
        await Wait(0.3);
        return way.Count > 0;
    }

    /// <summary>From the cabin through the airlock, out of the hatch, down the ramp onto the hangar deck, and all the way back.</summary>
    async Task WalkOutAndBack(PlayerCharacter player, ShipController ship, DockingPort port)
    {
        var hull = ship.GetNode<ShipInterior>("Hull");
        var hatch = ship.GetChildren().OfType<Airlock>().First();
        foreach (var door in ship.GetChildren().OfType<Door>())
            if (!door.Open) door.Interact(player);
        await Wait(1.5);
        var home = Local(player);
        var outward = Flat(hatch.OpeningNormal).Normalized();
        var chamber = hatch.OpeningCenter - outward * 0.75f;
        bool inside = await Walk(player, FindWay(player, chamber));
        Check(inside, $"{Id(ship)}: walks from the cabin into the airlock ({Local(player)})");
        if (!inside) return;

        hatch.Interact(player);
        await Wait(1.4);
        Check(hatch.OuterOpen && hatch.Ramp != null, $"{Id(ship)}: docked, the outer hatch opens and lets down its ramp");
        if (hatch.Ramp is not { } ramp) return;

        float jump = 0f;
        Vector3? last = null;
        Vector3 OnStation() => player.Interior.Host == ship ? ramp.ShipToStation * Local(player) : Local(player);
        // One line all the way: the middle of the ramp, from inside the chamber to 1.5 m past its foot.
        async Task<float?> Along(Vector3 stationPoint, Func<bool> done)
        {
            last = null;
            var t = await Until(() =>
            {
                var here = OnStation();
                if (last is { } l) jump = Mathf.Max(jump, here.DistanceTo(l));
                last = here;
                Face(player, player.Interior.Host == ship ? ramp.ShipToStation.AffineInverse() * stationPoint : stationPoint);
                return done();
            }, 25f);
            player.DebugMove = null;
            return t;
        }
        var foot = new Vector3(ramp.Top.X, ramp.DeckY, ramp.Top.Z) + ramp.Out * (ramp.Run + 1.5f);
        var down = await Along(foot, () => player.Interior == port.StationGrid && Flat(Local(player) - foot).Length() < 0.4f);
        await Wait(0.3);
        Check(down != null && player.IsOnFloor() && Mathf.Abs(Local(player).Y - ramp.DeckY - 0.9f) < 0.15f,
              $"{Id(ship)}: walks out of the hatch and down the {ramp.Run:F1} m ramp onto the hangar deck ({down:F1} s, at {Local(player)} on {player.Interior.Host.Name})");
        if (down == null)
        {
            if (hatch.OuterOpen) hatch.Interact(player);
            player.MoveToGrid(hull, home - Vector3.Up * 0.9f, Vector3.Forward);
            return;
        }
        var chamberOnStation = ramp.ShipToStation * chamber;
        var up = await Along(chamberOnStation, () => player.Interior == hull && Flat(Local(player) - chamber).Length() < 0.3f);
        await Wait(0.3);
        Check(up != null && player.IsOnFloor(), $"{Id(ship)}: walks back up the ramp and in through the hatch ({up:F1} s, at {Local(player)} on {player.Interior.Host.Name})");
        Check(jump < 0.15f, $"{Id(ship)}: no jump on the way, ship to deck included (at most {jump:F2} m in a tick)");
        if (hatch.OuterOpen) hatch.Interact(player);
        if (up == null) { player.MoveToGrid(hull, home - Vector3.Up * 0.9f, Vector3.Forward); return; }
        Check(await Walk(player, FindWay(player, home)), $"{Id(ship)}: and back into the cabin");
    }

    /// <summary>Up a ladder to the floor it leads to, back down, and away from its foot.</summary>
    async Task Climb(PlayerCharacter player, ShipController ship, Ladder ladder)
    {
        string who = $"{Id(ship)}: {ladder.Name}";
        var home = Local(player);
        var sides = new[] { Vector3.Forward, Vector3.Right, Vector3.Left, Vector3.Back };
        var way = sides.Select(d => FindWay(player, ladder.Position + d * (ladder.Size / 2f + Vector3.One * 0.12f))).FirstOrDefault(w => w.Count > 0);
        bool there = way != null && await Walk(player, way);
        Check(there, $"{who}: walks to its foot ({Local(player)})");
        if (!there) return;
        var foot = Local(player);
        // At the top, off toward the seat up there.
        var seat = ship.GetChildren().OfType<PilotSeat>().Where(s => s.ExitShipLocal.Y > foot.Y).MinBy(s => Flat(s.ExitShipLocal - ladder.Position).Length());
        var top = seat?.ExitShipLocal ?? ladder.Position + Vector3.Forward;
        var up = await Until(() =>
        {
            Face(player, ladder.Holds(Local(player)) || Local(player).Y > foot.Y + 0.5f ? top : ladder.Position);
            return Local(player).Y > foot.Y + 0.8f && player.IsOnFloor() && !ladder.Holds(Local(player));
        }, 10f);
        player.DebugMove = null;
        await Wait(0.3);
        Check(up != null, $"{who}: climbs it and steps off at the top ({up:F1} s, at {Local(player)})");
        if (up == null) { player.MoveToGrid(player.Interior, home - Vector3.Up * 0.9f, Vector3.Forward); return; }
        var down = await Until(() =>
        {
            Face(player, ladder.Position);
            if (ladder.Holds(Local(player))) player.DebugMove = new Vector2(0f, 1f); // on the rungs: back climbs down
            return Local(player).Y < foot.Y + 0.06f;
        }, 10f);
        Check(down != null, $"{who}: climbs back down ({down:F1} s, at {Local(player)})");
        // Off it at the foot: any way a player might try.
        float? off = null;
        foreach (var move in new[] { new Vector2(0f, 1f), new Vector2(1f, 0f), new Vector2(-1f, 0f), new Vector2(0f, -1f) })
        {
            if (off != null) break;
            Face(player, foot);
            player.DebugMove = move;
            off = await Until(() => !ladder.Holds(Local(player)) && Local(player).Y < foot.Y + 0.1f, 1.5f);
        }
        player.DebugMove = null;
        Check(off != null, $"{who}: steps off it at the foot ({Local(player)})");
        if (off == null) player.MoveToGrid(player.Interior, home - Vector3.Up * 0.9f, Vector3.Forward);
        else Check(await Walk(player, FindWay(player, home)), $"{who}: and walks back");
    }

    // ---- Flying ----

    /// <summary>Off the pad and out of the hangar, stop, turn on every axis, fire everything.</summary>
    async Task Fly(PlayerCharacter player, ShipController ship, DockingPort port)
    {
        string id = Id(ship);
        var combat = GetNode<CombatWorld>("../CombatWorld");
        var state = ship.State;
        float hottest = 0f;
        var fired = new HashSet<string>();
        var hurt = new List<string>();
        void Heard(ShipController s, ShipEvent e)
        {
            if (s != ship) return;
            if (e.Kind == ShipEventKind.WeaponFired) fired.Add(e.Slot ?? "");
            if (e.Kind is ShipEventKind.ShieldHit or ShipEventKind.HullHit) hurt.Add($"{string.Join("+", ship.GetCollidingBodies().Select(b => b.GetPath()))} {ship.GlobalPosition.DistanceTo(port.GlobalPosition):F0} m from the pad, at {port.GlobalTransform.AffineInverse() * ship.GlobalPosition} in the pad's frame, turned {(port.GlobalBasis.Inverse() * ship.GlobalBasis).GetEuler()}");
        }
        // Holds a command for a while, or until something is true.
        async Task<float?> Hold(Vector3 thrust, Vector3 turn, float seconds, Func<bool>? done = null)
        {
            ship.Command = new FlightCommand(new NVector3(thrust.X, thrust.Y, thrust.Z), new NVector3(turn.X, turn.Y, turn.Z));
            var t = await Until(() => { hottest = Mathf.Max(hottest, state.Thermal.Temperature); return done?.Invoke() ?? false; }, seconds);
            ship.Command = default;
            return t;
        }

        var pilot = ship.GetChildren().OfType<PilotSeat>().First(s => s.Role == StationRole.Pilot);
        pilot.Interact(player);
        combat.ShipEventRaised += Heard;
        Check(player.State == PlayerCharacter.Mode.Seated && port.Toggle(ship) && ship.DockedAt == null && !ship.Freeze, $"{id}: the pilot releases the clamps");
        ship.FlightAssist = true;
        await Hold(Vector3.Up, Vector3.Zero, 0.5f);
        await Hold(Vector3.Zero, Vector3.Zero, 1f);
        GD.Print($"      off the pad: at {port.GlobalTransform.AffineInverse() * ship.GlobalPosition}, moving {ship.LocalVelocity}");
        float before = -ship.LocalVelocity.Z, expect = state.Limits.Forward / state.Mass;
        await Hold(Vector3.Forward, Vector3.Zero, 2f);
        float got = (-ship.LocalVelocity.Z - before) / 2f;
        Check(got > expect * 0.8f, $"{id}: accelerates out of the hangar at {got / 9.81f:F1} g (its drives give {expect / 9.81f:F1} g)");
        var stopped = await Hold(Vector3.Zero, Vector3.Zero, 25f, () => ship.LocalVelocity.Length() < 0.5f);
        Check(stopped != null, $"{id}: stops again ({stopped:F1} s, {ship.LocalVelocity.Length():F2} m/s left, {ship.GlobalPosition.DistanceTo(port.GlobalPosition):F0} m from the pad)");
        foreach (var (axis, name) in new[] { (Vector3.Right, "pitch"), (Vector3.Up, "yaw"), (Vector3.Back, "roll") })
        {
            await Hold(Vector3.Zero, axis, 1.5f);
            var w = ship.LocalAngularVelocity;
            float rate = w.Dot(axis);
            var still = await Hold(Vector3.Zero, Vector3.Zero, 6f, () => ship.LocalAngularVelocity.Length() < 0.01f);
            Check(rate > 0.15f && (w - axis * rate).Length() < 0.05f && still != null, $"{id}: {name} at {Mathf.RadToDeg(rate):F0}°/s, cleanly, and steadies ({still:F1} s)");
        }
        Check(hurt.Count == 0 && state.HullHealth == 1f, $"{id}: nothing touched on the way out (hull {state.HullHealth:P0}{(hurt.Count > 0 ? ", hit " + string.Join(", ", hurt.Distinct()) : "")})");

        hurt.Clear();
        float healthy = state.HullHealth;
        var guns = state.Weapons.Where(w => w.Turret == null).ToList();
        if (guns.Count > 0)
        {
            combat.SetFiring(ship, true);
            await Hold(Vector3.Zero, Vector3.Zero, 3f);
            combat.SetFiring(ship, false);
            var silent = guns.Where(w => !fired.Contains(w.Component.Slot)).Select(w => w.Component.Slot).ToList();
            Check(silent.Count == 0, $"{id}: all {guns.Count} fixed guns fire{(silent.Count > 0 ? ", but not " + string.Join(", ", silent) : "")}");
            var shell = Shell(ship);
            foreach (var gun in guns)
                Check(InTheWay(shell, G(gun.Muzzle), G(state.FireDirection(gun))) is not { } hit, $"{id}: {gun.Component.Slot} has a clear line of fire{(InTheWay(shell, G(gun.Muzzle), G(state.FireDirection(gun))) is { } h ? $", but {h.Part} is in it {h.Distance:F1} m from the muzzle" : "")}");
        }
        foreach (var seat in ship.GetChildren().OfType<TurretSeat>()) await FireTurret(player, ship, seat, combat, fired);
        Check(hurt.Count == 0 && state.HullHealth == healthy, $"{id}: its own fire leaves it unhurt");
        Check(hottest < state.Definition.Hull.MaxTemperatureK, $"{id}: at most {hottest:F0} K in flight (limit {state.Definition.Hull.MaxTemperatureK:F0} K)");
        combat.ShipEventRaised -= Heard;
    }

    /// <summary>The gunner trains the turret over the nose at its lowest elevation and fires; then its whole travel is looked along for the ship's own parts.</summary>
    async Task FireTurret(PlayerCharacter player, ShipController ship, TurretSeat seat, CombatWorld combat, HashSet<string> fired)
    {
        string who = $"{Id(ship)}: {seat.Name}";
        player.StandUp();
        seat.Interact(player);
        Check(player.State == PlayerCharacter.Mode.Seated && seat.Occupant == player && seat.Turret != null, $"{who}: takes the gunner");
        if (seat.Turret is not { } turret) return;
        var slots = ship.State.Weapons.Where(w => w.Turret == turret).ToList();
        fired.Clear();
        foreach (var (yaw, pitch) in new[] { (1.2f, 0.5f), (0f, -1.5f) }) // away first, so it really has to slew back over the nose
        {
            turret.Aim(yaw, pitch);
            var on = await Until(() => turret.AimError < 0.005f, 12f);
            Check(on != null, $"{who}: slews to {Mathf.RadToDeg(turret.AimYaw):F0}° / {Mathf.RadToDeg(turret.AimPitch):F0}° ({on:F1} s)");
        }
        await Until(() => { combat.SetTurretFiring(ship, turret, true); return false; }, 1.5f);
        combat.SetTurretFiring(ship, turret, false);
        Check(slots.All(w => fired.Contains(w.Component.Slot)), $"{who}: its guns fire straight ahead at {Mathf.RadToDeg(turret.Pitch):F0}°");

        var shell = Shell(ship);
        var blocked = new SortedDictionary<int, (string Part, float Clear)>();
        var def = turret.Definition;
        int limit = (int)Mathf.Min(def.YawLimitDeg, 180f);
        for (int yaw = -limit; yaw < limit; yaw += 3)
            for (float pitch = def.MinPitchDeg; pitch <= def.MaxPitchDeg; pitch += 1f)
            {
                turret.Restore(Mathf.DegToRad(yaw), Mathf.DegToRad(pitch));
                foreach (var gun in slots)
                    if (InTheWay(shell, G(gun.Muzzle), G(turret.Direction)) is { } hit) blocked[yaw] = (hit.Part, pitch + 1f);
            }
        turret.Restore(0f, 0f);
        var ahead = blocked.Where(b => Mathf.Abs(b.Key) <= 60).ToList();
        Check(ahead.Count == 0, $"{who}: clear line of fire over the nose, 60° either side, at every elevation{(ahead.Count > 0 ? $", but not over {string.Join(", ", ahead.Select(b => $"{b.Value.Part} at {b.Key}°").Take(6))}" : "")}");
        if (blocked.Count > 0) // no interrupter in the game yet: nothing stops the gunner firing through these
            GD.Print($"NOTE  {who}: own parts in the line of fire at yaw {string.Join(", ", blocked.Select(b => $"{b.Key}° below {b.Value.Clear:F0}° ({b.Value.Part})"))}");
    }

    /// <summary>The ship's visible parts in its own frame, without what turns with a turret or is made at run time (shield bubble, plumes: no owner).</summary>
    static List<(string Part, Transform3D ToPart, TriangleMesh Mesh)> Shell(ShipController ship)
    {
        var parts = new List<(string, Transform3D, TriangleMesh)>();
        void Add(Node node, Transform3D toShip)
        {
            if (node is TurretView or Node3D { Visible: false }) return;
            if (node is Node3D n && n != ship) toShip *= n.Transform;
            if (node is MeshInstance3D { Mesh: { } mesh, Owner: not null } && mesh.GenerateTriangleMesh() is { } triangles) parts.Add((node.Name, toShip.AffineInverse(), triangles));
            foreach (var child in node.GetChildren()) Add(child, toShip);
        }
        Add(ship, Transform3D.Identity);
        return parts;
    }

    /// <summary>
    /// The first of the ship's own parts a round leaving here meets within 40 m, past its own muzzle brake. Rounds never hit their own ship in the
    /// simulation (it skips the owner), so this is what tells a gun that shoots through its own hull.
    /// </summary>
    static (string Part, float Distance)? InTheWay(List<(string Part, Transform3D ToPart, TriangleMesh Mesh)> shell, Vector3 muzzle, Vector3 direction)
    {
        (string Part, float Distance)? first = null;
        var from = muzzle + direction * 0.5f;
        foreach (var (part, toPart, mesh) in shell)
        {
            var hit = mesh.IntersectRay(toPart * from, toPart.Basis * direction);
            if (hit.Count == 0) continue;
            float d = (toPart.AffineInverse() * (Vector3)hit["position"]).DistanceTo(muzzle);
            if (d < 40f && d < (first?.Distance ?? float.MaxValue)) first = (part, d);
        }
        return first;
    }

    /// <summary>Two minutes at full thrust with every gun held on, in the ship's own simulation: it must stay under its limit.</summary>
    void CheckHeat(ShipController ship)
    {
        var s = new ShipState(ship.State.Definition, ship.Catalog);
        float hottest = 0f;
        for (int i = 0; i < 120 * 60; i++)
        {
            s.Step(new FlightCommand(new NVector3(0f, 0f, -1f), NVector3.Zero), false, NVector3.Zero, NVector3.Zero, 1f / 60f);
            foreach (var gun in s.Weapons) s.TryFire(gun);
            hottest = Mathf.Max(hottest, s.Thermal.Temperature);
        }
        Check(hottest < s.Definition.Hull.MaxTemperatureK, $"{Id(ship)}: two minutes flat out with every gun firing peaks at {hottest:F0} K (limit {s.Definition.Hull.MaxTemperatureK:F0} K)");
    }
}
