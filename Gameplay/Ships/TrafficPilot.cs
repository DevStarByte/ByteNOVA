using ByteNOVA.Gameplay.Combat;
using ByteNOVA.Simulation.Combat;
using Godot;
using NQuaternion = System.Numerics.Quaternion;
using NVector3 = System.Numerics.Vector3;

namespace ByteNOVA.Gameplay.Ships;

/// <summary>
/// Flies one leg of station traffic with a ship's normal controls (TD-032): an arrival from 3 km out (where the
/// long-range drive drops out) to the hangar mouth, or a departure from the mouth out to 3 km, where it jumps. Station-
/// relative flight assist keeps it with the orbiting station. Idle ships are hidden and frozen in the pool.
/// </summary>
public partial class TrafficPilot : Node
{
    [Export] public ShipController Ship { get; set; } = null!;
    [Export] public CombatWorld Combat { get; set; } = null!;

    /// <summary>Station-local points: the hangar mouth approach and the jump point out along the hangar axis.</summary>
    public static readonly Vector3 MouthLocal = new(0f, 6f, 60f), JumpLocal = new(0f, 6f, 3000f);
    const float ArriveM = 100f;

    readonly CombatPilot _pilot = new() { JinkAmplitude = 0f, AimWobbleDeg = 0f };
    World.Stations.OrbitalAnchor? _station;
    Vector3 _goalLocal;

    public bool Busy => _station != null;
    /// <summary>The drive is jammed: stay at the jump point instead of jumping (a raid).</summary>
    public bool Jammed { get; set; }
    /// <summary>Holding at the jump point, waiting for the jamming to stop.</summary>
    public bool Waiting { get; private set; }
    public World.Stations.OrbitalAnchor? Station => _station;
    public string? TraderName { get; private set; }

    public override void _Ready() => Park();

    /// <summary>Start a leg at a station: arriving (from the jump point in to the mouth) or departing (mouth out to jump).</summary>
    public void Fly(World.Stations.OrbitalAnchor station, bool arriving, string traderName)
    {
        _station = station;
        TraderName = traderName;
        var from = station.GlobalTransform * (arriving ? JumpLocal : MouthLocal);
        _goalLocal = arriving ? MouthLocal : JumpLocal;
        var goal = station.GlobalTransform * _goalLocal;
        Ship.ProcessMode = ProcessModeEnum.Inherit; // back into physics first: state set while removed doesn't survive
        Ship.ResetToFactory(new Transform3D(Basis.LookingAt(goal - from, station.GlobalBasis.Y), from));
        Ship.LinearVelocity = station.RelativeVelocity; // co-moving with the station, as the drive delivers it
        Ship.FlightAssist = true;
    }

    public override void _PhysicsProcess(double delta)
    {
        if (_station == null) return;
        if (Ship.State.Destroyed || !_station.GetChild<Node3D>(0).Visible) { Park(); return; } // lost, or the station is parked
        var goal = _station.GlobalTransform * _goalLocal;
        if (Ship.GlobalPosition.DistanceTo(goal) < ArriveM || Waiting)
        {
            if (!Jammed) { Park(); return; } // docked inside / jumped out
            Waiting = true;
            Ship.Command = default; // flight assist holds it at the jump point
            return;
        }
        var t = Ship.GlobalTransform;
        var q = t.Basis.GetRotationQuaternion();
        var decision = _pilot.Decide(new NQuaternion(q.X, q.Y, q.Z, q.W), ToN(t.Origin), ToN(Ship.LinearVelocity - Ship.ReferenceVelocity),
                                     null, LockStatus.None, 1000f, (float)delta, float.PositiveInfinity, Combat.RockBounds, ToN(goal));
        Ship.Command = decision.Command;
    }

    /// <summary>Jamming over: jump out (or, for an arrival, dock).</summary>
    public void Release()
    {
        Jammed = false;
        Park();
    }

    void Park()
    {
        Jammed = false;
        Waiting = false;
        _station = null;
        TraderName = null;
        Ship.Command = default;
        Ship.Visible = false;
        Ship.ProcessMode = ProcessModeEnum.Disabled;
    }

    static NVector3 ToN(Vector3 v) => new(v.X, v.Y, v.Z);
}
