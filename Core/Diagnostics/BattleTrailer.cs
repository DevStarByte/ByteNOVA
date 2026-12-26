using System;
using System.Collections.Generic;
using System.Linq;
using ByteNOVA.Gameplay.Combat;
using ByteNOVA.Gameplay.Ships;
using Godot;

namespace ByteNOVA.Core.Diagnostics;

/// <summary>
/// Cinematic combat capture (<c>--trailer-battle[=seconds]</c>): a real dogfight for the trailer. A Petrel GS-1 (flown by
/// the same AI pilot the pirates use) fights a Redwake Mako and a Thel Nym in the belt while an external camera sweeps
/// around the Petrel. No HUD, no cockpit: the shot is seen from outside.
/// Record with Godot's Movie Maker:
///   godot-mono --path . --resolution 1600x900 --write-movie /tmp/battle/battle.png --fixed-fps 30 -- --trailer-battle=12
/// </summary>
public partial class BattleTrailer : Node
{
    public float DurationS { get; init; } = 12f;

    /// <summary>The three ships of the shot: the hero (not the starter Kestrel), then the two raiders (two different hulls).</summary>
    const string HeroNode = "PlayerPetrel", Foe1Node = "PlayerMako", Foe2Node = "PlayerNym";
    const float HeroLengthM = 35f, RangeM = 380f;

    CombatWorld _combat = null!;
    Node _root = null!;
    ShipController _kestrel = null!;
    ShipController _hero = null!;
    ShipController[] _foes = System.Array.Empty<ShipController>();
    Camera3D _cam = null!;
    DirectionalLight3D _fill = null!;
    Vector3 _camPos, _lookAt, _up = Vector3.Up;
    bool _started;
    float _time;
    int _shotsHero, _shotsFoes, _hits, _kills;

    public override void _Ready()
    {
        _root = GetParent();
        _combat = _root.GetNode<CombatWorld>("CombatWorld");
        _kestrel = _root.GetNode<ShipController>("PlayerShip");
        _hero = _root.GetNode<ShipController>(HeroNode);
        _foes = new[] { Foe1Node, Foe2Node }.Select(n => _root.GetNode<ShipController>(n)).ToArray();
        _cam = new Camera3D { Fov = 50f, Near = 0.3f, Far = 30000f };
        _root.AddChild(_cam);
        _cam.MakeCurrent();
        // A soft key light riding with the camera so the hulls read on the night side (same idea as the ship still shots).
        _fill = new DirectionalLight3D { LightEnergy = 1.15f, LightColor = new Color(0.78f, 0.86f, 1.0f), ShadowEnabled = false };
        _root.AddChild(_fill);
        _combat.ShipEventRaised += (ship, e) =>
        {
            if (e.Kind == Simulation.Ships.ShipEventKind.WeaponFired) { if (ship == _hero) _shotsHero++; else _shotsFoes++; }
            else if (e.Kind is Simulation.Ships.ShipEventKind.ShieldHit or Simulation.Ships.ShipEventKind.HullHit) _hits++;
            else if (e.Kind == Simulation.Ships.ShipEventKind.Destroyed) _kills++;
        };
        Callable.From(Stage).CallDeferred();
    }

    void Stage()
    {
        if (_root.GetNodeOrNull<Node>("PlayerInput") is { } input) input.ProcessMode = ProcessModeEnum.Disabled;
        foreach (var node in _root.FindChildren("*", "CanvasLayer", true, false))
            if (node is CanvasLayer layer) layer.Visible = false;
        // The starter Kestrel and the den's own pirates stay out of this shot.
        _kestrel.Visible = false;
        foreach (var name in new[] { "EnemyShip", "EnemyShip2", "EnemyShip3", "EnemyShip4", "EnemyShip5" })
            if (_root.GetNodeOrNull<ShipController>(name) is { } pirate) pirate.ProcessMode = ProcessModeEnum.Disabled;

        // Fight in the main bubble, just ahead of where the player started, so the tracer and impact effects render.
        var at = _kestrel.GlobalPosition + new Vector3(0f, 0f, 260f);
        var right = Vector3.Right;
        Place(_hero, at, Basis.Identity, Vector3.Zero, "player");
        Place(_foes[0], at + new Vector3(-70f, 26f, -RangeM), Basis.Identity, Vector3.Zero, "pirates");
        Place(_foes[1], at + new Vector3(95f, -22f, -RangeM * 1.22f), Basis.Identity, Vector3.Zero, "pirates");
        foreach (var foe in _foes)
        {
            // Let the hull face the Petrel.
            foe.GlobalTransform = new Transform3D(Basis.Identity, foe.GlobalPosition).LookingAt(at, Vector3.Up);
            foe.ResetPhysicsInterpolation();
        }

        foreach (var ship in new[] { _hero }.Concat(_foes))
        {
            var pilot = new AiPilot { Ship = ship, Combat = _combat, RespawnSeconds = 3e9f, Name = "TrailerPilot", FollowRoute = false };
            ship.AddChild(pilot);
            pilot.SetHome(ship.GlobalPosition);
        }
        _started = true;
        GD.Print($"BATTLE_TRAILER: {_hero.State.Definition.Model} vs {string.Join(" + ", _foes.Select(f => f.State.Definition.Model))}, {DurationS:F0} s");
    }

    void Place(ShipController ship, Vector3 at, Basis basis, Vector3 velocity, string faction)
    {
        ship.ProcessMode = ProcessModeEnum.Inherit;
        ship.Visible = true;
        ship.Faction = faction;
        ship.GlobalTransform = new Transform3D(basis, at);
        ship.LinearVelocity = velocity;
        ship.AngularVelocity = Vector3.Zero;
        ship.State.RepairAll();
        ship.FlightAssist = true;
        ship.ResetPhysicsInterpolation();
    }

    public override void _PhysicsProcess(double delta)
    {
        if (!_started) return;
        _time += (float)delta;
        // Hold the triggers so the fight is a real exchange of fire even before the AI gets a firing solution.
        bool foesUp = _foes.Any(f => !f.State.Destroyed);
        if (_time > 0.8f) _combat.SetFiring(_hero, foesUp);
        foreach (var foe in _foes) _combat.SetFiring(foe, !foe.State.Destroyed);
        if (_time >= DurationS)
        {
            GD.Print($"BATTLE_TRAILER done: hero shots {_shotsHero}, foe shots {_shotsFoes}, hits {_hits}, kills {_kills}");
            GetTree().Quit(0);
        }
    }

    public override void _Process(double delta)
    {
        if (!_started || !IsInstanceValid(_hero)) return;
        float dt = Mathf.Max(1e-3f, (float)delta);
        float k = Mathf.Clamp(_time / Mathf.Max(0.01f, DurationS), 0f, 1f);
        float e = k * k * (3f - 2f * k);
        var p = _hero.GlobalPosition;
        var b = _hero.GlobalBasis.Orthonormalized();

        // Nearest raider still in the fight; when both are down, look ahead of the Petrel.
        ShipController? target = null;
        float best = float.MaxValue;
        foreach (var foe in _foes)
        {
            if (foe.State.Destroyed || !foe.Visible) continue;
            float d = foe.GlobalPosition.DistanceTo(p);
            if (d < best) { best = d; target = foe; }
        }
        var enemyDir = target != null ? (target.GlobalPosition - p) : -b.Z * 200f;
        float dist = Mathf.Max(enemyDir.Length(), 1f);
        var dirNorm = enemyDir / dist;

        // Camera: from the rear quarter, sweeping to the side and pushing in; it banks softly with the ship.
        float ang = Mathf.DegToRad(Mathf.Lerp(22f, 68f, e));
        float r = Mathf.Lerp(HeroLengthM * 2.7f, HeroLengthM * 1.85f, e);
        float h = Mathf.Lerp(HeroLengthM * 0.5f, HeroLengthM * 0.22f, e);
        var offset = b * new Vector3(Mathf.Sin(ang) * r, h, Mathf.Cos(ang) * r);
        var want = p + offset;
        // Look a little ahead of the Petrel towards the raider, never so far that the hero leaves the frame.
        var look = p + dirNorm * Mathf.Min(dist * 0.5f, r * 0.3f);

        if (_time <= dt * 1.5f) { _camPos = want; _lookAt = look; _up = b.Y; }
        _camPos = _camPos.Lerp(want, 1f - Mathf.Exp(-dt * 22f));
        _lookAt = _lookAt.Lerp(look, 1f - Mathf.Exp(-dt * 18f));
        var upWant = b.Y.LengthSquared() > 0.1f ? b.Y : Vector3.Up;
        var up = _up.Lerp(upWant, 1f - Mathf.Exp(-dt * 2f));
        _up = up.LengthSquared() > 0.01f ? up.Normalized() : Vector3.Up;

        _cam.Fov = Mathf.Lerp(50f, 46f, e);
        _cam.LookAtFromPosition(_camPos, _lookAt, _up);
        _fill.LookAtFromPosition(_camPos, _lookAt, Vector3.Up);
    }
}
