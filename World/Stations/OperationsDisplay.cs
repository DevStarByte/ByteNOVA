using ByteNOVA.Gameplay.Ships;
using Godot;

namespace ByteNOVA.World.Stations;

/// <summary>Wall screen in a station's operations room: name, pad status, where the station is. Read-only, 2 Hz.</summary>
public partial class OperationsDisplay : Label3D
{
    [Export] public DockingPort Port { get; set; } = null!;
    double _since = 1;

    public override void _Process(double delta)
    {
        _since += delta;
        if (_since < 0.5) return;
        _since = 0;
        // The station scene sits under its OrbitalAnchor.
        if (Owner?.GetParent() is not OrbitalAnchor anchor) return;
        var body = anchor.System.System.Body(anchor.Body);
        double altitude = anchor.OffsetM.Length() - body.RadiusM;
        string pad = Port.Docked is { } ship ? $"{ship.State.Definition.Model.ToUpperInvariant()}  CLAMPED" : "EMPTY";
        int minutes = (int)(anchor.System.TimeS / 60);
        Text = $"{anchor.DisplayName.ToUpperInvariant()}  OPERATIONS\n" +
               $"PAD 1      {pad}\n" +
               $"STATION    {altitude / 1000:N0} km above {body.Name.ToUpperInvariant()}\n" +
               $"CLOCK      T+{minutes / 60:D2}:{minutes % 60:D2}";
    }
}
