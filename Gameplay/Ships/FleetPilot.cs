using System.Linq;
using ByteNOVA.Gameplay.Combat;
using ByteNOVA.Gameplay.Player;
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
/// Flies a player-owned fleet ship at full detail (TD-097) with ship controls only (TD-032): to a station, to a rock
/// (with its own mining laser), to the player's position, or with the player's ship on escort. The ship's state is the
/// fleet agent's <see cref="ShipState"/>; stage changes go back to the <see cref="FleetAgent"/>. Idle pool ships are
/// hidden and frozen.
/// </summary>
public partial class FleetPilot : Node
{
    [Export] public ShipController Ship { get; set; } = null!;
    [Export] public CombatWorld Combat { get; set; } = null!;

    const float ArriveM = 140f, AimedDeg = 1.5f, NoBeamS = 30f;
    const double CruiseMps = 150, MaxEscortMps = 300;
    readonly CombatPilot _pilot = new() { JinkAmplitude = 0f, AimWobbleDeg = 0f };
    MiningLaser _laser = null!;
    float _noBeamS;

    public FleetAgent? Agent { get; private set; }
    World.Agents.AgentDirector Director => GetParent<World.Agents.AgentDirector>();
    PlayerCharacter? Player => GetTree().CurrentScene?.GetNodeOrNull<PlayerCharacter>("Player");

    public override void _Ready()
    {
        Combat.Reputation.PilotSkill(Ship.Faction).ApplyTo(_pilot);
        _pilot.JinkAmplitude = 0f;
        _laser = new MiningLaser { Ship = Ship, Economy = Director.Economy, Name = "MiningLaser" };
        AddChild(_laser);
        Park();
    }

    public void Take(FleetAgent agent, Simulation.Universe.UniversePosition at, Vector3 velocity, Vector3 facing)
    {
        Agent = agent;
        _noBeamS = 0f;
        Ship = PlayerShipSwap.Of(this)?.PoolHull(this, Ship, agent.Ship.Definition.Id) ?? Ship;
        _laser.Ship = Ship;
        Director.Origin.Release(Ship);
        Ship.ProcessMode = ProcessModeEnum.Inherit;
        var position = WorldOrigin.ToWorld(at);
        if (facing.LengthSquared() < 1e-6f) facing = Vector3.Forward;
        var up = Mathf.Abs(facing.Normalized().Dot(Vector3.Up)) > 0.95f ? Vector3.Right : Vector3.Up;
        Ship.ResetToFactory(new Transform3D(Basis.LookingAt(facing, up), position));
        Ship.Freeze = false;
        Ship.ReplaceState(agent.Ship);
        Ship.LinearVelocity = velocity;
        Ship.FlightAssist = true;
        Ship.Visible = true;
    }

    public void Release()
    {
        if (Ship.State != null) { Ship.State.MiningLaserOn = false; Ship.State.SetMode(ShipMode.Flight); }
        Agent = null;
        Park();
    }

    public override void _PhysicsProcess(double delta)
    {
        if (Agent is not { } agent) return;
        if (Ship.State.Destroyed) { Director.FleetLost(this, agent); return; }
        var v = Ship.LinearVelocity;
        agent.Sync(Director.Origin.UniverseOf(Ship), new NVector3(v.X, v.Y, v.Z));
        float dt = (float)delta;
        switch (agent.Stage)
        {
            case FleetAgent.FleetStage.Mining:
                Mine(agent, dt);
                break;
            case FleetAgent.FleetStage.AtOrigin:
            case FleetAgent.FleetStage.AtDest:
            case FleetAgent.FleetStage.Selling:
                Director.FleetArrived(this, agent); // zero-time market stage: buy/sell now
                break;
            case FleetAgent.FleetStage.Docked:
            case FleetAgent.FleetStage.Idle:
                Ship.Command = default;
                if (agent.Stage == FleetAgent.FleetStage.Docked) Director.FleetDocked(this, agent);
                break;
            case FleetAgent.FleetStage.Holding:
                if (agent.Order.Kind == FleetOrderKind.Escort) Escort(dt);
                else Ship.Command = default;
                break;
            default: // ToOrigin, ToDest, ToField, ToSell, ToPoint, ToDock
                FlyLeg(agent, dt);
                break;
        }
    }

    void FlyLeg(FleetAgent agent, float dt)
    {
        var target = WorldOrigin.ToWorld(agent.LegTo);
        var legVelocity = new NVector3(agent.Velocity.X, agent.Velocity.Y, agent.Velocity.Z);
        var to = ToN(target);
        var rel = Ship.LinearVelocity - Ship.ReferenceVelocity;
        float dist = Ship.GlobalPosition.DistanceTo(target);
        float speedRel = rel.Length();
        // Moving order points (a ComeTo target is a fixed point; other legs are flown to rest on the goal).
        if (dist < ArriveM && speedRel < 12f) { Director.FleetArrived(this, agent); return; }
        var targetVel = new NVector3(legVelocity.X, legVelocity.Y, legVelocity.Z) * 0.2f;
        FlyTo(target, targetVel, dt, null);
    }

    void Escort(float dt)
    {
        var player = Player;
        if (player?.OwnShip is not { } ship) { Ship.Command = default; return; }
        var t = ship.GlobalTransform;
        var target = t * new Vector3(12f, 12f, 90f); // off the player's beam, astern: clear of the hull and guns
        var pv = ship.LinearVelocity;
        FlyTo(target, ToN(pv), dt, target);
    }

    /// <summary>
    /// Velocity command toward a world point (with a target velocity): flight assist holds the commanded relative
    /// velocity; the nose turns onto the travel/target direction.
    /// </summary>
    void FlyTo(Vector3 target, NVector3 targetVelocity, float dt, Vector3? face)
    {
        var state = Ship.State;
        var d = target - Ship.GlobalPosition;
        float dist = d.Length();
        var limits = state.Limits;
        float brake = System.MathF.Min(limits.Reverse, System.MathF.Min(limits.Lateral, limits.Vertical)) / state.Mass;
        double max = CruiseMps;
        if (dist > 200f && face == null) max = CruiseMps;
        if (face != null) max = MaxEscortMps;
        float correction = dist < 1f ? 0f : System.MathF.Min((float)max, 0.7f * System.MathF.Sqrt(2f * brake * dist));
        var desiredWorld = targetVelocity + ToN(d / System.MathF.Max(dist, 1e-3f) * correction);
        var desiredRel = desiredWorld - ToN(Ship.ReferenceVelocity);
        var local = Ship.GlobalBasis.Orthonormalized().Transposed() * new Vector3(desiredRel.X, desiredRel.Y, desiredRel.Z);
        var fa = state.Definition.Assist;
        var translation = new NVector3(Mathf.Clamp(local.X / fa.MaxLateralSpeed, -1f, 1f), Mathf.Clamp(local.Y / fa.MaxVerticalSpeed, -1f, 1f),
                                       Mathf.Clamp(local.Z / (local.Z < 0f ? fa.MaxForwardSpeed : fa.MaxReverseSpeed), -1f, 1f));
        Ship.Command = new FlightCommand(translation, Turn(face ?? target, out _));
    }

    void Mine(FleetAgent agent, float dt)
    {
        var state = Ship.State;
        var field = Director.Sectors.Field(agent.Order.A);
        bool rockGone = field == null || agent.TargetRock < 0 || field.Rocks[agent.TargetRock].Depleted;
        bool full = state.Cargo.FreeM3 < 0.05f * state.Cargo.CapacityM3;
        if (rockGone || full || state.MiningLaser == null || _noBeamS > NoBeamS)
        {
            state.MiningLaserOn = false;
            state.SetMode(ShipMode.Flight);
            Director.FleetEndedMining(this, agent);
            return;
        }
        state.SetMode(ShipMode.Mining);
        var rock = WorldOrigin.ToWorld(agent.TargetRockPosition ?? agent.Position);
        Ship.Command = new FlightCommand(NVector3.Zero, Turn(rock, out float off));
        bool onRock = off < AimedDeg && _laser.Aimed is { } aimed && aimed.Index == agent.TargetRock && aimed.Field.FieldId == agent.Order.A;
        state.MiningLaserOn = onRock;
        _noBeamS = onRock ? 0f : _noBeamS + dt;
    }

    NVector3 Turn(Vector3 point, out float offDeg)
    {
        var dir = Ship.GlobalBasis.Orthonormalized().Transposed() * (point - Ship.GlobalPosition).Normalized();
        offDeg = Mathf.RadToDeg(System.MathF.Acos(Mathf.Clamp(-dir.Z, -1f, 1f)));
        if (dir.Z > 0f && System.MathF.Abs(dir.X) < 0.05f && System.MathF.Abs(dir.Y) < 0.05f) dir.Y = 1f;
        return new NVector3(Mathf.Clamp(dir.Y * 3f, -1f, 1f), Mathf.Clamp(-dir.X * 3f, -1f, 1f), 0f);
    }

    void Park()
    {
        Ship.Command = default;
        Ship.Visible = false;
        Ship.ProcessMode = ProcessModeEnum.Disabled;
    }

    static NVector3 ToN(Vector3 v) => new(v.X, v.Y, v.Z);
    static Vector3 ToG(NVector3 v) => new(v.X, v.Y, v.Z);
}
