using System;
using ByteNOVA.Presentation.Cockpit;
using ByteNOVA.Presentation.Diegetic;
using ByteNOVA.Simulation.Flight;
using ByteNOVA.Simulation.Ships;
using Godot;

namespace ByteNOVA.Gameplay.Ships.Brands.Skerrow;

/// <summary>
/// Skerrow's split board: a g-meter, and a clock for standing starts. It arms itself whenever the ship is at rest against its
/// reference (a station, or the local frame), starts as the ship moves off, and notes the time at each speed in <see cref="Marks"/>.
/// It only reads the ship. Best times last until the ship is unloaded.
/// </summary>
public partial class SplitBoard : Node3D
{
    public static readonly float[] Marks = { 50f, 150f, 250f };
    const float RestMps = 1f, LimitS = 60f, FullScaleG = 6f;
    /// <summary>No drive does this: a larger step is a respawn, a crash or a change of frame, so the run is void.</summary>
    const float JumpMps2 = 150f;

    [Export] public ShipController Ship { get; set; } = null!;
    [Export] public Vector2 SizeM { get; set; } = new(0.22f, 0.10f);
    [Export] public Color Tint { get; set; } = WorldScreen.Primary;
    [Export] public Color Background { get; set; } = new(0.01f, 0.03f, 0.05f);

    readonly float[] _splits = new float[Marks.Length];
    readonly float[] _best = new float[Marks.Length];
    float _clock, _lastSpeed, _peakG;
    bool _running, _armed;
    string? _reference;

    public bool Running => _running;
    public float PeakG => _peakG;
    /// <summary>Seconds from rest to a mark on this run, and the best so far; 0 = not reached.</summary>
    public float Split(int mark) => _splits[mark];
    public float Best(int mark) => _best[mark];

    public override void _Ready() =>
        AddChild(new WorldScreen { Name = "Board", SizeM = SizeM, Resolution = new Vector2I(512, 232), RefreshS = 0.1f, ActiveDistanceM = 3f, Paint = Draw });

    public override void _PhysicsProcess(double delta)
    {
        if (Ship.State == null || Ship.NetPuppet) return; // a co-op copy of the ship has no forces or reference of its own
        _peakG = Mathf.Max(_peakG, G.Length());
        float speed = (Ship.LinearVelocity - Ship.ReferenceVelocity).Length();
        Step(speed, (float)delta, Ship.ReferenceName, Ship.DockedAt != null || Ship.State.Drive?.State == LongRangeDrive.DriveState.Cruising);
    }

    Vector3 G => Ship.LocalAcceleration / FlightComputer.StandardGravity;

    void Step(float speed, float dt, string? reference, bool held)
    {
        float last = _lastSpeed;
        _lastSpeed = speed;
        if (held || reference != _reference || Mathf.Abs(speed - last) > JumpMps2 * dt)
        {
            _reference = reference;
            _running = _armed = false;
            return;
        }
        if (speed < RestMps)
        {
            _running = false;
            _armed = true;
            return;
        }
        if (_armed)
        {
            _armed = false;
            _running = true;
            Array.Clear(_splits);
            _peakG = G.Length();
            _clock = dt * Crossed(last, speed, RestMps);
        }
        else if (_running) _clock += dt;
        if (!_running) return;
        for (int i = 0; i < Marks.Length; i++)
        {
            if (_splits[i] > 0f || speed < Marks[i]) continue;
            _splits[i] = _clock - dt * Crossed(last, speed, Marks[i]);
            if (_best[i] == 0f || _splits[i] < _best[i]) _best[i] = _splits[i];
        }
        if (_splits[^1] > 0f || _clock > LimitS) _running = false;
    }

    /// <summary>How much of the tick was left when the speed passed the mark (0..1).</summary>
    static float Crossed(float last, float speed, float mark) => speed > last ? Mathf.Clamp((speed - mark) / (speed - last), 0f, 1f) : 0f;

    void Draw(MfdCanvas c)
    {
        var dim = new Color(Tint, 0.4f);
        c.DrawRect(new Rect2(0, 0, 512, 232), Background);
        c.DrawRect(new Rect2(3, 3, 506, 226), dim, filled: false, width: 2f);
        if (Ship.State == null) return;
        if (Ship.NetPuppet)
        {
            WorldScreen.Centered(c, new Vector2(256, 126), "SPLITS AT THE HELM ONLY", dim, 26);
            return;
        }
        // The g dial: the dot is the push on the pilot, forward thrust sinks it towards them (the bottom).
        var centre = new Vector2(106, 104);
        const float radius = 84f;
        for (int ring = 1; ring <= 3; ring++) c.DrawArc(centre, radius * ring / 3f, 0f, MathF.Tau, 40, dim, ring == 3 ? 2.5f : 1.2f);
        c.DrawLine(centre - new Vector2(radius, 0), centre + new Vector2(radius, 0), dim, 1.2f);
        c.DrawLine(centre - new Vector2(0, radius), centre + new Vector2(0, radius), dim, 1.2f);
        var g = G;
        var dot = (new Vector2(-g.X, -g.Z) / FullScaleG * radius).LimitLength(radius);
        c.DrawLine(centre, centre + dot, Tint, 3f);
        c.DrawCircle(centre + dot, 8f, Tint);
        WorldScreen.Text(c, new Vector2(14, 220), $"{g.Length():F1} g  PK {_peakG:F1}", Tint, 22);

        WorldScreen.Text(c, new Vector2(216, 36), "m/s     RUN    BEST", dim, 22);
        for (int i = 0; i < Marks.Length; i++)
        {
            float y = 80 + i * 42;
            WorldScreen.Text(c, new Vector2(216, y), $"{Marks[i],3:F0}", dim, 28);
            WorldScreen.Text(c, new Vector2(292, y), Time(_splits[i]), Tint, 28);
            WorldScreen.Text(c, new Vector2(396, y), Time(_best[i]), dim, 28);
        }
        WorldScreen.Text(c, new Vector2(216, 214), _running ? $"RUN  {_clock:F1} s" : _armed ? "ARMED" : "STOP TO ARM", _running || _armed ? Tint : dim, 26);
    }

    static string Time(float s) => s > 0f ? $"{s,5:F2}" : "   --";
}
