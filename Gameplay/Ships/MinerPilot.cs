using System.Linq;
using ByteNOVA.Gameplay.Combat;
using ByteNOVA.Simulation.Agents;
using ByteNOVA.Simulation.Combat;
using ByteNOVA.Simulation.Flight;
using ByteNOVA.Simulation.Ships;
using ByteNOVA.World.Universe;
using Godot;
using NQuaternion = System.Numerics.Quaternion;
using NVector3 = System.Numerics.Vector3;

namespace ByteNOVA.Gameplay.Ships;

/// <summary>
/// Flies an NPC miner at full detail (TD-087) with ship controls only (TD-032): out to its rock's standoff point, holds
/// there in Mining mode with the nose on the rock and cuts it with the ship's own <see cref="MiningLaser"/> into the
/// hold (the same <see cref="RockField"/> and hold the coarse model uses), then flies home to the hangar mouth. Phase
/// changes go to the <see cref="MinerAgent"/>, which keeps planning; the ship's state is the agent's. Pirates see and
/// attack it like any ship; destroyed, its wreck keeps the cargo. Idle pool ships are hidden and frozen.
/// </summary>
public partial class MinerPilot : Node
{
    [Export] public ShipController Ship { get; set; } = null!;
    [Export] public CombatWorld Combat { get; set; } = null!;

    const float ArriveM = 60f, MouthM = 40f, AimedDeg = 1.5f;
    /// <summary>Gives up on a rock it can't get the beam onto after this, s.</summary>
    const float NoBeamS = 30f;

    readonly CombatPilot _pilot = new() { JinkAmplitude = 0f, AimWobbleDeg = 0f };
    MiningLaser _laser = null!;
    bool _toMouth;
    float _noBeamS;

    public MinerAgent? Agent { get; private set; }
    World.Agents.AgentDirector Director => GetParent<World.Agents.AgentDirector>();
    /// <summary>What the laser has loaded since this ship was last taken (diagnostics).</summary>
    public double LoadedKg => _laser.LoadedKg;

    public override void _Ready()
    {
        Combat.Reputation.PilotSkill(Ship.Faction).ApplyTo(_pilot);
        _pilot.JinkAmplitude = 0f; // never fights
        _laser = new MiningLaser { Ship = Ship, Economy = Director.Economy, Name = "MiningLaser" };
        AddChild(_laser);
        Park();
    }

    /// <summary>Takes over an agent: the ship appears where the model has it, moving as the model has it.</summary>
    public void Take(MinerAgent agent, Simulation.Universe.UniversePosition at, Vector3 velocity, Vector3 facing)
    {
        Agent = agent;
        _toMouth = false;
        _noBeamS = 0f;
        Director.Origin.Release(Ship); // an idle pool ship may have been parked far away
        if (WorldOrigin.Near(at, double.MaxValue) is { } near) Bubbles.Enter(Ship, near);
        Ship.ProcessMode = ProcessModeEnum.Inherit; // back into physics first: state set while removed doesn't survive
        var position = WorldOrigin.ToWorld(at, Ship);
        if (facing.LengthSquared() < 1e-6f) facing = Vector3.Forward;
        var up = Mathf.Abs(facing.Normalized().Dot(Vector3.Up)) > 0.95f ? Vector3.Right : Vector3.Up;
        Ship.ResetToFactory(new Transform3D(Basis.LookingAt(facing, up), position));
        Ship.ReplaceState(agent.Ship); // the very same state: cargo, propellant and damage carry over
        Ship.LinearVelocity = velocity; // belt frame: the belt and its stations hold still (TD-061)
        Ship.FlightAssist = true;
        Ship.Visible = true;
    }

    /// <summary>Back to the pool (the agent carries on in the model).</summary>
    public void Release()
    {
        if (Ship.State != null) { Ship.State.MiningLaserOn = false; Ship.State.SetMode(ShipMode.Flight); }
        Agent = null;
        Park();
    }

    public override void _PhysicsProcess(double delta)
    {
        if (Agent is not { } agent) return;
        if (Ship.State.Destroyed) { Director.Lost(this, agent); return; }
        var v = Ship.LinearVelocity;
        agent.Sync(Director.Origin.UniverseOf(Ship), new NVector3(v.X, v.Y, v.Z)); // the model plans from where the ship really is
        switch (agent.Phase)
        {
            case MinerAgent.MinerPhase.Outbound:
            {
                var goal = WorldOrigin.ToWorld(agent.LegTo, Ship);
                if (Ship.GlobalPosition.DistanceTo(goal) < ArriveM && (Ship.LinearVelocity - Ship.ReferenceVelocity).Length() < 3f)
                {
                    agent.BeginMining();
                    _noBeamS = 0f;
                }
                else Fly(goal, delta, null, WorldOrigin.ToWorld(agent.RockAt(Director)!.Value, Ship));
                break;
            }
            case MinerAgent.MinerPhase.Mining:
                Mine(agent, (float)delta);
                break;
            case MinerAgent.MinerPhase.Inbound:
            {
                var station = Director.Economy.Station(agent.Home);
                if (station == null) { Director.Demote(agent, AgentLevel.Coarse); return; }
                var dock = WorldOrigin.ToWorld(agent.LegTo, Ship);
                var mouth = station.GlobalTransform * TrafficPilot.MouthLocal;
                if (!_toMouth && Ship.GlobalPosition.DistanceTo(dock) < ArriveM * 2) _toMouth = true;
                if (_toMouth && Ship.GlobalPosition.DistanceTo(mouth) < MouthM)
                {
                    agent.Arrive(Director); // inside: sell, service, turnaround in the model
                    Director.Docked(this, agent);
                    return;
                }
                Fly(_toMouth ? mouth : dock, delta, station, null);
                break;
            }
            default:
                Director.Docked(this, agent);
                break;
        }
    }

    void Mine(MinerAgent agent, float dt)
    {
        var state = Ship.State;
        var field = Director.Sectors.Field(agent.FieldId);
        bool rockGone = field == null || agent.TargetRock < 0 || field.Rocks[agent.TargetRock].Depleted;
        bool full = state.Cargo.FreeM3 < 0.05 * state.Cargo.CapacityM3;
        if (rockGone || full || state.MiningLaser == null || _noBeamS > NoBeamS)
        {
            state.MiningLaserOn = false;
            state.SetMode(ShipMode.Flight);
            agent.EndMining(Director, Director.Miners);
            return;
        }
        state.SetMode(ShipMode.Mining);
        var rock = WorldOrigin.ToWorld(agent.RockAt(Director)!.Value, Ship);
        // Hold the spot (flight assist brakes to the station-relative rest) and turn the nose onto the rock.
        Ship.Command = new FlightCommand(NVector3.Zero, Turn(rock, out float off));
        bool onRock = off < AimedDeg && _laser.Aimed is { } aimed && aimed.Index == agent.TargetRock && aimed.Field.FieldId == agent.FieldId;
        state.MiningLaserOn = onRock;
        _noBeamS = onRock ? 0f : _noBeamS + dt;
    }

    /// <summary>Within this of a goal the pilot flies the final approach itself, braking to stop on it, m.</summary>
    const float ApproachM = 800f;

    /// <summary>
    /// Cruise with the combat pilot's waypoint steering and avoidance; on the final approach command a station-relative
    /// velocity through flight assist that falls off as √(2·a·d), so the ship stops on the goal instead of flying through it.
    /// </summary>
    void Fly(Vector3 to, double delta, World.Stations.OrbitalAnchor? station, Vector3? face)
    {
        var d = to - Ship.GlobalPosition;
        float distance = d.Length();
        if (distance > ApproachM) { Steer(to, delta, station); return; }
        var state = Ship.State;
        var limits = state.Limits;
        float brake = System.MathF.Min(limits.Reverse, System.MathF.Min(limits.Lateral, limits.Vertical)) / state.Mass;
        float speed = distance < 1f ? 0f : System.MathF.Min((float)MinerAgent.CruiseMps, 0.6f * System.MathF.Sqrt(2f * brake * distance));
        var local = Ship.GlobalBasis.Orthonormalized().Transposed() * (d / System.MathF.Max(distance, 1e-3f) * speed);
        var fa = state.Definition.Assist;
        var translation = new NVector3(Mathf.Clamp(local.X / fa.MaxLateralSpeed, -1f, 1f), Mathf.Clamp(local.Y / fa.MaxVerticalSpeed, -1f, 1f),
                                       Mathf.Clamp(local.Z / (local.Z < 0f ? fa.MaxForwardSpeed : fa.MaxReverseSpeed), -1f, 1f));
        Ship.Command = new FlightCommand(translation, Turn(face ?? to, out _));
    }

    /// <summary>Rotation command that brings the nose onto a world point; <paramref name="offDeg"/> is how far off it is now.</summary>
    NVector3 Turn(Vector3 point, out float offDeg)
    {
        var dir = Ship.GlobalBasis.Orthonormalized().Transposed() * (point - Ship.GlobalPosition).Normalized();
        offDeg = Mathf.RadToDeg(Mathf.Acos(Mathf.Clamp(-dir.Z, -1f, 1f)));
        if (dir.Z > 0f && System.MathF.Abs(dir.X) < 0.05f && System.MathF.Abs(dir.Y) < 0.05f) dir.Y = 1f; // dead astern: pick a way round
        return new NVector3(Mathf.Clamp(dir.Y * 3f, -1f, 1f), Mathf.Clamp(-dir.X * 3f, -1f, 1f), 0f);
    }

    void Steer(Vector3 to, double delta, World.Stations.OrbitalAnchor? station)
    {
        var t = Ship.GlobalTransform;
        var q = t.Basis.GetRotationQuaternion();
        _pilot.FuelFraction = Ship.State.Propellant / Ship.State.Definition.PropellantCapacityKg;
        var limits = Ship.State.Limits;
        _pilot.StopAccelMps2 = System.MathF.Min(limits.Reverse, System.MathF.Min(limits.Lateral, limits.Vertical)) / Ship.State.Mass;
        var (sinceHit, shooter) = Combat.LastHit(Ship);
        var decision = _pilot.Decide(new NQuaternion(q.X, q.Y, q.Z, q.W), ToN(t.Origin), ToN(Ship.LinearVelocity - Ship.ReferenceVelocity),
                                     null, LockStatus.None, 1000f, (float)delta, Combat.IncomingMissiles(Ship).NearestM,
                                     Combat.Hazards(Ship, Ship.ReferenceVelocity, except: station), ToN(to),
                                     sinceHit, shooter is { } s ? ToN(s) : null, Combat.IncomingMissileAt(Ship) is { } m ? ToN(m) : null);
        Ship.Command = decision.Command;
    }

    void Park()
    {
        Ship.Command = default;
        Ship.Visible = false;
        Ship.ProcessMode = ProcessModeEnum.Disabled;
    }

    static NVector3 ToN(Vector3 v) => new(v.X, v.Y, v.Z);
}
