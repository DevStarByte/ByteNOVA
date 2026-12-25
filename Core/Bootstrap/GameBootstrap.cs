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
            Input.MouseMode = Input.MouseModeEnum.Captured;
            if (OS.GetCmdlineUserArgs().Contains("--dump-mfd")) GetTree().CreateTimer(8.0).Timeout += DumpMfds;
            return;
        }
        if (OS.GetCmdlineUserArgs().Contains("--smoke-test"))
        {
            AddChild(new FlightSmokeTest());
            return;
        }
        if (OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--autoplay")) is { } autoplay)
        {
            float seconds = autoplay.Contains('=') && float.TryParse(autoplay[(autoplay.IndexOf('=') + 1)..], System.Globalization.CultureInfo.InvariantCulture, out var s) ? s : 180f;
            AddChild(new AutoplayReport { DurationS = seconds });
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
        float fovDeg = (float)(4.0 * Math.Max(system.System.Body(id).RadiusM / distance, Math.Tan(system.MinApparentDeg * Math.PI / 180)) * 180 / Math.PI);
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

    /// <summary>Start docked at Veyra Highport, standing on the hangar deck.</summary>
    void StartDocked()
    {
        var player = GetNode<Gameplay.Player.PlayerCharacter>("Player");
        var ship = player.OwnShip;
        var station = GetNode<World.Stations.OrbitalAnchor>("VeyraHighport");
        var port = station.GetNode<Gameplay.Ships.DockingPort>("Highport/DockingPort");
        GetNode<World.Universe.WorldOrigin>("WorldOrigin").Recenter(station.UniversePos); // the belt and its pirates get parked
        station.Call("_PhysicsProcess", 0.0); // place the station now
        ship.GlobalTransform = port.GlobalTransform;
        ship.LinearVelocity = port.StationVelocity; // already moving with the station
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
        player.OwnShip.GetNode<Gameplay.Interaction.Airlock>("DorsalHatch").Interact(player);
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
