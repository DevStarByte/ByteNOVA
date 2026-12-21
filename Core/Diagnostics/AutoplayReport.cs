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
        if (_time >= DurationS) GetTree().Quit(0);
    }
}
