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
        Input.MouseMode = Input.MouseModeEnum.Captured;
    }
}
