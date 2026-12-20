using System.Collections.Generic;
using System.Linq;
using ByteNOVA.Simulation.Economy;
using Godot;

namespace ByteNOVA.World.Economy;

/// <summary>Every market in the system, running on game time whether or not the player is near; and the player's account.</summary>
public partial class EconomyWorld : Node
{
    public const string Group = "economy";

    [Export] public string DataPath { get; set; } = "res://Data/Economy/halden_economy.json";
    [Export] public long StartingCredits { get; set; } = 5000;

    public EconomyData Data { get; private set; } = null!;
    public Account Account { get; private set; } = null!;
    readonly Dictionary<string, Market> _markets = new();

    public override void _EnterTree()
    {
        AddToGroup(Group);
        using var file = FileAccess.Open(DataPath, FileAccess.ModeFlags.Read);
        Data = EconomyData.FromJson(file.GetAsText(), DataPath);
        foreach (var m in Data.Markets) _markets[m.Id] = new Market(m, Data);
        Account = new Account(StartingCredits);
    }

    public Market? Market(string id) => _markets.GetValueOrDefault(id);

    public override void _PhysicsProcess(double delta)
    {
        foreach (var market in _markets.Values) market.Tick(delta);
    }
}
