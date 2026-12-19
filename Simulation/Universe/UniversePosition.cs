using System;
using System.Numerics;

namespace ByteNOVA.Simulation.Universe;

/// <summary>A position in the star system, metres, double precision (float runs out of precision past ~10 km).</summary>
public readonly record struct UniversePosition(double X, double Y, double Z)
{
    public static UniversePosition operator +(UniversePosition a, Vector3 b) => new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
    public static UniversePosition operator +(UniversePosition a, UniversePosition b) => new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
    /// <summary>Offset between two universe positions; only meaningful when it fits a float (local distances).</summary>
    public static Vector3 operator -(UniversePosition a, UniversePosition b) => new((float)(a.X - b.X), (float)(a.Y - b.Y), (float)(a.Z - b.Z));
    public double DistanceTo(UniversePosition o) => Math.Sqrt((X - o.X) * (X - o.X) + (Y - o.Y) * (Y - o.Y) + (Z - o.Z) * (Z - o.Z));
    public static UniversePosition Scale(UniversePosition a, double s) => new(a.X * s, a.Y * s, a.Z * s);
}
