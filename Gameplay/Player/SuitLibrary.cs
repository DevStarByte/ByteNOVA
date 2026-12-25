using ByteNOVA.Simulation.Crew;
using Godot;

namespace ByteNOVA.Gameplay.Player;

/// <summary>The suits in Data/Suits, loaded once from res:// (works in exported builds too) (TD-088).</summary>
public static class SuitLibrary
{
    static SuitCatalog? _catalog;

    public static SuitCatalog Catalog => _catalog ??= Load();

    public static SuitDefinition Get(string id) => Catalog[id];

    /// <summary>A known player suit, else the starter (an id from a save or a peer may name a suit this build lacks).</summary>
    public static SuitDefinition PlayerSuitOr(string? id) => Catalog.Find(id) is { NpcOnly: false } s ? s : Catalog[SuitCatalog.StarterSuit];

    static SuitCatalog Load()
    {
        var catalog = new SuitCatalog();
        using var dir = DirAccess.Open("res://Data/Suits");
        foreach (var file in dir?.GetFiles() ?? System.Array.Empty<string>())
            if (file.EndsWith(".json"))
                catalog.AddJson(FileAccess.GetFileAsString($"res://Data/Suits/{file}"), file);
        if (!catalog.Contains(SuitCatalog.StarterSuit) || !catalog.Contains(SuitCatalog.StationClothing))
            throw new System.InvalidOperationException("Data/Suits must define the starter suit and the station coverall");
        return catalog;
    }
}
