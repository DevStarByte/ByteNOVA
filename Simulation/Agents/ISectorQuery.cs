using System;
using ByteNOVA.Simulation.Mining;
using ByteNOVA.Simulation.Universe;

namespace ByteNOVA.Simulation.Agents;

/// <summary>
/// What sector streaming (TD-084, <c>World.Universe.SectorStreamer</c> implements it) tells agent LOD (TD-087). A sector is one asteroid
/// field (sector id == field id). Streaming owns loading by place; agents never spawn or free field nodes, streaming never
/// spawns, parks or frees AI ships.
/// </summary>
public interface ISectorQuery
{
    /// <summary>A ship placed here gets full physics now (inside the streaming bubble around the player).</summary>
    bool IsLoaded(UniversePosition p);
    /// <summary>A field's rock state, loaded or not. Don't cache across unloads: an untouched field may be rebuilt.</summary>
    RockField? Field(string fieldId);
    /// <summary>Where a rock's centre is, exact.</summary>
    UniversePosition RockPosition(string fieldId, int index);
    /// <summary>Raised after a field is in the tree with its colliders, and before it is freed.</summary>
    event Action<string>? SectorLoaded, SectorUnloaded;
}

/// <summary>How much of an AI agent is simulated (TD-087).</summary>
public enum AgentLevel
{
    /// <summary>A real ship under Godot physics, flown with ship controls.</summary>
    Full,
    /// <summary>Same star system, out of the physics bubble: kinematic legs sampled every second, position always known.</summary>
    Coarse,
    /// <summary>Far away: the same deterministic model stepped from event to event in big steps (an economic simulation).</summary>
    Abstract,
}

public static class AgentLod
{
    /// <summary>Beyond this from the player an agent is abstract, m.</summary>
    public const double CoarseRangeM = 1_000_000;

    /// <summary>The level an agent at <paramref name="at"/> should have (Full only where it can fly physically).</summary>
    public static AgentLevel Classify(UniversePosition at, UniversePosition player, ISectorQuery sectors, bool canFly) =>
        canFly && sectors.IsLoaded(at) ? AgentLevel.Full
        : at.DistanceTo(player) <= CoarseRangeM ? AgentLevel.Coarse
        : AgentLevel.Abstract;
}
