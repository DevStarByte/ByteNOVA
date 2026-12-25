using System;
using System.Collections.Generic;
using System.Numerics;
using ByteNOVA.Simulation.Universe;

namespace ByteNOVA.Networking.Replication;

/// <summary>
/// Client-side prediction, the bookkeeping (TD-092): the client simulates its own body or ship at once and remembers where
/// it was when each input frame was applied. The host's answer says where it really was at one of those frames; the
/// difference is what the client got wrong, and is moved into the present. The physics engine can't replay ticks, so the
/// error is carried over instead: right as long as it is small, and what is left shows up in the next answer.
/// </summary>
public sealed class Prediction
{
    /// <summary>A body when an input frame was applied: place from the snapshot's reference, motion relative to it, and the clock's time then.</summary>
    public readonly record struct Pose(UniversePosition At, Vector3 Velocity, Quaternion Turn, Vector3 Spin, double TimeS = 0);
    /// <summary>What to add to the body now (Turn: multiply from the left). Jump: too far off to ease, it should not be interpolated.</summary>
    public readonly record struct Correction(Vector3 Move, Vector3 Velocity, Quaternion Turn, Vector3 Spin, bool Jump);

    /// <summary>Share of the error taken out per answer (20 a second): gone in a fifth of a second, without a visible twitch.</summary>
    public const float Ease = 0.35f;
    const int Kept = 256; // over 4 s of ticks

    readonly SortedDictionary<uint, Pose> _history = new();
    /// <summary>Farther off than this is no drift but an event (a collision, a docking): go there at once, m.</summary>
    public float JumpM { get; init; } = 20f;
    /// <summary>How far off the last answer found us, m (tests).</summary>
    public float LastErrorM { get; private set; }

    public void Clear() => _history.Clear();

    public void Record(uint seq, in Pose pose)
    {
        _history[seq] = pose;
        while (_history.Count > Kept) { using var first = _history.GetEnumerator(); first.MoveNext(); _history.Remove(first.Current.Key); }
    }

    /// <summary>Everything remembered lies this much farther along (the lead changed).</summary>
    public void Shift(Vector3 by)
    {
        foreach (uint seq in new List<uint>(_history.Keys)) _history[seq] = _history[seq] with { At = _history[seq].At + by };
    }

    /// <summary>This peer's clock was set: what is remembered was at that much later on the new one.</summary>
    public void Retime(double byS)
    {
        foreach (uint seq in new List<uint>(_history.Keys)) _history[seq] = _history[seq] with { TimeS = _history[seq].TimeS + byS };
    }

    /// <summary>The host's word on frame <paramref name="seq"/>. Null: nothing to compare with (not predicted then, or an old answer).</summary>
    /// <param name="leadS">
    /// How far the host's clock usually is past this peer's when it applies a frame. In orbit a body passes the reference at
    /// kilometres a second, so a frame applied one tick early or late would look like a hundred metres off: that is taken out.
    /// </param>
    public Correction? Answer(uint seq, in Pose host, double leadS = 0)
    {
        if (!_history.TryGetValue(seq, out var mine)) return null;
        double late = host.TimeS - mine.TimeS - leadS;
        var place = host.At + UniversePosition.Scale(new UniversePosition(host.Velocity.X, host.Velocity.Y, host.Velocity.Z), -late);
        var (move, velocity, spin) = (place - mine.At, host.Velocity - mine.Velocity, host.Spin - mine.Spin);
        var turn = Quaternion.Normalize(host.Turn * Quaternion.Conjugate(mine.Turn));
        if (turn.W < 0f) turn = -turn; // the short way round
        LastErrorM = move.Length();
        bool jump = LastErrorM > JumpM;
        float k = jump ? 1f : Ease;
        var c = new Correction(move * k, velocity * k, Quaternion.Slerp(Quaternion.Identity, turn, k), spin * k, jump);
        // The past moves along, so the next answer finds only what is still wrong.
        var later = new List<KeyValuePair<uint, Pose>>();
        foreach (var kv in _history) if (kv.Key >= seq) later.Add(kv);
        _history.Clear();
        foreach (var (at, p) in later)
            _history[at] = new Pose(p.At + c.Move, p.Velocity + c.Velocity, Quaternion.Normalize(c.Turn * p.Turn), p.Spin + c.Spin, p.TimeS);
        return c;
    }
}
