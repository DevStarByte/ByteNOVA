using System.Collections.Generic;
using ByteNOVA.Simulation.Universe;
using Godot;

namespace ByteNOVA.World.Universe;

/// <summary>
/// A piece of space simulated around one group of players (TD-092). Godot's physics is single precision, so players far
/// apart can't share one engine origin: each group gets its own physics world (a <see cref="SubViewport"/> with its own
/// World3D that draws nothing) and its own floating origin. The main bubble is the game scene itself, round the local
/// player; it is the only one in single player and on a co-op client.
/// Coordinates of nodes in different bubbles must never be compared: ask <see cref="WorldOrigin.Together"/> first.
/// </summary>
public sealed class Bubble
{
    /// <summary>Where this bubble's world-space nodes live in the tree.</summary>
    public Node Root { get; internal set; } = null!;
    /// <summary>Universe position of this bubble's engine origin.</summary>
    public UniversePosition Offset { get; internal set; }
    /// <summary>The people this bubble follows; the first one's vessel (or suit) is what the origin rides with. Empty for the main bubble, which follows the local player.</summary>
    public List<Gameplay.Player.PlayerCharacter> People { get; } = new();

    /// <summary>The body the local frame rides with, or null (<see cref="GravityField"/>).</summary>
    public StarSystem.BodyDefinition? Frame { get; internal set; }
    internal UniversePosition LastFocus;
    internal bool HasLast;

    public bool IsMain => this == WorldOrigin.Main;
}
