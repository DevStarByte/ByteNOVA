using System;
using ByteNOVA.Gameplay.Player;
using ByteNOVA.Simulation.Crew;
using Godot;

namespace ByteNOVA.Networking.Replication;

/// <summary>Crew bodies seen by others: the same <see cref="SuitBody"/> the player sees of themself (TD-082).</summary>
public static class CrewBody
{
    /// <summary>Capsule centre above the feet, m (the 1.8 m crew/player capsule).</summary>
    public const float CentreHeight = 0.9f;

    /// <summary>Creates a crew body for this character in their own suit (an unknown suit id draws the starter suit).</summary>
    public static SuitBody Create(Simulation.Crew.CharacterProfile who) =>
        new(SuitLibrary.PlayerSuitOr(who.SuitId), who) { TopLevel = true };

    /// <summary>Redresses a body when a crew entry says they changed suits or look (rare: compare first).</summary>
    public static void Match(SuitBody body, ShipSnapshot.CrewEntry c)
    {
        var who = c.Look();
        if (body.Suit.Id != SuitLibrary.PlayerSuitOr(c.SuitId).Id) body.Dress(SuitLibrary.PlayerSuitOr(c.SuitId));
        var now = body.Who;
        if (now.HeightM != who.HeightM || MathF.Abs(now.Build - who.Build) > 0.003f || now.HeadShape != who.HeadShape || now.SkinTone != who.SkinTone
            || now.HairStyle != who.HairStyle || now.HairColor != who.HairColor)
            body.Shape(who);
    }

    /// <summary>World transform for a crew body whose capsule centre is <paramref name="centre"/> (ship-local) facing <paramref name="yaw"/>.</summary>
    public static Transform3D Place(SuitBody body, Transform3D ship, Vector3 centre, float yaw)
    {
        // Seated entries give the seat eye minus the standing eye height; everyone else the capsule centre.
        float eyeAbove = body.Pose == SuitBody.Stance.Seated ? 0.75f : body.Eye.Y - CentreHeight;
        return ship * new Transform3D(new Basis(Vector3.Up, yaw), centre + Vector3.Up * eyeAbove).TranslatedLocal(-body.Eye);
    }

    /// <summary>This body's emote as a crew entry carries it: id and host start time (none while blending out).</summary>
    public static ShipSnapshot.CrewEntry WithEmote(ShipSnapshot.CrewEntry c, SuitBody body, double hostTime) =>
        body.EmotePlaying && body.Emote is { } e ? c with { EmoteId = e.Id, EmoteStartS = hostTime - body.EmoteElapsed } : c;

    /// <summary>Plays (or stops) the emote a crew entry says, joining it as far in as the host is (TD-094).</summary>
    public static void MatchEmote(SuitBody body, ShipSnapshot.CrewEntry c, double hostNow)
    {
        if (EmoteLibrary.Catalog.Find(c.EmoteId) is not { } emote) { if (body.EmotePlaying) body.StopEmote(); return; }
        float elapsed = (float)(hostNow - c.EmoteStartS);
        if (EmoteRules.Finished(emote, elapsed)) return;
        bool playingIt = body.EmotePlaying && body.Emote?.Id == emote.Id;
        if (!playingIt || MathF.Abs(body.EmoteElapsed - elapsed) > 0.25f) body.PlayEmote(emote, elapsed); // start, or resync after a hitch
    }

    /// <summary>Applies a replicated crew entry's pose to a body (reach target arrives ship-local).</summary>
    public static void ApplyPose(SuitBody body, ShipSnapshot.CrewEntry c, Transform3D bodyToShip)
    {
        body.Pose = (SuitBody.Stance)Math.Min(c.Pose, ShipSnapshot.MaxPose);
        body.Pitch = c.Pitch;
        body.Carry = (SuitBody.CarryKind)Math.Min(c.Carry, ShipSnapshot.MaxCarry);
        body.Reach = c.HasReach ? bodyToShip.AffineInverse() * new Vector3(c.ReachX, c.ReachY, c.ReachZ) : null;
    }
}
