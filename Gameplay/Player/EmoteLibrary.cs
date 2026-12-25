using ByteNOVA.Simulation.Crew;
using Godot;

namespace ByteNOVA.Gameplay.Player;

/// <summary>The emotes in Data/Emotes, loaded once from res:// (TD-094).</summary>
public static class EmoteLibrary
{
    static EmoteCatalog? _catalog;

    public static EmoteCatalog Catalog => _catalog ??= Load();

    static EmoteCatalog Load()
    {
        var catalog = new EmoteCatalog();
        using var dir = DirAccess.Open("res://Data/Emotes");
        foreach (var file in dir?.GetFiles() ?? System.Array.Empty<string>())
            if (file.EndsWith(".json"))
                catalog.AddJson(FileAccess.GetFileAsString($"res://Data/Emotes/{file}"), file);
        return catalog;
    }
}
