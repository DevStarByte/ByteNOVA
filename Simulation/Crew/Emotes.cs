using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using ByteNOVA.Simulation.Ships;

namespace ByteNOVA.Simulation.Crew;

/// <summary>
/// A gesture or pose a body can play (Data/Emotes/*.json, TD-094): which procedural motion (<see cref="Motion"/>, played on
/// the body's bones and IK), how long a one-shot lasts or whether it loops, whether it is upper-body only (may be played
/// while walking slowly or in a passenger seat), what it needs (a floor, a wall, free hands) and which suits can't do it.
/// </summary>
public sealed class EmoteDefinition
{
    /// <summary>The motions the body knows how to play.</summary>
    public static readonly string[] Motions =
        { "wave", "point", "salute", "thumbs_up", "shrug", "beckon", "nod", "head_shake", "clap", "sit", "lean", "cross_arms" };

    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Motion { get; set; } = "";
    /// <summary>One-shot length, s (ignored when <see cref="Loop"/>).</summary>
    public float DurationS { get; set; } = 2f;
    /// <summary>Plays until cancelled (crossed arms, sitting, leaning).</summary>
    public bool Loop { get; set; }
    /// <summary>Blend in and out, s.</summary>
    public float BlendS { get; set; } = 0.3f;
    /// <summary>Arms, hands and head only: allowed while walking slowly and in a passenger seat.</summary>
    public bool UpperBody { get; set; } = true;
    /// <summary>Hands it needs: 0 (nod), 1 (wave) or 2 (clap). Something carried blocks hand emotes.</summary>
    public int Hands { get; set; } = 1;
    /// <summary>Needs a floor under the feet (sitting, leaning): not on EVA or while weightless.</summary>
    public bool NeedsFloor { get; set; }
    /// <summary>Needs a wall within reach (leaning).</summary>
    public bool NeedsWall { get; set; }
    /// <summary>Suit builds that can't do it (TD-088 "light", "heavy", "armored", "none").</summary>
    public List<string> BlockedFor { get; set; } = new();
    /// <summary>Slot on the wheel, clockwise from the top (0 = top).</summary>
    public int Slot { get; set; }
}

/// <summary>All emotes by id, validated on load; also their wheel order.</summary>
public sealed class EmoteCatalog
{
    readonly Dictionary<string, EmoteDefinition> _emotes = new();
    public IReadOnlyCollection<EmoteDefinition> All => _emotes.Values;
    /// <summary>The wheel, clockwise from the top.</summary>
    public IReadOnlyList<EmoteDefinition> Wheel => _emotes.Values.OrderBy(e => e.Slot).ToList();

    public EmoteDefinition this[string id] => _emotes.TryGetValue(id, out var e) ? e : throw new KeyNotFoundException($"Unknown emote '{id}'");
    public EmoteDefinition? Find(string? id) => id != null && _emotes.TryGetValue(id, out var e) ? e : null;

    public void AddJson(string json, string source)
    {
        var e = JsonSerializer.Deserialize<EmoteDefinition>(json, DataJson.Options) ?? throw new InvalidOperationException($"{source}: empty emote");
        string Bad(string what) => $"{source}: emote '{e.Id}' {what}";
        if (string.IsNullOrWhiteSpace(e.Id) || string.IsNullOrWhiteSpace(e.Name) || e.Id.Length > 32) throw new InvalidOperationException($"{source}: an emote needs an id (≤ 32 chars) and a name");
        if (!EmoteDefinition.Motions.Contains(e.Motion)) throw new InvalidOperationException(Bad($"has unknown motion '{e.Motion}'"));
        if (!e.Loop && !(e.DurationS >= 0.5f && e.DurationS <= 30f)) throw new InvalidOperationException(Bad("needs durationS 0.5–30 (or loop)"));
        if (!(e.BlendS >= 0.05f && e.BlendS <= 2f) || (!e.Loop && 2f * e.BlendS > e.DurationS)) throw new InvalidOperationException(Bad("needs blendS 0.05–2, at most half its duration"));
        if (e.Hands is < 0 or > 2) throw new InvalidOperationException(Bad("hands must be 0, 1 or 2"));
        if (e.NeedsWall && !e.NeedsFloor) throw new InvalidOperationException(Bad("needs a wall but no floor"));
        if (e.UpperBody && e.NeedsFloor) throw new InvalidOperationException(Bad("is upper-body but needs a floor (a full-body pose)"));
        if (e.UnknownBuild() is { } bad) throw new InvalidOperationException(Bad($"blocks unknown suit build '{bad}'"));
        if (e.Slot < 0 || e.Slot > 15) throw new InvalidOperationException(Bad("slot must be 0–15"));
        if (_emotes.Values.Any(o => o.Slot == e.Slot)) throw new InvalidOperationException(Bad($"takes wheel slot {e.Slot}, already used"));
        if (!_emotes.TryAdd(e.Id, e)) throw new InvalidOperationException(Bad("is defined twice"));
    }
}

static class EmoteValidation
{
    static readonly string[] Builds = { "light", "heavy", "armored", "none" };
    public static string? UnknownBuild(this EmoteDefinition e) => (e.BlockedFor ?? new()).FirstOrDefault(b => !Builds.Contains(b));
}

/// <summary>Why an emote can't start (or must stop).</summary>
public enum EmoteBlock { None, AtControls, Moving, NoFloor, NoWall, Suit, HandsFull, Busy }

/// <summary>What the body is doing right now, as far as emotes care.</summary>
public readonly record struct EmoteSituation(
    float SpeedMps, bool Weightless, bool AtControls, bool PassengerSeat, bool Thrusting,
    bool Interacting, bool Hurt, bool HandsFull, string SuitBuild, bool WallInReach);

/// <summary>
/// When emotes may play (TD-094). Not at the controls (pilot or gunner seat); in a passenger seat only upper-body ones.
/// Standing still, anything; walking slowly (≤ <see cref="SlowWalkMps"/>), upper-body ones only; faster, none. On EVA or
/// weightless, nothing that needs a floor, and the pack firing stops any. Interacting, getting hurt or something in the
/// hands (for hand emotes) stop them too.
/// </summary>
public static class EmoteRules
{
    public const float StillMps = 0.25f, SlowWalkMps = 1.3f;

    public static EmoteBlock CanStart(EmoteDefinition e, EmoteSituation s)
    {
        if (s.AtControls || (s.PassengerSeat && !e.UpperBody)) return EmoteBlock.AtControls;
        if (s.Interacting || s.Hurt) return EmoteBlock.Busy;
        if (e.NeedsFloor && s.Weightless) return EmoteBlock.NoFloor;
        if (s.Thrusting || s.SpeedMps > (e.UpperBody ? SlowWalkMps : StillMps)) return EmoteBlock.Moving;
        if (e.NeedsWall && !s.WallInReach) return EmoteBlock.NoWall;
        if (e.BlockedFor.Contains(s.SuitBuild)) return EmoteBlock.Suit;
        if (e.Hands > 0 && s.HandsFull) return EmoteBlock.HandsFull;
        return EmoteBlock.None;
    }

    /// <summary>Whether a playing emote must stop now (the same rules, minus what was only checked at the start).</summary>
    public static bool MustEnd(EmoteDefinition e, EmoteSituation s) =>
        CanStart(e, s with { WallInReach = true }) != EmoteBlock.None; // a wall checked at the start stays leaned on

    /// <summary>
    /// The wheel sector a pointer offset selects: <paramref name="count"/> equal sectors clockwise from the top (screen
    /// coordinates, +Y down), or -1 inside the dead zone (nothing picked: releasing there cancels).
    /// </summary>
    public static int Sector(float x, float y, int count, float deadZone)
    {
        if (count <= 0 || !float.IsFinite(x) || !float.IsFinite(y) || x * x + y * y < deadZone * deadZone) return -1;
        float angle = MathF.Atan2(x, -y); // 0 at the top, clockwise positive
        if (angle < 0f) angle += MathF.Tau;
        float width = MathF.Tau / count;
        return (int)((angle + width / 2f) / width) % count;
    }

    /// <summary>
    /// How far into an emote's blend the body is at <paramref name="t"/> s after it started (0..1): in over
    /// <see cref="EmoteDefinition.BlendS"/>, held, and out at the end of a one-shot.
    /// </summary>
    public static float Weight(EmoteDefinition e, float t)
    {
        if (!(t >= 0f)) return 0f;
        float w = MathF.Min(1f, t / e.BlendS);
        if (!e.Loop) w = MathF.Min(w, MathF.Max(0f, (e.DurationS - t) / e.BlendS));
        return w * w * (3f - 2f * w);
    }

    /// <summary>A one-shot has played out.</summary>
    public static bool Finished(EmoteDefinition e, float t) => !e.Loop && t >= e.DurationS;
}
