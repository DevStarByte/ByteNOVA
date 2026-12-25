using System;
using System.Linq;
using ByteNOVA.Gameplay.Player;
using ByteNOVA.Gameplay.Ships;
using ByteNOVA.Simulation.Flight;
using Godot;
using NVector3 = System.Numerics.Vector3;

namespace ByteNOVA.Core.Diagnostics;

/// <summary>
/// In-engine check: flight, walking aboard, player combat against the AI ship, then the AI ship fighting back.
/// Run: godot-mono --headless -- --smoke-test   (exit code 0 = pass)
/// </summary>
public partial class FlightSmokeTest : Node
{
    ShipController _ship = null!;
    float _time;
    float _burnSpeed;
    bool _pass = true;
    ShipController? _enemy;
    bool _lockChecked;
    bool _aiPhase;
    bool _respawnPhase;
    bool _rockPhase;
    bool _breachPhase, _breachSealed, _evaPhase, _drivePhase, _walkPhase, _firePhase, _miningPhase;
    int _miningStage;
    float _miningStart;
    int _miningRock;
    double _rockMassBefore;
    int _fireStage;
    float _fireStart;
    float _walkStart;
    Vector3 _walkFrom;
    float _driveStart, _gravityStart;
    bool _gravityPhase, _stationPhase;
    int _stationStep;
    long _creditsBefore;
    bool _raidPhase;
    int _raidStep;
    float _raidStart;
    ShipController? _trafficShip;
    float _trafficStartDistance;
    float _stationStart;
    double _gravityStartDistance;
    Simulation.Universe.UniversePosition _driveFrom;
    int _evaStep;
    float _evaStart;
    Vector3 _evaStartVelocity;
    float _breachStart, _sealedPressure;
    Simulation.Combat.Obstacle _rock;
    float _rockPhaseStart;
    Simulation.Universe.UniversePosition _spawnPosition;
    Simulation.Universe.UniversePosition _deathAt;
    long _creditsAtDeath;
    float _backFromRespawnAt = -1f;
    static readonly Vector3 DeathDrift = new(2f, 0f, 0f);
    Vector3 _deathVelocity;
    int _salvageStep;
    float _salvageStepAt;
    Gameplay.Ships.Wreck _wreck = null!;
    double _traderStanding;
    readonly System.Collections.Generic.List<(ShipController Ship, Simulation.Ships.ShipEvent Event)> _events = new();
    int _missileHits;
    Gameplay.Combat.CombatWorld _combat = null!;

    public override void _Ready()
    {
        _ship = GetNode<ShipController>("../PlayerShip");
        _spawnPosition = World.Universe.WorldOrigin.ToUniverse(_ship.GlobalPosition);
        GetNode("../PlayerInput").ProcessMode = ProcessModeEnum.Disabled;
        foreach (var ai in GetTree().GetNodesInGroup(Gameplay.Combat.CombatWorld.ShipGroup))
            if (((Node)ai).GetNodeOrNull("AiPilot") is { } pilot) pilot.ProcessMode = ProcessModeEnum.Disabled; // held still until the AI phase
        GetNode("../PatrolRotation").ProcessMode = ProcessModeEnum.Disabled; // the patrol's duty changes only when a test asks
        _ship.FlightAssist = true; // nobody is seated, so the player character switched it off
        Engine.TimeScale = 4.0;
        ProcessPhysicsPriority = -1; // write the command before the ship consumes it
    }

    public override void _PhysicsProcess(double delta)
    {
        _time += (float)delta;
        if (_time < 2f)
        {
            _ship.Command = new FlightCommand(new NVector3(0, 0, -1), new NVector3(0.5f, 0, 0));
            return;
        }
        if (_burnSpeed == 0f)
        {
            _burnSpeed = -_ship.LocalVelocity.Z;
            Check(_burnSpeed > 40f, $"2 s forward burn reaches {_burnSpeed:F1} m/s forward");
            Check(_ship.LocalAngularVelocity.X > 0.3f, $"pitch command produces pitch rate {_ship.LocalAngularVelocity.X:F2} rad/s");
            float burned = _ship.State.Definition.PropellantCapacityKg - _ship.State.Propellant;
            Check(burned > 0f, $"propellant consumed ({burned:F2} kg)");
            Check(_ship.State.Power.Satisfaction == 1f && _ship.State.Thermal.HeatIn > 0f, $"power and heat simulated ({_ship.State.Power.Delivered / 1e6f:F2} MW, {_ship.State.Thermal.Temperature:F1} K)");
        }
        _ship.Command = default;
        if (_time < 14f) return;
        if (_enemy == null)
        {
            Check(_ship.LinearVelocity.Length() < 0.5f, $"flight assist stops the ship (|v|={_ship.LinearVelocity.Length():F3} m/s)");
            Check(_ship.AngularVelocity.Length() < 0.01f, $"flight assist stops rotation (|w|={_ship.AngularVelocity.Length():F4} rad/s)");
            // The player stood in the cabin through a 3 g burn: they must still be inside the hull.
            var player = GetNode<PlayerCharacter>("../Player");
            var local = player.Interior.ToShipLocal(player.GlobalPosition);
            Check(Mathf.Abs(local.X) < 1.6f && local.Y > -1.0f && local.Y < 1.2f && local.Z > -6f && local.Z < 4.5f,
                  $"player stays inside the cabin during manoeuvres (ship-local {local})");
            StartCombat();
            return;
        }
        if (_time < 16.5f) return; // 2.5 s to complete the 2 s lock
        if (!_lockChecked)
        {
            _lockChecked = true;
            Check(_ship.State.Sensors.LockStatus == Simulation.Combat.LockStatus.Locked, "target ship dead ahead gets locked within the lock time");
            Check(_combat.LaunchMissile(_ship) && _combat.Missiles.Count == 1, "missile launches at the locked target");
        }
        if (_time < 18f) { _combat.SetFiring(_ship, true); return; }
        if (_raidPhase)
        {
            RaidPhase();
            return;
        }
        if (_stationPhase)
        {
            StationPhase();
            return;
        }
        if (_evacPhase)
        {
            EvacPhase();
            return;
        }
        if (_gravityPhase)
        {
            GravityPhase();
            return;
        }
        if (_drivePhase)
        {
            DrivePhase();
            return;
        }
        if (_walkPhase)
        {
            WalkPhase();
            return;
        }
        if (_evaPhase)
        {
            EvaPhase();
            return;
        }
        if (_miningPhase)
        {
            MiningPhase();
            return;
        }
        if (_firePhase)
        {
            FirePhase();
            return;
        }
        if (_breachPhase)
        {
            BreachPhase();
            return;
        }
        if (_rockPhase)
        {
            if (_time < _rockPhaseStart + 5f) return;
            FinishRockPhase();
            return;
        }
        if (_respawnPhase)
        {
            if (_time < 33f) return;
            if (_salvageStep == 0) { FinishRespawnPhase(); return; }
            if (_salvageStep <= 6) { if (_time >= _salvageStepAt + 0.1f) SalvageStep(); return; } // a physics tick to find the hatch
            if (_time < _backFromRespawnAt + 0.1f) return; // CombatWorld rebuilds its rock list for the field we're back in
            StartRockPhase();
            return;
        }
        if (_aiPhase)
        {
            if (_time < 26f) return;
            FinishAiPhase();
            return;
        }

        _combat.SetFiring(_ship, false);
        CheckOriginShift();
        var drone = _enemy!.State;
        Check(drone.ShieldCharge < drone.ShieldCapacity || drone.HullIntegrity < drone.Definition.Hull.Integrity || drone.Destroyed,
              $"rounds reach the target ship (shield {drone.ShieldCharge:F0}, hull {drone.HullHealth:P0})");
        Check(_ship.State.Weapons[0].Ammo < _ship.State.Weapons[0].Definition.AmmoCapacity && _ship.State.CapacitorCharge < _ship.State.CapacitorCapacity,
              "firing spends ammo and capacitor energy");
        Check(_ship.State.HullIntegrity == _ship.State.Definition.Hull.Integrity, "own rounds never hit the firing ship");
        Check(_missileHits >= 1, $"the missile guided onto the target ship and detonated ({_missileHits} hit)");
        int decoys = _ship.State.DecoysLeft;
        Check(_combat.DeployCountermeasure(_ship) && _combat.Decoys.Count == 1 && _ship.State.DecoysLeft == decoys - 1, "decoy released in-engine");

        int me = _combat.IdOf(_ship);
        int Count(ShipController ship, Simulation.Ships.ShipEventKind kind, bool byMe = false) =>
            _events.Count(x => x.Ship == ship && x.Event.Kind == kind && (!byMe || x.Event.SourceId == me));
        Check(Count(_ship, Simulation.Ships.ShipEventKind.LockStarted) == 1 && Count(_ship, Simulation.Ships.ShipEventKind.LockAcquired) == 1,
              "lock events reach presentation (started, acquired)");
        int plasmaShots = _events.Count(x => x.Ship == _ship && x.Event.Kind == Simulation.Ships.ShipEventKind.WeaponFired && x.Event.Slot == "weapon_nose");
        Check(plasmaShots > 0, $"plasma cannon fires in-engine alongside the guns ({plasmaShots} bolts)");
        Check(Count(_ship, Simulation.Ships.ShipEventKind.WeaponFired) > 10, $"weapon-fired events reach presentation ({Count(_ship, Simulation.Ships.ShipEventKind.WeaponFired)})");
        int shieldHits = Count(_enemy, Simulation.Ships.ShipEventKind.ShieldHit, byMe: true), hullHits = Count(_enemy, Simulation.Ships.ShipEventKind.HullHit, byMe: true);
        bool shieldsBroke = _enemy.State.ShieldCharge <= 0f;
        Check(shieldHits > 0 && (hullHits > 0) == shieldsBroke,
              $"hit events are attributed to the player; hull hits only once shields broke ({shieldHits} shield, {hullHits} hull)");
        Check(Count(_enemy, Simulation.Ships.ShipEventKind.Destroyed) <= 1, $"Destroyed raised at most once ({Count(_enemy, Simulation.Ships.ShipEventKind.Destroyed)})");
        Check(_enemy.GetChildren().OfType<MeshInstance3D>().Any(m => m.MaterialOverride is ShaderMaterial),
              "shield ripple effect was built on the target ship");
        StartAiPhase();
    }

    /// <summary>Hand the enemy Kestrel back to its AI pilot, facing us at 700 m, and let it fight for 8 s.</summary>
    void StartAiPhase()
    {
        _aiPhase = true;
        _events.Clear();
        _enemy!.State.RepairAll();
        var toUs = _ship.GlobalTransform * new Vector3(0f, 0f, -700f);
        _enemy!.GlobalTransform = new Transform3D(Basis.Identity, toUs).LookingAt(_ship.GlobalPosition, Vector3.Up);
        _enemy.LinearVelocity = _ship.LinearVelocity;
        _enemy.ResetPhysicsInterpolation();
        _enemy.GetNode<Gameplay.Combat.AiPilot>("AiPilot").MakeHomeHere(); // moved out of its den for the test: hunt here
        _enemy.GetNode("AiPilot").ProcessMode = ProcessModeEnum.Inherit;

        // A wingman 80 m to its side: pirates must pick the player, never each other.
        var wing = GetNode<ShipController>("../EnemyShip2");
        wing.GlobalTransform = _enemy.GlobalTransform.Translated(_enemy.GlobalBasis.X * 80f);
        wing.LinearVelocity = _enemy.LinearVelocity;
        wing.ResetPhysicsInterpolation();
        wing.GetNode<Gameplay.Combat.AiPilot>("AiPilot").MakeHomeHere();
        wing.GetNode("AiPilot").ProcessMode = ProcessModeEnum.Inherit;
    }

    void FinishAiPhase()
    {
        int enemy = _combat.IdOf(_enemy!);
        int hitsOnUs = _events.Count(x => x.Ship == _ship && x.Event.SourceId == enemy &&
                                          x.Event.Kind is Simulation.Ships.ShipEventKind.ShieldHit or Simulation.Ships.ShipEventKind.HullHit);
        Check(_events.Any(x => x.Ship == _enemy && x.Event.Kind == Simulation.Ships.ShipEventKind.LockAcquired),
              "AI ship locks the player with the same lock rules");
        Check(_events.Count(x => x.Ship == _enemy && x.Event.Kind == Simulation.Ships.ShipEventKind.WeaponFired) > 0,
              "AI ship fires its own guns");
        Check(!_events.Any(x => x.Ship == _enemy && x.Event.Kind == Simulation.Ships.ShipEventKind.WeaponFired && x.Event.Slot == "weapon_nose"),
              "AI fires the gun group only (one muzzle velocity, so its lead is right)");
        Check(hitsOnUs > 0, $"AI ship's rounds hit the player ({hitsOnUs} hits, player shield {_ship.State.ShieldCharge:F0})");
        Check(_enemy!.State.Definition.Id == _ship.State.Definition.Id, "AI flies the same ship model the player flies");
        var wing = GetNode<ShipController>("../EnemyShip2");
        int me = _combat.IdOf(_ship);
        var pirateLocks = _events.Where(x => (x.Ship == _enemy || x.Ship == wing) && x.Event.Kind == Simulation.Ships.ShipEventKind.LockStarted).ToList();
        Check(pirateLocks.Count >= 2 && pirateLocks.All(x => x.Event.TargetId == me),
              $"both pirates lock the player and never each other ({pirateLocks.Count} locks)");
        foreach (var pirate in new[] { _enemy, wing })
        {
            pirate.GetNode("AiPilot").ProcessMode = ProcessModeEnum.Disabled;
            _combat.SetFiring(pirate, false);
        }

        // Respawn phase: the AI is stood down above; destroy the player's ship, wait out the respawn timer.
        _deathAt = World.Universe.WorldOrigin.ToUniverse(_ship.GlobalPosition);
        var economy = GetNode<World.Economy.EconomyWorld>("../EconomyWorld");
        _creditsAtDeath = economy.Account.Credits;
        _ship.State.Cargo.Add(economy.Data.Commodity("food"), 1.0); // a tonne of food aboard, to recover from the wreck
        _ship.LinearVelocity += DeathDrift; // dies drifting: the wreck must carry on at this velocity
        _deathVelocity = _ship.LinearVelocity;
        _ship.State.ApplyDamage(1e9f);
        Check(_ship.State.Destroyed, "player ship can be destroyed");
        _respawnPhase = true;
    }

    void FinishRespawnPhase()
    {
        var respawn = GetNode<PlayerRespawn>("../PlayerRespawn");
        var eco = GetNode<World.Economy.EconomyWorld>("../EconomyWorld");
        var s = _ship.State;
        Check(!s.Destroyed && s.HullHealth == 1f && s.ShieldCharge == s.ShieldCapacity && s.Propellant == s.Definition.PropellantCapacityKg && s.Cargo.UsedM3 == 0,
              "after death the ship on the pad is a fresh hull with an empty hold (the cargo went with the wreck)");
        var port = _ship.DockedAt;
        Check(port?.Station?.MarketId == Simulation.Crew.Revival.HomeStation && _ship.Freeze,
              $"never docked before: the ship waits clamped on Veyra Highport's pad ({port?.Station?.MarketId ?? "not docked"})");
        Check(respawn.Deaths == 1, $"death counted ({respawn.Deaths})");
        var origin = GetNode<World.Universe.WorldOrigin>("../WorldOrigin");
        _wreck = respawn.Wrecks.Single();
        float drifted = (origin.UniverseOf(_wreck) - _deathAt).Length();
        Check(respawn.Wrecks.Count() == 1 && (_wreck.LinearVelocity - _deathVelocity).Length() < 0.5f && drifted > 1f && drifted < _deathVelocity.Length() * 8f + 5f,
              $"the wreck drifts on as the ship was going ({_wreck.LinearVelocity.Length():F2} m/s, {drifted:F1} m from where it died)");
        Check(Math.Abs(_wreck.Hold.Tonnes("food") - 1.0) < 1e-9, "the tonne of food is still in the wreck's hold");
        long fee = eco.Data.MedicalFee + eco.Data.InsuranceDeductible;
        Check(eco.Account.Credits == _creditsAtDeath - fee, $"infirmary and insurer billed {_creditsAtDeath - eco.Account.Credits} cr (expected {fee})");
        var player = GetNode<PlayerCharacter>("../Player");
        var bed = port!.StationGrid.GetNode<Node3D>("Infirmary");
        var stand = player.Interior.ToShipLocal(player.GlobalPosition);
        Check(player.Interior == port.StationGrid && player.State == PlayerCharacter.Mode.OnFoot && stand.DistanceTo(bed.Position + Vector3.Up * 0.95f) < 0.5f,
              $"the player wakes on foot in the station infirmary (station-local {stand})");

        // Fly back to the wreck (a jump's worth of travel skipped): aboard first, since the floating origin follows the
        // player's grid and a recentre while standing in the station would park the ship.
        var hull = _ship.GetNode<ShipInterior>("Hull");
        player.MoveToGrid(hull, hull.SpawnPoint?.Position ?? Vector3.Zero, Vector3.Forward);
        port.Toggle(_ship);
        origin.Recenter(origin.UniverseOf(_wreck));
        Check(!origin.IsParked(_wreck) && (_wreck.LinearVelocity - _deathVelocity).Length() < 0.5f,
              $"back at the wreck: still drifting at {_wreck.LinearVelocity.Length():F2} m/s");
        _ship.GlobalTransform = new Transform3D(Basis.Identity, _wreck.GlobalPosition + new Vector3(0f, 0f, 30f));
        _ship.LinearVelocity = _wreck.LinearVelocity; // alongside, matched
        _ship.AngularVelocity = Vector3.Zero;
        _ship.ResetPhysicsInterpolation();
        _traderStanding = _combat.Reputation.Standing("traders");
        _ship.GetNode<Gameplay.Interaction.Airlock>("DorsalHatch").Interact(player); // out on EVA
        player.Eva.InputEnabled = false;
        player.Eva.GlobalPosition = _wreck.HatchWorldPoints.First();
        _salvageStep = 1;
        _salvageStepAt = _time;
    }

    /// <summary>
    /// Two trips by hand (TD-083): in through the wreck's hatch, a crate from its cargo bay, out through its hatch, and
    /// stowed at the own ship's hatch.
    /// </summary>
    void SalvageStep()
    {
        var player = GetNode<PlayerCharacter>("../Player");
        var eva = player.Eva;
        var ownHatch = _ship.GetNode<Gameplay.Interaction.Airlock>("DorsalHatch");
        var wreckHatch = _wreck.GetChildren().OfType<Gameplay.Interaction.Airlock>().First();
        bool first = _salvageStep <= 3;
        switch ((_salvageStep - 1) % 3)
        {
            case 0: // at the wreck's hatch: in
                bool opens = eva.NearHatch == wreckHatch;
                eva.Interact();
                if (first)
                    Check(opens && player.State == PlayerCharacter.Mode.OnFoot && player.Interior.Host == _wreck,
                          $"at the wreck's hatch the player goes in, onto the wreck's own grid ({eva.NearHatch?.Label(_ship) ?? "hatch in reach"})");
                break;
            case 1: // inside: a crate from the bay, then out
                var bay = _wreck.GetChildren().OfType<Gameplay.Interaction.CargoAccess>().First();
                var suit = GetNode<PilotSuit>("../PilotSuit");
                if (first)
                    Check(player.Interior.BaseGravity == 0f && suit.Oxygen.OnSuitSupply,
                          $"inside the wreck it is weightless and vacuum: the suit is on its own oxygen (g {player.Interior.BaseGravity})");
                bay.Interact(player);
                if (first)
                    Check(eva.Carried is { Good: "food", Tonnes: 0.5 } && Math.Abs(_wreck.Hold.Tonnes("food") - 0.5) < 1e-9 && eva.Pack.LoadKg == 500f,
                          "at the wreck's cargo bay the player takes a 0.5 t crate of food (weightless, so a whole crate)");
                wreckHatch.Interact(player);
                if (first)
                {
                    Check(player.State == PlayerCharacter.Mode.Eva && eva.Ship == _wreck && eva.Carried != null, "and goes out through the wreck's hatch with it");
                    var box = eva.ReleaseCrate();
                    Check(box != null && eva.Carried == null && eva.Pack.LoadKg == 0f && box.Mass == 500f && (box.LinearVelocity - eva.Velocity).Length() < 1e-3f,
                          "let go, the crate floats on at the suit's velocity with its 500 kg");
                    Check(eva.PickUpCrate() && eva.Carried is { Good: "food", Tonnes: 0.5 } && box!.IsQueuedForDeletion(), "and can be taken in hand again");
                }
                eva.GlobalPosition = ownHatch.OuterWorldPoint;
                break;
            default: // at the own hatch: stow
                bool stowed = eva.NearHatch == ownHatch && eva.StowCrate();
                if (first) Check(stowed && Math.Abs(_ship.State.Cargo.Tonnes("food") - 0.5) < 1e-9, "at the own hatch the crate goes into the hold");
                eva.GlobalPosition = wreckHatch.OuterWorldPoint;
                break;
        }
        eva.ResetPhysicsInterpolation();
        _salvageStep++;
        _salvageStepAt = _time;
        if (_salvageStep <= 6) return;

        Check(Math.Abs(_ship.State.Cargo.Tonnes("food") - 1.0) < 1e-9 && _wreck.Hold.UsedM3 == 0 && _combat.Reputation.Standing("traders") == _traderStanding,
              "two trips recover the whole tonne; taking back your own cargo is no theft");
        _ship.State.Cargo.Remove(GetNode<World.Economy.EconomyWorld>("../EconomyWorld").Data.Commodity("food"), 1.0); // later phases start with an empty hold
        eva.GlobalPosition = ownHatch.OuterWorldPoint;
        eva.Interact(); // in through the hatch
        Check(player.State == PlayerCharacter.Mode.OnFoot && player.Interior.Host == _ship, "back in through the own hatch");
        eva.InputEnabled = true;

        // Back to the test's own start point for the phases that follow (aboard, so the recentre takes the ship along).
        GetNode<World.Universe.WorldOrigin>("../WorldOrigin").Recenter(_spawnPosition);
        _ship.GlobalTransform = Transform3D.Identity;
        _ship.LinearVelocity = Vector3.Zero;
        _ship.ResetPhysicsInterpolation();
        _backFromRespawnAt = _time;
    }

    /// <summary>Coast the ship into a real asteroid at 30 m/s, nobody at the controls.</summary>
    void StartRockPhase()
    {
        var ship = new NVector3(_ship.GlobalPosition.X, _ship.GlobalPosition.Y, _ship.GlobalPosition.Z);
        _rock = _combat.Obstacles.ToArray().Where(o => o.Radius > 12f).MinBy(o => NVector3.Distance(o.Center, ship));
        var center = new Vector3(_rock.Center.X, _rock.Center.Y, _rock.Center.Z);
        var start = center + Vector3.Back * (_rock.Radius * 3f + 60f); // outside even the longest axis
        _ship.GlobalTransform = new Transform3D(Basis.Identity, start).LookingAt(center, Vector3.Up);
        _ship.FlightAssist = false;
        _ship.Command = default;
        _ship.LinearVelocity = (center - start).Normalized() * 30f;
        _ship.AngularVelocity = Vector3.Zero;
        _ship.ResetPhysicsInterpolation();
        _events.Clear();
        _rockPhase = true;
        _rockPhaseStart = _time;
    }

    void FinishRockPhase()
    {
        var center = new Vector3(_rock.Center.X, _rock.Center.Y, _rock.Center.Z);
        float distance = _ship.GlobalPosition.DistanceTo(center);
        Check(distance > _rock.Radius, $"ship can't fly through an asteroid ({distance:F0} m from centre, rock min radius {_rock.Radius:F0} m)");
        float closing = _ship.LinearVelocity.Dot((center - _ship.GlobalPosition).Normalized());
        Check(closing < 25f, $"impact changed the ship's velocity (closing speed now {closing:F1} m/s, was 30)");
        int impacts = _events.Count(x => x.Ship == _ship && x.Event.SourceId == -1 &&
                                         x.Event.Kind is Simulation.Ships.ShipEventKind.ShieldHit or Simulation.Ships.ShipEventKind.HullHit);
        Check(impacts > 0, $"collision damaged the ship (shield {_ship.State.ShieldCharge:F0}, hull {_ship.State.HullHealth:P0})");
        CheckRepairPanels();
        StartWalkPhase();
    }

    void StartCombat()
    {
        _combat = GetNode<Gameplay.Combat.CombatWorld>("../CombatWorld");
        _combat.ShipEventRaised += (ship, e) => _events.Add((ship, e));
        _combat.MissileDetonated += (_, hit) => { if (hit) _missileHits++; };
        _enemy = GetNode<ShipController>("../EnemyShip");
        _enemy.Command = default;
        _enemy.GlobalTransform = new Transform3D(Basis.Identity, _ship.GlobalTransform * new Vector3(0f, 0f, -400f));
        _enemy.LinearVelocity = _ship.LinearVelocity;
        _enemy.AngularVelocity = Vector3.Zero;
        _enemy.ResetPhysicsInterpolation();
        _ship.State.UpdateSensors(_combat.IdOf(_ship), ToN(_ship.GlobalPosition), ToN(-_ship.GlobalBasis.Z),
            new[] { new Simulation.Combat.SensorTarget(_combat.IdOf(_enemy), ToN(_enemy.GlobalPosition), ToN(_enemy.LinearVelocity), 1f) }, 0f);
        Check(_combat.BeginLock(_ship), "lock started on the target ship");
    }

    static System.Numerics.Vector3 ToN(Vector3 v) => new(v.X, v.Y, v.Z);

    void Check(bool ok, string what)
    {
        GD.Print($"{(ok ? "PASS" : "FAIL")}  {what}");
        _pass &= ok;
    }

    /// <summary>Access panels in the real ship scene: together they reach every component, and holding one repairs.</summary>
    void CheckRepairPanels()
    {
        var panels = new System.Collections.Generic.List<Gameplay.Interaction.RepairPanel>();
        foreach (var child in _ship.GetChildren()) if (child is Gameplay.Interaction.RepairPanel p) panels.Add(p);
        var reachable = new System.Collections.Generic.HashSet<string>();
        foreach (var p in panels) reachable.UnionWith(p.Slots);
        var missing = System.Linq.Enumerable.Where(_ship.State.Components, c => !reachable.Contains(c.Slot)).Select(c => c.Slot).ToList();
        Check(missing.Count == 0, missing.Count == 0 ? $"{panels.Count} access panels reach all {_ship.State.Components.Count} components"
                                                     : $"components no panel reaches: {string.Join(", ", missing)}");
        var engine = System.Linq.Enumerable.First(_ship.State.Components, c => c.Slot == "main_engine");
        engine.Damage(1e9f);
        var panel = panels.Find(p => System.Array.IndexOf(p.Slots, "main_engine") >= 0)!;
        var player = GetNode<PlayerCharacter>("../Player");
        for (int i = 0; i < 60 * 12; i++) panel.Hold(player, 1f / 60f);
        Check(engine.Efficiency == 1f && System.MathF.Abs(engine.Health - Simulation.Ships.ShipState.FieldRepairLimit) < 0.01f,
              $"holding interact at the engineering panel brings a destroyed main engine back ({engine.Health:P0})");
    }

    /// <summary>Hole the cabin, check it vents and a patch point appears inside, seal it there, check it repressurises.</summary>
    void StartBreachPhase()
    {
        _breachPhase = true;
        _breachStart = _time;
        _ship.State.RepairAll(); // independent of how hard the rock phase hit (it can leave the hull near zero)
        int before = _ship.State.Atmosphere!.Breaches.Count;
        _ship.State.ApplyDamage(_ship.State.ShieldCharge);
        _ship.State.ApplyHit(new System.Numerics.Vector3(1.0f, 0.2f, -1.0f), 300f); // inside the cabin section
        Check(_ship.State.Atmosphere.Breaches.Count == before + 1, $"a hull hit in the cabin opens a breach ({before} already open)");
    }

    void BreachPhase()
    {
        var air = _ship.State.Atmosphere!;
        var breaches = _ship.GetNode<CabinBreaches>("CabinBreaches");
        if (!_breachSealed)
        {
            if (_time < _breachStart + 4f) return;
            Check(air.PressurePa < 0.98f * Simulation.Ships.CabinAtmosphere.NominalPressurePa,
                  $"cabin vents through the breach ({air.PressurePa / 1000f:F0} kPa after 4 s, leaking {air.LeakRateKgPerS:F2} kg/s)");
            var door = _ship.GetNode<Gameplay.Interaction.Door>("CockpitDoor");
            float cockpitPa = air.PressureAt(new System.Numerics.Vector3(0f, 0f, -4.6f));
            Check(!door.Open && door.OpenFraction == 0f && DoorwayBlocked() && cockpitPa > 0.97f * Simulation.Ships.CabinAtmosphere.NominalPressurePa,
                  $"the cockpit door shut itself and holds: cockpit {cockpitPa / 1000f:F0} kPa, cabin {air.PressurePa / 1000f:F0} kPa");
            var patches = System.Linq.Enumerable.ToList(breaches.Patches);
            bool placed = patches.Count == air.Breaches.Count && System.Linq.Enumerable.All(patches, p =>
                p.Position.DistanceTo(new Vector3(p.Breach.LocalPoint.X, p.Breach.LocalPoint.Y, p.Breach.LocalPoint.Z)) < 1e-3f);
            Check(placed, $"a patch point appears at each breach, inside the cabin ({patches.Count})");
            var player = GetNode<PlayerCharacter>("../Player");
            foreach (var patch in patches)
                for (int i = 0; i < 60 * 30 && air.Breaches.Contains(patch.Breach); i++) patch.Hold(player, 1f / 60f);
            Check(air.Breaches.Count == 0, "holding interact at the patch points seals the hull");
            _sealedPressure = air.PressurePa;
            _breachSealed = true;
            return;
        }
        if (_time < _breachStart + 8f) return;
        var cockpitDoor = _ship.GetNode<Gameplay.Interaction.Door>("CockpitDoor");
        if (!cockpitDoor.Open) { cockpitDoor.Interact(GetNode<PlayerCharacter>("../Player")); _breachStart = _time - 6f; return; } // F reopens it
        Check(cockpitDoor.OpenFraction == 1f && !DoorwayBlocked(), "F opens the cockpit door again; the doorway is clear");
        Check(air.PressurePa > _sealedPressure + 1000f, $"life support repressurises the sealed cabin ({_sealedPressure / 1000f:F0} → {air.PressurePa / 1000f:F0} kPa)");
        var suit = GetNode<PilotSuit>("../PilotSuit");
        Check(!suit.Oxygen.Incapacitated, "pilot survived the breach");
        _breachPhase = false;
        StartFirePhase();
    }

    /// <summary>A heavy hit sets the shield generator alight; left alone it spreads; the extinguisher puts it out; a second fire is starved by venting the cabin.</summary>
    void StartFirePhase()
    {
        _firePhase = true;
        _fireStage = 0;
        _fireStart = _time;
        _ship.State.RepairAll();
        _ship.State.Atmosphere!.Door("cockpit_door")!.Open = true;
        IgniteShield();
        var fire = System.Linq.Enumerable.FirstOrDefault(_ship.State.Fires!.Fires);
        Check(fire is { Component.Slot: "shield", Zone.Id: "cabin" }, "a heavy hit on the shield generator starts a fire in the cabin");
    }

    void IgniteShield()
    {
        _ship.State.ApplyDamage(_ship.State.ShieldCharge);
        _ship.State.ApplyHit(_ship.State.MountPosition("shield"), 40f);
    }

    void FirePhase()
    {
        var state = _ship.State;
        var fires = state.Fires!;
        var player = GetNode<PlayerCharacter>("../Player");
        switch (_fireStage)
        {
            case 0: // left alone
                if (fires.Fires.Count < 2 && _time < _fireStart + 25f) return;
                var points = _ship.GetNode<CabinFires>("CabinFires").Points;
                Check(fires.Fires.Count >= 2 && points.Count == fires.Fires.Count,
                      $"left alone it spreads ({fires.Fires.Count} fires after {_time - _fireStart:F0} s), a fire point at each");
                var station = _ship.GetNode<Gameplay.Interaction.ExtinguisherStation>("ExtinguisherStation");
                station.Interact(player);
                float agent = state.ExtinguisherAgentKg;
                foreach (var point in System.Linq.Enumerable.ToList(points))
                    for (int i = 0; i < 60 * 20 && fires.Fires.Contains(point.Fire); i++) point.Hold(player, 1f / 60f);
                Check(station.Carried && fires.Fires.Count == 0 && state.ExtinguisherAgentKg < agent,
                      $"taken off the wall, the extinguisher puts them out ({agent - state.ExtinguisherAgentKg:F1} kg CO₂)");
                station.Interact(player); // back on the bracket
                state.RepairAll();
                state.Atmosphere!.Door("cockpit_door")!.Open = true;
                IgniteShield();
                _fireStage = 1;
                _fireStart = _time;
                return;
            case 1: // vent the cabin to starve the second fire
                if (_time < _fireStart + 2f) return;
                state.Atmosphere!.AddBreach(new System.Numerics.Vector3(0f, -0.95f, 1f), 0.05f);
                _fireStage = 2;
                _fireStart = _time;
                return;
            default:
                if (fires.Fires.Count > 0 && _time < _fireStart + 15f) return;
                var air = state.Atmosphere!;
                float cockpit = air.PressureAt(new System.Numerics.Vector3(0f, 0f, -4.6f));
                Check(fires.Fires.Count == 0 && cockpit > 0.97f * Simulation.Ships.CabinAtmosphere.NominalPressurePa,
                      $"venting the cabin starves the fire in {_time - _fireStart:F1} s; the shut door keeps the cockpit at {cockpit / 1000f:F0} kPa");
                state.RepairAll();
                air.Door("cockpit_door")!.Open = true;
                _firePhase = false;
                StartMiningPhase();
                return;
        }
    }

    /// <summary>Park 80 m off a belt rock, scan it, cut it in Mining mode, then dock at the Ores Mining Outpost and sell the ore.</summary>
    void StartMiningPhase()
    {
        _miningPhase = true;
        _miningStage = 0;
        _miningStart = _time;
        var field = GetNode<World.Asteroids.AsteroidField>("../AsteroidField");
        var obstacles = field.LocalObstacles;
        _miningRock = System.Linq.Enumerable.First(System.Linq.Enumerable.Range(0, obstacles.Count),
            i => obstacles[i].Radius is > 8f and < 30f && obstacles[i].Center.Length() > 600f);
        var c = obstacles[_miningRock].Center;
        var rock = field.GlobalTransform * new Vector3(c.X, c.Y, c.Z);
        var outward = (rock - field.GlobalPosition).Normalized();
        var at = rock + outward * (obstacles[_miningRock].Radius + 80f);
        _ship.GlobalTransform = new Transform3D(Basis.LookingAt(rock - at, Vector3.Up), at);
        _ship.LinearVelocity = Vector3.Zero;
        _ship.AngularVelocity = Vector3.Zero;
        _ship.ResetPhysicsInterpolation();
        _ship.State.RepairAll();
        _rockMassBefore = field.Rocks!.Rocks[_miningRock].MassKg;
        Check(!GetNode<PlayerShipInput>("../PlayerInput").Active && _ship.State.SetMode(Simulation.Ships.ShipMode.Scan), "Scan mode with a belt rock on the nose");
    }

    void MiningPhase()
    {
        var field = GetNode<World.Asteroids.AsteroidField>("../AsteroidField");
        var miner = GetNode<Gameplay.Ships.MiningLaser>("../MiningLaser");
        var state = _ship.State;
        switch (_miningStage)
        {
            case 0:
                if (_time < _miningStart + 1.5f) return;
                Check(miner.Aimed?.Index == _miningRock && field.Rocks!.Scanned.Contains(_miningRock),
                      $"a second on the nose and the scan reads the rock's make-up (ore {field.Rocks!.Rocks[_miningRock].Fractions["ore"]:P0}, water {field.Rocks!.Rocks[_miningRock].Fractions["water"]:P0})");
                state.SetMode(Simulation.Ships.ShipMode.Mining);
                _miningStage = 1;
                _miningStart = _time;
                return;
            case 1:
                state.MiningLaserOn = true;
                if (state.Cargo.Tonnes("ore") < 0.03 && _time < _miningStart + 90f) return; // 30 kg of ore: a few credits' worth
                state.MiningLaserOn = false;
                double ore = state.Cargo.Tonnes("ore") * 1000, cut = _rockMassBefore - field.Rocks!.Rocks[_miningRock].MassKg;
                Check(ore >= 30 && cut > miner.LoadedKg && System.Math.Abs(state.Cargo.MassKg - miner.LoadedKg) < 0.5,
                      $"Mining mode, trigger held: {cut:F0} kg cut from the rock in {_time - _miningStart:F0} s, {ore:F1} kg of ore and the ice in the hold ({state.Cargo.MassKg:F1} kg)");
                state.SetMode(Simulation.Ships.ShipMode.Flight);
                var eco = GetNode<World.Economy.EconomyWorld>("../EconomyWorld");
                var outpost = eco.Station("ores_outpost")!;
                var port = System.Linq.Enumerable.First(System.Linq.Enumerable.OfType<DockingPort>(outpost.FindChildren("*", "", true, false)));
                GetNode<World.Universe.WorldOrigin>("../WorldOrigin").Recenter(outpost.UniversePos);
                outpost.Call("_PhysicsProcess", 0.0);
                _ship.GlobalTransform = port.GlobalTransform;
                _ship.LinearVelocity = port.StationVelocity;
                _ship.ResetPhysicsInterpolation();
                Check(port.Toggle(_ship) && _ship.DockedAt == port, "docked at the Ores Mining Outpost");
                long before = eco.Account.Credits;
                var outpostMarket = eco.Market("ores_outpost")!;
                var sold = Simulation.Economy.Trade.Sell(outpostMarket, state.Cargo, eco.Account, eco.Data.Commodity("ore"), state.Cargo.Tonnes("ore"));
                var soldIce = state.Cargo.Tonnes("water") > 0 ? Simulation.Economy.Trade.Sell(outpostMarket, state.Cargo, eco.Account, eco.Data.Commodity("water"), state.Cargo.Tonnes("water")) : Simulation.Economy.TradeResult.Ok;
                Check(sold == Simulation.Economy.TradeResult.Ok && soldIce == Simulation.Economy.TradeResult.Ok && eco.Account.Credits > before && state.Cargo.MassKg < 1e-3f,
                      $"the mined ore and ice sell there: +{eco.Account.Credits - before} cr");
                double oreAt = outpostMarket.Stock("ore"), metalAt = outpostMarket.Stock("metal");
                outpostMarket.Tick(3600); // an hour of game time at the station
                Check(outpostMarket.Status("smelter") == Simulation.Economy.RecipeStatus.Running && outpostMarket.Stock("metal") - metalAt > 5.9
                      && outpostMarket.Stock("ore") - oreAt < 45 - 11.9,
                      $"an hour on, the outpost's smelter has turned ore into metal (metal {metalAt:F0} → {outpostMarket.Stock("metal"):F0} t, ore {oreAt:F0} → {outpostMarket.Stock("ore"):F0} t)");
                // Back to the test's start point for the phases that follow.
                port.Toggle(_ship);
                GetNode<World.Universe.WorldOrigin>("../WorldOrigin").Recenter(_spawnPosition);
                _ship.GlobalTransform = Transform3D.Identity;
                _ship.LinearVelocity = Vector3.Zero;
                _ship.ResetPhysicsInterpolation();
                _miningPhase = false;
                StartEvaPhase();
                return;
        }
    }

    /// <summary>Out through the dorsal hatch, fly the suit, match the ship, come back in.</summary>
    void StartEvaPhase()
    {
        _evaPhase = true;
        _evaStart = _time;
        var player = GetNode<PlayerCharacter>("../Player");
        var hatch = _ship.GetNode<Gameplay.Interaction.Airlock>("DorsalHatch");
        hatch.Interact(player);
        var eva = player.Eva;
        Check(player.State == PlayerCharacter.Mode.Eva && eva.GlobalPosition.DistanceTo(hatch.OuterWorldPoint) < 0.05f,
              "out through the hatch: the body floats outside, on the roof");
        Check((eva.Velocity - eva.ShipPointVelocity()).Length() < 0.01f, "EVA starts at rest relative to the ship");
        eva.InputEnabled = false;
        eva.Command = new Vector3(0f, 0f, -1f);
        _evaStartVelocity = eva.Velocity;
    }

    void EvaPhase()
    {
        var player = GetNode<PlayerCharacter>("../Player");
        var eva = player.Eva;
        var hatch = _ship.GetNode<Gameplay.Interaction.Airlock>("DorsalHatch");
        float rel = (eva.Velocity - eva.ShipPointVelocity()).Length();
        if (_evaStep == 0 && _time >= _evaStart + 2f)
        {
            _evaStep = 1;
            float gained = (eva.Velocity - _evaStartVelocity).Length();
            float spent = eva.Pack.DeltaVCapacityMps - eva.Pack.RemainingDeltaV;
            Check(Mathf.Abs(gained - 2.4f) < 0.1f && Mathf.Abs(spent - 2.4f) < 0.1f,
                  $"suit thrusters: 2 s at 1.2 m/s² → +{gained:F2} m/s (Δv spent {spent:F2}; {rel:F2} m/s relative to the spinning ship, ω {_ship.AngularVelocity.Length():F3} rad/s)");
            Check(GetNode<PilotSuit>("../PilotSuit").Oxygen.OnSuitSupply, "in vacuum the pilot breathes suit oxygen");
            eva.Command = Vector3.Zero;
            eva.MatchShip = true;
        }
        else if (_evaStep == 1 && _time >= _evaStart + 4.5f)
        {
            _evaStep = 2;
            Check(rel < 0.05f, $"match-velocity brings the pilot to rest relative to the ship ({rel:F3} m/s)");
            eva.MatchShip = false;
            eva.GlobalPosition = hatch.OuterWorldPoint; // drift back to the hatch
            eva.Velocity = eva.ShipPointVelocity();
        }
        else if (_evaStep == 2 && _time >= _evaStart + 4.8f)
        {
            Check(eva.NearHatch == hatch, "the hatch is offered when within reach outside");
            hatch.Enter(player);
            var local = player.Interior.ToShipLocal(player.GlobalPosition);
            Check(player.State == PlayerCharacter.Mode.OnFoot && local.DistanceTo(hatch.InnerStandPoint + Vector3.Up * 0.95f) < 0.05f && !eva.Active,
                  "back in through the hatch: standing on the deck inside");
            _evaPhase = false;
            StartDrivePhase();
        }
    }

    /// <summary>Re-centre the world mid-combat (rounds in flight) and check nothing moved relative to anything else.</summary>
    void CheckOriginShift()
    {
        var player = GetNode<PlayerCharacter>("../Player");
        var origin = GetNode<World.Universe.WorldOrigin>("../WorldOrigin");
        var toEnemy = _enemy!.GlobalPosition - _ship.GlobalPosition;
        var shipUniverse = World.Universe.WorldOrigin.ToUniverse(_ship.GlobalPosition);
        var walkLocal = player.Interior.ToShipLocal(player.GlobalPosition);
        var round = _combat.Projectiles.Count > 0 ? (Vector3?)new Vector3(_combat.Projectiles[0].Position.X, _combat.Projectiles[0].Position.Y, _combat.Projectiles[0].Position.Z) - _ship.GlobalPosition : null;
        var rock = _combat.Obstacles[0].Center;
        var rockRel = new Vector3(rock.X, rock.Y, rock.Z) - _ship.GlobalPosition;

        var by = new Vector3(3000f, -200f, -4000f);
        origin.ShiftBy(by);

        var rock2 = _combat.Obstacles[0].Center;
        bool same = (_enemy.GlobalPosition - _ship.GlobalPosition).DistanceTo(toEnemy) < 0.01f
                    && World.Universe.WorldOrigin.ToUniverse(_ship.GlobalPosition).DistanceTo(shipUniverse) < 0.01
                    && (new Vector3(rock2.X, rock2.Y, rock2.Z) - _ship.GlobalPosition).DistanceTo(rockRel) < 0.01f
                    && (round is not { } r || (new Vector3(_combat.Projectiles[0].Position.X, _combat.Projectiles[0].Position.Y, _combat.Projectiles[0].Position.Z) - _ship.GlobalPosition).DistanceTo(r) < 0.01f);
        Check(same, $"floating-origin shift of {by.Length():F0} m keeps ships, rocks, rounds in flight and universe positions consistent ({_combat.Projectiles.Count} rounds)");
        Check(player.Interior.ToShipLocal(player.GlobalPosition).DistanceTo(walkLocal) < 1e-3f, "the crew inside don't notice the shift (interior proxy untouched)");

        // Far away and back: distant things are parked (exact, hidden, frozen) and return exactly where they were.
        var field = GetNode<Node3D>("../AsteroidField");
        var enemyRel = _enemy.GlobalPosition - _ship.GlobalPosition;
        var fieldRel = field.GlobalPosition - _ship.GlobalPosition;
        var away = new Vector3(400_000f, 0f, 0f);
        _ship.GlobalPosition += away; // as a long-range jump would
        origin.ShiftBy(away);
        Check(origin.IsParked(_enemy) && origin.IsParked(field) && !_enemy.Visible && _combat.Obstacles.Length == 0,
              "400 km away: the pirate and the asteroid field are parked and rocks stop counting");
        _ship.GlobalPosition -= away;
        origin.ShiftBy(-away);
        Check(!origin.IsParked(_enemy) && _enemy.Visible && (_enemy.GlobalPosition - _ship.GlobalPosition).DistanceTo(enemyRel) < 0.01f
              && (field.GlobalPosition - _ship.GlobalPosition).DistanceTo(fieldRel) < 0.01f && _combat.Obstacles.Length > 0,
              "back again: they return exactly where they were (to the centimetre)");
    }

    /// <summary>Long-range drive toward Veyra: spool, cruise, the belt left behind is parked, the crew rides along.</summary>
    void StartDrivePhase()
    {
        _drivePhase = true;
        _driveStart = _time;
        var nav = GetNode<NavigationComputer>("../NavigationComputer");
        while (nav.Target.BodyId != "veyra") nav.SelectNext();
        _driveFrom = nav.Here;
        Check(_ship.GetNodeOrNull<Presentation.Cockpit.CockpitMfd>("MfdNav") is { Page: Presentation.Cockpit.CockpitMfd.PageKind.Nav } screen && screen.Nav == nav
              && _ship.State.Drive!.EtaSeconds(nav.DistanceM) is > 30 and < 600,
              $"nav screen in the cockpit shows Veyra, ETA {_ship.State.Drive!.EtaSeconds(nav.DistanceM):F0} s");
        Check(_ship.GetNodeOrNull<Presentation.Cockpit.CockpitMfd>("MfdPower") is { Page: Presentation.Cockpit.CockpitMfd.PageKind.Power },
              "power screen in the cockpit");
        Check(!nav.Toggle() && _ship.State.SetMode(Simulation.Ships.ShipMode.Nav), "the drive only engages in Nav mode");
        Check(nav.Toggle() && _ship.State.Drive!.State == Simulation.Ships.LongRangeDrive.DriveState.Spooling, $"drive engaged toward Veyra ({nav.DistanceM / 1.496e11:F2} AU)");
    }

    void DrivePhase()
    {
        if (_time < _driveStart + 25f) return;
        var nav = GetNode<NavigationComputer>("../NavigationComputer");
        var origin = GetNode<World.Universe.WorldOrigin>("../WorldOrigin");
        double travelled = nav.Here.DistanceTo(_driveFrom);
        Check(_ship.State.Drive!.State == Simulation.Ships.LongRangeDrive.DriveState.Cruising && travelled > 5e9,
              $"cruising after the spool: {travelled / 1e9:F1} million km covered in 20 s, at {_ship.State.Drive.SpeedMps / 1e6:F0} Mm/s");
        Check(_ship.GlobalPosition.Length() < origin.ThresholdM + 1f, "the ship stays near the engine origin (the universe moves past it)");
        Check(origin.IsParked(_enemy!) && origin.IsParked(GetNode<Node3D>("../AsteroidField")), "the belt and its pirates are parked behind us");
        var player = GetNode<PlayerCharacter>("../Player");
        var local = player.Interior.ToShipLocal(player.GlobalPosition);
        Check(!_ship.State.Destroyed && Mathf.Abs(local.X) < 1.6f && local.Z > -6f && local.Z < 4.5f, "the crew rides along inside, unharmed");
        nav.Toggle();
        Check(_ship.State.Drive.State == Simulation.Ships.LongRangeDrive.DriveState.Idle, "J again drops out of the drive");
        _ship.State.SetMode(Simulation.Ships.ShipMode.Flight);
        _drivePhase = false;
        StartStationPhase();
    }

    /// <summary>Put the local scene three radii above Veyra: the frame rides with the planet and the ship falls.</summary>
    void StartGravityPhase()
    {
        _gravityPhase = true;
        _gravityStart = _time;
        var system = GetNode<World.Universe.StarSystemView>("../StarSystem");
        var veyra = system.System.Body("veyra");
        var center = system.System.PositionOf("veyra", system.TimeS);
        _ship.LinearVelocity = Vector3.Zero;
        _ship.AngularVelocity = Vector3.Zero;
        _ship.FlightAssist = false;
        _ship.Command = default;
        World.Universe.WorldOrigin.Reset(center + new Simulation.Universe.UniversePosition(3 * veyra.RadiusM - _ship.GlobalPosition.X, -_ship.GlobalPosition.Y, -_ship.GlobalPosition.Z));
        _gravityStartDistance = ShipToVeyra(system);
    }

    double ShipToVeyra(World.Universe.StarSystemView system) =>
        system.System.PositionOf("veyra", system.TimeS).DistanceTo(World.Universe.WorldOrigin.ToUniverse(_ship.GlobalPosition));

    void GravityPhase()
    {
        var system = GetNode<World.Universe.StarSystemView>("../StarSystem");
        var gravity = GetNode<World.Universe.GravityField>("../GravityField");
        if (_gravityStep == 0 && _time >= _gravityStart + 4f)
        {
            _gravityStep = 1;
            double fell = _gravityStartDistance - ShipToVeyra(system);
            float g = gravity.Acceleration.Length();
            double expected = 0.5 * g * 4.0 * 4.0;
            Check(gravity.Frame?.Id == "veyra", "near Veyra the local frame rides with the planet");
            Check(System.Math.Abs(fell - expected) < 0.25 * expected && g > 1.0f && g < 1.1f,
                  $"the ship falls toward Veyra: {fell:F1} m in 4 s at {g:F2} m/s² (expected {expected:F1} m; the planet itself moved 120 km)");
            // Below the surface: the ship is lost.
            var veyra = system.System.Body("veyra");
            World.Universe.WorldOrigin.Reset(system.System.PositionOf("veyra", system.TimeS)
                                             + new Simulation.Universe.UniversePosition(0.5 * veyra.RadiusM - _ship.GlobalPosition.X, -_ship.GlobalPosition.Y, -_ship.GlobalPosition.Z));
            return;
        }
        if (_gravityStep == 1 && _time >= _gravityStart + 4.5f)
        {
            Check(_ship.State.Destroyed, "a ship below the surface is destroyed");
            _evacPhase = true; // the player wakes at Highport; then boarding and bailing out
            _evacAt = _time;
        }
    }

    bool _evacPhase;
    int _evacStep;
    float _evacAt;
    ShipController _adrift = null!, _rescuer = null!;
    Gameplay.Ships.Wreck _evacWreck = null!;
    long _evacCredits;
    int _evacDeaths, _evacWrecks;

    /// <summary>
    /// TD-083: board an adrift pirate (powered, then dead), a wreck, and bail out of a doomed ship: the suit's beacon
    /// calls a patrol, which brings its hatch to the player and takes them to Highport.
    /// </summary>
    void EvacPhase()
    {
        if (_time < _evacAt) return;
        var player = GetNode<PlayerCharacter>("../Player");
        var eva = player.Eva;
        var respawn = GetNode<PlayerRespawn>("../PlayerRespawn");
        var suit = GetNode<PilotSuit>("../PilotSuit");
        var eco = GetNode<World.Economy.EconomyWorld>("../EconomyWorld");
        var ownHatch = _ship.GetNode<Gameplay.Interaction.Airlock>("DorsalHatch");
        var food = eco.Data.Commodity("food");
        void Next(float wait) { _evacStep++; _evacAt = _time + wait; eva.ResetPhysicsInterpolation(); }
        Gameplay.Interaction.Airlock HatchOf(Node3D vessel) => vessel.GetChildren().OfType<Gameplay.Interaction.Airlock>().First();
        Gameplay.Interaction.CargoAccess BayOf(Node3D vessel) => vessel.GetChildren().OfType<Gameplay.Interaction.CargoAccess>().First();
        Simulation.Ships.ComponentState Slot(ShipController ship, string slot) => ship.State.Components.Single(c => c.Slot == slot);

        switch (_evacStep)
        {
            case 0: // awake at Highport: aboard, undocked 8 km out of its orbital plane; then an adrift pirate alongside
            {
                if (respawn.RespawnIn > 0f) return;
                if (_ship.DockedAt is not { } port)
                {
                    if (!_evacPlaced) return;
                    ContinueEvacSetup(player, eva, ownHatch, food);
                    Next(0.1f);
                    break;
                }
                var hull = _ship.GetNode<ShipInterior>("Hull");
                player.MoveToGrid(hull, hull.SpawnPoint?.Position ?? Vector3.Zero, Vector3.Forward);
                port.Toggle(_ship);
                var station = port.Station!;
                var at = new Transform3D(Basis.Identity, station.GlobalPosition + new Vector3(0f, 8000f, 0f)); // out of the orbital plane, clear of the station
                _ship.GlobalTransform = at;
                _ship.LinearVelocity = station.RelativeVelocity;
                _ship.AngularVelocity = Vector3.Zero;
                _ship.ResetPhysicsInterpolation();
                // Aboard, recentre on the ship: the station must not sit at the origin when the next origin shift comes
                // (a station body follows a shift a tick late and would sweep through whoever is at the origin then).
                GetNode<World.Universe.WorldOrigin>("../WorldOrigin").Recenter(World.Universe.WorldOrigin.ToUniverse(_ship.GlobalPosition));
                _evacPlaced = true;
                _evacAt = _time + 0.3f; // a few ticks for the station's body to follow the recentre
                break;
            }
            case 1:
                Check(eva.NearHatch?.Ship == _adrift, $"an adrift pirate's hatch opens from outside ({eva.NearHatch?.Label(_ship) ?? "none in reach"})");
                eva.Interact();
                Next(0.2f);
                break;
            case 2: // aboard a powered adrift ship
            {
                Check(player.Interior.Host == _adrift && player.State == PlayerCharacter.Mode.OnFoot && Mathf.IsEqualApprox(player.Interior.BaseGravity, 9.81f, 0.01f) && !suit.Oxygen.OnSuitSupply,
                      $"inside the adrift pirate: its own grid, deck gravity on its running reactor ({player.Interior.BaseGravity:F2} m/s²), its cabin air breathed");
                BayOf(_adrift).Interact(player);
                double small = Simulation.Economy.Salvage.LiftLimitN / 9.81 / 1000;
                Check(eva.Carried is { Good: "food" } c && Math.Abs(c.Tonnes - small) < 1e-3, $"under 1 g only what one person lifts comes out of its hold ({eva.Carried?.Tonnes * 1000:F1} kg)");
                BayOf(_adrift).Interact(player); // put it back
                Slot(_adrift, "reactor").Damage(1e9f);
                Next(0.2f);
                break;
            }
            case 3: // reactor dead: weightless
                Check(player.Interior.BaseGravity == 0f, "its reactor destroyed, the deck plating goes dead: weightless");
                BayOf(_adrift).Interact(player);
                Check(eva.Carried is { Tonnes: 0.5 }, "weightless, a whole 0.5 t crate comes out");
                HatchOf(_adrift).Interact(player);
                Check(player.State == PlayerCharacter.Mode.Eva && eva.Ship == _adrift && eva.Carried is { Tonnes: 0.5 }, "out through the pirate's hatch with the crate");
                eva.GlobalPosition = ownHatch.OuterWorldPoint;
                _evacWreck = respawn.AddWreck(World.Universe.WorldOrigin.ToUniverse(_ship.GlobalPosition + new Vector3(0f, 0f, -60f)), Quaternion.Identity, _ship.LinearVelocity);
                _evacWreck.Hold.Add(food, 1.0);
                Next(0.1f);
                break;
            case 4: // stow it; a wreck alongside
            {
                Check(eva.StowCrate() && Math.Abs(_ship.State.Cargo.Tonnes("food") - 0.5) < 1e-9, "stowed at the own hatch");
                eva.GlobalPosition = HatchOf(_evacWreck).OuterWorldPoint;
                Next(0.1f);
                break;
            }
            case 5:
                Check(eva.NearHatch?.Ship == _evacWreck, $"a wreck's hatch opens from outside, at orbital speed ({eva.Velocity.Length():F0} m/s)");
                eva.Interact();
                Next(0.2f);
                break;
            case 6: // inside the wreck, then back aboard
                Check(player.Interior.Host == _evacWreck && player.Interior.BaseGravity == 0f && suit.Oxygen.OnSuitSupply,
                      "inside a wreck: weightless and in vacuum (suit on its own oxygen)");
                HatchOf(_evacWreck).Interact(player);
                eva.GlobalPosition = ownHatch.OuterWorldPoint;
                Next(0.1f);
                break;
            case 7:
                eva.Interact();
                Check(player.State == PlayerCharacter.Mode.OnFoot && player.Interior.Host == _ship, "back aboard the own ship");
                // The bail-out off Kessin Claim, held in the belt (an orbiting station drifts against ships near a floating-origin shift).
                var kessin = eco.Station("kessin_claim")!;
                GetNode<World.Universe.WorldOrigin>("../WorldOrigin").Recenter(kessin.UniversePos + new Simulation.Universe.UniversePosition(0, 3000, 0));
                _ship.GlobalTransform = Transform3D.Identity;
                _ship.LinearVelocity = Vector3.Zero;
                _ship.ResetPhysicsInterpolation();
                _ship.State.ApplyDamage(_ship.State.ShieldCharge + 0.9f * _ship.State.HullIntegrity);
                Next(0.3f);
                break;
            case 8: // doomed: bail out; a patrol 600 m off; the ship blows
            {
                Check(Simulation.Crew.Evacuation.Doomed(_ship.State) == "HULL CRITICAL", $"at {_ship.State.HullHealth:P0} hull the ship says abandon ship");
                ownHatch.Interact(player);
                eva.GlobalPosition = ownHatch.OuterWorldPoint + _ship.GlobalBasis.Y * 6f;
                eva.Velocity = _ship.LinearVelocity;
                _rescuer = GetNode<ShipController>("../PatrolShip1");
                GetNode<ShipController>("../PatrolShip2").GetNode("AiPilot").ProcessMode = ProcessModeEnum.Disabled;
                GetNode<World.Universe.WorldOrigin>("../WorldOrigin").Release(_rescuer);
                _rescuer.ProcessMode = ProcessModeEnum.Inherit;
                _rescuer.Freeze = false; // it berthed at Highport earlier (a berthed ship is frozen)
                _rescuer.ResetToFactory(new Transform3D(Basis.Identity, eva.GlobalPosition + new Vector3(-600f, 0f, 0f)));
                _rescuer.LinearVelocity = _ship.LinearVelocity;
                _rescuer.GetNode("AiPilot").ProcessMode = ProcessModeEnum.Inherit;
                _evacCredits = eco.Account.Credits;
                _evacDeaths = respawn.Deaths;
                _evacWrecks = respawn.Wrecks.Count();
                _ship.State.ApplyDamage(1e6f);
                Next(0.5f);
                break;
            }
            case 9:
            {
                var wreck = respawn.Wrecks.Where(w => w != _evacWreck).OrderBy(w => w.GlobalPosition.DistanceTo(eva.GlobalPosition)).First();
                Check(respawn.ShipLost && respawn.Deaths == _evacDeaths && player.State == PlayerCharacter.Mode.Eva && respawn.RespawnIn <= 0f,
                      "the ship is destroyed with the player out on EVA: the ship is lost, the player lives (no death)");
                Check(respawn.Wrecks.Count() == _evacWrecks + 1 && Math.Abs(wreck.Hold.Tonnes("food") - 0.5) < 1e-9, "its wreck drifts there with the cargo");
                var rp = _rescuer.GetNode<Gameplay.Combat.AiPilot>("AiPilot");
                Check(respawn.BeaconOn && respawn.Rescuer?.Ship == _rescuer,
                      $"the suit's distress beacon calls the nearest patrol ({respawn.Rescuer?.Ship.Name ?? "nobody"}; {rp.SupplyState})");
                Next(0f);
                _evacAt = _time; // from here: wait for the pickup
                _pickupFrom = _time;
                break;
            }
            case 10:
                if (eva.NearHatch?.Ship != _rescuer)
                {
                    if (_time - _pickupFrom < 120f) return;
                    Check(false, $"the patrol brings its hatch to the player within 120 s (still {_rescuer.GlobalPosition.DistanceTo(eva.GlobalPosition):F0} m off)");
                    Finish();
                    return;
                }
                float rel = (_rescuer.LinearVelocity - eva.Velocity).Length();
                Check(rel < 1f, $"{_time - _pickupFrom:F0} s later the patrol holds its open hatch at the player ({rel:F2} m/s relative)");
                eva.Interact();
                Next(0.3f);
                break;
            case 11:
            {
                var pilot = _rescuer.GetNode<Gameplay.Combat.AiPilot>("AiPilot");
                Check(player.Interior.Host == _rescuer && player.Interior.BaseGravity > 9f && !suit.Oxygen.OnSuitSupply,
                      "aboard the patrol: its gravity, its air");
                Check(pilot.SupplyState == Gameplay.Combat.AiPilot.Supply.Returning && pilot.Base != null, $"it heads home to {pilot.Base?.DisplayName ?? "no base"}");
                if (pilot.Base is { } b) { _rescuer.GlobalPosition = b.GlobalTransform * new Vector3(0f, 6f, 1500f); _rescuer.LinearVelocity = b.RelativeVelocity; _rescuer.ResetPhysicsInterpolation(); }
                Next(0.2f); // (the flight home skipped: put it at its approach point, then the hangar mouth)
                break;
            }
            case 12:
            {
                var b = _rescuer.GetNode<Gameplay.Combat.AiPilot>("AiPilot").Base;
                if (b != null) { _rescuer.GlobalPosition = b.GlobalTransform * Gameplay.Ships.TrafficPilot.MouthLocal; _rescuer.LinearVelocity = b.RelativeVelocity; _rescuer.ResetPhysicsInterpolation(); }
                Next(0.5f);
                break;
            }
            case 13:
            {
                long fee = eco.Data.InsuranceDeductible;
                Check(!respawn.ShipLost && respawn.Deaths == _evacDeaths && player.State == PlayerCharacter.Mode.OnFoot && player.Interior != _ship.GetNode<ShipInterior>("Hull")
                      && _ship.DockedAt != null && !_ship.State.Destroyed,
                      $"docked, the player steps off at the station and the insurer's replacement waits on the pad ({respawn.LastRevival})");
                Check(eco.Account.Credits == _evacCredits - fee, $"picked up alive: the insurer bills {_evacCredits - eco.Account.Credits} cr, no infirmary (expected {fee})");
                Finish();
                break;
            }
        }
    }

    bool _evacPlaced;

    /// <summary>The adrift pirate alongside, and out through the own hatch to its hatch.</summary>
    void ContinueEvacSetup(PlayerCharacter player, EvaController eva, Gameplay.Interaction.Airlock ownHatch, Simulation.Economy.CommodityDefinition food)
    {
        var at = _ship.GlobalTransform;
        Gameplay.Interaction.Airlock HatchOf(Node3D vessel) => vessel.GetChildren().OfType<Gameplay.Interaction.Airlock>().First();
        Simulation.Ships.ComponentState Slot(ShipController ship, string slot) => ship.State.Components.Single(c => c.Slot == slot);
                _adrift = GetNode<ShipController>("../EnemyShip");
                _adrift.GetNode("AiPilot").ProcessMode = ProcessModeEnum.Disabled;
                var origin = GetNode<World.Universe.WorldOrigin>("../WorldOrigin");
                origin.Release(_adrift); // it may be parked far off: back in play here
                _adrift.ProcessMode = ProcessModeEnum.Inherit;
                _adrift.Freeze = false;
                _adrift.ResetToFactory(at.Translated(new Vector3(40f, 0f, 0f)));
                _adrift.LinearVelocity = _ship.LinearVelocity;
                Slot(_adrift, "main_engine").Damage(1e9f); // engine gone, reactor still running: adrift with power
                _adrift.State.Cargo.Add(food, 2.0);
                ownHatch.Interact(player);
                eva.InputEnabled = false;
                eva.GlobalPosition = HatchOf(_adrift).OuterWorldPoint;
                eva.Velocity = _ship.LinearVelocity; // in orbit with the station, like the ships (the body's velocity reads back a tick late)
    }

    float _pickupFrom;

    void Finish()
    {
        _evacPhase = false;
        GD.Print(_pass ? "SMOKE TEST PASSED" : "SMOKE TEST FAILED");
        GetTree().Quit(_pass ? 0 : 1);
        SetPhysicsProcess(false);
    }

    int _gravityStep;

    /// <summary>Fly into Veyra Highport's hangar, dock, walk down onto the deck, board again via the gantry, undock.</summary>
    void StartStationPhase()
    {
        _stationPhase = true;
        _stationStart = _time;
        var station = GetNode<World.Stations.OrbitalAnchor>("../VeyraHighport");
        World.Universe.WorldOrigin.Reset(station.UniversePos); // the orbiting station at the engine origin
        station.Call("_PhysicsProcess", 0.0);
        var port = GetNode<DockingPort>("../VeyraHighport/Highport/DockingPort");
        // Inside the hangar, 10 m short of the pad, moving with the station (it orbits at ~4 km/s).
        // Placed mid-tick, a free body is still integrated this step while the station is already at its end-of-step pose:
        // start the ship one step back along the shared orbital motion so the two stay together.
        _ship.GlobalTransform = port.GlobalTransform.Translated(station.GlobalBasis * new Vector3(0f, 0f, 10f) - port.StationVelocity * (float)GetPhysicsProcessDeltaTime());
        _ship.LinearVelocity = port.StationVelocity;
        _ship.AngularVelocity = Vector3.Zero;
        _ship.ResetPhysicsInterpolation();
        _ship.FlightAssist = true; // station-keeping must hold us to the orbiting station, not brake us to the planet's frame
        _ship.Command = default;
        Check(port.StationVelocity.Length() > 4000f && port.StationVelocity.Length() < 4300f,
              $"Veyra Highport orbits at {port.StationVelocity.Length():F0} m/s, once every {station.PeriodS / 3600:F1} h");
    }

    void StationPhase()
    {
        var port = GetNode<DockingPort>("../VeyraHighport/Highport/DockingPort");
        var player = GetNode<PlayerCharacter>("../Player");
        var stationBody = GetNode<Node3D>("../VeyraHighport/Highport");
        if (_stationStep == 0 && _time >= _stationStart + 0.5f)
        {
            _stationStep = 1;
            Check(_ship.ReferenceName == "Veyra Highport" && port.RelativeSpeed(_ship) < 0.5f,
                  $"flight assist holds the ship relative to the orbiting station ({port.RelativeSpeed(_ship):F2} m/s relative, at 4.1 km/s)");
            _ship.FlightAssist = false;
            Check(port.InRange(_ship) && port.Toggle(_ship) && _ship.DockedAt == port && _ship.Freeze, "inside Veyra Highport's hangar: K docks, the clamps hold the ship");
            Check(_ship.GlobalPosition.DistanceTo(port.GlobalPosition) < 0.01f, "the ship sits on the pad");
            _ship.GetNode<Gameplay.Interaction.Airlock>("DorsalHatch").Interact(player);
            Check(player.Interior.Host == stationBody, "docked, the hatch leads down onto the station deck (the player is on the station's grid)");
            player.MoveToGrid(player.Interior, port.DeckStand + Vector3.Up, Vector3.Forward); // let go 1 m above the deck
            var stationAnchor = GetNode<World.Stations.OrbitalAnchor>("../VeyraHighport");
            Check(GetNode<World.Economy.TrafficController>("../TrafficController").Launch(stationAnchor, true, "Test Trader"), "a trader arriving at Highport becomes a real ship");
            _trafficShip = GetNode<ShipController>("../TrafficShip1");
            _trafficStartDistance = _trafficShip.GlobalPosition.DistanceTo(stationAnchor.GlobalTransform * Gameplay.Ships.TrafficPilot.JumpLocal);
        }
        else if (_stationStep == 1 && _time >= _stationStart + 2.5f)
        {
            _stationStep = 2;
            var local = player.Interior.ToShipLocal(player.GlobalPosition);
            Check(local.Y > 0.85f && local.Y < 1.05f,
                  $"artificial gravity: let go 1 m above the hangar deck, the player drops onto it (station-local {local})");
            Check(DoorBlocks(player.Interior), "the hangar's inner door is shut: it blocks the way into the station");
            GetNode<Gameplay.Interaction.Door>("../VeyraHighport/Highport/HangarDoor").Interact(player);
        }
        else if (_stationStep == 2 && _time >= _stationStart + 4.5f)
        {
            _stationStep = 3;
            Check(!DoorBlocks(player.Interior), "F opens it: the way into the corridor is clear");
            var ops = GetNode<Label3D>("../VeyraHighport/Highport/OpsDisplay");
            Check(ops.Text.Contains("KESTREL MK I  CLAMPED"), "the operations screen shows our ship clamped on pad 1");
            Check(ops.Text.Contains("TRAFFIC") && ops.Text.Contains("KESSIN FREIGHT"), "the operations screen lists trader traffic (Kessin Freight is docked here)");
            var stationAnchor = GetNode<World.Stations.OrbitalAnchor>("../VeyraHighport");
            var arriving = GetNode<Gameplay.Ships.TrafficPilot>("../TrafficController/Pilot1");
            int trafficId = _combat.IdOf(_trafficShip!);
            Check(_trafficStartDistance > 50_000f && arriving.Jumping && _trafficShip!.State.Drive!.State == Simulation.Ships.LongRangeDrive.DriveState.Cruising
                  && !_ship.State.Sensors.Contacts.Any(c => c.Id == trafficId),
                  $"it drops in on the long-range drive from {_trafficShip!.GlobalPosition.DistanceTo(stationAnchor.GlobalTransform * Gameplay.Ships.TrafficPilot.JumpLocal) / 1000f:F1} km (first seen {_trafficStartDistance / 1000f:F0} km out), out of combat while cruising");
            var lift = GetNode<Gameplay.Interaction.Elevator>("../VeyraHighport/Highport/Lift");
            player.MoveToGrid(player.Interior, new Vector3(3.8f, 0f, -83.2f), Vector3.Forward); // onto the lift platform in the operations room
            lift.Request(1);
        }
        else if (_stationStep == 3 && _time >= _stationStart + 11f)
        {
            _stationStep = 4;
            var lift = GetNode<Gameplay.Interaction.Elevator>("../VeyraHighport/Highport/Lift");
            var up = player.Interior.ToShipLocal(player.GlobalPosition);
            Check(lift.AtTop && up.Y > 10.8f && up.Y < 11.1f, $"the lift carries the player up to the observation deck (feet at {up.Y - 0.95f:F2} m)");
            var mouth = GetNode<World.Stations.OrbitalAnchor>("../VeyraHighport").GlobalTransform * Gameplay.Ships.TrafficPilot.MouthLocal;
            var jumpPoint = GetNode<World.Stations.OrbitalAnchor>("../VeyraHighport").GlobalTransform * Gameplay.Ships.TrafficPilot.JumpLocal;
            float closed = jumpPoint.DistanceTo(mouth) - _trafficShip!.GlobalPosition.DistanceTo(mouth);
            float rel = (_trafficShip.LinearVelocity - _trafficShip.ReferenceVelocity).Length();
            Check(!GetNode<Gameplay.Ships.TrafficPilot>("../TrafficController/Pilot1").Jumping && _trafficShip.Visible && _trafficShip.State.Mode == Simulation.Ships.ShipMode.Flight
                  && closed > 20f && rel > 5f && rel < 100f && _trafficShip.ReferenceName == "Veyra Highport",
                  $"it dropped out at the jump point and flies in toward the hangar: {closed:F0} m closed at {rel:F0} m/s relative to the orbiting station");
            var terminal = GetNode<Gameplay.Interaction.TradeTerminal>("../VeyraHighport/Highport/TradeTerminal");
            var panel = GetNode<Presentation.HUD.TradePanel>("../HUD/TradePanel");
            _creditsBefore = GetNode<World.Economy.EconomyWorld>("../EconomyWorld").Account.Credits;
            terminal.Interact(player);
            Check(panel.IsOpen && player.InputLocked && terminal.Market?.Definition.Id == "veyra_highport", "the operations room's terminal opens Highport's market (movement locked)");
            Input.ParseInputEvent(new InputEventKey { PhysicalKeycode = Key.B, Keycode = Key.B, Pressed = true }); // buy 1 t of the first good (food)
            GetNode<World.Economy.EconomyWorld>("../EconomyWorld").Account.Credits += 30000; // enough for a ship
            _creditsBefore += 30000;
            Input.ParseInputEvent(new InputEventKey { PhysicalKeycode = Key.H, Keycode = Key.H, Pressed = true }); // buy a ship + captain
        }
        else if (_stationStep == 4 && _time >= _stationStart + 11.5f)
        {
            _stationStep = 5;
            var eco = GetNode<World.Economy.EconomyWorld>("../EconomyWorld");
            var market = eco.Market("veyra_highport")!;
            Check(eco.Fleet.Count() == 1 && eco.Fleet.First().Location == "veyra_highport",
                  "pressing H bought a Kestrel with a captain: it trades for us from Highport");
            long paid = _creditsBefore - eco.Account.Credits - eco.Data.FleetShipPrice;
            Check(System.Math.Abs(_ship.State.Cargo.Tonnes("food") - 1) < 1e-9 && paid > 0 && paid <= market.AskPrice("food"),
                  $"pressing B bought 1 t of food for {paid} cr: it's loaded into the docked ship's hold");
            // Dock service (TD-078): a hit through the shields, then R at the open terminal.
            _ship.State.ApplyDamage(_ship.State.ShieldCharge + 250f);
            _serviceQuote = Simulation.Economy.ShipService.Quote(_ship.State, market, eco.Data).Sum(l => l.Cost);
            _creditsBeforeService = eco.Account.Credits;
            Input.ParseInputEvent(new InputEventKey { PhysicalKeycode = Key.R, Keycode = Key.R, Pressed = true });
            Input.ParseInputEvent(new InputEventKey { PhysicalKeycode = Key.Escape, Keycode = Key.Escape, Pressed = true });
        }
        else if (_stationStep == 5 && _time >= _stationStart + 12f)
        {
            _stationStep = 6;
            var economyNow = GetNode<World.Economy.EconomyWorld>("../EconomyWorld");
            Check(_ship.State.RepairNeededHp < 1f && _ship.State.PropellantNeededKg < 1f && _serviceQuote > 0
                  && economyNow.Account.Credits == _creditsBeforeService - _serviceQuote,
                  $"R at the terminal: the docked ship is repaired, refuelled and rearmed for the quoted {_serviceQuote:N0} cr");
            Check(!GetNode<Presentation.HUD.TradePanel>("../HUD/TradePanel").IsOpen && !player.InputLocked, "Esc closes the terminal and frees movement");
            // World save: save docked with cargo, change things, load: everything comes back, clamped on the pad.
            var saver = GetNode<ShipQuickSave>("../ShipQuickSave");
            saver.SavePath = "user://saves/smoke_world.json"; // never touch the player's save
            var economy = GetNode<World.Economy.EconomyWorld>("../EconomyWorld");
            long savedCredits = economy.Account.Credits;
            double savedFood = _ship.State.Cargo.Tonnes("food");
            // Contracts (TD-080): Highport runs short of food; the Authority's job board offers a delivery; we take it.
            economy.Market("veyra_highport")!.SetStock("food", 20);
            economy.RefreshContracts(force: true);
            var offer = economy.Contracts.Offers.FirstOrDefault(o => o.Kind == Simulation.Contracts.ContractKind.Delivery && o.Station == "veyra_highport");
            Check(offer is { Target: "food" } && economy.Contracts.Accept(offer.Id, economy.Now) != null,
                  $"Highport short of food: the job board offers \"{offer?.Describe(economy.Data)}\" for {offer?.Reward:N0} cr; accepted");
            Check(saver.Save(), "F5 saves the world");
            Simulation.Economy.Trade.Buy(economy.Market("veyra_highport")!, _ship.State.Cargo, economy.Account, economy.Data.Commodity("water"), 2);
            bool loaded = saver.Load();
            Check(loaded && economy.Account.Credits == savedCredits && System.Math.Abs(_ship.State.Cargo.Tonnes("food") - savedFood) < 1e-9
                  && _ship.State.Cargo.Tonnes("water") == 0 && _ship.DockedAt == port && _ship.GlobalPosition.DistanceTo(port.GlobalPosition) < 0.01f,
                  $"F6 loads it back: {savedCredits:N0} cr, {savedFood:F0} t food, docked on Highport's pad");
            Check(economy.Fleet.Count() == 1, "the player's fleet comes back with the save");
            if (economy.Contracts.Active.FirstOrDefault() is { } job)
            {
                Check(job.Id == offer!.Id, "the accepted contract comes back with the save (v6)");
                var food = economy.Data.Commodity("food");
                _ship.State.Cargo.Add(food, job.Amount - _ship.State.Cargo.Tonnes("food")); // loaded up for the job
                long creditsBefore = economy.Account.Credits;
                double stockBefore = economy.Market("veyra_highport")!.Stock("food");
                var done = economy.Contracts.Deliver("veyra_highport", economy.Market("veyra_highport")!, _ship.State.Cargo, economy.Account, economy.Data, _combat.Reputation);
                Check(done.Count == 1 && economy.Account.Credits == creditsBefore + job.Reward && _ship.State.Cargo.Tonnes("food") == 0
                      && economy.Market("veyra_highport")!.Stock("food") == stockBefore + job.Amount && economy.Contracts.Active.Count == 0,
                      $"handed in at Highport: {job.Amount:0} t of food into its stores, {job.Reward:N0} cr paid, contract done");
            }
            else Check(false, "the accepted contract comes back with the save (v6)");
            GetNode<Gameplay.Interaction.BoardingGantry>("../VeyraHighport/Highport/Gantry").Interact(player);
            Check(player.Interior.Host == _ship, "the gantry takes the player back aboard");
            Check(port.Toggle(_ship) && _ship.DockedAt == null && !_ship.Freeze, "K again releases the clamps");
            _stationPhase = false;
            StartRaidPhase();
        }
    }

    /// <summary>Ray through the hangar's inner doorway in the station's walkable grid.</summary>
    bool DoorBlocks(ShipInterior grid)
    {
        var query = PhysicsRayQueryParameters3D.Create(grid.ToProxy(new Vector3(0f, 1.2f, -53f)), grid.ToProxy(new Vector3(0f, 1.2f, -60f)), ShipInterior.GridLayer);
        return GetViewport().World3D.DirectSpaceState.IntersectRay(query).Count > 0;
    }

    /// <summary>Ray through the Kestrel's cockpit doorway in its walkable grid.</summary>
    bool DoorwayBlocked()
    {
        var grid = _ship.GetNode<ShipInterior>("Hull");
        var query = PhysicsRayQueryParameters3D.Create(grid.ToProxy(new Vector3(0f, -0.2f, -3.0f)), grid.ToProxy(new Vector3(0f, -0.2f, -4.0f)), ShipInterior.GridLayer);
        return GetViewport().World3D.DirectSpaceState.IntersectRay(query).Count > 0;
    }

    /// <summary>Hold W inside the ship (zero g, as a player would): the body must actually move.</summary>
    void StartWalkPhase()
    {
        _walkPhase = true;
        _walkStart = _time;
        var player = GetNode<PlayerCharacter>("../Player");
        player.MoveToGrid(player.Interior, new Vector3(0f, -1f, 1f), Vector3.Forward); // mid-cabin, facing the cockpit
        _walkFrom = player.Interior.ToShipLocal(player.GlobalPosition);
        var door = _ship.GetNode<Gameplay.Interaction.Door>("CockpitDoor");
        if (!door.Open) door.Interact(player); // the rock hits may have holed the cabin and shut it: F opens it
        Input.ActionPress("move_forward");
    }

    void WalkPhase()
    {
        if (_time < _walkStart + 1.5f) return;
        Input.ActionRelease("move_forward");
        var player = GetNode<PlayerCharacter>("../Player");
        var moved = player.Interior.ToShipLocal(player.GlobalPosition) - _walkFrom;
        Check(moved.Z < -4f, $"holding W inside the ship walks the player toward the cockpit without stalling ({-moved.Z:F2} m in 1.5 s, velocity {player.Velocity})");
        float z = player.Interior.ToShipLocal(player.GlobalPosition).Z;
        Check(!DoorwayBlocked() && z < -3.6f, $"through the open cockpit door into the cockpit (z {z:F2}, bulkhead at -3.5)");
        _walkPhase = false;
        StartBreachPhase();
    }

    /// <summary>A trader leaving Kessin Claim is jammed; a pirate alongside for 20 s boards it. Then: destroy the pirate first, the raid is off.</summary>
    void StartRaidPhase()
    {
        _raidPhase = true;
        _raidStart = _time;
        var claim = GetNode<World.Stations.OrbitalAnchor>("../KessinClaim");
        GetNode<World.Universe.WorldOrigin>("../WorldOrigin").Recenter(claim.UniversePos);
        claim.Call("_PhysicsProcess", 0.0);
        _ship.GlobalTransform = new Transform3D(Basis.Identity, claim.GlobalTransform * new Vector3(1500f, 0f, 2000f));
        _ship.LinearVelocity = Vector3.Zero;
        _ship.ResetPhysicsInterpolation();
        foreach (var name in new[] { "EnemyShip2", "EnemyShip3" }) GetNode($"../{name}/AiPilot").ProcessMode = ProcessModeEnum.Disabled;
        LaunchRaid();
    }

    Simulation.Economy.Trader RaidTrader => GetNode<World.Economy.EconomyWorld>("../EconomyWorld").Traders.First(t => t.Name == "Claim Runner");

    void LaunchRaid()
    {
        var claim = GetNode<World.Stations.OrbitalAnchor>("../KessinClaim");
        var traffic = GetNode<World.Economy.TrafficController>("../TrafficController");
        var trader = RaidTrader;
        trader.Restore(Simulation.Economy.Trader.TraderState.Travelling, "kessin_claim", "veyra_highport", "ore", 999, trader.Account.Credits, raidPending: true);
        var pirate = GetNode<ShipController>("../EnemyShip");
        GetNode("../EnemyShip/AiPilot").ProcessMode = ProcessModeEnum.Inherit;
        var jump = claim.GlobalTransform * TrafficPilot.JumpLocal;
        pirate.ResetToFactory(new Transform3D(Basis.Identity, jump + new Vector3(200f, 0f, 0f)));
        Check(traffic.Launch(claim, false, trader.Name, trader) && traffic.Comms.StartsWith("MAYDAY") && traffic.RaidUnderway,
              $"a raided departure is jammed and calls for help: \"{traffic.Comms}\"");
        _raidTeleport = traffic.Pilots.Last(p => p.Busy); // moved to the jump point next tick (just back in physics this tick)
        _raidJump = jump;
        GetNode("../EnemyShip/AiPilot").ProcessMode = ProcessModeEnum.Disabled; // hold the pirate alongside (no dogfight)
        pirate.Command = default;
    }

    double _standingBefore;
    bool _patrolCruiseSeen, _rotationStarted, _patrolDocked;
    float _undockedAt = -1f;
    long _serviceQuote, _creditsBeforeService;
    float _cruiseSince = -1f;
    float _patrolStart;

    /// <summary>A third raid with the pirate standing off (no boarding) and an authority patrol 3 km out: the patrol must come and win.</summary>
    void StartPatrolRescue()
    {
        _patrolStart = _time;
        _creditsBefore = GetNode<World.Economy.EconomyWorld>("../EconomyWorld").Account.Credits;
        var claim = GetNode<World.Stations.OrbitalAnchor>("../KessinClaim");
        var jump = claim.GlobalTransform * TrafficPilot.JumpLocal;
        var patrol = GetNode<ShipController>("../PatrolShip1");
        GetNode<World.Universe.WorldOrigin>("../WorldOrigin").Release(patrol); // it may be parked: bring it into play here
        patrol.ProcessMode = ProcessModeEnum.Inherit;
        patrol.ResetToFactory(new Transform3D(Basis.Identity, jump + new Vector3(0f, 0f, 3000f)));
        patrol.GetNode("AiPilot").ProcessMode = ProcessModeEnum.Inherit;
        Check(_combat.AreHostile(patrol, _combat.IdOf(GetNode<ShipController>("../EnemyShip"))), "the authority patrol and the pirates are hostile (faction data)");
        LaunchRaid();
        var pirate = GetNode<ShipController>("../EnemyShip");
        pirate.GlobalPosition = jump + new Vector3(1500f, 0f, 0f); // beyond boarding range: only a fight ends this raid
        pirate.ResetPhysicsInterpolation();
    }

    TrafficPilot? _raidTeleport;
    Vector3 _raidJump;

    void RaidPhase()
    {
        var traffic = GetNode<World.Economy.TrafficController>("../TrafficController");
        if (_raidTeleport != null) // skip the 40 s flight out: it's already at the jump point
        {
            _raidTeleport.Ship.GlobalPosition = _raidJump;
            _raidTeleport.Ship.ResetPhysicsInterpolation();
            _raidTeleport = null;
        }
        if (_raidStep == 0 && _time >= _raidStart + 22f)
        {
            _raidStep = 1;
            Check(!traffic.RaidUnderway && traffic.Comms.Contains("boarded") && RaidTrader.RaidPending,
                  $"20 s with a pirate alongside: \"{traffic.Comms}\" (the cargo won't arrive)");
            _creditsBefore = GetNode<World.Economy.EconomyWorld>("../EconomyWorld").Account.Credits;
            _standingBefore = _combat.Reputation.Standing("traders");
            LaunchRaid();
            var raider = GetNode<ShipController>("../EnemyShip");
            var den = GetNode<World.Economy.EconomyWorld>("../EconomyWorld");
            if (raider.State.Cargo.UsedM3 == 0) // this test re-armed it with ResetToFactory, past its pilot's set-out stocking
                Simulation.Economy.Salvage.StockPirate(raider.State.Cargo, den.PirateStash, den.Data, new global::System.Random(1));
            GetNode<ShipController>("../EnemyShip").State.ApplyHit(global::System.Numerics.Vector3.Zero, 1e9f, _combat.IdOf(_ship)); // the player gets there first
        }
        else if (_raidStep == 1 && _time >= _raidStart + 23f)
        {
            _raidStep = 2;
            var credits = GetNode<World.Economy.EconomyWorld>("../EconomyWorld").Account.Credits;
            Check(credits == _creditsBefore + traffic.RescueReward + PlayerRespawn.PirateBounty, "the rescued trader pays the reward (and the stations the bounty)");
            Check(_combat.Reputation.Standing("traders") > _standingBefore, $"the traders think better of the player ({_standingBefore:F0} → {_combat.Reputation.Standing("traders"):F0})");
            Check(!traffic.RaidUnderway && traffic.Comms.Contains("driven off") && !RaidTrader.RaidPending,
                  $"destroy the pirate first: \"{traffic.Comms}\" (raid called off, cargo saved)");
            Check(traffic.Pilots.Any(p => p.Jumping), "the released traders spool and jump out instead of vanishing");
            var pirate = GetNode<ShipController>("../EnemyShip");
            var hulk = GetTree().GetNodesInGroup(Gameplay.Ships.Wreck.Group).OfType<Gameplay.Ships.Wreck>()
                .Where(w => w.Faction == Gameplay.Combat.CombatWorld.Pirates).MinBy(w => w.GlobalPosition.DistanceTo(pirate.GlobalPosition));
            Check(hulk != null && hulk.Hold.UsedM3 > 0 && hulk.LifetimeS > 0,
                  $"the destroyed pirate left a drifting wreck with its loot aboard ({(hulk == null ? "none" : string.Join(", ", hulk.Hold.Goods.Select(g => $"{hulk.Hold.Tonnes(g):F2} t {g}")))})");
            Check(_combat.Hazards(_ship, Vector3.Zero).ToArray().Any(o => hulk != null && o.Radius == hulk.RadiusM),
                  "AI pilots see the wreck as a hazard");
        }
        else if (_raidStep == 2 && traffic.Pilots.Any(p => !p.Busy))
        {
            _raidStep = 3; // a traffic ship is free again: its jump out is over
            StartPatrolRescue();
        }
        else if (_raidStep == 3 && (!traffic.RaidUnderway || _time >= _patrolStart + 180f))
        {
            var patrol = GetNode<ShipController>("../PatrolShip1");
            Check(!traffic.RaidUnderway && traffic.Comms.Contains("driven off") && !traffic.Comms.Contains("cr sent")
                  && GetNode<World.Economy.EconomyWorld>("../EconomyWorld").Account.Credits == _creditsBefore,
                  $"an authority patrol answers the mayday and drives the pirate off in {_time - _patrolStart:F0} s; the player is paid nothing: \"{traffic.Comms}\"");
            Check(patrol.GetNode<Gameplay.Combat.AiPilot>("AiPilot").Alive && !_combat.AreHostile(patrol, _combat.IdOf(_ship)),
                  "the patrol survives and is not hostile to the player");
            // Resupply (TD-078): sent home for a refit (5 s here, 10 min in play), it flies in along Kessin Claim's hangar axis.
            var pilot = patrol.GetNode<Gameplay.Combat.AiPilot>("AiPilot");
            patrol.State.ApplyDamage(patrol.State.ShieldCharge + 200f);
            pilot.ResupplySeconds = 5f;
            pilot.ResupplyNow();
            Check(pilot.SupplyState == Gameplay.Combat.AiPilot.Supply.Returning && pilot.Base?.MarketId == "kessin_claim",
                  "low on supplies, the patrol breaks off for its base: Kessin Claim (the traders' station: not hostile to the authority)");
            _raidStep = 5;
            _patrolStart = _time;
        }
        else if (_raidStep == 5)
        {
            var patrol = GetNode<ShipController>("../PatrolShip1");
            var pilot = patrol.GetNode<Gameplay.Combat.AiPilot>("AiPilot");
            if (pilot.SupplyState == Gameplay.Combat.AiPilot.Supply.Docked && !_patrolDocked)
            {
                _patrolDocked = true;
                Check(!patrol.Visible && !pilot.Alive, $"{_time - _patrolStart:F0} s later it is inside the claim's hangar, out of the fight");
            }
            if ((_patrolDocked && pilot.SupplyState == Gameplay.Combat.AiPilot.Supply.OnDuty) || _time >= _patrolStart + 240f)
            {
                Check(_patrolDocked && pilot.SupplyState == Gameplay.Combat.AiPilot.Supply.OnDuty && patrol.Visible
                      && patrol.State.RepairNeededHp < 1f && patrol.State.PropellantNeededKg < 1f,
                      $"refitted, it comes out of the hangar and goes back on duty ({_time - _patrolStart:F0} s round trip)");
                _undockedAt = _time;
                pilot.ResupplySeconds = 600f;
                // The held wing pirates drift wherever the earlier phases left them; keep them out of the duty-change test,
                // or a patrol that is (rightly) engaging one refuses to leave its post.
                foreach (var name in new[] { "EnemyShip2", "EnemyShip3" }) GetNode<Node3D>($"../{name}").Visible = false;
                _raidStep = 4;
                _patrolStart = _time;
                GetNode("../PatrolRotation").ProcessMode = ProcessModeEnum.Inherit;
            }
        }
        else if (_raidStep == 4)
        {
            var rotation = GetNode<Gameplay.Combat.PatrolRotation>("../PatrolRotation");
            var patrol = GetNode<ShipController>("../PatrolShip1");
            if (_undockedAt >= 0f && _time >= _undockedAt + 1f)
            {
                float rel = patrol.LinearVelocity.Length();
                Check(rel < 150f, $"out of the hangar it flies off normally ({rel:F0} m/s a second later: not thrown by the structure)");
                _undockedAt = -1f;
            }
            if (!_rotationStarted)
            {
                // The fight just ended: the patrol takes a tick or two to stand down before it will leave.
                if (rotation.RotateNow())
                {
                    _rotationStarted = true;
                    Check(patrol.State.Mode == Simulation.Ships.ShipMode.Nav, $"a change of duty: the patrol switches to Nav mode for the jump to Veyra Highport ({_time - _patrolStart:F1} s after the fight)");
                }
                else if (_time < _patrolStart + 5f) return;
                else _patrolStart = -1e9f; // never started: the check below fails and says so
            }
            if (rotation.Jump is { Cruising: true } && !_patrolCruiseSeen)
            {
                if (_cruiseSince < 0f) _cruiseSince = _time;
                else if (_time - _cruiseSince > 0.3f) // sensor pictures are a tick behind
                {
                    _patrolCruiseSeen = true;
                    int id = _combat.IdOf(patrol);
                    Check(!_ship.State.Sensors.Contacts.Any(c => c.Id == id),
                          $"the patrol aligns, spools and jumps after {_cruiseSince - _patrolStart:F1} s; mid-jump it is out of combat (no sensor contact)");
                }
            }
            if (rotation.Jump == null || _time >= _patrolStart + 300f)
            {
                var origin = GetNode<World.Universe.WorldOrigin>("../WorldOrigin");
                var at = origin.ParkedAt(patrol);
                double off = at is { } p ? p.DistanceTo(rotation.Post) : double.PositiveInfinity;
                // The post moves on with Veyra (~30 km/s) and the station: allow one tick of that since it was last placed.
                double allowed = Simulation.Ships.LongRangeDrive.ArriveM + 35_000 * GetPhysicsProcessDeltaTime(); // the delta already carries the time scale
                Check(_patrolCruiseSeen && rotation.Jump == null && rotation.AtStation && off < allowed && patrol.State.Mode == Simulation.Ships.ShipMode.Flight,
                      $"{_time - _patrolStart:F0} s later it drops out at its Highport post, 1.5 AU away ({off:F0} m off the moving post, within {allowed:F0} m), parked out of the player's sight");
                rotation.ProcessMode = ProcessModeEnum.Disabled;
                patrol.GetNode("AiPilot").ProcessMode = ProcessModeEnum.Disabled;
                _raidPhase = false;
                StartGravityPhase();
            }
        }
    }
}
