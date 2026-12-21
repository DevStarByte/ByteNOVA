using ByteNOVA.Simulation.Universe;

namespace ByteNOVA.Simulation.Ships;

/// <summary>
/// An AI ship's long-range jump in universe coordinates (double precision): the player's jump moves the floating
/// origin instead, so a jump far from the player is tracked here and the ship is only placed when it can be seen.
/// The ship is tracked as an offset from the stop point, so it rides with a stop point that moves (a station orbiting a
/// planet that orbits the star at ~30 km/s): the drive closes the gap, as the player's does in the body's frame.
/// </summary>
public sealed class DriveTransit
{
    UniversePosition? _offset;

    public UniversePosition At { get; private set; }

    public DriveTransit(UniversePosition from) => At = from;

    /// <summary>Moves toward the stop point as the drive allows; true on the tick the drive drops out there.</summary>
    public bool Step(LongRangeDrive drive, float dt, UniversePosition aim)
    {
        if (drive.State == LongRangeDrive.DriveState.Idle) return false;
        var offset = _offset ?? new UniversePosition(At.X - aim.X, At.Y - aim.Y, At.Z - aim.Z);
        double remaining = System.Math.Sqrt(offset.X * offset.X + offset.Y * offset.Y + offset.Z * offset.Z);
        double step = drive.Step(dt, remaining);
        if (step > 0 && remaining > 0) offset = UniversePosition.Scale(offset, 1 - step / remaining);
        _offset = offset;
        At = aim + offset;
        return drive.State == LongRangeDrive.DriveState.Idle && step > 0;
    }
}
