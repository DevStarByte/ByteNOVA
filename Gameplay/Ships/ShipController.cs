using System;
using ByteNOVA.Simulation.Flight;
using ByteNOVA.Simulation.Ships;
using Godot;
using NVector3 = System.Numerics.Vector3;

namespace ByteNOVA.Gameplay.Ships;

/// <summary>
/// Local-physics representation of a ship. Owns the engine-free <see cref="ShipState"/>, feeds it the
/// current <see cref="Command"/> and kinematics each physics tick, and applies the resulting force/torque
/// to the rigid body. Whoever holds authority (pilot seat, AI, later the network host) only writes Command.
/// </summary>
public partial class ShipController : RigidBody3D
{
    [Export(PropertyHint.File, "*.json")] public string DefinitionPath { get; set; } = "res://Data/Ships/kestrel_mk1.json";
    [Export(PropertyHint.Dir)] public string ComponentsDirectory { get; set; } = "res://Data/Components";

    /// <summary>Who this ship flies for: a faction id from Data/Factions (or "player"). Hostility follows faction data and the player's standing.</summary>
    [Export] public string Faction { get; set; } = "independent";

    public ShipState State { get; private set; } = null!;
    public ComponentCatalog Catalog { get; private set; } = null!;
    public FlightCommand Command { get; set; }
    public bool FlightAssist { get; set; } = true;

    /// <summary>
    /// What flight assist holds velocity against: the nearest station within <see cref="ReferenceRangeM"/> (station-keeping,
    /// as real spacecraft do with their target), otherwise the local frame. World velocity, m/s.
    /// </summary>
    public Vector3 ReferenceVelocity { get; private set; }
    /// <summary>Name of that reference, or null for the local frame.</summary>
    public string? ReferenceName { get; private set; }
    public const float ReferenceRangeM = 50_000f;

    /// <summary>Velocity relative to the reference, in the ship frame (+X right, +Y up, -Z forward).</summary>
    public Vector3 LocalVelocity => GlobalBasis.Orthonormalized().Transposed() * (LinearVelocity - ReferenceVelocity);
    public Vector3 LocalAngularVelocity => GlobalBasis.Orthonormalized().Transposed() * AngularVelocity;
    /// <summary>Thrust acceleration in the ship frame (what crew inside feel), m/s².</summary>
    public Vector3 LocalAcceleration => ToGodot(State.LastOutput.Force) / Mass;

    /// <summary>The pad this ship is clamped to, if docked.</summary>
    public DockingPort? DockedAt { get; set; }
    /// <summary>Driven by the network (a co-op client's view of the host's ship, TD-077): no simulation, no forces.</summary>
    public bool NetPuppet { get; set; }

    public override void _EnterTree()
    {
        AddToGroup(Combat.CombatWorld.ShipGroup);
        AddToGroup(World.Universe.WorldOrigin.Group);
    }

    public override void _Ready()
    {
        Catalog = new ComponentCatalog();
        foreach (var file in DirAccess.GetFilesAt(ComponentsDirectory))
            if (file.EndsWith(".json")) Catalog.AddJson(ReadText($"{ComponentsDirectory}/{file}"), file);
        State = new ShipState(ShipDefinition.FromJson(ReadText(DefinitionPath), DefinitionPath), Catalog);
        UpdateMassProperties();
        ContactMonitor = true; // needed for contact impulses in _IntegrateForces
        MaxContactsReported = 8;
    }

    // Collision damage is measured as the velocity change thrust can't explain, on steps with a contact (TD-034).
    // Contact impulses aren't used: the physics engine reports the bounce impulse late or as zero.
    Vector3 _expectedVelocity;
    bool _touched;
    Vector3 _contactPoint;

    public override void _IntegrateForces(PhysicsDirectBodyState3D state)
    {
        if (NetPuppet || state.GetContactCount() == 0) return;
        _touched = true;
        _contactPoint = state.GetContactLocalPosition(0); // global coordinates despite the name
    }

    void ApplyCollisionDamage()
    {
        if (!_touched) return;
        _touched = false;
        float damage = ImpactDamage.FromDeltaV(Mass, (LinearVelocity - _expectedVelocity).Length());
        if (damage > 0f) State.ApplyHit(ToNumerics(GlobalTransform.AffineInverse() * _contactPoint), damage);
    }

    /// <summary>Swaps in a loaded state (same ship model). Transient sensor/lock state starts fresh.</summary>
    public void ReplaceState(ShipState state)
    {
        if (state.Definition.Id != State.Definition.Id)
            throw new InvalidOperationException($"State is for '{state.Definition.Id}', ship is '{State.Definition.Id}'");
        State = state;
        UpdateMassProperties();
    }

    /// <summary>Respawn: a factory-fresh state (full hull, fuel, ammo) at <paramref name="at"/>, at rest.</summary>
    public void ResetToFactory(Transform3D at)
    {
        ReplaceState(new ShipState(State.Definition, Catalog));
        Command = default;
        GlobalTransform = at;
        LinearVelocity = Vector3.Zero;
        AngularVelocity = Vector3.Zero;
        _expectedVelocity = Vector3.Zero; // a teleport is not a crash: a ship that died touching a rock must not respawn into the impact
        _touched = false;
        ResetPhysicsInterpolation();
        Visible = true;
        ProcessMode = ProcessModeEnum.Inherit; // a reset brings the ship back into play (pooled/parked hulls are re-enabled)
    }

    /// <summary>After a placement (a test or a scripted move), the jump in pose and velocity is not a crash.</summary>
    public void ForgetMotion()
    {
        _expectedVelocity = LinearVelocity;
        _touched = false;
    }

    public override void _PhysicsProcess(double delta)
    {
        if (NetPuppet) return;
        if (Networking.NetSession.IsClient) _touched = false; // only predicted here: the host says what a crash costs
        else ApplyCollisionDamage();
        var basis = GlobalBasis.Orthonormalized();
        var toLocal = basis.Transposed();
        UpdateReference();
        var output = State.Step(Command, FlightAssist, ToNumerics(toLocal * (LinearVelocity - ReferenceVelocity)), ToNumerics(toLocal * AngularVelocity), (float)delta);
        var force = basis * ToGodot(output.Force);
        if (Freeze) _expectedVelocity = LinearVelocity; // clamped to a pad: forces would pile up and throw the ship off at release
        else
        {
            ApplyCentralForce(force);
            ApplyTorque(basis * ToGodot(output.Torque));
            _expectedVelocity = LinearVelocity + force / Mass * (float)delta;
        }
        UpdateMassProperties();
    }

    void UpdateMassProperties()
    {
        Mass = State.Mass;
        Inertia = ToGodot(State.Definition.InertiaFor(Mass));
    }

    static string ReadText(string path)
    {
        using var file = FileAccess.Open(path, FileAccess.ModeFlags.Read)
                         ?? throw new InvalidOperationException($"Cannot open '{path}': {FileAccess.GetOpenError()}");
        return file.GetAsText();
    }

    static NVector3 ToNumerics(Vector3 v) => new(v.X, v.Y, v.Z);
    static Vector3 ToGodot(NVector3 v) => new(v.X, v.Y, v.Z);

    void UpdateReference()
    {
        World.Stations.OrbitalAnchor? best = null;
        float bestDistance = ReferenceRangeM;
        foreach (var node in GetTree().GetNodesInGroup(World.Stations.OrbitalAnchor.Group))
            if (node is World.Stations.OrbitalAnchor station && station.IsInsideTree() && World.Universe.WorldOrigin.Together(station, this) && station.GetChildCount() > 0 && station.GetChild<Node3D>(0).Visible)
            {
                float d = station.GlobalPosition.DistanceTo(GlobalPosition);
                if (d < bestDistance) (best, bestDistance) = (station, d);
            }
        ReferenceVelocity = best?.RelativeVelocity ?? Vector3.Zero;
        ReferenceName = best?.DisplayName;
    }
}
