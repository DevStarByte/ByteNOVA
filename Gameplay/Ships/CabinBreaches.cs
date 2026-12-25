using System.Collections.Generic;
using System.Linq;
using ByteNOVA.Gameplay.Interaction;
using ByteNOVA.Simulation.Ships;
using Godot;

namespace ByteNOVA.Gameplay.Ships;

/// <summary>Keeps one <see cref="BreachPatch"/> in the cabin for every open breach in the ship's atmosphere.</summary>
public partial class CabinBreaches : Node3D
{
    [Export] public ShipController Ship { get; set; } = null!;

    readonly Dictionary<Breach, BreachPatch> _patches = new();
    CabinAtmosphere? _atmosphere;

    public IReadOnlyCollection<BreachPatch> Patches => _patches.Values;

    // On the physics tick, with the simulation that opens breaches (see CabinFires).
    public override void _PhysicsProcess(double delta)
    {
        var atmosphere = Ship.State?.Atmosphere;
        if (atmosphere != _atmosphere) // ship state replaced (respawn, load): start over
        {
            foreach (var patch in _patches.Values) patch.QueueFree();
            _patches.Clear();
            _atmosphere = atmosphere;
        }
        if (atmosphere == null) return;

        foreach (var gone in _patches.Keys.Where(b => !atmosphere.Breaches.Contains(b)).ToList())
        {
            _patches[gone].QueueFree();
            _patches.Remove(gone);
        }
        foreach (var breach in atmosphere.Breaches)
        {
            if (_patches.ContainsKey(breach)) continue;
            var patch = new BreachPatch { Ship = Ship, Breach = breach, Position = new Vector3(breach.LocalPoint.X, breach.LocalPoint.Y, breach.LocalPoint.Z) };
            AddChild(patch);
            _patches[breach] = patch;
        }
    }
}
