using System;
using System.Collections.Generic;
using ByteNOVA.Gameplay.Player;
using ByteNOVA.Simulation.Ships;
using ByteNOVA.Simulation.Universe;
using ByteNOVA.World.Universe;
using Godot;

namespace ByteNOVA.Gameplay.Ships;

/// <summary>
/// The pilot's navigation: pick a destination in the star system (N), engage the long-range drive toward it (J; J again
/// drops out). Destinations are each body (approached on our side at three radii plus 20 km) and the belt field where
/// the session began. The ship is carried by moving the floating origin, so local physics never sees the speed.
/// </summary>
public partial class NavigationComputer : Node
{
    [Export] public ShipController Ship { get; set; } = null!;
    [Export] public PlayerShipInput PilotInput { get; set; } = null!;
    [Export] public StarSystemView System { get; set; } = null!;
    [Export] public WorldOrigin Origin { get; set; } = null!;

    public readonly record struct Destination(string Name, string? BodyId, UniversePosition Fixed, World.Stations.OrbitalAnchor? Station = null);

    readonly List<Destination> _destinations = new();
    public IReadOnlyList<Destination> Destinations => _destinations;
    public int Selected { get; private set; }
    public Destination Target => _destinations[Selected];

    public override void _Ready()
    {
        _destinations.Add(new Destination("Kessin belt field", null, System.System.StartPosition));
        foreach (var body in System.System.Bodies) _destinations.Add(new Destination(body.Name, body.Id, default));
        foreach (var node in GetTree().GetNodesInGroup(World.Stations.OrbitalAnchor.Group))
            if (node is World.Stations.OrbitalAnchor station) _destinations.Add(new Destination(station.DisplayName, null, default, station));
        // shortcut: the nav screen is placed from code (left of the centre display, on the console face) because the ship
        // scene has detail work in progress; move it into Kestrel.tscn as a CockpitMfd with Page = Nav when that lands.
        Ship.CallDeferred(Node.MethodName.AddChild, new Presentation.Cockpit.CockpitMfd
        {
            Name = "MfdNav",
            Ship = Ship,
            Nav = this,
            Page = Presentation.Cockpit.CockpitMfd.PageKind.Nav,
            SizeM = new Vector2(0.4f, 0.32f),
            Position = new Vector3(-0.47f, -0.36f, -5.3f),
            Rotation = new Vector3(-0.35f, 0.25f, 0f),
        });
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (!PilotInput.Active) return;
        if (e.IsActionPressed("nav_next")) SelectNext();
        else if (e.IsActionPressed("drive_toggle")) Toggle();
    }

    /// <summary>Next destination (not while the drive is running).</summary>
    public void SelectNext()
    {
        if (Ship.State.Drive?.State is null or LongRangeDrive.DriveState.Idle) Selected = (Selected + 1) % _destinations.Count;
    }

    public bool Toggle()
    {
        if (Ship.State.Drive is not { } drive) return false;
        if (drive.State != LongRangeDrive.DriveState.Idle) { drive.Disengage(); return true; }
        return drive.Engage(DistanceM);
    }

    public UniversePosition Here => WorldOrigin.ToUniverse(Ship.GlobalPosition);

    /// <summary>Where the drive stops for the selected destination, right now (bodies move).</summary>
    public UniversePosition AimPoint
    {
        get
        {
            var t = Target;
            if (t.Station is { } station)
            {
                // Stop 3 km out on our side, in front of the hangar to fly in by hand.
                var at = station.UniversePos;
                var from = Here;
                double sx = from.X - at.X, sy = from.Y - at.Y, sz = from.Z - at.Z, sd = Math.Sqrt(sx * sx + sy * sy + sz * sz);
                return sd < 1 ? at : at + UniversePosition.Scale(new UniversePosition(sx, sy, sz), 3000 / sd);
            }
            if (t.BodyId == null) return t.Fixed;
            var body = System.System.Body(t.BodyId);
            var center = System.System.PositionOf(t.BodyId, System.TimeS);
            var here = Here;
            double dx = here.X - center.X, dy = here.Y - center.Y, dz = here.Z - center.Z;
            double d = Math.Sqrt(dx * dx + dy * dy + dz * dz);
            double standoff = body.RadiusM * 3 + 20_000;
            return d < 1 ? center + new UniversePosition(standoff, 0, 0)
                         : center + UniversePosition.Scale(new UniversePosition(dx, dy, dz), standoff / d);
        }
    }

    public double DistanceM => Here.DistanceTo(AimPoint);

    public override void _PhysicsProcess(double delta)
    {
        if (Ship.State.Drive is not { } drive || drive.State == LongRangeDrive.DriveState.Idle) return;
        if (Ship.State.Destroyed) { drive.Disengage(); return; }
        var aim = AimPoint;
        var here = Here;
        double remaining = here.DistanceTo(aim);
        double step = drive.Step((float)delta, remaining);
        if (drive.State == LongRangeDrive.DriveState.Idle && step > 0) // arrived matched to the destination (a station's orbit, a body's frame)
            Ship.LinearVelocity = Target.Station?.RelativeVelocity ?? Vector3.Zero;
        if (step <= 0 || remaining <= 0) return;
        double f = step / remaining;
        var by = new Vector3((float)((aim.X - here.X) * f), (float)((aim.Y - here.Y) * f), (float)((aim.Z - here.Z) * f));
        Ship.GlobalPosition += by;
        Origin.ShiftBy(by); // the ship lands back near the engine origin; the universe moved past it
    }
}
