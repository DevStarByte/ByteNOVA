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
    void Keys(uint held, Vector2 stick)
    {
        _sync.TestInput = (held, stick);
        if (held != 0) (_pressedAt, _answeredAfter, _before) = (Time.GetTicksMsec(), -1, OwnSpeed);
    }

    // What the client's player feels: how soon their own ship answers the keys here, and how far off the host finds it.
    ulong _pressedAt;
    int _answeredAfter = -1;
    Vector3 _before;
    float _worstError;
    Vector3 OwnSpeed => _sync.Ship.State == null ? default : _sync.Ship.LinearVelocity - _sync.Ship.ReferenceVelocity;
    public override void _PhysicsProcess(double delta)
    {
        if (_host || NetSession.Current == null) return;
        if (_answeredAfter < 0 && _pressedAt > 0 && (OwnSpeed - _before).Length() > 0.2f) _answeredAfter = (int)(Time.GetTicksMsec() - _pressedAt);
        if (_sync.Flying) _worstError = MathF.Max(_worstError, _sync.PredictionErrorM);
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    void Ask()
    {
        var p = GetNode<PlayerCharacter>("../Player");
        var sensors = _sync.Ship.State.Sensors;
        RpcId(1, MethodName.Tell, new Godot.Collections.Dictionary
        {
            ["flying"] = _sync.Flying, ["answered"] = _answeredAfter, ["error"] = _worstError, ["now"] = _sync.PredictionErrorM, ["state"] = p.State.ToString(), ["has"] = p.HasShip,
            ["eyes"] = p.Eyes.GlobalPosition.DistanceTo(p.Vessel.GlobalPosition), ["credits"] = GetNode<World.Economy.EconomyWorld>("../EconomyWorld").Account.Credits,
            ["contacts"] = sensors.Contacts.Count, ["effects"] = _sync.EffectsReceived, ["rounds"] = _sync.MostRoundsSeen, ["people"] = _sync.CrewBodies.Count,
            ["host_m"] = NearestShipM(), ["on"] = p.Interior.Host.Name.ToString(), ["seat"] = p.Seat?.Name.ToString() ?? "",
            ["cargo"] = _sync.Ship.State.Cargo.Goods.Sum(_sync.Ship.State.Cargo.Tonnes), ["wakes"] = GetNode<PlayerRespawn>("../PlayerRespawn").RespawnIn, ["dv"] = p.Eva.Pack.RemainingDeltaV,
        });
        _worstError = 0f;
    }
    static Vector3 G(System.Numerics.Vector3 v) => new(v.X, v.Y, v.Z);
    float NearestShipM() => GetTree().Root.GetNode("Main").GetChildren().OfType<ShipController>().Where(x => x.Name.ToString().StartsWith("NetShip")).Select(x => x.GlobalPosition.DistanceTo(_sync.Ship.GlobalPosition)).DefaultIfEmpty(-1f).Min();

    Godot.Collections.Dictionary? _told;
    [Rpc(MultiplayerApi.RpcMode.AnyPeer, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    void Tell(Godot.Collections.Dictionary what) => _told = what;

    /// <summary>What the client's own game shows right now.</summary>
    async Task<Godot.Collections.Dictionary> View()
    {
        _told = null;
        RpcId(Crew.PeerId, MethodName.Ask);
        await Until(() => _told != null, 3);
        return _told ?? new();
    }
    [Rpc(MultiplayerApi.RpcMode.Authority, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    void Look(float yaw, float pitch) => _sync.SetLook(yaw, pitch);
    [Rpc(MultiplayerApi.RpcMode.Authority, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    void Turn(Vector3 ahead) => GetNode<PlayerCharacter>("../Player").Eva.GlobalBasis = Basis.LookingAt(ahead, Vector3.Up);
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
            _client = OS.CreateProcess(OS.GetExecutablePath(), new[] { "--headless", "--path", ProjectSettings.GlobalizePath("res://"), "--", $"--join-enet=127.0.0.1:{port}", "--coop-ships-client" }.Concat(OS.GetCmdlineUserArgs().Where(a => a.StartsWith("--net-lag="))).ToArray());
            Check(await Until(() => _sync.Crew.Count > 0, 30), "the client connected");
            Check(await Until(() => HostPlayer.OwnShip.DockedAt != null, 5), "the host is docked at Highport");
            await Wait(1);
            await Claim();
            await Board();
            if (Arg("--coop-part") == "far") await Far();
            else if (Arg("--coop-part") == "crew") await OutAndAbout();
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
        await Wait(0.5);
        var view = await View();
        Check((string)view["state"] == "OnFoot" && (string)view["on"] == grid.Host.Name && (long)view["credits"] == 5000 && (float)view["now"] < 0.3f,
              $"in the client's own game they stand on that deck, with their own account ({view})");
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
        await Wait(0.5);
        var view = await View();
        Check((string)view["state"] == "Seated" && (string)view["seat"] == seat.Name && (bool)view["has"] && !(bool)view["flying"], $"the client's own game seats them there, clamped: nothing to predict ({view["seat"]})");
    }

    /// <summary>Out of the hangar into open space, both ships side by side (skips the flight there).</summary>
    async Task OpenSpace()
    {
        var (own, theirs) = (HostPlayer.OwnShip, Crew.Mine!.Ship);
        HostPlayer.MoveToGrid(own.GetNode<ShipInterior>("Hull"), Vector3.Zero, Vector3.Forward); // the host is aboard: spaces follow players
        own.DockedAt?.Toggle(own);
        own.GlobalPosition += Vector3.Up * 20_000f;
        own.LinearVelocity = theirs.LinearVelocity = Vector3.Zero;
        own.FlightAssist = theirs.FlightAssist = false;
        theirs.GlobalTransform = new Transform3D(Basis.Identity, own.GlobalPosition + new Vector3(200f, 0f, 0f));
        theirs.AngularVelocity = own.AngularVelocity = Vector3.Zero;
        own.ResetPhysicsInterpolation(); theirs.ResetPhysicsInterpolation();
        await Wait(1);
        await View(); // the jump there is no error of the prediction's
        await Wait(1);
        // Neither ship is braking (assist off) and both pass the station at orbital speed.
        float apart = theirs.GlobalPosition.DistanceTo(own.GlobalPosition);
        var view = await View();
        Check(MathF.Abs((float)view["host_m"] - apart) < 1.5f && (float)view["error"] < 1.5f,
              $"side by side at {(own.LinearVelocity - own.ReferenceVelocity).Length():F0} m/s past the station, the client sees the host's ship where it is ({(float)view["host_m"]:F1} m, really {apart:F1} m; own ship at most {(float)view["error"]:F2} m off)");
        own.LinearVelocity = theirs.LinearVelocity = own.ReferenceVelocity; // at rest there from here on
        theirs.FlightAssist = own.FlightAssist = true;
        await Wait(1);
        await View();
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
        await Wait(0.3); // on a slow line the keys work here a little later than they were pressed there
        float flown = (ship.GlobalPosition - from).Dot(-ship.GlobalBasis.Z);
        Check(flown > 20f && HostPlayer.OwnShip.Command.Equals(hostCommand), $"the client flies its ship on the host ({flown:F0} m forward in 2 s); the host's helm doesn't move");
        Hold(new Vector2(0.5f, 0f));
        await Wait(1);
        float yaw = ship.LocalAngularVelocity.Y;
        Hold(default);
        Check(yaw < -0.1f, $"the client's mouse stick yaws it ({yaw:F2} rad/s)");
        await Wait(2);
        var view = await View();
        Check((bool)view["flying"] && (int)view["answered"] is >= 0 and <= 80 && (float)view["error"] < 3f && (float)view["now"] < 0.5f,
              $"on the client its own ship answers the keys at once ({view["answered"]} ms) and stays with the host's (worst {(float)view["error"]:F2} m off, {(float)view["now"]:F2} m after)");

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
        await Wait(0.3);
        view = await View();
        Check((int)view["rounds"] > 0 && (int)view["effects"] > 0 && (int)view["contacts"] > 0, $"and it sees that: {view["rounds"]} rounds in flight, {view["effects"]} impacts, {view["contacts"]} contacts on its own scope");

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

    /// <summary>Out through the own hatch, across to the host's ship and in through theirs; then the end of the own ship.</summary>
    async Task OutAndAbout()
    {
        var (ship, hostShip) = (Crew.Mine!.Ship, HostPlayer.OwnShip);
        Press("dock_toggle");
        await Until(() => ship.DockedAt == null, 2);
        await OpenSpace();
        hostShip.GlobalTransform = new Transform3D(Basis.Identity, ship.GlobalPosition + new Vector3(40f, 0f, 0f));
        (hostShip.LinearVelocity, hostShip.AngularVelocity) = (ship.LinearVelocity, Vector3.Zero);
        hostShip.ResetPhysicsInterpolation();
        ship.State.Cargo.Add(GetNode<World.Economy.EconomyWorld>("../EconomyWorld").Data.Commodities[0], 1.5);

        Press("interact");
        Check(await Until(() => Crew.Player.State == PlayerCharacter.Mode.OnFoot, 2), "they get up from their helm");
        await Wait(0.5); // until they see themselves standing
        var hatch = ship.GetNode<Airlock>("DorsalHatch");
        await Face(ship.GetNode<ShipInterior>("Hull"), hatch, hatch.InnerStandPoint);
        var view = await View();
        Check((string)view["state"] == "OnFoot" && MathF.Abs((float)view["cargo"] - 1.5f) < 0.01f, $"in their own cabin, their wrist shows their own hold ({(float)view["cargo"]:F2} t)");
        Press("interact");
        Check(await Until(() => Crew.Player.State == PlayerCharacter.Mode.Eva, 2), $"out through their own hatch (focus {Crew.Player.Focus?.Name})");
        await Wait(0.5);
        view = await View();
        Check((string)view["state"] == "Eva", $"the client's own game has them outside ({view["state"]})");

        // Up and clear of the hull on the suit's thrusters, as the client steers.
        var suit = Crew.Suit;
        RpcId(Crew.PeerId, MethodName.Turn, Vector3.Right);
        await Wait(0.3);
        var from = suit.GlobalPosition - ship.GlobalPosition;
        Hold(default, "jump");
        await Wait(1.5);
        Hold(default, "sprint");
        await Wait(1.5);
        Hold(default);
        var gone = suit.GlobalPosition - ship.GlobalPosition - from;
        view = await View();
        Check(gone.Y > 0.5f && (suit.GlobalBasis * Vector3.Forward).Dot(Vector3.Right) > 0.99f && (float)view["now"] < 0.3f && MathF.Abs((float)view["dv"] - suit.Pack.RemainingDeltaV) < 0.5f,
              $"they fly their suit ({gone.Y:F1} m up; the client's own is {(float)view["now"]:F2} m off, {(float)view["dv"]:F1} m/s left of {suit.Pack.RemainingDeltaV:F1})");

        // At the friend's hatch (skips the crossing): in through it, and out again.
        var theirs = hostShip.GetNode<Airlock>("DorsalHatch");
        suit.GlobalPosition = theirs.OuterWorldPoint + Vector3.Up * 0.5f;
        suit.Velocity = hostShip.LinearVelocity;
        Check(await Until(() => suit.NearHatch == theirs, 1), "the host's hatch is in reach and opens for a friend");
        Press("interact");
        Check(await Until(() => Crew.Player.State == PlayerCharacter.Mode.OnFoot && Crew.Player.Interior.Host == hostShip, 2), "in through it, they stand in the host's ship");
        await Wait(0.5);
        view = await View();
        Check((string)view["state"] == "OnFoot" && !(bool)view["has"] && (float)view["cargo"] < 0.01f && (int)view["people"] > 0,
              $"the client's own game stands them there, with that ship round them and the host in it ({view["people"]} other)");

        // Their ship is lost while they are over there; then they die too.
        Press("mode_mining");
        ship.State.ApplyDamage(1e9f);
        Check(await Until(() => Crew.Respawn!.ShipLost, 2) && Crew.Player.Interior.Host == hostShip && Crew.Respawn!.RespawnIn <= 0f, "their ship is destroyed without them: they live on aboard the host's");
        Crew.Respawn!.PilotLost();
        await Wait(1);
        view = await View();
        Check((float)view["wakes"] is > 0f and < 5f, $"dying, their own screen goes dark until they come round ({(float)view["wakes"]:F1} s)");
        Check(await Until(() => ship.DockedAt != null && Crew.Respawn!.RespawnIn <= 0f, 8), $"they wake at a station with a replacement on the pad ({Crew.Respawn!.LastRevival})");
        await Wait(1);
        view = await View();
        Check((string)view["state"] == "OnFoot" && (string)view["on"] == Crew.Player.Interior.Host.Name && (long)view["credits"] == Crew.Mine!.Account.Credits && Crew.Mine.Account.Credits < 5000,
              $"on the client too: on the deck of {view["on"]}, billed to their own account ({view["credits"]} cr)");
        Check(hostShip.Visible && !hostShip.State.Destroyed && HostPlayer.Interior.Host == hostShip, "the host and their ship are untouched");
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
        // The nearest rock on the nose: the client's laser cuts it on the host, and both see it go into the hold.
        var field = sectors.AllNodes.Where(f => WorldOrigin.Of(f) == space && f.Complete).MinBy(f => f.GlobalPosition.Length())!;
        int rock = Enumerable.Range(0, field.LocalObstacles.Count).Where(i => field.LocalObstacles[i].Radius > 3f && !field.Rocks!.Rocks[i].Depleted)
            .MinBy(i => (field.GlobalTransform * G(field.LocalObstacles[i].Center)).Length());
        var centre = field.GlobalTransform * G(field.LocalObstacles[rock].Center);
        ship.GlobalTransform = new Transform3D(Basis.Identity, centre + new Vector3(0f, 0f, field.LocalObstacles[rock].Radius + 60f));
        (ship.LinearVelocity, ship.AngularVelocity) = (ship.ReferenceVelocity, Vector3.Zero);
        ship.ResetPhysicsInterpolation();
        Press("mode_mining");
        await Wait(0.5);
        Hold(default, "fire_primary");
        await Until(() => Crew.Laser!.LoadedKg > 2, 10); // 0.7 kg/s
        Hold(default);
        await Wait(0.5);
        var mined = await View();
        double tonnes = ship.State.Cargo.Goods.Sum(ship.State.Cargo.Tonnes);
        Check(tonnes > 0.0019 && Math.Abs((double)mined["cargo"] - tonnes) < 0.0002, $"the client mines a rock into its own hold ({tonnes * 1000:F1} kg; its own screens say {(double)mined["cargo"] * 1000:F1} kg; mode {ship.State.Mode})");
        ship.GlobalPosition += new Vector3(0f, 0f, 500f);
        Press("mode_mining"); // back to flight mode
        var from = ship.GlobalPosition;
        Hold(default, "thrust_forward");
        await Wait(2);
        Hold(default);
        Check(ship.GlobalPosition.DistanceTo(from) > 20f && ship.GlobalPosition.Length() < 6000f, $"it flies there with full precision ({ship.GlobalPosition.DistanceTo(from):F0} m in 2 s, {ship.GlobalPosition.Length():F0} m from its own origin)");
        Bubbles.Current.Relocate(Crew.Player, WorldOrigin.ToUniverse(HostPlayer.OwnShip) + new System.Numerics.Vector3(400f, 0f, 0f));
        Check(await Until(() => WorldOrigin.All.Count == 1 && WorldOrigin.Together(ship, HostPlayer.OwnShip), 3), "back beside the host, the two spaces are one again");
    }
}
