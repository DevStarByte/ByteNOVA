using System.Linq;
using ByteNOVA.Gameplay.Player;
using ByteNOVA.Gameplay.Ships;
using ByteNOVA.Simulation.Economy;
using Godot;

namespace ByteNOVA.Gameplay.Interaction;

/// <summary>
/// The deck hatch over a vessel's cargo bay (TD-083): take a crate out of its real hold, or stow the one you carry.
/// Under deck gravity a person only lifts a small load (<see cref="Salvage.CrateTonnesAt"/>); weightless, a 0.5 t crate.
/// Taking from another faction's ship or wreck is robbery.
/// </summary>
public partial class CargoAccess : Interactable
{
    /// <summary>The vessel: a <see cref="ShipController"/> or a <see cref="Wreck"/>.</summary>
    [Export] public RigidBody3D Ship { get; set; } = null!;

    public override void _Process(double delta)
    {
        var hold = BayHold;
        Prompt = hold == null ? "Cargo bay" : hold.UsedM3 <= 0 ? "Cargo bay (empty): stow a crate" : $"Cargo bay ({hold.Goods.Sum(hold.Tonnes):0.##} t): take or stow a crate";
    }

    string Faction => Ship switch { Wreck w => w.Faction, ShipController s => s.Faction, _ => Simulation.Factions.Reputation.Player };

    /// <summary>The hold of record: a wreck's own, a traffic ship's trader's, otherwise the ship's.</summary>
    public CargoHold? BayHold => Ship switch
    {
        Wreck w => w.Hold,
        ShipController s => GetTree().CurrentScene.GetNodeOrNull<World.Economy.TrafficController>("TrafficController")?.Pilots.FirstOrDefault(p => p.Ship == s) is { TraderName: { } name }
                            && Economy?.Traders.FirstOrDefault(t => t.Name == name) is { } trader ? trader.Hold : s.State.Cargo,
        _ => null,
    };

    World.Economy.EconomyWorld? Economy => GetTree().GetFirstNodeInGroup(World.Economy.EconomyWorld.Group) as World.Economy.EconomyWorld;

    public override void Interact(PlayerCharacter player)
    {
        var eva = player.Eva;
        if (BayHold is not { } hold || Economy is not { } economy) return;
        if (eva.Carried is { } held)
        {
            if (Salvage.Stow(hold, held, economy.Data)) { eva.Carry(null); eva.Notice = $"Stowed {held.Tonnes:0.###} t of {held.Good}"; }
            else eva.Notice = $"No room for the {held.Good}";
            return;
        }
        if (Salvage.TakeCrate(hold, economy.Data, Salvage.CrateTonnesAt(player.Interior.BaseGravity)) is not { } crate) { eva.Notice = "The hold is empty"; return; }
        eva.Carry(crate);
        eva.Notice = "";
        if (Faction != Simulation.Factions.Reputation.Player && Ship != player.OwnShip && GetTree().GetFirstNodeInGroup(Combat.CombatWorld.WorldGroup) is Combat.CombatWorld combat)
            combat.Reputation.PlayerRobbed(Faction);
    }
}
