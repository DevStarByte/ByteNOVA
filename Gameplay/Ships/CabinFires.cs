using System.Collections.Generic;
using System.Linq;
using ByteNOVA.Gameplay.Interaction;
using ByteNOVA.Simulation.Ships;
using Godot;

namespace ByteNOVA.Gameplay.Ships;

/// <summary>Keeps one <see cref="FirePoint"/> in the cabin for every fire burning aboard.</summary>
public partial class CabinFires : Node3D
{
    [Export] public ShipController Ship { get; set; } = null!;
    [Export] public ExtinguisherStation? Extinguisher { get; set; }

    readonly Dictionary<ShipFire, FirePoint> _points = new();
    ShipFires? _fires;

    public IReadOnlyCollection<FirePoint> Points => _points.Values;

    // On the physics tick, with the simulation that starts fires: a point exists the tick its fire does, however many
    // ticks a rendered frame takes (at a raised time scale several do).
    public override void _PhysicsProcess(double delta)
    {
        var fires = Ship.State?.Fires;
        if (fires != _fires) // ship state replaced (respawn, load): start over
        {
            foreach (var p in _points.Values) p.QueueFree();
            _points.Clear();
            _fires = fires;
        }
        if (fires == null) return;
        foreach (var gone in _points.Keys.Where(f => !fires.Fires.Contains(f)).ToList())
        {
            _points[gone].QueueFree();
            _points.Remove(gone);
        }
        foreach (var fire in fires.Fires)
        {
            if (_points.ContainsKey(fire)) continue;
            var point = new FirePoint { Ship = Ship, Fire = fire, Extinguisher = Extinguisher, Position = new Vector3(fire.LocalPoint.X, fire.LocalPoint.Y, fire.LocalPoint.Z) };
            AddChild(point);
            _points[fire] = point;
        }
    }
}
