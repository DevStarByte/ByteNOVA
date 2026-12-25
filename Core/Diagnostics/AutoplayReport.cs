using System;
using System.Linq;
using ByteNOVA.Gameplay.Combat;
using ByteNOVA.Gameplay.Player;
using ByteNOVA.Gameplay.Ships;
using ByteNOVA.Simulation.Ships;
using Godot;

namespace ByteNOVA.Core.Diagnostics;

/// <summary>
/// Balance probe (<c>--autoplay[=seconds]</c>): the same AI pilot the pirates use flies the player's ship, and this
/// prints how the fight goes: kills, deaths, hits and missiles per side. A human should do at least as well as the
/// AI stand-in, so if it dies every few seconds the fight is too hard. After each revival (TD-066: in a station's
/// infirmary, possibly an AU away) the probe puts the stand-in back in the belt, so every run measures its whole length.
/// </summary>
public partial class AutoplayReport : Node
{
    public float DurationS { get; init; } = 180f;
    public float ReportEveryS { get; init; } = 15f;
    /// <summary><c>--autoplay-roam</c> (TD-087): every <see cref="RoamEveryS"/> the stand-in is moved 300 km out (NPC miners go
    /// coarse), back, 2,000 km out (abstract), back, so long runs cross every agent detail level in both directions.</summary>
    public bool Roam { get; init; }
    public const float RoamEveryS = 300f;
    static readonly double[] RoamOutM = { 0, 300_000, 0, 2_000_000 };
    int _roamLeg;
    float _nextRoam = RoamEveryS;

    CombatWorld _combat = null!;
    ShipController _player = null!;
    PlayerRespawn _respawn = null!;
    AiPilot _pilot = null!;
    float _time, _nextReport;
    float _collisionDamage;
    Simulation.Universe.UniversePosition _start;
    int _deathsSeen;
    int _hitsTaken, _hitsDealt, _missilesIn, _missilesOut, _missileHitsIn, _missileHitsOut;

    public override void _Ready()
    {
        var root = GetParent();
        _combat = root.GetNode<CombatWorld>("CombatWorld");
        _player = root.GetNode<ShipController>("PlayerShip");
        _respawn = root.GetNode<PlayerRespawn>("PlayerRespawn");
        var pilot = _pilot = new AiPilot { Ship = _player, Combat = _combat, RespawnSeconds = 1e9f, Name = "AutoplayPilot" };
        root.CallDeferred(Node.MethodName.AddChild, pilot);
        // Open world: pirates stay in their den, so the stand-in patrols there (respawns still happen at the start).
        Callable.From(() => pilot.SetHome(root.GetNode<Node3D>("EnemyShip").GlobalPosition)).CallDeferred();
        _start = World.Universe.WorldOrigin.ToUniverse(_player.GlobalPosition);
        _combat.ShipEventRaised += OnEvent;
        _nextReport = ReportEveryS;
        GD.Print($"AUTOPLAY: AI flies the player's ship for {DurationS:F0} s");
    }

    readonly System.Collections.Generic.Dictionary<ShipController, int> _shots = new();

    /// <summary>Revived at a station: aboard again and back to the start field (shortcut: skips the trip a human would fly).</summary>
    void BackToTheBelt()
    {
        _deathsSeen = _respawn.Deaths;
        var root = GetParent();
        _player.DockedAt?.Toggle(_player);
        var hull = _player.GetNode<ShipInterior>("Hull");
        root.GetNode<PlayerCharacter>("Player").MoveToGrid(hull, hull.SpawnPoint?.Position ?? Vector3.Zero, Vector3.Forward);
        var origin = root.GetNode<World.Universe.WorldOrigin>("WorldOrigin");
        origin.Recenter(_start);
        origin.Place(_player, _start);
        _player.GlobalBasis = Basis.Identity;
        _player.LinearVelocity = Vector3.Zero;
        _player.AngularVelocity = Vector3.Zero;
        _player.ResetPhysicsInterpolation();
        GD.Print($"AUTOPLAY t={_time:F0}s  revived: back to the belt");
    }

    void OnEvent(ShipController ship, ShipEvent e)
    {
        if (e.Kind == ShipEventKind.WeaponFired) _shots[ship] = (_shots.TryGetValue(ship, out var n) ? n : 0) + 1;
        int me = _combat.IdOf(_player);
        bool hit = e.Kind is ShipEventKind.ShieldHit or ShipEventKind.HullHit;
        if (ship == _player && hit && e.SourceId >= 0) _hitsTaken++;
        if (ship == _player && hit && e.SourceId < 0)
        {
            if (e.Amount > 100f)
                GD.Print($"AUTOPLAY ram t={_time:F1}s  {e.Amount:F0} dmg  speed {_player.LinearVelocity.Length():F0}  nearest ship " +
                         $"{_combat.Ships.Where(x => x != _player).Min(x => x.GlobalPosition.DistanceTo(_player.GlobalPosition)):F0} m");
            _collisionDamage += e.Amount;
        }
        else if (ship != _player && hit && e.SourceId == me) _hitsDealt++;
        if (e.Kind == ShipEventKind.MissileLaunched) { if (ship == _player) _missilesOut++; else if (e.TargetId == me) _missilesIn++; }
    }

    public override void _PhysicsProcess(double delta)
    {
        _time += (float)delta;
        if (_respawn.Deaths > _deathsSeen && _respawn.RespawnIn <= 0f) BackToTheBelt();
        if (Roam && _time >= _nextRoam)
        {
            _nextRoam += RoamEveryS;
            _roamLeg = (_roamLeg + 1) % RoamOutM.Length;
            var to = _start + new System.Numerics.Vector3((float)RoamOutM[_roamLeg], 0f, 0f);
            var origin = GetParent().GetNode<World.Universe.WorldOrigin>("WorldOrigin");
            origin.Recenter(to);
            origin.Place(_player, to);
            _player.LinearVelocity = Vector3.Zero;
            _pilot.SetHome(_player.GlobalPosition); // patrol where it is instead of flying 2,000 km home
            GD.Print($"AUTOPLAY t={_time:F0}s  roam: {RoamOutM[_roamLeg] / 1000:F0} km from the belt");
        }
        if (_time < _nextReport) return;
        _nextReport += ReportEveryS;
        var s = _player.State;
        GD.Print($"AUTOPLAY t={_time,5:F0}s  kills {_respawn.Kills}  deaths {_respawn.Deaths}  hits dealt {_hitsDealt}  taken {_hitsTaken}  " +
                 $"missiles out {_missilesOut} in {_missilesIn}  collision dmg {_collisionDamage:F0}  player shield {s.ShieldCharge:F0} hull {s.HullHealth:P0} cabin {(s.Atmosphere?.PressurePa ?? 0f) / 1000f:F0} kPa");
        foreach (var ship in _combat.Ships.Where(x => x != _player))
            GD.Print($"    {ship.Name,-11} {(ship.State.Destroyed || !ship.Visible ? "DOWN" : "up  ")} range {ship.GlobalPosition.DistanceTo(_player.GlobalPosition),7:F0} m  " +
                     $"speed {ship.LinearVelocity.Length(),5:F0}  lock {ship.State.Sensors.LockStatus,-8} contacts {ship.State.Sensors.Contacts.Count}  hull {ship.State.HullHealth:P0}  ammo {ship.State.Weapons.Sum(w => w.Ammo)}  shots {(_shots.TryGetValue(ship, out var n) ? n : 0)}");
        GD.Print($"    player      speed {_player.LinearVelocity.Length(),5:F0}  lock {s.Sensors.LockStatus,-8} contacts {s.Sensors.Contacts.Count}  ammo {s.Weapons.Sum(w => w.Ammo)}  shots {(_shots.TryGetValue(_player, out var pn) ? pn : 0)}  sensors {s.Components.First(c => c.Slot == "sensors").Health:P0}  " +
                 $"fuel {s.Propellant:F0} kg  from home {_pilot.FromHomeM:F0} m  engaged {_pilot.Engaged}  maneuver {_pilot.Maneuver}  command {_player.Command.Translation}");
        if (GetParent().GetNodeOrNull<World.Agents.AgentDirector>("AgentDirector") is { } agents) // TD-087: the autonomous economy
        {
            var flown = agents.Pilots.Where(p => p.Agent != null).ToList();
            bool sound = flown.Select(p => p.Agent).Distinct().Count() == flown.Count
                         && agents.Miners.All(m => (m.Level == Simulation.Agents.AgentLevel.Full) == (agents.PilotOf(m) != null))
                         && agents.Miners.All(m => double.IsFinite(m.Position.X) && m.Hold.UsedM3 <= m.Hold.CapacityM3 + 1e-6 && m.Ship.Propellant >= 0);
            var eco = agents.Economy;
            double worst = eco.Markets.Values.SelectMany(mk => mk.Goods.Select(g => mk.MidPrice(g.Commodity) / eco.Data.Commodity(g.Commodity).BasePrice)).Max();
            // Every kg the rocks lost was loaded by a miner: in the model (MinedKg) or by a physical ship's laser.
            double rockLoaded = 0;
            var sectors = GetParent().GetNode<World.Universe.SectorStreamer>("SectorStreamer"); // every field with cut rocks, loaded or not (TD-084)
            foreach (var (fieldId, cut) in sectors.Map.CaptureCut())
            {
                var rocks = sectors.Field(fieldId)!;
                rockLoaded += cut.Sum(c => c.Value * rocks.Rocks[c.Key].Fractions.Values.Sum());
            }
            double minersLoaded = agents.Miners.Sum(m => m.MinedKg) + agents.Pilots.Sum(p => p.LoadedKg);
            sound &= Math.Abs(rockLoaded - minersLoaded) < 1 + 1e-6 * rockLoaded;
            GD.Print($"    agents      rocks gave {rockLoaded / 1000:F3} t, miners loaded {minersLoaded / 1000:F3} t");
            GD.Print($"    agents      promotions {agents.Promotions}  demotions {agents.Demotions}  lost {agents.Losses}  books {(sound ? "OK" : "BROKEN")}  " +
                     $"dearest good {worst:F2}× base  pirate stash {eco.PirateStash.MassKg / 1000:F1} t");
            foreach (var m in agents.Miners) GD.Print($"    {agents.Describe(m)}");
            if (agents.Factions is { } war) // TD-091: the factions' books and every warship's level
            {
                var bound = agents.WarPool.Where(p => p.Bound).ToList();
                bool warSound = war.Forces.Values.All(f => f.BooksBalance) && bound.Count == war.Ships.Count(s => agents.IsBound(s))
                                && war.Ships.All(s => (s.Level == Simulation.Agents.AgentLevel.Full) == agents.IsBound(s) && double.IsFinite(s.Position.X))
                                && System.Math.Abs(war.StolenTonnes - (war.FencedTonnes + eco.PirateStash.Goods.Sum(eco.PirateStash.Tonnes) + war.LoadedTonnes)) < 1e-6 * System.Math.Max(1, war.StolenTonnes);
                GD.Print($"    factions    books {(warSound ? "OK" : "BROKEN")}  promotions {agents.WarPromotions}  demotions {agents.WarDemotions}  raids {war.Raids}  beaten off {war.RaidsBeaten}  strikes {war.Strikes}  " +
                         $"stolen {war.StolenTonnes:F1} t = fenced {war.FencedTonnes:F1} + stash + loaded {war.LoadedTonnes:F1}");
                foreach (var f in war.Forces.Values)
                    GD.Print($"    {f.Id,-17} {f.Ships.Count} ships ({string.Join(" ", f.Ships.Select(s => $"{s.Level.ToString()[0]}:{s.Task}"))})  built {f.Built} lost {f.Lost} kills {f.Kills}  {f.Treasury:F0} cr  {f.Posture}");
            }
        }
        if (_time >= DurationS) GetTree().Quit(0);
    }
}
