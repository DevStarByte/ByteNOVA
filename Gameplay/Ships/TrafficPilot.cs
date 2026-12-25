using ByteNOVA.Gameplay.Combat;
using ByteNOVA.Simulation.Combat;
using Godot;
using NQuaternion = System.Numerics.Quaternion;
using NVector3 = System.Numerics.Vector3;

namespace ByteNOVA.Gameplay.Ships;

/// <summary>
/// Flies one leg of station traffic with a ship's normal controls (TD-032): an arrival from 3 km out (where the
/// long-range drive drops out) to the hangar mouth, or a departure from the mouth out to 3 km, where it jumps. Both ends
/// are real drive jumps (TD-071): an arrival drops in from 55 km out along the hangar axis, a departure spools and jumps
/// out along it; the trip itself stays abstract. Station-relative flight assist keeps it with the orbiting station.
/// Idle ships are hidden and frozen in the pool.
/// </summary>
public partial class TrafficPilot : Node
{
    [Export] public ShipController Ship { get; set; } = null!;
    [Export] public CombatWorld Combat { get; set; } = null!;

    /// <summary>Station-local points: the hangar mouth approach and the jump point out along the hangar axis.</summary>
    public static readonly Vector3 MouthLocal = new(0f, 6f, 60f), JumpLocal = new(0f, 6f, 3000f);
    const float ArriveM = 100f;
    /// <summary>Where an arriving trader's drive is already cruising when it comes into view, station-local.</summary>
    static readonly Vector3 DropInFromLocal = new(0f, 6f, 55_000f);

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
    /// <summary>Dropping in or jumping out with the long-range drive.</summary>
    public bool Jumping => _jump != null;
    AiJump? _jump;
    World.Universe.WorldOrigin Origin => GetParent<World.Economy.TrafficController>().Origin;

    public override void _Ready()
    {
        Combat.Reputation.PilotSkill(Ship.Faction).ApplyTo(_pilot); // traders' skill: slower to react, rarely evade
        _pilot.JinkAmplitude = 0f; // never fights, so never weaves for a gun solution
        Park();
    }

    /// <summary>Start a leg at a station: arriving (from the jump point in to the mouth) or departing (mouth out to jump).</summary>
    public void Fly(World.Stations.OrbitalAnchor station, bool arriving, string traderName)
    {
        _station = station;
        TraderName = traderName;
        var from = station.GlobalTransform * (arriving ? JumpLocal : MouthLocal);
        _goalLocal = arriving ? MouthLocal : JumpLocal;
        var goal = station.GlobalTransform * _goalLocal;
        World.Universe.Bubbles.Enter(Ship, World.Universe.WorldOrigin.Of(station));
        Ship.ProcessMode = ProcessModeEnum.Inherit; // back into physics first: state set while removed doesn't survive
        Ship.ResetToFactory(new Transform3D(Basis.LookingAt(goal - from, station.GlobalBasis.Y), from));
        Ship.LinearVelocity = station.RelativeVelocity; // co-moving with the station, as the drive delivers it
        Ship.FlightAssist = true;
        if (arriving)
            _jump = AiJump.Arrive(Ship, Origin, World.Universe.WorldOrigin.ToUniverse(station.GlobalTransform * DropInFromLocal, World.Universe.WorldOrigin.Of(station)),
                                  () => World.Universe.WorldOrigin.ToUniverse(station.GlobalTransform * JumpLocal, World.Universe.WorldOrigin.Of(station)), () => station.RelativeVelocity);
    }

    public override void _PhysicsProcess(double delta)
    {
        if (_station == null) return;
        if (_jump == null && !World.Universe.WorldOrigin.Together(Ship, _station)) { Park(); return; } // the station went with other players
        if (Ship.State.Destroyed || !_station.GetChild<Node3D>(0).Visible) { Park(); return; } // lost, or the station is parked
        if (_jump != null)
        {
            var steer = _jump.Step((float)delta);
            if (_jump.Done)
            {
                bool leaving = _goalLocal == JumpLocal;
                _jump = null;
                if (leaving) Park(); // gone: the trip is abstract from here
            }
            else if (steer is { } point) Steer(point, delta);
            return;
        }
        var goal = _station.GlobalTransform * _goalLocal;
        if (Ship.GlobalPosition.DistanceTo(goal) < ArriveM || Waiting)
        {
            if (!Jammed) { if (_goalLocal == JumpLocal) JumpOut(); else Park(); return; } // jump out / docked inside
            Waiting = true;
            Ship.Command = default; // flight assist holds it at the jump point
            return;
        }
        Steer(goal, delta);
    }

    void Steer(Vector3 to, double delta)
    {
        var t = Ship.GlobalTransform;
        var q = t.Basis.GetRotationQuaternion();
        _pilot.FuelFraction = Ship.State.Propellant / Ship.State.Definition.PropellantCapacityKg;
        var limits = Ship.State.Limits;
        _pilot.StopAccelMps2 = System.MathF.Min(limits.Reverse, System.MathF.Min(limits.Lateral, limits.Vertical)) / Ship.State.Mass;
        var (sinceHit, shooter) = Combat.LastHit(Ship);
        var decision = _pilot.Decide(new NQuaternion(q.X, q.Y, q.Z, q.W), ToN(t.Origin), ToN(Ship.LinearVelocity - Ship.ReferenceVelocity),
                                     null, LockStatus.None, 1000f, (float)delta, Combat.IncomingMissiles(Ship).NearestM,
                                     Combat.Hazards(Ship, Ship.ReferenceVelocity, except: _station), ToN(to),
                                     sinceHit, shooter is { } s ? ToN(s) : null, Combat.IncomingMissileAt(Ship) is { } m ? ToN(m) : null);
        Ship.Command = decision.Command;
    }

    /// <summary>Spool and jump out along the hangar axis; the ship is gone once out of view.</summary>
    void JumpOut()
    {
        Waiting = false;
        var station = _station!;
        var axis = station.GlobalBasis * Vector3.Back; // the hangar axis, outward (JumpLocal lies along +Z)
        var outward = new System.Numerics.Vector3(axis.X, axis.Y, axis.Z) * 1e9f;
        _jump = AiJump.Depart(Ship, Origin, () => station.UniversePos + outward, () => Vector3.Zero, vanish: true); // leaves from the station's frame
    }

    /// <summary>Jamming over: jump out (or, for an arrival, dock).</summary>
    public void Release()
    {
        Jammed = false;
        if (Busy && Waiting && !Ship.State.Destroyed) JumpOut(); else Park();
    }

    void Park()
    {
        _jump?.Abort();
        _jump = null;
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
