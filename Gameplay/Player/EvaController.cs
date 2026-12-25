using System;
using ByteNOVA.Gameplay.Interaction;
using ByteNOVA.Gameplay.Ships;
using System.Linq;
using ByteNOVA.Simulation.Crew;
using ByteNOVA.Simulation.Economy;
using Godot;

namespace ByteNOVA.Gameplay.Player;

/// <summary>
/// The player's body outside a ship: a floating capsule in world space (zero g, Newtonian), steered by the suit's
/// thruster pack, looking where the head points (suit gyros hold attitude). Collides with hulls and rocks.
/// </summary>
public partial class EvaController : CharacterBody3D
{
    [Export] public PlayerCharacter Player { get; set; } = null!;
    [Export] public Camera3D Eyes { get; set; } = null!;
    [Export] public float LookSensitivity { get; set; } = 0.0025f;
    [Export] public float RollRate { get; set; } = 1.2f;
    /// <summary>How close to a hatch's outer point the player must be to use it.</summary>
    [Export] public float HatchRange { get; set; } = 2.5f;

    /// <summary>The worn suit's thruster pack for this wearer (TD-088); set fresh (full) at each EVA start.</summary>
    public ManeuveringPack Pack { get; private set; } = new();
    public bool Active { get; private set; }
    /// <summary>The ship the player left (velocity reference, way back in).</summary>
    public ShipController? Ship { get; private set; }
    /// <summary>Hatch in reach, if any (HUD prompt).</summary>
    public Airlock? NearHatch { get; private set; }
    /// <summary>Read from input each tick unless <see cref="InputEnabled"/> is off (tests drive it directly).</summary>
    public Vector3 Command { get; set; }
    public bool MatchShip { get; set; }
    public bool InputEnabled { get; set; } = true;

    /// <summary>Another ship's hatch in reach whose cargo can be taken by hand: a wreck, or an adrift ship (TD-075).</summary>
    public SalvageTarget? NearSalvage { get; private set; }
    /// <summary>The crate in the player's hands, if any. Its mass slows the suit's thrusters.</summary>
    public Crate? Carried { get; private set; }
    /// <summary>Last salvage message for the HUD (empty hold, hold full).</summary>
    public string Notice { get; private set; } = "";

    /// <summary>Whose cargo is at a hatch in reach, and where the hold really is.</summary>
    public sealed record SalvageTarget(string Label, string Faction, Func<CargoHold> Hold);

    Simulation.Ships.ShipState? _shipState;

    public override void _Ready()
    {
        MotionMode = MotionModeEnum.Floating;
        CollisionLayer = 1u << 3;
        CollisionMask = 1u; // hulls and rocks
        AddChild(new CollisionShape3D { Shape = new CapsuleShape3D { Radius = 0.35f, Height = 1.8f } });
        SetPhysicsProcess(false);
        Visible = false;
    }

    public void Begin(ShipController ship, Transform3D at, Vector3 velocity)
    {
        Ship = ship;
        _shipState = ship.State;
        GlobalTransform = at;
        Velocity = velocity;
        ResetPhysicsInterpolation();
        Pack = Player.Suit.PackFor(Player.Profile.BodyMassKg); // pack recharges from the ship's gas supply while aboard
        Active = true;
        Visible = true;
        SetPhysicsProcess(true);
    }

    public void End()
    {
        Active = false;
        Visible = false;
        SetPhysicsProcess(false);
        Command = Vector3.Zero;
        MatchShip = false;
        NearHatch = null;
        NearSalvage = null;
        Carried = null; // back aboard without stowing it (respawn, load): the crate is lost
        Pack.LoadKg = 0f;
        Notice = "";
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (!Active || !InputEnabled || GetTree().Paused) return;
        if (e is InputEventMouseMotion m && Input.MouseMode == Input.MouseModeEnum.Captured)
        {
            var delta = m.Relative * (LookSensitivity * Core.Config.GameSettings.LookSensitivity);
            float pitchSign = Core.Config.GameSettings.InvertY ? 1f : -1f;
            var basis = GlobalBasis;
            basis = new Basis(basis.Y, -delta.X) * basis;            // yaw about the head's own up
            basis = new Basis(basis.X, pitchSign * delta.Y) * basis;  // pitch about its own right
            GlobalBasis = basis.Orthonormalized();
        }
        else if (e.IsActionPressed("interact")) Interact();
    }

    public override void _PhysicsProcess(double delta)
    {
        float dt = (float)delta;
        if (Ship == null) return;
        if (Ship.State != _shipState) { Player.ReturnAboard(); return; } // ship respawned: the pilot respawns aboard too

        if (InputEnabled)
        {
            var move = Input.GetVector("move_left", "move_right", "move_forward", "move_back");
            float vertical = (Input.IsActionPressed("jump") ? 1f : 0f) - (Input.IsActionPressed("thrust_down") ? 1f : 0f);
            Command = new Vector3(move.X, vertical, move.Y);
            MatchShip = Input.IsActionPressed("sprint");
            float roll = Input.GetAxis("roll_right", "roll_left") * RollRate * dt;
            if (roll != 0f) GlobalBasis = (new Basis(GlobalBasis.Z, roll) * GlobalBasis).Orthonormalized();
        }

        var q = GlobalBasis.GetRotationQuaternion();
        var dv = Pack.Step(ToN(Command), new System.Numerics.Quaternion(q.X, q.Y, q.Z, q.W), ToN(Velocity), MatchShip, ToN(ShipPointVelocity()), dt);
        Velocity += new Vector3(dv.X, dv.Y, dv.Z);
        MoveAndSlide();
        NearHatch = FindHatch();
        NearSalvage = NearHatch == null ? FindSalvage() : null;
    }

    /// <summary>F: at the own hatch, stow the crate (or, with the hold full, let it go) or go in; at another ship's hatch, take a crate.</summary>
    public void Interact()
    {
        if (NearHatch != null)
        {
            if (Carried == null) NearHatch.Enter(Player);
            else if (!StowCrate()) { Notice = $"Hold full: let go of the {Carried.Value.Good}"; ReleaseCrate(); }
        }
        else if (Carried == null && !PickUpCrate() && NearSalvage != null) TakeCrate();
    }

    /// <summary>Lets go of the crate: it floats on at the suit's velocity, a little ahead (TD-081).</summary>
    public FloatingCrate? ReleaseCrate()
    {
        if (Carried is not { } crate || Economy is not { } economy) return null;
        var box = FloatingCrate.Make(crate, economy.Data);
        GetParent().AddChild(box);
        box.GlobalPosition = GlobalPosition + GlobalBasis * new Vector3(0f, 0f, -1.2f);
        box.LinearVelocity = Velocity;
        Carried = null;
        Pack.LoadKg = 0f;
        return box;
    }

    /// <summary>Takes a floating crate in reach back into the hands. False if none is in reach.</summary>
    public bool PickUpCrate()
    {
        if (Carried != null) return false;
        foreach (var node in GetTree().GetNodesInGroup(FloatingCrate.Group))
        {
            if (node is not FloatingCrate box || box.IsQueuedForDeletion() || !box.Visible || box.GlobalPosition.DistanceTo(GlobalPosition) >= HatchRange) continue;
            Carried = box.Crate;
            Pack.LoadKg = (float)(box.Crate.Tonnes * 1000);
            box.QueueFree();
            Notice = "";
            return true;
        }
        return false;
    }

    /// <summary>Takes one crate out of the hold at the hatch in reach. Taking from someone else's ship is robbery.</summary>
    public bool TakeCrate()
    {
        if (Carried != null || NearSalvage is not { } target || Economy is not { } economy) return false;
        if (Salvage.TakeCrate(target.Hold(), economy.Data) is not { } crate) { Notice = $"Nothing left aboard the {target.Label}"; return false; }
        Carried = crate;
        Pack.LoadKg = (float)(crate.Tonnes * 1000);
        Notice = "";
        if (target.Faction != Simulation.Factions.Reputation.Player && GetTree().GetFirstNodeInGroup(Combat.CombatWorld.WorldGroup) is Combat.CombatWorld combat)
            combat.Reputation.PlayerRobbed(target.Faction);
        return true;
    }

    /// <summary>Stows the carried crate in the own ship's hold through the hatch in reach. False if there's no room.</summary>
    public bool StowCrate()
    {
        if (Carried is not { } crate || NearHatch == null || Economy is not { } economy) return false;
        if (!Salvage.Stow(NearHatch.Ship.State.Cargo, crate, economy.Data)) return false;
        Carried = null;
        Pack.LoadKg = 0f;
        Notice = $"Stowed {crate.Tonnes:0.##} t of {crate.Good}";
        return true;
    }

    World.Economy.EconomyWorld? Economy => GetTree().GetFirstNodeInGroup(World.Economy.EconomyWorld.Group) as World.Economy.EconomyWorld;

    SalvageTarget? FindSalvage()
    {
        foreach (var node in GetTree().GetNodesInGroup(Wreck.Group))
            if (node is Wreck w && w.Visible && w.HatchWorldPoints.Any(p => p.DistanceTo(GlobalPosition) < HatchRange))
                return new SalvageTarget($"wrecked {w.Model}", w.Faction, () => w.Hold);
        foreach (var node in GetTree().GetNodesInGroup(Airlock.Group))
        {
            var hatch = (Airlock)node;
            var ship = hatch.Ship;
            if (ship == Player.OwnShip || !ship.Visible || !Salvage.Adrift(ship.State) || hatch.OuterWorldPoint.DistanceTo(GlobalPosition) >= HatchRange) continue;
            return new SalvageTarget($"adrift {ship.State.Definition.Model}", ship.Faction, () => HoldOf(ship));
        }
        return null;
    }

    /// <summary>A trader's ship carries that trader's goods: the hold of record is the trader's, not the ship's.</summary>
    Simulation.Economy.CargoHold HoldOf(ShipController ship)
    {
        var pilot = GetTree().CurrentScene.FindChildren("*", "", true, false).OfType<TrafficPilot>().FirstOrDefault(p => p.Ship == ship);
        return pilot?.TraderName is { } name && Economy?.Traders.FirstOrDefault(t => t.Name == name) is { } trader ? trader.Hold : ship.State.Cargo;
    }

    public override void _Process(double delta)
    {
        if (Active) Eyes.GlobalTransform = GetGlobalTransformInterpolated().TranslatedLocal(new Vector3(0f, 0.65f, 0f));
    }

    /// <summary>Velocity of the ship's hull at the player's position (includes its rotation).</summary>
    public Vector3 ShipPointVelocity() =>
        Ship == null ? Vector3.Zero : Ship.LinearVelocity + Ship.AngularVelocity.Cross(GlobalPosition - Ship.GlobalPosition);

    Airlock? FindHatch()
    {
        foreach (var node in GetTree().GetNodesInGroup(Airlock.Group))
        {
            var hatch = (Airlock)node;
            if (hatch.Ship == Player.OwnShip && hatch.OuterWorldPoint.DistanceTo(GlobalPosition) < HatchRange) return hatch;
        }
        return null;
    }

    static System.Numerics.Vector3 ToN(Vector3 v) => new(v.X, v.Y, v.Z);
}
