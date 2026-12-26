using ByteNOVA.Simulation.Economy;
using ByteNOVA.Simulation.Ships;
using Godot;

namespace ByteNOVA.Gameplay.Ships.Brands.Tarnholt;

/// <summary>Lets <c>Tools/tarnholt_check.gd</c> set a ship's mode, trigger and hold, and read what the moving parts did.</summary>
public partial class TarnholtProbe : Node
{
    public void Set(ShipController ship, bool mining, bool trigger, float fill)
    {
        var s = ship.State;
        s.SetMode(mining ? ShipMode.Mining : ShipMode.Flight);
        s.MiningLaserOn = trigger;
        var ore = new CommodityDefinition { Id = "ore", VolumePerTonneM3 = 0.4f };
        s.Cargo.Add(ore, fill * s.Cargo.CapacityM3 / 0.4 - s.Cargo.Tonnes("ore"));
    }

    public int Lit(Node ship) => ship.GetNode<BinGauges>("BinGauges").LitCount;
    public float Jaw(Node ship) => ship.GetNode<CutterRig>("CutterRig").Jaw;
    public float Rolls(Node ship) => ship.GetNode<CutterRig>("CutterRig").RollSpeed;
}
