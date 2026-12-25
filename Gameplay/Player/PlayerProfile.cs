using System;
using System.Text.Json;
using ByteNOVA.Simulation.Crew;
using ByteNOVA.Simulation.Ships;
using Godot;

namespace ByteNOVA.Gameplay.Player;

/// <summary>
/// The character the player made (TD-088), between the creator and the game: kept in user://character.json so it survives
/// restarts, and written into the world save (v7) with the rest of the world. A world save's character wins on load.
/// </summary>
public static class PlayerProfile
{
    const string Path = "user://character.json";
    static CharacterProfile? _current;

    /// <summary>The character to play now (the saved one, or a default until the creator has run).</summary>
    public static CharacterProfile Current
    {
        get => _current ??= Load() ?? new CharacterProfile();
        set => _current = value.Sanitized(SuitLibrary.Catalog);
    }

    /// <summary>Whether a character has been made (the menu sends a first game through the creator).</summary>
    public static bool Exists => FileAccess.FileExists(Path);

    public static void Save()
    {
        try
        {
            ShipSave.WriteAtomic(ProjectSettings.GlobalizePath(Path), JsonSerializer.Serialize(Current, DataJson.Options));
        }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException)
        {
            GD.PushWarning($"[character] not saved: {ex.Message}");
        }
    }

    static CharacterProfile? Load()
    {
        if (!FileAccess.FileExists(Path)) return null;
        try
        {
            return JsonSerializer.Deserialize<CharacterProfile>(FileAccess.GetFileAsString(Path), DataJson.Options)?.Sanitized(SuitLibrary.Catalog);
        }
        catch (JsonException ex)
        {
            GD.PushWarning($"[character] {Path} unreadable, using a default character: {ex.Message}");
            return null;
        }
    }
}
