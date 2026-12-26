using System.Linq;
using System;
using ByteNOVA.Gameplay.Player;
using ByteNOVA.Gameplay.Ships;
using ByteNOVA.Presentation.Cockpit;
using Godot;

namespace ByteNOVA.Presentation.Diegetic;

/// <summary>
/// The cockpit's head-up display (TD-089): a combiner glass above the console in front of the pilot's eyes. Markers are
/// drawn where the line from the eye to what they mark crosses the glass (boresight, flight path and retrograde, the
/// nav destination), so they sit over the world from wherever the pilot's head is; off the glass, they're not shown.
/// Along its edges: assist, speed and frame, ship mode, drive, dock and rock status, and the virtual stick.
/// Lit only while the player sits in this ship's seat.
/// </summary>
public partial class CanopyHud : Node3D
{
    [Export] public ShipController Ship { get; set; } = null!;
    [Export] public Vector2 SizeM { get; set; } = new(0.36f, 0.25f);

    /// <summary>The manufacturer's display colour; warnings stay amber and red in every ship.</summary>
    [Export] public Color Tint { get; set; } = WorldScreen.Primary;
    [Export] public Color Bezel { get; set; } = new(0.08f, 0.085f, 0.09f);

    Color Dim => new(Tint, WorldScreen.Dim.A);
    WorldScreen _glass = null!;
    Node? _scene;
    T? Main<T>(string name) where T : class => _scene?.GetNodeOrNull(name) as T;
    PlayerCharacter? Player => Main<PlayerCharacter>("Player");

    public WorldScreen Glass => _glass;

    public override void _Ready()
    {
        _glass = new WorldScreen { Name = "Combiner", Glass = true, SizeM = SizeM, Resolution = new Vector2I(720, 500), RefreshS = 0f, ActiveDistanceM = 3f, Paint = Draw };
        AddChild(_glass);
        AddChild(new MeshInstance3D // the combiner's frame on its stalk
        {
            Mesh = new BoxMesh { Size = new Vector3(SizeM.X + 0.03f, 0.015f, 0.03f) },
            Position = new Vector3(0f, -SizeM.Y / 2f - 0.008f, 0f),
            MaterialOverride = new StandardMaterial3D { AlbedoColor = Bezel, Roughness = 0.6f },
        });
    }

    public override void _Process(double delta)
    {
        _scene ??= GetTree().CurrentScene;
        _glass.Visible = Player is { State: PlayerCharacter.Mode.Seated } p && p.OwnShip == Ship;
    }

    void Draw(MfdCanvas c)
    {
        if (Player is not { } player || Ship.State is not { } state) return;
        var eye = player.Eyes.GlobalPosition;
        Vector2? At(Vector3 world) => _glass.Project(eye, world);
        var size = new Vector2(_glass.Resolution.X, _glass.Resolution.Y);
        var P = Tint;
        var W = WorldScreen.Warn;
        var t = Ship.GetGlobalTransformInterpolated();

        if (At(t.Origin - t.Basis.Z * 5000f) is { } nose)
        {
            c.DrawLine(nose + new Vector2(-16, 0), nose + new Vector2(-6, 0), P, 2f);
            c.DrawLine(nose + new Vector2(6, 0), nose + new Vector2(16, 0), P, 2f);
            c.DrawLine(nose + new Vector2(0, 6), nose + new Vector2(0, 14), P, 2f);
            if (Main<PlayerShipInput>("PlayerInput") is { } input) // the virtual stick around the boresight
            {
                const float radius = 60f;
                c.DrawArc(nose, radius, 0f, MathF.Tau, 64, Dim, 1.5f);
                c.DrawCircle(nose + new Vector2(input.VirtualStick.X, -input.VirtualStick.Y) * radius, 4f, P);
            }
        }
        var velocity = Ship.LinearVelocity - Ship.ReferenceVelocity;
        float speed = velocity.Length();
        if (speed > 0.5f)
        {
            var dir = velocity / speed;
            if (At(t.Origin + dir * 5000f) is { } pro)
            {
                c.DrawArc(pro, 10f, 0f, MathF.Tau, 24, P, 2f);
                c.DrawLine(pro + new Vector2(0, -10), pro + new Vector2(0, -18), P, 2f);
                c.DrawLine(pro + new Vector2(10, 0), pro + new Vector2(18, 0), P, 2f);
                c.DrawLine(pro + new Vector2(-10, 0), pro + new Vector2(-18, 0), P, 2f);
            }
            if (At(t.Origin - dir * 5000f) is { } retro)
            {
                c.DrawArc(retro, 10f, 0f, MathF.Tau, 24, W, 2f);
                c.DrawLine(retro + new Vector2(-7, -7), retro + new Vector2(7, 7), W, 2f);
                c.DrawLine(retro + new Vector2(-7, 7), retro + new Vector2(7, -7), W, 2f);
            }
        }
        var nav = Main<NavigationComputer>("NavigationComputer");
        if (nav != null)
        {
            if (state.Mode == Simulation.Ships.ShipMode.Nav)
                for (int i = 0; i < nav.Destinations.Count; i++)
                {
                    if (i == nav.Selected) continue;
                    var d = nav.DirectionTo(nav.Destinations[i]);
                    if (d == Vector3.Zero || At(eye + d * 10_000f) is not { } q) continue;
                    c.DrawArc(q, 8f, 0f, MathF.Tau, 16, Dim, 1f);
                    WorldScreen.Text(c, q + new Vector2(12f, 5f), nav.Destinations[i].Name.ToUpperInvariant(), Dim, 16);
                }
            var aim = nav.AimPoint;
            var here = nav.Here;
            var delta = new Vector3((float)(aim.X - here.X), (float)(aim.Y - here.Y), (float)(aim.Z - here.Z));
            if (delta.LengthSquared() > 1f && At(eye + delta.Normalized() * 10_000f) is { } m)
            {
                c.DrawArc(m, 14f, 0f, MathF.Tau, 24, P, 1.5f);
                WorldScreen.Text(c, m + new Vector2(18f, 6f), nav.Target.Name.ToUpperInvariant(), P, 18);
            }
        }

        // Edges: what a pilot reads at a glance.
        WorldScreen.Text(c, new Vector2(14, 28), Ship.FlightAssist ? "FA ON" : "FA OFF", Ship.FlightAssist ? P : W, 20);
        WorldScreen.Text(c, new Vector2(120, 28), $"{speed,6:F1} m/s  {(Ship.ReferenceName ?? "LOCAL").ToUpperInvariant()}", P, 20);
        WorldScreen.Text(c, new Vector2(size.X - 150, 28), state.Mode.ToString().ToUpperInvariant() + (state.Mode == Simulation.Ships.ShipMode.Flight ? "" : "  SAFE"),
                         state.Mode == Simulation.Ships.ShipMode.Flight ? P : W, 20);
        // Left edge: the ship's motion in its own axes, thrust, and gravity.
        var v = Ship.LocalVelocity;
        var r = Ship.LocalAngularVelocity * (180f / MathF.PI);
        float g = state.LastOutput.Force.Length() / Ship.Mass / Simulation.Flight.FlightComputer.StandardGravity;
        var gravity = Main<World.Universe.GravityField>("GravityField");
        WorldScreen.Lines(c, new Vector2(14, 70), new (string, Color)[]
        {
            ($"F {-v.Z,6:F1}", Dim), ($"L {v.X,6:F1}", Dim), ($"V {v.Y,6:F1}", Dim),
            ($"{g:F2} g", Dim),
            ($"P{r.X,5:F0} Y{-r.Y,4:F0} R{-r.Z,4:F0}", Dim),
            (gravity?.Frame is { } frame ? $"{frame.Name.ToUpperInvariant()} {gravity.Acceleration.Length():F1}" : "", Dim),
        }, 15);
        float y = size.Y - 70f;
        if (nav != null) { WorldScreen.Text(c, new Vector2(14, y), NavText(nav, state), state.Drive?.State is Simulation.Ships.LongRangeDrive.DriveState.Idle or null ? P : W, 17); y += 22f; }
        string dock = Ship.DockedAt != null ? "DOCKED  CLAMPS ON"
            : Main<PlayerShipInput>("PlayerInput")?.NearestPort() is { } port
                ? port.RelativeSpeed(Ship) <= port.MaxSpeedMps ? "PAD IN RANGE" : $"PAD IN RANGE  CLOSING {port.RelativeSpeed(Ship):F1} m/s > {port.MaxSpeedMps:F0}"
                : RockText(state);
        WorldScreen.Text(c, new Vector2(14, y), dock, W, 17);
    }

    static string NavText(NavigationComputer nav, Simulation.Ships.ShipState state)
    {
        var drive = state.Drive;
        string s = drive?.State switch
        {
            Simulation.Ships.LongRangeDrive.DriveState.Spooling => $"SPOOLING {drive.SpoolLeftS:F1} s",
            Simulation.Ships.LongRangeDrive.DriveState.Cruising => $"DRIVE {Distance(drive.SpeedMps)}/s",
            null => "NO DRIVE",
            _ when state.Mode != Simulation.Ships.ShipMode.Nav => "",
            _ => drive.Charged ? $"READY  ETA {drive.EtaSeconds(nav.DistanceM):F0} s" : $"CHARGING {drive.ChargeS:F1}/{drive.Definition.SpoolS:F0} s",
        };
        return $"{nav.Target.Name.ToUpperInvariant()}  {Distance(nav.DistanceM)}  {s}";
    }

    string RockText(Simulation.Ships.ShipState state)
    {
        if (state.Mode is not (Simulation.Ships.ShipMode.Scan or Simulation.Ships.ShipMode.Mining) || Main<MiningLaser>("MiningLaser") is not { } mining) return "";
        if (mining.Aimed is not { } aim) return "NO ROCK ON THE NOSE";
        var rock = aim.Field.Rocks!.Rocks[aim.Index];
        string makeUp = aim.Field.Rocks.Scanned.Contains(aim.Index)
            ? string.Join("  ", System.Linq.Enumerable.Select(rock.Fractions, f => $"{f.Key.ToUpperInvariant()} {f.Value * 100f:F0}%"))
            : state.Mode == Simulation.Ships.ShipMode.Scan ? "SCANNING" : "NOT SCANNED";
        string cut = state.LaserCutKgPerS > 0f ? $"  CUT {state.LaserCutKgPerS:F1} kg/s" : "";
        return $"ROCK {Distance(aim.DistanceM)}  {makeUp}{cut}";
    }

    static string Distance(double m) => m switch
    {
        < 10_000 => $"{m:F0} m",
        < 1e7 => $"{m / 1000:F0} km",
        < 1.5e10 => $"{m / 1e6:F0} Mm",
        _ => $"{m / 1.495978707e11:F2} AU",
    };
}
