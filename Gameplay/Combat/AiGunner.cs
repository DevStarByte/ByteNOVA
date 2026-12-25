using System.Linq;
using ByteNOVA.Gameplay.Interaction;
using ByteNOVA.Gameplay.Ships;
using ByteNOVA.Simulation.Combat;
using Godot;
using NVector3 = System.Numerics.Vector3;

namespace ByteNOVA.Gameplay.Combat;

/// <summary>
/// An AI crew member at an AI ship's turret (TD-086): while nobody sits in the gunner's seat it trains the turret on the
/// lead point of the ship's locked hostile target and fires when on target and in range. It works the same turret,
/// slew rate, power and weapon rules as a human gunner.
/// </summary>
public partial class AiGunner : Node
{
    [Export] public ShipController Ship { get; set; } = null!;
    [Export] public CombatWorld Combat { get; set; } = null!;
    /// <summary>On target within this angle, rad (≈ 0.6°).</summary>
    [Export] public float ToleranceRad { get; set; } = 0.01f;

    public override void _PhysicsProcess(double delta)
    {
        var state = Ship.State;
        if (state == null || !Ship.Visible) return;
        for (int i = 0; i < state.Turrets.Count; i++)
        {
            var turret = state.Turrets[i];
            var seat = Ship.GetChildren().OfType<TurretSeat>().FirstOrDefault(s => s.TurretIndex == i);
            if (seat?.Occupant != null) continue; // a human has it
            bool fire = false;
            var gun = state.Weapons.FirstOrDefault(w => w.Turret == turret);
            if (gun != null && !state.Destroyed && state.Sensors.LockStatus == LockStatus.Locked && state.Sensors.LockedContact is { } target
                && Combat.AreHostile(Ship, target.Id))
            {
                var t = Ship.GlobalTransform;
                var muzzle = t * new Vector3(gun.Muzzle.X, gun.Muzzle.Y, gun.Muzzle.Z);
                if (Gunnery.LeadPoint(ToN(muzzle), ToN(Ship.LinearVelocity), target.Position, target.Velocity, gun.Definition.MuzzleVelocityMps) is { } lead)
                {
                    var local = t.Basis.Inverse() * (new Vector3(lead.X, lead.Y, lead.Z) - muzzle);
                    float range = gun.Definition.MuzzleVelocityMps * gun.Definition.ProjectileLifetimeS * 0.8f;
                    fire = turret.Track(ToN(local), target.Distance, range, ToleranceRad);
                }
            }
            Combat.SetTurretFiring(Ship, turret, fire);
        }
    }

    static NVector3 ToN(Vector3 v) => new(v.X, v.Y, v.Z);
}
