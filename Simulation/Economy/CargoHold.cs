using System;
using System.Collections.Generic;
using System.Linq;

namespace ByteNOVA.Simulation.Economy;

/// <summary>A ship's cargo: tonnes per commodity, limited by hold volume; its mass rides with the ship.</summary>
public sealed class CargoHold
{
    readonly Dictionary<string, (double Tonnes, double VolumePerTonne)> _goods = new();
    public double CapacityM3 { get; }

    public CargoHold(double capacityM3) => CapacityM3 = Math.Max(0, capacityM3);

    public IEnumerable<string> Goods => _goods.Where(g => g.Value.Tonnes > 1e-9).Select(g => g.Key);
    public double Tonnes(string id) => _goods.TryGetValue(id, out var g) ? g.Tonnes : 0;
    public double UsedM3 => _goods.Values.Sum(g => g.Tonnes * g.VolumePerTonne);
    public double FreeM3 => CapacityM3 - UsedM3;
    public float MassKg => (float)(_goods.Values.Sum(g => g.Tonnes) * 1000);

    internal void Add(CommodityDefinition good, double tonnes)
    {
        _goods[good.Id] = (Tonnes(good.Id) + tonnes, good.VolumePerTonneM3);
    }

    internal void Remove(CommodityDefinition good, double tonnes)
    {
        _goods[good.Id] = (Math.Max(0, Tonnes(good.Id) - tonnes), good.VolumePerTonneM3);
    }
}
