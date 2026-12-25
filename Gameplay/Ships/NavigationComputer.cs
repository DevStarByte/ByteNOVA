using System;
using System.Collections.Generic;
using System.Linq;
using ByteNOVA.Gameplay.Player;
using ByteNOVA.Simulation.Ships;
using ByteNOVA.Simulation.Universe;
using ByteNOVA.World.Universe;
using Godot;

namespace ByteNOVA.Gameplay.Ships;

/// <summary>
/// The pilot's navigation: pick a destination in the star system (N), engage the long-range drive toward it (J; J again
/// drops out). Destinations are each body (approached on our side at three radii plus 20 km), the belt field where
/// the session began, and the nearest generated belt fields (TD-084; the drive stops 2 km short of the field's edge). The ship is carried by moving the floating origin, so local physics never sees the speed.
/// </summary>
public partial class NavigationComputer : Node
{
    [Export] public ShipController Ship { get; set; } = null!;
    [Export] public PlayerShipInput PilotInput { get; set; } = null!;
    [Export] public StarSystemView System { get; set; } = null!;
    [Export] public WorldOrigin Origin { get; set; } = null!;

    /// <param name="StandoffM">For a fixed point: stop this far short of it, on our side (an asteroid field's edge).</param>
    public readonly record struct Destination(string Name, string? BodyId, UniversePosition Fixed, World.Stations.OrbitalAnchor? Station = null, double StandoffM = 0);

    /// <summary>How many of the nearest generated fields the list offers, and how far it looks for them.</summary>
    const int NearbyFields = 3;
    const double FieldSearchM = 300_000;
    int _fixedCount;
    double _fieldsAt = double.NegativeInfinity;

    readonly List<Destination> _destinations = new();
    public IReadOnlyList<Destination> Destinations => _destinations;
    public int Selected { get; private set; }
    public Destination Target => _destinations[Selected];

    public const string Group = "navigation_computer";

    public override void _EnterTree() => AddToGroup(Group);

    public override void _Ready()
    {
        _destinations.Add(new Destination("Kessin belt field", null, System.System.StartPosition));
        foreach (var body in System.System.Bodies) _destinations.Add(new Destination(body.Name, body.Id, default));
        foreach (var node in GetTree().GetNodesInGroup(World.Stations.OrbitalAnchor.Group))
            if (node is World.Stations.OrbitalAnchor station) _destinations.Add(new Destination(station.DisplayName, null, default, station));
        _fixedCount = _destinations.Count;
        // The nav screen is placed from code (left of the centre display) because it needs this scene-level computer.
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
        if (PilotInput.Controls.IsLocal) Press(a => e.IsActionPressed(a));
    }

    /// <summary>A key went down (tells which action).</summary>
    public void Press(Func<string, bool> pressed)
    {
        if (!PilotInput.Allows(Simulation.Ships.StationControl.Nav)) return; // pilot or co-pilot
        if (pressed("nav_next")) SelectNext();
        else if (pressed("drive_toggle")) Toggle();
    }

    /// <summary>Next destination (not while the drive is running).</summary>
    public void SelectNext()
    {
        if (Ship.State.Drive?.State is null or LongRangeDrive.DriveState.Idle) Selected = (Selected + 1) % _destinations.Count;
    }

    /// <summary>A co-op client's screens show the destination the host has (TD-092).</summary>
    public void Show(string name)
    {
        if (name == Target.Name || name == "") return;
        if (!_destinations.Any(d => d.Name == name)) RefreshNearbyFields();
        if (_destinations.FindIndex(d => d.Name == name) is >= 0 and var i) Selected = i;
    }

    public bool Toggle()
    {
        if (Ship.State.Drive is not { } drive) return false;
        if (drive.State != LongRangeDrive.DriveState.Idle) { drive.Disengage(); return true; }
        return Ship.State.EngageDrive(DistanceM);
    }

    public UniversePosition Here => WorldOrigin.ToUniverse(Ship);

    /// <summary>Where the drive stops for the selected destination, right now (bodies move).</summary>
    public UniversePosition AimPoint => AimPointFor(Target);

    /// <summary>Half-angle around the nose in which Nav mode picks the destination you point at.</summary>
    public const float AimConeDeg = 8f;

    /// <summary>Where the drive would stop for a destination, right now (bodies move).</summary>
    public UniversePosition AimPointFor(Destination t)
    {
        // A station: stop 3 km out on our side, in front of the hangar to fly in by hand.
        // A planet surface site: stop 600 m above the pad, matched to the planet's frame; fly down and land (K).
        if (t.Station is { } station)
        {
            var up = station.SurfaceUp;
            return station.OnSurface
                ? station.UniversePos + UniversePosition.Scale(new UniversePosition(up.X, up.Y, up.Z), 600)
                : ShortOf(station.UniversePos, 3000);
        }
        if (t.BodyId == null) return ShortOf(t.Fixed, t.StandoffM);
        var center = System.System.PositionOf(t.BodyId, System.TimeS);
        var here = Here;
        double dx = here.X - center.X, dy = here.Y - center.Y, dz = here.Z - center.Z;
        double d = Math.Sqrt(dx * dx + dy * dy + dz * dz);
        if (d < 1) return center + new UniversePosition(20_000, 0, 0);
        var def = System.System.Body(t.BodyId);
        double standoff = def == null ? 20_000 : def.RadiusM * 3 + 20_000;
        return center + UniversePosition.Scale(new UniversePosition(dx, dy, dz), standoff / d);
    }

    UniversePosition ShortOf(UniversePosition at, double standoffM)
    {
        var from = Here;
        double sx = from.X - at.X, sy = from.Y - at.Y, sz = from.Z - at.Z, sd = Math.Sqrt(sx * sx + sy * sy + sz * sz);
        return sd < 1 || standoffM <= 0 ? at : at + UniversePosition.Scale(new UniversePosition(sx, sy, sz), Math.Min(standoffM, sd) / sd);
    }

    public double DistanceM => Here.DistanceTo(AimPoint);

    /// <summary>
    /// Offers the generated belt fields nearest the ship (every few seconds, only while the drive is idle so the
    /// target holds still); the selection stays on the same destination.
    /// </summary>
    void RefreshNearbyFields()
    {
        if (GetTree().GetFirstNodeInGroup(SectorStreamer.GroupName) is not SectorStreamer sectors) return;
        var here = Here;
        string picked = Target.Name;
        _destinations.RemoveRange(_fixedCount, _destinations.Count - _fixedCount);
        foreach (var f in sectors.Map.FieldsNear(here, FieldSearchM).Where(f => f.Id.Contains('.')).OrderBy(f => f.Center.DistanceTo(here)).Take(NearbyFields))
            _destinations.Add(new Destination($"Belt field {f.Seed % 10000:D4}", null, f.Center, null, f.BoundM + 2000));
        Selected = Math.Max(0, _destinations.FindIndex(d => d.Name == picked));
    }

    /// <summary>Unit direction from the ship to a destination's stop point (zero if there).</summary>
    public Vector3 DirectionTo(Destination t)
    {
        var aim = AimPointFor(t);
        var here = Here;
        double dx = aim.X - here.X, dy = aim.Y - here.Y, dz = aim.Z - here.Z, d = Math.Sqrt(dx * dx + dy * dy + dz * dz);
        return d < 1 ? Vector3.Zero : new Vector3((float)(dx / d), (float)(dy / d), (float)(dz / d));
    }

    /// <summary>Nav mode: selects the destination nearest the nose, if one lies within <see cref="AimConeDeg"/>.</summary>
    void SelectByAim()
    {
        var forward = -Ship.GlobalBasis.Z;
        float best = Mathf.Cos(Mathf.DegToRad(AimConeDeg));
        for (int i = 0; i < _destinations.Count; i++)
        {
            float dot = forward.Dot(DirectionTo(_destinations[i]));
            if (dot > best) (best, Selected) = (dot, i);
        }
    }

    public override void _PhysicsProcess(double delta)
    {
        if (Ship.State.Drive is not { } drive) return;
        if (drive.State == LongRangeDrive.DriveState.Idle)
        {
            if (System.TimeS - _fieldsAt >= 2) { _fieldsAt = System.TimeS; RefreshNearbyFields(); }
            if (Ship.State.Mode == ShipMode.Nav && PilotInput.Allows(Simulation.Ships.StationControl.Flight)) SelectByAim(); // the pilot picks by nose aim
            return;
        }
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
        Bubbles.Current?.Arrange(); // others near us stay where they are: a cruising ship gets its own space first (TD-092)
        Ship.GlobalPosition += by;
        Origin.ShiftBy(by, WorldOrigin.Of(Ship)); // the ship lands back near the engine origin; the universe moved past it
    }
}
