using System;
using System.Collections.Generic;
using System.Numerics;

namespace ByteNOVA.Simulation.Combat;

/// <summary>
/// A patrol flown back and forth along fixed points (A, B, C, B, A, …). Points are relative to the route's origin
/// (the patrol's home), so the caller passes positions relative to it too.
/// </summary>
public sealed class PatrolRoute
{
    readonly Vector3[] _points;
    int _index, _step = 1;

    public PatrolRoute(IReadOnlyList<Vector3> points)
    {
        if (points.Count == 0) throw new ArgumentException("A patrol route needs at least one point");
        _points = new Vector3[points.Count];
        for (int i = 0; i < points.Count; i++) _points[i] = points[i];
    }

    public int Index => _index;

    /// <summary>The point to fly to; moves on to the next once within <paramref name="arriveM"/>.</summary>
    public Vector3 Next(Vector3 at, float arriveM = 300f)
    {
        if (_points.Length > 1 && Vector3.Distance(at, _points[_index]) < arriveM)
        {
            if (_index + _step < 0 || _index + _step >= _points.Length) _step = -_step;
            _index += _step;
        }
        return _points[_index];
    }

    /// <summary>Distance from the route (its nearest leg), m: the leash measures this.</summary>
    public float DistanceFrom(Vector3 at)
    {
        float best = Vector3.Distance(at, _points[0]);
        for (int i = 1; i < _points.Length; i++)
        {
            var a = _points[i - 1]; var ab = _points[i] - a;
            float t = ab.LengthSquared() > 0f ? Math.Clamp(Vector3.Dot(at - a, ab) / ab.LengthSquared(), 0f, 1f) : 0f;
            best = MathF.Min(best, Vector3.Distance(at, a + ab * t));
        }
        return best;
    }
}
