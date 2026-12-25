using System.Linq;
using ByteNOVA.Simulation.Ships;
using Godot;
using NVector3 = System.Numerics.Vector3;

namespace ByteNOVA.Gameplay.Interaction;

/// <summary>
/// A gunner's seat (TD-086): the gunner's view turns with the turret it trains, so the reflector sight and the guns
/// stay on the line of sight. The seat position doesn't move; only the view turns.
/// </summary>
public partial class TurretSeat : PilotSeat
{
    /// <summary>Which of the ship's turrets this seat trains (index into <see cref="ShipState.Turrets"/>).</summary>
    [Export] public int TurretIndex { get; set; }
    /// <summary>Where the gunner's hands rest on the grips, relative to this node (for the crew body's seated pose).</summary>
    [Export] public Vector3 GripL { get; set; }
    [Export] public Vector3 GripR { get; set; }

    public TurretSeat() => Role = StationRole.Gunner;

    public TurretState? Turret => Ship?.State?.Turrets.ElementAtOrDefault(TurretIndex);

    public override Transform3D EyeShipLocal
    {
        get
        {
            var basic = base.EyeShipLocal;
            if (Turret is not { } t) return basic;
            var q = t.Rotation;
            return new Transform3D(new Basis(new Quaternion(q.X, q.Y, q.Z, q.W)), basic.Origin);
        }
    }

    /// <summary>Aims the turret along a ship-local view direction (gunner input).</summary>
    public void AimAlong(Vector3 shipDirection) => Turret?.AimAlong(new NVector3(shipDirection.X, shipDirection.Y, shipDirection.Z));
}
