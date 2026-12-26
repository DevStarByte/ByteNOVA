using System;
using System.Linq;
using ByteNOVA.Core.Diagnostics;
using Godot;

namespace ByteNOVA.Core.Bootstrap;

/// <summary>Root of the main scene: registers input before any child reads it, then starts the session.</summary>
public partial class GameBootstrap : Node3D
{
    public override void _EnterTree()
    {
        Config.GameSettings.Load();
        InputBindings.Register();
    }

    public override void _Ready()
    {
        if (Networking.NetSession.Current != null) // co-op: replication, and on a client the scene becomes a view of the host's world
        {
            AddChild(new Networking.Replication.NetSync { Name = "NetSync" });
            if (OS.GetCmdlineUserArgs().Any(a => a.StartsWith("--net-test"))) AddChild(new NetTestProbe { Name = "NetTestProbe" });
            if (OS.GetCmdlineUserArgs().Contains("--docked") && Networking.NetSession.IsHost) Callable.From(StartDocked).CallDeferred();
            if (OS.GetCmdlineUserArgs().Any(a => a.StartsWith("--coop-ships"))) AddChild(new CoopShipsProbe { Name = "CoopShipsProbe" });
            Input.MouseMode = Input.MouseModeEnum.Captured;
            if (OS.GetCmdlineUserArgs().Contains("--dump-mfd")) GetTree().CreateTimer(8.0).Timeout += DumpMfds;
            return;
        }
        if (OS.GetCmdlineUserArgs().Contains("--smoke-test"))
        {
            AddChild(new FlightSmokeTest());
            return;
        }
        if (OS.GetCmdlineUserArgs().Contains("--shipyard-test"))
        {
            AddChild(new ShipyardProbe());
            return;
        }
        if (OS.GetCmdlineUserArgs().Contains("--multicrew-test"))
        {
            AddChild(new MultiCrewSmokeTest());
            return;
        }
        if (OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--autoplay")) is { } autoplay)
        {
            float seconds = autoplay.Contains('=') && float.TryParse(autoplay[(autoplay.IndexOf('=') + 1)..], System.Globalization.CultureInfo.InvariantCulture, out var s) ? s : 180f;
            AddChild(new AutoplayReport { DurationS = seconds, Roam = OS.GetCmdlineUserArgs().Contains("--autoplay-roam") });
            return;
        }
        if (OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--trailer-interior")) is { } interior)
        {
            float seconds = interior.Contains('=') && float.TryParse(interior[(interior.IndexOf('=') + 1)..], System.Globalization.CultureInfo.InvariantCulture, out var ins) ? ins : 9f;
            AddChild(new InteriorTrailer { DurationS = seconds });
            return;
        }
        if (OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--trailer-battle")) is { } battle)
        {
            float seconds = battle.Contains('=') && float.TryParse(battle[(battle.IndexOf('=') + 1)..], System.Globalization.CultureInfo.InvariantCulture, out var bs) ? bs : 12f;
            AddChild(new BattleTrailer { DurationS = seconds });
            return;
        }
        if (OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--trailer")) is { } trailer)
        {
            float seconds = trailer.Contains('=') && float.TryParse(trailer[(trailer.IndexOf('=') + 1)..], System.Globalization.CultureInfo.InvariantCulture, out var s) ? s : 60f;
            AddChild(new TrailerAutoplay { DurationS = seconds });
            return;
        }
        Input.MouseMode = Input.MouseModeEnum.Captured;
        // Quick start for testing: begin in the pilot seat instead of standing in the cabin.
        if (OS.GetCmdlineUserArgs().Contains("--seated")) Callable.From(SitPlayer).CallDeferred();
        if (OS.GetCmdlineUserArgs().Contains("--dump-mfd")) GetTree().CreateTimer(3.0).Timeout += DumpMfds;
        // Debug: hole the cabin at start (try sealing it, see the alert lighting).
        if (OS.GetCmdlineUserArgs().Contains("--breach")) Callable.From(OpenBreach).CallDeferred();
        if (OS.GetCmdlineUserArgs().Contains("--fire")) Callable.From(StartFire).CallDeferred();
        if (OS.GetCmdlineUserArgs().Contains("--eva")) Callable.From(StartEva).CallDeferred();
        if (OS.GetCmdlineUserArgs().Contains("--docked")) Callable.From(StartDocked).CallDeferred();
        if (Gameplay.Tutorial.Briefing.Requested || OS.GetCmdlineUserArgs().Contains("--tutorial")) Callable.From(StartBriefing).CallDeferred();
        if (OS.GetCmdlineUserArgs().Contains("--briefing-test")) AddChild(new BriefingProbe { Name = "BriefingProbe" });
        if (OS.GetCmdlineUserArgs().FirstOrDefault(x => x.StartsWith("--stand=")) is { } stand)
            Callable.From(() => Stand(stand["--stand=".Length..])).CallDeferred();
        // First-person body views (TD-082): --look=yaw,pitch (deg), --walk[=fraction of walk speed], --crouch, --reach (hold interact),
        // --extinguisher (take it off the wall), --body-cam=bearing[,distance,height] (a camera out at that bearing looking back at the body), --no-help (dismiss the controls card), --wrist (raise the wrist display),
        // --suit-dummy=x,y,z[,stance[,height m[,suit id or npc]]] (a stand-alone SuitBody on the player's grid, facing +Z;
        // stance 0 stand, 1 crouch, 2 seated, 3 float, 4 lie; repeatable), --suit=id (wear that suit, owned for the run).
        var args = OS.GetCmdlineUserArgs();
        if (args.FirstOrDefault(x => x.StartsWith("--look=")) is { } look) GetTree().CreateTimer(0.6).Timeout += () => Look(look["--look=".Length..]); // after any start-up placement
        if (args.FirstOrDefault(x => x == "--walk" || x.StartsWith("--walk=")) is { } walk)
            GetNode<Gameplay.Player.PlayerCharacter>("Player").DebugMove = new Vector2(0f, -(walk.Contains('=') ? float.Parse(walk[7..], System.Globalization.CultureInfo.InvariantCulture) : 0.5f));
        foreach (var dummy in args.Where(x => x.StartsWith("--suit-dummy="))) Callable.From(() => SuitDummy(dummy["--suit-dummy=".Length..])).CallDeferred();
        if (args.Contains("--wrist")) GetTree().CreateTimer(0.5).Timeout += () => GetNode<Presentation.Diegetic.WristDevice>("Wrist").Raise(true);
        if (args.Contains("--wrist")) GetTree().CreateTimer(2.5).Timeout += () =>
        {
            // How squarely the wrist display faces the eyes (0° = straight at them).
            var player = GetNode<Gameplay.Player.PlayerCharacter>("Player");
            var mount = player.Body!.Body.WristMount.GlobalTransform;
            var toEye = (player.Eyes.GlobalPosition - mount.Origin).Normalized();
            GD.Print($"[wrist] display normal to eyes {Mathf.RadToDeg(mount.Basis.Y.Normalized().AngleTo(toEye)):F0}°, {player.Eyes.GlobalPosition.DistanceTo(mount.Origin):F2} m away");
        };
        if (args.FirstOrDefault(x => x.StartsWith("--suit=")) is { } wear) Callable.From(() =>
        {
            var player = GetNode<Gameplay.Player.PlayerCharacter>("Player");
            var id = wear["--suit=".Length..];
            if (!player.Profile.OwnedSuits.Contains(id)) player.Profile.OwnedSuits.Add(id);
            player.Wear(id);
        }).CallDeferred();
        if (args.Contains("--crouch")) GetNode<Gameplay.Player.PlayerCharacter>("Player").Crouching = true;
        if (args.Contains("--reach")) GetTree().CreateTimer(1.0).Timeout += () => Input.ActionPress("interact");
        if (args.Contains("--extinguisher")) Callable.From(() => GetNode<Gameplay.Player.PlayerCharacter>("Player").OwnShip
            .GetNode<Gameplay.Interaction.ExtinguisherStation>("ExtinguisherStation").Interact(GetNode<Gameplay.Player.PlayerCharacter>("Player"))).CallDeferred();
        if (args.FirstOrDefault(x => x.StartsWith("--body-cam=")) is { } bodyCam)
            GetTree().CreateTimer(0.5).Timeout += () => BodyCam(bodyCam["--body-cam=".Length..]);
        if (OS.GetCmdlineUserArgs().FirstOrDefault(x => x.StartsWith("--view-body=")) is { } view)
            Callable.From(() => ViewBody(view["--view-body=".Length..])).CallDeferred();
    }

    /// <summary>Diagnostics: saves what each cockpit display shows to user://mfd_*.png (needs a rendering run).</summary>
    void DumpMfds()
    {
        var view = ProjectSettings.GlobalizePath("user://mfd_view.png");
        if (GetViewport().GetTexture().GetImage().SavePng(view) == Error.Ok) GD.Print($"View snapshot: {view}");
        foreach (var node in GetTree().GetNodesInGroup(Presentation.Cockpit.CockpitMfd.Group))
        {
            var mfd = (Presentation.Cockpit.CockpitMfd)node;
            var path = ProjectSettings.GlobalizePath($"user://mfd_{mfd.GetParent().Name}_{mfd.Name}.png");
            if (mfd.Snapshot().SavePng(path) == Error.Ok) GD.Print($"MFD snapshot: {path}");
            if (GetViewport().GetCamera3D() is { } camera && !camera.IsPositionBehind(mfd.GlobalPosition))
                GD.Print($"  {mfd.Name} on screen at {camera.UnprojectPosition(mfd.GlobalPosition)} of {GetViewport().GetVisibleRect().Size}");

        }
    }

    /// <summary>Diagnostics: a zoomed camera on one star-system body (check planet looks with --dump-mfd).</summary>
    void ViewBody(string id)
    {
        var system = GetNode<World.Universe.StarSystemView>("StarSystem");
        var at = system.System.PositionOf(id, system.TimeS);
        var eye = World.Universe.WorldOrigin.Offset;
        var to = new Vector3((float)(at.X - eye.X), (float)(at.Y - eye.Y), (float)(at.Z - eye.Z));
        double distance = at.DistanceTo(eye);
        float fovDeg = (float)(4.0 * Math.Max(system.System.Body(id)!.RadiusM / distance, Math.Tan(system.MinApparentDeg * Math.PI / 180)) * 180 / Math.PI);
        var camera = new Camera3D { Fov = fovDeg, Far = 250_000f };
        AddChild(camera);
        camera.LookAtFromPosition(Vector3.Up * 30f, Vector3.Up * 30f + to.Normalized(), Mathf.Abs(to.Normalized().Y) > 0.99f ? Vector3.Right : Vector3.Up);
        camera.MakeCurrent();
    }

    /// <summary>The one-time briefing (TD-089): wake in Highport's infirmary, the ship on its pad, the medic on the way.</summary>
    void StartBriefing()
    {
        Gameplay.Tutorial.Briefing.Requested = false;
        StartDocked();
        var player = GetNode<Gameplay.Player.PlayerCharacter>("Player");
        var spot = GetNode<Node3D>("VeyraHighport/Highport/Hull/Concourse/BriefingSpot");
        player.MoveToGrid(player.Interior, spot.Position, Vector3.Right); // facing the briefer, 2 m east
        AddChild(new Gameplay.Tutorial.Briefing { Name = "Briefing" });
    }

    void Look(string yawPitch)
    {
        var v = yawPitch.Split(',').Select(p => Mathf.DegToRad(float.Parse(p, System.Globalization.CultureInfo.InvariantCulture))).ToArray();
        GetNode<Gameplay.Player.PlayerCharacter>("Player").SetLook(v[0], v.Length > 1 ? v[1] : 0f);
    }

    /// <summary>Diagnostics: a SuitBody with no player behind it (how station NPCs spawn one), looking around on the spot.</summary>
    void SuitDummy(string spec)
    {
        var parts = spec.Split(',');
        var v = parts.Take(5).Select(p => float.Parse(p, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
        var grid = GetNode<Gameplay.Player.PlayerCharacter>("Player").Interior;
        var who = new Simulation.Crew.CharacterProfile { HeightM = v.Length > 4 ? v[4] : 1.78f };
        string suit = parts.Length > 5 ? parts[5] : Simulation.Crew.SuitCatalog.StarterSuit;
        var body = suit == "npc"
            ? Gameplay.Player.SuitBody.ForNpc(new Gameplay.Characters.BodyLook(who.HeightM, new Color(0.25f, 0.33f, 0.45f)))
            : new Gameplay.Player.SuitBody(Gameplay.Player.SuitLibrary.Get(suit), who);
        body.Name = "SuitDummy";
        body.Position = new Vector3(v[0], v[1], v[2]);
        body.Rotation = new Vector3(0f, Mathf.Pi, 0f);
        body.Pose = v.Length > 3 ? (Gameplay.Player.SuitBody.Stance)(int)v[3] : Gameplay.Player.SuitBody.Stance.Stand;
        grid.Host.AddChild(body);
        float t = 0f;
        GetTree().ProcessFrame += () =>
        {
            if (!IsInstanceValid(body)) return;
            float dt = (float)GetProcessDeltaTime();
            t += dt;
            body.Pitch = -0.3f + 0.15f * MathF.Sin(t);
            body.Animate(dt, Vector3.Zero);
        };
    }

    /// <summary>Diagnostics: a third-person camera on the player's own body (it sees the first-person layer too), following it.</summary>
    void BodyCam(string spec)
    {
        // bearing (deg from the body's front), distance (m), camera height (m above the feet)
        var v = spec.Split(',').Select(p => float.Parse(p, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
        float bearingDeg = v[0], distance = v.Length > 1 ? v[1] : 2.2f, height = v.Length > 2 ? v[2] : 1.3f;
        var player = GetNode<Gameplay.Player.PlayerCharacter>("Player");
        var camera = new Camera3D { Fov = 60f, Near = 0.05f, CullMask = uint.MaxValue };
        AddChild(camera);
        camera.MakeCurrent();
        GetTree().ProcessFrame += () =>
        {
            if (!IsInstanceValid(camera) || player.Body?.Body is not { } body) return;
            var feet = body.GlobalTransform;
            var at = feet * new Vector3(0f, 1.0f, 0f);
            var from = feet * (new Basis(Vector3.Up, Mathf.DegToRad(bearingDeg)) * new Vector3(0f, height, -distance));
            camera.LookAtFromPosition(from, at, feet.Basis.Y);
        };
    }

    /// <summary>Start docked at Veyra Highport, standing on the hangar deck.</summary>
    void StartDocked()
    {
        var player = GetNode<Gameplay.Player.PlayerCharacter>("Player");
        var ship = player.OwnShip;
        var station = GetNode<World.Stations.OrbitalAnchor>("VeyraHighport");
        var port = station.GetNode<Gameplay.Ships.DockingPort>("Highport/DockingPort");
        GetNode<World.Universe.WorldOrigin>("WorldOrigin").Recenter(station.UniversePos);
        station.Call("_PhysicsProcess", 0.0);
        ship.GlobalTransform = port.GlobalTransform;
        ship.LinearVelocity = port.StationVelocity;
        port.Toggle(ship);
        port.Disembark(player);
        if (OS.GetCmdlineUserArgs().Contains("--trade")) station.GetNode<Gameplay.Interaction.TradeTerminal>("Highport/TradeTerminal").Interact(player);
    }

    /// <summary>Diagnostics: stand at a point (x,y,z, grid-local) on the grid the player is on, facing -Z.</summary>
    void Stand(string xyz)
    {
        var v = xyz.Split(',').Select(p => float.Parse(p, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
        var player = GetNode<Gameplay.Player.PlayerCharacter>("Player");
        player.MoveToGrid(player.Interior, new Vector3(v[0], v[1], v[2]), v.Length > 3 ? Vector3.Forward.Rotated(Vector3.Up, Mathf.DegToRad(v[3])) : Vector3.Forward); // optional yaw°
    }

    void StartEva()
    {
        var player = GetNode<Gameplay.Player.PlayerCharacter>("Player");
        player.PlaceOutside(player.OwnShip.GetNode<Gameplay.Interaction.Airlock>("DorsalHatch")); // start-up placement
    }

    void OpenBreach()
    {
        var state = GetNode<Gameplay.Player.PlayerCharacter>("Player").OwnShip.State;
        state.ApplyDamage(state.ShieldCharge);
        state.ApplyHit(new System.Numerics.Vector3(-1.6f, 0.2f, 0.5f), 150f); // port cabin wall, beside the spawn point
    }

    /// <summary>Debug: set the shield generator under the cabin deck alight (try the extinguisher, or vent the cabin).</summary>
    void StartFire()
    {
        var state = GetNode<Gameplay.Player.PlayerCharacter>("Player").OwnShip.State;
        state.Fires?.Ignite(state.Components.First(c => c.Slot == "shield"), intensity: 0.6f);
    }

    void SitPlayer()
    {
        var player = GetNode<Gameplay.Player.PlayerCharacter>("Player");
        player.OwnShip.GetNode<Gameplay.Interaction.PilotSeat>("PilotSeat").Interact(player);
    }
}
