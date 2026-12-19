using System.Linq;
using ByteNOVA.Core.Diagnostics;
using Godot;

namespace ByteNOVA.Core.Bootstrap;

/// <summary>Root of the main scene: registers input before any child reads it, then starts the session.</summary>
public partial class GameBootstrap : Node3D
{
    public override void _EnterTree() => InputBindings.Register();

    public override void _Ready()
    {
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
        if (OS.GetCmdlineUserArgs().Contains("--eva")) Callable.From(StartEva).CallDeferred();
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

    void StartEva()
    {
        var player = GetNode<Gameplay.Player.PlayerCharacter>("Player");
        player.Interior.Ship.GetNode<Gameplay.Interaction.Airlock>("DorsalHatch").Interact(player);
    }

    void OpenBreach()
    {
        var state = GetNode<Gameplay.Player.PlayerCharacter>("Player").Interior.Ship.State;
        state.ApplyDamage(state.ShieldCharge);
        state.ApplyHit(new System.Numerics.Vector3(-1.6f, 0.2f, 0.5f), 150f); // port cabin wall, beside the spawn point
    }

    void SitPlayer()
    {
        var player = GetNode<Gameplay.Player.PlayerCharacter>("Player");
        player.Interior.Ship.GetNode<Gameplay.Interaction.PilotSeat>("PilotSeat").Interact(player);
    }
}
