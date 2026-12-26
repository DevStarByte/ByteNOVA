using System.Linq;
using System.Reflection;
using ByteNOVA.Gameplay.Player;
using Godot;

namespace ByteNOVA.Gameplay.Ships;

/// <summary>
/// The player flies one ship at a time (TD-086). The hulls the player can own are in the scene from the start (so the
/// combat world, origin and co-op know them); all but the current one are parked out of play. <see cref="Board"/>
/// makes another hull the player's ship: every scene-level system that served the old ship (input, HUD, navigation,
/// respawn, save, suit, audio, co-op sync) is pointed at the new one, and the old one is parked.
/// </summary>
public partial class PlayerShipSwap : Node
{
    public const string Group = "player_ship_swap";

    [Export] public PlayerCharacter Player { get; set; } = null!;
    /// <summary>Every hull the player can fly; the first is where a new game starts.</summary>
    [Export] public ShipController[] Hulls { get; set; } = System.Array.Empty<ShipController>();

    public ShipController Current => Player.OwnShip;

    public override void _EnterTree() => AddToGroup(Group);

    public override void _Ready()
    {
        foreach (var hull in Hulls.Where(h => h != Player.OwnShip)) Park(hull);
    }

    /// <summary>The parked hull of this ship model, if the player can fly one.</summary>
    public ShipController? Hull(string definitionId) => Hulls.FirstOrDefault(h => h.State?.Definition.Id == definitionId);

    public static PlayerShipSwap? Of(Node node) => node.GetTree().GetFirstNodeInGroup(Group) as PlayerShipSwap;

    readonly System.Collections.Generic.Dictionary<(Node Pilot, string Model), ShipController> _pool = new();

    /// <summary>
    /// The hull an AI pilot flies for a ship of this model: the one it has if that fits, else one of its own, made on first use
    /// and kept (combat ids must stay stable). The pilot parks its current hull before it asks.
    /// </summary>
    public ShipController PoolHull(Node pilot, ShipController current, string model)
    {
        if (current.State.Definition.Id == model || Hull(model) is not { } like) return current;
        _pool[(pilot, current.State.Definition.Id)] = current;
        if (_pool.TryGetValue((pilot, model), out var ship)) return ship;
        ship = GD.Load<PackedScene>(like.SceneFilePath).Instantiate<ShipController>();
        ship.Name = $"{pilot.Name}_{model}";
        ship.DefinitionPath = like.DefinitionPath;
        ship.Faction = current.Faction;
        GetParent().AddChild(ship, forceReadableName: true);
        ((Combat.CombatWorld)GetTree().GetFirstNodeInGroup(Combat.CombatWorld.WorldGroup)).Register(ship);
        return _pool[(pilot, model)] = ship;
    }

    /// <summary>Makes <paramref name="next"/> the player's ship (no-op if it already is). It stays where it is; place it after.</summary>
    public void Board(ShipController next)
    {
        var old = Player.OwnShip;
        if (next == old) return;
        Unpark(next);
        // shortcut: retargets every scene-level `Ship` property that pointed at the old hull by reflection; give systems
        // an explicit "player ship changed" signal if one ever caches ship-derived state beyond its Ship reference.
        foreach (var node in GetParent().FindChildren("*", "", true, false))
        {
            if (InsideShip(node)) continue; // a ship's own seats and screens keep their ship
            var property = node.GetType().GetProperty("Ship", BindingFlags.Public | BindingFlags.Instance);
            if (property?.PropertyType == typeof(ShipController) && property.CanWrite && property.GetValue(node) == old) property.SetValue(node, next);
        }
        Player.TakeShip(next);
        old.DockedAt?.Toggle(old);
        Park(old);
        GD.Print($"[ship] now flying the {next.State.Definition.Model}");
    }

    static bool InsideShip(Node node)
    {
        for (var n = node.GetParent(); n != null; n = n.GetParent())
            if (n is ShipController) return true;
        return node is ShipController;
    }

    /// <summary>
    /// Out of play: hidden, no physics or processing (it keeps its state), and out of the floating origin's hands
    /// (it must neither shift nor be parked and later unparked by it; it is placed when boarded).
    /// </summary>
    public void Park(ShipController ship)
    {
        ship.Command = default;
        Origin?.Release(ship);
        ship.RemoveFromGroup(World.Universe.WorldOrigin.Group);
        ship.Visible = false;
        ship.ProcessMode = ProcessModeEnum.Disabled;
    }

    void Unpark(ShipController ship)
    {
        Origin?.Release(ship);
        ship.AddToGroup(World.Universe.WorldOrigin.Group);
        ship.Visible = true;
        ship.ProcessMode = ProcessModeEnum.Inherit;
    }

    World.Universe.WorldOrigin? Origin => GetParent().GetNodeOrNull<World.Universe.WorldOrigin>("WorldOrigin");
}
