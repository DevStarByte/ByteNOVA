using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using ByteNOVA.Gameplay.Combat;
using ByteNOVA.Gameplay.Interaction;
using ByteNOVA.Gameplay.Player;
using ByteNOVA.Gameplay.Ships;
using ByteNOVA.Networking;
using ByteNOVA.Networking.Replication;
using ByteNOVA.Simulation.Ships;
using ByteNOVA.World.Universe;
using Godot;

namespace ByteNOVA.Core.Diagnostics;

/// <summary>
/// Two-process check of co-op players' own ships (TD-092). The host process starts a client over ENet and tells it which
/// keys to press and where to look; everything the client does goes through its real input path, and the host checks the
/// outcome in its simulation. The host only places bodies and ships to skip long walks and flights.
/// Run: godot-mono --headless --path . -- --docked --coop-ships-test=&lt;port&gt; [--coop-part=far]   (exit code 0 = pass)
/// </summary>
public partial class CoopShipsProbe : Node
{
    NetSync _sync = null!;
    CombatWorld _combat = null!;
    bool _host, _pass = true;
    int _client;

    RemotePlayer Crew => _sync.Crew.Values.First();
    PlayerCharacter HostPlayer => GetNode<PlayerCharacter>("../Player");

    public override void _Ready()
    {
        ProcessMode = ProcessModeEnum.Always;
        _sync = GetNode<NetSync>("../NetSync");
        _combat = GetNode<CombatWorld>("../CombatWorld");
        _host = NetSession.IsHost;
        if (_host) _ = Run();
    }

    void Check(bool ok, string what)
    {
        GD.Print($"{(ok ? "PASS" : "FAIL")}  {what}");
        _pass &= ok;
    }

    static string? Arg(string name) => OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith(name + "="))?[(name.Length + 1)..];

    // ---------------------------------------------------------------- client: does as told, through its input

    [Rpc(MultiplayerApi.RpcMode.Authority, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    void Keys(uint held, Vector2 stick) => _sync.TestInput = (held, stick);
    [Rpc(MultiplayerApi.RpcMode.Authority, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    void Look(float yaw, float pitch) => _sync.SetLook(yaw, pitch);
    [Rpc(MultiplayerApi.RpcMode.Authority, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    void PressKey(string action) => _sync.SendPress(action);
    [Rpc(MultiplayerApi.RpcMode.Authority, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    void Leave() { NetSession.Current?.End(null, toMenu: false); GetTree().Quit(0); }

    void Hold(Vector2 stick, params string[] actions) =>
        RpcId(Crew.PeerId, MethodName.Keys, actions.Aggregate(0u, (bits, a) => bits | 1u << Array.IndexOf(PlayerControls.HeldActions, a)), stick);
    void Press(string action) => RpcId(Crew.PeerId, MethodName.PressKey, action);

    // ---------------------------------------------------------------- host

    async Task Wait(double seconds)
    {
        for (double t = 0; t < seconds; t += GetPhysicsProcessDeltaTime()) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
    }

    async Task<bool> Until(Func<bool> done, double seconds)
    {
        for (double t = 0; t < seconds && !done(); t += GetPhysicsProcessDeltaTime()) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
        return done();
    }

    /// <summary>Stands the client's body before something on a grid and has the client look at it.</summary>
    async Task Face(ShipInterior grid, Node3D target, Vector3 standAt)
    {
        Crew.Player.MoveToGrid(grid, standAt, Vector3.Forward);
        var to = grid.Host.GlobalTransform.AffineInverse() * target.GlobalPosition - (standAt + Vector3.Up * (0.95f + Crew.Player.CurrentEyeHeight));
        RpcId(Crew.PeerId, MethodName.Look, MathF.Atan2(-to.X, -to.Z), MathF.Atan2(to.Y, new Vector2(to.X, to.Z).Length()));
        await Wait(0.5);
        if (Crew.Player.State == PlayerCharacter.Mode.OnFoot && Crew.Player.Focus != target)
            GD.Print($"[coop-test] facing {target.Name}: wants yaw {MathF.Atan2(-to.X, -to.Z):F2}, looks {Crew.Player.LookYaw:F2}/{Crew.Player.LookPitch:F2}; stood at {standAt}, is at {Crew.ShipLocal}; " +
                     $"{(grid.Host.GlobalTransform.AffineInverse() * target.GlobalPosition - Crew.ShipLocal).Length():F2} m from it; ack {Crew.AckSeq}, ancestor {grid.Host.IsAncestorOf(target)}, focus {Crew.Player.Focus?.Name}");
    }

    async Task Run()
    {
        try
        {
            string port = Arg("--coop-ships-test") is { Length: > 0 } p ? p : Networking.Transports.EnetTransport.DefaultPort.ToString();
            _client = OS.CreateProcess(OS.GetExecutablePath(), new[] { "--headless", "--path", ProjectSettings.GlobalizePath("res://"), "--", $"--join-enet=127.0.0.1:{port}", "--coop-ships-client" });
            Check(await Until(() => _sync.Crew.Count > 0, 30), "the client connected");
            Check(await Until(() => HostPlayer.OwnShip.DockedAt != null, 5), "the host is docked at Highport");
            await Wait(1);
            await Claim();
            await Board();
            if (Arg("--coop-part") == "far") await Far();
            else await FlyAndFight();
        }
        catch (Exception ex) { Check(false, $"the test script broke: {ex}"); }
        if (_sync.Crew.Count > 0) RpcId(Crew.PeerId, MethodName.Leave);
        await Until(() => !OS.IsProcessRunning(_client), 5);
        if (OS.IsProcessRunning(_client)) OS.Kill(_client);
        GD.Print(_pass ? "COOP TEST PASSED" : "COOP TEST FAILED");
        NetSession.Current?.End(null, toMenu: false);
        GetTree().Quit(_pass ? 0 : 1);
    }

    async Task Claim()
    {
        var highport = GetNode<World.Stations.OrbitalAnchor>("../VeyraHighport");
        var kiosk = highport.FindChildren("*", "", true, false).OfType<ShipyardKiosk>().First();
        var grid = highport.FindChildren("*", "", true, false).OfType<DockingPort>().First().StationGrid;
        var toGrid = grid.Host.GlobalTransform.AffineInverse();
        var front = toGrid * (kiosk.GlobalPosition + kiosk.GlobalBasis.Z * 1.1f);
        long credits = GetNode<World.Economy.EconomyWorld>("../EconomyWorld").Account.Credits;
        var hostShip = HostPlayer.OwnShip;
        Check(!Crew.Player.HasShip && Crew.Mine == null, "a newcomer has no ship: a guest aboard the host's");
        await Face(grid, kiosk, front with { Y = 0f });
        Hold(default, "interact");
        Check(await Until(() => Crew.Mine != null, 5), $"holding interact at the yard kiosk signs for a ship (focus {Crew.Player.Focus?.Name})");
        Hold(default);
        var ship = Crew.Mine!.Ship;
        Check(ship.DockedAt is { } pad && pad.Name.ToString().StartsWith("Berth") && PlayerCharacter.OwnerOf(ship) == Crew.Player && ship.Faction == "player",
              $"their own {ship.State.Definition.Model} is clamped onto {ship.DockedAt?.Name}");
        Check(HostPlayer.OwnShip == hostShip && hostShip.DockedAt != null && GetNode<World.Economy.EconomyWorld>("../EconomyWorld").Account.Credits == credits && Crew.Mine.Account.Credits == 5000,
              "the host's ship, pad and credits are untouched; the newcomer has an account of their own");
        Check(Crew.Player.Interior == grid, "signing moved nobody: they still stand on the deck");
    }

    async Task Board()
    {
        var ship = Crew.Mine!.Ship;
        var pad = ship.DockedAt!;
        var gantry = pad.GetParent().GetChildren().OfType<BoardingGantry>().First(g => g.Port == pad);
        await Face(pad.StationGrid, gantry, pad.DeckStand + new Vector3(-Mathf.Sign(pad.Position.X) * 0.6f, 0f, 0f));
        Press("interact");
        var hull = ship.GetNode<ShipInterior>("Hull");
        Check(await Until(() => Crew.Player.Interior == hull, 2), $"the boarding post leads aboard their own ship (focus {Crew.Player.Focus?.Name})");
        // The host's helm is the host's: the client can't take it.
        var hostHull = HostPlayer.OwnShip.GetNode<ShipInterior>("Hull");
        var hostSeat = HostPlayer.OwnShip.GetChildren().OfType<PilotSeat>().First(s => s.Role == StationRole.Pilot);
        await Face(hostHull, hostSeat, hostSeat.ExitShipLocal);
        Press("interact");
        await Wait(0.5);
        Check(Crew.Seat == null, "the host's pilot seat stays the host's");
        var seat = ship.GetChildren().OfType<PilotSeat>().First(s => s.Role == StationRole.Pilot);
        await Face(hull, seat, seat.ExitShipLocal);
        Press("interact");
        Check(await Until(() => Crew.Seat == seat, 2), $"they sit down at their own helm (focus {Crew.Player.Focus?.Name})");
    }

    /// <summary>Out of the hangar into open space, both ships side by side (skips the flight there).</summary>
    async Task OpenSpace()
    {
        var (own, theirs) = (HostPlayer.OwnShip, Crew.Mine!.Ship);
        HostPlayer.MoveToGrid(own.GetNode<ShipInterior>("Hull"), Vector3.Zero, Vector3.Forward); // the host is aboard: spaces follow players
        own.DockedAt?.Toggle(own);
        own.GlobalPosition += Vector3.Up * 20_000f;
        own.LinearVelocity = theirs.LinearVelocity = Vector3.Zero;
        theirs.GlobalTransform = new Transform3D(Basis.Identity, own.GlobalPosition + new Vector3(200f, 0f, 0f));
        theirs.AngularVelocity = own.AngularVelocity = Vector3.Zero;
        own.ResetPhysicsInterpolation(); theirs.ResetPhysicsInterpolation();
        await Wait(0.5);
    }

    async Task FlyAndFight()
    {
        var ship = Crew.Mine!.Ship;
        var pad = ship.DockedAt!;
        Press("dock_toggle");
        Check(await Until(() => ship.DockedAt == null && !ship.Freeze, 2), "K releases the clamps");
        await OpenSpace();
        var from = ship.GlobalPosition;
        var hostCommand = HostPlayer.OwnShip.Command;
        Hold(default, "thrust_forward");
        await Wait(2);
        Hold(default);
        float flown = (ship.GlobalPosition - from).Dot(-ship.GlobalBasis.Z);
        Check(flown > 20f && HostPlayer.OwnShip.Command.Equals(hostCommand), $"the client flies its ship on the host ({flown:F0} m forward in 2 s); the host's helm doesn't move");
        Hold(new Vector2(0.5f, 0f));
        await Wait(1);
        float yaw = ship.LocalAngularVelocity.Y;
        Hold(default);
        Check(yaw < -0.1f, $"the client's mouse stick yaws it ({yaw:F2} rad/s)");
        await Wait(2);

        var pirate = _combat.Ships.First(s => s.Faction == "pirates" && s != ship);
        if (pirate.GetNodeOrNull("AiPilot") is { } ai) ai.ProcessMode = ProcessModeEnum.Disabled;
        GetNode<WorldOrigin>("../WorldOrigin").Release(pirate);
        pirate.Visible = true; pirate.ProcessMode = ProcessModeEnum.Inherit;
        ship.FlightAssist = true;
        await Wait(1);
        pirate.GlobalPosition = ship.GlobalPosition - ship.GlobalBasis.Z * 300f;
        (pirate.LinearVelocity, pirate.AngularVelocity, pirate.Command) = (ship.LinearVelocity, Vector3.Zero, default);
        pirate.ResetPhysicsInterpolation();
        int hits = 0;
        void Count(ShipController s, ShipEvent e) { if (s == pirate && e.SourceId == _combat.IdOf(ship) && e.Kind is ShipEventKind.ShieldHit or ShipEventKind.HullHit) hits++; }
        _combat.ShipEventRaised += Count;
        Hold(default, "fire_primary");
        await Until(() => hits >= 3, 4);
        Hold(default);
        _combat.ShipEventRaised -= Count;
        Check(hits >= 3, $"the client's guns hit a pirate in the host's world ({hits} hits)");

        // Back to a berth: placed in range, the client's K docks it.
        ship.GlobalTransform = pad.GlobalTransform.TranslatedLocal(new Vector3(0f, 1f, 0f));
        (ship.LinearVelocity, ship.AngularVelocity) = (pad.StationVelocity, Vector3.Zero);
        await Wait(0.2);
        Press("dock_toggle");
        string before = $"{ship.GlobalPosition.DistanceTo(pad.GlobalPosition):F1} m off, {pad.RelativeSpeed(ship):F2} m/s, pad in play {pad.IsVisibleInTree()}, together {WorldOrigin.Together(pad, ship)}, pad taken by {pad.Docked?.Name}, seat {Crew.Seat?.Name}, active {Crew.Helm.Active}, hull {ship.State.HullHealth:P0}";
        Check(await Until(() => ship.DockedAt != null, 2), $"the client docks its ship ({ship.DockedAt?.Name}; {before})");

        // The ship is in the host's save and stays in the world when its owner leaves.
        var saved = CoopShips.Current!.Capture();
        Check(saved.Count == 1 && saved.Values.Single() is { Valid: true, DockedAt: "veyra_highport", Credits: 5000 }, $"the host's world save has the ship, docked, under '{saved.Keys.Single()}'");
        CoopShips.Current.Restore(saved);
        Check(await Until(() => ship.DockedAt != null, 2) && Crew.Mine?.Ship == ship, "loading the save puts it back on a pad, still theirs");
        RpcId(Crew.PeerId, MethodName.Leave);
        Check(await Until(() => _sync.Crew.Count == 0, 5) && ship.Visible && ship.DockedAt != null && PlayerCharacter.OwnerOf(ship) == null, "the client left; the ship stays on its pad");
    }

    async Task Far()
    {
        var ship = Crew.Mine!.Ship;
        Press("dock_toggle");
        await Until(() => ship.DockedAt == null, 2);
        await OpenSpace();
        Check(WorldOrigin.All.Count == 1 && WorldOrigin.Together(ship, HostPlayer.OwnShip), "side by side, both ships share one space");
        Press("mode_nav");
        await Wait(1);
        var hostAt = WorldOrigin.ToUniverse(HostPlayer.OwnShip);
        var start = WorldOrigin.ToUniverse(ship);
        Press("nav_next");
        await Wait(0.3);
        Press("drive_toggle");
        Check(await Until(() => ship.State.Drive!.State == LongRangeDrive.DriveState.Cruising, 40), $"the client's long-range drive engages (for {Crew.Nav!.Target.Name})");
        Check(await Until(() => !WorldOrigin.Together(ship, HostPlayer.OwnShip), 1), "cruising, it has a space of its own");
        await Wait(3);
        double left = start.DistanceTo(WorldOrigin.ToUniverse(ship)), hostMoved = hostAt.DistanceTo(WorldOrigin.ToUniverse(HostPlayer.OwnShip));
        Check(left > 60_000, $"the drive carries the client away ({left / 1000:N0} km in 3 s) and the host's ship stays in play ({hostMoved / 1000:N0} km along its orbit, visible {HostPlayer.OwnShip.Visible})");
        Press("drive_toggle");
        await Until(() => ship.State.Drive!.State == LongRangeDrive.DriveState.Idle, 5);

        // 1 AU away, at the belt (skips the hours of cruising).
        var belt = GetNode<StarSystemView>("../StarSystem").System.StartPosition;
        Bubbles.Current!.Relocate(Crew.Player, belt);
        var sectors = (SectorStreamer)GetTree().GetFirstNodeInGroup(SectorStreamer.GroupName);
        double apart = WorldOrigin.ToUniverse(ship).DistanceTo(WorldOrigin.ToUniverse(HostPlayer.OwnShip));
        Check(apart > 1e10 && !WorldOrigin.Together(ship, HostPlayer.OwnShip), $"the client is {apart / 1.496e11:F2} AU from the host");
        var space = WorldOrigin.Of(ship);
        Check(await Until(() => sectors.AllNodes.Any(f => WorldOrigin.Of(f) == space && f.Complete), 20), "the belt's rocks stream in round the client");
        Check(World.Agents.AgentDirector.Group is { } g && GetTree().GetFirstNodeInGroup(g) is World.Agents.AgentDirector && sectors.IsLoaded(belt), "and agents there get full detail");
        Press("mode_nav"); // back to flight mode
        var from = ship.GlobalPosition;
        Hold(default, "thrust_forward");
        await Wait(2);
        Hold(default);
        Check(ship.GlobalPosition.DistanceTo(from) > 20f && ship.GlobalPosition.Length() < 6000f, $"it flies there with full precision ({ship.GlobalPosition.DistanceTo(from):F0} m in 2 s, {ship.GlobalPosition.Length():F0} m from its own origin)");
        Bubbles.Current.Relocate(Crew.Player, WorldOrigin.ToUniverse(HostPlayer.OwnShip) + new System.Numerics.Vector3(400f, 0f, 0f));
        Check(await Until(() => WorldOrigin.All.Count == 1 && WorldOrigin.Together(ship, HostPlayer.OwnShip), 3), "back beside the host, the two spaces are one again");
    }
}
