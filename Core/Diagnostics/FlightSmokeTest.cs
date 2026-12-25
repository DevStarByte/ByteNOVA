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
            SuitChange();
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
        if (_fleetPhase)
        {
            FleetPhase();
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
        if (_streamPhase)
        {
            StreamingPhase();
            return;
        }
        if (_miningPhase)
        {
            MiningPhase();
            return;
        }
        if (_agentPhase)
        {
            AgentPhase();
            return;
        }
        if (_warPhase)
        {
            WarPhase();
            return;
        }
        if (_firePhase)
        {
            FirePhase();
            return;
        }
        if (_buildPhase)
        {
            BuildPhase();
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
            if (_salvageStep <= 8) { if (_time >= _salvageStepAt + 0.15f) SalvageStep(); return; } // a physics tick to find the hatch
            if (_time < _backFromRespawnAt + 0.1f) return; // CombatWorld rebuilds its rock list for the field we're back in
            // Rocks go in on a wall-clock budget: on a busy machine the ship would reach one that isn't solid yet.
            if (_time < _backFromRespawnAt + 60f && !GetTree().GetNodesInGroup(World.Asteroids.AsteroidField.Group).Cast<World.Asteroids.AsteroidField>().All(f => f.Complete)) return;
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
        player.PlaceOutside(_ship.GetNode<Gameplay.Interaction.Airlock>("DorsalHatch")); // test placement: out on EVA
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
        bool first = _salvageStep <= 4;
        switch ((_salvageStep - 1) % 4)
        {
            case 0: // at the wreck's open hatch: float in through the doorway
                if (first) Check(eva.NearHatch == wreckHatch && wreckHatch.OuterOpen, $"at the wreck's hatch: it stands open ({eva.NearHatch?.Label(_ship) ?? "none in reach"})");
                FloatIn(eva, wreckHatch);
                break;
            case 1: // inside: a crate from the bay, then out through the doorway
                var bay = _wreck.GetChildren().OfType<Gameplay.Interaction.CargoAccess>().First();
                var suit = GetNode<PilotSuit>("../PilotSuit");
                if (first)
                    Check(player.State == PlayerCharacter.Mode.OnFoot && player.Interior.Host == _wreck && player.Interior.BaseGravity == 0f && suit.Oxygen.OnSuitSupply,
                          $"floated in through the doorway onto the wreck's own grid: weightless, vacuum, the suit on its own oxygen ({player.State})");
                bay.Interact(player);
                if (first)
                    Check(eva.Carried is { Good: "food", Tonnes: 0.5 } && Math.Abs(_wreck.Hold.Tonnes("food") - 0.5) < 1e-9 && eva.Pack.LoadKg == 500f,
                          "at the wreck's cargo bay the player takes a 0.5 t crate of food (weightless, so a whole crate)");
                StepOut(player, wreckHatch);
                break;
            case 2: // out on EVA with the crate
                if (first)
                {
                    Check(player.State == PlayerCharacter.Mode.Eva && eva.Ship == _wreck && eva.Carried != null, "and goes out through the wreck's doorway with it");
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
        if (_salvageStep <= 8) return;

        Check(Math.Abs(_ship.State.Cargo.Tonnes("food") - 1.0) < 1e-9 && _wreck.Hold.UsedM3 == 0 && _combat.Reputation.Standing("traders") == _traderStanding,
              "two trips recover the whole tonne; taking back your own cargo is no theft");
        _ship.State.Cargo.Remove(GetNode<World.Economy.EconomyWorld>("../EconomyWorld").Data.Commodity("food"), 1.0); // later phases start with an empty hold
        player.ReturnAboard(); // test placement: the walk through the own airlock is the EVA phase's
        Check(player.State == PlayerCharacter.Mode.OnFoot && player.Interior.Host == _ship, "back aboard");
        eva.InputEnabled = true;

        // Back to the test's own start point for the phases that follow (aboard, so the recentre takes the ship along).
        GetNode<World.Universe.WorldOrigin>("../WorldOrigin").Recenter(_spawnPosition);
        _ship.GlobalTransform = Transform3D.Identity;
        _ship.LinearVelocity = Vector3.Zero;
        _ship.ResetPhysicsInterpolation();
        _backFromRespawnAt = _time;
    }

    // TD-083 test placements: into a hatch's doorway from outside, or a step past it from inside. The walks themselves
    // (no placement anywhere) are the EVA phase's and the station phase's.
    static void FloatIn(EvaController eva, Gameplay.Interaction.Airlock hatch)
    {
        eva.GlobalPosition = hatch.Ship.GlobalTransform * (hatch.OpeningCenter + hatch.OpeningNormal.Normalized() * 0.45f);
        eva.Velocity = hatch.Ship.LinearVelocity;
        eva.ResetPhysicsInterpolation();
    }

    static void StepOut(PlayerCharacter player, Gameplay.Interaction.Airlock hatch)
    {
        player.GlobalPosition = player.Interior.ToProxy(hatch.OpeningCenter + hatch.OpeningNormal.Normalized() * 1.1f);
        player.Velocity = hatch.OpeningNormal.Normalized() * 0.3f;
        player.ResetPhysicsInterpolation();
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

    /// <summary>TD-088: the Kestrel's suit locker changes you into an owned suit; oxygen, walking and the body follow; back again.</summary>
    void SuitChange()
    {
        var player = GetNode<PlayerCharacter>("../Player");
        var locker = _ship.GetNode<Gameplay.Interaction.SuitLocker>("SuitLocker");
        var suit = GetNode<PilotSuit>("../PilotSuit");
        float o2Before = suit.Oxygen.CapacityS;
        if (!player.Profile.OwnedSuits.Contains("eva_rig")) player.Profile.OwnedSuits.Add("eva_rig");
        // Each full hold changes into the next owned suit; at most one round through the wardrobe reaches the rig.
        for (int round = 0; round < player.Profile.OwnedSuits.Count && player.Suit.Id != "eva_rig"; round++)
            for (float t = 0f; t < Gameplay.Interaction.SuitLocker.ChangeS + 0.1f; t += 0.05f) locker.Hold(player, 0.05f);
        suit.Call("_PhysicsProcess", 0.0);
        Check(player.Suit.Id == "eva_rig" && player.Body!.Body.Suit.Id == "eva_rig" && suit.Oxygen.CapacityS > o2Before * 3f,
              $"suit locker: holding F changes into the EV-7 work rig (oxygen {o2Before / 60f:F0} → {suit.Oxygen.CapacityS / 60f:F0} min, walking {player.Suit.WalkSpeedFactorFor(player.Profile.BodyMassKg):P0}, the body redressed)");
        player.Wear(Simulation.Crew.SuitCatalog.StarterSuit);
        player.Profile.OwnedSuits.Remove("eva_rig");
        suit.Call("_PhysicsProcess", 0.0);
    }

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
                var firePoints = _ship.GetNode<CabinFires>("CabinFires");
                if ((fires.Fires.Count < 2 || firePoints.Points.Count < fires.Fires.Count) && _time < _fireStart + 25f) return;
                var points = firePoints.Points;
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
        var field = Belt;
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
        var field = Belt;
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
                port.Toggle(_ship);
                _miningPhase = false;
                StartStreamingPhase();
                return;
        }
    }

    // NPC miners at three detail levels (TD-087).
    bool _agentPhase;
    int _agentStage;
    float _agentStart;
    Simulation.Agents.MinerAgent _npc = null!;
    int _promotionsBefore, _tripsBefore;
    long _npcCredits;
    double _laserBefore;

    World.Agents.AgentDirector Agents => GetNode<World.Agents.AgentDirector>("../AgentDirector");

    /// <summary>
    /// A miner mid-leg out of Kessin Claim, coarse: it is promoted where the model has it, flies to its rock, cuts it with
    /// a physical laser until its (nearly full) hold is full, is demoted and promoted again on the way home with nothing
    /// lost, flies into the claim's hangar and sells there.
    /// </summary>
    void StartAgentPhase()
    {
        _agentPhase = true;
        _agentStage = 0;
        _agentStart = _time;
        var agents = Agents;
        foreach (var m in agents.Miners.Where(m => m.Level == Simulation.Agents.AgentLevel.Full).ToList()) agents.Demote(m, Simulation.Agents.AgentLevel.Coarse);
        _npc = agents.Miners.OrderBy(m => m.Phase == Simulation.Agents.MinerAgent.MinerPhase.Docked ? 0 : 1).First();
        for (int i = 0; i < 4000 && _npc.Phase == Simulation.Agents.MinerAgent.MinerPhase.Docked; i++)
            _npc.Tick(1, agents, agents.Miners);
        var eco = GetNode<World.Economy.EconomyWorld>("../EconomyWorld");
        // Nearly full, so a minute of cutting tops it up (a real fill takes hours).
        var ore = eco.Data.Commodity("ore");
        double room = _npc.Hold.FreeM3 - 0.05 * _npc.Hold.CapacityM3 - 0.015;
        if (room > 0) _npc.Hold.Add(ore, room / ore.VolumePerTonneM3);
        _promotionsBefore = agents.Promotions;
        _tripsBefore = _npc.Trips;
        _laserBefore = agents.Pilots.Sum(p => p.LoadedKg);
        Check(_npc.Phase != Simulation.Agents.MinerAgent.MinerPhase.Docked && _npc.Level != Simulation.Agents.AgentLevel.Full,
              $"{_npc.Name} is out of Kessin Claim in the coarse model ({_npc.Phase}, rock {_npc.TargetRock}), {_npc.Position.DistanceTo(World.Universe.WorldOrigin.Offset) / 1000:F1} km from us");
    }

    void AgentFail(string why)
    {
        Check(false, why);
        _agentPhase = false;
        StartEvaPhase();
    }

    void AgentPhase()
    {
        var agents = Agents;
        var pilot = agents.PilotOf(_npc);
        switch (_agentStage)
        {
            case 0: // promoted in the loaded bubble
                if (pilot == null) { if (_time > _agentStart + 5f) AgentFail("the miner was never promoted"); return; }
                Check(agents.Promotions > _promotionsBefore && agents.LastPromotionErrorM < 0.5 && pilot.Ship.Visible && ReferenceEquals(pilot.Ship.State, _npc.Ship),
                      $"promoted: a Kestrel appears {agents.LastPromotionErrorM:F3} m from where the coarse model had it, flying its state");
                _agentStage = 1;
                _agentStart = _time;
                return;
            case 1: // demote after a few seconds of physics: nothing lost
                if (_time < _agentStart + 3f || pilot == null) return;
                var hold = _npc.Hold.UsedM3;
                var at = World.Universe.WorldOrigin.ToUniverse(pilot.Ship.GlobalPosition);
                float fuel = _npc.Ship.Propellant;
                var ship = _npc.Ship;
                agents.Demote(_npc, Simulation.Agents.AgentLevel.Coarse);
                Check(agents.PilotOf(_npc) == null && _npc.Position.DistanceTo(at) < 0.5 && ReferenceEquals(ship, _npc.Ship) && _npc.Hold.UsedM3 == hold && _npc.Ship.Propellant == fuel,
                      $"demoted ({_npc.Phase}): the model carries on from the ship's spot with its {hold:F2} m³ and {fuel:F0} kg, same ship state");
                _promotionsBefore = agents.Promotions;
                _agentStage = 2;
                _agentStart = _time;
                return;
            case 2: // loaded space: promoted again
                if (agents.Promotions == _promotionsBefore) { if (_time > _agentStart + 5f) AgentFail("not promoted again"); return; }
                Check(agents.LastPromotionErrorM < 0.5, $"and promoted again where the model had it ({agents.LastPromotionErrorM:F3} m)");
                _agentStage = 3;
                _agentStart = _time;
                return;
            case 3: // flies out (if not there yet) and cuts with the physical laser until the hold is full
                if (_npc.Phase != Simulation.Agents.MinerAgent.MinerPhase.Inbound && _npc.Phase != Simulation.Agents.MinerAgent.MinerPhase.Docked)
                {
                    if (_time > _agentStart + 240f) AgentFail($"the miner never finished at its rock ({agents.Describe(_npc)})");
                    return;
                }
                double cutKg = agents.Pilots.Sum(p => p.LoadedKg) - _laserBefore;
                Check(cutKg > 1 && (_npc.Hold.FreeM3 < 0.06 * _npc.Hold.CapacityM3 || _npc.Trips > _tripsBefore),
                      $"it held station at rock {_npc.LegTo.DistanceTo(World.Universe.WorldOrigin.Offset) / 1000:F1} km out and its own laser filled the hold ({cutKg:F0} kg in Mining mode); heading home");
                _npcCredits = _npc.Trips > _tripsBefore ? -1 : _npc.Account.Credits;
                _agentStage = 4;
                _agentStart = _time;
                return;
            default: // flies into the claim's hangar, sells
                if (_npc.Trips == _tripsBefore) { if (_time > _agentStart + 300f) AgentFail($"the miner never docked ({agents.Describe(_npc)})"); return; }
                Check(_npc.Phase == Simulation.Agents.MinerAgent.MinerPhase.Docked && agents.PilotOf(_npc) == null && _npc.Hold.UsedM3 < 1e-6 && _npc.Account.Credits > System.Math.Max(_npcCredits, Agents.Data.MinerCredits),
                      $"flew into Kessin Claim's hangar, sold its load ({_npc.Account.Credits} cr) and left physics");
                _agentPhase = false;
                StartWarPhase();
                return;
        }
    }

    // Warships on the agent model (TD-091).
    bool _warPhase;
    int _warStage;
    float _warStart;
    Simulation.Agents.WarshipAgent _warship = null!;
    int _warPromotions, _piratesLost;

    void StartWarPhase()
    {
        _warPhase = true;
        _warStage = 0;
        _warStart = _time;
        var agents = Agents;
        var war = agents.Factions!;
        Check(war.Forces.Values.All(f => f.BooksBalance) && war.Ships.Any(agents.IsBound) && agents.WarPool.Count(p => p.Bound) == war.Ships.Count(agents.IsBound),
              $"every pirate and patrol is a faction agent ({war.Authority!.Ships.Count} patrols, {war.Pirates!.Ships.Count} pirates); the ones near us fly pooled hulls, one each");
        _warship = war.Ships.First(s => agents.IsBound(s) && s.Faction == "pirates");
        var ship = _warship.Ship;
        agents.DemoteWarship(_warship, Simulation.Agents.AgentLevel.Coarse);
        _warPromotions = agents.WarPromotions;
        Check(!agents.IsBound(_warship) && ReferenceEquals(ship, _warship.Ship), $"{_warship.Id} demoted: the model flies it from its spot, same ship state");
    }

    void WarPhase()
    {
        var agents = Agents;
        var war = agents.Factions!;
        switch (_warStage)
        {
            case 0: // still in loaded space: promoted again where the model has it
                if (agents.WarPromotions == _warPromotions) { if (_time > _warStart + 5f) { Check(false, "the warship was never promoted again"); _warPhase = false; StartEvaPhase(); } return; }
                Check(agents.IsBound(_warship) && agents.LastPromotionErrorM < 0.5, $"and promoted again on a pooled hull {agents.LastPromotionErrorM:F3} m from where the model had it");
                _piratesLost = war.Pirates!.Lost;
                var pilot = agents.PilotOf(_warship)!;
                pilot.Ship.State.ApplyDamage(pilot.Ship.State.ShieldCharge + 1e6f); // shot down near us
                _warStage = 1;
                _warStart = _time;
                return;
            default:
                if (_time < _warStart + 3f) return;
                bool gone = !war.Ships.Contains(_warship) && war.Pirates!.Lost == _piratesLost + 1 && war.Forces.Values.All(f => f.BooksBalance);
                bool hullIdle = agents.WarPool.Where(p => !p.Bound).All(p => !p.Ship.Visible);
                Check(gone && hullIdle, $"destroyed in play: a loss for the pirates ({war.Pirates!.Ships.Count} left, books balance), its hull back in the pool, no replacement from thin air");
                _warPhase = false;
                StartEvaPhase();
                return;
        }
    }

    World.Universe.SectorStreamer Sectors => GetNode<World.Universe.SectorStreamer>("../SectorStreamer");
    World.Asteroids.AsteroidField Belt => Sectors.Node("kessin_belt")!;

    bool _streamPhase;
    int _streamStep;
    float _streamStart, _streamFlight;
    double _cutMassKg;
    int _goneRock;
    string _fieldA = "", _fieldB = "";
    readonly System.Collections.Generic.HashSet<string> _streamLoaded = new(), _streamUnloaded = new();

    /// <summary>
    /// Sector streaming (TD-084): with the start field unloaded (we're at the outpost), fly at 10 km/s across two
    /// generated belt fields: each loads off the main thread within the tick budget and unloads behind us. Then back at
    /// the start field, it loads again and the rock we mined is still cut.
    /// </summary>
    void StartStreamingPhase()
    {
        _streamPhase = true;
        _streamStep = 0;
        var sectors = Sectors;
        var godot = new RandomNumberGenerator { Seed = 1337 };
        var port = new Simulation.Universe.GodotRng(1337);
        bool same = true;
        float normalError = 0f;
        for (int i = 0; i < 3000; i++)
            switch (i % 3)
            {
                case 0: same &= godot.Randf() == port.Randf(); break;
                case 1: same &= godot.RandfRange(-1f, 1f) == port.RandfRange(-1f, 1f); break;
                default: normalError = Mathf.Max(normalError, Mathf.Abs(godot.Randfn() - port.Randfn())); break;
            }
        // Positions and sizes come from the uniform draws, so the start field keeps its rocks and saved indices;
        // the normal draws (rotations only) may differ by float rounding in cos/log.
        Check(same && normalError < 1e-5f, $"the engine-free RNG draws Godot's numbers: uniform draws exact, normal ones within {normalError:E1}");
        _streamStart = _time;
    }

    /// <summary>A tick at the outpost (the streamer unloads what the jump left behind), then the flight.</summary>
    void StartStreamingFlight()
    {
        var sectors = Sectors;
        _cutMassKg = sectors.Field("kessin_belt")!.Rocks[_miningRock].MassKg;
        Check(sectors.Node("kessin_belt") == null && sectors.Map.CaptureCut().ContainsKey("kessin_belt") && _cutMassKg < _rockMassBefore,
              $"at the outpost the start field is unloaded; its cut rock is kept as a delta ({_rockMassBefore - _cutMassKg:F0} kg cut)");
        // Cut a small rock away entirely while the field is unloaded (as an NPC miner would, through the rock state).
        var rocks = sectors.Field("kessin_belt")!;
        _goneRock = System.Linq.Enumerable.MinBy(System.Linq.Enumerable.Range(0, rocks.Rocks.Count), i => rocks.Rocks[i].InitialMassKg);
        rocks.SetCut(_goneRock, rocks.Rocks[_goneRock].InitialMassKg);
        // An NPC miner (a scratch one, so the director's own fleet is untouched) works the unloaded field in the coarse
        // model: its cuts go through the streamer and must land in the delta map.
        var agents = Agents;
        Check(ReferenceEquals(agents.Sectors, sectors), "agent LOD asks the sector streamer (no stand-in)");
        var d = agents.Data.Miners[0];
        var scratch = new Simulation.Agents.MinerAgent("Scratch miner", d.Home, "kessin_belt", agents.NewShip(), agents.Data.MinerCredits, agents.DockPoint(d.Home), 0);
        double cutBefore = System.Linq.Enumerable.Sum(sectors.Map.CaptureCut()["kessin_belt"].Values);
        var fleet = new[] { scratch };
        for (int i = 0; i < 20_000 && scratch.MinedKg < 50; i++) scratch.Tick(1, agents, fleet);
        double cutByNpc = System.Linq.Enumerable.Sum(sectors.Map.CaptureCut()["kessin_belt"].Values) - cutBefore;
        Check(sectors.Node("kessin_belt") == null && scratch.MinedKg >= 50 && cutByNpc >= scratch.MinedKg,
              $"a coarse NPC miner cuts the unloaded start field: {scratch.MinedKg:F0} kg loaded, {cutByNpc:F0} kg of rock cut, recorded as deltas");

        // Two neighbouring generated fields; fly 8 km above both (rocks lie within a quarter radius of the field plane).
        var fields = System.Linq.Enumerable.ToList(System.Linq.Enumerable.Where(sectors.Map.FieldsNear(_spawnPosition, 400_000), f => f.Id.Contains('.')));
        var a = System.Linq.Enumerable.MinBy(fields, f => f.Center.DistanceTo(_spawnPosition))!;
        var b = System.Linq.Enumerable.MinBy(System.Linq.Enumerable.Where(fields, f => f != a), f => f.Center.DistanceTo(a.Center))!;
        _fieldA = a.Id;
        _fieldB = b.Id;
        var lift = new Simulation.Universe.UniversePosition(0, 8000, 0);
        var from = a.Center + lift;
        var span = b.Center - a.Center;
        var dir = new Vector3(span.X, span.Y, span.Z).Normalized();
        var lead = new Simulation.Universe.UniversePosition(dir.X * -150_000.0, dir.Y * -150_000.0, dir.Z * -150_000.0);
        const float speed = 10_000f;
        _streamFlight = (300_000f + span.Length()) / speed;
        GetNode<World.Universe.WorldOrigin>("../WorldOrigin").Recenter(from + lead);
        _ship.GlobalTransform = new Transform3D(Basis.LookingAt(dir, Vector3.Up), Vector3.Zero);
        _ship.FlightAssist = false;
        _ship.Command = default;
        _ship.LinearVelocity = dir * speed;
        _ship.AngularVelocity = Vector3.Zero;
        _ship.ResetPhysicsInterpolation();
        _ship.State.RepairAll();
        sectors.ResetTiming();
        sectors.SectorLoaded += OnSectorLoaded;
        sectors.SectorUnloaded += OnSectorUnloaded;
        _streamStart = _time;
        Check(fields.Count >= 2, $"the belt around the start holds generated fields: {_fieldA} and {_fieldB}, {span.Length() / 1000f:F0} km apart ({fields.Count} within 400 km)");
    }

    void OnSectorLoaded(string id) => _streamLoaded.Add(id);
    void OnSectorUnloaded(string id)
    {
        _streamUnloaded.Add(id);
        // Agent LOD demotes miners on this event: the field's node and colliders must still be there.
        if (Sectors.Node(id) is not { } node || !IsInstanceValid(node) || node.IsQueuedForDeletion() || !node.IsInsideTree()) _unloadedTooEarly = true;
    }
    bool _unloadedTooEarly;

    void StreamingPhase()
    {
        var sectors = Sectors;
        if (_streamStep == 0)
        {
            if (_time < _streamStart + 0.1f) return;
            StartStreamingFlight();
            _streamStep = 1;
            return;
        }
        if (_streamStep == 1)
        {
            if (_time < _streamStart + _streamFlight) return;
            sectors.SectorLoaded -= OnSectorLoaded;
            sectors.SectorUnloaded -= OnSectorUnloaded;
            var logA = System.Linq.Enumerable.FirstOrDefault(sectors.LoadLog, l => l.Id == _fieldA);
            var logB = System.Linq.Enumerable.FirstOrDefault(sectors.LoadLog, l => l.Id == _fieldB);
            Check(_streamLoaded.Contains(_fieldA) && _streamLoaded.Contains(_fieldB) && _streamUnloaded.Contains(_fieldA) && _streamUnloaded.Contains(_fieldB)
                  && sectors.Node(_fieldA) == null && sectors.Node(_fieldB) == null,
                  $"flying across at 10 km/s both fields loaded ahead and unloaded behind ({logA.Rocks} and {logB.Rocks} rocks)");
            Check(!_unloadedTooEarly, "SectorUnloaded is raised while the field's node and colliders still exist (miners are demoted first)");
            // A hitch is a dropped frame: no streaming tick may cost a whole 60 Hz frame, and nearly all stay within the
            // budget plus one rock (a single rock can stall on a busy machine).
            var ticks = System.Linq.Enumerable.ToList(System.Linq.Enumerable.Order(sectors.BuildTicks));
            double p95 = ticks.Count == 0 ? 0 : ticks[(int)(0.95 * (ticks.Count - 1))];
            double worst = System.Math.Max(sectors.MaxTickMs, ticks.Count == 0 ? 0 : ticks[^1]);
            // Wall-clock: a busy machine (parallel builds) stretches single ticks, so the gate is the 95th percentile; worst only catches real stalls.
            Check(ticks.Count > 0 && worst < 100 && p95 < World.Asteroids.AsteroidField.BudgetMs + 1.0 && !_ship.State.Destroyed,
                  $"no hitch: streaming ticks cost {p95:F2} ms at the 95th percentile, {worst:F2} ms at worst ({ticks.Count} ticks; budget {World.Asteroids.AsteroidField.BudgetMs} ms, a frame 16.7 ms); "
                  + $"drawn off the main thread in {logA.WorkerMs:F1} / {logB.WorkerMs:F1} ms, put in over {logA.Ticks} / {logB.Ticks} ticks");
            Check(sectors.Map.Cached <= sectors.Loaded.Count + 2, $"untouched fields are forgotten once unloaded ({sectors.Map.Cached} held, {sectors.Loaded.Count} loaded)");
            var outpostLife = GetNode<World.Stations.StationLife>("../OresOutpost/Outpost/StationLife");
            Check(!outpostLife.Active && outpostLife.BodyCount == 0
                  && !GetNode<Gameplay.Interaction.TradeTerminal>("../OresOutpost/Outpost/Hull/Concourse/ExchangeTerminal").Staffed,
                  "the outpost we undocked from and left behind stands down (no people drawn, counters unstaffed)");
            var nav = GetNode<NavigationComputer>("../NavigationComputer");
            var offered = System.Linq.Enumerable.ToList(System.Linq.Enumerable.Where(nav.Destinations, d => d.Name.StartsWith("Belt field")));
            Check(offered.Count > 0 && System.Linq.Enumerable.All(offered, d => System.Math.Abs(nav.AimPointFor(d).DistanceTo(d.Fixed) - d.StandoffM) < 1),
                  $"the nav screen offers the nearest belt fields ({string.Join(", ", System.Linq.Enumerable.Select(offered, d => d.Name))}); the drive would stop 2 km short of each edge");
            // Back to the test's start point: the start field streams in again.
            GetNode<World.Universe.WorldOrigin>("../WorldOrigin").Recenter(_spawnPosition);
            _ship.GlobalTransform = Transform3D.Identity;
            _ship.LinearVelocity = Vector3.Zero;
            _ship.FlightAssist = true;
            _ship.ResetPhysicsInterpolation();
            _streamStep = 2;
            _streamStart = _time;
            return;
        }
        if (sectors.Node("kessin_belt") is not { Complete: true } belt)
        {
            if (_time < _streamStart + 20f) return;
            Check(false, "the start field loads again when we return");
        }
        else
        {
            var rock = belt.Rocks!.Rocks[_miningRock];
            // (Headless, the renderer doesn't keep instance transforms to read back; the node's applied state is checked.)
            Check(rock.MassKg == _cutMassKg && belt.Rocks == sectors.Field("kessin_belt") && belt.IsSolid(_miningRock),
                  $"back at the start field it loads again ({_time - _streamStart:F1} s) and the mined rock stays mined ({rock.InitialMassKg - rock.MassKg:F0} kg cut)");
            Check(belt.Rocks.Rocks[_goneRock].Depleted && !belt.IsSolid(_goneRock) && belt.LocalObstacles[_goneRock].Radius == 0f && belt.LocalBounds[_goneRock].Radius == 0f,
                  "a rock cut away while the field was unloaded is gone when it loads (no collider, stops nothing, not drawn)");
        }
        _streamPhase = false;
        StartAgentPhase();
    }

    /// <summary>
    /// The airlock in space, walked (TD-083): open the inner hatch, climb the ladder into the dorsal pod, cycle it, open the
    /// outer hatch and walk out into EVA; fly the suit and match the ship; float back in, cycle in, climb down. Across both
    /// handovers no tick moves the body more than a step.
    /// </summary>
    void StartEvaPhase()
    {
        _evaPhase = true;
        _evaStep = 0;
        _evaAt = _time;
        var player = GetNode<PlayerCharacter>("../Player");
        var hull = _ship.GetNode<ShipInterior>("Hull");
        player.MoveToGrid(hull, new Vector3(0f, -0.99f, 3.4f), Vector3.Left); // test placement: in the cabin, under the hatch
        _ship.GetNode<Gameplay.Interaction.Door>("AirlockInnerDoor").Interact(player);
        _evaAt = _time + 1.5f;
    }

    float _evaAt, _maxJump;
    Vector3? _lastLocal;

    /// <summary>Largest move of the body in one tick, in the ship's frame (across frame changes too).</summary>
    void TrackJump(PlayerCharacter player)
    {
        var local = player.State == PlayerCharacter.Mode.Eva
            ? _ship.GlobalTransform.AffineInverse() * player.Eva.GlobalPosition
            : player.Interior.Host == _ship ? player.Interior.ToShipLocal(player.GlobalPosition) : (Vector3?)null;
        if (local is { } l && _lastLocal is { } last) _maxJump = Mathf.Max(_maxJump, l.DistanceTo(last));
        _lastLocal = local;
    }

    void EvaPhase()
    {
        var player = GetNode<PlayerCharacter>("../Player");
        var eva = player.Eva;
        var hatch = _ship.GetNode<Gameplay.Interaction.Airlock>("DorsalHatch");
        var inner = _ship.GetNode<Gameplay.Interaction.Door>("AirlockInnerDoor");
        var panel = _ship.GetNode<Gameplay.Interaction.AirlockPanel>("AirlockPanel");
        var cycle = hatch.Cycle!;
        var suit = GetNode<PilotSuit>("../PilotSuit");
        var local = player.Interior.ToShipLocal(player.GlobalPosition);
        TrackJump(player);
        if (_time < _evaAt) return;
        float since = _time - _evaAt;
        switch (_evaStep)
        {
            case 0: // inner hatch open: climb
                Check(inner.OpenFraction == 1f && cycle.State == Simulation.Ships.AirlockCycle.Phase.Pressurised, "F on the inner hatch overhead opens it (the chamber is at pressure)");
                player.SetLook(Mathf.Pi, 0f); // facing aft, the outer hatch's side
                player.DebugMove = new Vector2(0f, -1f);
                (_evaStep, _evaAt) = (1, _time);
                break;
            case 1: // up the ladder through the shaft onto the pod floor
                if (!(local.Y > 2.3f && local.Y < 3f && local.Z > 3.8f && player.IsOnFloor()) && since < 12f) return;
                player.DebugMove = null;
                Check(local.Y > 2.3f && local.Z > 3.8f && player.Interior.BaseGravity > 9f,
                      $"up the ladder in {since:F1} s, through the inner hatch onto the airlock pod's floor (ship-local {local.X:F2}, {local.Y:F2}, {local.Z:F2})");
                Check(panel.Operate() && cycle.State == Simulation.Ships.AirlockCycle.Phase.PumpingDown, "the pod's panel cycles the airlock out: the inner hatch shuts and locks");
                (_evaStep, _evaAt) = (2, _time);
                break;
            case 2: // pumping down
                if (cycle.State != Simulation.Ships.AirlockCycle.Phase.Vacuum && since < 40f) return;
                Check(cycle.State == Simulation.Ships.AirlockCycle.Phase.Vacuum && inner.OpenFraction == 0f && suit.Oxygen.OnSuitSupply,
                      $"at vacuum after {since:F0} s, inner hatch shut; the suit is on its own oxygen");
                hatch.Interact(player);
                Check(hatch.OuterOpen, "F at the outer hatch opens it");
                (_evaStep, _evaAt) = (3, _time + 1.4f);
                break;
            case 3: // walk out through the doorway: handover to EVA
                if (player.DebugMove == null) { player.DebugMove = new Vector2(0f, -1f); (_maxJump, _lastLocal) = (0f, null); }
                if (player.State != PlayerCharacter.Mode.Eva && since < 6f) return;
                player.DebugMove = null;
                Check(player.State == PlayerCharacter.Mode.Eva && eva.Ship == _ship,
                      $"walking out of the pod, past the doorstep the body is on EVA ({_ship.GlobalTransform.AffineInverse() * eva.GlobalPosition})");
                (_evaStep, _evaAt) = (4, _time + 0.5f);
                break;
            case 4: // drift on a moment, then thrust
                Check(_maxJump < 0.35f, $"no jump crossing out: at most {_maxJump:F2} m in one tick (a step is ~0.7 m)");
                Check(suit.Oxygen.OnSuitSupply, "in vacuum the pilot breathes suit oxygen");
                eva.InputEnabled = false;
                eva.Command = new Vector3(0f, 1f, 0f); // up and away from the hull
                _evaStartVelocity = eva.Velocity;
                (_evaStep, _evaAt) = (5, _time + 2f);
                break;
            case 5:
            {
                float gained = (eva.Velocity - _evaStartVelocity).Length();
                float spent = eva.Pack.DeltaVCapacityMps - eva.Pack.RemainingDeltaV;
                float expect = 2f * eva.Pack.AccelerationMps2; // the worn suit's pack for this wearer (TD-088)
                float tick = eva.Pack.AccelerationMps2 * (float)GetPhysicsProcessDeltaTime();
                Check(Mathf.Abs(gained - expect) < 0.1f + tick, $"suit thrusters ({player.Suit.Name}): 2 s at {eva.Pack.AccelerationMps2:F2} m/s² → +{gained:F2} m/s (Δv spent {spent:F2})");
                eva.Command = Vector3.Zero;
                eva.MatchShip = true;
                (_evaStep, _evaAt) = (6, _time + 2.5f);
                break;
            }
            case 6: // matched; back to the doorstep and float in
            {
                float rel = (eva.Velocity - eva.ShipPointVelocity()).Length();
                Check(rel < 0.05f, $"match-velocity brings the pilot to rest relative to the ship ({rel:F3} m/s)");
                eva.MatchShip = false;
                eva.GlobalPosition = hatch.OuterWorldPoint; // test placement: back at the doorstep
                eva.Velocity = eva.ShipPointVelocity() - _ship.GlobalBasis * hatch.OpeningNormal * 0.8f; // drifting in at 0.8 m/s
                eva.ResetPhysicsInterpolation();
                (_maxJump, _lastLocal) = (0f, null);
                (_evaStep, _evaAt) = (7, _time + 0.1f);
                break;
            }
            case 7: // floated in: on the pod's grid
                if (player.State == PlayerCharacter.Mode.Eva && since < 4f) return;
                Check(player.State == PlayerCharacter.Mode.OnFoot && player.Interior.Host == _ship && local.Z < 4.4f && local.Y > 1.7f,
                      $"floated in through the open doorway onto the ship's grid, in the pod ({local.X:F2}, {local.Y:F2}, {local.Z:F2}) after {since:F1} s");
                (_evaStep, _evaAt) = (8, _time + 1f);
                break;
            case 8: // shut, cycle in
                Check(_maxJump < 0.35f, $"no jump crossing in: at most {_maxJump:F2} m in one tick");
                hatch.Interact(player);
                Check(!hatch.OuterOpen && panel.Operate() && cycle.State == Simulation.Ships.AirlockCycle.Phase.Repressurising, "outer hatch shut, the panel cycles the airlock in");
                (_evaStep, _evaAt) = (9, _time);
                break;
            case 9:
                if (cycle.State != Simulation.Ships.AirlockCycle.Phase.Pressurised && since < 30f) return;
                Check(cycle.State == Simulation.Ships.AirlockCycle.Phase.Pressurised && !cycle.InnerDoor.Locked, $"back at pressure after {since:F0} s: the inner hatch unlocks");
                inner.Interact(player);
                player.SetLook(0f, 0f); // facing forward, over the hatch
                player.DebugMove = new Vector2(0f, -1f);
                (_evaStep, _evaAt) = (10, _time + 1.3f);
                break;
            case 10: // over the open hatch, onto the ladder, down
                if (player.DebugMove is { Y: < 0f } && local.Z < 3.75f) player.DebugMove = new Vector2(0f, 1f);
                if (local.Y > 0.3f && since < 10f) return;
                player.DebugMove = null;
                Check(local.Y < 0.3f && player.Interior.Host == _ship, $"down the ladder into the cabin ({local.Y:F2} m) in {since:F1} s");
                eva.InputEnabled = true;
                _evaPhase = false;
                StartDrivePhase();
                break;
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
        var field = Belt;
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
        Check(origin.IsParked(_enemy!) && Sectors.Node("kessin_belt") == null && Sectors.Map.CaptureCut().ContainsKey("kessin_belt"),
              "the belt field is unloaded behind us (its cut rocks kept) and its pirates are parked");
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
        World.Universe.WorldOrigin.Reset(center + new Simulation.Universe.UniversePosition(3 * veyra!.RadiusM - _ship.GlobalPosition.X, -_ship.GlobalPosition.Y, -_ship.GlobalPosition.Z));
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
                                             + new Simulation.Universe.UniversePosition(0.5 * veyra!.RadiusM - _ship.GlobalPosition.X, -_ship.GlobalPosition.Y, -_ship.GlobalPosition.Z));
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
            case 1: // F at the pirate's doorstep: its airlock pumps down, then its hatch opens; float in
            {
                var ph = HatchOf(_adrift);
                switch (_evacSub)
                {
                    case 0:
                        Check(eva.NearHatch?.Ship == _adrift, $"an adrift pirate's hatch is in reach from outside ({eva.NearHatch?.Label(_ship) ?? "none in reach"})");
                        eva.Interact();
                        Check(ph.Cycle?.State == Simulation.Ships.AirlockCycle.Phase.PumpingDown, "F at its doorstep starts its airlock pumping down (it still has power)");
                        (_evacSub, _pickupFrom) = (1, _time);
                        return;
                    case 1:
                        if (ph.Cycle is { OuterOpenable: false } && _time - _pickupFrom < 40f) return;
                        eva.Interact();
                        Check(ph.OuterOpen, $"at vacuum after {_time - _pickupFrom:F0} s, F opens its outer hatch");
                        (_evacSub, _evacAt) = (2, _time + 1.4f);
                        return;
                    case 2:
                        FloatIn(eva, ph);
                        (_evacSub, _evacAt) = (3, _time + 0.2f);
                        return;
                }
                Check(player.State == PlayerCharacter.Mode.OnFoot && player.Interior.Host == _adrift, "floated in through its open doorway onto the pirate's own grid");
                player.MoveToGrid(_adrift.GetNode<ShipInterior>("Hull"), new Vector3(0f, -0.99f, 1.7f), Vector3.Back); // test placement: down at its cargo bay (the climb is the EVA phase's)
                _evacSub = 0;
                Next(0.3f);
                break;
            }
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
                if (_evacSub == 0)
                {
                    Check(player.Interior.BaseGravity == 0f, "its reactor destroyed, the deck plating goes dead: weightless");
                    BayOf(_adrift).Interact(player);
                    Check(eva.Carried is { Tonnes: 0.5 }, "weightless, a whole 0.5 t crate comes out");
                    player.MoveToGrid(_adrift.GetNode<ShipInterior>("Hull"), new Vector3(0f, 1.73f, 3.95f), Vector3.Back); // test placement: back up in its pod
                    StepOut(player, HatchOf(_adrift));
                    (_evacSub, _evacAt) = (1, _time + 0.15f);
                    return;
                }
                _evacSub = 0;
                Check(player.State == PlayerCharacter.Mode.Eva && eva.Ship == _adrift && eva.Carried is { Tonnes: 0.5 }, "out through the pirate's doorway with the crate");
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
                Check(eva.NearHatch?.Ship == _evacWreck && HatchOf(_evacWreck).OuterOpen, $"a wreck's hatch stands open, in reach at orbital speed ({eva.Velocity.Length():F0} m/s)");
                FloatIn(eva, HatchOf(_evacWreck));
                Next(0.2f);
                break;
            case 6: // inside the wreck, then back aboard
                Check(player.Interior.Host == _evacWreck && player.Interior.BaseGravity == 0f && suit.Oxygen.OnSuitSupply,
                      "inside a wreck: weightless and in vacuum (suit on its own oxygen)");
                StepOut(player, HatchOf(_evacWreck));
                Next(0.15f);
                break;
            case 7:
                Check(player.State == PlayerCharacter.Mode.Eva && eva.Ship == _evacWreck, "out through the wreck's doorway");
                player.ReturnAboard(); // test placement: back aboard (the own airlock's walk is the EVA phase's)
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
                player.PlaceOutside(ownHatch); // test placement: bailed out (the walk out is the EVA phase's)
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
            case 10: // the patrol brings its open doorway to the drifting player, who floats in
                if (player.Interior.Host != _rescuer)
                {
                    if (_time - _pickupFrom < 150f) return;
                    Check(false, $"the patrol brings its open doorway to the player within 150 s (still {_rescuer.GlobalPosition.DistanceTo(eva.GlobalPosition):F0} m off, hatch open {HatchOf(_rescuer).OuterOpen})");
                    Finish();
                    return;
                }
                Check(player.State == PlayerCharacter.Mode.OnFoot, $"{_time - _pickupFrom:F0} s later the patrol holds its open doorway at the player: they float in through it");
                Next(0.3f);
                break;
            case 11:
            {
                var pilot = _rescuer.GetNode<Gameplay.Combat.AiPilot>("AiPilot");
                var rescueLock = HatchOf(_rescuer).Cycle;
                if (rescueLock is { State: not Simulation.Ships.AirlockCycle.Phase.Pressurised } && _time - _pickupFrom < 200f) return; // its airlock shuts and refills
                Check(player.Interior.Host == _rescuer && player.Interior.BaseGravity > 9f && !suit.Oxygen.OnSuitSupply && !HatchOf(_rescuer).OuterOpen,
                      "aboard the patrol: its hatch shuts behind you, its airlock refills; its gravity, its air");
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
                StartBuildPhase();
                break;
            }
        }
    }

    bool _evacPlaced;
    bool _buildPhase;
    int _buildStep;
    float _buildStart;
    string _buildSiteId = "";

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
                player.PlaceOutside(ownHatch); // test placement: out on EVA
                eva.InputEnabled = false;
                eva.GlobalPosition = HatchOf(_adrift).OuterWorldPoint;
                eva.Velocity = _ship.LinearVelocity; // in orbit with the station, like the ships (the body's velocity reads back a tick late)
    }

    float _pickupFrom;
    int _evacSub;

    // Fleet command (TD-097): a fleet ship follows "come to my position" and "escort" from a comms console.
    bool _fleetPhase;
    int _fleetStage;
    float _fleetStart;
    Simulation.Agents.FleetAgent? _fleetAgent;
    ShipController? _fleetShip;
    Gameplay.Interaction.FleetConsole? _fleetConsole;

    void StartFleetPhase()
    {
        _fleetPhase = true;
        _fleetStage = 0;
        _fleetStart = _time;
        var eco = GetNode<World.Economy.EconomyWorld>("../EconomyWorld");
        var agents = Agents;
        if (!eco.Fleet.Any())
        {
            eco.Account.Credits += eco.Data.FleetShipPrice + 2000; // enough for a ship with a captain
            eco.HireTrader("kessin_claim");
        }
        agents.SyncFleetAgents();
        var name = eco.Fleet.First().Name;
        _fleetAgent = agents.FleetAgentByName(name);
        _fleetConsole = GetNode<Gameplay.Interaction.FleetConsole>("../VeyraHighport/Highport/FleetConsole");
        // Clear space away from the stations and rocks, with the player's ship in free flight.
        var player = GetNode<PlayerCharacter>("../Player");
        if (_ship.DockedAt is { } dock) dock.Toggle(_ship);
        var origin = GetNode<World.Universe.WorldOrigin>("../WorldOrigin");
        var spot = _spawnPosition + new Simulation.Universe.UniversePosition(0, 300_000, 0);
        origin.Recenter(spot);
        _ship.ProcessMode = ProcessModeEnum.Inherit;
        _ship.Visible = true;
        _ship.Freeze = false;
        _ship.GlobalTransform = Transform3D.Identity;
        origin.Release(_ship); // the recentre parked it far away; it is back in play at the new origin
        _ship.LinearVelocity = Vector3.Zero;
        _ship.AngularVelocity = Vector3.Zero;
        _ship.FlightAssist = true;
        _ship.Command = default;
        _ship.State.RepairAll();
        _ship.ResetPhysicsInterpolation();
        if (player.State == PlayerCharacter.Mode.Eva) player.ReturnAboard();
        if (player.State == PlayerCharacter.Mode.Seated) player.StandUp();
        if (player.Interior.Host != _ship)
        {
            // The evacuation left the player on the station grid; come aboard so the floating origin follows the ship.
            var hull = _ship.GetNode<ShipInterior>("Hull");
            player.MoveToGrid(hull, hull.SpawnPoint?.Position ?? Vector3.Zero, Vector3.Forward);
        }
        agents.PlaceFleet(name, World.Universe.WorldOrigin.ToUniverse(_ship.GlobalPosition) + new Simulation.Universe.UniversePosition(4000, 0, 0));
        foreach (var pilot in agents.FleetPilots)
            if (pilot.Agent != null) agents.DemoteFleet(pilot.Agent, Simulation.Agents.AgentLevel.Coarse);
    }

    void FleetPhase()
    {
        var eco = GetNode<World.Economy.EconomyWorld>("../EconomyWorld");
        var agents = Agents;
        var player = GetNode<PlayerCharacter>("../Player");
        if (_fleetAgent == null || _fleetConsole == null) { Check(false, "the fleet ship and comms console exist"); _fleetPhase = false; Finish(); return; }
        switch (_fleetStage)
        {
            case 0: // type the order at the station's comms console (no menu)
                _fleetConsole.Interact(player);
                Check(_fleetConsole.User == player && player.InputLocked, "the comms console takes the player's input on its own screen");
                _fleetConsole.TypeText("come to my position");
                Check(_fleetConsole.Press(new InputEventKey { Keycode = Key.Enter, Pressed = true }) && _fleetAgent.Order.Kind == Simulation.Agents.FleetOrderKind.ComeTo,
                      $"typed order sent: \"{_fleetAgent.Order.Describe()}\" ({_fleetConsole.Message})");
                _fleetConsole.StepAway();
                Check(!player.InputLocked, "Esc/step away frees movement");
                _fleetStage = 1;
                _fleetStart = _time;
                return;
            case 1: // promoted in loaded space: a real ship flies the agent's state
                if (agents.FleetPilotOf(_fleetAgent) is not { } pilot || _fleetAgent.Level != Simulation.Agents.AgentLevel.Full)
                {
                    if (_time > _fleetStart + 20f) { Check(false, $"the fleet ship is promoted near the player ({_fleetAgent.Level}, {eco.FleetComms})"); _fleetPhase = false; Finish(); }
                    return;
                }
                _fleetShip = pilot.Ship;
                Check(_fleetShip.Visible && ReferenceEquals(_fleetShip.State, _fleetAgent.Ship), "a fleet ship in loaded space becomes a real Kestrel flying its agent state");
                _fleetStage = 2;
                _fleetStart = _time;
                return;
            case 2: // come to my position: flies ~4 km and holds at the player
                if (_fleetAgent.Stage != Simulation.Agents.FleetAgent.FleetStage.Holding || _fleetShip!.GlobalPosition.DistanceTo(_ship.GlobalPosition) > 500f)
                {
                    if (_time > _fleetStart + 60f) { Check(false, $"the fleet ship came to the player ({_fleetAgent.Stage}, {_fleetShip!.GlobalPosition.DistanceTo(_ship.GlobalPosition):F0} m off)"); _fleetPhase = false; Finish(); }
                    return;
                }
                float arrived = _fleetShip.GlobalPosition.DistanceTo(_ship.GlobalPosition);
                Check(arrived < 500f && _fleetShip.Visible && eco.FleetComms.Contains("Arrived"),
                      $"\"come to my position\": the fleet Kestrel flew in to {arrived:F0} m and reported by comms: \"{eco.FleetComms}\"");
                // Move the player 3 km away: escort me must bring the fleet ship back alongside.
                _ship.GlobalTransform = new Transform3D(_ship.GlobalTransform.Basis, _ship.GlobalPosition + new Vector3(0f, 0f, -3000f));
                _ship.LinearVelocity = Vector3.Zero;
                _ship.ResetPhysicsInterpolation();
                _fleetConsole.Interact(player);
                _fleetConsole.TypeText("escort me");
                _fleetConsole.Submit();
                _fleetConsole.StepAway();
                Check(_fleetAgent.Order.Kind == Simulation.Agents.FleetOrderKind.Escort && eco.FleetComms.Contains("Order received"),
                      $"\"escort me\" accepted by the fleet ship ({eco.FleetComms})");
                _fleetStage = 3;
                _fleetStart = _time;
                return;
            case 3: // escort me: follows the player's ship and holds station alongside
            {
                var want = _ship.GlobalTransform * new Vector3(12f, 12f, 90f);
                float gap = _fleetShip!.GlobalPosition.DistanceTo(want);
                if (gap > 600f)
                {
                    if (_time > _fleetStart + 60f) { Check(false, $"the fleet ship took up escort ({gap:F0} m off the station point)"); _fleetPhase = false; Finish(); }
                    return;
                }
                // Move the player ship for a moment: the escort must keep up.
                _ship.LinearVelocity = new Vector3(0f, 0f, -40f);
                _fleetStage = 4;
                _fleetStart = _time;
                return;
            }
            default:
            {
                if (_time < _fleetStart + 2f) return;
                var want = _ship.GlobalTransform * new Vector3(12f, 12f, 90f);
                float gap = _fleetShip!.GlobalPosition.DistanceTo(want);
                Check(_fleetAgent.Order.Kind == Simulation.Agents.FleetOrderKind.Escort && gap < 600f && _fleetShip.Visible,
                      $"\"escort me\": the fleet Kestrel follows the moving player ship, holding {gap:F0} m off station");
                _fleetPhase = false;
                Finish();
                return;
            }
        }
    }

    void Finish()
    {
        _evacPhase = false;
        _buildPhase = false;
        GD.Print(_pass ? "SMOKE TEST PASSED" : "SMOKE TEST FAILED");
        GetTree().Quit(_pass ? 0 : 1);
        SetPhysicsProcess(false);
    }

    /// <summary>TD-100: buy a construction kit at a terminal, place the core on a real orbit from the cockpit, deliver materials, build it.</summary>
    void StartBuildPhase()
    {
        _buildPhase = true;
        _buildStep = 0;
        _buildStart = _time;
        _evacPhase = false;
        _gravityPhase = false; // the gravity phase is done; it used to leave this to Finish()
    }

    void BuildPhase()
    {
        var player = GetNode<PlayerCharacter>("../Player");
        var builder = GetNode<World.Stations.StationConstructionWorld>("../StationConstructionWorld");
        var eco = GetNode<World.Economy.EconomyWorld>("../EconomyWorld");
        var systemView = GetNode<World.Universe.StarSystemView>("../StarSystem");
        var origin = GetNode<World.Universe.WorldOrigin>("../WorldOrigin");
        if (_buildStep == 0)
        {
            _buildStep = 1;
            if (!player.Profile.OwnedSuits.Contains("flight_suit")) player.Profile.OwnedSuits.Add("flight_suit");
            eco.Account.Credits = Math.Max(eco.Account.Credits, 60000);
            long before = eco.Account.Credits;
            var terminal = GetNode<Gameplay.Interaction.TradeTerminal>("../VeyraHighport/Highport/TradeTerminal");
            terminal.Interact(player);
            for (int i = 0; i < 4 && terminal.Page != Gameplay.Interaction.TradeTerminal.PageKind.Build; i++) terminal.Press(Key.J);
            Check(terminal.User == player && terminal.Page == Gameplay.Interaction.TradeTerminal.PageKind.Build,
                  "the station terminal opens its construction page on its own screen (movement held while dealing)");
            Check(terminal.Press(Key.Right) && builder.Program.HasPlan && builder.Program.PlannedBodyId != null,
                  $"an orbit is chosen at the terminal: {builder.OrbitDescription}");
            Check(terminal.Press(Key.B) && builder.Program.KitsOf("core") == 1 && eco.Account.Credits == before - 18000,
                  $"B buys a construction kit at the terminal for 18,000 cr (message: {terminal.Message})");
            terminal.Press(Key.Escape);
            Check(!player.InputLocked, "Esc steps away from the terminal");
            _buildStart = _time;
            return;
        }
        if (_buildStep == 1 && _time >= _buildStart + 0.15f)
        {
            _buildStep = 2;
            var bodyId = builder.Program.PlannedBodyId!;
            double altitude = builder.Program.PlannedAltitudeM;
            var starSystem = systemView.System;
            var body = starSystem.Body(bodyId)!;
            double radius = body.RadiusM + altitude;
            var at = starSystem.PositionOf(bodyId, systemView.TimeS) + new Simulation.Universe.UniversePosition(radius, 0, 0);
            if (_ship.DockedAt is { } docked) docked.Toggle(_ship);
            _ship.Freeze = false;
            origin.Recenter(at);
            origin.Release(_ship); // the player is on foot, so the recentre parked the ship: put it back in play here
            _ship.Visible = true;
            _ship.ProcessMode = ProcessModeEnum.Inherit;
            _ship.GlobalTransform = Transform3D.Identity;
            _ship.LinearVelocity = Vector3.Zero;
            _ship.AngularVelocity = Vector3.Zero;
            _ship.ResetPhysicsInterpolation();
            builder.CockpitAction(_ship);
            var site = builder.Program.Sites.FirstOrDefault();
            Check(site != null && site.FindModule("core") is { Phase: Simulation.Stations.StationBuildPhase.AwaitingMaterials }
                  && builder.Program.KitsOf("core") == 0,
                  $"P in the cockpit places the core on the chosen orbit around {body.Name} ({radius / 1000:0} km); the kit is used");
            if (site == null) { Finish(); return; }
            _buildSiteId = site.Id;
            var anchor = builder.AnchorOf(site.Id);
            Check(anchor != null && anchor.Body == bodyId && Math.Abs(anchor.PeriodS - site.OrbitPeriodS(starSystem)) < 1e-6
                  && anchor.UniversePos.DistanceTo(site.OrbitPosition(starSystem, systemView.TimeS)) < 20_000,
                  $"the site rides a real orbit around {body.Name} (period {site.OrbitPeriodS(starSystem) / 3600:F1} h) and the site's market is registered");
            Check(eco.Market(site.MarketId) is { } market0 && market0.Trades("metal") && market0.Trades("electronics"),
                  "the new site has its own market buying construction materials");
            return;
        }
        if (_buildStep == 2 && _time >= _buildStart + 0.4f)
        {
            _buildStep = 3;
            var site = builder.Program.SiteByMarket(builder.Program.Sites[0].MarketId)!;
            var market = eco.Market(site.MarketId)!;
            var at = site.OrbitPosition(systemView.System, systemView.TimeS);
            origin.Recenter(at);
            origin.Release(_ship);
            _ship.Visible = true;
            _ship.ProcessMode = ProcessModeEnum.Inherit;
            _ship.GlobalTransform = Transform3D.Identity;
            _ship.LinearVelocity = Vector3.Zero;
            _ship.ResetPhysicsInterpolation();
            _ship.State.Cargo.Add(eco.Data.Commodity("metal"), 40);
            _ship.State.Cargo.Add(eco.Data.Commodity("electronics"), 8);
            builder.CockpitAction(_ship);
            Check(Math.Abs(market.Stock("metal") - 40) < 1e-9 && Math.Abs(market.Stock("electronics") - 8) < 1e-9,
                  $"P beside the site delivers 40 t metal and 8 t electronics from the hold ({market.Stock("metal"):0} t / {market.Stock("electronics"):0} t in the site's construction stock)");
            builder.Advance(0.1);
            var def = builder.Catalog.Get("core");
            Check(site.FindModule("core") is { Phase: Simulation.Stations.StationBuildPhase.Building } && market.Stock("metal") == 0 && market.Stock("electronics") == 0,
                  "the core starts building on game time and consumes exactly its 40 t metal and 8 t electronics");
            builder.Advance(def.BuildSeconds - 1);
            Check(site.FindModule("core") is { Phase: Simulation.Stations.StationBuildPhase.Building },
                  $"one second before its {def.BuildSeconds:0} s build time the core is not finished yet");
            builder.Advance(1.5);
            Check(site.CoreBuilt, $"after {def.BuildSeconds:0} s of game time the core is built");
            return;
        }
        if (_buildStep == 3 && _time >= _buildStart + 0.7f)
        {
            _buildStep = 4;
            var site = builder.Program.Sites[0];
            var anchor = builder.AnchorOf(site.Id);
            var body = builder.BodyOf(site.Id);
            var hull = body?.GetNodeOrNull<ShipInterior>("Hull");
            var port = body?.GetNodeOrNull<DockingPort>("DockingPort");
            var terminal = builder.TerminalOf(site.Id);
            Check(hull != null && hull.GetNodeOrNull<StaticBody3D>("GridProxy") != null && hull.FindChildren("*", nameof(MeshInstance3D), true, false).Count > 10
                  && port != null && terminal != null,
                  $"the finished station has a walkable ship-grid interior, a docking pad and a terminal on its own screen ({hull?.FindChildren("*", nameof(MeshInstance3D), true, false).Count ?? 0} hull meshes)");
            if (anchor == null || body == null || hull == null || port == null || terminal == null) { Finish(); return; }
            var market = eco.Market(site.MarketId)!;
            Check(market.Trades("propellant"), "the built core gives the station market its own good (propellant)");
            // Order and build a smelter at the station's terminal: the finished station gets production.
            terminal.Interact(player);
            for (int i = 0; i < 4 && terminal.Page != Gameplay.Interaction.TradeTerminal.PageKind.Build; i++) terminal.Press(Key.J);
            int smelterRow = builder.Catalog.Modules.ToList().FindIndex(m => m.Id == "smelter");
            for (int i = 0; i < smelterRow; i++) terminal.Press(Key.Down);
            bool ordered = terminal.Press(Key.V);
            terminal.Press(Key.Escape);
            Check(ordered && site.FindModule("smelter") is { Phase: Simulation.Stations.StationBuildPhase.AwaitingMaterials },
                  "V at the station terminal orders a smelter kit and places the module");
            var smelterDef = builder.Catalog.Get("smelter");
            var at = site.OrbitPosition(systemView.System, systemView.TimeS);
            origin.Recenter(at);
            origin.Release(_ship);
            _ship.Visible = true;
            _ship.ProcessMode = ProcessModeEnum.Inherit;
            _ship.GlobalTransform = Transform3D.Identity;
            _ship.LinearVelocity = Vector3.Zero;
            _ship.ResetPhysicsInterpolation();
            _ship.State.Cargo.Add(eco.Data.Commodity("metal"), smelterDef.Materials["metal"]);
            _ship.State.Cargo.Add(eco.Data.Commodity("electronics"), smelterDef.Materials["electronics"]);
            builder.CockpitAction(_ship);
            builder.Advance(0.1);
            builder.Advance(smelterDef.BuildSeconds + 1);
            var smelterMarket = eco.Market(site.MarketId)!;
            Check(site.IsBuilt("smelter") && smelterMarket.Recipes.Any(r => r.Id == "smelter") && smelterMarket.Trades("ore"),
                  "the smelter is built from delivered materials and adds its ore -> metal production to the station market");
            // Dock at the finished station and step onto its deck (ship-grid).
            origin.Recenter(anchor.UniversePos);
            origin.Release(_ship);
            _ship.Visible = true;
            _ship.ProcessMode = ProcessModeEnum.Inherit;
            anchor.Call("_PhysicsProcess", 0.0);
            _ship.GlobalTransform = port.GlobalTransform;
            _ship.LinearVelocity = port.StationVelocity;
            _ship.AngularVelocity = Vector3.Zero;
            _ship.Freeze = false;
            _ship.ResetPhysicsInterpolation();
            bool docked = port.Toggle(_ship);
            if (docked) port.Disembark(player);
            Check(docked && player.State == PlayerCharacter.Mode.OnFoot && player.Interior.Host == body && player.Interior == hull,
                  "a ship docks at the station pad and its hatch leads onto the station's walkable deck grid");
            Finish();
            return;
        }
    }

    int _gravityStep;
    Vector3 _visitorFrom;

    /// <summary>Station life (TD-085): people placed and drawn, counters staffed and doing their one job, routes clear of walls.</summary>
    void CheckStationLife(PlayerCharacter player)
    {
        var life = GetNode<World.Stations.StationLife>("../VeyraHighport/Highport/StationLife");
        var crew = life.Crew!;
        var grid = player.Interior;
        Check(life.Active && crew.People.Count() >= 14 && life.BodyCount == crew.People.Count(),
              $"Highport is alive with the player aboard: {crew.People.Count()} people, each with a body and a capsule in the deck grid");
        var counters = new[] { "Exchange", "Contracts", "Services" }
            .Select(d => GetNode<Gameplay.Interaction.TradeTerminal>($"../VeyraHighport/Highport/Hull/Concourse/{d}Terminal")).ToList();
        Check(counters.All(c => c.Staffed), $"all three concourse counters have a clerk behind them (station hour {Simulation.Stations.Rota.HourOfDay(life.Station!.System.TimeS):F1})");
        var contracts = counters[1];
        contracts.Interact(player);
        Check(contracts.User == player && player.InputLocked && contracts.Page == Gameplay.Interaction.TradeTerminal.PageKind.Jobs && contracts.Press(Key.Down) && !contracts.Press(Key.H),
              "the contracts office is used at its own screen in the world (no overlay): the job list scrolls, exchange keys do nothing there");
        contracts.Press(Key.Escape);
        Check(contracts.User == null && !player.InputLocked, "Esc steps away from the counter and frees movement");
        var outpost = GetNode<Gameplay.Interaction.TradeTerminal>("../OresOutpost/Outpost/Hull/Concourse/ExchangeTerminal");
        outpost.Interact(player);
        Check(!outpost.Staffed && outpost.User == null && !player.InputLocked, "a counter nobody is behind (the outpost's, nobody simulated far away) won't serve");

        // Every route link is clear of walls at chest height (doors open; people and the lift aren't walls).
        var space = player.GetWorld3D().DirectSpaceState;
        var proxy = grid.GetNode<Node>("GridProxy");
        var skip = new Godot.Collections.Array<Rid>(proxy.GetChildren().OfType<AnimatableBody3D>().Select(b => b.GetRid()));
        var g = crew.Graph;
        var blocked = new System.Collections.Generic.List<string>();
        for (int a = 0; a < g.Count; a++)
            foreach (var l in g.Links(a))
            {
                if (l.To < a) continue;
                Vector3 P(int n) { var v = g.Position(n); return grid.ToProxy(new Vector3(v.X, v.Y + 1.3f, v.Z)); }
                var hit = space.IntersectRay(new PhysicsRayQueryParameters3D { From = P(a), To = P(l.To), CollisionMask = ShipInterior.GridLayer, Exclude = skip });
                if (hit.Count > 0) blocked.Add($"{g.Id(a)}-{g.Id(l.To)}");
            }
        Check(blocked.Count == 0, $"all {g.Count} route points' links are clear of walls{(blocked.Count > 0 ? ": blocked " + string.Join(", ", blocked) : "")}");

        var bed = grid.GetNode<Node3D>("Infirmary").Position;
        Check(bed.X > -20.8f && bed.X < -8.2f && bed.Z > -99.8f && bed.Z < -84.2f, $"the respawn bed is in the infirmary behind the concourse ({bed})");
        life.ExtraVisits.Add(new Simulation.Stations.Visit("Smoke Visitor", 150, 400)); // its ship just clamped: the captain walks in
        _visitorFrom = new Vector3(g.Position(g["h_berth"]).X, 0f, g.Position(g["h_berth"]).Z);
    }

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
            if (_walkStep == 0)
            {
                Check(_ship.ReferenceName == "Veyra Highport" && port.RelativeSpeed(_ship) < 0.5f,
                      $"flight assist holds the ship relative to the orbiting station ({port.RelativeSpeed(_ship):F2} m/s relative, at 4.1 km/s)");
                _ship.FlightAssist = false;
                Check(port.InRange(_ship) && port.Toggle(_ship) && _ship.DockedAt == port && _ship.Freeze, "inside Veyra Highport's hangar: K docks, the clamps hold the ship");
                Check(_ship.GlobalPosition.DistanceTo(port.GlobalPosition) < 0.01f, "the ship sits on the pad");
                (_walkStep, _walkAt) = (1, _time);
            }
            if (!WalkOff(port, player, stationBody)) return;
            _walkStep = 0;
            _stationStart = _time - 0.5f; // the steps below keep their own timing from here
            _stationStep = 1;
            player.MoveToGrid(player.Interior, port.DeckStand + Vector3.Up, Vector3.Forward); // test placement: let go 1 m above the deck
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
            CheckStationLife(player);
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
            _creditsBefore = GetNode<World.Economy.EconomyWorld>("../EconomyWorld").Account.Credits;
            terminal.Interact(player);
            Check(terminal.User == player && player.InputLocked && terminal.Page == Gameplay.Interaction.TradeTerminal.PageKind.Market && terminal.Market?.Definition.Id == "veyra_highport",
                  "the operations room's terminal shows Highport's market on its own screen (movement held while dealing)");
            terminal.Press(Key.B); // buy 1 t of the first good (food)
            GetNode<World.Economy.EconomyWorld>("../EconomyWorld").Account.Credits += 30000; // enough for a ship
            _creditsBefore += 30000;
            terminal.Press(Key.H); // buy a ship + captain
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
            var opsTerminal = GetNode<Gameplay.Interaction.TradeTerminal>("../VeyraHighport/Highport/TradeTerminal");
            opsTerminal.Press(Key.R);
            opsTerminal.Press(Key.Escape);
        }
        else if (_stationStep == 5 && _time >= _stationStart + 12f)
        {
            _stationStep = 6;
            var life = GetNode<World.Stations.StationLife>("../VeyraHighport/Highport/StationLife");
            var visitor = life.Crew!.Visitors.FirstOrDefault(v => v.Name == "Smoke Visitor");
            var walkedTo = visitor != null ? life.BodyOf(visitor)?.Position : null;
            float walked = walkedTo is { } w ? w.DistanceTo(_visitorFrom) : 0f;
            Check(visitor is { Walking: true } && walked > 5f && walked < 12f,
                  $"a docked trader's captain walks in from the berth along the route: {walked:F1} m in 7.5 s, body in the hangar at {walkedTo}");
            life.ExtraVisits.Clear();
            var economyNow = GetNode<World.Economy.EconomyWorld>("../EconomyWorld");
            Check(_ship.State.RepairNeededHp < 1f && _ship.State.PropellantNeededKg < 1f && _serviceQuote > 0
                  && economyNow.Account.Credits == _creditsBeforeService - _serviceQuote,
                  $"R at the terminal: the docked ship is repaired, refuelled and rearmed for the quoted {_serviceQuote:N0} cr");
            Check(GetNode<Gameplay.Interaction.TradeTerminal>("../VeyraHighport/Highport/TradeTerminal").User == null && !player.InputLocked, "Esc steps away from the terminal and frees movement");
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
            (_walkStep, _walkAt) = (1, _time);
        }
        else if (_stationStep == 6)
        {
            if (!WalkAboard(port, player, stationBody)) return;
            _walkStep = 0;
            Check(port.Toggle(_ship) && _ship.DockedAt == null && !_ship.Freeze, "K again releases the clamps");
            _stationPhase = false;
            StartRaidPhase();
        }
    }

    int _walkStep;
    float _walkAt;

    /// <summary>The body's position in the station grid's frame, aboard the docked ship too (through its ramp's pad frame).</summary>
    Vector3? StationFrame(PlayerCharacter player, Node3D stationBody, Gameplay.Interaction.Airlock hatch)
    {
        var local = player.Interior.ToShipLocal(player.GlobalPosition);
        if (player.Interior.Host == stationBody) return local;
        return player.Interior.Host == _ship && hatch.Ramp is { } ramp ? ramp.ShipToStation * local : null;
    }

    void TrackStationJump(PlayerCharacter player, Node3D stationBody, Gameplay.Interaction.Airlock hatch)
    {
        var p = StationFrame(player, stationBody, hatch);
        if (p is { } l && _lastLocal is { } last) _maxJump = Mathf.Max(_maxJump, l.DistanceTo(last));
        _lastLocal = p;
    }

    /// <summary>
    /// Docked at Highport (TD-083): from the cabin up the ladder into the pod, open the outer hatch onto the pressurised
    /// hangar, walk out along the hull top and down the ramp onto the deck. True once on the deck.
    /// </summary>
    bool WalkOff(DockingPort port, PlayerCharacter player, Node3D stationBody)
    {
        var hatch = _ship.GetNode<Gameplay.Interaction.Airlock>("DorsalHatch");
        var inner = _ship.GetNode<Gameplay.Interaction.Door>("AirlockInnerDoor");
        var local = player.Interior.ToShipLocal(player.GlobalPosition);
        TrackStationJump(player, stationBody, hatch);
        if (_time < _walkAt) return false;
        float since = _time - _walkAt;
        switch (_walkStep)
        {
            case 1:
                player.MoveToGrid(_ship.GetNode<ShipInterior>("Hull"), new Vector3(0f, -0.99f, 3.4f), Vector3.Back); // test placement: in the cabin, under the hatch
                inner.Interact(player);
                (_walkStep, _walkAt) = (2, _time + 1.5f);
                return false;
            case 2:
                player.SetLook(Mathf.Pi, 0f);
                player.DebugMove = new Vector2(0f, -1f);
                (_walkStep, _walkAt) = (3, _time);
                return false;
            case 3: // up into the pod
                if (!(local.Y > 2.3f && local.Z > 3.8f && player.IsOnFloor()) && since < 12f) return false;
                player.DebugMove = null;
                Check(local.Y > 2.3f && local.Z > 3.8f, $"docked: up the ladder into the pod ({local.Y:F2} m)");
                hatch.Interact(player);
                Check(hatch.OuterOpen, "docked in the pressurised hangar, the outer hatch opens without cycling");
                (_walkStep, _walkAt) = (4, _time + 1.4f);
                return false;
            case 4:
                Check(hatch.Ramp != null, $"the hatch has let a ramp down to the deck ({(hatch.Ramp is { } r ? $"{r.Run:F1} m long" : "none")})");
                player.DebugMove = new Vector2(0f, -1f);
                (_maxJump, _lastLocal) = (0f, null);
                (_walkStep, _walkAt) = (5, _time);
                return false;
            case 5: // out, along the hull top, down the ramp
                if (player.Interior.Host != stationBody && since < 15f) return false;
                player.DebugMove = null;
                var deck = player.Interior.ToShipLocal(player.GlobalPosition);
                Check(player.Interior.Host == stationBody && hatch.Ramp is { } ramp && deck.Y - ramp.DeckY < 1.2f,
                      $"walked out of the airlock, along the hull and down the ramp onto Highport's deck in {since:F1} s (station-local {deck.X:F1}, {deck.Y:F2}, {deck.Z:F1})");
                Check(_maxJump < 0.35f, $"no jump on the way: at most {_maxJump:F2} m in one tick, the ship-to-deck handover included");
                return true;
        }
        return false;
    }

    /// <summary>Back aboard on foot (TD-083): from the deck at the ramp's foot, up the ramp, along the hull and in through the hatch.</summary>
    bool WalkAboard(DockingPort port, PlayerCharacter player, Node3D stationBody)
    {
        var hatch = _ship.GetNode<Gameplay.Interaction.Airlock>("DorsalHatch");
        TrackStationJump(player, stationBody, hatch);
        if (_time < _walkAt || hatch.Ramp is not { } ramp) return false;
        float since = _time - _walkAt;
        var local = player.Interior.ToShipLocal(player.GlobalPosition);
        switch (_walkStep)
        {
            case 1:
            {
                var foot = new Vector3(ramp.Top.X, ramp.DeckY, ramp.Top.Z) + ramp.Out * (ramp.Run + 1.5f);
                player.MoveToGrid(ramp.Station, foot, -ramp.Out); // test placement: on the deck, at the ramp's foot, facing the ship
                player.DebugMove = new Vector2(0f, -1f);
                (_maxJump, _lastLocal) = (0f, null);
                (_walkStep, _walkAt) = (2, _time + 0.1f);
                return false;
            }
            case 2: // up the ramp, along the hull, in through the doorway
                if (player.Interior.Host == _ship && !hatch.OuterOpen && local.Z < 5.5f) hatch.Interact(player); // F at the shut hatch (a load shut it)
                if (!(player.Interior.Host == _ship && local.Z < 4.2f && local.Y > 1.7f) && since < 20f) return false;
                player.DebugMove = null;
                Check(player.Interior.Host == _ship && local.Z < 4.2f && local.Y > 1.7f,
                      $"up the ramp, along the hull and in through the hatch: back in the pod after {since:F1} s ({local.X:F2}, {local.Y:F2}, {local.Z:F2})");
                Check(_maxJump < 0.35f, $"no jump on the way back: at most {_maxJump:F2} m in one tick");
                hatch.Interact(player);
                var hull = _ship.GetNode<ShipInterior>("Hull");
                player.MoveToGrid(hull, hull.SpawnPoint?.Position ?? Vector3.Zero, Vector3.Forward); // test placement: back in the cabin for what follows
                return true;
        }
        return false;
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
        else if (_raidStep == 3 && (!traffic.RaidUnderway || _time >= _patrolStart + 300f)) // the dogfight takes 48–180+ s run to run (frame timing); pirates carry loot since TD-089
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
