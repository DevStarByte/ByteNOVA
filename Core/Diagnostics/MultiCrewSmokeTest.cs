using System;
using System.Collections.Generic;
using System.Linq;
using ByteNOVA.Gameplay.Combat;
using ByteNOVA.Gameplay.Interaction;
using ByteNOVA.Gameplay.Player;
using ByteNOVA.Gameplay.Ships;
using ByteNOVA.Simulation.Ships;
using Godot;

namespace ByteNOVA.Core.Diagnostics;

/// <summary>
/// In-engine check of the first multi-crew ship (TD-086): buy the Petrel at Highport's shipyard kiosk (the Kestrel joins
/// the fleet), board it, stand in every compartment, doors seal their doorways, every station's controls (and only
/// those) work, the turret lift runs, the gunner's turret hits a target, the airlock cycles for an EVA and back, the
/// engineering station sets power, a save round trip keeps the Petrel, and the authority's AI Petrel fights with its
/// AI gunner. Run: godot-mono --headless --path . -- --multicrew-test   (exit code 0 = pass)
/// </summary>
public partial class MultiCrewSmokeTest : Node
{
    bool _pass = true;
    float _time, _stepAt;
    int _step;
    readonly List<Func<bool>> _steps = new();
    PlayerCharacter _player = null!;
    ShipController _kestrel = null!, _petrel = null!;
    CombatWorld _combat = null!;
    World.Economy.EconomyWorld _eco = null!;
    DockingPort _port = null!;
    Vector3 _v0;
    int _turretHits, _turretShots, _aiTurretShots, _aiHits;
    ShipController _target = null!;

    PlayerShipInput Input0 => GetNode<PlayerShipInput>("../PlayerInput");
    ShipInterior Grid => _petrel.GetNode<ShipInterior>("Hull");
    float Elapsed => _time - _stepAt;

    void Check(bool ok, string what)
    {
        GD.Print($"{(ok ? "PASS" : "FAIL")}  {what}");
        _pass &= ok;
    }

    public override void _Ready()
    {
        _player = GetNode<PlayerCharacter>("../Player");
        _kestrel = GetNode<ShipController>("../PlayerShip");
        _petrel = GetNode<ShipController>("../PlayerPetrel");
        _combat = GetNode<CombatWorld>("../CombatWorld");
        _eco = GetNode<World.Economy.EconomyWorld>("../EconomyWorld");
        _combat.ShipEventRaised += OnEvent;
        _steps.AddRange(new Func<bool>[] { Dock, Buy, Board, Launch, Compartments, Doors, Pilot, CoPilot, Lift, Turret, TurretResult, Engineer, AirlockOut, AirlockVacuum, Eva, AirlockIn, SaveLoad, AiPetrel, AiPetrelResult });
    }

    void OnEvent(ShipController ship, ShipEvent e)
    {
        if (e.Kind == ShipEventKind.WeaponFired && e.Slot == "weapon_turret")
        {
            if (ship == _petrel) _turretShots++;
            else if (ship.Name == "PatrolShip2") _aiTurretShots++;
        }
        if (e.Kind is ShipEventKind.HullHit or ShipEventKind.ShieldHit && ship == _target)
        {
            if (e.SourceId == _combat.IdOf(_petrel)) _turretHits++;
            else if (_combat.ShipById(e.SourceId)?.Name == "PatrolShip2") _aiHits++;
        }
    }

    public override void _PhysicsProcess(double delta)
    {
        _time += (float)delta;
        if (_time > 400f) { Check(false, $"timed out in step {_step}"); Finish(); return; }
        if (_step >= _steps.Count || !_steps[_step]()) return;
        _step++;
        _stepAt = _time;
        _firstDone = false;
        if (_step >= _steps.Count) Finish();
    }

    bool _firstDone;
    /// <summary>True on a step's first tick only.</summary>
    bool First()
    {
        if (_firstDone) return false;
        _firstDone = true;
        return true;
    }

    void Finish()
    {
        GD.Print(_pass ? "MULTICREW TEST PASSED" : "MULTICREW TEST FAILED");
        GetTree().Quit(_pass ? 0 : 1);
        SetPhysicsProcess(false);
    }

    // ------------------------------------------------------------------------------------------ steps

    bool Dock()
    {
        var station = GetNode<World.Stations.OrbitalAnchor>("../VeyraHighport");
        _port = station.GetNode<DockingPort>("Highport/DockingPort");
        GetNode<World.Universe.WorldOrigin>("../WorldOrigin").Recenter(station.UniversePos);
        station.Call("_PhysicsProcess", 0.0);
        _kestrel.GlobalTransform = _port.GlobalTransform;
        _kestrel.LinearVelocity = _port.StationVelocity;
        _port.Toggle(_kestrel);
        _port.Disembark(_player);
        _kestrel.State.Cargo.Add(_eco.Data.Commodity("food"), 2);
        Check(!_petrel.Visible && _petrel.ProcessMode == ProcessModeEnum.Disabled && _player.OwnShip == _kestrel, "a new game flies the Kestrel; the Petrel hull is parked out of play");
        return true;
    }

    bool Buy()
    {
        if (Elapsed < 0.5f) return false;
        var kiosk = GetNode<ShipyardKiosk>("../VeyraHighport/Highport/ShipyardKiosk");
        var offer = _eco.Data.Shipyard.Single();
        Check(kiosk.Buy(_player, offer).StartsWith("Not enough credits"), $"the kiosk refuses a buyer with {_eco.Account.Credits:N0} cr");
        _eco.Account.Credits = offer.Price + 1000;
        int fleet = _eco.Fleet.Count();
        string note = kiosk.Buy(_player, offer);
        Check(_player.OwnShip == _petrel && _port.Docked == _petrel && _petrel.Visible && !_kestrel.Visible && _kestrel.ProcessMode == ProcessModeEnum.Disabled,
              $"bought at the kiosk: the Petrel is clamped on the pad, the Kestrel is gone from it ({note})");
        Check(_eco.Account.Credits == 1000 && _eco.Fleet.Count() == fleet + 1, "charged exactly its price; the Kestrel joins the fleet with a captain");
        Check(_petrel.State.Cargo.Tonnes("food") == 2, "the cargo came across into the Petrel's hold");
        Check(Input0.Ship == _petrel && GetNode<PlayerRespawn>("../PlayerRespawn").Ship == _petrel && GetNode<ShipQuickSave>("../ShipQuickSave").Ship == _petrel
              && GetNode<NavigationComputer>("../NavigationComputer").Ship == _petrel && GetNode<PilotSuit>("../PilotSuit").Ship == _petrel,
              "input, respawn, save, navigation and suit now serve the Petrel");
        Check(_petrel.GetNode<PilotSeat>("PilotSeat").Ship == _petrel, "the Petrel's own seats keep their ship");
        return true;
    }

    bool Board()
    {
        BoardingGantry.BoardNow(_port, _player); // the walk up the ramp is FlightSmokeTest's (TD-083)
        var local = Grid.ToShipLocal(_player.GlobalPosition);
        Check(_player.Interior == Grid && local.X < -2.4f && local.X > -3.8f, $"the gantry boards through the airlock (standing at {local.X:F1}, {local.Z:F1})");
        return true;
    }

    /// <summary>Out of the hangar into open space (a test shortcut for flying out), at rest 6 km from the station.</summary>
    bool Launch()
    {
        _port.Toggle(_petrel);
        _petrel.GlobalTransform = new Transform3D(_port.GlobalBasis, _port.GlobalPosition + _port.GlobalBasis * new Vector3(0f, 6000f, 0f));
        _petrel.LinearVelocity = _port.StationVelocity;
        _petrel.AngularVelocity = Vector3.Zero;
        _petrel.ResetPhysicsInterpolation();
        return true;
    }

    readonly (string Zone, Vector3 At)[] _rooms =
    {
        ("bridge", new(0f, -0.5f, -11.5f)), ("crew", new(0f, -0.5f, -6.5f)), ("airlock", new(-3.1f, -0.5f, -5.0f)),
        ("cargo", new(0f, -0.5f, 2.5f)), ("engineering", new(0f, -0.5f, 8.2f)), ("turret", new(0.65f, 2.0f, -3.2f)),
    };
    int _room = -1;

    bool Compartments()
    {
        if (_room >= 0 && Elapsed < 0.6f * (_room + 1)) return false;
        if (_room >= 0)
        {
            var (zone, at) = _rooms[_room];
            var local = Grid.ToShipLocal(_player.GlobalPosition);
            bool standing = _player.IsOnFloor() && MathF.Abs(local.Y - 0.95f - at.Y) < 0.1f && local.DistanceTo(at + Vector3.Up * 0.95f) < 0.3f;
            var inZone = _petrel.State.Atmosphere!.ZoneAt(new System.Numerics.Vector3(local.X, local.Y, local.Z)).Id;
            Check(standing && inZone == zone, $"stands on the {zone} deck ({inZone}, {local.X:F2} {local.Y:F2} {local.Z:F2})");
        }
        if (++_room >= _rooms.Length) return true;
        _player.MoveToGrid(Grid, _rooms[_room].At, Vector3.Forward);
        return false;
    }

    bool Blocked(Vector3 from, Vector3 to) => GetViewport().World3D.DirectSpaceState.IntersectRay(
        PhysicsRayQueryParameters3D.Create(Grid.ToProxy(from), Grid.ToProxy(to), ShipInterior.GridLayer)).Count > 0;

    readonly (string Door, Vector3 A, Vector3 B)[] _doorways =
    {
        ("BridgeDoor", new(0f, 0.4f, -9.5f), new(0f, 0.4f, -10.5f)),
        ("AirlockInnerDoor", new(-1.8f, 0.4f, -5.2f), new(-2.8f, 0.4f, -5.2f)),
        ("CargoDoor", new(0f, 0.4f, -2.5f), new(0f, 0.4f, -1.5f)),
        ("EngineeringDoor", new(0f, 0.4f, 6.5f), new(0f, 0.4f, 7.5f)),
    };

    bool Doors()
    {
        if (First())
        {
            foreach (var d in _doorways) Check(!Blocked(d.A, d.B), $"the open {d.Door} doorway is clear");
            Check(Blocked(new(0f, 0.4f, -6f), new(-3f, 0.4f, -7.5f)) && Blocked(new(0f, 0.4f, 2f), new(4f, 0.4f, 2f)) && Blocked(new(0f, 0.4f, -6f), new(0f, 3f, -7f)),
                  "the crew deck and cargo bay are closed in by walls and ceiling");
            foreach (var d in _doorways) _petrel.GetNode<Door>(d.Door).Toggle();
            return false;
        }
        if (Elapsed < 2f) return false;
        Check(_doorways.All(d => Blocked(d.A, d.B)), "every door, shut, blocks its doorway");
        foreach (var d in _doorways) _petrel.GetNode<Door>(d.Door).Toggle();
        return true;
    }

    bool Pilot()
    {
        if (First())
        {
            _player.MoveToGrid(Grid, new Vector3(-0.85f, -0.5f, -11.6f), Vector3.Forward);
            _petrel.GetNode<PilotSeat>("PilotSeat").Interact(_player);
            Check(_player.Seat?.Role == StationRole.Pilot && Input0.Active && Input0.Allows(StationControl.Flight), "sat in the pilot seat: flight controls");
            Input.ActionPress("thrust_up");
            return false;
        }
        if (Elapsed < 2.5f) return false;
        Input.ActionRelease("thrust_up");
        var up = _petrel.LinearVelocity - _port.StationVelocity;
        Check(up.Length() > 15f && up.Length() < 40f, $"the pilot's vertical thrusters lift the Petrel ({up.Length():F1} m/s in 2.5 s)");
        _petrel.LinearVelocity = _port.StationVelocity; // back at rest for the rest of the test
        _player.StandUp();
        return true;
    }

    bool CoPilot()
    {
        if (First())
        {
            _petrel.GetNode<PilotSeat>("CoPilotSeat").Interact(_player);
            _v0 = _petrel.LinearVelocity;
            Input.ParseInputEvent(new InputEventAction { Action = "power_first_shields", Pressed = true });
            Input.ActionPress("thrust_forward");
            return false;
        }
        if (Elapsed < 1f) return false;
        Input.ActionRelease("thrust_forward");
        Check(_player.Seat?.Role == StationRole.CoPilot && _petrel.State.PowerOrder[1] == PowerTier.Shields, "the co-pilot sets the power order");
        Check(_petrel.Command.Translation == System.Numerics.Vector3.Zero && _petrel.State.LastOutput.Force.Length() < 1f,
              $"the co-pilot's flight keys do nothing: the helm is the pilot's (command {_petrel.Command.Translation}, thrust {_petrel.State.LastOutput.Force.Length():F0} N)");
        _player.StandUp();
        return true;
    }

    bool Lift()
    {
        var lift = _petrel.GetNode<Elevator>("TurretLift");
        if (First())
        {
            _player.MoveToGrid(Grid, new Vector3(0f, -0.5f, -3.2f), Vector3.Forward);
            _petrel.GetNode<ElevatorButton>("TurretLift/RideButton").Interact(_player);
            return false;
        }
        if (!lift.AtTop && Elapsed < 6f) return false;
        var local = Grid.ToShipLocal(_player.GlobalPosition);
        Check(lift.AtTop && local.Y - 0.95f > 1.9f, $"the lift carries the gunner up to the turret ring (feet at {local.Y - 0.95f:F2} m, platform at {lift.Height:F2} m, x {local.X:F2} z {local.Z:F2})");
        return true;
    }

    bool Turret()
    {
        var seat = _petrel.GetNode<TurretSeat>("TurretSeat");
        seat.Interact(_player);
        Check(_player.Seat == seat && Input0.Allows(StationControl.Turret) && !Input0.Allows(StationControl.Flight) && !Input0.Allows(StationControl.FixedWeapons),
              "manned the turret: turret controls only");
        // A target 700 m off the port beam, slightly high: the gunner swings the turret onto it.
        _target = GetNode<ShipController>("../EnemyShip");
        var t = _petrel.GlobalTransform;
        Bring(_target, new Transform3D(t.Basis, t * new Vector3(-700f, 80f, -100f)), _petrel.LinearVelocity);
        _target.GetNode<AiPilot>("AiPilot").ProcessMode = ProcessModeEnum.Disabled; // a still target
        _target.Command = default;
        return true;
    }

    bool TurretResult()
    {
        var seat = _petrel.GetNode<TurretSeat>("TurretSeat");
        var turret = seat.Turret!;
        var t = _petrel.GlobalTransform;
        var lead = Simulation.Combat.Gunnery.LeadPoint(ToN(t * ToG(turret.Pivot)), ToN(_petrel.LinearVelocity), ToN(_target.GlobalPosition), ToN(_target.LinearVelocity), 1500f);
        if (lead is { } p) seat.AimAlong(t.Basis.Inverse() * (ToG(p) - t * ToG(turret.Pivot)));
        bool onTarget = turret.AimError < 0.004f;
        _combat.SetTurretFiring(_petrel, turret, onTarget && Elapsed > 1f);
        if (Elapsed < 6f) return false;
        _combat.SetTurretFiring(_petrel, turret, false);
        var eye = seat.EyeShipLocal.Basis * Vector3.Forward;
        var dir = turret.Direction;
        Check(eye.DistanceTo(new Vector3(dir.X, dir.Y, dir.Z)) < 1e-3f, "the gunner's view turns with the turret");
        Check(MathF.Abs(turret.Yaw) > 1.2f && _turretShots > 10 && _turretHits > 5, $"turret trained {turret.Yaw * 180f / MathF.PI:F0}° to port: {_turretShots} rounds, {_turretHits} hits on the target");
        Check(_petrel.GetNode<Node3D>("TurretHead").Quaternion.GetEuler().Y is var y && MathF.Abs(y - turret.Yaw) < 0.05f, "the turret head turns with it");
        Check(_petrel.GetNode<Node3D>("TurretHead/ReflectorSight").Visible, "the reflector sight is lit for the gunner");
        _player.StandUp();
        _target.GetNode<AiPilot>("AiPilot").ProcessMode = ProcessModeEnum.Inherit;
        return true;
    }

    bool Engineer()
    {
        if (First())
        {
            _petrel.GetNode<Elevator>("TurretLift").Request(0);
            _petrel.GetNode<PilotSeat>("EngineerSeat").Interact(_player);
            Input.ParseInputEvent(new InputEventAction { Action = "power_first_propulsion", Pressed = true });
            Input.ParseInputEvent(new InputEventAction { Action = "lock_target", Pressed = true });
            return false;
        }
        if (Elapsed < 0.5f) return false;
        Check(_player.Seat?.Role == StationRole.Engineer && _petrel.State.PowerOrder[1] == PowerTier.Propulsion && _petrel.State.Sensors.LockStatus == Simulation.Combat.LockStatus.None,
              "the engineering station sets power priorities (and can't lock targets)");
        var mfds = _petrel.GetChildren().OfType<Presentation.Cockpit.CockpitMfd>().ToList();
        Check(mfds.Count(m => m.Name.ToString().StartsWith("MfdEng")) == 3 && mfds.Count(m => m.Name.ToString().StartsWith("MfdCoPilot")) == 3
              && mfds.Any(m => m.Name.ToString().StartsWith("MfdTurret")) && mfds.Single(m => m.Name == "MfdCoPilotNav").Nav != null,
              "every station has its own displays; the co-pilot's nav display runs on the ship's nav computer");
        var panels = _petrel.GetChildren().OfType<RepairPanel>().SelectMany(p => p.Slots).ToHashSet();
        Check(_petrel.State.Components.All(c => panels.Contains(c.Slot)), $"access panels reach all {_petrel.State.Components.Count} components");
        _player.StandUp();
        return true;
    }

    AirlockCycle Lock => _petrel.State.Airlocks.Single();

    bool AirlockOut()
    {
        _player.MoveToGrid(Grid, new Vector3(-3.1f, -0.5f, -5.2f), Vector3.Left);
        var hatch = _petrel.GetNode<Airlock>("Airlock");
        hatch.Interact(_player);
        Check(_player.State == PlayerCharacter.Mode.OnFoot && hatch.Prompt.Contains("cycle"), "the outer hatch won't open while the chamber holds air");
        _petrel.GetNode<AirlockPanel>("AirlockPanel").Interact(_player);
        Check(Lock.State == AirlockCycle.Phase.PumpingDown && !Lock.InnerDoor.Open, "the panel starts the cycle: inner door shuts");
        return true;
    }

    bool AirlockVacuum()
    {
        if (!Lock.OuterOpenable) return Elapsed > 40f && Fail("the chamber never reached vacuum");
        Check(Elapsed > 10f && Elapsed < 30f, $"chamber pumped down in {Elapsed:F0} s; the crew deck still at {_petrel.State.Atmosphere!.Zone("crew")!.PressurePa / 1000f:F0} kPa");
        return true;
    }

    bool Fail(string what) { Check(false, what); return true; }

    bool Eva()
    {
        var hatch = _petrel.GetNode<Airlock>("Airlock");
        if (First())
        {
            hatch.Interact(_player);
            Check(_player.State == PlayerCharacter.Mode.Eva, "at vacuum the outer hatch opens: out on EVA");
            return false;
        }
        if (Elapsed < 1f) return false;
        var outside = _petrel.GlobalTransform.AffineInverse() * GetNode<EvaController>("../PlayerEva").GlobalPosition;
        Check(outside.X < -4.2f, $"floating outside the port airlock ({outside.X:F1}, {outside.Y:F1}, {outside.Z:F1})");
        hatch.Enter(_player);
        Check(_player.State == PlayerCharacter.Mode.OnFoot && _player.Interior == Grid, "back in through the outer hatch, standing in the chamber");
        return true;
    }

    bool AirlockIn()
    {
        if (First()) { _petrel.GetNode<AirlockPanel>("AirlockPanel").Interact(_player); return false; }
        if (Lock.State != AirlockCycle.Phase.Pressurised) return Elapsed > 20f && Fail("the chamber never repressurised");
        _petrel.GetNode<Door>("AirlockInnerDoor").Interact(_player);
        Check(Lock.Zone.PressurePa > 100_000f && Lock.InnerDoor.Open, $"repressurised in {Elapsed:F0} s; the inner door opens again");
        return true;
    }

    bool SaveLoad()
    {
        var save = GetNode<ShipQuickSave>("../ShipQuickSave");
        _petrel.State.ApplyHit(new System.Numerics.Vector3(0f, 0.5f, 3f), 300f);
        float hull = _petrel.State.HullIntegrity;
        Check(save.Save(), "saved while flying the Petrel");
        _petrel.State.RepairAll();
        Check(save.Load() && _player.OwnShip == _petrel && MathF.Abs(_petrel.State.HullIntegrity - hull) < 0.01f, $"loaded: still the Petrel, hull {hull:F0} as saved");
        return true;
    }

    bool AiPetrel()
    {
        // The authority's Petrel against a pirate, 1.2 km apart, here at Highport.
        var ai = GetNode<ShipController>("../PatrolShip2");
        Check(ai.State.Definition.Id == "petrel_gs1" && ai.GetNode<AiPilot>("AiPilot") != null, "the authority's second patrol ship is a Petrel with an AI pilot and gunner");
        var here = _petrel.GlobalPosition + new Vector3(0f, 3000f, 0f);
        Bring(ai, new Transform3D(Basis.Identity, here), _port.StationVelocity);
        ai.GetNode<AiPilot>("AiPilot").SetHomeAt(World.Universe.WorldOrigin.ToUniverse(here)); // its beat is here for the test
        Bring(_target, new Transform3D(Basis.Identity, here + new Vector3(900f, 200f, -700f)), _port.StationVelocity);
        _target.State.RepairAll();
        return true;
    }

    bool AiPetrelResult()
    {
        if (Elapsed < 30f && (_aiTurretShots < 20 || _aiHits < 5)) return false;
        var ai = GetNode<ShipController>("../PatrolShip2");
        Check(_aiTurretShots >= 20 && _aiHits >= 5, $"the AI Petrel flies and fights: its AI gunner fired {_aiTurretShots} turret rounds, {_aiHits} hits on the pirate " +
              $"(supply {ai.GetNode<AiPilot>("AiPilot").SupplyState}, engaged {ai.GetNode<AiPilot>("AiPilot").Engaged}, from home {ai.GetNode<AiPilot>("AiPilot").FromHomeM:F0} m, contacts {ai.State.Sensors.Contacts.Count}, mode {ai.State.Mode}, " +
              $"lock {ai.State.Sensors.LockStatus}, {ai.GlobalPosition.DistanceTo(_target.GlobalPosition):F0} m, pirate destroyed {_target.State.Destroyed}, visible {_target.Visible}/{ai.Visible})");
        return true;
    }

    /// <summary>Puts a ship (perhaps parked far off by the floating origin) into play here.</summary>
    void Bring(ShipController ship, Transform3D at, Vector3 velocity)
    {
        GetNode<World.Universe.WorldOrigin>("../WorldOrigin").Release(ship);
        ship.ProcessMode = ProcessModeEnum.Inherit;
        ship.Visible = true;
        ship.GlobalTransform = at;
        ship.LinearVelocity = velocity;
        ship.AngularVelocity = Vector3.Zero;
        ship.ResetPhysicsInterpolation();
    }

    static System.Numerics.Vector3 ToN(Vector3 v) => new(v.X, v.Y, v.Z);
    static Vector3 ToG(System.Numerics.Vector3 v) => new(v.X, v.Y, v.Z);
}
