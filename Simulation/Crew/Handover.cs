using System;
using System.Numerics;

namespace ByteNOVA.Simulation.Crew;

/// <summary>
/// Moving a body between frames without a jump (TD-083): a ship's or station's walkable grid (local position and velocity,
/// as the grid's proxy holds them) and world space (EVA), or one grid and another. Position and velocity in world space are
/// the same on both sides of the handover.
/// </summary>
public static class Handover
{
    /// <summary>A moving frame: a grid's host body.</summary>
    public readonly record struct Frame(Vector3 Position, Quaternion Rotation, Vector3 Velocity, Vector3 AngularVelocity);

    public static (Vector3 Position, Vector3 Velocity) ToWorld(Frame f, Vector3 local, Vector3 localVelocity)
    {
        var r = Vector3.Transform(local, f.Rotation);
        return (f.Position + r, f.Velocity + Vector3.Cross(f.AngularVelocity, r) + Vector3.Transform(localVelocity, f.Rotation));
    }

    public static (Vector3 Position, Vector3 Velocity) ToLocal(Frame f, Vector3 world, Vector3 worldVelocity)
    {
        var r = world - f.Position;
        var inverse = Quaternion.Inverse(f.Rotation);
        return (Vector3.Transform(r, inverse), Vector3.Transform(worldVelocity - f.Velocity - Vector3.Cross(f.AngularVelocity, r), inverse));
    }
}

/// <summary>
/// A hatch's outer opening in its vessel's frame (TD-083). Walking out past <see cref="OutDepth"/> hands the body to EVA;
/// floating into the doorway (closer than <see cref="InDepth"/>, within the frame) hands it to the grid. The gap between
/// the two keeps a body on the threshold from flipping back and forth.
/// </summary>
public readonly record struct Doorway(Vector3 Center, Vector3 Normal, Vector3 Up, float HalfWidth, float HalfHeight)
{
    public const float InDepth = 0.6f, OutDepth = 0.9f;

    /// <summary>How far outside the opening's plane, m (negative inside).</summary>
    public float Depth(Vector3 p) => Vector3.Dot(p - Center, Normal);

    bool Within(Vector3 p, float margin)
    {
        var d = p - Center;
        var side = Vector3.Cross(Up, Normal);
        return MathF.Abs(Vector3.Dot(d, side)) <= HalfWidth + margin && MathF.Abs(Vector3.Dot(d, Up)) <= HalfHeight + margin;
    }

    /// <summary>A body on the grid has stepped out through the opening (it can only get there through it).</summary>
    public bool SteppedOut(Vector3 p) => Depth(p) > OutDepth && Depth(p) < 3f && Within(p, 1f);

    /// <summary>A body outside has come into the doorway.</summary>
    public bool CameIn(Vector3 p) => Depth(p) < InDepth && Depth(p) > -0.5f && Within(p, 0f);

    /// <summary>Outside the hull at this opening (no deck plating out there).</summary>
    public bool Outside(Vector3 p) => Depth(p) > 0f && Depth(p) < 3f && Within(p, 1f);
}
