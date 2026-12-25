using ByteNOVA.Gameplay.Ships;
using ByteNOVA.World.Stations;
using Godot;

namespace ByteNOVA.World.Planets;

/// <summary>
/// A landable planet site (a station fixed on a body's surface): a landing pad, a walkable base grid with a trade
/// terminal and theme props (Ores minehead, Veyra colony, Tull ice works). The site is anchored like a station, so
/// docking, trade, respawn and saves treat it as one; it does not orbit (the planet's frame is already non-rotating).
/// </summary>
public partial class PlanetSite : OrbitalAnchor
{
    /// <summary>What the site looks like and offers: "mining", "colony" or "ice" (see <see cref="PlanetSurfaceBuilder"/>).</summary>
    [Export] public string Theme { get; set; } = "mining";
    /// <summary>Large sign over the base.</summary>
    [Export] public string SiteTitle { get; set; } = "LANDING SITE";
    /// <summary>One line about what is here (shown on the sign).</summary>
    [Export] public string SiteDetail { get; set; } = "";
    /// <summary>Deck gravity on the base grid, m/s² (the body's surface gravity).</summary>
    [Export] public float SiteGravity { get; set; } = 9.81f;

    public override void _Ready()
    {
        OnSurface = true;
        if (GetNodeOrNull<ShipInterior>("Base/Hull") is { } hull) hull.DeckGravity = SiteGravity;
    }
}
