using System.Linq;
using ByteNOVA.Gameplay.Ships;
using Godot;

namespace ByteNOVA.World.Stations;

/// <summary>Wall screen in a station's operations room: name, pad status, where the station is. Read-only, 2 Hz.</summary>
public partial class OperationsDisplay : Label3D
{
    [Export] public DockingPort Port { get; set; } = null!;
    double _since = 1;

    public override void _Process(double delta)
    {
        _since += delta;
        if (_since < 0.5) return;
        _since = 0;
        // The station scene sits under its OrbitalAnchor.
        if (Owner?.GetParent() is not OrbitalAnchor anchor) return;
        string where;
        if (anchor.Body == OrbitalAnchor.Belt) where = "in the Kessin belt";
        else
        {
            var body = anchor.System.System.Body(anchor.Body);
            where = body == null
                ? $"above {anchor.Body.ToUpperInvariant()}"
                : $"{(anchor.OffsetM.Length() - body.RadiusM) / 1000:N0} km above {body.Name.ToUpperInvariant()}";
        }
        string pad = Port.Docked is { } ship ? $"{ship.State.Definition.Model.ToUpperInvariant()}  CLAMPED" : "EMPTY";
        int minutes = (int)(anchor.System.TimeS / 60);
        var text = $"{anchor.DisplayName.ToUpperInvariant()}  OPERATIONS\n" +
                   $"PAD 1      {pad}\n" +
                   $"STATION    {where}\n" +
                   $"CLOCK      T+{minutes / 60:D2}:{minutes % 60:D2}\n\nTRAFFIC";
        if (GetTree().GetFirstNodeInGroup(Economy.EconomyWorld.Group) is Economy.EconomyWorld eco)
            foreach (var t in eco.Traders)
            {
                if (t.State == Simulation.Economy.Trader.TraderState.Docked && t.Location == anchor.MarketId)
                    text += $"\n{t.Name.ToUpperInvariant(),-18} DOCKED   departs in {t.SecondsLeft / 60:F0} min";
                else if (t.Destination == anchor.MarketId)
                    text += $"\n{t.Name.ToUpperInvariant(),-18} INBOUND  {t.Hold.Goods.Sum(g => t.Hold.Tonnes(g)):F0} t {t.Carrying}, {t.SecondsLeft / 60:F0} min";
            }
        if (GetTree().GetFirstNodeInGroup(Economy.EconomyWorld.Group) is Economy.EconomyWorld world)
            foreach (var t in world.Traders.Where(t => t.LastRaidedRoute?.Split('>').Contains(anchor.MarketId) == true))
                text += $"\n{t.Name.ToUpperInvariant(),-18} RAIDED   {t.LastRaidedRoute!.Replace(">", " to ")} ({t.TimesRaided}x)";
        // The belt's war on the station board (TD-091): fleet strength and the latest news, as traffic control hears it.
        if (GetTree().GetFirstNodeInGroup(Agents.AgentDirector.Group) is Agents.AgentDirector { Factions: { } war })
        {
            var a = war.Authority; var p = war.Pirates;
            text += $"\n\nSECURITY   {a?.Ships.Count ?? 0} AUTHORITY PATROLS{(a?.Posture == Simulation.Agents.Posture.Strike ? " (STRIKE ON THE DEN)" : "")}  ·  " +
                    $"{p?.Ships.Count ?? 0} PIRATE SHIPS{(p?.Posture == Simulation.Agents.Posture.LieLow ? " (QUIET)" : "")}";
            foreach (var (at, line) in war.News.TakeLast(3).Reverse())
                text += $"\nT+{(int)(at / 3600):D2}h  {line}";
        }
        // NPC miners working out of this station (TD-087): where each is and how full, as the claim's own traffic control sees it.
        if (GetTree().GetFirstNodeInGroup(Agents.AgentDirector.Group) is Agents.AgentDirector agents && agents.Miners.Any(m => m.Home == anchor.MarketId))
        {
            text += "\n\nMINING";
            foreach (var m in agents.Miners.Where(m => m.Home == anchor.MarketId))
            {
                string doing = m.Phase switch
                {
                    Simulation.Agents.MinerAgent.MinerPhase.Docked => $"DOCKED   departs in {m.SecondsLeft / 60:F0} min",
                    Simulation.Agents.MinerAgent.MinerPhase.Outbound => $"OUTBOUND to rock {m.TargetRock}",
                    Simulation.Agents.MinerAgent.MinerPhase.Mining => $"CUTTING  rock {m.TargetRock}, hold {m.Hold.UsedM3 / m.Hold.CapacityM3:P0}",
                    _ => $"INBOUND  {m.Hold.Goods.Sum(g => m.Hold.Tonnes(g)):F1} t ore and ice{(m.Towed ? ", under tow" : "")}",
                };
                text += $"\n{m.Name.ToUpperInvariant(),-18} {doing}{(m.TimesRaided > 0 ? $"  (raided {m.TimesRaided}x)" : "")}";
            }
        }
        Text = text;
    }
}
