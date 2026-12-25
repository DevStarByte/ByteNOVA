using System;
using System.Collections.Generic;
using System.Linq;

namespace ByteNOVA.Simulation.Crew;

/// <summary>
/// Who the player is (TD-088): name and body, chosen in the character creator, saved with the world (v7) and sent to co-op
/// peers so they see the same person. The suit worn and the suits owned live here too. Values are plain numbers and indices
/// (the look's palettes belong to presentation); <see cref="Sanitized"/> clamps anything from a save or the network.
/// </summary>
public sealed class CharacterProfile
{
    public const float MinHeightM = 1.55f, MaxHeightM = 2.00f;
    public const int HeadShapes = 4, SkinTones = 8, HairStyles = 5, HairColors = 8, MaxNameLength = 32;

    public string Name { get; set; } = "Pilot";
    public float HeightM { get; set; } = 1.78f;
    /// <summary>0 slim … 1 heavy-set: frame width and mass.</summary>
    public float Build { get; set; } = 0.4f;
    /// <summary>0 round, 1 long, 2 broad, 3 angular.</summary>
    public int HeadShape { get; set; }
    public int SkinTone { get; set; } = 3;
    /// <summary>0 shaved, 1 buzz, 2 short, 3 tied back, 4 long.</summary>
    public int HairStyle { get; set; } = 2;
    public int HairColor { get; set; } = 1;
    /// <summary>The suit worn now.</summary>
    public string SuitId { get; set; } = SuitCatalog.StarterSuit;
    /// <summary>Suits the player owns (kept in their lockers).</summary>
    public List<string> OwnedSuits { get; set; } = new() { SuitCatalog.StarterSuit };

    /// <summary>Body mass, kg: height² × a body-mass index from 20 (slim) to 29 (heavy-set).</summary>
    public float BodyMassKg => (20f + 9f * Build) * HeightM * HeightM;

    /// <summary>
    /// A copy with every value in range: unknown suits fall back to the starter, the worn suit is always owned, the name is
    /// trimmed and printable. Used on load, on what peers send, and on what the creator produces.
    /// </summary>
    public CharacterProfile Sanitized(SuitCatalog? suits = null)
    {
        static float Clamp(float v, float min, float max, float fallback) => float.IsFinite(v) ? Math.Clamp(v, min, max) : fallback;
        static int Index(int v, int count) => v >= 0 && v < count ? v : 0;
        bool Known(string? id) => !string.IsNullOrEmpty(id) && (suits == null ? id.Length <= 64 : suits.Find(id) is { NpcOnly: false });
        var owned = (OwnedSuits ?? new()).Where(Known).Distinct().Take(64).ToList();
        string worn = Known(SuitId) ? SuitId : SuitCatalog.StarterSuit;
        if (!owned.Contains(SuitCatalog.StarterSuit)) owned.Insert(0, SuitCatalog.StarterSuit);
        if (!owned.Contains(worn)) owned.Add(worn);
        string name = new string((Name ?? "").Where(c => !char.IsControl(c)).Take(MaxNameLength).ToArray()).Trim();
        return new CharacterProfile
        {
            Name = name.Length > 0 ? name : "Pilot",
            HeightM = Clamp(HeightM, MinHeightM, MaxHeightM, 1.78f), Build = Clamp(Build, 0f, 1f, 0.4f),
            HeadShape = Index(HeadShape, HeadShapes), SkinTone = Index(SkinTone, SkinTones),
            HairStyle = Index(HairStyle, HairStyles), HairColor = Index(HairColor, HairColors),
            SuitId = worn, OwnedSuits = owned,
        };
    }

    /// <summary>Same person and wardrobe.</summary>
    public bool SameAs(CharacterProfile o) =>
        Name == o.Name && HeightM == o.HeightM && Build == o.Build && HeadShape == o.HeadShape && SkinTone == o.SkinTone
        && HairStyle == o.HairStyle && HairColor == o.HairColor && SuitId == o.SuitId && OwnedSuits.SequenceEqual(o.OwnedSuits);
}
