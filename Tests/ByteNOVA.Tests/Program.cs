using System.Numerics;
using ByteNOVA.Gameplay.Player;
using ByteNOVA.Simulation.Combat;
using ByteNOVA.Simulation.Economy;
using ByteNOVA.Simulation.Contracts;
using ByteNOVA.Simulation.Factions;
using ByteNOVA.Simulation.Persistence;
using ByteNOVA.Simulation.Crew;
using ByteNOVA.Simulation.Flight;
using ByteNOVA.Simulation.Mining;
using ByteNOVA.Simulation.Ships;
using ByteNOVA.Simulation.Universe;
using ByteNOVA.Simulation.Stations;
using ByteNOVA.Simulation.Agents;

// Dependency-free test runner for the engine-free simulation layer. Exit code 0 = all passed.
var root = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../.."));
var catalog = new ComponentCatalog();
foreach (var file in Directory.GetFiles(Path.Combine(root, "Data/Components"), "*.json"))
    catalog.AddJson(File.ReadAllText(file), Path.GetFileName(file));
var definition = ShipDefinition.FromJson(File.ReadAllText(Path.Combine(root, "Data/Ships/kestrel_mk1.json")), "kestrel_mk1.json");

const float dt = 1f / 60f;
int failures = 0;
void Check(bool ok, string name) { Console.WriteLine($"{(ok ? "PASS" : "FAIL")}  {name}"); if (!ok) failures++; }
void Section(string name) => Console.WriteLine($"\n== {name}");

var idle = new FlightCommand(Vector3.Zero, Vector3.Zero);
var forward = new FlightCommand(new Vector3(0, 0, -1), Vector3.Zero);
ShipState NewShip() => new(definition, catalog);
ComponentState Slot(ShipState s, string slot) => s.Components.Single(c => c.Slot == slot);

// Translation-only integrator in the ship frame (no rotation), like one physics step.
void Fly(ShipState s, Body b, FlightCommand cmd, bool assist, float seconds)
{
    for (int i = 0; i < (int)MathF.Round(seconds / dt); i++)
    {
        var o = s.Step(cmd, assist, b.V, b.W, dt);
        b.V += o.Force / s.Mass * dt;
        b.W += o.Torque / s.Definition.InertiaFor(s.Mass) * dt;
    }
}

Section("Data");
{
    var s = NewShip();
    Check(MathF.Abs(s.DryMass - 22420f) < 0.5f, $"dry mass = hull structure + components ({s.DryMass} kg)");
    Check(s.Components.Count == 20 && s.Weapons.Count == 3 && s.MissileRacks.Count == 1 && s.Countermeasures.Count == 1,
          "all 20 component mounts resolved (mining laser included); 3 weapons on hardpoints, a missile bay and a decoy dispenser");
    Check(Throws(() => ShipDefinition.FromJson("{\"hull\":{\"integrity\":-1}}", "bad.json")), "invalid ship definition rejected");
    Check(Throws(() => new ComponentCatalog().AddJson("[{\"type\":\"engine\",\"id\":\"x\",\"massKg\":1,\"integrity\":1,\"thrustN\":0,\"ispS\":1}]", "bad.json")),
          "invalid component rejected (zero thrust)");
    Check(Throws(() => catalog.Get("does_not_exist")), "unknown component id rejected");
}

Section("Flight model");
{
    var s = NewShip(); var b = new Body();
    Fly(s, b, forward, true, 30f);
    Check(MathF.Abs(b.V.Z + definition.Assist.MaxForwardSpeed) < 1f, $"assist holds max forward speed (vz={b.V.Z:F2})");
    var cruise = b.V;
    Fly(s, b, idle, false, 10f);
    Check(b.V == cruise && s.LastOutput.Force == Vector3.Zero, "decoupled, no input: no force, momentum conserved");
    Fly(s, b, idle, true, 40f);
    Check(b.V.Length() < 0.1f, $"assist brings ship to rest (|v|={b.V.Length():F3})");

    var spin = NewShip(); var sb = new Body();
    Fly(spin, sb, new FlightCommand(Vector3.Zero, new Vector3(1, 0, 0)), true, 5f);
    Check(MathF.Abs(sb.W.X - definition.Assist.MaxPitchRateDeg * MathF.PI / 180f) < 0.01f, "rotation holds commanded pitch rate");

    var empty = NewShip(); var eb = new Body();
    float before = empty.Propellant;
    Fly(empty, eb, forward, false, 5f);
    Check(empty.Propellant < before && MathF.Abs(empty.Mass - (empty.DryMass + empty.Propellant)) < 1e-3f, "burn consumes propellant; mass = dry + propellant");
}

Section("Invariants (2000 random commands and states)");
{
    var rng = new Random(42);
    var s = NewShip();
    bool withinLimits = true, finite = true, propellantMonotonic = true;
    float lastProp = s.Propellant;
    for (int i = 0; i < 2000; i++)
    {
        Vector3 R(float scale) => new((float)(rng.NextDouble() * 2 - 1) * scale, (float)(rng.NextDouble() * 2 - 1) * scale, (float)(rng.NextDouble() * 2 - 1) * scale);
        var o = s.Step(new FlightCommand(R(1.5f), R(1.5f)), rng.Next(2) == 0, R(500f), R(3f), dt);
        var l = s.Limits;
        withinLimits &= MathF.Abs(o.Force.X) <= l.Lateral + 1e-2f && MathF.Abs(o.Force.Y) <= l.Vertical + 1e-2f
                        && o.Force.Z >= -l.Forward - 1e-2f && o.Force.Z <= l.Reverse + 1e-2f
                        && MathF.Abs(o.Torque.X) <= l.Torque.X + 1e-2f && MathF.Abs(o.Torque.Y) <= l.Torque.Y + 1e-2f && MathF.Abs(o.Torque.Z) <= l.Torque.Z + 1e-2f;
        finite &= float.IsFinite(o.Force.Length()) && float.IsFinite(o.Torque.Length()) && float.IsFinite(s.Thermal.Temperature);
        propellantMonotonic &= s.Propellant <= lastProp && s.Propellant >= 0f;
        lastProp = s.Propellant;
    }
    Check(withinLimits, "force and torque never exceed current limits");
    Check(finite, "no NaN/infinity in outputs or temperature");
    Check(propellantMonotonic, "propellant never increases or goes negative");
}

Section("Degenerate ticks");
{
    var s = NewShip();
    float prop = s.Propellant, temp = s.Thermal.Temperature;
    foreach (var bad in new[] { 0f, -1f, float.NaN, float.PositiveInfinity })
        Check(s.Step(forward, true, Vector3.Zero, Vector3.Zero, bad) == default, $"dt = {bad}: no output");
    Check(s.Propellant == prop && s.Thermal.Temperature == temp, "degenerate dt leaves state untouched");
    var nan = new FlightCommand(new Vector3(float.NaN, float.PositiveInfinity, -1), new Vector3(float.NaN, 0, float.NegativeInfinity));
    var o = s.Step(nan, true, Vector3.Zero, Vector3.Zero, dt);
    Check(float.IsFinite(o.Force.Length()) && float.IsFinite(o.Torque.Length()) && float.IsFinite(s.Propellant) && o.Force.Z < 0f,
          "non-finite command axes are treated as zero, finite axes still work");
    var p = new PowerBus(); p.Resolve(0f, 0f);
    Check(p.Satisfaction == 1f, "power bus with zero supply and zero demand is satisfied (no 0/0)");
}

Section("Power");
{
    var s = NewShip(); var b = new Body();
    Fly(s, b, idle, true, 1f);
    Check(s.Power.Satisfaction == 1f && s.Power.Demand < s.Power.Supply, $"idle: supply {s.Power.Supply / 1e6:F2} MW covers demand {s.Power.Demand / 1e6:F2} MW");
    Fly(s, b, forward, false, 1f);
    Check(s.Power.Satisfaction == 1f, $"undamaged full burn is fully powered (demand {s.Power.Demand / 1e6:F2} MW)");

    var weak = NewShip(); var wb = new Body();
    Slot(weak, "reactor").Damage(0.8f * Slot(weak, "reactor").Definition.Integrity); // 20 % health → 40 % output
    Fly(weak, wb, forward, false, 1f);
    Check(weak.Power.TierSatisfaction(PowerTier.Propulsion) == 1f && weak.Power.Delivered <= weak.Power.Supply,
          $"damaged reactor: propulsion throttles to the available {weak.Power.Supply / 1e6:F2} MW instead of browning out");
    Check(weak.Limits.Forward < 0.85f * s.Limits.Forward, $"brownout reduces available thrust ({weak.Limits.Forward / 1e3:F0} kN vs {s.Limits.Forward / 1e3:F0} kN)");

    var dead = NewShip(); var db = new Body();
    Slot(dead, "reactor").Damage(1e9f);
    Fly(dead, db, forward, false, 1f);
    // One tick of thrust leaks through the one-tick power lag (ShipState step 1), then it stops.
    Check(dead.Limits.Forward == 0f && db.V.Length() < 0.5f, $"no reactor: thrust stops after one tick and stays off (|v|={db.V.Length():F2} m/s)");
}

Section("Thermal");
{
    var s = NewShip(); var b = new Body();
    Fly(s, b, idle, true, 1800f); // thermal time constant at idle ≈ 250 s
    Check(s.Thermal.Temperature < ShipState.StartTemperatureK, $"idle ship cools below start temperature ({s.Thermal.Temperature:F0} K)");
    Check(MathF.Abs(s.Thermal.HeatIn - s.Thermal.HeatOut) < 0.02f * s.Thermal.HeatIn, $"idle reaches heat balance (in {s.Thermal.HeatIn / 1e3:F0} kW, out {s.Thermal.HeatOut / 1e3:F0} kW)");

    var burn = NewShip(); var bb = new Body();
    Fly(burn, bb, forward, false, 900f);
    Check(burn.Thermal.Temperature < definition.Hull.MaxTemperatureK && burn.Components.All(c => c.Health == 1f),
          $"sustained full burn stays below max temperature ({burn.Thermal.Temperature:F0} K < {definition.Hull.MaxTemperatureK} K)");

    var hot = NewShip(); var hb = new Body();
    Slot(hot, "radiator_port").Damage(1e9f);
    Fly(hot, hb, forward, false, 900f);
    Check(hot.Thermal.Temperature > definition.Hull.MaxTemperatureK, $"one radiator lost: full burn overheats ({hot.Thermal.Temperature:F0} K)");
    Check(Slot(hot, "main_engine").Health < 1f, $"overheating damages components (engine health {Slot(hot, "main_engine").Health:P0})");
}

Section("Damage");
{
    var s = NewShip();
    float shield = s.ShieldCharge, hull = s.HullIntegrity;
    s.ApplyDamage(shield * 0.5f, Slot(s, "main_engine"));
    Check(s.ShieldCharge == shield * 0.5f && s.HullIntegrity == hull && Slot(s, "main_engine").Health == 1f, "shields absorb damage first");
    s.ApplyDamage(shield * 0.5f + 100f, Slot(s, "main_engine"));
    Check(s.ShieldCharge == 0f && s.HullIntegrity == hull - 100f && Slot(s, "main_engine").Integrity == Slot(s, "main_engine").Definition.Integrity - 100f,
          "overflow hits hull and the targeted component");

    var e = NewShip(); var eng = Slot(e, "main_engine");
    eng.Damage(eng.Definition.Integrity * 0.75f); // 25 % health → 50 % efficiency
    e.Step(forward, false, Vector3.Zero, Vector3.Zero, dt);
    Check(MathF.Abs(e.Limits.Forward - 0.5f * 750000f) < 1f, $"engine at 25 % health gives half thrust ({e.Limits.Forward / 1e3:F0} kN)");
    eng.Damage(1e9f);
    e.Step(forward, false, Vector3.Zero, Vector3.Zero, dt);
    Check(e.Limits.Forward == 0f, "destroyed engine gives no forward thrust");
    Check(e.Limits.Lateral > 0f, "RCS still works with the main engine destroyed");

    var sens = NewShip(); var sensor = Slot(sens, "sensors");
    float range = sens.SensorRange;
    sensor.Damage(sensor.Definition.Integrity * 0.9f);
    Check(sens.SensorRange < range * 0.25f, $"damaged sensors lose range ({sens.SensorRange:F0} m of {range:F0} m)");

    var rcs = NewShip(); var rb = new Body();
    Slot(rcs, "rcs").Damage(Slot(rcs, "rcs").Definition.Integrity * 0.75f);
    Fly(rcs, rb, new FlightCommand(Vector3.Zero, new Vector3(1, 0, 0)), true, 0.25f);
    var ok = NewShip(); var ob = new Body();
    Fly(ok, ob, new FlightCommand(Vector3.Zero, new Vector3(1, 0, 0)), true, 0.25f);
    Check(rb.W.X < ob.W.X * 0.6f, $"damaged RCS reduces manoeuvrability (pitch rate after 0.25 s: {rb.W.X:F2} vs {ob.W.X:F2} rad/s)");

    var shieldShip = NewShip(); var sb = new Body();
    shieldShip.ApplyDamage(shieldShip.ShieldCharge);
    Fly(shieldShip, sb, idle, true, 5f);
    float rated = ((ShieldDefinition)catalog.Get("hw_sg1_shield")).RegenPerSecond * 5f;
    Check(MathF.Abs(shieldShip.ShieldCharge - rated) < 1f, $"shields regenerate at rated speed ({shieldShip.ShieldCharge:F0} after 5 s)");

    var wreck = NewShip();
    wreck.ApplyDamage(1e9f);
    Check(wreck.Destroyed && wreck.Step(forward, true, Vector3.Zero, Vector3.Zero, dt) == default, "destroyed hull: ship stops producing thrust");
    wreck.RepairAll();
    Check(!wreck.Destroyed && wreck.Components.All(c => c.Health == 1f), "repair restores hull and components");
}


Section("Power priorities and capacitor");
{
    // Reactor at 30 % health = 60 % output = 1.2 MW: enough for propulsion, not for everything.
    var s = NewShip(); var b = new Body();
    s.ApplyDamage(s.ShieldCharge);                                   // shields want to recharge (tier 2)
    foreach (var w in s.Weapons) while (s.TryFire(w)) w.Cooldown = 0; // drain the capacitor (tier 3)
    Slot(s, "reactor").SetIntegrity(Slot(s, "reactor").Definition.Integrity * 0.3f);
    Fly(s, b, forward, false, 0.5f);
    float prop = s.Power.TierSatisfaction(PowerTier.Propulsion), shields = s.Power.TierSatisfaction(PowerTier.Shields), systems = s.Power.TierSatisfaction(PowerTier.Systems);
    Check(s.Power.TierSatisfaction(PowerTier.Essential) == 1f && prop == 1f, $"brownout: essential and propulsion fully served (supply {s.Power.Supply / 1e6:F2} MW)");
    Check(shields < 1f && systems == 0f, $"brownout sheds shields first partially ({shields:P0}), sensors/weapons get nothing ({systems:P0})");
    Check(s.SensorRange == 0f, "shed Systems tier blinds the sensors");
    Check(MathF.Abs(s.Power.Delivered - s.Power.Supply) < 1f, "the whole supply is used when demand exceeds it");

    var c = NewShip(); var cb = new Body();
    float full = c.CapacitorCapacity;
    var gun = c.Weapons[0];
    Check(c.TryFire(gun) && MathF.Abs(c.CapacitorCharge - (full - gun.Definition.EnergyPerShotJ)) < 1f, "firing drains the shot energy from the capacitor");
    Check(!c.TryFire(gun), "weapon can't refire during its cooldown");
    int shots = 0;
    for (int i = 0; i < 600 && c.CapacitorCharge >= gun.Definition.EnergyPerShotJ; i++) { gun.Cooldown = 0; if (c.TryFire(gun)) shots++; }
    Check(!c.TryFire(gun) && c.CapacitorCharge < gun.Definition.EnergyPerShotJ, $"empty capacitor stops fire after {shots + 1} shots");
    Fly(c, cb, idle, true, 1f);
    float rate = c.CapacitorCharge;
    Check(MathF.Abs(rate - (full - (shots + 1) * gun.Definition.EnergyPerShotJ) - 200000f) < 5000f || c.CapacitorCharge == full,
          $"capacitor recharges at its rated 200 kW ({rate / 1e3:F0} kJ after 1 s)");
}

Section("Weapons");
{
    var s = NewShip();
    var w = s.Weapons[0];
    w.Hardpoint.Damage(1e9f);
    Check(!s.TryFire(w), "destroyed hardpoint stops its weapon");
    var t = NewShip(); var gun = t.Weapons[1];
    gun.Component.Damage(gun.Component.Definition.Integrity * 0.75f);
    Check(t.TryFire(gun) && MathF.Abs(gun.Cooldown - 2f * gun.Definition.FireIntervalS) < 1e-4f, "weapon at 25 % health fires at half rate");
    var a = NewShip(); var ag = a.Weapons[0]; ag.Ammo = 1;
    Check(a.TryFire(ag) && !(ag.Cooldown = 0) .Equals(null) && !a.TryFire(ag), "weapon stops when out of ammo");
    var h = NewShip(); var hb = new Body();
    float t0 = h.Thermal.Temperature;
    h.TryFire(h.Weapons[0]);
    Fly(h, hb, idle, true, dt);
    Check(h.Thermal.HeatIn > NewShipHeatIn() + 0.9f * h.Weapons[0].Definition.HeatPerShotJ / dt, "shot heat enters the thermal model next tick");
    var bad = """
    {"type":"weapon","id":"big","massKg":1,"integrity":1,"size":3,"muzzleVelocityMps":1,"fireIntervalS":1,"damage":1,"ammoCapacity":1,"projectileLifetimeS":1}
    """;
    var cat = new ComponentCatalog(); cat.AddJson("[" + bad + "]", "big.json");
    foreach (var file in Directory.GetFiles(Path.Combine(root, "Data/Components"), "*.json")) cat.AddJson(File.ReadAllText(file), file);
    var oversized = ShipDefinition.FromJson(File.ReadAllText(Path.Combine(root, "Data/Ships/kestrel_mk1.json")), "k.json");
    oversized.Components.First(m => m.Slot == "weapon_port").Component = "big";
    Check(Throws(() => new ShipState(oversized, cat)), "size-3 weapon rejected on a size-2 hardpoint");
    var conv = NewShip();
    var crossing = new Vector3(0, 0, -definition.WeaponConvergenceM);
    Check(conv.Weapons.All(w =>
          {
              var d = conv.FireDirection(w);
              var toPoint = crossing - w.Muzzle;
              return Vector3.Cross(d, toPoint).Length() < 1e-2f && Vector3.Dot(d, toPoint) > 0f;
          }), $"both guns' fire lines cross {definition.WeaponConvergenceM} m ahead of the nose");
}

Section("Projectiles");
{
    var target = new HitTarget(1, new Vector3(0, 0, -500), Quaternion.CreateFromYawPitchRoll(0.4f, 0.2f, 0f), new Vector3(1.5f));
    List<ProjectileHit> Run(Vector3 velocity, float lifetime = 3f)
    {
        var sys = new ProjectileSystem(); var hits = new List<ProjectileHit>();
        sys.Spawn(new Projectile { Position = Vector3.Zero, Velocity = velocity, Damage = 10, Lifetime = lifetime, OwnerId = 0 });
        for (int i = 0; i < 400 && sys.Live.Count > 0; i++) sys.Step(dt, new[] { target }, hits);
        return hits;
    }
    var h1 = Run(new Vector3(0, 0, -1400));
    Check(h1.Count == 1 && h1[0].TargetId == 1, "round fired at a rotated box hits it");
    Check(MathF.Abs(MathF.Max(MathF.Abs(h1[0].LocalPoint.X), MathF.Max(MathF.Abs(h1[0].LocalPoint.Y), MathF.Abs(h1[0].LocalPoint.Z))) - 1.5f) < 1e-3f,
          $"hit point lies on the box surface (local {h1[0].LocalPoint})");
    Check(Run(new Vector3(0, 0, -60000)).Count == 1, "1000 m per tick round can't tunnel through a 3 m box");
    Check(Run(new Vector3(0, 0, -1400), lifetime: 0.2f).Count == 0, "round expires after its lifetime (280 m < 500 m)");
    Check(Run(new Vector3(0, 60, -1400)).Count == 0, "miss passes by");
    var own = new ProjectileSystem(); var ownHits = new List<ProjectileHit>();
    own.Spawn(new Projectile { Position = target.Position, Velocity = new Vector3(0, 0, -1400), Damage = 1, Lifetime = 1, OwnerId = 1 });
    own.Step(dt, new[] { target }, ownHits);
    Check(ownHits.Count == 0, "rounds never hit their own ship");
    var r1 = Run(new Vector3(3, -2, -1400)); var r2 = Run(new Vector3(3, -2, -1400));
    Check(r1.SequenceEqual(r2), "deterministic: identical inputs give identical hits");

    // Fire at the lead point of a crossing target: the round must connect.
    var shooterV = new Vector3(0, 0, -50); var targetP = new Vector3(0, 0, -1200); var targetV = new Vector3(120, 30, 0);
    var aim = Gunnery.LeadPoint(Vector3.Zero, shooterV, targetP, targetV, 1400f)!.Value;
    var leadSys = new ProjectileSystem(); var leadHits = new List<ProjectileHit>();
    leadSys.Spawn(new Projectile { Position = Vector3.Zero, Velocity = shooterV + Vector3.Normalize(aim) * 1400f, Damage = 1, Lifetime = 3, OwnerId = 0 });
    var moving = new HitTarget(1, targetP, Quaternion.Identity, new Vector3(1.5f));
    for (int i = 0; i < 180 && leadSys.Live.Count > 0; i++)
    {
        moving = moving with { Position = moving.Position + targetV * dt };
        leadSys.Step(dt, new[] { moving }, leadHits);
    }
    Check(leadHits.Count == 1, "round aimed at the lead point hits a crossing target");
}

Section("Hit routing");
{
    var s = NewShip();
    s.ApplyDamage(s.ShieldCharge);
    Check(s.ApplyHit(new Vector3(-4.5f, -0.3f, 3f), 20f)?.Slot == "radiator_port", "hit on the port wing tip damages the port radiator");
    Check(s.ApplyHit(new Vector3(-3.0f, -0.6f, 0.3f), 20f)?.Slot is "weapon_port" or "hardpoint_port", "hit at the port wing root damages the gun mount");
    Check(s.ApplyHit(new Vector3(0f, 0.5f, 7.9f), 20f)?.Slot == "main_engine", "hit on the engine bell damages the main engine");
    Check(s.ApplyHit(new Vector3(0f, 0f, -7f), 20f)?.Slot == "sensors", "hit on the nose damages the sensors");
    Check(s.ApplyHit(new Vector3(0f, 0f, -20f), 20f)?.Slot == "sensors", "point outside every section routes to the nearest section");
    Check(MathF.Abs(s.HullIntegrity - (definition.Hull.Integrity - 100f)) < 1e-3f, "every routed hit also damages the hull");
    var shielded = NewShip();
    Check(shielded.ApplyHit(new Vector3(0f, 0f, -7f), 20f)?.Health == 1f, "shields still absorb routed hits");
}

Section("Sensors and lock");
{
    var s = NewShip();
    const float smallSignature = 0.6f; // a small, hard-to-see hull
    var drone = new SensorTarget(7, new Vector3(0, 0, -5000), Vector3.Zero, smallSignature);
    var far = new SensorTarget(8, new Vector3(0, 0, -9500), Vector3.Zero, smallSignature);
    var side = new SensorTarget(9, new Vector3(4000, 0, 0), Vector3.Zero, 1f);
    var targets = new[] { drone, far, side };
    s.UpdateSensors(0, Vector3.Zero, -Vector3.UnitZ, targets, dt);
    Check(s.Sensors.Contacts.Select(c => c.Id).OrderBy(i => i).SequenceEqual(new[] { 7, 9 }),
          $"detects within range × signature (small-target range {s.SensorRange * smallSignature:F0} m), not beyond");
    Slot(s, "sensors").SetIntegrity(Slot(s, "sensors").Definition.Integrity * 0.2f); // 40 % efficiency → 6 km × 0.6 = 3.6 km
    s.UpdateSensors(0, Vector3.Zero, -Vector3.UnitZ, targets, dt);
    Check(!s.Sensors.Contacts.Any(c => c.Id == 7), "damaged sensors lose the drone at 5 km");
    Slot(s, "sensors").SetIntegrity(Slot(s, "sensors").Definition.Integrity);
    s.UpdateSensors(0, Vector3.Zero, -Vector3.UnitZ, targets, dt);

    Check(s.BeginLock(Vector3.Zero, -Vector3.UnitZ) && s.Sensors.LockTargetId == 7, "lock picks the contact nearest the nose, ignoring one outside the cone");
    for (int i = 0; i < 60; i++) s.UpdateSensors(0, Vector3.Zero, -Vector3.UnitZ, targets, dt);
    Check(s.Sensors.LockStatus == LockStatus.Locking && MathF.Abs(s.Sensors.LockProgress - 0.5f) < 0.02f, "locking progresses over the 2 s lock time");
    for (int i = 0; i < 61; i++) s.UpdateSensors(0, Vector3.Zero, -Vector3.UnitZ, targets, dt);
    Check(s.Sensors.LockStatus == LockStatus.Locked, "locked after the lock time");
    s.UpdateSensors(0, Vector3.Zero, Vector3.UnitX, targets, dt);
    Check(s.Sensors.LockStatus == LockStatus.Locked, "established lock holds outside the cone");
    s.UpdateSensors(0, Vector3.Zero, -Vector3.UnitZ, new[] { far, side }, dt);
    Check(s.Sensors.LockStatus == LockStatus.None, "lock breaks when the target leaves sensor range");
    s.UpdateSensors(0, Vector3.Zero, -Vector3.UnitZ, targets, dt);
    s.BeginLock(Vector3.Zero, -Vector3.UnitZ);
    s.UpdateSensors(0, Vector3.Zero, Vector3.UnitX, targets, dt);
    Check(s.Sensors.LockStatus == LockStatus.None, "lock attempt breaks if the target leaves the cone before locking");
    Check(!s.BeginLock(Vector3.Zero, Vector3.UnitY), "no lock without a contact in the cone");
}

Section("Save / load v1");
{
    var dir = Path.Combine(Path.GetTempPath(), "bytenova-tests-" + Guid.NewGuid().ToString("N"));
    var path = Path.Combine(dir, "ship.json");
    try
    {
        var s = NewShip(); var b = new Body();
        Fly(s, b, forward, false, 20f);
        s.ApplyHit(new Vector3(-4.5f, -0.3f, 3f), 600f);
        s.TryFire(s.Weapons[1]);
        s.PowerMode = PowerMode.Shields;
        Fly(s, b, idle, true, 0.05f);
        var json = ShipSave.Serialize(s);
        var r = ShipSave.Deserialize(json, definition, catalog);
        Check(r.HullIntegrity == s.HullIntegrity && r.ShieldCharge == s.ShieldCharge && r.CapacitorCharge == s.CapacitorCharge
              && r.Propellant == s.Propellant && r.Thermal.Temperature == s.Thermal.Temperature && r.PowerMode == PowerMode.Shields,
          "round trip keeps hull, shields, capacitor, propellant, heat, power mode");
        Check(ShipSave.Deserialize(System.Text.RegularExpressions.Regex.Replace(json, @"\s*""powerMode"": \d+,|\s*""powerOrder"": \[[^\]]*\],", ""), definition, catalog).PowerMode == PowerMode.Balanced,
              "older save without a power mode loads as Balanced");
        s.PrioritisePower(PowerTier.Systems);
        var customJson = ShipSave.Serialize(s);
        Check(ShipSave.Deserialize(customJson, definition, catalog).PowerOrder.SequenceEqual(s.PowerOrder.ToArray()), "round trip keeps a custom power order");
        Check(ShipSave.Deserialize(System.Text.RegularExpressions.Regex.Replace(json, @"\s*""powerOrder"": \[[^\]]*\],", ""), definition, catalog).PowerMode == PowerMode.Shields,
              "older save without a power order loads its preset");
        Check(Throws(() => ShipSave.Deserialize(System.Text.RegularExpressions.Regex.Replace(customJson, @"""powerOrder"": \[[^\]]*\]", "\"powerOrder\": [1, 0, 2, 3]"), definition, catalog)),
              "a save with an invalid power order is rejected");
        Check(r.Components.Zip(s.Components).All(p => p.First.Slot == p.Second.Slot && p.First.Integrity == p.Second.Integrity), "round trip keeps every component's integrity");
        Check(r.Weapons.Zip(s.Weapons).All(p => p.First.Ammo == p.Second.Ammo && p.First.Cooldown == p.Second.Cooldown), "round trip keeps weapon ammo and cooldown");
        Check(ShipSave.Serialize(r) == json, "re-serialising a loaded save gives identical JSON");

        ShipSave.WriteAtomic(path, json);
        var damaged = NewShip(); damaged.ApplyDamage(1e5f);
        ShipSave.WriteAtomic(path, ShipSave.Serialize(damaged));
        Check(File.Exists(path + ".bak") && !File.Exists(path + ".tmp"), "second write keeps the previous save as .bak and leaves no temp file");
        Check(ShipSave.Load(path, definition, catalog).Destroyed, "load reads the newest save");
        File.WriteAllText(path, "{ corrupted");
        Check(ShipSave.Load(path, definition, catalog).HullIntegrity == s.HullIntegrity, "corrupted save falls back to the backup");
        File.WriteAllText(path, json.Replace("\"components\": [", "\"components\": null, \"ignored\": ["));
        Check(ShipSave.Load(path, definition, catalog).HullIntegrity == s.HullIntegrity, "a save with a null component list falls back to the backup");
        Check(Throws(() => ShipSave.Deserialize(json.Replace($"\"version\": {ShipSave.CurrentVersion}", "\"version\": 99"), definition, catalog)), "unknown save version rejected");
        var otherModel = ShipDefinition.FromJson(File.ReadAllText(Path.Combine(root, "Data/Ships/kestrel_mk1.json")), "k.json");
        otherModel.Id = "some_other_ship";
        Check(Throws(() => ShipSave.Deserialize(json, otherModel, catalog)), "save for a different ship model rejected");
        Check(Throws(() => ShipSave.Deserialize(json.Replace("\"slot\": \"cargo\"", "\"slot\": \"nope\""), definition, catalog)), "save with an unknown slot rejected");
        Check(Throws(() => ShipSave.Deserialize(json.Replace($"\"propellant\": {s.Propellant.ToString(System.Globalization.CultureInfo.InvariantCulture)}", "\"propellant\": \"NaN\""), definition, catalog)),
              "save with non-numeric values rejected");
    }
    finally { if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true); }
}

Section("Save / load v2");
{
    var dir = Path.Combine(Path.GetTempPath(), "bytenova-tests-v2-" + Guid.NewGuid().ToString("N"));
    try
    {
        var s = NewShip(); var b = new Body();
        Fly(s, b, forward, false, 20f);
        s.Position = new Vector3(1.6e11f, 0f, 2.2e7f);
        s.Rotation = Quaternion.CreateFromYawPitchRoll(0.1f, 0.2f, 0.3f);
        s.LinearVelocity = new Vector3(100f, 0f, -50f);
        s.AngularVelocity = new Vector3(0f, 0.01f, 0f);

        var json = ShipSave.Serialize(s);
        var r = ShipSave.Deserialize(json, definition, catalog);
        Check(r.Position == s.Position && r.Rotation == s.Rotation && r.LinearVelocity == s.LinearVelocity && r.AngularVelocity == s.AngularVelocity,
              "v2 round trip keeps pose and velocity");
        Check(ShipSave.Serialize(r) == json, "v2 re-serialising a loaded save gives identical JSON");

        // v1 save without pose/velocity loads defaults
        var v1Json = System.Text.RegularExpressions.Regex.Replace(json, @",\s*""(position|rotation|linearVelocity|angularVelocity)"":\s*\[[^\]]*\]", "")
                                                .Replace($"\"version\": {ShipSave.CurrentVersion}", "\"version\": 1");
        var v1Loaded = ShipSave.Deserialize(v1Json, definition, catalog);
        Check(v1Loaded.Position == Vector3.Zero && v1Loaded.Rotation == Quaternion.Identity
              && v1Loaded.LinearVelocity == Vector3.Zero && v1Loaded.AngularVelocity == Vector3.Zero,
              "v1 save without pose/velocity loads defaults");

        // Invalid array lengths are rejected
        Check(Throws(() => ShipSave.Deserialize(System.Text.RegularExpressions.Regex.Replace(json, "\"position\":\\s*\\[[^\\]]*\\]", "\"position\": [1, 2]"), definition, catalog)),
              "position with wrong length rejected");
        Check(Throws(() => ShipSave.Deserialize(System.Text.RegularExpressions.Regex.Replace(json, "\"rotation\":\\s*\\[[^\\]]*\\]", "\"rotation\": [1, 2, 3]"), definition, catalog)),
              "rotation with wrong length rejected");
        Check(ShipSave.Deserialize(json.Replace("\"position\": [", "\"position\": null, \"ignored\": ["), definition, catalog).Position == Vector3.Zero,
              "a null pose array loads as the default");
        Check(Throws(() => ShipSave.Deserialize(json.Replace("\"weapons\": [", "\"weapons\": null, \"ignored\": ["), definition, catalog)),
              "a null weapon list is rejected cleanly");
        Check(Throws(() => ShipSave.Deserialize(json.Replace("\"breaches\": [", "\"breaches\": null, \"ignored\": ["), definition, catalog)),
              "a null breach list is rejected cleanly");
    }
    finally { if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true); }
}

Section("Ship events");
{
    List<ShipEvent> Drain(ShipState ship) { var list = new List<ShipEvent>(); ship.Events.DrainTo(list); return list; }
    var nose = new Vector3(0f, 0f, -7f);

    var s = NewShip(); Drain(s);
    s.ApplyHit(nose, 50f, sourceId: 3);
    var e1 = Drain(s);
    Check(e1.Count == 1 && e1[0] is { Kind: ShipEventKind.ShieldHit, Amount: 50f, SourceId: 3 } && e1[0].LocalPoint == nose,
          "absorbed hit raises one ShieldHit with amount, impact point and attacker");
    Check(Drain(s).Count == 0, "draining clears the buffer");

    s.ApplyHit(nose, s.ShieldCharge + 40f, sourceId: 3);
    var e2 = Drain(s).Select(e => e.Kind).ToList();
    Check(e2.SequenceEqual(new[] { ShipEventKind.ShieldHit, ShipEventKind.ShieldsDown, ShipEventKind.HullHit }),
          $"shield-breaking hit: ShieldHit, ShieldsDown, HullHit ({string.Join(", ", e2)})");
    s.ApplyHit(nose, 10f, sourceId: 3);
    var e3 = Drain(s);
    Check(e3.Count == 1 && e3[0] is { Kind: ShipEventKind.HullHit, Amount: 10f, Slot: "sensors", SourceId: 3 },
          "unshielded hit raises HullHit naming the component hit");

    s.ApplyHit(nose, 1e9f, sourceId: 3);
    s.ApplyHit(nose, 50f, sourceId: 3);
    var e4 = Drain(s);
    Check(e4.Count(e => e.Kind == ShipEventKind.Destroyed) == 1 && e4.Last().Kind == ShipEventKind.Destroyed,
          "killing hit raises Destroyed exactly once; hits on a wreck raise nothing");

    var f = NewShip(); Drain(f);
    f.TryFire(f.Weapons[0]);
    var e5 = Drain(f);
    Check(e5.Count == 1 && e5[0].Kind == ShipEventKind.WeaponFired && e5[0].Slot == "weapon_port" && e5[0].LocalPoint == f.Weapons[0].Muzzle,
          "firing raises WeaponFired with slot and muzzle");

    var l = NewShip(); Drain(l);
    var drone = new[] { new SensorTarget(7, new Vector3(0, 0, -2000), Vector3.Zero, 1f) };
    l.UpdateSensors(0, Vector3.Zero, -Vector3.UnitZ, drone, dt);
    l.BeginLock(Vector3.Zero, -Vector3.UnitZ);
    for (int i = 0; i < 130; i++) l.UpdateSensors(0, Vector3.Zero, -Vector3.UnitZ, drone, dt);
    l.UpdateSensors(0, Vector3.Zero, -Vector3.UnitZ, Array.Empty<SensorTarget>(), dt);
    var e6 = Drain(l).Select(e => (e.Kind, e.TargetId)).ToList();
    Check(e6.SequenceEqual(new[] { (ShipEventKind.LockStarted, 7), (ShipEventKind.LockAcquired, 7), (ShipEventKind.LockLost, 7) }),
          "lock raises LockStarted, LockAcquired, LockLost with the target id");

    var b = NewShip(); var bb = new Body(); Drain(b);
    Fly(b, bb, forward, false, 0.5f);
    Check(!b.Brownout && !Drain(b).Any(e => e.Kind == ShipEventKind.BrownoutStarted), "healthy reactor: no brownout events");
    Slot(b, "reactor").SetIntegrity(Slot(b, "reactor").Definition.Integrity * 0.3f);
    Fly(b, bb, forward, false, 0.5f);
    Check(b.Brownout && Drain(b).Count(e => e.Kind == ShipEventKind.BrownoutStarted) == 1, "reactor damage under burn raises BrownoutStarted once");
    Slot(b, "reactor").Repair(1e9f);
    Fly(b, bb, forward, false, 0.5f);
    Check(!b.Brownout && Drain(b).Count(e => e.Kind == ShipEventKind.BrownoutEnded) == 1, "repaired reactor raises BrownoutEnded once");

    var flood = NewShip();
    for (int i = 0; i < 1000; i++) { flood.Weapons[0].Cooldown = 0; flood.TryFire(flood.Weapons[0]); }
    Check(flood.Events.Pending.Count <= ShipEventLog.Capacity, $"undrained event buffer stays bounded ({flood.Events.Pending.Count})");
}

Section("Short-range convergence");
{
    // Locked target 120 m dead ahead: fixed 500 m convergence straddles a 3 m box; converging at target range hits it.
    var s = NewShip();
    var box = new HitTarget(1, new Vector3(0, 0, -120), Quaternion.Identity, new Vector3(1.5f));
    int Hits(float? convergence)
    {
        var sys = new ProjectileSystem(); var hits = new List<ProjectileHit>();
        foreach (var w in s.Weapons.Where(w => w.Group == 1)) // the two wing guns; the nose cannon sits on the centreline
            sys.Spawn(new Projectile { Position = w.Muzzle, Velocity = s.FireDirection(w, convergence) * w.Definition.MuzzleVelocityMps, Damage = 1, Lifetime = 1, OwnerId = 0 });
        for (int i = 0; i < 60; i++) sys.Step(dt, new[] { box }, hits);
        return hits.Count;
    }
    Check(Hits(null) == 0, "default 500 m convergence misses a small target at 120 m (both guns straddle it)");
    Check(Hits(120f) == 2, "converging at the locked range puts both guns on target");
    Check(s.FireDirection(s.Weapons[0], 5f) == s.FireDirection(s.Weapons[0], ShipState.MinConvergenceM), $"convergence clamps to {ShipState.MinConvergenceM} m minimum");
    Check(s.FireDirection(s.Weapons[0], float.NaN) == s.FireDirection(s.Weapons[0]), "non-finite convergence falls back to the default");
}

Section("AI pilot");
{
    var me = Vector3.Zero; var still = Vector3.Zero; var level = Quaternion.Identity; // nose along -Z
    Contact At(Vector3 p) => new(1, p, Vector3.Zero, p.Length());
    var pilot = new CombatPilot();

    var right = pilot.Decide(level, me, still, At(new Vector3(500, 0, -500)), LockStatus.Locked, 1400f, dt);
    Check(right.Command.Rotation.Y < 0f && !right.Fire, "target to the right: yaws right, holds fire while off-axis");
    var above = pilot.Decide(level, me, still, At(new Vector3(0, 400, -600)), LockStatus.Locked, 1400f, dt);
    Check(above.Command.Rotation.X > 0f, "target above: pitches up");
    var astern = pilot.Decide(level, me, still, At(new Vector3(0, 0, 800)), LockStatus.Locked, 1400f, dt);
    Check(astern.Command.Rotation.X == 1f, "target dead astern: commits to a full-rate turn");

    var ahead = pilot.Decide(level, me, still, At(new Vector3(0, 0, -600)), LockStatus.Locked, 1400f, dt);
    Check(ahead.Fire && !ahead.RequestLock, "locked target dead ahead in range: fires");
    var unlocked = pilot.Decide(level, me, still, At(new Vector3(0, 0, -600)), LockStatus.None, 1400f, dt);
    Check(!unlocked.Fire && unlocked.RequestLock, "no lock: asks for one and holds fire (same lock rules as the player)");
    Check(!pilot.Decide(level, me, still, At(new Vector3(0, 0, -4000)), LockStatus.Locked, 1400f, dt).Fire, "out of gun range: holds fire");

    Check(pilot.Decide(level, me, still, At(new Vector3(0, 0, -3000)), LockStatus.Locked, 1400f, dt).Command.Translation.Z == -1f, "far target: closes at full forward");
    Check(pilot.Decide(level, me, still, At(new Vector3(0, 0, -100)), LockStatus.Locked, 1400f, dt).Command.Translation.Z > 0f, "too close: backs off");
    var patrol = pilot.Decide(level, me, still, null, LockStatus.None, 1400f, dt);
    Check(!patrol.Fire && !patrol.RequestLock, "no contact: patrols without firing");

    var turned = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 2f); // nose now along -X
    Check(pilot.Decide(turned, me, still, At(new Vector3(-600, 0, 0)), LockStatus.Locked, 1400f, dt).Fire,
          "aim is computed in the ship's own frame (rotated ship, target on its nose)");

    var p1 = new CombatPilot(); var p2 = new CombatPilot();
    bool same = true;
    for (int i = 0; i < 300; i++)
        same &= p1.Decide(level, me, still, At(new Vector3(50, 20, -700)), LockStatus.Locked, 1400f, dt)
             == p2.Decide(level, me, still, At(new Vector3(50, 20, -700)), LockStatus.Locked, 1400f, dt);
    Check(same, "deterministic: identical inputs give identical decisions");

    var wobbly = new CombatPilot();
    float maxCmd = 0f;
    for (int i = 0; i < 600; i++)
    {
        var d = wobbly.Decide(level, me, still, At(new Vector3(0, 0, -600)), LockStatus.Locked, 1400f, dt);
        maxCmd = MathF.Max(maxCmd, MathF.Max(MathF.Abs(d.Command.Rotation.X), MathF.Abs(d.Command.Rotation.Y)));
    }
    float bound = wobbly.TurnGain * MathF.Sin(wobbly.AimWobbleDeg * 1.5f * MathF.PI / 180f);
    Check(maxCmd > 0f && maxCmd <= bound, $"aim wanders around a centred target but stays within the skill bound ({maxCmd:F3} ≤ {bound:F3})");
    Check(new CombatPilot { AimWobbleDeg = 0f }.Decide(level, me, still, At(new Vector3(0, 0, -600)), LockStatus.Locked, 1400f, dt).Command.Rotation == Vector3.Zero,
          "zero wobble: perfectly centred target needs no correction");

    // Closed loop: an AI-flown Kestrel (same data as the player's) turns onto a target off its beam and gets a firing solution.
    var ai = NewShip(); var body = new Body(); var orientation = Quaternion.Identity; var pos = Vector3.Zero;
    var aiPilot = new CombatPilot();
    var targetPos = new Vector3(700, 0, -300);
    bool firedOnTarget = false;
    for (int i = 0; i < 600 && !firedOnTarget; i++)
    {
        var d = aiPilot.Decide(orientation, pos, Vector3.Transform(body.V, orientation), At(targetPos - pos) with { Position = targetPos, Distance = Vector3.Distance(targetPos, pos) },
                               LockStatus.Locked, 1400f, dt);
        var o = ai.Step(d.Command, true, body.V, body.W, dt);
        body.V += o.Force / ai.Mass * dt;
        body.W += o.Torque / ai.Definition.InertiaFor(ai.Mass) * dt;
        pos += Vector3.Transform(body.V, orientation) * dt;
        var w = body.W.Length();
        if (w > 1e-6f) orientation = Quaternion.Normalize(orientation * Quaternion.CreateFromAxisAngle(body.W / w, w * dt));
        firedOnTarget = d.Fire;
    }
    Check(firedOnTarget, "closed loop: AI Kestrel under its own flight model swings onto a target 67° off the nose and fires");
}

Section("Collisions and asteroids");
{
    float mass = definition.Hull.StructureMassKg; // any positive mass
    var kestrel = NewShip();
    Check(ImpactDamage.FromDeltaV(kestrel.Mass, 2.9f) == 0f && ImpactDamage.FromDeltaV(kestrel.Mass, ImpactDamage.SafeDeltaV) == 0f,
          "bumps at or below 3 m/s are free");
    float d10 = ImpactDamage.FromDeltaV(kestrel.Mass, 10f), d50 = ImpactDamage.FromDeltaV(kestrel.Mass, 50f);
    Check(MathF.Abs(d10 - 59.15f * kestrel.Mass / 26000f) < 0.5f && d50 > d10, $"damage grows with impact energy (10 m/s: {d10:F0} HP, 50 m/s: {d50:F0} HP)");
    Check(ImpactDamage.FromDeltaV(kestrel.Mass, 100f) > kestrel.ShieldCharge + kestrel.HullIntegrity, "ramming a rock at 100 m/s destroys a Kestrel through full shields");
    Check(ImpactDamage.FromDeltaV(mass, float.NaN) == 0f && ImpactDamage.FromDeltaV(0f, 50f) == 0f && ImpactDamage.FromDeltaV(mass, -20f) == 0f,
          "non-finite, zero-mass or negative inputs do no damage");

    var rock = new Obstacle(new Vector3(0, 0, -300), 20f);
    var shipBehind = new HitTarget(1, new Vector3(0, 0, -500), Quaternion.Identity, new Vector3(5f));
    var sys = new ProjectileSystem(); var hits = new List<ProjectileHit>(); var rockHits = new List<Vector3>();
    sys.Spawn(new Projectile { Position = Vector3.Zero, Velocity = new Vector3(0, 0, -1400), Damage = 1, Lifetime = 3, OwnerId = 0 });
    for (int i = 0; i < 60 && sys.Live.Count > 0; i++) sys.Step(dt, new[] { shipBehind }, hits, new[] { rock }, rockHits);
    Check(hits.Count == 0 && rockHits.Count == 1 && MathF.Abs(rockHits[0].Z + 280f) < 0.5f,
          $"a rock in the line of fire stops the round at its surface and shields the ship behind it (impact z={rockHits.FirstOrDefault().Z:F1})");

    var clear = new ProjectileSystem(); var clearHits = new List<ProjectileHit>();
    clear.Spawn(new Projectile { Position = Vector3.Zero, Velocity = new Vector3(0, 0, -1400), Damage = 1, Lifetime = 3, OwnerId = 0 });
    for (int i = 0; i < 60 && clear.Live.Count > 0; i++) clear.Step(dt, new[] { shipBehind }, clearHits, new[] { rock with { Center = new Vector3(100, 0, -300) } });
    Check(clearHits.Count == 1, "a rock off the line of fire doesn't block the shot");

    Check(ProjectileSystem.SegmentHitsSphere(new Vector3(0, 0, 100), new Vector3(0, 0, -100), new Obstacle(Vector3.Zero, 0.5f), out _),
          "a 200 m step can't tunnel through a 1 m rock");
    Check(!ProjectileSystem.SegmentHitsSphere(new Vector3(0, 0, -30), new Vector3(0, 0, -60), new Obstacle(Vector3.Zero, 10f), out _),
          "a round moving away from a rock doesn't hit it");
}

Section("Power modes");
{
    // Reactor at 30 % health = 1.2 MW against a full burn (~1.2 MW), recharging shields (0.4 MW) and capacitor (0.2 MW).
    ShipState Starved(PowerMode mode)
    {
        var s = NewShip(); var b = new Body();
        s.PowerMode = mode;
        s.ApplyDamage(s.ShieldCharge);
        foreach (var w in s.Weapons) while (s.TryFire(w)) w.Cooldown = 0;
        Slot(s, "reactor").SetIntegrity(Slot(s, "reactor").Definition.Integrity * 0.3f);
        Fly(s, b, forward, false, 0.5f);
        return s;
    }
    var balanced = Starved(PowerMode.Balanced);
    var shields = Starved(PowerMode.Shields);
    var weapons = Starved(PowerMode.Weapons);
    Check(balanced.Power.TierSatisfaction(PowerTier.Propulsion) == 1f && balanced.Power.TierSatisfaction(PowerTier.Systems) == 0f,
          "balanced: engines served first, weapons starved");
    Check(shields.Power.TierSatisfaction(PowerTier.Shields) == 1f && shields.Limits.Forward < balanced.Limits.Forward,
          $"shields mode: shields fully powered, thrust throttled ({shields.Limits.Forward / 1e3:F0} vs {balanced.Limits.Forward / 1e3:F0} kN)");
    Check(weapons.Power.TierSatisfaction(PowerTier.Systems) == 1f && weapons.CapacitorCharge > balanced.CapacitorCharge && weapons.SensorRange > 0f,
          "weapons mode: capacitor charges and sensors stay up");
    Check(weapons.Power.TierSatisfaction(PowerTier.Shields) < balanced.Power.TierSatisfaction(PowerTier.Shields) + 1e-6f,
          "weapons mode: shields get what's left");
    foreach (var mode in Enum.GetValues<PowerMode>())
        Check(PowerBus.ServeOrder(mode)[0] == PowerTier.Essential && PowerBus.ServeOrder(mode).ToArray().Distinct().Count() == PowerBus.TierCount,
              $"{mode}: essential first, every tier served exactly once");
    var healthy = NewShip(); var hb = new Body(); healthy.PowerMode = PowerMode.Weapons;
    Fly(healthy, hb, forward, false, 1f);
    Check(healthy.Limits.Forward == 750000f, "with enough power the mode changes nothing");

    // Pilot-set order (TD-068): any order of the three, Essential always first.
    var order = NewShip();
    order.PrioritisePower(PowerTier.Systems);
    order.PrioritisePower(PowerTier.Shields);
    Check(order.PowerOrder.SequenceEqual(new[] { PowerTier.Essential, PowerTier.Shields, PowerTier.Systems, PowerTier.Propulsion }) && order.PowerMode == null,
          "moving tiers to the top builds a custom order (no preset matches)");
    order.PrioritisePower(PowerTier.Essential); order.PrioritisePower(PowerTier.Shields);
    Check(order.PowerOrder[0] == PowerTier.Essential && order.PowerOrder[1] == PowerTier.Shields, "Essential can't be moved; the top tier stays put");
    var custom = Starved(PowerMode.Balanced);
    custom.SetPowerOrder(new[] { PowerTier.Essential, PowerTier.Shields, PowerTier.Systems, PowerTier.Propulsion });
    Fly(custom, new Body(), forward, false, 0.5f);
    Check(custom.Power.TierSatisfaction(PowerTier.Shields) == 1f && custom.Power.TierSatisfaction(PowerTier.Systems) == 1f
          && custom.Limits.Forward < shields.Limits.Forward,
          $"custom order shields > systems > engines: engines throttle to what's left ({custom.Limits.Forward / 1e3:F0} kN vs {shields.Limits.Forward / 1e3:F0} in shields mode)");
    custom.PowerMode = PowerMode.Weapons;
    Check(custom.PowerOrder.SequenceEqual(PowerBus.ServeOrder(PowerMode.Weapons).ToArray()) && custom.PowerMode == PowerMode.Weapons, "a preset key sets its order");
    Check(Throws(() => custom.SetPowerOrder(new[] { PowerTier.Shields, PowerTier.Essential, PowerTier.Systems, PowerTier.Propulsion }))
          && Throws(() => custom.SetPowerOrder(new[] { PowerTier.Essential, PowerTier.Shields, PowerTier.Shields, PowerTier.Propulsion }))
          && Throws(() => custom.SetPowerOrder(new[] { PowerTier.Essential, PowerTier.Shields })),
          "orders without Essential first, with repeats or missing tiers are rejected");
}

Section("Factions and target choice");
{
    Contact C(int id, float distance) => new(id, new Vector3(0, 0, -distance), Vector3.Zero, distance);
    var contacts = new[] { C(1, 300), C(2, 800), C(3, 500) };
    bool Hostile(int id) => id != 1; // 1 is a wingman
    Check(CombatPilot.PickTarget(contacts, null, Hostile)?.Id == 3, "picks the nearest hostile, skipping a closer friendly");
    Check(CombatPilot.PickTarget(contacts, C(2, 800), Hostile)?.Id == 2, "keeps a locked hostile even if another is closer");
    Check(CombatPilot.PickTarget(contacts, C(1, 300), Hostile)?.Id == 3, "drops a lock on a friendly");
    Check(CombatPilot.PickTarget(contacts, null, _ => false) == null, "no hostiles: no target");

    var s = NewShip();
    var picture = new[] { new SensorTarget(1, new Vector3(0, 0, -300), Vector3.Zero, 1f), new SensorTarget(3, new Vector3(30, 0, -900), Vector3.Zero, 1f) };
    s.UpdateSensors(0, Vector3.Zero, -Vector3.UnitZ, picture, dt);
    Check(s.BeginLock(Vector3.Zero, -Vector3.UnitZ, Hostile) && s.Sensors.LockTargetId == 3, "hostile-only lock skips the friendly dead ahead");
    s.Sensors.ClearLock();
    Check(s.BeginLock(Vector3.Zero, -Vector3.UnitZ) && s.Sensors.LockTargetId == 1, "unfiltered lock (player) takes the contact nearest the nose");
}


Section("Energy weapons and weapon groups");
{
    var s = NewShip();
    var plasma = s.Weapons.Single(w => !w.Definition.UsesAmmo);
    Check(plasma.Group == 2 && s.Weapons.Count(w => w.Group == 1) == 2, "Kestrel: two guns in group 1, plasma cannon in group 2");
    float before = s.CapacitorCharge;
    Check(s.TryFire(plasma) && plasma.Ammo == 0 && MathF.Abs(s.CapacitorCharge - (before - plasma.Definition.EnergyPerShotJ)) < 1f,
          "energy weapon fires with no ammunition, paying the shot from the capacitor");
    int shots = 1;
    for (int i = 0; i < 100; i++) { plasma.Cooldown = 0; if (s.TryFire(plasma)) shots++; }
    Check(shots == (int)(s.CapacitorCapacity / plasma.Definition.EnergyPerShotJ) && s.CapacitorCharge < plasma.Definition.EnergyPerShotJ,
          $"a full capacitor holds {shots} plasma shots, then the cannon waits for charge");
    var b = new Body();
    for (int i = 0; i < 120; i++) Fly(s, b, idle, true, dt);
    plasma.Cooldown = 0;
    Check(s.TryFire(plasma), "capacitor recharge lets the plasma cannon fire again");

    var g = NewShip();
    var gun = g.Weapons.First(w => w.Group == 1);
    var bolt = g.Weapons.First(w => w.Group == 2);
    g.WeaponGroup = 2;
    Check(!g.TryFire(gun) && g.TryFire(bolt), "group 2 selected: guns hold fire, plasma fires");
    g.WeaponGroup = 1; bolt.Cooldown = 0;
    Check(g.TryFire(gun) && !g.TryFire(bolt), "group 1 selected: guns fire, plasma holds");
    g.CycleWeaponGroup(); Check(g.WeaponGroup == 2, "cycle 1 → 2");
    g.CycleWeaponGroup(); Check(g.WeaponGroup == 0, "cycle 2 → all");
    Check(g.AimMuzzleVelocity == bolt.Definition.MuzzleVelocityMps, "all selected: lead with the slowest round (plasma)");
    g.WeaponGroup = 1;
    Check(g.AimMuzzleVelocity == gun.Definition.MuzzleVelocityMps, "guns selected: lead with the gun muzzle velocity");
    foreach (var w in g.Weapons.Where(w => w.Group == 1)) w.Ammo = 0;
    Check(g.AimMuzzleVelocity is null, "guns dry: nothing selected can fire, no lead speed");

    var bad = """
    [{"type":"weapon","id":"e","massKg":1,"integrity":1,"size":1,"muzzleVelocityMps":1,"fireIntervalS":1,"damage":1,"ammoCapacity":0,"energyPerShotJ":0,"projectileLifetimeS":1}]
    """;
    Check(Throws(() => new ComponentCatalog().AddJson(bad, "e.json")), "energy weapon with no shot energy rejected (it would fire for free)");
    var badGroup = ShipDefinition.FromJson(File.ReadAllText(Path.Combine(root, "Data/Ships/kestrel_mk1.json")), "k.json");
    badGroup.Components.First(m => m.Slot == "weapon_nose").Group = 3;
    Check(Throws(() => new ShipState(badGroup, catalog)), "weapon group outside 1–2 rejected");

    var save = NewShip();
    save.Weapons.Single(w => !w.Definition.UsesAmmo).Cooldown = 0.2f;
    var loaded = ShipSave.Deserialize(ShipSave.Serialize(save), definition, catalog);
    Check(loaded.Weapons.Single(w => !w.Definition.UsesAmmo).Ammo == 0, "save round-trip keeps the plasma cannon ammo-free");
}


Section("Missiles and countermeasures");
{
    var spec = (MissileRackDefinition)catalog.Get("hw_mr4_missile_rack");
    List<Detonation> Run(MissileSystem sys, Func<float, MissileTrack> target, float seconds, Obstacle[]? rocks = null)
    {
        var det = new List<Detonation>();
        for (float time = 0; time < seconds && det.Count == 0; time += dt)
            sys.Step(dt, new[] { target(time) }, det, rocks ?? Array.Empty<Obstacle>());
        return det;
    }
    var still = new MissileSystem();
    still.Launch(Vector3.Zero, Vector3.Zero, -Vector3.UnitZ, 0, 1, spec);
    var d1 = Run(still, _ => new MissileTrack(1, new Vector3(0, 0, -2000), Vector3.Zero), 10f);
    Check(d1.Count == 1 && d1[0].TargetId == 1 && d1[0].Damage == spec.Damage && Vector3.Distance(d1[0].Position, new Vector3(0, 0, -2000)) <= spec.ProximityFuseM + 1e-3f,
          "missile flies 2 km and detonates within its fuse radius of a still target");

    var crossing = new MissileSystem();
    crossing.Launch(Vector3.Zero, Vector3.Zero, -Vector3.UnitZ, 0, 1, spec);
    var start = new Vector3(0, 0, -2500); var vel = new Vector3(150, 0, 0);
    var d2 = Run(crossing, time => new MissileTrack(1, start + vel * time, vel), 14f);
    Check(d2.Count == 1 && d2[0].TargetId == 1, "proportional navigation hits a target crossing at 150 m/s");

    var headOn = new MissileSystem();
    headOn.Launch(Vector3.Zero, new Vector3(0, 0, -1500), -Vector3.UnitZ, 0, 1, spec);
    var hv = new Vector3(0, 0, 1500); var hs = new Vector3(0, 0, -3000);
    var d3 = Run(headOn, time => new MissileTrack(1, hs + hv * time, hv), 5f);
    Check(d3.Count == 1 && d3[0].TargetId == 1, "3 km/s head-on closure (50 m per tick) still trips the 8 m fuse (swept test)");

    var blind = new MissileSystem();
    blind.Launch(Vector3.Zero, Vector3.Zero, -Vector3.UnitZ, 0, 1, spec);
    var d4 = Run(blind, _ => new MissileTrack(1, new Vector3(0, 0, 2000), Vector3.Zero), 20f);
    Check(d4.Count == 1 && d4[0].TargetId == -1 && d4[0].Damage == 0f, "target behind the seeker: missile goes dumb and self-destructs harmlessly");
    Check(blind.Live.Count == 0, "spent missiles are removed");

    var rock = new MissileSystem();
    rock.Launch(Vector3.Zero, Vector3.Zero, -Vector3.UnitZ, 0, 1, spec);
    var d5 = Run(rock, _ => new MissileTrack(1, new Vector3(0, 0, -2000), Vector3.Zero), 10f, new[] { new Obstacle(new Vector3(0, 0, -1000), 50f) });
    Check(d5.Count == 1 && d5[0].TargetId == -1 && MathF.Abs(d5[0].Position.Z + 950f) < 5f, "an asteroid in the way stops the missile at its surface");

    MissileSystem Decoyed(float effectiveness, int seed = 1)
    {
        var sys = new MissileSystem(seed);
        sys.Launch(Vector3.Zero, Vector3.Zero, -Vector3.UnitZ, 0, 1, spec);
        sys.DeployDecoy(1, new Vector3(30, 0, -2000), new Vector3(0, -10, 25), 5f, effectiveness);
        return sys;
    }
    var fooled = Decoyed(1f);
    Check(fooled.Incoming(1, new Vector3(0, 0, -2000)).Count == 0, "a seduced missile no longer counts as incoming");
    var d6 = Run(fooled, _ => new MissileTrack(1, new Vector3(0, 0, -2000), Vector3.Zero), 15f);
    Check(d6.Count == 1 && d6[0].TargetId == -1 && d6[0].Damage == 0f, "decoy (effectiveness 1) draws the missile off: harmless detonation");
    var d7 = Run(Decoyed(0f), _ => new MissileTrack(1, new Vector3(0, 0, -2000), Vector3.Zero), 15f);
    Check(d7.Count == 1 && d7[0].TargetId == 1, "decoy with effectiveness 0 never fools the seeker");
    var many = new MissileSystem(seed: 3);
    for (int i = 0; i < 200; i++) many.Launch(new Vector3(i, 0, 0), Vector3.Zero, -Vector3.UnitZ, 0, 1, spec);
    many.DeployDecoy(1, new Vector3(0, 0, -2000), Vector3.Zero, 5f, 0.55f);
    int seduced = 200 - many.Incoming(1, Vector3.Zero).Count;
    Check(seduced is > 85 and < 135, $"55 % effective decoy seduces about that share of missiles ({seduced}/200)");
    var again = new MissileSystem(seed: 3);
    for (int i = 0; i < 200; i++) again.Launch(new Vector3(i, 0, 0), Vector3.Zero, -Vector3.UnitZ, 0, 1, spec);
    again.DeployDecoy(1, new Vector3(0, 0, -2000), Vector3.Zero, 5f, 0.55f);
    Check(again.Incoming(1, Vector3.Zero).Count == 200 - seduced, "decoy seduction is deterministic for a given seed");
    var idle0 = new MissileSystem(); idle0.Launch(Vector3.Zero, Vector3.Zero, -Vector3.UnitZ, 0, 1, spec);
    idle0.Step(float.NaN, new[] { new MissileTrack(1, Vector3.Zero, Vector3.Zero) }, new List<Detonation>());
    Check(idle0.Live[0].Position == Vector3.Zero && idle0.Live[0].Age == 0f, "NaN tick leaves missiles untouched");

    // Ship side: launching needs a lock and range; racks and dispensers count down, reload, and respect damage.
    var s = NewShip();
    Check(s.TryLaunchMissile() is null, "no missile without a lock");
    var near = new[] { new SensorTarget(5, new Vector3(0, 0, -3000), Vector3.Zero, 1f) };
    s.UpdateSensors(0, Vector3.Zero, -Vector3.UnitZ, near, dt);
    s.BeginLock(Vector3.Zero, -Vector3.UnitZ);
    for (int i = 0; i < 200 && s.Sensors.LockStatus != LockStatus.Locked; i++) s.UpdateSensors(0, Vector3.Zero, -Vector3.UnitZ, near, dt);
    s.Events.DrainTo(new List<ShipEvent>());
    var rack = s.TryLaunchMissile();
    var evs = new List<ShipEvent>(); s.Events.DrainTo(evs);
    Check(rack != null && rack.Missiles == spec.Missiles - 1 && evs.Any(e => e.Kind == ShipEventKind.MissileLaunched && e.TargetId == 5),
          "locked at 3 km: missile launches, rack counts down, launch event names the target");
    Check(s.TryLaunchMissile() is null, "rack reload time between launches");
    rack!.Cooldown = 0; rack.Missiles = 0;
    Check(s.TryLaunchMissile() is null, "empty rack launches nothing");
    var far = new[] { new SensorTarget(5, new Vector3(0, 0, -5900), Vector3.Zero, 2f) };
    var r2 = NewShip();
    r2.UpdateSensors(0, Vector3.Zero, -Vector3.UnitZ, far, dt); r2.BeginLock(Vector3.Zero, -Vector3.UnitZ);
    for (int i = 0; i < 200; i++) r2.UpdateSensors(0, Vector3.Zero, -Vector3.UnitZ, far, dt);
    Check(r2.Sensors.LockStatus == LockStatus.Locked && r2.TryLaunchMissile() != null, "launch allowed inside the 6 km launch range");

    var c = NewShip();
    int charges = c.DecoysLeft;
    Check(c.TryDeployCountermeasure() != null && c.DecoysLeft == charges - 1 && c.TryDeployCountermeasure() is null, "decoy released, then the dispenser reloads");
    c.Countermeasures[0].Component.Damage(1e9f); c.Countermeasures[0].Cooldown = 0;
    Check(c.TryDeployCountermeasure() is null, "destroyed dispenser releases nothing");

    var sv = NewShip(); sv.MissileRacks[0].Missiles = 1; sv.Countermeasures[0].Charges = 3;
    var json = ShipSave.Serialize(sv);
    var back = ShipSave.Deserialize(json, definition, catalog);
    Check(back.MissileRacks[0].Missiles == 1 && back.Countermeasures[0].Charges == 3, "save round trip keeps missiles and decoys left");
    var oldNode = System.Text.Json.Nodes.JsonNode.Parse(json)!.AsObject(); oldNode.Remove("ordnance");
    var old = ShipSave.Deserialize(oldNode.ToJsonString(), definition, catalog);
    Check(old.MissilesLeft == spec.Missiles && old.DecoysLeft == charges, "older save without ordnance loads factory-full");

    // AI uses the same buttons: missile when locked, on-axis and in range; decoys when one homes in.
    var pilot = new CombatPilot();
    Contact At(Vector3 p) => new(9, p, Vector3.Zero, p.Length());
    var level = Quaternion.Identity;
    var launch = pilot.Decide(level, Vector3.Zero, Vector3.Zero, At(new Vector3(0, 0, -2000)), LockStatus.Locked, 1400f, dt);
    var again2 = pilot.Decide(level, Vector3.Zero, Vector3.Zero, At(new Vector3(0, 0, -2000)), LockStatus.Locked, 1400f, dt);
    Check(launch.LaunchMissile && !again2.LaunchMissile, "AI launches at a locked target 2 km ahead, then waits its interval");
    var close = new CombatPilot().Decide(level, Vector3.Zero, Vector3.Zero, At(new Vector3(0, 0, -300)), LockStatus.Locked, 1400f, dt);
    var unlocked = new CombatPilot().Decide(level, Vector3.Zero, Vector3.Zero, At(new Vector3(0, 0, -2000)), LockStatus.Locking, 1400f, dt);
    Check(!close.LaunchMissile && !unlocked.LaunchMissile, "AI holds missiles when too close or not yet locked");
    var threatened = new CombatPilot().Decide(level, Vector3.Zero, Vector3.Zero, null, LockStatus.None, 1400f, dt, incomingMissileM: 900f);
    var calm = new CombatPilot().Decide(level, Vector3.Zero, Vector3.Zero, null, LockStatus.None, 1400f, dt, incomingMissileM: 5000f);
    Check(threatened.DeployCountermeasure && !calm.DeployCountermeasure, "AI drops decoys when a missile closes inside 1.5 km");
}


Section("AI avoidance and evasion");
{
    var level = Quaternion.Identity;
    Contact At(Vector3 p) => new(9, p, Vector3.Zero, p.Length());
    var fast = new Vector3(0, 0, -200);
    var rockAhead = new[] { new Obstacle(new Vector3(10, 0, -1000), 60f) };
    var escape = CombatPilot.AvoidanceDirection(Vector3.Zero, fast, rockAhead, 6f, 60f);
    Check(escape is { } e1 && e1.X < -0.9f, "rock 1 km ahead, slightly right: escape points left");
    Check(CombatPilot.AvoidanceDirection(Vector3.Zero, fast, new[] { new Obstacle(new Vector3(0, 0, -1000), 60f) }, 6f, 60f) is { } e2
          && MathF.Abs(Vector3.Dot(e2, Vector3.Normalize(fast))) < 1e-3f, "dead-centre rock: picks a side perpendicular to the flight path");
    Check(CombatPilot.AvoidanceDirection(Vector3.Zero, fast, new[] { new Obstacle(new Vector3(400, 0, -1000), 60f) }, 6f, 60f) is null, "rock well off the path: ignored");
    Check(CombatPilot.AvoidanceDirection(Vector3.Zero, fast, new[] { new Obstacle(new Vector3(0, 0, 1000), 60f) }, 6f, 60f) is null, "rock behind: ignored");
    Check(CombatPilot.AvoidanceDirection(Vector3.Zero, fast, new[] { new Obstacle(new Vector3(0, 0, -3000), 60f) }, 6f, 60f) is null, "rock beyond the 6 s look-ahead: ignored for now");

    var pilot = new CombatPilot();
    var dodge = pilot.Decide(level, Vector3.Zero, fast, At(new Vector3(0, 0, -3000)), LockStatus.Locked, 1400f, dt, obstacles: rockAhead);
    Check(dodge.Command.Translation.X < -0.9f && dodge.Command.Translation.Z > 0f && dodge.Command.Rotation.Y > 0f,
          "rock on the path overrides the attack: sidestep left, brake, yaw left");
    var evade = new CombatPilot().Decide(level, Vector3.Zero, Vector3.Zero, At(new Vector3(0, 0, -2000)), LockStatus.Locked, 1400f, dt, incomingMissileM: 1800f);
    Check(MathF.Abs(evade.Command.Translation.X) == 1f && evade.Command.Translation.Z == -1f && evade.DeployCountermeasure == false,
          "missile homing at 1.8 km: full lateral jink at full thrust (decoys only inside 1.5 km)");

    // Closed loop: an AI Kestrel at 200 m/s heading for a target behind a rock flies around it under its own flight model.
    float Closest(bool avoid)
    {
        var ship = NewShip(); var b = new Body { V = new Vector3(0, 0, -200) }; var q = Quaternion.Identity; var p = Vector3.Zero;
        var ai = new CombatPilot { JinkAmplitude = 0f, AimWobbleDeg = 0f };
        var rock = new Obstacle(new Vector3(5, 0, -1400), 70f);
        var target = new Vector3(0, 0, -4000);
        float closest = float.MaxValue;
        for (int i = 0; i < 60 * 14; i++)
        {
            var d = ai.Decide(q, p, Vector3.Transform(b.V, q), new Contact(9, target, Vector3.Zero, Vector3.Distance(target, p)),
                              LockStatus.None, 1400f, dt, obstacles: avoid ? new[] { rock } : default);
            var o = ship.Step(d.Command, true, b.V, b.W, dt);
            b.V += o.Force / ship.Mass * dt;
            b.W += o.Torque / ship.Definition.InertiaFor(ship.Mass) * dt;
            p += Vector3.Transform(b.V, q) * dt;
            var w = b.W.Length();
            if (w > 1e-6f) q = Quaternion.Normalize(q * Quaternion.CreateFromAxisAngle(b.W / w, w * dt));
            closest = MathF.Min(closest, Vector3.Distance(p, rock.Center) - rock.Radius);
        }
        return closest;
    }
    float blind = Closest(false), careful = Closest(true);
    Check(blind < 0f && careful > 7f, $"closed loop: without avoidance it flies into the rock ({blind:F0} m), with it clears the surface by {careful:F0} m");
}


Section("Field repair");
{
    var s = NewShip();
    var engine = Slot(s, "main_engine");
    engine.Damage(1e9f);
    Check(engine.Destroyed && engine.Efficiency == 0f, "engine destroyed: no output");
    float limit = engine.Definition.Integrity * ShipState.FieldRepairLimit;
    float total = 0f;
    for (int i = 0; i < 1000; i++) total += s.FieldRepair(engine, engine.Definition.Integrity * 0.08f * dt);
    Check(MathF.Abs(engine.Integrity - limit) < 1e-2f && MathF.Abs(total - limit) < 1e-2f, $"field repair stops at {ShipState.FieldRepairLimit:P0} ({engine.Health:P1})");
    Check(engine.Efficiency == 1f, "field-repaired component is back to full function");
    Check(s.FieldRepair(engine, 100f) == 0f, "no field repair above the limit");
    var healthy = Slot(s, "reactor");
    Check(s.FieldRepair(healthy, 10f) == 0f && healthy.Health == 1f, "undamaged component needs no repair");
    var partial = Slot(s, "sensors");
    partial.Damage(partial.Definition.Integrity * 0.7f); // 30 %
    Check(MathF.Abs(s.FieldRepair(partial, 1f) - 1f) < 1e-4f, "repair is paid out at the worker's rate");
    Check(s.FieldRepair(partial, float.NaN) == 0f && s.FieldRepair(partial, -5f) == 0f, "bad repair amounts ignored");
    var wreck = NewShip(); var wreckEngine = Slot(wreck, "main_engine"); wreckEngine.Damage(1e9f);
    wreck.ApplyDamage(1e9f);
    Check(wreck.Destroyed && wreck.FieldRepair(wreckEngine, 100f) == 0f, "a destroyed ship can't be field-repaired");
    // Thrust really comes back: compare 1 s burns.
    var broken = NewShip(); Slot(broken, "main_engine").Damage(1e9f);
    var b1 = new Body(); Fly(broken, b1, new FlightCommand(new Vector3(0, 0, -1), Vector3.Zero), false, 1f);
    for (int i = 0; i < 1000; i++) broken.FieldRepair(Slot(broken, "main_engine"), 1f);
    var b2 = new Body(); Fly(broken, b2, new FlightCommand(new Vector3(0, 0, -1), Vector3.Zero), false, 1f);
    var fresh = NewShip(); var b3 = new Body(); Fly(fresh, b3, new FlightCommand(new Vector3(0, 0, -1), Vector3.Zero), false, 1f);
    Check(-b2.V.Z > 5f * MathF.Max(1f, -b1.V.Z) && MathF.Abs(b2.V.Z - b3.V.Z) < 0.05f * MathF.Abs(b3.V.Z),
          $"after field repair the main engine pushes like new ({-b2.V.Z:F1} vs {-b3.V.Z:F1} m/s; broken {-b1.V.Z:F1})");
}


Section("Cabin atmosphere and suit");
{
    var air = new CabinAtmosphere(60f, 150f);
    Check(MathF.Abs(air.PressurePa - CabinAtmosphere.NominalPressurePa) < 1f && MathF.Abs(air.NominalMassKg - 72.3f) < 0.5f,
          $"sealed 60 m³ cabin at 101 kPa holds {air.NominalMassKg:F1} kg of air");
    for (int i = 0; i < 600; i++) air.Step(dt, 0f);
    Check(MathF.Abs(air.PressurePa - CabinAtmosphere.NominalPressurePa) < 1f, "no breach: pressure holds");
    float area = 0.005f; // 50 cm²
    air.AddBreach(new Vector3(0, 0, 0), area);
    float tau = 60f / (CabinAtmosphere.ChokedFlowCoefficient * area * CabinAtmosphere.GasConstantAir * CabinAtmosphere.CabinTemperatureK);
    float half = MathF.Log(2f) * tau;
    var timed = new CabinAtmosphere(60f, 0f); timed.AddBreach(Vector3.Zero, area);
    for (float t = 0; t < half - dt / 2; t += dt) timed.Step(dt, 0f);
    Check(MathF.Abs(timed.PressurePa / CabinAtmosphere.NominalPressurePa - 0.5f) < 0.01f,
          $"50 cm² hole halves cabin pressure in {half:F0} s (choked flow to vacuum)");
    var coarse = new CabinAtmosphere(60f, 0f); coarse.AddBreach(Vector3.Zero, area); coarse.Step(half, 0f);
    Check(MathF.Abs(coarse.PressurePa - timed.PressurePa) < 0.01f * CabinAtmosphere.NominalPressurePa, "exact decay: one big tick matches many small ones");
    Check(MathF.Abs(timed.LeakRateKgPerS - CabinAtmosphere.ChokedFlowCoefficient * area * timed.PressurePa) < 1e-4f, "leak rate = k·A·P");

    var merge = new CabinAtmosphere(60f, 0f);
    var b1 = merge.AddBreach(new Vector3(1, 0, 0), 0.001f);
    var b2 = merge.AddBreach(new Vector3(1.2f, 0, 0), 0.002f);
    merge.AddBreach(new Vector3(-1, 0, 0), 0.001f);
    Check(b1 == b2 && merge.Breaches.Count == 2 && MathF.Abs(b1.AreaM2 - 0.003f) < 1e-6f, "a second hole next to a breach widens it; one farther away is new");
    Check(MathF.Abs(merge.Seal(b1, 0.001f) - 0.001f) < 1e-7f && merge.Breaches.Count == 2, "sealing narrows a breach");
    merge.Seal(b1, 1f);
    Check(merge.Breaches.Count == 1 && !merge.Breaches.Contains(b1), "sealed breach is gone");
    Check(merge.Seal(b1, 1f) == 0f, "sealing a closed breach does nothing");

    var refill = new CabinAtmosphere(60f, 100f); refill.AddBreach(Vector3.Zero, 0.01f); // 100 cm²: τ ≈ 50 s
    for (int i = 0; i < 60 * 240; i++) refill.Step(dt, 0f);
    float drained = refill.PressurePa;
    refill.Seal(refill.Breaches[0], 1f);
    for (int i = 0; i < 60 * 600; i++) refill.Step(dt, 0.35f);
    Check(drained < 5000f && MathF.Abs(refill.PressurePa - CabinAtmosphere.NominalPressurePa) < 10f && refill.ReserveKg < 100f - 60f,
          $"breach vents the cabin ({drained / 1000f:F1} kPa); once sealed, life support refills it from the reserve ({refill.ReserveKg:F0} kg left)");
    var dry = new CabinAtmosphere(60f, 10f); dry.AddBreach(Vector3.Zero, 0.01f);
    for (int i = 0; i < 60 * 240; i++) dry.Step(dt, 0f);
    dry.Seal(dry.Breaches[0], 1f);
    for (int i = 0; i < 60 * 120; i++) dry.Step(dt, 0.35f);
    Check(dry.ReserveKg == 0f && dry.PressurePa < 0.2f * CabinAtmosphere.NominalPressurePa, "an empty reserve can't refill the cabin");

    // The ship: hull hits in pressurised sections open breaches at a reachable point; wing hits and scratches don't.
    var ship = NewShip();
    ship.ApplyDamage(ship.ShieldCharge); // drop shields
    ship.ApplyHit(new Vector3(0, 0, 0), 100f);
    Check(ship.Atmosphere!.Breaches.Count == 1 && MathF.Abs(ship.Atmosphere.Breaches[0].AreaM2 - 100f * ShipState.BreachAreaPerDamage) < 1e-6f,
          "100 hull damage in the cabin opens a 20 cm² breach");
    ship.ApplyHit(new Vector3(-4f, -0.4f, 2.5f), 100f);
    Check(ship.Atmosphere.Breaches.Count == 1, "wing hit: no breach (outside the pressure hull)");
    ship.ApplyHit(new Vector3(0, 0, 3f), ShipState.MinBreachDamage * 0.5f);
    Check(ship.Atmosphere.Breaches.Count == 1, "glancing hit only dents the pressure hull");
    ship.ApplyHit(new Vector3(2.25f, 1.5f, -2f), 50f); // outer hull corner
    var outer = ship.Atmosphere.Breaches[^1];
    var cabin = definition.Cabin!;
    Check(outer.LocalPoint == Vector3.Clamp(outer.LocalPoint, cabin.MinV, cabin.MaxV) && outer.LocalPoint.X == cabin.Max[0],
          "a breach in the outer hull is reachable from inside, on the cabin wall");

    var ls = NewShip(); ls.ApplyDamage(ls.ShieldCharge); ls.ApplyHit(Vector3.Zero, 300f);
    var lsBody = new Body();
    Fly(ls, lsBody, idle, true, 30f);
    float vented = ls.Atmosphere!.PressurePa;
    ls.Atmosphere.Seal(ls.Atmosphere.Breaches[0], 1f);
    Fly(ls, lsBody, idle, true, 300f);
    Check(vented < 0.9f * CabinAtmosphere.NominalPressurePa && ls.Atmosphere.PressurePa > 0.99f * CabinAtmosphere.NominalPressurePa,
          $"Kestrel: a 60 cm² breach vents to {vented / 1000f:F0} kPa in 30 s; sealed, life support repressurises it");
    var noLs = NewShip(); noLs.ApplyDamage(noLs.ShieldCharge); noLs.ApplyHit(Vector3.Zero, 300f);
    Slot(noLs, "life_support").Damage(1e9f);
    var nb = new Body(); Fly(noLs, nb, idle, true, 30f);
    noLs.Atmosphere!.Seal(noLs.Atmosphere.Breaches[0], 1f);
    foreach (var f in noLs.Fires!.Fires.ToList()) noLs.Fires.Spray(f, 10f); // the hit also set the capacitor alight (TD-072); that's tested below
    float before = noLs.Atmosphere.PressurePa;
    Fly(noLs, nb, idle, true, 60f);
    Check(MathF.Abs(noLs.Atmosphere.PressurePa - before) < 1f, "destroyed life support: no repressurisation");

    var saved = NewShip(); saved.ApplyDamage(saved.ShieldCharge); saved.ApplyHit(Vector3.Zero, 200f);
    var sb = new Body(); Fly(saved, sb, idle, true, 10f);
    var back = ShipSave.Deserialize(ShipSave.Serialize(saved), definition, catalog);
    Check(MathF.Abs(back.Atmosphere!.PressurePa - saved.Atmosphere!.PressurePa) < 1f && back.Atmosphere.Breaches.Count == 1
          && MathF.Abs(back.Atmosphere.ReserveKg - saved.Atmosphere.ReserveKg) < 1e-3f, "save round trip keeps cabin air, reserve and breaches");
    var noCabin = System.Text.Json.Nodes.JsonNode.Parse(ShipSave.Serialize(saved))!.AsObject(); noCabin.Remove("cabin");
    var oldSave = ShipSave.Deserialize(noCabin.ToJsonString(), definition, catalog);
    Check(oldSave.Atmosphere!.Breaches.Count == 0 && MathF.Abs(oldSave.Atmosphere.PressurePa - CabinAtmosphere.NominalPressurePa) < 1f,
          "older save without cabin data loads pressurised and sealed");
    saved.RepairAll();
    Check(saved.Atmosphere.Breaches.Count == 0 && MathF.Abs(saved.Atmosphere.PressurePa - CabinAtmosphere.NominalPressurePa) < 1f, "debug repair seals and repressurises");

    // Pressure zones and doors (TD-070).
    var zoned = NewShip().Atmosphere!;
    var cockpit = zoned.Zones.First(z => z.Id == "cockpit");
    var aft = zoned.Zones.First(z => z.Id == "cabin");
    var door = zoned.Door("cockpit_door")!;
    Check(zoned.Zones.Count == 3 && door.Open && door.OpenFraction == 1f && MathF.Abs(zoned.VolumeM3 - 67.4f) < 1e-3f
          && zoned.ZoneAt(new Vector3(0f, 0f, -4.6f)) == cockpit && zoned.ZoneAt(new Vector3(0f, 0f, 3.4f)) == aft
          && zoned.ZoneAt(new Vector3(0f, 2.7f, 3.4f)).Id == "airlock",
          "Kestrel: cockpit and cabin zones (60 m³ together), the door between them open; the seat is in the cockpit; the dorsal airlock pod (TD-083) over the aft cabin");
    float chokedUp = 100_000f;
    Check(MathF.Abs(CabinAtmosphere.OrificeFlowKgPerS(1f, chokedUp, 0f) - CabinAtmosphere.ChokedFlowCoefficient * chokedUp) < 1e-3f
          && MathF.Abs(CabinAtmosphere.OrificeFlowKgPerS(1f, chokedUp, chokedUp * CabinAtmosphere.CriticalPressureRatio * 1.0001f)
                       - CabinAtmosphere.ChokedFlowCoefficient * chokedUp) < 0.01f * CabinAtmosphere.ChokedFlowCoefficient * chokedUp
          && CabinAtmosphere.OrificeFlowKgPerS(1f, chokedUp, chokedUp) == 0f && CabinAtmosphere.OrificeFlowKgPerS(1f, 50_000f, chokedUp) == 0f,
          "door flow: choked to vacuum, continuous at the critical ratio, nothing at equal pressure or uphill");

    var holed = NewShip(); holed.ApplyDamage(holed.ShieldCharge); holed.ApplyHit(Vector3.Zero, 300f); // aft cabin
    var ha = holed.Atmosphere!; var hd = ha.Door("cockpit_door")!;
    Check(ha.Breaches[0].Zone.Id == "cabin" && !hd.Open, "a breach aft is in the cabin zone and shuts the auto-close door");
    var hb = new Body(); Fly(holed, hb, idle, true, 30f);
    var hc = ha.Zones.First(z => z.Id == "cockpit"); var hz = ha.Zones.First(z => z.Id == "cabin");
    Check(hd.OpenFraction == 0f && hc.PressurePa > 0.97f * CabinAtmosphere.NominalPressurePa && hz.PressurePa < 0.85f * CabinAtmosphere.NominalPressurePa
          && ha.PressureAt(new Vector3(0f, 0f, -4.6f)) == hc.PressurePa,
          $"door shut: the cockpit stays breathable ({hc.PressurePa / 1000f:F0} kPa) while the cabin vents ({hz.PressurePa / 1000f:F0} kPa)");
    hd.Open = true;
    float massBefore = ha.AirMassKg;
    ha.Seal(ha.Breaches[0], 1f);
    float maxCockpit = 0f; bool monotone = true; float lastGap = float.MaxValue;
    for (int i = 0; i < 60 * 3; i++)
    {
        ha.Step(dt, 0f);
        float gap = hc.PressurePa - hz.PressurePa;
        if (gap < -1f || gap > lastGap + 1f) monotone = false;
        lastGap = gap; maxCockpit = MathF.Max(maxCockpit, hc.PressurePa);
    }
    Check(hd.Open && MathF.Abs(hc.PressurePa - hz.PressurePa) < 0.001f * CabinAtmosphere.NominalPressurePa && monotone
          && MathF.Abs(ha.AirMassKg - massBefore) < 1e-3f,
          $"reopened (crew override), the door equalises within 3 s ({hc.PressurePa / 1000f:F1} / {hz.PressurePa / 1000f:F1} kPa) without overshoot, mass conserved");

    var through = NewShip().Atmosphere!; through.Door("cockpit_door")!.Open = true;
    through.AddBreach(new Vector3(0f, 0f, 2f), 0.01f); through.Door("cockpit_door")!.Open = true; // crew holds it open
    for (int i = 0; i < 60 * 20; i++) through.Step(dt, 0f);
    var tc = through.Zones.First(z => z.Id == "cockpit"); var tz = through.Zones.First(z => z.Id == "cabin");
    Check(tc.PressurePa < 0.9f * CabinAtmosphere.NominalPressurePa && MathF.Abs(tc.PressurePa - tz.PressurePa) < 0.01f * tz.PressurePa,
          $"door held open: the cockpit vents with the cabin ({tc.PressurePa / 1000f:F0} kPa)");

    var zs = NewShip(); zs.ApplyDamage(zs.ShieldCharge); zs.ApplyHit(Vector3.Zero, 300f);
    var zb = new Body(); Fly(zs, zb, idle, true, 10f);
    var zsJson = ShipSave.Serialize(zs);
    var zback = ShipSave.Deserialize(zsJson, definition, catalog).Atmosphere!;
    Check(zback.Zones.Zip(zs.Atmosphere!.Zones).All(p => MathF.Abs(p.First.AirMassKg - p.Second.AirMassKg) < 1e-4f) && !zback.Door("cockpit_door")!.Open
          && zback.Breaches[0].Zone.Id == "cabin",
          "save round trip keeps air per zone, the door state and which zone a breach is in");
    var preZones = System.Text.Json.Nodes.JsonNode.Parse(zsJson)!.AsObject();
    preZones["cabin"]!.AsObject().Remove("zoneAirKg"); preZones["cabin"]!.AsObject().Remove("doorsOpen");
    var zold = ShipSave.Deserialize(preZones.ToJsonString(), definition, catalog).Atmosphere!;
    Check(MathF.Abs(zold.AirMassKg - zs.Atmosphere.AirMassKg) < 1e-3f && MathF.Abs(zold.Zones[0].PressurePa - zold.Zones[1].PressurePa) < 1f && zold.Door("cockpit_door")!.Open,
          "older save without zones: the air is shared out evenly, the door as built");
    string kestrelJson = File.ReadAllText(Path.Combine(root, "Data/Ships/kestrel_mk1.json"));
    Check(Throws(() => ShipDefinition.FromJson(kestrelJson.Replace("\"zones\": [\"cockpit\", \"cabin\"]", "\"zones\": [\"cockpit\", \"galley\"]"), "k.json")),
          "a door to an unknown zone is rejected");

    // Fire (TD-072).
    var fs = NewShip(); var ff = fs.Fires!;
    string[] burnable = ff.Burnable.Select(f => f.Component.Slot).ToArray();
    Check(burnable.Contains("shield") && burnable.Contains("sensors") && !burnable.Contains("reactor") && !burnable.Contains("main_engine")
          && ff.Burnable.First(f => f.Component.Slot == "shield").Zone.Id == "cabin" && ff.Burnable.First(f => f.Component.Slot == "sensors").Zone.Id == "cockpit",
          $"only components inside the pressure hull can burn ({string.Join(", ", burnable)}); the engine bay has no air");
    fs.ApplyDamage(fs.ShieldCharge);
    fs.ApplyHit(fs.MountPosition("shield"), 20f);
    Check(ff.Fires.Count == 0, "a light hit on the shield generator doesn't set it alight");
    fs.ApplyHit(fs.MountPosition("shield"), 40f);
    var fire = ff.Fires.SingleOrDefault();
    Check(fire != null && fire.Component.Slot == "shield" && fire.Zone.Id == "cabin" && fire.LocalPoint.Y >= -0.95f,
          "a heavy hit on the powered shield generator starts a fire in the cabin, reachable from the deck");
    var fz = fire!.Zone;
    float o2Before = fz.OxygenKg, shieldBefore = Slot(fs, "shield").Health;
    var fb = new Body();
    for (int i = 0; i < 60 * 8; i++) fs.Step(idle, true, fb.V, fb.W, dt);
    Check(fire.Intensity > 0.6f && fz.OxygenKg < o2Before && fz.SmokeKg > 0f && Slot(fs, "shield").Health < shieldBefore && fs.Thermal.HeatIn > ShipFires.MaxHeatReleaseW * 0.5f,
          $"left alone it grows ({fire.Intensity:P0}), burns the zone's oxygen ({o2Before - fz.OxygenKg:F2} kg), smokes, heats the ship and eats the shield ({Slot(fs, "shield").Health:P0})");
    for (int i = 0; i < 60 * 15 && ff.Fires.Count < 2; i++) fs.Step(idle, true, fb.V, fb.W, dt);
    Check(ff.Fires.Count >= 2 && ff.Fires.Any(f => f.Component.Slot == "missile_bay"), "then it spreads to the missile bay next to it");

    float agent = fs.ExtinguisherAgentKg, airBefore = fz.AirMassKg;
    int sprays = 0;
    foreach (var f in ff.Fires.ToList()) while (!fs.SprayExtinguisher(f, dt) && sprays < 60 * 20) sprays++;
    Check(ff.Fires.Count == 0 && fs.ExtinguisherAgentKg < agent && fs.ExtinguisherAgentKg > 0f && fz.AirMassKg > airBefore,
          $"the extinguisher puts both out in {sprays * dt:F1} s ({agent - fs.ExtinguisherAgentKg:F1} of {agent:F0} kg CO₂ into the cabin air)");

    var vent = NewShip(); vent.ApplyDamage(vent.ShieldCharge); vent.ApplyHit(vent.MountPosition("shield"), 40f);
    var vb = new Body(); for (int i = 0; i < 60 * 5; i++) vent.Step(idle, true, vb.V, vb.W, dt);
    vent.Atmosphere!.AddBreach(new Vector3(0f, -0.95f, 1f), 0.05f); // blow the cabin (500 cm²)
    float ventT = 0f;
    while (vent.Fires!.Fires.Count > 0 && ventT < 30f) { vent.Step(idle, true, vb.V, vb.W, dt); ventT += dt; }
    var vCockpit = vent.Atmosphere.Zones.First(z => z.Id == "cockpit");
    Check(vent.Fires.Fires.Count == 0 && ventT < 15f && vCockpit.OxygenPartialPressurePa > ShipFires.MinOxygenPa && !vent.Atmosphere.Door("cockpit_door")!.Open,
          $"venting the cabin starves the fire in {ventT:F1} s (cabin O₂ {vent.Atmosphere.Zones.First(z => z.Id == "cabin").OxygenPartialPressurePa / 1000f:F1} kPa); the shut door keeps the cockpit's air");

    var smoky = NewShip(); smoky.Atmosphere!.Door("cockpit_door")!.Open = false;
    var sf = smoky.Fires!.Ignite(Slot(smoky, "sensors"))!;
    var sb2 = new Body(); for (int i = 0; i < 60 * 40; i++) smoky.Step(idle, true, sb2.V, sb2.W, dt);
    var suitSmoke = new SuitOxygen(capacityS: 60f);
    suitSmoke.Step(1f, sf.Zone.PressurePa, sf.Zone.Foul);
    Check(sf.Zone.Id == "cockpit" && sf.Zone.Foul && suitSmoke.OnSuitSupply && suitSmoke.HypoxiaS == 0f,
          $"a cockpit fire fouls the air ({sf.Zone.SmokeDensityKgPerM3 * 1000f:F0} g/m³ of products): the suit closes up and supplies its own");

    var faulty = NewShip(); var fb3 = new Body();
    Slot(faulty, "reactor").SetIntegrity(Slot(faulty, "reactor").Definition.Integrity * 0.3f); // brownout under a full burn
    Slot(faulty, "shield").SetIntegrity(Slot(faulty, "shield").Definition.Integrity * 0.6f);
    faulty.ApplyDamage(faulty.ShieldCharge); // shields recharging: they draw power
    float faultT = 0f;
    while (faulty.Fires!.Fires.Count == 0 && faultT < 60f) { faulty.Step(forward, false, fb3.V, fb3.W, dt); faultT += dt; }
    Check(faulty.Brownout && faulty.Fires.Fires.Any(f => f.Component.Slot == "shield") && faultT >= ShipState.FaultIgnitionS - 0.1f,
          $"a damaged shield generator under brownout faults and catches fire after {faultT:F0} s");

    var hotFire = NewShip(); var hb4 = new Body();
    Slot(hotFire, "radiator_port").Damage(1e9f);
    float hotT = 0f;
    while (hotFire.Fires!.Fires.Count == 0 && hotT < 1200f) { hotFire.Step(forward, false, hb4.V, hb4.W, dt); hotT += dt; }
    Check(hotFire.Fires.Fires.Count == 1 && hotFire.Thermal.Temperature > definition.Hull.MaxTemperatureK,
          $"sustained overheating sets the weakest powered component alight ({hotFire.Fires.Fires.FirstOrDefault()?.Component.Slot} after {hotT:F0} s)");

    var savedFire = NewShip(); savedFire.ApplyDamage(savedFire.ShieldCharge); savedFire.ApplyHit(savedFire.MountPosition("shield"), 40f);
    var sfb = new Body(); for (int i = 0; i < 60 * 3; i++) savedFire.Step(idle, true, sfb.V, sfb.W, dt);
    savedFire.SprayExtinguisher(savedFire.Fires!.Fires[0], 0.1f);
    var loadedFire = ShipSave.Deserialize(ShipSave.Serialize(savedFire), definition, catalog);
    var lf = loadedFire.Fires!.Fires.SingleOrDefault();
    var lz = loadedFire.Atmosphere!.Zones.First(z => z.Id == "cabin"); var oz = savedFire.Atmosphere!.Zones.First(z => z.Id == "cabin");
    Check(lf != null && lf.Component.Slot == "shield" && MathF.Abs(lf.Intensity - savedFire.Fires.Fires[0].Intensity) < 1e-5f
          && MathF.Abs(loadedFire.ExtinguisherAgentKg - savedFire.ExtinguisherAgentKg) < 1e-5f
          && MathF.Abs(lz.OxygenKg - oz.OxygenKg) < 1e-4f && MathF.Abs(lz.SmokeKg - oz.SmokeKg) < 1e-4f,
          "save round trip keeps the fire, the extinguisher's charge and each zone's oxygen and smoke");
    savedFire.RepairAll();
    Check(savedFire.Fires.Fires.Count == 0 && savedFire.ExtinguisherAgentKg == definition.ExtinguisherAgentKg, "debug repair puts fires out and refills the extinguisher");

    var suit = new SuitOxygen(capacityS: 60f, consciousSeconds: 20f);
    for (int i = 0; i < 60 * 30; i++) suit.Step(dt, CabinAtmosphere.NominalPressurePa);
    Check(!suit.OnSuitSupply && suit.RemainingS == 60f, "breathable cabin: suit stays full");
    for (int i = 0; i < 60 * 30; i++) suit.Step(dt, 20_000f);
    Check(suit.OnSuitSupply && MathF.Abs(suit.RemainingS - 30f) < 0.1f && suit.HypoxiaS == 0f, "low pressure: suit oxygen counts down");
    for (int i = 0; i < 60 * 40; i++) suit.Step(dt, 0f);
    Check(suit.RemainingS == 0f && MathF.Abs(suit.HypoxiaS - 10f) < 0.1f && !suit.Incapacitated, "suit empty: hypoxia builds");
    for (int i = 0; i < 60 * 2; i++) suit.Step(dt, CabinAtmosphere.NominalPressurePa);
    Check(suit.HypoxiaS < 10f && suit.RemainingS > 0f, "air restored in time: recovering, suit refilling");
    var lost = new SuitOxygen(capacityS: 5f, consciousSeconds: 20f);
    for (int i = 0; i < 60 * 26; i++) lost.Step(dt, 0f);
    Check(lost.Incapacitated, "no air for oxygen + 20 s: pilot incapacitated");
    lost.Reset();
    Check(!lost.Incapacitated && lost.RemainingS == 5f, "fresh suit after respawn");
}


Section("EVA thruster pack");
{
    var pack = new ManeuveringPack(accelerationMps2: 1.2f, deltaVCapacityMps: 40f);
    var v = Vector3.Zero;
    for (int i = 0; i < 120; i++) v += pack.Step(new Vector3(0, 0, -1), Quaternion.Identity, v, false, Vector3.Zero, dt);
    Check(MathF.Abs(v.Z + 2.4f) < 1e-3f && MathF.Abs(pack.RemainingDeltaV - 37.6f) < 1e-3f, "2 s forward at 1.2 m/s² → 2.4 m/s, Δv spent");
    var turned = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 2f); // facing -X
    var side = pack.Step(new Vector3(0, 0, -1), turned, Vector3.Zero, false, Vector3.Zero, dt);
    Check(side.X < 0f && MathF.Abs(side.Z) < 1e-5f, "thrust follows where the wearer faces");
    var diag = new ManeuveringPack().Step(new Vector3(1, 1, -1), Quaternion.Identity, Vector3.Zero, false, Vector3.Zero, 1f);
    Check(MathF.Abs(diag.Length() - 1.2f) < 1e-4f, "diagonal input is not faster than straight");

    var m = new ManeuveringPack();
    var mv = new Vector3(3, -1, 2); var shipV = new Vector3(5, 0, 0);
    for (int i = 0; i < 60 * 10; i++) mv += m.Step(Vector3.Zero, Quaternion.Identity, mv, true, shipV, dt);
    Check(Vector3.Distance(mv, shipV) < 1e-3f && MathF.Abs(40f - m.RemainingDeltaV - 3f) < 1e-3f,
          "match: nulls a 3 m/s difference to the ship, spending exactly 3 m/s");
    var far = new ManeuveringPack(); var fv = Vector3.Zero;
    for (int i = 0; i < 60 * 120; i++) fv += far.Step(Vector3.Zero, Quaternion.Identity, fv, true, new Vector3(100, 0, 0), dt);
    Check(far.RemainingDeltaV <= 0f && MathF.Abs(fv.X - 40f) < 1e-2f, "a 100 m/s difference is out of reach: the pack runs dry at 40 m/s");
    var near = new ManeuveringPack(); var nv = new Vector3(0.01f, 0, 0);
    nv += near.Step(Vector3.Zero, Quaternion.Identity, nv, true, Vector3.Zero, dt);
    Check(nv == Vector3.Zero && MathF.Abs(near.RemainingDeltaV - (40f - 0.01f)) < 1e-4f, "match never overshoots: tiny error closed exactly");
    var empty = new ManeuveringPack(deltaVCapacityMps: 0.5f);
    var ev = Vector3.Zero;
    for (int i = 0; i < 120; i++) ev += empty.Step(new Vector3(0, 0, -1), Quaternion.Identity, ev, false, Vector3.Zero, dt);
    Check(MathF.Abs(ev.Length() - 0.5f) < 1e-4f && empty.RemainingDeltaV == 0f, "pack dry: no more thrust");
    empty.Refill();
    Check(empty.RemainingDeltaV == 0.5f, "pack refills aboard");
    var bad = new ManeuveringPack();
    Check(bad.Step(new Vector3(float.NaN, 0, 0), Quaternion.Identity, Vector3.Zero, false, Vector3.Zero, dt) == Vector3.Zero
          && bad.Step(new Vector3(0, 0, -1), Quaternion.Identity, Vector3.Zero, false, Vector3.Zero, float.NaN) == Vector3.Zero
          && bad.RemainingDeltaV == bad.DeltaVCapacityMps, "NaN command or tick: nothing happens");
}


Section("Universe positions");
{
    var far = new UniversePosition(1.5e11, -2.0e9, 7.0e10); // ~1 AU out
    var near = far + new Vector3(0.25f, -3f, 1000f);
    Check((near - far - new Vector3(0.25f, -3f, 1000f)).Length() < 1e-3f, "1 AU from the star, a 25 cm offset survives (double precision)");
    float lost = (float)far.X + 0.25f - (float)far.X;
    Check(lost == 0f, "the same offset in float vanishes, which is why the origin floats");
    Check(Math.Abs(far.DistanceTo(near) - new Vector3(0.25f, -3f, 1000f).Length()) < 1e-3, "distances in double");
}


Section("Star system");
{
    var halden = StarSystem.FromJson(File.ReadAllText(Path.Combine(root, "Data/Systems/halden.json")), "halden.json");
    var earthLike = StarSystem.FromJson("""
        {"star":{"radiusM":7e8,"massKg":1.989e30},"bodies":[{"id":"e","radiusM":6.4e6,"massKg":6e24,"orbitRadiusM":1.496e11}],"start":[0,0,0]}
        """, "sol.json");
    double year = earthLike.PeriodS(earthLike.Body("e")!) / 86400;
    Check(Math.Abs(year - 365.25) < 0.5, $"Kepler: 1 AU around a solar mass takes {year:F1} days");
    var veyra = halden.Body("veyra")!;
    double t = halden.PeriodS(veyra);
    Check(halden.PositionOf("veyra", t).DistanceTo(halden.PositionOf("veyra", 0)) < 1, "after one period a planet is back where it started");
    Check(halden.PositionOf("veyra", t / 2).DistanceTo(halden.PositionOf("veyra", 0)) > 1.9 * veyra.OrbitRadiusM, "half a period later it is across the star");
    bool moonHolds = true;
    for (double s2 = 0; s2 < 3e7; s2 += 1e6)
        moonHolds &= Math.Abs(halden.PositionOf("tull", s2).DistanceTo(halden.PositionOf("veyra", s2)) - halden.Body("tull").OrbitRadiusM) < 1;
    Check(moonHolds, "the moon stays at its orbit radius from its planet as both move");
    Check(Math.Abs(halden.StartPosition.DistanceTo(default) - 3.9e11) < 1, "sessions start in the belt, 2.6 AU from the star");
    Check(Throws(() => StarSystem.FromJson("""{"star":{"radiusM":1,"massKg":1},"bodies":[{"id":"m","parent":"p","radiusM":1,"massKg":1,"orbitRadiusM":1}],"start":[0,0,0]}""", "bad.json")),
          "a body orbiting an unknown (or later-listed) parent is rejected");
}


Section("Long-range drive");
{
    (double Seconds, double Travelled) Trip(LongRangeDrive drive, double distance)
    {
        double left = distance, time = 0;
        while (drive.State != LongRangeDrive.DriveState.Idle && time < 3600) { left -= drive.Step(dt, left); time += dt; }
        return (time, distance - left);
    }
    var s = NewShip();
    var drive = s.Drive!;
    double system = 2.3e11; // belt to Veyra, ~1.5 AU
    Check(drive.Engage(system) && drive.State == LongRangeDrive.DriveState.Spooling, "drive spools up for a 1.5 AU trip");
    var (seconds, travelled) = Trip(drive, system);
    Check(Math.Abs(travelled - system) < 1e-3 && seconds > 60 && seconds < 180, $"arrives exactly, in {seconds:F0} s (including the 5 s spool)");
    var hop = NewShip().Drive!;
    hop.Engage(5e6);
    var (hopS, _) = Trip(hop, 5e6);
    Check(hopS < 40, $"a 5,000 km hop takes {hopS:F0} s");
    Check(!NewShip().Drive!.Engage(20_000), "hops under 50 km are for the main engines");
    var hurt = NewShip(); Slot(hurt, "long_range_drive").Damage(Slot(hurt, "long_range_drive").Definition.Integrity * 0.75f); // 50 % efficiency
    hurt.Drive!.Engage(system);
    Check(MathF.Abs(hurt.Drive.SpoolLeftS - 10f) < 1e-4f, "a damaged drive spools slower");
    var broken = NewShip(); var bd = broken.Drive!; bd.Engage(system);
    double left = system; for (int i = 0; i < 60 * 20; i++) left -= bd.Step(dt, left);
    Slot(broken, "long_range_drive").Damage(1e9f);
    double moved = bd.Step(dt, left);
    Check(moved == 0 && bd.State == LongRangeDrive.DriveState.Idle && left < system, "destroyed in flight: the ship drops out where it is");
    var aborted = NewShip().Drive!; aborted.Engage(system); aborted.Disengage();
    Check(aborted.Step(dt, system) == 0 && aborted.State == LongRangeDrive.DriveState.Idle, "disengaging stops the trip");
    Check(NewShip().Drive!.Step(float.NaN, system) == 0, "NaN tick does nothing");

    var eta = NewShip().Drive!;
    double before = eta.EtaSeconds(system);
    eta.Engage(system);
    double etaLeft = system, flown = 0;
    while (flown < 40) { etaLeft -= eta.Step(dt, etaLeft); flown += dt; }
    double midEta = eta.EtaSeconds(etaLeft);
    var (rest, _) = Trip(eta, etaLeft);
    Check(Math.Abs(before - seconds) < 2 && Math.Abs(midEta - rest) < 2,
          $"nav ETA matches the flight: {before:F0} s before ({seconds:F0} flown), {midEta:F0} s mid-cruise ({rest:F0} flown)");
    Check(hurt.Drive.EtaSeconds(system) > before && double.IsPositiveInfinity(bd.EtaSeconds(left)), "ETA slower with a damaged drive, none with a broken one");
}


Section("Ship modes");
{
    var coast = new FlightCommand(Vector3.Zero, Vector3.Zero);
    void Tick(ShipState x, float seconds) { for (int i = 0; i < (int)(seconds / dt); i++) x.Step(coast, true, Vector3.Zero, Vector3.Zero, dt); }
    var s = NewShip();
    Check(s.Mode == ShipMode.Flight && !s.EngageDrive(2.3e11), "starts in Flight mode; the drive won't engage outside Nav");
    float flightRange = s.SensorRange, flightSig = s.Signature;
    Check(s.SetMode(ShipMode.Scan) && s.SensorRange > flightRange * 2.9f && s.Signature > flightSig * 1.9f,
          $"Scan: sensor range ×{s.SensorRange / flightRange:F1}, own signature ×{s.Signature / flightSig:F1}");
    Check(!s.TryFire(s.Weapons[0]), "weapons are safe outside Flight mode");
    s.SetMode(ShipMode.Nav);
    Tick(s, 2f);
    Check(s.Drive!.ChargeS > 1.9f && !s.Drive.Charged, $"Nav mode spools the idle drive ({s.Drive.ChargeS:F1} s of {s.Drive.Definition.SpoolS:F0} s)");
    Tick(s, 4f);
    Check(s.Drive.Charged && s.EngageDrive(2.3e11) && s.Drive.SpoolLeftS <= 1e-4f, "a pre-spooled drive jumps at once");
    Check(!s.SetMode(ShipMode.Flight) && s.Mode == ShipMode.Nav, "no mode change mid-jump");
    s.Drive.Disengage();
    Check(s.SetMode(ShipMode.Flight) && s.Drive.ChargeS == 0f && s.TryFire(s.Weapons[0]), "back in Flight: charge lost, weapons live");
}

Section("AI patrol");
{
    var level = Quaternion.Identity;
    var right = new CombatPilot().Decide(level, Vector3.Zero, Vector3.Zero, null, LockStatus.None, 1400f, dt, patrolPoint: new Vector3(2000, 0, -500));
    Check(right.Command.Rotation.Y < 0f && !right.Fire && !right.RequestLock, "no contact: turns toward the patrol waypoint, weapons cold");
    var behind = new CombatPilot().Decide(level, Vector3.Zero, Vector3.Zero, null, LockStatus.None, 1400f, dt, patrolPoint: new Vector3(0, 0, 3000));
    Check(behind.Command.Rotation.Y == 1f, "waypoint dead astern: commits to a turn");
    var hunt = new CombatPilot().Decide(level, Vector3.Zero, Vector3.Zero, new Contact(1, new Vector3(0, 0, -800), Vector3.Zero, 800f), LockStatus.None, 1400f, dt,
                                        patrolPoint: new Vector3(3000, 0, 0));
    Check(hunt.RequestLock && MathF.Abs(hunt.Command.Rotation.Y) < 0.1f, "a contact beats the patrol: it goes for the contact");
}


Section("Gravity and frames");
{
    var halden = StarSystem.FromJson(File.ReadAllText(Path.Combine(root, "Data/Systems/halden.json")), "halden.json");
    var veyra = halden.Body("veyra")!;
    double soi = halden.SphereOfInfluenceM(veyra);
    Check(soi > 9e8 && soi < 1e9, $"Veyra's sphere of influence: {soi / 1e6:F0} thousand km (Laplace)");
    var surface = halden.PositionOf("veyra", 0) + new UniversePosition(veyra.RadiusM, 0, 0);
    var g = halden.GravityOf(veyra, surface, 0);
    double gMag = Math.Sqrt(g.X * g.X + g.Y * g.Y + g.Z * g.Z);
    Check(Math.Abs(gMag - 9.42) < 0.05 && g.X < 0, $"surface gravity on Veyra {gMag:F2} m/s², pointing down");
    var near = halden.PositionOf("veyra", 0) + new UniversePosition(3 * veyra.RadiusM, 0, 0);
    Check(halden.DominantBody(near, 0)?.Id == "veyra", "near Veyra, Veyra dominates");
    var nearTull = halden.PositionOf("tull", 0) + new UniversePosition(halden.Body("tull")!.RadiusM * 2, 0, 0);
    Check(halden.DominantBody(nearTull, 0)?.Id == "tull", "near Tull, the moon beats its planet");
    Check(halden.DominantBody(halden.StartPosition, 0) == null, "in the belt no body dominates (free fall around the star)");
    var v = halden.VelocityOf("veyra", 1000);
    double speed = Math.Sqrt(v.X * v.X + v.Y * v.Y + v.Z * v.Z);
    double circular = 2 * Math.PI * veyra.OrbitRadiusM / halden.PeriodS(veyra);
    Check(Math.Abs(speed - circular) < 1, $"Veyra moves at {speed / 1000:F1} km/s along its orbit");
}


Section("Economy");
{
    var eco = EconomyData.FromJson(File.ReadAllText(Path.Combine(root, "Data/Economy/halden_economy.json")), "halden_economy.json");
    var highport = new Market(eco.Markets.First(m => m.Id == "veyra_highport"), eco);
    var outpost = new Market(eco.Markets.First(m => m.Id == "ores_outpost"), eco);
    var food = eco.Commodity("food"); var ore = eco.Commodity("ore");
    Check(highport.AskPrice("food") < outpost.BidPrice("food") && outpost.AskPrice("ore") < highport.BidPrice("ore"),
          $"trade runs both ways: food {highport.AskPrice("food")} → {outpost.BidPrice("food")} cr/t, ore {outpost.AskPrice("ore")} → {highport.BidPrice("ore")} cr/t");
    Check(highport.AskPrice("food") > highport.BidPrice("food"), "the station charges more than it pays (spread)");

    var scarce = new Market(new MarketDefinition { Id = "m", Goods = { new GoodDefinition { Commodity = "food", Stock = 400, Target = 400, Capacity = 1000 } } }, eco);
    double atTarget = scarce.MidPrice("food");
    Check(Math.Abs(atTarget - food.BasePrice) < 1e-6, "at target stock the price is the base price");
    var empty = new Market(new MarketDefinition { Id = "m", Goods = { new GoodDefinition { Commodity = "food", Stock = 0, Target = 400, Capacity = 1000 } } }, eco);
    var glut = new Market(new MarketDefinition { Id = "m", Goods = { new GoodDefinition { Commodity = "food", Stock = 1000, Target = 400, Capacity = 1000 } } }, eco);
    Check(empty.MidPrice("food") == food.BasePrice * 3 && glut.MidPrice("food") < food.BasePrice, "scarcity raises the price (capped at 3×), a glut lowers it");

    var producing = new Market(eco.Markets.First(m => m.Id == "veyra_highport"), eco);
    double before = producing.Stock("food"), oreBefore = producing.Stock("ore");
    producing.Tick(3600);
    Check(Math.Abs(producing.Stock("food") - before - 18) < 1e-6 && Math.Abs(producing.Stock("ore") - (oreBefore - 25)) < 1e-6,
          "an hour of game time: food +18 t (30 made, 12 eaten), ore −25 t used");
    producing.Tick(3600 * 1000);
    Check(producing.Stock("ore") == 0 && producing.Stock("food") == 1200, "stock stays within [0, capacity]");

    var ship = NewShip();
    var account = new Account(5000);
    double dryMass = ship.Mass;
    long ask = highport.AskPrice("food");
    Check(Trade.Buy(highport, ship.Cargo, account, food, 2) == TradeResult.Ok, "buy 2 t of food at Highport");
    long paid = 5000 - account.Credits;
    Check(paid >= 2 * ask && paid <= 2 * highport.AskPrice("food") && highport.AskPrice("food") >= ask,
          $"paid {paid} cr: each tonne at the price the stock had as it was taken (ask {ask} → {highport.AskPrice("food")} cr/t)");
    Check(Math.Abs(ship.Cargo.Tonnes("food") - 2) < 1e-9 && Math.Abs(ship.Cargo.UsedM3 - 3.2) < 1e-9 && Math.Abs(ship.Mass - dryMass - 2000) < 0.5,
          "2 t of food: 3.2 m³ of the 8 m³ hold, and the ship is 2 t heavier");
    Check(Trade.Buy(highport, ship.Cargo, account, food, 4) == TradeResult.NotEnoughSpace && ship.Cargo.Tonnes("food") == 2, "another 4 t won't fit: nothing changes");
    Check(Trade.Buy(highport, ship.Cargo, new Account(10), food, 1) == TradeResult.NotEnoughCredits, "can't buy without the credits");
    Check(Trade.Sell(outpost, ship.Cargo, account, food, 2) == TradeResult.Ok && ship.Cargo.Tonnes("food") == 0 && account.Credits > 5000,
          $"sold at the outpost: {account.Credits - 5000:+0;-0} cr profit on the run");
    Check(Trade.Sell(outpost, ship.Cargo, account, food, 1) == TradeResult.NotInHold, "can't sell what isn't in the hold");
    Check(Trade.Buy(outpost, ship.Cargo, account, ore, double.NaN) == TradeResult.BadAmount, "nonsense amounts are refused");
    Check(Throws(() => EconomyData.FromJson("""{"commodities":[{"id":"x","basePrice":1,"volumePerTonneM3":1}],"markets":[{"id":"m","goods":[{"commodity":"y","stock":0,"target":1,"capacity":1}]}]}""", "bad.json")),
          "a market trading an unknown commodity is rejected");
}


Section("Traders");
{
    var eco = EconomyData.FromJson(File.ReadAllText(Path.Combine(root, "Data/Economy/halden_economy.json")), "halden_economy.json");
    var markets = eco.Markets.ToDictionary(m => m.Id, m => new Market(m, eco));
    var drive = (LongRangeDriveDefinition)catalog.Get("hw_lr1_drive");
    double trip = LongRangeDrive.EstimateTripSeconds(drive, 2.3e11);
    var flown = NewShip().Drive!; flown.Engage(2.3e11);
    double left = 2.3e11, t = 0; while (flown.State != LongRangeDrive.DriveState.Idle) { left -= flown.Step(dt, left); t += dt; }
    Check(Math.Abs(trip - t) < 2, $"trip estimate {trip:F0} s matches flying it ({t:F0} s)");

    var trader = new Trader("Kessin Freight", "veyra_highport", 8, 4000, 600);
    double food0 = markets["veyra_highport"].Stock("food"), outFood0 = markets["ores_outpost"].Stock("food");
    trader.Tick(600, markets, eco, (_, _) => 150);
    string dest = trader.Destination ?? "";
    Check(trader.State == Trader.TraderState.Travelling && dest != "veyra_highport" && markets.ContainsKey(dest) && trader.Hold.UsedM3 > 0,
          $"after turnaround it buys the most profitable cargo ({trader.Carrying}, {trader.Hold.UsedM3:F1} m³) for {dest}");
    long paid = 4000 - trader.Account.Credits;
    Check(paid > 0 && trader.Hold.FreeM3 < 2, $"spends {paid} cr filling the hold");
    trader.Tick(150, markets, eco, (_, _) => 150);
    Check(trader.State == Trader.TraderState.Docked && trader.Location == dest && trader.Hold.UsedM3 < 1e-9 && trader.Account.Credits > 4000,
          $"arrives, sells everything: {trader.Account.Credits - 4000:+0} cr on the run");
    bool movedStock = trader.Carrying == null && (markets["veyra_highport"].Stock("food") < food0 || markets["veyra_highport"].Stock("electronics") < 40 || markets["veyra_highport"].Stock("water") < 1000);
    Check(movedStock && markets[dest].Goods.Any(g => markets[dest].Stock(g.Commodity) > g.Stock),
          "real stock moved: Highport has less, the destination more");

    var flat = EconomyData.FromJson("""
        {"commodities":[{"id":"x","basePrice":100,"volumePerTonneM3":1}],
         "markets":[{"id":"a","goods":[{"commodity":"x","stock":100,"target":100,"capacity":200}]},{"id":"b","goods":[{"commodity":"x","stock":100,"target":100,"capacity":200}]}]}
        """, "flat.json");
    var flatMarkets = flat.Markets.ToDictionary(m => m.Id, m => new Market(m, flat));
    var waiting = new Trader("Idle", "a", 8, 4000, 600);
    waiting.Tick(600, flatMarkets, flat, (_, _) => 100);
    Check(waiting.State == Trader.TraderState.Docked && waiting.Hold.UsedM3 == 0 && waiting.SecondsLeft == Trader.IdleRetryS, "no margin anywhere: it waits and checks again later");

    // A day of traffic: six traders keep both markets away from their limits better than nobody trading.
    var busy = eco.Markets.ToDictionary(m => m.Id, m => new Market(m, eco));
    var quiet = eco.Markets.ToDictionary(m => m.Id, m => new Market(m, eco));
    var fleet = Enumerable.Range(0, 6).Select(i => new Trader($"T{i}", i % 2 == 0 ? "veyra_highport" : "ores_outpost", 8, 4000, 600)).ToList();
    for (int step = 0; step < 24 * 60; step++)
    {
        foreach (var m in busy.Values) m.Tick(60);
        foreach (var m in quiet.Values) m.Tick(60);
        foreach (var tr in fleet) tr.Tick(60, busy, eco, (_, _) => 150);
    }
    double Pinned(Dictionary<string, Market> ms) => ms.Values.Sum(m => m.Goods.Count(g => m.Stock(g.Commodity) <= 0.5 || m.Stock(g.Commodity) >= g.Capacity - 0.5));
    Check(fleet.All(tr => tr.Account.Credits > 4000) && Pinned(busy) <= Pinned(quiet),
          $"after a day the traders all made money ({string.Join(", ", fleet.Select(tr => tr.Account.Credits))}) and goods pinned at a limit: {Pinned(busy)} vs {Pinned(quiet)} without them");
}


Section("World save");
{
    var eco = EconomyData.FromJson(File.ReadAllText(Path.Combine(root, "Data/Economy/halden_economy.json")), "halden_economy.json");
    Dictionary<string, Market> Markets() => eco.Markets.ToDictionary(m => m.Id, m => new Market(m, eco));
    List<Trader> Traders() => eco.Traders.Select(t => new Trader(t.Name, t.Start, 8, eco.TraderCredits, eco.DockSeconds)).ToList();

    var markets = Markets(); var traders = Traders(); var account = new Account(5000); var ship = NewShip();
    Trade.Buy(markets["veyra_highport"], ship.Cargo, account, eco.Commodity("food"), 3);
    for (int i = 0; i < 90; i++) { foreach (var m in markets.Values) m.Tick(60); foreach (var t in traders) t.Tick(60, markets, eco, (_, _) => 150); }
    var save = new WorldSaveData { TimeS = 5400, ShipJson = ShipSave.Serialize(ship), Position = new[] { 1.6e11, 0, 2.2e7 }, DockedAt = "veyra_highport" };
    WorldSave.CaptureEconomy(save, markets, traders, account, ship.Cargo);
    var back = WorldSave.Deserialize(WorldSave.Serialize(save));

    var markets2 = Markets(); var traders2 = Traders(); var account2 = new Account(0); var ship2 = ShipSave.Deserialize(back.ShipJson, definition, catalog);
    WorldSave.RestoreEconomy(back, eco, markets2, traders2, account2, ship2.Cargo);
    Check(account2.Credits == account.Credits && Math.Abs(ship2.Cargo.Tonnes("food") - 3) < 1e-9 && Math.Abs(ship2.Mass - ship.Mass) < 0.5,
          $"credits ({account2.Credits:N0}) and cargo come back; the loaded ship is as heavy as the saved one");
    Check(markets.All(m => m.Value.Goods.All(g => Math.Abs(markets2[m.Key].Stock(g.Commodity) - m.Value.Stock(g.Commodity)) < 1e-9)), "every market's stock comes back");
    Check(traders.Zip(traders2).All(p => p.First.State == p.Second.State && p.First.Location == p.Second.Location && p.First.Destination == p.Second.Destination
                                        && Math.Abs(p.First.SecondsLeft - p.Second.SecondsLeft) < 1e-9 && p.First.Account.Credits == p.Second.Account.Credits
                                        && Math.Abs(p.First.Hold.UsedM3 - p.Second.Hold.UsedM3) < 1e-9),
          "every trader comes back mid-route: state, place, destination, time left, money, cargo");
    Check(back.DockedAt == "veyra_highport" && back.Position[0] == 1.6e11 && back.TimeS == 5400, "position, docking and game time come back");
    // Same future: both worlds tick on identically.
    for (int i = 0; i < 60; i++)
        foreach (var (ms, ts) in new[] { (markets, traders), (markets2, traders2) }) { foreach (var m in ms.Values) m.Tick(60); foreach (var t in ts) t.Tick(60, ms, eco, (_, _) => 150); }
    Check(traders.Zip(traders2).All(p => p.First.Account.Credits == p.Second.Account.Credits && p.First.Location == p.Second.Location),
          "a loaded world carries on exactly as the saved one would have");
    var wrong = WorldSave.Serialize(save).Replace($"\"version\": {WorldSave.CurrentVersion}", "\"version\": 99");
    Check(Throws(() => WorldSave.Deserialize(wrong)), "unknown save version rejected");
    var nan = WorldSave.Serialize(save).Replace("\"timeS\": 5400", "\"timeS\": -1");
    Check(Throws(() => WorldSave.Deserialize(nan)), "invalid numbers rejected");
    string good = WorldSave.Serialize(save);
    Check(Throws(() => WorldSave.Deserialize(good.Replace("\"cargo\": {", "\"cargo\": null, \"ignored\": {"))), "a null cargo record is rejected cleanly");
    Check(Throws(() => WorldSave.Deserialize(good.Replace("\"traders\": [", "\"traders\": null, \"ignored\": ["))), "a null trader list is rejected cleanly");
    Check(Throws(() => WorldSave.Deserialize(good.Replace("\"shipJson\": \"", "\"shipJson\": null, \"ignored\": \""))), "a null shipJson is rejected cleanly");
    Check(Throws(() => WorldSave.Deserialize(good.Replace("\"rocksCut\": {", "\"rocksCut\": null, \"ignored\": {"))), "a null rocksCut map is rejected cleanly");
    Check(Throws(() => WorldSave.Deserialize(good.Replace("\"rocksScanned\": {", "\"rocksScanned\": null, \"ignored\": {"))), "a null rocksScanned map is rejected cleanly");
    Check(Throws(() => WorldSave.Deserialize(good.Replace("\"location\": \"", "\"location\": null, \"ignored\": \""))), "a null trader location is rejected cleanly");
    var badContract = WorldSave.Serialize(new WorldSaveData
    {
        TimeS = 10, ShipJson = ShipSave.Serialize(ship),
        Contracts = new() { new ByteNOVA.Simulation.Contracts.Contract { Kind = ByteNOVA.Simulation.Contracts.ContractKind.Delivery, Amount = 2, Target = null!, Issuer = "halden_authority", Station = "veyra_highport" } },
    });
    Check(Throws(() => WorldSave.Deserialize(badContract)), "a contract without a target is rejected cleanly");
    var worldPath = Path.Combine(Path.GetTempPath(), "bytenova-world-load-" + Guid.NewGuid().ToString("N") + ".json");
    try
    {
        ShipSave.WriteAtomic(worldPath, good);
        ShipSave.WriteAtomic(worldPath, good);
        File.WriteAllText(worldPath, good.Replace("\"cargo\": {", "\"cargo\": null, \"ignored\": {"));
        Check(WorldSave.Load(worldPath).TimeS == save.TimeS, "a damaged world save falls back to the backup instead of crashing");
    }
    finally { foreach (var f in new[] { worldPath, worldPath + ".bak", worldPath + ".tmp" }) if (File.Exists(f)) File.Delete(f); }
}


Section("Pirate raids");
{
    var eco = EconomyData.FromJson(File.ReadAllText(Path.Combine(root, "Data/Economy/halden_economy.json")), "halden_economy.json");
    var zone = eco.RaidZones[0];
    var den = new UniversePosition(zone.Center[0], zone.Center[1], zone.Center[2]);
    Check(zone.Covers(den + new Vector3(-50000, 0, 0), den + new Vector3(50000, 0, 0)), "a route straight through the den is covered");
    Check(!zone.Covers(den + new Vector3(-50000, 0, 40000), den + new Vector3(50000, 0, 40000)), "a route passing 40 km off isn't");

    Dictionary<string, Market> Fresh() => eco.Markets.ToDictionary(m => m.Id, m => new Market(m, eco));
    var raidedMarkets = Fresh();
    var victim = new Trader("Victim", "veyra_highport", 8, 4000, 600);
    victim.Tick(600, raidedMarkets, eco, (_, _) => 150, (_, _) => 0.0, (_, _) => true); // a raid it didn't see coming
    string to = victim.Destination!;
    double before = raidedMarkets[to].Stock(victim.Carrying!);
    string good = victim.Carrying!;
    long spent = 4000 - victim.Account.Credits;
    victim.Tick(150, raidedMarkets, eco, (_, _) => 150, (_, _) => 0.0, (_, _) => true);
    Check(victim.TimesRaided == 1 && victim.Hold.UsedM3 == 0 && victim.Account.Credits == 4000 - spent && raidedMarkets[to].Stock(good) <= before,
          $"raided on the way: {spent} cr of {good} lost, nothing delivered");
    var safe = new Trader("Victim", "veyra_highport", 8, 4000, 600);
    var safeMarkets = Fresh();
    safe.Tick(600, safeMarkets, eco, (_, _) => 150, (_, _) => 0.0);
    safe.Tick(150, safeMarkets, eco, (_, _) => 150, (_, _) => 0.0);
    Check(safe.TimesRaided == 0 && safe.Account.Credits > 4000, "a safe route delivers and pays");

    int Raids(int seedRuns)
    {
        var t = new Trader("Same Name", "kessin_claim", 8, 4000, 600);
        var m = Fresh();
        for (int i = 0; i < seedRuns; i++) t.Tick(900, m, eco, (_, _) => 150, (_, _) => 0.3);
        return t.TimesRaided;
    }
    Check(Raids(400) == Raids(400), "raids are deterministic for a given trader");
}


Section("Player fleet");
{
    var eco = EconomyData.FromJson(File.ReadAllText(Path.Combine(root, "Data/Economy/halden_economy.json")), "halden_economy.json");
    var markets = eco.Markets.ToDictionary(m => m.Id, m => new Market(m, eco));
    var wallet = new Account(10000);
    var mine = new Trader("Your Kestrel 1", "veyra_highport", 8, wallet, 600, playerOwned: true);
    mine.Tick(600, markets, eco, (_, _) => 150);
    Check(mine.State == Trader.TraderState.Travelling && wallet.Credits < 10000, $"a fleet trader buys its cargo with the player's credits ({10000 - wallet.Credits} cr)");
    long afterBuy = wallet.Credits;
    mine.Tick(150, markets, eco, (_, _) => 150);
    Check(wallet.Credits > 10000, $"and its sale pays the player back with profit ({wallet.Credits - 10000:+0} cr)");
    var save = new WorldSaveData { ShipJson = ShipSave.Serialize(NewShip()) };
    WorldSave.CaptureEconomy(save, markets, new[] { mine }, wallet, new CargoHold(8));
    var back = WorldSave.Deserialize(WorldSave.Serialize(save));
    Check(back.Traders.Single().PlayerOwned, "the save remembers which traders are the player's");
    Check(back.Traders.Single().Model == "kestrel_mk1", "a trader with no model given flies a Kestrel");
    var tug = new Trader("Your Bollard 1", "veyra_highport", 26, wallet, 600, playerOwned: true) { Model = "ruddock_bollard" };
    WorldSave.CaptureEconomy(save, markets, new[] { tug }, wallet, new CargoHold(8));
    string json = WorldSave.Serialize(save);
    Check(WorldSave.Deserialize(json).Traders.Single().Model == "ruddock_bollard", "the save keeps a fleet ship's model");
    var old = System.Text.Json.Nodes.JsonNode.Parse(json)!;
    Check(old["traders"]![0]!.AsObject().Remove("model") && WorldSave.Deserialize(old.ToJsonString()).Traders.Single() is { Model: null, PlayerOwned: true },
          "a save from before models still loads (no model: the game makes it a Kestrel)");
    var names = Directory.GetFiles(Path.Combine(root, "Data/Ships"), "*.json").Select(f => ShipDefinition.FromJson(File.ReadAllText(f), f).Model).ToDictionary(m => m, m => Shipyard.FleetName(m, Array.Empty<string>()));
    Check(names["Kestrel Mk I"] == "Your Kestrel 1" && names["IM-21 Barbican"] == "Your Barbican 1" && names["Petrel GS-1"] == "Your Petrel 1" && names.Values.Distinct().Count() == names.Count,
          $"fleet ships are named after their model ({string.Join(", ", names.Values)})");
    Check(Shipyard.FleetName("Tinker", new[] { "Your Tinker 1", "Your Tinker 3", "Your Kestrel 2" }) == "Your Tinker 2", "with the first number that is free");
}

Section("Revival after death (TD-066)");
{
    var eco = EconomyData.FromJson(File.ReadAllText(Path.Combine(root, "Data/Economy/halden_economy.json")), "halden_economy.json");
    var markets = eco.Markets.ToDictionary(m => m.Id, m => new Market(m, eco));
    var wallet = new Account(5000);
    var none = Revival.Decide(null, markets, Array.Empty<Trader>(), eco);
    Check(none.Station == Revival.HomeStation && none.FleetShip == null && none.Fee == eco.MedicalFee + eco.InsuranceDeductible,
          $"never docked: wake at the home station, insured replacement, billed {none.Fee} cr");
    Check(Revival.Decide("no_such_station", markets, Array.Empty<Trader>(), eco).Station == Revival.HomeStation, "an unknown station falls back to home");
    var claim = new Trader("Your Kestrel 1", "kessin_claim", 8, wallet, 600, playerOwned: true);
    var away = new Trader("Your Kestrel 2", "veyra_highport", 8, wallet, 600, playerOwned: true);
    var there = Revival.Decide("kessin_claim", markets, new[] { away, claim }, eco);
    Check(there.Station == "kessin_claim" && there.FleetShip == claim && there.Fee == eco.MedicalFee,
          "wake where last docked; the fleet ship docked there is taken, only the infirmary bills");
    claim.Tick(600, markets, eco, (_, _) => 150); // it leaves on a trade run
    Check(claim.State == Trader.TraderState.Travelling && Revival.Decide("kessin_claim", markets, new[] { claim }, eco).FleetShip == null,
          "a fleet ship out on a run isn't there to take");
    var independent = new Trader("Independent", "kessin_claim", 8, 4000, 600);
    Check(Revival.Decide("kessin_claim", markets, new[] { independent }, eco).FleetShip == null, "someone else's ship is never taken");

    // Older saves, written the way their versions wrote them.
    var current = WorldSave.Serialize(new WorldSaveData { ShipJson = AnyShip.Json, DockedAt = "ores_outpost" });
    string Old(int version, string wrecks = "[]") => current.Replace($"\"version\": {WorldSave.CurrentVersion}", $"\"version\": {version}").Replace("\"lastDockedAt\": null,", "")
        .Replace("\"derelicts\": []", version >= 3 ? $"\"lastDockedAt\": \"kessin_claim\", \"wrecks\": {wrecks}" : "\"x\": 0");
    var v2 = WorldSave.Deserialize(Old(2));
    var v1 = WorldSave.Deserialize(Old(1));
    Check(new[] { v1, v2 }.All(s => s.Version == WorldSave.CurrentVersion && s.LastDockedAt == "ores_outpost" && s.Derelicts.Count == 0),
          "v1 and v2 saves migrate: the player last docked where the save was docked, no wrecks");
    var v3 = WorldSave.Deserialize(Old(3, "[[1.6e11, 0, 2.2e7, 0, 0, 0, 1]]"));
    var v4 = WorldSave.Deserialize(Old(4, "[[1.6e11, 0, 2.2e7, 0, 0, 0, 1]]"));
    Check(new[] { v3, v4 }.All(s => s.Version == WorldSave.CurrentVersion && s.LastDockedAt == "kessin_claim" && s.Wrecks == null && s.Derelicts.Single() is { } d && d.Position[0] == 1.6e11
          && d.Rotation[3] == 1 && d.Velocity.All(v => v == 0) && d.Cargo.Count == 0), "v3 and v4 wrecks migrate to v5 derelicts: at rest, hold empty");
    Check(Throws(() => WorldSave.Deserialize(Old(4, "[[1, 2]]"))), "a malformed older wreck is rejected");
}

Section("Salvage and boarding (TD-075)");
{
    var eco = EconomyData.FromJson(File.ReadAllText(Path.Combine(root, "Data/Economy/halden_economy.json")), "halden_economy.json");
    var wreckHold = new CargoHold(8);
    var account = new Account(1_000_000);
    var market = new Market(eco.Markets.First(m => m.Id == "veyra_highport"), eco);
    Trade.Buy(market, wreckHold, account, eco.Commodity("food"), 1.2);
    var first = Salvage.TakeCrate(wreckHold, eco);
    Check(first is { Good: "food", Tonnes: Salvage.CrateTonnes } && Math.Abs(wreckHold.Tonnes("food") - 0.7) < 1e-9, "a crate is 0.5 t taken from the hold");
    Salvage.TakeCrate(wreckHold, eco);
    var last = Salvage.TakeCrate(wreckHold, eco);
    Check(last is { Tonnes: var t } && Math.Abs(t - 0.2) < 1e-9 && Salvage.TakeCrate(wreckHold, eco) == null, "the last crate holds what's left; then nothing");
    var own = new CargoHold(eco.Commodity("food").VolumePerTonneM3 * 0.6);
    Check(Salvage.Stow(own, first!.Value, eco) && !Salvage.Stow(own, first.Value, eco) && Math.Abs(own.Tonnes("food") - 0.5) < 1e-9,
          "a crate stows only where it fits; a full hold refuses it unchanged");

    var whole = NewShip();
    Check(!Salvage.Adrift(whole), "a working ship can't be boarded");
    var noEngine = NewShip(); Slot(noEngine, "main_engine").Damage(1e9f);
    var noReactor = NewShip(); Slot(noReactor, "reactor").Damage(1e9f);
    var wrecked = NewShip(); wrecked.ApplyDamage(1e9f);
    Check(Salvage.Adrift(noEngine) && Salvage.Adrift(noReactor) && Salvage.Adrift(wrecked) && !noEngine.Destroyed,
          "a ship is adrift with its engine or its reactor gone (hull still whole), or wrecked");

    var pack = new ManeuveringPack();
    var dvFree = pack.Step(new Vector3(0, 0, -1), Quaternion.Identity, Vector3.Zero, false, Vector3.Zero, 1f).Length();
    var loaded = new ManeuveringPack { LoadKg = 500f };
    var dvLoaded = loaded.Step(new Vector3(0, 0, -1), Quaternion.Identity, Vector3.Zero, false, Vector3.Zero, 1f).Length();
    float k = ManeuveringPack.SuitedMassKg / (ManeuveringPack.SuitedMassKg + 500f);
    Check(Math.Abs(dvLoaded - dvFree * k) < 1e-4 && Math.Abs((loaded.DeltaVCapacityMps - loaded.RemainingDeltaV) - dvFree) < 1e-3,
          $"carrying 500 kg the suit accelerates {dvLoaded:F2} instead of {dvFree:F2} m/s², on the same gas");

    var factions = FactionData.FromJson(File.ReadAllText(Path.Combine(root, "Data/Factions/halden_factions.json")), "halden_factions.json");
    var rep = new Reputation(factions);
    rep.PlayerRobbed("traders");
    double tradersAfter = rep.Standing("traders");
    rep.PlayerRobbed("pirates");
    rep.PlayerRobbed(Reputation.Player);
    Check(tradersAfter < 0 && rep.Standing("halden_authority") < 0 && rep.Standing("traders") == tradersAfter,
          $"robbing a trader costs standing with traders ({tradersAfter}) and the Authority; robbing pirates or your own wreck doesn't");

    var save = new WorldSaveData { ShipJson = AnyShip.Json, Derelicts = { new() { Position = new[] { 1.6e11, 0, 2.2e7 }, Velocity = new[] { 2f, 0, 0 }, Cargo = { ["food"] = 0.7 } } } };
    var back = WorldSave.Deserialize(WorldSave.Serialize(save));
    Check(back.Derelicts.Single() is { } dd && dd.Velocity[0] == 2f && dd.Cargo["food"] == 0.7, "a derelict's drift and cargo survive a save");
    Check(Throws(() => WorldSave.Deserialize(WorldSave.Serialize(save).Replace("\"food\": 0.7", "\"food\": -1"))), "negative derelict cargo is rejected");
}

Section("AI wrecks, pirate loot, floating crates (TD-081)");
{
    var eco = EconomyData.FromJson(File.ReadAllText(Path.Combine(root, "Data/Economy/halden_economy.json")), "halden_economy.json");
    var stash = new CargoHold(1e6);
    var hold = new CargoHold(4);
    var rng = new Random(7);
    Salvage.StockPirate(hold, stash, eco, rng);
    double own = hold.Goods.Sum(hold.Tonnes);
    Check(hold.Goods.Count() == 1 && eco.PirateLoot.Goods.Contains(hold.Goods.Single()) && own >= eco.PirateLoot.MinTonnes - 1e-9 && own <= eco.PirateLoot.MaxTonnes + 1e-9,
          $"with nothing stolen a pirate carries a little of its own ({own:F2} t {hold.Goods.Single()})");

    var markets = eco.Markets.ToDictionary(m => m.Id, m => new Market(m, eco));
    var victim = new Trader("Victim", "veyra_highport", 8, 4000, 600);
    victim.Tick(600, markets, eco, (_, _) => 150, (_, _) => 0.0, (_, _) => true); // a certain raid
    string good = victim.Carrying!;
    double carried = victim.Hold.Tonnes(good);
    victim.Tick(150, markets, eco, (_, _) => 150, (_, _) => 0.0, (_, _) => true);
    Check(victim.TimesRaided == 1 && Math.Abs(victim.Stolen[good] - carried) < 1e-9, $"a raid records what it took ({carried:F1} t {good})");
    foreach (var (id, t) in victim.Stolen) stash.Add(eco.Commodity(id), t);
    var small = new CargoHold(eco.Commodity(good).VolumePerTonneM3 * 2);
    Salvage.StockPirate(small, stash, eco, rng);
    Check(Math.Abs(small.Tonnes(good) - Math.Min(2, carried)) < 1e-9 && Math.Abs(stash.Tonnes(good) - Math.Max(0, carried - 2)) < 1e-9 && small.FreeM3 >= -1e-9,
          "the next pirate loads the stolen goods first, as much as fits; the rest stays in the den");

    var save = new WorldSaveData
    { ShipJson = AnyShip.Json,
        Derelicts = { new() { Faction = "pirates", AgeS = 120, Cargo = { ["food"] = 1 } } },
        Crates = { new() { Position = new[] { 1.0, 2, 3 }, Velocity = new[] { 0.5f, 0, 0 }, Good = "food", Tonnes = 0.5 } },
    };
    var back = WorldSave.Deserialize(WorldSave.Serialize(save));
    Check(back.Derelicts.Single() is { Faction: "pirates", AgeS: 120 } && back.Crates.Single() is { Good: "food", Tonnes: 0.5 } c && c.Velocity[0] == 0.5f,
          "AI wrecks (faction, age) and floating crates survive a save");
    var v5 = WorldSave.Deserialize(WorldSave.Serialize(new WorldSaveData { ShipJson = AnyShip.Json, Derelicts = { new() } }).Replace($"\"version\": {WorldSave.CurrentVersion}", "\"version\": 5")
        .Replace("\"crates\": []", "\"x\": 0").Replace("\"faction\": \"player\",", ""));
    Check(v5.Version == WorldSave.CurrentVersion && v5.Crates.Count == 0 && v5.Derelicts.Single().Faction == Reputation.Player, "a v5 save migrates: its wrecks were the player's, no crates");
    Check(Throws(() => WorldSave.Deserialize(WorldSave.Serialize(save).Replace("\"tonnes\": 0.5", "\"tonnes\": 0"))), "an empty crate is rejected");
}

Section("Factions and reputation");
{
    var data = FactionData.FromJson(File.ReadAllText(Path.Combine(root, "Data/Factions/halden_factions.json")), "halden_factions.json");
    var eco = EconomyData.FromJson(File.ReadAllText(Path.Combine(root, "Data/Economy/halden_economy.json")), "halden_economy.json");
    var rep = new Reputation(data);
    Check(eco.Markets.All(m => rep.MarketOwner(m.Id) != null) && data.Factions.SelectMany(f => f.Markets).All(id => eco.Markets.Any(m => m.Id == id)),
          "every station belongs to a faction, and every faction station exists");
    Check(rep.AreHostile(Reputation.Player, "pirates") && rep.AreHostile("pirates", Reputation.Player) && rep.AreHostile("pirates", "traders"),
          "pirates are hostile to the player and to traders");
    Check(!rep.AreHostile(Reputation.Player, "traders") && !rep.AreHostile("traders", "halden_authority") && !rep.AreHostile("pirates", "pirates"),
          "traders, the authority and the player start neutral; a faction never fights itself");
    Check(!rep.AreHostile(Reputation.Player, "independent") && !rep.AreHostile("independent", "pirates"), "a faction not in the data is neutral to all");

    double authority = rep.Standing("halden_authority");
    rep.PlayerDestroyed("pirates", 5);
    Check(rep.Standing("halden_authority") > authority && rep.Standing("traders") > 0, "a pirate destroyed raises standing with the authority and traders");
    rep.PlayerRescued("traders");
    double traders = rep.Standing("traders");
    Check(traders > 2, $"a rescued trader raises standing with traders ({traders:F0})");

    Check(rep.PlayerAttacked("traders", 1, 0) && !rep.PlayerAttacked("traders", 1, 30), "a burst of fire on one ship counts as one attack");
    Check(!rep.AreHostile(Reputation.Player, "traders"), "one attack on a trader is not war");
    rep.PlayerAttacked("traders", 1, 90);
    rep.PlayerAttacked("traders", 2, 90);
    Check(rep.AreHostile(Reputation.Player, "traders") && rep.AreHostile("traders", Reputation.Player), $"keep attacking traders and they turn hostile ({rep.Standing("traders"):F0})");
    for (int i = 0; i < 50; i++) rep.PlayerDestroyed("traders", 10 + i);
    Check(rep.Standing("traders") == Reputation.Min && rep.Standing("halden_authority") == Reputation.Min, "standing is clamped at -100");

    var save = new WorldSaveData { ShipJson = AnyShip.Json, Standings = rep.Capture() };
    var back = WorldSave.Deserialize(WorldSave.Serialize(save));
    var rep2 = new Reputation(data);
    rep2.Restore(back.Standings);
    Check(data.Factions.All(f => rep2.Standing(f.Id) == rep.Standing(f.Id)), "standings survive a world save round trip");
    var v1 = WorldSave.Serialize(new WorldSaveData { ShipJson = AnyShip.Json }).Replace($"\"version\": {WorldSave.CurrentVersion}", "\"version\": 1").Replace("\"standings\": {}", "\"x\": 0");
    var migrated = WorldSave.Deserialize(v1);
    var rep3 = new Reputation(data);
    rep3.Restore(migrated.Standings);
    Check(migrated.Version == WorldSave.CurrentVersion && migrated.Standings.Count == 0 && rep3.AreHostile(Reputation.Player, "pirates") && rep3.Standing("traders") == 0,
          "a v1 save (no standings) loads as current with the faction data's start standings");
    Check(Throws(() => FactionData.FromJson("{\"factions\":[{\"id\":\"a\",\"hostileTo\":[\"b\"]}]}", "bad")), "a hostile-to on an unknown faction is rejected");
}

Section("Authority patrols");
{
    var route = new PatrolRoute(new[] { Vector3.Zero, new Vector3(0, 0, -10000), new Vector3(5000, 0, -10000) });
    var order = new List<int>();
    var at = Vector3.Zero;
    for (int i = 0; i < 6; i++) { at = route.Next(at); order.Add(route.Index); }
    Check(string.Join(",", order) == "1,2,1,0,1,2", $"a route is flown back and forth ({string.Join(",", order)})");
    Check(route.Next(new Vector3(0, 0, -5000)) == new Vector3(5000, 0, -10000) && route.Index == 2, "far from the next point the target holds");
    Check(MathF.Abs(route.DistanceFrom(new Vector3(800, 0, -5000)) - 800) < 1e-3f, "leash distance is to the nearest leg, not the nearest point");
    Check(MathF.Abs(route.DistanceFrom(new Vector3(0, 0, 3000)) - 3000) < 1e-3f, "beyond the route's end it is the distance to the end");
    Check(new PatrolRoute(new[] { Vector3.One }).Next(Vector3.One) == Vector3.One, "a one-point route holds its point");

    var data = FactionData.FromJson(File.ReadAllText(Path.Combine(root, "Data/Factions/halden_factions.json")), "halden_factions.json");
    var rep = new Reputation(data);
    Check(rep.AreHostile("halden_authority", "pirates") && !rep.AreHostile("halden_authority", Reputation.Player), "the authority fights pirates, not a player in good standing");
    Check(rep.Attitude("pirates") == "HOSTILE" && rep.Attitude("halden_authority") == "NEUTRAL" && rep.Attitude("unknown") == "NEUTRAL", "labels: pirates HOSTILE, authority NEUTRAL at the start");
    for (int i = 0; i < 7; i++) rep.PlayerDestroyed("pirates", i);
    Check(rep.Attitude("halden_authority") == "FRIENDLY", $"seven pirates destroyed: the authority is FRIENDLY ({rep.Standing("halden_authority"):F0})");
    rep.PlayerAttacked("halden_authority", 50, 0); rep.PlayerAttacked("halden_authority", 50, 100); rep.PlayerAttacked("halden_authority", 50, 200);
    Check(rep.AreHostile("halden_authority", Reputation.Player) && rep.Attitude("halden_authority") == "HOSTILE",
          $"keep firing on a patrol and the authority turns hostile ({rep.Standing("halden_authority"):F0})");
}

Section("Mining (TD-073)");
{
    var belt = BeltDefinition.FromJson(File.ReadAllText(Path.Combine(root, "Data/Asteroids/kessin_belt.json")), "kessin_belt.json");
    Check(Throws(() => BeltDefinition.FromJson("{\"densityKgPerM3\": 2700, \"yields\": [{\"commodity\": \"ore\", \"minFraction\": 0.6, \"maxFraction\": 0.7}, {\"commodity\": \"water\", \"minFraction\": 0.3, \"maxFraction\": 0.4}]}", "b.json"))
          && Throws(() => BeltDefinition.FromJson("{\"densityKgPerM3\": 0}", "b.json")), "belt data that adds up past the whole rock, or has no density, is rejected");
    var eco = EconomyData.FromJson(File.ReadAllText(Path.Combine(root, "Data/Economy/halden_economy.json")), "halden_economy.json");
    Check(belt.Yields.All(y => eco.Commodities.Any(c => c.Id == y.Commodity)), "the belt yields commodities the economy trades (ore, water)");

    var volumes = new[] { RockField.EllipsoidVolume(3, 2, 2.5), RockField.EllipsoidVolume(40, 30, 50), 1.0 };
    var field = new RockField(belt, 1337, volumes);
    var again = new RockField(belt, 1337, volumes);
    var other = new RockField(belt, 7, volumes);
    var r0 = field.Rocks[0];
    Check(MathF.Abs((float)(r0.InitialMassKg - volumes[0] * 2700)) < 1f && field.Rocks.Zip(again.Rocks).All(p => p.First.Fractions.SequenceEqual(p.Second.Fractions))
          && !field.Rocks.Zip(other.Rocks).All(p => p.First.Fractions.SequenceEqual(p.Second.Fractions))
          && field.Rocks.All(r => r.Fractions["ore"] is >= 0.08f and <= 0.45f && r.Fractions["water"] is >= 0f and <= 0.12f),
          $"each rock's mass is volume × density ({r0.InitialMassKg / 1000:F0} t) and its make-up is the same every time for a seed (ore {r0.Fractions["ore"]:P0}, water {r0.Fractions["water"]:P0})");

    var s = NewShip(); var b = new Body();
    s.MiningLaserOn = true;
    Fly(s, b, idle, true, 1f);
    Check(s.LaserCutKgPerS == 0f && s.LaserBeamW == 0f, "in Flight mode the trigger doesn't fire the mining laser");
    float heatOff = NewShipHeatIn();
    Check(s.SetMode(ShipMode.Mining) && !s.TryFire(s.Weapons[0]), "Mining mode: weapons safe");
    Fly(s, b, idle, true, 1f);
    float expected = 1e6f * 0.4f / 250_000f;
    Check(MathF.Abs(s.LaserCutKgPerS - expected) < 1e-3f && s.Power.TierDemand(PowerTier.Systems) >= 1e6f,
          $"Mining mode, trigger held: 1 MW from the Systems tier, a 400 kW beam frees {s.LaserCutKgPerS:F2} kg/s of rock");
    Check(MathF.Abs(s.Thermal.HeatIn - heatOff - (1e6f - s.LaserBeamW + 1e6f * (1f / ShipReactorEfficiency(s) - 1f))) < 0.02f * 1e6f,
          $"the beam's 400 kW leaves the ship; the other 600 kW and the reactor's losses heat it (+{(s.Thermal.HeatIn - heatOff) / 1000:F0} kW)");
    var hurt = NewShip(); hurt.SetMode(ShipMode.Mining); hurt.MiningLaserOn = true;
    Slot(hurt, "mining_laser").SetIntegrity(Slot(hurt, "mining_laser").Definition.Integrity * 0.25f);
    var hb = new Body(); Fly(hurt, hb, idle, true, 0.1f);
    Check(MathF.Abs(hurt.LaserCutKgPerS - expected * 0.5f) < 1e-3f, "a laser at 25 % health cuts at half rate");

    var hold = new CargoHold(8);
    double before = r0.MassKg;
    var loaded = field.Cut(0, 100, hold, eco.Commodity);
    Check(MathF.Abs((float)(before - r0.MassKg) - 100f) < 1e-3f && Math.Abs(hold.Tonnes("ore") * 1000 - 100.0 * r0.Fractions["ore"]) < 1e-6
          && Math.Abs(loaded["water"] - 100.0 * r0.Fractions["water"]) < 1e-6 && MathF.Abs(hold.MassKg - (float)(loaded["ore"] + loaded["water"])) < 1e-3f,
          $"cutting 100 kg loads its ore ({loaded["ore"]:F0} kg) and ice ({loaded["water"]:F1} kg) into the hold with their mass; the waste stays behind");
    var tiny = field.Rocks[2];
    field.Cut(2, 1e9, new CargoHold(1000), eco.Commodity);
    Check(tiny.Depleted && tiny.SizeScale == 0f && field.Cut(2, 10, new CargoHold(1000), eco.Commodity).Count == 0, "a rock cut away to nothing is gone, and gives no more");
    var full = new CargoHold(0.001);
    field.Cut(1, 1e6, full, eco.Commodity);
    Check(full.FreeM3 >= -1e-9 && full.UsedM3 > 0.0009, $"a full hold stops the cut ({full.UsedM3 * 1000:F2} of 1 l)");
    var saved = field.CaptureCut();
    var restored = new RockField(belt, 1337, volumes);
    restored.RestoreCut(saved);
    Check(saved.Count == 3 && restored.Rocks.Zip(field.Rocks).All(p => Math.Abs(p.First.MassKg - p.Second.MassKg) < 1e-6)
          && Throws(() => restored.RestoreCut(new Dictionary<int, double> { [99] = 1 })),
          "depletion round trip: only cut rocks are recorded; a record for a rock that doesn't exist is rejected");

    var markets = eco.Markets.ToDictionary(m => m.Id, m => new Market(m, eco));
    var account = new Account(0);
    double ore = hold.Tonnes("ore");
    Check(Trade.Sell(markets["ores_outpost"], hold, account, eco.Commodity("ore"), ore) == TradeResult.Ok && account.Credits > 0 && hold.Tonnes("ore") < 1e-9,
          $"the mined ore sells at the Ores Mining Outpost ({ore * 1000:F0} kg for {account.Credits} cr)");

    var world = new WorldSaveData { ShipJson = AnyShip.Json, RocksCut = { ["kessin_belt"] = saved }, RocksScanned = { ["kessin_belt"] = new() { 0, 1 } } };
    var worldBack = WorldSave.Deserialize(WorldSave.Serialize(world));
    Check(worldBack.Version == WorldSave.CurrentVersion && worldBack.RocksCut["kessin_belt"].Count == 3 && Math.Abs(worldBack.RocksCut["kessin_belt"][0] - saved[0]) < 1e-9
          && worldBack.RocksScanned["kessin_belt"].SequenceEqual(new[] { 0, 1 }),
          "the world save keeps cut and scanned rocks");
    var v3 = WorldSave.Serialize(new WorldSaveData { ShipJson = AnyShip.Json }).Replace($"\"version\": {WorldSave.CurrentVersion}", "\"version\": 3").Replace("\"rocksCut\": {}", "\"x\": 0");
    var fromV3 = WorldSave.Deserialize(v3);
    Check(fromV3.Version == WorldSave.CurrentVersion && fromV3.RocksCut.Count == 0, "a v3 save migrates up the chain with untouched rocks");
}

Section("Production chains (TD-076)");
{
    var eco = EconomyData.FromJson(File.ReadAllText(Path.Combine(root, "Data/Economy/halden_economy.json")), "halden_economy.json");
    Dictionary<string, Market> Fresh() => eco.Markets.ToDictionary(m => m.Id, m => new Market(m, eco));
    var markets = Fresh();
    var outpost = markets["ores_outpost"];
    double ore0 = outpost.Stock("ore"), metal0 = outpost.Stock("metal");
    long metalBid0 = outpost.BidPrice("metal");
    outpost.Tick(3600);
    Check(Math.Abs(outpost.Stock("metal") - metal0 - 6) < 1e-6 && Math.Abs(outpost.Stock("ore") - ore0 - (45 - 12)) < 1e-6
          && outpost.Status("smelter") == RecipeStatus.Running && Math.Abs(outpost.ActualCyclesPerHour("smelter") - 6) < 1e-6,
          $"an hour at the Ores Mining Outpost: the smelter turns 12 t of ore into 6 t of metal (ore {ore0:F0} → {outpost.Stock("ore"):F0} t with the mines' 45 t)");
    Check(outpost.BidPrice("metal") < metalBid0, $"more metal in stock, lower price there ({metalBid0} → {outpost.BidPrice("metal")} cr/t)");

    var highport = markets["veyra_highport"];
    double hm = highport.Stock("metal"), he = highport.Stock("electronics"), hw = highport.Stock("water");
    highport.Tick(3600);
    Check(Math.Abs(highport.Stock("metal") - (hm - 4 - 2)) < 1e-6 && Math.Abs(highport.Stock("electronics") - (he + 1.5 - 0.5 + 0.5)) < 1e-6
          && Math.Abs(highport.Stock("water") - (hw + 40 - 24 - 1)) < 1e-6,
          "an hour at Highport: the electronics fab takes 2 t of metal and 1 t of water for 0.5 t of electronics");
    highport.Tick(3600 * 30); // metal runs out
    double eStarved = highport.Stock("electronics");
    highport.Tick(3600);
    Check(highport.Stock("metal") < 1e-9 && highport.Status("electronics_fab") == RecipeStatus.Starved && Math.Abs(highport.Stock("electronics") - eStarved - (1.5 - 0.5)) < 1e-6,
          "no metal, no fab: Highport's electronics output falls to its other sources (it's starved)");
    Trade.Sell(highport, CargoHoldWith(eco, "metal", 20), new Account(0), eco.Commodity("metal"), 20);
    highport.Tick(3600);
    Check(highport.Status("electronics_fab") == RecipeStatus.Running && highport.Stock("metal") > 0, "hauling in 20 t of metal restarts the fab");

    var full = Fresh()["ores_outpost"];
    full.Tick(3600 * 200); // metal piles up to capacity
    Check(full.Stock("metal") >= 600 - 1e-6 && full.Status("smelter") == RecipeStatus.Full, "metal store full: the smelter stops (and the ore piles up instead)");
    var a = Fresh()["ores_outpost"]; var b2 = Fresh()["ores_outpost"];
    a.Tick(3600);
    for (int i = 0; i < 3600; i++) b2.Tick(1);
    Check(Math.Abs(a.Stock("metal") - b2.Stock("metal")) < 1e-6 && Math.Abs(a.Stock("ore") - b2.Stock("ore")) < 1e-6, "one hour at once = 3,600 one-second ticks");

    string json = File.ReadAllText(Path.Combine(root, "Data/Economy/halden_economy.json"));
    string Recipe(Action<System.Text.Json.Nodes.JsonObject> change)
    {
        var root2 = System.Text.Json.Nodes.JsonNode.Parse(json)!.AsObject();
        var smelter = root2["markets"]!.AsArray().First(m => (string)m!["id"]! == "ores_outpost")!["recipes"]![0]!.AsObject();
        change(smelter);
        return root2.ToJsonString();
    }
    Check(Throws(() => EconomyData.FromJson(Recipe(r => r["inputs"] = new System.Text.Json.Nodes.JsonObject { ["gold"] = 2 }), "e.json"))
          && Throws(() => EconomyData.FromJson(Recipe(r => r["cyclesPerHour"] = 0), "e.json"))
          && EconomyData.FromJson(Recipe(_ => { }), "e.json").Markets.Count == 6,
          "a recipe using a good its market doesn't trade (gold), or with no rate, is rejected");
}

Section("Co-op snapshots (TD-077)");
{
    var snap = new ByteNOVA.Networking.Replication.ShipSnapshot
    {
        HostTimeS = 12.5, SystemTimeS = 4567.25, Position = new[] { 3.9e11, -12.25, 6.7e8 }, Rotation = new[] { 0f, 0.6f, 0f, 0.8f },
        Velocity = new[] { 1f, 2f, 3f }, AngularVelocity = new[] { 0.1f, 0f, 0f }, Hull = 900f, Shield = 300f, Capacitor = 1e5f, Propellant = 3000f,
        TemperatureK = 300f, PowerSupplyW = 2e6f, TierDemandW = new[] { 1f, 2f, 3f, 4f }, PowerOrder = new byte[] { 0, 2, 1, 3 }, Mode = 2,
        FlightAssist = true, Docked = true, ZoneAirKg = new[] { 13f, 59f }, DoorOpenFraction = new[] { 0.5f },
    };
    snap.Crew.Add(new(1, 0f, -0.1f, -4.6f, 0f, true));
    snap.Crew.Add(new(987654321, 0.8f, -0.1f, 2f, 1f, false));
    snap.Ships.Add(new(7, 1.25f, 2, 3, 0f, 0f, 0f, 1f, "res://Scenes/Ships/Kestrel.tscn", "res://Data/Ships/kestrel_mk1.json"));
    snap.Rounds.Add(new(10f, 0f, -300f, 0f, 0f, -1100f));
    snap.Missiles.Add(new(0f, 5f, -900f, 0f, 0f, -400f));
    snap.Fires.Add(new("shield", 0.6f, 2.5f));
    snap.Breaches.Add(new(1.55f, 0.2f, -1f, 0.006f));
    var bytes = snap.Encode();
    var back = ByteNOVA.Networking.Replication.ShipSnapshot.Decode(bytes);
    Check(back.Encode().SequenceEqual(bytes) && back.Position[0] == 3.9e11 && back.Crew[1].PeerId == 987654321 && !back.Crew[1].Visible
          && back.Ships[0].X == 1.25f && back.PowerOrder.SequenceEqual(new byte[] { 0, 2, 1, 3 }) && back.Docked
          && back.Ships[0].Scene.EndsWith("Kestrel.tscn") && back.Rounds[0].Vz == -1100f && back.Missiles.Count == 1 && back.Fires[0].Slot == "shield" && back.Breaches[0].AreaM2 == 0.006f,
          $"a snapshot survives the wire exactly ({bytes.Length} bytes; universe positions keep metre precision at 2.6 AU)");
    bool Rejects(byte[] data) { try { ByteNOVA.Networking.Replication.ShipSnapshot.Decode(data); return false; } catch (System.IO.InvalidDataException) { return true; } }
    var nan = (byte[])bytes.Clone(); BitConverter.GetBytes(double.NaN).CopyTo(nan, 1);
    var crowd = new ByteNOVA.Networking.Replication.ShipSnapshot();
    for (int i = 0; i < 300; i++) crowd.Ships.Add(new(i, 0, 0, 0, 0, 0, 0, 1));
    Check(Rejects(bytes[..^3]) && Rejects(bytes.Concat(new byte[] { 1 }).ToArray()) && Rejects(nan) && Rejects(Array.Empty<byte>())
          && Rejects(new byte[] { 99 }) && Rejects(crowd.Encode()),
          "malformed snapshots are rejected: truncated, trailing bytes, NaN, empty, unknown format, too many entries");
    var textSnap = new ByteNOVA.Networking.Replication.ShipSnapshot();
    textSnap.Ships.Add(new(1, 0, 0, 0, 0, 0, 0, 1, "a", "b"));
    var textBytes = textSnap.Encode();
    int lenAt = System.Array.LastIndexOf(textBytes, (byte)'a') - 1;
    Check(Rejects(textBytes[..lenAt].Concat(new byte[] { 0xff, 0xff, 0xff, 0xff, 0xff }).Concat(textBytes[(lenAt + 1)..]).ToArray()),
          "a malformed 7-bit string length is rejected as InvalidDataException");
    var fx = new List<ByteNOVA.Networking.Replication.EffectBatch.Effect> { new(ByteNOVA.Networking.Replication.EffectBatch.Kind.HullHit, -1, 1f, 0f, -2f, 30f), new(ByteNOVA.Networking.Replication.EffectBatch.Kind.RockHit, -1, 100f, 0f, 0f, 0f) };
    var fxBytes = ByteNOVA.Networking.Replication.EffectBatch.Encode(fx);
    bool FxRejects(byte[] d) { try { ByteNOVA.Networking.Replication.EffectBatch.Decode(d); return false; } catch (System.IO.InvalidDataException) { return true; } }
    var badKind = (byte[])fxBytes.Clone(); badKind[2] = 99;
    Check(ByteNOVA.Networking.Replication.EffectBatch.Decode(fxBytes).SequenceEqual(fx) && FxRejects(fxBytes[..^1]) && FxRejects(badKind) && FxRejects(fxBytes.Concat(new byte[] { 0 }).ToArray()),
          "combat effect batches (hits, explosions, rock strikes) survive the wire; malformed ones are rejected");
    var later = ByteNOVA.Networking.Replication.ShipSnapshot.Decode(bytes);
    later.HostTimeS = 13.5; later.Position = new[] { 3.9e11 + 100, -12.25, 6.7e8 };
    var (x, _, _) = ByteNOVA.Networking.Replication.ShipSnapshot.LerpPosition(back, later, 13.0);
    Check(Math.Abs(x - (3.9e11 + 50)) < 1e-3, "interpolation between snapshots is done in double precision (50.000 m at 2.6 AU)");
}

Section("AI long-range jumps");
{
    var from = new UniversePosition(1.62e11, 0, 2.2e7); // off Veyra
    var to = new UniversePosition(3.9e11, 100, -24500); // the belt
    var s = NewShip();
    var transit = new DriveTransit(from);
    Check(!transit.Step(s.Drive!, dt, to) && transit.At == from, "an idle drive goes nowhere");
    s.SetMode(ShipMode.Nav);
    s.Drive!.Precharge(10f);
    Check(s.EngageDrive(from.DistanceTo(to)), "Nav mode, spooled: the drive engages for a 1.5 AU hop");
    double t = 0; bool arrived = false;
    while (!arrived && t < 3600) { arrived = transit.Step(s.Drive, 0.1f, to); t += 0.1; }
    double estimate = LongRangeDrive.EstimateTripSeconds(s.Drive.Definition, from.DistanceTo(to));
    Check(arrived && transit.At.DistanceTo(to) < 1 && s.Drive.State == LongRangeDrive.DriveState.Idle,
          $"it drops out at the stop point in {t:F0} s (estimate {estimate:F0} s)");
    Check(Math.Abs(t - (estimate - s.Drive.Definition.SpoolS)) < 1, "the trip takes the player's estimate less the spool already done in Nav mode");

    var chaser = NewShip(); var drop = new DriveTransit(from + new Vector3(0, 0, 55000));
    chaser.SetMode(ShipMode.Nav); chaser.Drive!.Precharge(10f); chaser.EngageDrive(55000);
    var station = from; bool caught = false; double ct = 0;
    while (!caught && ct < 60) { station += new Vector3(30000 * 0.1f, 0, 0); caught = drop.Step(chaser.Drive, 0.1f, station); ct += 0.1; } // Veyra's pace round the star
    Check(caught && drop.At.DistanceTo(station) < 1, $"a stop point moving at 30 km/s (an orbiting station) is still reached, in {ct:F1} s");

    var broken = NewShip(); var wreck = new DriveTransit(from);
    broken.SetMode(ShipMode.Nav); broken.Drive!.Precharge(10f); broken.EngageDrive(from.DistanceTo(to));
    for (int i = 0; i < 100; i++) wreck.Step(broken.Drive, 0.1f, to);
    broken.ApplyDamage(1e6f, broken.Drive.Component);
    bool landed = false;
    for (int i = 0; i < 100 && !landed; i++) landed = wreck.Step(broken.Drive, 0.1f, to);
    Check(!landed && broken.Drive.State == LongRangeDrive.DriveState.Idle && wreck.At.DistanceTo(to) > 1e9,
          "a drive destroyed in flight drops the ship out where it is, short of the stop point");
}

Section("AI avoidance and evasion");
{
    var level = Quaternion.Identity;
    var forwardFast = new Vector3(0, 0, -100);
    var oncoming = new[] { new Obstacle(new Vector3(5, 0, -500), 10f, new Vector3(0, 0, 100)) };
    Check(CombatPilot.Avoid(Vector3.Zero, Vector3.Zero, oncoming, 6f, 60f) is { } hit && hit.ClosingMps == 100f,
          "a ship flying at us is seen on our path although we sit still (relative motion)");
    var wingman = new[] { new Obstacle(new Vector3(0, 0, -200), 10f, forwardFast) };
    Check(CombatPilot.Avoid(Vector3.Zero, forwardFast, wingman, 6f, 60f) is null, "a ship flying alongside at our speed is no hazard");
    var farRock = new[] { new Obstacle(new Vector3(0, 0, -4000), 60f) };
    var fast500 = new Vector3(0, 0, -500);
    Check(CombatPilot.Avoid(Vector3.Zero, fast500, farRock, 6f, 60f) is null
          && CombatPilot.Avoid(Vector3.Zero, fast500, farRock, 6f, 60f, stopAccel: 20f) is { TimeS: 8f },
          "at 500 m/s with 20 m/s² to stop, a rock 8 s out is already on the look-ahead (6 s alone would miss it)");
    var close = new[] { new Obstacle(new Vector3(0, 0, -300), 20f) };
    var brake = new CombatPilot { StopAccelMps2 = 20f }.Decide(level, Vector3.Zero, new Vector3(0, 0, -150), null, LockStatus.None, 1400f, dt, obstacles: close);
    Check(brake.Command.Translation.Z == 1f, $"inside the time to stop (2 s at 150 m/s, 7.5 s to stop): full braking ({brake.Command.Translation})");

    CombatPilot Ace(float reaction = 0f) => new() { ReactionS = reaction, Evasion = 1f };
    var behind = new Vector3(0, 0, 800);
    var p1 = Ace(0.5f);
    var early = p1.Decide(level, Vector3.Zero, Vector3.Zero, null, LockStatus.None, 1400f, 0.2f, sinceHitS: 0f, shooterAt: behind);
    Check(p1.Current == CombatPilot.Maneuver.None, "under fire for 0.2 s with 0.5 s reaction time: not reacting yet");
    for (int i = 0; i < 3; i++) p1.Decide(level, Vector3.Zero, Vector3.Zero, null, LockStatus.None, 1400f, 0.2f, sinceHitS: 0f, shooterAt: behind);
    Check(p1.Current == CombatPilot.Maneuver.BoostReverse, $"shot from behind: boost and reverse ({p1.Current})");
    var boost = p1.Decide(level, Vector3.Zero, Vector3.Zero, null, LockStatus.None, 1400f, 0.2f);
    Check(p1.Current == CombatPilot.Maneuver.BoostReverse && boost.Command.Translation.Z == -1f && boost.Command.Rotation == Vector3.Zero,
          "the maneuver is held once picked (threat gone): first the boost straight out");
    PilotDecision flip = default;
    for (int i = 0; i < 6; i++) flip = p1.Decide(level, Vector3.Zero, Vector3.Zero, null, LockStatus.None, 1400f, 0.2f);
    Check(flip.Command.Translation.Z == 1f && flip.Command.Rotation.X == 1f, "then the flip and the burn back, so the attacker overshoots");
    for (int i = 0; i < 10; i++) p1.Decide(level, Vector3.Zero, Vector3.Zero, null, LockStatus.None, 1400f, 0.2f);
    Check(p1.Current == CombatPilot.Maneuver.None, "and it ends: back to the fight");

    var side = Ace();
    var brk = side.Decide(level, Vector3.Zero, Vector3.Zero, null, LockStatus.None, 1400f, dt, sinceHitS: 0f, shooterAt: new Vector3(800, 0, 0));
    Check(side.Current == CombatPilot.Maneuver.Break && brk.Command.Translation.Z == -1f,
          $"shot from the side (nose already across its line of fire): hold the beam at full thrust ({brk.Command.Translation})");
    var head = Ace();
    head.Decide(level, Vector3.Zero, Vector3.Zero, null, LockStatus.None, 1400f, dt, sinceHitS: 0f, shooterAt: new Vector3(0, 0, -800));
    Check(head.Current == CombatPilot.Maneuver.None, "shot from dead ahead: fight back, don't run");
    var stoic = new CombatPilot { Evasion = 0f };
    for (int i = 0; i < 20; i++) stoic.Decide(level, Vector3.Zero, Vector3.Zero, null, LockStatus.None, 1400f, 0.2f, sinceHitS: 0f, shooterAt: behind);
    Check(stoic.Current == CombatPilot.Maneuver.None, "a pilot with evasion 0 never maneuvers");
    var beam = Ace();
    var m = beam.Decide(level, Vector3.Zero, Vector3.Zero, null, LockStatus.None, 1400f, dt, incomingMissileM: 1200f, missileAt: new Vector3(0, 0, -1200));
    Check(beam.Current == CombatPilot.Maneuver.Break && m.DeployCountermeasure && MathF.Abs(m.Command.Rotation.X) + MathF.Abs(m.Command.Rotation.Y) > 0.5f,
          "missile inbound at 1.2 km dead ahead: turn to beam it and drop a decoy");

    var thrifty = new CombatPilot { FuelFraction = 0.2f };
    var lowFuel = thrifty.Decide(level, Vector3.Zero, Vector3.Zero, new Contact(1, new Vector3(0, 0, -3000), Vector3.Zero, 3000f), LockStatus.Locked, 1400f, dt, sinceHitS: 0f, shooterAt: behind);
    Check(thrifty.Current == CombatPilot.Maneuver.None && lowFuel.Command.Translation.Z == -0.3f,
          "on the propellant reserve: no evasive maneuvers, and the chase runs at 30 % thrust");
    var stillDodges = new CombatPilot { FuelFraction = 0.05f }.Decide(level, Vector3.Zero, new Vector3(0, 0, -150), null, LockStatus.None, 1400f, dt, obstacles: close);
    Check(MathF.Abs(stillDodges.Command.Translation.X) > 0.9f, "but it still steers round a rock with full authority");

    int Breaks(float evasion)
    {
        var p = new CombatPilot { Evasion = evasion };
        int n = 0;
        for (int i = 0; i < 400; i++)
        {
            p.Decide(level, Vector3.Zero, Vector3.Zero, null, LockStatus.None, 1400f, 0.25f, sinceHitS: 0f, shooterAt: new Vector3(800, 0, 0));
            if (p.Current != CombatPilot.Maneuver.None) n++;
        }
        return n;
    }
    Check(Breaks(0.3f) < Breaks(0.9f) && Breaks(0.9f) == Breaks(0.9f), $"evasion skill sets how often a threat is evaded ({Breaks(0.3f)} vs {Breaks(0.9f)} ticks), deterministically");

    var factions = FactionData.FromJson(File.ReadAllText(Path.Combine(root, "Data/Factions/halden_factions.json")), "halden_factions.json");
    var rep = new Reputation(factions);
    var (pirate, patrol, trader) = (rep.PilotSkill("pirates"), rep.PilotSkill("halden_authority"), rep.PilotSkill("traders"));
    Check(patrol.AimErrorDeg < pirate.AimErrorDeg && pirate.AimErrorDeg < trader.AimErrorDeg && patrol.ReactionS < trader.ReactionS && trader.Evasion < pirate.Evasion,
          "faction data: patrols aim best and react fastest, traders worst, pirates between");
    var applied = new CombatPilot();
    trader.ApplyTo(applied);
    Check(applied.AimWobbleDeg == trader.AimErrorDeg && applied.ReactionS == trader.ReactionS && applied.Evasion == trader.Evasion, "a pilot takes its faction's skill");
    Check(rep.PilotSkill("player").Evasion == new PilotSkill().Evasion, "no data (the player's stand-in): default skill");
    Check(Throws(() => FactionData.FromJson("{\"factions\":[{\"id\":\"a\",\"pilot\":{\"evasion\":2}}]}", "bad")), "evasion above 1 is rejected");
}

Section("Docked services");
{
    var eco = EconomyData.FromJson(File.ReadAllText(Path.Combine(root, "Data/Economy/halden_economy.json")), "halden_economy.json");
    var market = new Market(eco.Markets.Single(m => m.Id == "veyra_highport"), eco);
    Check(eco.Markets.All(m => m.Goods.Any(g => g.Commodity == ShipService.Propellant && g.Stock == g.Target)),
          "propellant is a traded good at every station, stocked at target (base price: nothing new to haul)");
    ShipState Worn()
    {
        var s = NewShip(); var b = new Body();
        Fly(s, b, forward, false, 60f); // a minute at full burn
        var gun = s.Weapons.First(w => w.Definition.UsesAmmo);
        for (int i = 0; i < 50; i++) { gun.Cooldown = 0; s.TryFire(gun); }
        s.TryLaunchMissile();
        s.TryDeployCountermeasure();
        s.ApplyDamage(s.ShieldCharge + 300f); // through the shields into the hull
        return s;
    }
    var ship = Worn();
    Check(ship.PropellantNeededKg > 100 && ship.RoundsNeeded > 0 && ship.RepairNeededHp > 0 && ship.DecoysNeeded > 0,
          $"a minute's burn, a burst and a hit: {ship.PropellantNeededKg:F0} kg, {ship.RoundsNeeded} rounds, {ship.RepairNeededHp:F0} hp short");
    var quote = ShipService.Quote(ship, market, eco);
    long total = quote.Sum(l => l.Cost);
    var fuelLine = quote.Single(l => l.Item == "Propellant");
    Check(fuelLine.Cost == (long)Math.Ceiling(fuelLine.Amount * market.AskPrice(ShipService.Propellant)),
          $"propellant is priced by the market ({market.AskPrice(ShipService.Propellant)} cr/t); full service quoted at {total:N0} cr");
    double stockBefore = market.Stock(ShipService.Propellant);
    var rich = new Account(1_000_000);
    var done = ShipService.Buy(ship, market, rich, eco);
    Check(rich.Credits == 1_000_000 - done.Sum(l => l.Cost) && done.Sum(l => l.Cost) == total, "buying it charges exactly the quote");
    Check(ship.PropellantNeededKg < 1 && ship.RoundsNeeded == 0 && ship.MissilesNeeded == 0 && ship.DecoysNeeded == 0 && ship.RepairNeededHp < 1
          && ship.Components.All(c => c.Health > 0.999f),
          "after the service: full tank, full magazines and racks, hull and components at factory condition (past field repair's 60 %)");
    Check(Math.Abs(stockBefore - market.Stock(ShipService.Propellant) - fuelLine.Amount) < 1e-6, "the propellant comes out of the station's stock");
    var poor = new Account(500);
    var partial = ShipService.Buy(Worn(), market, poor, eco);
    Check(poor.Credits >= 0 && partial.First().Item == "Hull and component repair" && partial.First().Cost > 0 && partial.Sum(l => l.Cost) == 500 - poor.Credits,
          $"short of credits: repair first, then as far as 500 cr go, never into debt ({poor.Credits} cr left)");
    var wreck = NewShip(); wreck.ApplyDamage(1e9f);
    Check(ShipService.Quote(wreck, market, eco).All(l => l.Item != "Hull and component repair"), "a wreck isn't repaired");
    var refit = Worn();
    ShipService.Refit(refit);
    Check(refit.PropellantNeededKg < 1 && refit.RoundsNeeded == 0 && refit.RepairNeededHp < 1, "a faction refit at its base fills everything (no market, no money)");
}

Section("Contracts");
{
    var eco = EconomyData.FromJson(File.ReadAllText(Path.Combine(root, "Data/Economy/halden_economy.json")), "halden_economy.json");
    var factions = FactionData.FromJson(File.ReadAllText(Path.Combine(root, "Data/Factions/halden_factions.json")), "halden_factions.json");
    var markets = eco.Markets.ToDictionary(m => m.Id, m => new Market(m, eco));
    var rep = new Reputation(factions);
    var book = new ContractBook();
    markets["veyra_highport"].SetStock("food", 50); // target 400: short
    book.Refresh(100, markets, eco, rep, holdM3: 8);
    var delivery = book.Offers.SingleOrDefault(o => o.Kind == ContractKind.Delivery && o.Station == "veyra_highport");
    Check(delivery is { Target: "food", Issuer: "halden_authority" } && delivery.Amount == Math.Floor(8 / eco.Commodity("food").VolumePerTonneM3)
          && delivery.Reward > delivery.Amount * markets["veyra_highport"].AskPrice("food"),
          $"Highport short of food: the Authority offers {delivery?.Describe(eco)} (as much as the hold takes) for {delivery?.Reward:N0} cr, above the market");
    var bounty = book.Offers.Single(o => o.Kind == ContractKind.Bounty);
    Check(bounty is { Issuer: "halden_authority", Target: "pirates", Amount: 2 } && bounty.Reward == 3000, "the Authority posts a bounty on 2 pirates for 3,000 cr");

    var friend = new Reputation(factions); friend.Adjust("halden_authority", 50);
    var fb = new ContractBook(); fb.Refresh(100, markets, eco, friend, 8);
    Check(fb.Offers.Single(o => o.Kind == ContractKind.Bounty) is { Amount: 3, Reward: 6750 }, "a friend of the Authority gets a bigger bounty at a better rate");
    var enemy = new Reputation(factions); enemy.Adjust("halden_authority", -60);
    var eb = new ContractBook(); eb.Refresh(100, markets, eco, enemy, 8);
    Check(eb.Offers.All(o => o.Issuer != "halden_authority"), "a faction hostile to the player offers it nothing");

    var job = book.Accept(delivery!.Id, 200)!;
    Check(job.UntilS == 200 + ContractBook.DeliveryS && !book.Offers.Contains(job) && book.Active.Contains(job), "accepted: off the board, on the books, 3 h to deliver");
    var account = new Account(0); var hold = new CargoHold(8);
    Check(book.Deliver("veyra_highport", markets["veyra_highport"], hold, account, eco, rep).Count == 0, "an empty hold delivers nothing");
    hold.Add(eco.Commodity("food"), job.Amount);
    double stock = markets["veyra_highport"].Stock("food"), standing = rep.Standing("halden_authority");
    var done = book.Deliver("veyra_highport", markets["veyra_highport"], hold, account, eco, rep);
    Check(done.Count == 1 && account.Credits == job.Reward && hold.Tonnes("food") == 0 && markets["veyra_highport"].Stock("food") == stock + job.Amount
          && rep.Standing("halden_authority") == standing + ContractBook.DoneStanding,
          "delivered: paid, the food goes into the station's stock, and the Authority thinks better of us");

    var hunt = book.Accept(bounty.Id, 300)!;
    book.ShipDestroyed("traders", account, rep);
    book.ShipDestroyed("pirates", account, rep);
    Check(hunt.Progress == 1 && book.Active.Contains(hunt), "one pirate down (a trader doesn't count): 1 of 2");
    book.ShipDestroyed("pirates", account, rep);
    Check(!book.Active.Contains(hunt) && account.Credits == job.Reward + hunt.Reward, "the second pirate completes the bounty: paid");

    book.Refresh(8000, markets, eco, rep, 8);
    var late = book.Accept(book.Offers.First(o => o.Kind == ContractKind.Bounty).Id, 8000)!;
    double before = rep.Standing("halden_authority");
    book.Refresh(8000 + ContractBook.BountyS + 1, markets, eco, rep, 8);
    Check(!book.Active.Contains(late) && rep.Standing("halden_authority") == before + ContractBook.FailedStanding, "past its deadline a contract fails, and the issuer thinks worse of us");
    Check(book.Offers.All(o => o.UntilS > 8000 + ContractBook.BountyS + 1), "the board is renewed each period");

    var held = book.Accept(book.Offers.First().Id, 16000)!;
    var save = new WorldSaveData { ShipJson = AnyShip.Json, Contracts = book.Capture() };
    var back = WorldSave.Deserialize(WorldSave.Serialize(save));
    var restored = new ContractBook(); restored.Restore(back.Contracts);
    Check(restored.Active.Single() is { } r && r.Id == held.Id && r.Reward == held.Reward && r.UntilS == held.UntilS && r.Kind == held.Kind,
          "accepted contracts survive a world save (v6)");
    var v5 = WorldSave.Serialize(new WorldSaveData { ShipJson = AnyShip.Json }).Replace($"\"version\": {WorldSave.CurrentVersion}", "\"version\": 5").Replace("\"contracts\": []", "\"x\": 0");
    Check(WorldSave.Deserialize(v5) is { Version: WorldSave.CurrentVersion, Contracts.Count: 0 }, "a v5 save loads as current with no contracts");
}

Section("Station life: routes and rotas (TD-085)");
{
    var stations = ByteNOVA.Simulation.Stations.StationsData.FromJson(File.ReadAllText(Path.Combine(root, "Data/Stations/halden_stations.json")), "halden_stations.json");
    var g = stations.Graph("hub");
    var hp = stations.Roster("veyra_highport")!;
    Check(g.Connected && stations.Stations.Count == 3 && hp.Staff.Count == 14, $"layout of {g.Count} points all reachable; three stations staffed, Highport by 14");
    var route = g.Route(g["h_berth"], g["v_ex"])!;
    float straight = System.Numerics.Vector3.Distance(g.Position(route[0]), g.Position(route[^1])), walked = g.Length(route);
    bool viaDoor = route.Zip(route.Skip(1)).Any(p => g.DoorBetween(p.First, p.Second) == "HangarDoor");
    Check(viaDoor && walked >= straight && walked < 55f, $"berth to the exchange: {route.Count} points, {walked:F0} m walked (17 m as the crow flies, but round the hangar wall), through the hangar door");
    Check(g.Route(g["q_b1a"], g["i_bed3"]) is { Count: > 3 } && g.Route(g["s_sv"], g["h_pade"]) != null, "cabin to infirmary and counter to pad are routed");

    var clerk = hp.Staff.First(p => p.Name == "Ines Varga");
    var night = hp.Staff.First(p => p.Name == "Tomas Okafor");
    double H(double h) => h * 3600 + 5 * 86400; // day five, hour h
    Check(Rota.At(clerk, H(10)) == Activity.Duty && Rota.At(clerk, H(18.5)) == Activity.Meal && Rota.At(clerk, H(19.5)) == Activity.Leisure
          && Rota.At(clerk, H(23)) == Activity.Sleep && Rota.At(clerk, H(4.5)) == Activity.Meal && Rota.At(clerk, H(5.5)) == Activity.Leisure,
          "day shift: 06–18 on, meal, an hour off, 20–04 asleep, breakfast, an hour before the shift");
    Check(Rota.At(night, H(22)) == Activity.Duty && Rota.At(night, H(12)) == Activity.Sleep && Rota.At(night, H(6.5)) == Activity.Meal,
          "night shift: 18–06 on, asleep 08–16");

    bool shared = false;
    foreach (var st in stations.Stations)
        for (double t = 0; t < 86400; t += 300)
            shared |= st.Staff.Select(p => (p, a: Rota.At(p, t))).Where(x => x.a != Activity.Duty)
                .GroupBy(x => x.a == Activity.Sleep ? x.p.Bed : x.a == Activity.Meal ? x.p.Seat : x.p.Leisure).Any(grp => grp.Count() > 1);
    Check(!shared, "hot bunking: no bed, mess seat or spot is wanted by two people at once, at any station, all day");

    var crew = new StationCrew(g, hp);
    bool allDay = true;
    for (double t = 0; t < 86400; t += 1800) { crew.Place(t); allDay &= crew.OnPost("s_ex") && crew.OnPost("s_ct") && crew.OnPost("s_sv"); }
    Check(allDay, "placed by the rota, every Highport counter is staffed at every half hour");

    crew.Place(H(5.9));
    double gap = 0, worst = 0;
    for (double t = H(5.9); t < H(6.25); t += 0.25)
    {
        crew.Step(t, 0.25f, _ => true);
        gap = crew.OnPost("s_ex") ? 0 : gap + 0.25;
        worst = Math.Max(worst, gap);
    }
    var relief = crew.People.First(n => n.Name == "Ines Varga");
    Check(worst > 0 && worst < 90 && relief.Arrived && relief.Node == g["s_ex"], $"06:00 handover: the night clerk walks off, the day clerk walks in; the exchange is unstaffed {worst:F0} s");

    var trader = new StationCrew(g, hp);
    trader.Place(H(12));
    trader.SetVisitors(new[] { new Visit("Corran Vale", 150, 450) });
    for (int i = 0; i < 240; i++) trader.Step(H(12), 0.125f, _ => false);
    var visitor = trader.Visitors.Single();
    Check(visitor.WaitingForDoor == "HangarDoor" && visitor.Node == g["h_door"], "a trader's captain walks in from the berth and waits at the shut hangar door");
    for (int i = 0; i < 480; i++) trader.Step(H(12), 0.125f, _ => true);
    Check(visitor.Arrived && visitor.Node == g["v_ex"] && visitor.Activity == Activity.Visit, "door open: on to the exchange counter");
    var at = visitor.Position;
    trader.SetVisitors(new[] { new Visit("Corran Vale", 300, 450) });
    trader.Step(H(12), 0.5f, _ => true);
    Check(visitor.Position == at, "standing at the counter while still trading");
    int ticks = 0;
    while (trader.Visitors.Any() && ticks++ < 1000) { trader.SetVisitors(new[] { new Visit("Corran Vale", 450, 150) }); trader.Step(H(12), 0.125f, _ => true); }
    Check(!trader.Visitors.Any() && ticks * 0.125 > 25, $"three minutes before departure the captain walks back to the berth and boards ({ticks * 0.125:F0} s)");
    trader.SetVisitors(new[] { new Visit("Corran Vale", 200, 400) });
    trader.SetVisitors(Array.Empty<Visit>());
    Check(!trader.Visitors.Any(), "a ship gone takes its crew with it");
    trader.SetVisitors(new[] { new Visit("Late Arrival", 60, 540) });
    Check(!trader.Visitors.Any(), "no one walks in while the ship is still clamping");

    var walker = new StationCrew(g, hp);
    walker.Place(H(5.99));
    walker.Step(H(6.01), 0.5f, _ => true);
    var w = walker.People.First(n => n.Walking && n.Velocity != System.Numerics.Vector3.Zero);
    var stuck = w.Position;
    walker.Step(H(6.01), 0.5f, _ => true, _ => true);
    Check(w.Position == stuck && w.Velocity == System.Numerics.Vector3.Zero, "someone in the way: walkers wait");
    walker.Step(H(6.01), float.NaN, _ => true);
    Check(w.Position == stuck, "a NaN tick moves nobody");

    string bad = File.ReadAllText(Path.Combine(root, "Data/Stations/halden_stations.json"));
    Check(Throws(() => ByteNOVA.Simulation.Stations.StationsData.FromJson(bad.Replace("\"v_ex\",", "\"nowhere\","), "bad")), "a roster naming an unknown point is rejected");
    Check(Throws(() => ByteNOVA.Simulation.Stations.StationsData.FromJson(bad.Replace("\"role\": \"medic\"", "\"role\": \"wizard\""), "bad")), "an unknown role is rejected");
    Check(Throws(() => ByteNOVA.Simulation.Stations.StationsData.FromJson(bad.Replace("\"nodes\": {", "\"nodes\": {\"island\": [500, 0, 500],"), "bad")), "a point no route reaches is rejected");
}

Section("Discord presence and join secret (TD-090)");
{
    const ulong lobby = 109775241021923456; // universe 1, chat type 8: a Steam lobby id
    Check(ByteNOVA.Networking.Discord.DiscordRules.IsSteamLobbyId(lobby), "test lobby id has Steam's lobby shape");
    string secret = ByteNOVA.Networking.Discord.DiscordRules.EncodeJoinSecret(lobby);
    Check(ByteNOVA.Networking.Discord.DiscordRules.TryDecodeJoinSecret(secret, out ulong back) && back == lobby, "join secret round-trips the lobby id");
    Check(secret.Length <= 128, "join secret fits Discord's 128-byte limit");
    foreach (var bad in new string?[] { null, "", "bytenova:1:", "bytenova:1:-5", "bytenova:1: 109775241021923456", "bytenova:1:1e9",
                                        "bytenova:1:999999999999999999999", "bytenova:2:109775241021923456", "otherGame:109775241021923456",
                                        "bytenova:1:76561197960287930" /* a user id, not a lobby */, "bytenova:1:109775241021923456x" })
        Check(!ByteNOVA.Networking.Discord.DiscordRules.TryDecodeJoinSecret(bad, out _), $"rejected join secret: {bad ?? "null"}");
    string party = ByteNOVA.Networking.Discord.DiscordRules.PartyId(lobby);
    Check(party.StartsWith("bn-") && !party.Contains(lobby.ToString()) && party == ByteNOVA.Networking.Discord.DiscordRules.PartyId(lobby), "party id is stable and hides the lobby id");
    Check(ByteNOVA.Networking.Discord.DiscordRules.AcceptJoinRequest(2, 4) && !ByteNOVA.Networking.Discord.DiscordRules.AcceptJoinRequest(4, 4)
          && !ByteNOVA.Networking.Discord.DiscordRules.AcceptJoinRequest(0, 4), "ask to join: accepted only with room in a session");

    (string, string) T(ByteNOVA.Networking.Discord.PresenceActivity a, string? place, int crew = 0, int max = 0) =>
        ByteNOVA.Networking.Discord.DiscordRules.Text(new(a, place, crew, max));
    Check(T(ByteNOVA.Networking.Discord.PresenceActivity.Docked, "Veyra Highport") == ("Docked at Veyra Highport", "Solo"), "docked text");
    Check(T(ByteNOVA.Networking.Discord.PresenceActivity.Flying, "Kessin belt field", 2, 4) == ("Flying near Kessin belt field", "In co-op: crew 2/4"), "flying in co-op text");
    Check(T(ByteNOVA.Networking.Discord.PresenceActivity.Eva, null) == ("On EVA", "Solo"), "EVA with no place known");
    Check(T(ByteNOVA.Networking.Discord.PresenceActivity.Menu, null) == ("In the main menu", ""), "menu text");
    var D = ByteNOVA.Networking.Discord.DiscordRules.SmallImage;
    Check(D(new(ByteNOVA.Networking.Discord.PresenceActivity.Docked, "Veyra Highport"))?.Key == "docked"
          && D(new(ByteNOVA.Networking.Discord.PresenceActivity.Flying, null))?.Key == "flying"
          && D(new(ByteNOVA.Networking.Discord.PresenceActivity.Eva, null))?.Key == "eva"
          && D(new(ByteNOVA.Networking.Discord.PresenceActivity.Eva, null, 2, 4))?.Key == "coop"
          && D(new(ByteNOVA.Networking.Discord.PresenceActivity.Menu, null)) == null, "small image by state, co-op wins");
}

Section("First-person body: IK and gait (TD-082)");
{
    const float up = BodyMath.Thigh, low = BodyMath.Shin;
    var hip = new Vector3(0.1f, 0.9f, 0f);
    bool lengthsHold = true, bendsForward = true;
    foreach (var target in new[] { new Vector3(0.1f, 0.2f, 0f), new Vector3(0.1f, 0.15f, -0.3f), new Vector3(0.12f, 0.4f, 0.25f), new Vector3(0.3f, 0.5f, -0.4f) })
    {
        var knee = BodyMath.SolveJoint(hip, target, up, low, -Vector3.UnitZ);
        lengthsHold &= MathF.Abs(Vector3.Distance(hip, knee) - up) < 1e-4f && MathF.Abs(Vector3.Distance(knee, target) - low) < 1e-4f;
        var mid = (hip + target) / 2f;
        bendsForward &= knee.Z < mid.Z - 0.01f;
    }
    Check(lengthsHold, "two-bone IK: thigh and shin keep their lengths for any reachable foot target");
    Check(bendsForward, "two-bone IK: the knee bends toward the pole (forward), never backward");
    var far = new Vector3(0.1f, -2f, 0f);
    var landed = BodyMath.Reachable(hip, far, up, low);
    var straight = BodyMath.SolveJoint(hip, far, up, low, -Vector3.UnitZ);
    Check(MathF.Abs(Vector3.Distance(hip, landed) - (up + low)) < 1e-3f && MathF.Abs(straight.X - 0.1f) < 1e-3f && straight.Y < hip.Y,
          "out of reach the leg straightens toward the target instead of stretching");
    Check(BodyMath.SolveJoint(hip, hip, up, low, Vector3.UnitZ) is var degenerate && float.IsFinite(degenerate.X + degenerate.Y + degenerate.Z),
          "a target on the root itself still gives a finite joint");

    bool planted = true, liftOnlyInSwing = true, continuous = true, reachable = true;
    foreach (float speed in new[] { 0.6f, 1.3f, 3.2f, 5.5f })
    {
        float stride = BodyMath.StrideLength(speed), stance = BodyMath.StanceFraction(stride);
        float prevAlong = BodyMath.Foot(0f, stride, stance, 0.1f).Along;
        for (int i = 1; i <= 400; i++)
        {
            float p0 = (i - 1) / 400f, p1 = i / 400f;
            var (a0, l0) = BodyMath.Foot(p0, stride, stance, 0.1f);
            var (a1, l1) = BodyMath.Foot(p1, stride, stance, 0.1f);
            // The body advances stride·Δphase; a planted foot's place on the deck (body + along) must not move.
            if (p1 <= stance) planted &= MathF.Abs((p1 * stride + a1) - (p0 * stride + a0)) < 1e-4f && l1 == 0f;
            else liftOnlyInSwing &= l1 >= 0f;
            continuous &= MathF.Abs(a1 - prevAlong) < stride * 0.05f;
            prevAlong = a1;
        }
        float half = stride * stance / 2f;
        float hipAboveAnkle = 1.015f - 0.05f - 0.03f - 0.06f - BodyMath.AnkleHeight; // SuitBody: standing pelvis, walking drop, bob, hip joint
        reachable &= MathF.Sqrt(half * half + hipAboveAnkle * hipAboveAnkle) <= up + low + 1e-3f;
    }
    Check(planted, "gait: a stance foot stays put on the deck at every speed (no foot sliding)");
    Check(liftOnlyInSwing, "gait: the foot lifts only in the swing");
    Check(continuous, "gait: the foot path has no jumps (touch-down and lift-off join up, also across the cycle wrap)");
    Check(reachable, "gait: the planted foot never goes further from the hip than the leg reaches");
    Check(BodyMath.StanceFraction(BodyMath.StrideLength(1.3f)) > 0.5f && BodyMath.StanceFraction(BodyMath.StrideLength(5.5f)) < 0.5f,
          "gait: walking has double support, running has a flight phase");
    var gait = new BodyMath.Gait();
    for (int i = 0; i < 30; i++) gait.Advance(1f / 60f, 1.3f);
    Check(MathF.Abs(gait.Phase - 0.5f * 1.3f / BodyMath.StrideLength(1.3f)) < 1e-4f && gait.Blend > 0.99f,
          "gait: phase advances by distance walked over stride; the cycle blends fully in while walking");
    for (int i = 0; i < 60; i++) gait.Advance(1f / 60f, 0f);
    Check(gait.Blend == 0f, "gait: standing still blends the feet back to rest");
    Check(BodyMath.WaistLean(0.5f) == 0f && BodyMath.WaistLean(-0.6f) > 0f && BodyMath.WaistLean(-1.5f) == BodyMath.WaistLean(-1.2f),
          "looking down bends the waist (hips back) so you see your boots; looking up doesn't; it stops at a limit");

    var posed = new ByteNOVA.Networking.Replication.ShipSnapshot();
    posed.Crew.Add(new(1, 0f, -0.05f, -4.6f, 0f, true, Pose: 2, Pitch: -0.3f, Carry: 2, Seat: 0, HasReach: true, ReachX: 0.4f, ReachY: 0.1f, ReachZ: -5f));
    posed.Crew.Add(new(7, 1f, 0f, 2f, 1f, true));
    var round = ByteNOVA.Networking.Replication.ShipSnapshot.Decode(posed.Encode());
    Check(round.Crew[0] == posed.Crew[0] && round.Crew[1] == posed.Crew[1] && round.Crew[1].Seat == ByteNOVA.Networking.Replication.ShipSnapshot.NoSeat && !round.Crew[1].HasReach,
          "crew pose round-trips: stance, pitch, what's in hand, seat and reach target (and none for a plain entry)");
    bool PoseRejects(byte[] d) { try { ByteNOVA.Networking.Replication.ShipSnapshot.Decode(d); return false; } catch (System.IO.InvalidDataException) { return true; } }
    var single = new ByteNOVA.Networking.Replication.ShipSnapshot();
    single.Crew.Add(new(9, 0f, 0f, 0f, 0f, true, Pose: 1));
    var sb = single.Encode();
    int poseAt = Array.IndexOf(sb, (byte)9) + 8 + 16 + 1; // peer id, x y z yaw, visible
    var badPose = (byte[])sb.Clone(); badPose[poseAt] = 9;
    var badCarry = (byte[])sb.Clone(); badCarry[poseAt + 5] = 7;
    var reaching = new ByteNOVA.Networking.Replication.ShipSnapshot();
    reaching.Crew.Add(new(9, 0f, 0f, 0f, 0f, true, HasReach: true, ReachX: float.NaN));
    var withNoReach = (byte[])sb.Clone(); withNoReach[poseAt + 7] = 1; // claims a reach target the bytes don't hold
    Check(sb[poseAt] == 1 && PoseRejects(badPose) && PoseRejects(badCarry) && PoseRejects(reaching.Encode()) && PoseRejects(withNoReach),
          "malformed crew poses are rejected: unknown stance or carry, NaN reach target, reach flag without its target");
}

Section("NPC miners and agent LOD (TD-087)");
{
    var eco = EconomyData.FromJson(File.ReadAllText(Path.Combine(root, "Data/Economy/halden_economy.json")), "halden_economy.json");
    var belt = BeltDefinition.FromJson(File.ReadAllText(Path.Combine(root, "Data/Asteroids/kessin_belt.json")), "kessin_belt.json");
    var start = new UniversePosition(3.9e11, 0, 0);
    TestMinerWorld NewWorld(bool certainRaids = false) => new(eco, belt, start, () => new ShipState(definition, catalog), certainRaids);

    // Legs: analytic, end at rest exactly at the goal, from rest, from cruise and from too fast to stop at the cruise accel.
    var legs = new[] { new MinerAgent.Leg(5000, 0, 75, 2), new MinerAgent.Leg(5000, 75, 75, 2), new MinerAgent.Leg(300, 75, 75, 2),
                       new MinerAgent.Leg(5000, 120, 75, 2), new MinerAgent.Leg(40, 0, 75, 2) };
    bool legsOk = true;
    foreach (var leg in legs)
    {
        double last = 0, lastV = leg.V0;
        for (double t = 0; t <= leg.Duration; t += leg.Duration / 400)
        {
            double d = leg.DistanceAt(t), v = leg.SpeedAt(t);
            legsOk &= d >= last - 1e-6 && d <= leg.Distance + 1e-6 && v <= Math.Max(leg.Cruise, leg.V0) + 1e-6 && Math.Abs(v - lastV) <= Math.Max(leg.Accel, leg.V0 * leg.V0 / (2 * leg.Distance)) * leg.Duration / 400 * 3 + 1e-6;
            (last, lastV) = (d, v);
        }
        legsOk &= Math.Abs(leg.DistanceAt(leg.Duration) - leg.Distance) < 1e-6 && leg.SpeedAt(leg.Duration) == 0;
        if (!legsOk) { Console.WriteLine($"  leg {leg} failed: T={leg.Duration:F2} d={leg.DistanceAt(leg.Duration):F3} last={last:F3} v={lastV:F3}"); break; }
    }
    Check(legsOk && Math.Abs(legs[0].Duration - (37.5 * 2 + (5000 - 2 * 1406.25) / 75)) < 1e-6,
          $"legs: continuous speed, monotonic distance, end at rest on the goal; 5 km from rest at 75 m/s and 2 m/s² takes {legs[0].Duration:F1} s");

    // One cycle, abstract: out, cut a rock into the hold, home, sell, service.
    var w = NewWorld();
    var m = w.AddMiner("Test Miner");
    double rocks0 = w.RockMass();
    double prop0 = m.Ship.Propellant;
    m.Tick(600, w, w.Miners);
    Check(m.Phase == MinerAgent.MinerPhase.Outbound && m.TargetRock >= 0 && m.Ship.Propellant < prop0,
          $"after its turnaround it flies to rock {m.TargetRock} (value per kg and distance), paying {prop0 - m.Ship.Propellant:F0} kg of propellant for the leg");
    for (int i = 0; i < 48 * 60 && m.Trips == 0; i++) m.Tick(60, w, w.Miners);
    double cut = rocks0 - w.RockMass();
    Check(m.Trips == 1 && m.Phase == MinerAgent.MinerPhase.Docked && m.Account.Credits > eco.MinerCredits - 200 && m.MinedKg > 0 && m.MinedKg < cut,
          $"a full cycle: {cut / 1000:F1} t of rock cut, {m.MinedKg / 1000:F1} t loaded and sold at home; credits {m.Account.Credits} (start {eco.MinerCredits})");
    Check(m.Hold.UsedM3 < 1e-9 && w.StolenTonnes + m.MinedKg / 1000 > 0 && m.Ship.Propellant == m.Ship.Definition.PropellantCapacityKg,
          $"hold empty after selling (or stolen: {w.StolenTonnes:F2} t), tank refilled at the station's price");

    // Same model in big and small steps: identical outcome (event to event).
    var a = NewWorld(); var b = NewWorld(); var c = NewWorld();
    var ma = a.AddMiner("Step Miner"); var mb = b.AddMiner("Step Miner"); var mc = c.AddMiner("Step Miner");
    for (int i = 0; i < 24 * 3600; i++) ma.Tick(1, a, a.Miners);
    for (int i = 0; i < 24 * 60; i++) mb.Tick(60, b, b.Miners);
    for (int i = 0; i < 24; i++) mc.Tick(3600, c, c.Miners);
    Check(ma.Trips == mb.Trips && mb.Trips == mc.Trips && ma.Phase == mc.Phase && ma.TargetRock == mc.TargetRock && ma.Account.Credits == mc.Account.Credits
          && ma.Position.DistanceTo(mc.Position) < 1 && Math.Abs(ma.MinedKg - mc.MinedKg) < 1e-6 * Math.Max(1, ma.MinedKg) && Math.Abs(a.RockMass() - c.RockMass()) < 1,
          $"a day in 1 s, 60 s and 1 h steps ends the same: {ma.Trips} trips, {ma.MinedKg / 1000:F1} t loaded, {ma.Phase}, {ma.Position.DistanceTo(mc.Position):F3} m apart");

    // Promotion puts the ship where the coarse simulation says; demotion at the same pose changes nothing.
    var p = NewWorld(); var q = NewWorld();
    var mp = p.AddMiner("LOD Miner"); var mq = q.AddMiner("LOD Miner");
    bool seamless = true, sameObjects = true;
    int promotions = 0;
    for (int i = 0; i < 12 * 3600; i++)
    {
        mq.Tick(1, q, q.Miners);
        if (mp.Level != AgentLevel.Full) mp.Tick(1, p, p.Miners);
        if (i % 13 == 0 && mp.Flying)
        {
            var hold = mp.Hold; var ship = mp.Ship;
            var (at, v, _) = mp.Promote();
            seamless &= at == mp.Position && v == mp.Velocity;
            promotions++;
            mp.Demote(at, v, AgentLevel.Coarse); // the physical ship flew for zero time
            sameObjects &= ReferenceEquals(hold, mp.Hold) && ReferenceEquals(ship, mp.Ship);
        }
    }
    Check(promotions > 3 && seamless && sameObjects && mp.Trips == mq.Trips && mp.Phase == mq.Phase && mp.Position.DistanceTo(mq.Position) < 5
          && Math.Abs(mp.MinedKg - mq.MinedKg) < 1e-3 * Math.Max(1, mq.MinedKg) && Math.Abs(mp.Ship.Propellant - mq.Ship.Propellant) < 1,
          $"{promotions} promote/demote round trips mid-leg: same ship state and hold objects, same trips ({mp.Trips}), position within {mp.Position.DistanceTo(mq.Position):F2} m, propellant within {Math.Abs(mp.Ship.Propellant - mq.Ship.Propellant):F2} kg");

    // Full: the physical ship mines (here: the cut done directly) and reports the phases; cargo, propellant and damage carry back.
    var f = NewWorld(); var mf = f.AddMiner("Full Miner");
    for (int i = 0; i < 3600 && mf.Phase != MinerAgent.MinerPhase.Outbound; i++) mf.Tick(1, f, f.Miners);
    var pose = mf.Promote();
    float propBefore = mf.Ship.Propellant;
    mf.BeginMining();
    var physicalCut = f.Field.Cut(mf.TargetRock, 2000, mf.Ship.Cargo, eco.Commodity); // the laser node cuts the same field into the same hold
    mf.Ship.ApplyDamage(mf.Ship.ShieldCharge + 150);
    double hull = mf.Ship.HullIntegrity, held = mf.Hold.UsedM3;
    mf.Demote(pose.At, System.Numerics.Vector3.Zero, AgentLevel.Coarse);
    Check(mf.Phase == MinerAgent.MinerPhase.Mining && mf.Ship.Propellant == propBefore && mf.Ship.HullIntegrity == hull && Math.Abs(mf.Hold.UsedM3 - held) < 1e-12 && physicalCut.Count > 0,
          $"demoted while mining: keeps cutting from the spot with the hull damage ({hull:F0}), the cargo ({held:F3} m³) and the propellant the physical ship had");
    for (int i = 0; i < 48 * 60 && mf.Trips == 0; i++) mf.Tick(60, f, f.Miners);
    Check(mf.Trips == 1 && mf.Ship.HullIntegrity > hull, "home again it sells and the dock repairs the damage from its own credits");

    // Raids where nobody watches (TD-061): the whole cargo goes to the den, nothing is sold.
    var r = NewWorld(certainRaids: true); var mr = r.AddMiner("Unlucky Miner");
    for (int i = 0; i < 48 * 60 && mr.Trips == 0; i++) mr.Tick(60, r, r.Miners);
    Check(mr.TimesRaided == 1 && Math.Abs(r.StolenTonnes - mr.MinedKg / 1000) < 1e-6 && mr.Account.Credits <= eco.MinerCredits,
          $"a raided trip home: {r.StolenTonnes:F2} t go to the pirates' stash, nothing reaches the market");

    // Engines shot out: a station tug brings it in instead of leaving it stuck.
    var tw = NewWorld(); var mt = tw.AddMiner("Towed Miner");
    for (int i = 0; i < 3600 && mt.Phase != MinerAgent.MinerPhase.Mining; i++) mt.Tick(1, tw, tw.Miners);
    foreach (var engine in mt.Ship.Components.Where(cmp => cmp.Definition is EngineDefinition or RcsDefinition)) engine.SetIntegrity(0);
    mt.Ship.Step(idle, true, Vector3.Zero, Vector3.Zero, dt); // limits follow the damage
    for (int i = 0; i < 48 * 60 && mt.Trips == 0; i++) mt.Tick(60, tw, tw.Miners);
    Check(mt.Trips == 1 && mt.Ship.Components.Where(cmp => cmp.Definition is EngineDefinition or RcsDefinition).All(cmp => cmp.Integrity > 0), "with no thrust it is towed home and repaired, not stuck");

    // Two miners never work the same rock.
    var two = NewWorld(); var m1 = two.AddMiner("Miner One"); var m2 = two.AddMiner("Miner Two");
    bool apart = true;
    for (int i = 0; i < 24 * 60; i++)
    {
        m1.Tick(60, two, two.Miners); m2.Tick(60, two, two.Miners);
        apart &= !(m1.TargetRock >= 0 && m1.TargetRock == m2.TargetRock);
    }
    Check(apart && m1.Trips > 0 && m2.Trips > 0, $"two miners in one field pick different rocks ({m1.Trips} and {m2.Trips} trips in a day)");

    // Save round trip mid-cycle: the restored miner carries on identically.
    var sv = NewWorld(); var ms = sv.AddMiner("Saved Miner");
    for (int i = 0; i < 5 * 60; i++) ms.Tick(60, sv, sv.Miners);
    var save = new WorldSaveData { ShipJson = AnyShip.Json, Miners = { ms.Capture() }, RocksCut = { ["kessin_belt"] = sv.Field.CaptureCut() } };
    var back = WorldSave.Deserialize(WorldSave.Serialize(save));
    var lw = NewWorld(); var ml = lw.AddMiner("Saved Miner");
    lw.Field.RestoreCut(back.RocksCut["kessin_belt"]);
    ml.Restore(back.Miners[0], ShipSave.Deserialize(back.Miners[0].ShipJson, definition, catalog), eco);
    foreach (var (id, market) in sv.Markets) foreach (var g in market.Goods) lw.Markets[id].SetStock(g.Commodity, market.Stock(g.Commodity));
    for (int i = 0; i < 10 * 60; i++) { ms.Tick(60, sv, sv.Miners); ml.Tick(60, lw, lw.Miners); }
    Check(ms.Trips == ml.Trips && ms.Phase == ml.Phase && ms.Account.Credits == ml.Account.Credits && ms.Position.DistanceTo(ml.Position) < 1e-3 && Math.Abs(ms.MinedKg - ml.MinedKg) < 1e-6,
          "a miner saved mid-cycle and loaded carries on exactly as the one that wasn't");
    save.Miners[0].LegElapsed = -1;
    Check(Throws(() => WorldSave.Deserialize(WorldSave.Serialize(save))), "a miner with invalid numbers is rejected");
}

Section("Autonomous economy, a simulated week (TD-087)");
{
    var eco = EconomyData.FromJson(File.ReadAllText(Path.Combine(root, "Data/Economy/halden_economy.json")), "halden_economy.json");
    var belt = BeltDefinition.FromJson(File.ReadAllText(Path.Combine(root, "Data/Asteroids/kessin_belt.json")), "kessin_belt.json");
    var w = new TestMinerWorld(eco, belt, new UniversePosition(3.9e11, 0, 0), () => new ShipState(definition, catalog));
    foreach (var md in eco.Miners) w.AddMiner(md.Name);
    var traders = eco.Traders.Select(t => new Trader(t.Name, t.Start, 8, eco.TraderCredits, eco.DockSeconds) { Goods = t.Goods.Count > 0 ? t.Goods.ToHashSet() : null }).ToList();
    var dist = new Dictionary<string, UniversePosition>
    {
        ["veyra_highport"] = new(1.62e11, 0, 2.2e7), ["ores_outpost"] = new(8.4e10, 1e7, 0), ["kessin_claim"] = w.DockPoint("kessin_claim"),
        ["ores_surface"] = new(8.4e10 + 3.1e6, 1e7, 0), ["veyra_down"] = new(1.62e11, 0, 2.2e7 + 6.3e6), ["tull_ice"] = new(1.62e11, 0, 2.2e7 - 4.1e8),
    };
    var drive = (LongRangeDriveDefinition)catalog.Get("hw_lr1_drive");
    double Trip(string x, string y) => LongRangeDrive.EstimateTripSeconds(drive, dist[x].DistanceTo(dist[y]));
    var quiet = eco.Markets.ToDictionary(md => md.Id, md => new Market(md, eco)); // the same week with nobody flying
    double maxFactor = 0;
    int fabStarvedSteps = 0, steps = 0;
    var tradesBefore = traders.ToDictionary(t => t.Name, t => t.Account.Credits);
    for (int step = 0; step < 7 * 24 * 60; step++)
    {
        foreach (var market in w.Markets.Values) market.Tick(60);
        foreach (var market in quiet.Values) market.Tick(60);
        foreach (var t in traders) t.Tick(60, w.Markets, eco, Trip, (x, y) => eco.RaidChance(dist[x], dist[y]));
        foreach (var mn in w.Miners) mn.Tick(60, w, w.Miners);
        if (step == 2 * 24 * 60) { w.Markets["veyra_highport"].SetStock("metal", 0); quiet["veyra_highport"].SetStock("metal", 0); } // a shortage: the metal store runs dry on day 2
        foreach (var market in w.Markets.Values)
            foreach (var g in market.Goods) maxFactor = Math.Max(maxFactor, market.MidPrice(g.Commodity) / eco.Commodity(g.Commodity).BasePrice);
        steps++;
        if (step > 3 * 24 * 60 && w.Markets["veyra_highport"].Status("electronics_fab") == RecipeStatus.Starved) fabStarvedSteps++;
    }
    var miners = w.Miners;
    Check(miners.Count >= 3 && miners.All(mn => mn.Trips >= 5) && traders.All(t => t.Account.Credits != tradesBefore[t.Name] || t.State == Trader.TraderState.Travelling),
          $"nobody gets stuck: miners made {string.Join("/", miners.Select(mn => mn.Trips))} trips, traders all traded");
    Check(miners.All(mn => mn.Account.Credits > 0) && w.MinedTonnes - w.StolenTonnes > 50,
          $"miners live on their ore: credits {string.Join("/", miners.Select(mn => mn.Account.Credits))}, {w.MinedTonnes:F0} t loaded, {w.StolenTonnes:F0} t lost to raids");
    Check(maxFactor <= 3 + 1e-9 && fabStarvedSteps < 4 * 24 * 60 / 4,
          $"prices stay bounded (max {maxFactor:F2}× base) and Highport's fab recovers from the metal shortage (starved {fabStarvedSteps / 60.0:F0} h of the last 4 days)");
    var haulers = traders.Where(t => t.Goods != null).ToList();
    int AtLimit(Dictionary<string, Market> ms) => ms.Values.Sum(mk => mk.Goods.Count(g => mk.Stock(g.Commodity) <= 0.5 || mk.Stock(g.Commodity) >= g.Capacity - 0.5));
    Check(AtLimit(w.Markets) <= AtLimit(quiet), $"goods pinned at empty or full after the week: {AtLimit(w.Markets)} with the agents, {AtLimit(quiet)} without");
    Check(haulers.Count > 0 && haulers.All(h => h.Account.Credits > eco.TraderCredits), $"haulers on metal and electronics turn a profit ({string.Join(", ", haulers.Select(h => h.Account.Credits))})");
}

Section("Sector streaming (TD-084)");
{
    string sectorsJson = File.ReadAllText(Path.Combine(root, "Data/Sectors/halden_sectors.json"));
    BeltDefinition Belt(string path) => BeltDefinition.FromJson(File.ReadAllText(Path.Combine(root, path.Replace("res://", ""))), path);
    SectorMap NewMap(string json) => new(SectorData.FromJson(json, "halden_sectors.json"), Belt);
    var map = NewMap(sectorsJson);
    var data = map.Data;
    var start = new UniversePosition(3.9e11, 0, 0);

    Check(Throws(() => SectorData.FromJson(sectorsJson.Replace("\"unloadM\": 120000", "\"unloadM\": 90000"), "x"))
          && Throws(() => SectorData.FromJson(sectorsJson.Replace("\"maxRadiusM\": 6000", "\"maxRadiusM\": 26000"), "x"))
          && Throws(() => SectorData.FromJson(sectorsJson.Replace("\"id\": \"kessin\"", "\"id\": \"kessin_belt\""), "x")),
          "sector data rejects unload inside load, fields bigger than a cell and duplicate ids");

    // Determinism: the same seed gives the same fields on any machine; another seed gives others.
    var near = map.FieldsNear(start, 400_000).ToList();
    var again = NewMap(sectorsJson).FieldsNear(start, 400_000).ToList();
    var reseeded = NewMap(sectorsJson.Replace("\"seed\": 20261225", "\"seed\": 7")).FieldsNear(start, 400_000).Select(f => f.Id).ToList();
    var generated = near.Where(f => f.Id.Contains('.')).ToList();
    Check(generated.Count >= 2 && near.SequenceEqual(again) && !generated.Select(f => f.Id).SequenceEqual(reseeded.Where(id => id.Contains('.'))),
          $"generated fields are the same for the same seed and differ for another ({generated.Count} within 400 km of the start)");
    Check(generated.All(f => map.Spec(f.Id) == f) && map.Spec("kessin.+7800000.0.0") == null && map.Spec("nowhere.1.2.3") == null && map.Spec("kessin_belt")!.Count == 600,
          "a field id names exactly one field (generated ones are rebuilt from their id)");
    Check(generated.All(f =>
          {
              double rho = Math.Sqrt(f.Center.X * f.Center.X + f.Center.Z * f.Center.Z);
              var cell = f.Id.Split('.').Skip(1).Select(long.Parse).ToArray();
              bool inCell = new[] { f.Center.X, f.Center.Y, f.Center.Z }.Select((v, a) => (v - f.BoundM >= cell[a] * data.CellM) && (v + f.BoundM <= (cell[a] + 1) * data.CellM)).All(x => x);
              return Math.Abs(rho - 3.9e11) <= 6e9 + data.CellM && inCell && f.Center.DistanceTo(start) >= 60_000 && f.Count is >= 150 and <= 700;
          }), "generated fields lie on the belt's orbit, wholly inside their cell, clear of the start field's neighbourhood");
    var g = generated[0];
    var layout = map.Layout(g);
    var layoutAgain = RockLayout.Generate(g);
    Check(layout.Positions.SequenceEqual(layoutAgain.Positions) && layout.Scales.SequenceEqual(layoutAgain.Scales) && layout.Rotations.SequenceEqual(layoutAgain.Rotations)
          && layout.Positions.All(p => p.Length() <= g.RadiusM + 1e-3f && p.Length() >= g.ClearRadiusM - 1e-3f && Math.Abs(p.Y) <= 0.25f * g.RadiusM + 1e-3f)
          && map.RockPosition(g.Id, 5) == g.Center + layout.Positions[5],
          "a field's rocks are drawn the same every time, inside the field, at exact universe positions");

    // Hysteresis: load when the field's edge is within loadM, unload only beyond unloadM.
    var belt = map.Spec("kessin_belt")!;
    UniversePosition At(double edgeM) => belt.Center + new Vector3(0, (float)(belt.BoundM + edgeM), 0);
    var none = Array.Empty<string>();
    var loaded = new[] { "kessin_belt" };
    Check(map.Update(At(99_000), none).Load.Any(f => f.Id == "kessin_belt") && !map.Update(At(101_000), none).Load.Any(f => f.Id == "kessin_belt")
          && map.Update(At(110_000), loaded).Unload.Count == 0 && map.Update(At(121_000), loaded).Unload.SequenceEqual(loaded)
          && map.Update(At(0), new[] { "kessin.1.2.3" }).Unload.SequenceEqual(new[] { "kessin.1.2.3" }),
          "a field loads inside 100 km and unloads only beyond 120 km (no flicker at the edge); unknown fields unload");
    Check(map.Update(start, none).Load.First().Id == "kessin_belt" && map.IsLoaded(start + new Vector3(0, 99_000, 0), start) && !map.IsLoaded(start + new Vector3(0, 101_000, 0), start),
          "the nearest field loads first; the bubble says what's in play");

    // Deltas: cut and scanned rocks outlive the field's nodes; untouched fields are forgotten and rebuilt identically.
    var rocks = map.Field("kessin_belt")!;
    var other = map.Field(g.Id)!;
    var fractions = other.Rocks[3].Fractions.ToDictionary(kv => kv.Key, kv => kv.Value);
    rocks.SetCut(12, 5000);
    rocks.MarkScanned(40);
    int held = map.Cached;
    map.Release("kessin_belt");
    map.Release(g.Id);
    Check(map.Cached == held - 1 && map.Field("kessin_belt") == rocks && rocks.Rocks[12].InitialMassKg - rocks.Rocks[12].MassKg == 5000
          && map.Field(g.Id) != other && map.Field(g.Id)!.Rocks[3].Fractions.SequenceEqual(fractions),
          "unloading keeps a field's cut rocks; an untouched field is dropped and comes back the same");
    var world = new WorldSaveData { ShipJson = AnyShip.Json, RocksCut = map.CaptureCut(), RocksScanned = map.CaptureScanned() };
    var back = WorldSave.Deserialize(WorldSave.Serialize(world));
    Check(back.RocksCut.Keys.SequenceEqual(new[] { "kessin_belt" }) && back.RocksCut["kessin_belt"].Single().Key == 12 && back.RocksScanned["kessin_belt"].SequenceEqual(new[] { 40 }),
          "the world save stores only deltas: the touched field's cut and scanned rocks");
    var fresh = NewMap(sectorsJson);
    var inUse = fresh.Field("kessin_belt")!;
    var elsewhere = fresh.Field(g.Id)!;
    elsewhere.SetCut(0, 100);
    fresh.Restore(back.RocksCut, back.RocksScanned);
    Check(fresh.Field("kessin_belt") == inUse && inUse.Rocks[12].MassKg == rocks.Rocks[12].MassKg && inUse.Scanned.Contains(40)
          && elsewhere.CaptureCut().Count == 0,
          "loading a save restores the deltas into fields in use and resets the rest");
    var bad = new Dictionary<string, Dictionary<int, double>> { ["kessin_belt"] = new() { [600] = 1 } };
    var unknown = new Dictionary<string, Dictionary<int, double>> { ["gone_field"] = new() { [0] = 1 } };
    Check(Throws(() => fresh.Validate(bad)) && !Throws(() => fresh.Validate(unknown)), "a save naming a rock the field doesn't have is rejected; an unknown field is ignored");
    // A field drawn on a worker thread while its rocks were being cut (an NPC miner, a co-op update) keeps those cuts.
    var g2 = generated[1];
    var workerCopy = new RockField(Belt(g2.Belt), g2.Seed, RockLayout.Generate(g2).Volumes());
    var cutMeanwhile = fresh.Field(g2.Id)!;
    cutMeanwhile.SetCut(1, 250);
    var g3 = generated[2];
    var adoptedFresh = new RockField(Belt(g3.Belt), g3.Seed, RockLayout.Generate(g3).Volumes());
    Check(fresh.Adopt(g2, RockLayout.Generate(g2), workerCopy) == cutMeanwhile && fresh.Adopt(g3, RockLayout.Generate(g3), adoptedFresh) == adoptedFresh
          && fresh.Field(g3.Id) == adoptedFresh,
          "a field prepared off the main thread adopts the rock state already held (its deltas win), else its own");
}

Section("Station crew: called to a briefing (TD-089)");
{
    var stations = StationsData.FromJson(File.ReadAllText(Path.Combine(root, "Data/Stations/halden_stations.json")), "halden_stations.json");
    var crew = new StationCrew(stations.Graph("hub"), stations.Roster("veyra_highport")!);
    double noon = 5 * 86400 + 12 * 3600;
    crew.Place(noon);
    var medic = crew.People.First(n => n.Role == "medic" && n.Activity == Activity.Duty);
    crew.Hold(medic, "i_brief");
    for (int i = 0; i < 240; i++) crew.Step(noon + i * 0.25, 0.25f, _ => true);
    Check(medic.Arrived && medic.Node == crew.Graph["i_brief"] && medic.Activity == Activity.Duty, "the medic on duty, called to the briefing spot, walks there and waits");
    crew.Release(medic);
    for (int i = 0; i < 240; i++) crew.Step(noon + 60 + i * 0.25, 0.25f, _ => true);
    Check(medic.Node != crew.Graph["i_brief"], "released, back to the rounds");
}

Section("Boarding and evacuation (TD-083)");
{
    var s = NewShip(); var b = new Body();
    Fly(s, b, idle, true, dt);
    Check(MathF.Abs(s.InteriorGravity - definition.InteriorGravity) < 1e-4f, $"a powered ship has its deck gravity ({s.InteriorGravity:F2} m/s²)");
    Slot(s, "main_engine").Damage(1e9f);
    Fly(s, b, idle, true, dt);
    Check(Salvage.Adrift(s) && MathF.Abs(s.InteriorGravity - definition.InteriorGravity) < 1e-4f, "engine gone but reactor running: adrift, gravity still on");
    Slot(s, "reactor").Damage(1e9f);
    Fly(s, b, idle, true, dt);
    Check(s.InteriorGravity == 0f, "reactor gone: no power for the plating, weightless");
    var dead = NewShip(); dead.ApplyDamage(1e9f);
    Check(dead.InteriorGravity == 0f, "a destroyed ship is weightless");

    Check(Salvage.CrateTonnesAt(0) == Salvage.CrateTonnes && Salvage.CrateTonnesAt(double.NaN) == Salvage.CrateTonnes, "weightless: a whole 0.5 t crate by hand");
    Check(Math.Abs(Salvage.CrateTonnesAt(9.81) - 0.02548) < 1e-4 && Salvage.CrateTonnesAt(0.1) == Salvage.CrateTonnes, "at 1 g only ~25 kg; at 0.1 g the crate again");
    var eco = EconomyData.FromJson(File.ReadAllText(Path.Combine(root, "Data/Economy/halden_economy.json")), "halden_economy.json");
    var hold = CargoHoldWith(eco, "food", 1.0);
    Check(Salvage.TakeCrate(hold, eco, Salvage.CrateTonnesAt(9.81)) is { Good: "food" } sack && Math.Abs(sack.Tonnes - 0.02548) < 1e-4 && Math.Abs(hold.Tonnes("food") - (1 - sack.Tonnes)) < 1e-9,
          "taking under gravity removes only what is carried");

    Check(Evacuation.Doomed(NewShip()) == null, "a healthy ship is a refuge");
    var hull = NewShip(); hull.ApplyDamage(hull.ShieldCharge + 0.9f * hull.HullIntegrity);
    Check(Evacuation.Doomed(hull) == "HULL CRITICAL", $"hull at {hull.HullHealth:P0}: abandon ship");
    var dark = NewShip(); Slot(dark, "reactor").Damage(1e9f);
    Check(Evacuation.Doomed(dark) == "REACTOR LOST", "reactor lost: abandon ship");
    Check(Evacuation.Doomed(dead) == null, "a destroyed ship asks nothing");

    // Pickup approach, decoupled: a ship 800 m off, 30 m/s adrift of a person, brings its point to them and holds it there.
    var r = NewShip(); var rb = new Body { V = new Vector3(-27f, 0f, -1f) };
    Vector3 p = Vector3.Zero, person = new(-500f, 200f, -600f), drift = new(3f, 0f, -1f);
    float worst = 0f;
    for (int i = 0; i < (int)(120f / dt); i++)
    {
        var cmd = Evacuation.ApproachCommand(person - p, rb.V - drift, r);
        var o = r.Step(cmd, false, rb.V, rb.W, dt);
        rb.V += o.Force / r.Mass * dt; rb.W += o.Torque / r.Definition.InertiaFor(r.Mass) * dt;
        p += rb.V * dt; person += drift * dt;
        if (i * dt > 100f) worst = MathF.Max(worst, Vector3.Distance(p, person));
    }
    Check(worst < 1f && Vector3.Distance(rb.V, drift) < 0.2f, $"the pickup approach holds the hatch at the drifting person (within {worst:F2} m, {Vector3.Distance(rb.V, drift):F2} m/s)");
    var nan = Evacuation.ApproachCommand(new Vector3(float.NaN, 0, 0), new Vector3(0, float.PositiveInfinity, 0), r).Translation;
    Check(float.IsFinite(nan.X) && float.IsFinite(nan.Y) && float.IsFinite(nan.Z), "a NaN offset gives a finite command (hold velocity)");
}

Section("Multi-crew ship: Petrel (TD-086)");
{
    var petrelDef = ShipDefinition.FromJson(File.ReadAllText(Path.Combine(root, "Data/Ships/petrel_gs1.json")), "petrel_gs1.json");
    var p = new ShipState(petrelDef, catalog);
    float componentsKg = p.Components.Sum(c => c.Definition.MassKg);
    Check(p.DryMass == petrelDef.Hull.StructureMassKg + componentsKg && MathF.Abs(p.Mass - 88440f) < 0.5f,
          $"mass is structure + fitted components + propellant ({p.DryMass:F0} kg dry, {p.Mass:F0} kg wet)");
    float accel = p.Limits.Forward / p.Mass;
    Check(accel > 18f && accel < 23f && p.Limits.Forward == 2 * 900_000f, $"two MD-900 drives: {accel / 9.81f:F2} g forward, lower than the Kestrel's 3 g");
    var inertia = petrelDef.InertiaFor(p.Mass);
    float pitchAccel = p.Limits.Torque.X / inertia.X;
    Check(pitchAccel > 0.3f && pitchAccel < 0.7f, $"heavy RCS pitches it at {pitchAccel:F2} rad/s² (a 35 m hull turns slower than a fighter)");
    float demand = p.Components.Where(c => c.Definition is not ReactorDefinition).Sum(c => c.Definition.PowerDrawW);
    float supply = p.Components.Sum(c => c.Definition is ReactorDefinition r ? r.OutputW : 0f);
    Check(supply < demand && supply > 0.9f * demand, $"reactor {supply / 1e6f:F1} MW against {demand / 1e6f:F2} MW of full load: someone has to manage power");
    Check(p.Cargo.CapacityM3 == 48f && p.Atmosphere!.Zones.Count == 6 && p.Atmosphere.Doors.Count == 5 && p.Airlocks.Count == 1,
          "48 m³ hold; six pressure zones (bridge, crew, turret, airlock, cargo, engineering), five doors, one cycling airlock");
    Check(p.Fires!.Burnable.Count() >= 4, $"{p.Fires.Burnable.Count()} components inside the pressure hull can burn");

    // Turret
    var turret = p.Turrets.Single();
    var gun = p.Weapons.Single(w => w.Turret == turret);
    Check(p.Weapons.Count(w => w.Turret == null) == 2 && !p.IsSelected(gun), "two fixed chin guns for the pilot; the turret's twin cannon is not on the pilot's trigger");
    turret.Aim(MathF.PI / 2f, 0.3f); // hard left, up
    var b = new Body();
    Fly(p, b, idle, true, 0.5f);
    Check(MathF.Abs(turret.Yaw - MathF.PI / 2f * 0.5f / 1.5f) < 0.02f, $"slews at its rated 60°/s (yaw {turret.Yaw * 180f / MathF.PI:F1}° after 0.5 s)");
    Fly(p, b, idle, true, 2f);
    Check(turret.AimError < 1e-3f && Vector3.Distance(p.FireDirection(gun), TurretState.DirectionOf(MathF.PI / 2f, 0.3f)) < 1e-4f,
          "on target after slewing; the gun fires along the turret");
    var muzzle = gun.Muzzle;
    Check(muzzle.X < -2f && MathF.Abs(muzzle.Z - turret.Pivot.Z) < 0.8f, $"the muzzle swung round with the turret ({muzzle.X:F2}, {muzzle.Y:F2}, {muzzle.Z:F2})");
    turret.Aim(0f, -1.5f);
    Check(MathF.Abs(turret.AimPitch + 8f * MathF.PI / 180f) < 1e-4f, "can't depress below its −8° limit (into its own hull)");
    turret.Aim(float.NaN, 0f);
    Check(MathF.Abs(turret.AimPitch + 8f * MathF.PI / 180f) < 1e-4f, "non-finite aim ignored");
    turret.Aim(MathF.PI - 0.1f, 0f); Fly(p, b, idle, true, 4f);
    turret.Aim(-MathF.PI + 0.1f, 0f); Fly(p, b, idle, true, 0.25f);
    Check(MathF.Abs(MathF.Abs(turret.Yaw) - MathF.PI) < 0.1f + 1e-3f && turret.AimError < 0.01f, "goes the short way round through dead astern");
    var (ay, ap) = TurretState.AnglesOf(new Vector3(-1, 1, -1));
    Check(Vector3.Distance(TurretState.DirectionOf(ay, ap), Vector3.Normalize(new Vector3(-1, 1, -1))) < 1e-5f, "direction ↔ angles round trip");
    Slot(p, "turret").Damage(Slot(p, "turret").Definition.Integrity);
    turret.Aim(0f, 0f); float yawBefore = turret.Yaw; Fly(p, b, idle, true, 1f);
    Check(turret.Yaw == yawBefore && !p.TryFire(gun), "a destroyed turret neither turns nor fires");
    var q = new ShipState(petrelDef, catalog);
    var qGun = q.Weapons.Single(w => w.Turret != null);
    q.WeaponGroup = 2; // the pilot selected a group with no guns in it
    Check(q.TryFire(qGun) && q.AimMuzzleVelocity == null, "the gunner fires whatever group the pilot selected; turret guns don't set the pilot's lead");
    q.SetMode(ShipMode.Nav);
    Check(!q.TryFire(qGun), "weapons safe outside Flight mode: the turret too");

    // Stations
    Check(CrewStations.Allows(StationRole.Pilot, StationControl.Flight) && !CrewStations.Allows(StationRole.Pilot, StationControl.Turret)
          && CrewStations.Allows(StationRole.Gunner, StationControl.Turret) && !CrewStations.Allows(StationRole.Gunner, StationControl.Flight)
          && !CrewStations.Allows(StationRole.Gunner, StationControl.FixedWeapons),
          "the pilot flies and fires the fixed guns, the gunner only the turret");
    Check(new[] { StationControl.Lock, StationControl.Mode, StationControl.Nav, StationControl.Power, StationControl.Countermeasures }.All(c => CrewStations.Allows(StationRole.CoPilot, c))
          && !CrewStations.Allows(StationRole.CoPilot, StationControl.Flight) && !CrewStations.Allows(StationRole.CoPilot, StationControl.FixedWeapons),
          "the co-pilot runs sensors, lock, mode, nav, power and decoys, but doesn't fly or shoot");
    Check(CrewStations.Allows(StationRole.Engineer, StationControl.Power) && Enum.GetValues<StationControl>().Count(c => CrewStations.Allows(StationRole.Engineer, c)) == 1,
          "the engineer sets power priorities only");
    var e = new ShipState(petrelDef, catalog);
    e.PrioritisePower(PowerTier.Shields); // from the engineering station: the same order the pilot keys set
    Check(e.PowerOrder[1] == PowerTier.Shields, "engineering station power orders go through the ship's power order");

    // Airlock
    var a = new ShipState(petrelDef, catalog);
    var lockCycle = a.Airlocks.Single();
    var air = a.Atmosphere!;
    float reserve = air.ReserveKg, chamber = lockCycle.Zone.AirMassKg;
    var ab = new Body();
    Check(!lockCycle.OuterOpenable && lockCycle.CycleOut() && !lockCycle.InnerDoor.Open, "cycling out shuts the inner door; the outer hatch stays shut");
    lockCycle.InnerDoor.Open = true;
    Check(!lockCycle.InnerDoor.Open, "the inner door is interlocked while the chamber cycles");
    Fly(a, ab, idle, true, 10f);
    Check(lockCycle.State == AirlockCycle.Phase.PumpingDown && lockCycle.Zone.PressurePa < 101_325f * 0.6f, $"pumping down ({lockCycle.Zone.PressurePa / 1000f:F0} kPa after 10 s)");
    Fly(a, ab, idle, true, 20f);
    float lost = chamber - (air.ReserveKg - reserve);
    Check(lockCycle.OuterOpenable && lockCycle.Zone.AirMassKg == 0f && lost < 0.06f * chamber,
          $"at vacuum after ~20 s; only {lost * 1000f:F0} g of {chamber:F1} kg vented, the rest pumped back into the reserve");
    var crewZone = air.Zone("crew")!;
    Check(MathF.Abs(crewZone.PressurePa - 101_325f) < 500f, "the crew deck stays at pressure meanwhile");
    Check(lockCycle.CycleIn(), "cycle in from vacuum");
    Fly(a, ab, idle, true, 12f);
    Check(lockCycle.State == AirlockCycle.Phase.Pressurised && !lockCycle.InnerDoor.Locked && lockCycle.Zone.PressurePa > 101_000f, "repressurised from the reserve and the inner door unlocks");
    var empty = new ShipState(petrelDef, catalog);
    var el = empty.Airlocks.Single();
    el.CycleOut(); Fly(empty, new Body(), idle, true, 40f); el.CycleIn();
    typeof(CabinAtmosphere).GetProperty("ReserveKg")!.SetValue(empty.Atmosphere, 0f);
    Fly(empty, new Body(), idle, true, 15f);
    Check(el.State == AirlockCycle.Phase.Repressurising && el.InnerDoor.Locked, "with the reserve empty the chamber can't refill and the inner door stays locked");
    string json = File.ReadAllText(Path.Combine(root, "Data/Ships/petrel_gs1.json"));
    Check(Throws(() => ShipDefinition.FromJson(json.Replace("\"innerDoor\": \"airlock_inner\"", "\"innerDoor\": \"cargo_door\""), "p.json")),
          "an airlock whose inner door doesn't open into its chamber is rejected");
    Check(Throws(() => catalog.AddJson("[{\"type\":\"turret\",\"id\":\"t\",\"massKg\":1,\"integrity\":1,\"size\":1,\"slewRateDegPerS\":10,\"minPitchDeg\":20,\"maxPitchDeg\":10}]", "t.json")),
          "a turret with its pitch limits upside down is rejected");

    // Save round trip keeps a Petrel's state
    var hurt = new ShipState(petrelDef, catalog);
    hurt.ApplyHit(new Vector3(0, 0.5f, 2f), 400f);
    var loaded = ShipSave.Deserialize(ShipSave.Serialize(hurt), petrelDef, catalog);
    Check(ShipSave.Serialize(loaded) == ShipSave.Serialize(hurt), "a Petrel's systems survive a save round trip");
    Check(Throws(() => ShipSave.Deserialize(ShipSave.Serialize(hurt), definition, catalog)), "a Petrel save doesn't load into a Kestrel");

    // AI flies it: closed loop under its own flight model.
    var ai = new ShipState(petrelDef, catalog); var body = new Body(); var orientation = Quaternion.Identity; var pos = Vector3.Zero;
    var pilot = new CombatPilot();
    var targetPos = new Vector3(1400, 0, -600);
    bool fired = false;
    for (int i = 0; i < 1200 && !fired; i++)
    {
        var d = pilot.Decide(orientation, pos, Vector3.Transform(body.V, orientation), new Contact(1, targetPos, Vector3.Zero, Vector3.Distance(targetPos, pos)),
                             LockStatus.Locked, 1400f, dt);
        var o = ai.Step(d.Command, true, body.V, body.W, dt);
        body.V += o.Force / ai.Mass * dt;
        body.W += o.Torque / ai.Definition.InertiaFor(ai.Mass) * dt;
        pos += Vector3.Transform(body.V, orientation) * dt;
        var w = body.W.Length();
        if (w > 1e-6f) orientation = Quaternion.Normalize(orientation * Quaternion.CreateFromAxisAngle(body.W / w, w * dt));
        fired = d.Fire;
    }
    Check(fired, "closed loop: an AI Petrel under its own flight model swings onto a target 67° off the nose and fires");

    // Shipyard
    var shipEco = EconomyData.FromJson(File.ReadAllText(Path.Combine(root, "Data/Economy/halden_economy.json")), "halden_economy.json");
    var offer = Shipyard.OfferAt(shipEco, "veyra_highport", "petrel_gs1");
    Check(offer != null && Shipyard.OfferAt(shipEco, "kessin_claim", "petrel_gs1") == null, "Highport's yard sells the Petrel; Kessin Claim's doesn't");
    var poor = new Account(offer!.Price - 1); var rich = new Account(offer.Price + 500);
    Check(!Shipyard.Buy(poor, offer, "veyra_highport") && poor.Credits == offer.Price - 1, "can't buy it a credit short; nothing charged");
    Check(!Shipyard.Buy(rich, offer, "kessin_claim") && Shipyard.Buy(rich, offer, "veyra_highport") && rich.Credits == 500, "bought at Highport for exactly its price");
}

Section("Multi-crew co-op and AI gunner (TD-086)");
{
    Check(Enum.GetValues<StationCommand>().All(c => CrewStations.Allows(StationRole.CoPilot, CrewStations.ControlOf(c)))
          && Enum.GetValues<StationCommand>().All(c => !CrewStations.Allows(StationRole.Gunner, CrewStations.ControlOf(c)))
          && Enum.GetValues<StationCommand>().Count(c => CrewStations.Allows(StationRole.Engineer, CrewStations.ControlOf(c))) == 6,
          "crew commands: a co-op co-pilot may send every one, a gunner none, an engineer only the six power ones");
    var snap = new ByteNOVA.Networking.Replication.ShipSnapshot { SharedScene = "res://Scenes/Ships/Petrel.tscn", SeatOccupants = new[] { 1L, 0L, 987654321L, 0L } };
    snap.Turrets.Add(new(1.25f, 0.3f));
    var back = ByteNOVA.Networking.Replication.ShipSnapshot.Decode(snap.Encode());
    Check(back.SharedScene == snap.SharedScene && back.SeatOccupants.SequenceEqual(snap.SeatOccupants) && back.Turrets.Single() == snap.Turrets[0],
          "snapshot v3 carries the shared ship's scene, who sits in which seat and the turret's aim");
    for (int i = 0; i < ByteNOVA.Networking.Replication.ShipSnapshot.MaxSeats; i++) snap.Turrets.Add(new(0f, 0f)); // one too many
    var bytes = snap.Encode();
    Check(ThrowsInvalidData(() => ByteNOVA.Networking.Replication.ShipSnapshot.Decode(bytes)), "malformed seat/turret data rejected");
    var nanTurret = new ByteNOVA.Networking.Replication.ShipSnapshot(); nanTurret.Turrets.Add(new(float.NaN, 0f));
    Check(ThrowsInvalidData(() => ByteNOVA.Networking.Replication.ShipSnapshot.Decode(nanTurret.Encode())), "a non-finite turret angle rejected");

    var petrelDef = ShipDefinition.FromJson(File.ReadAllText(Path.Combine(root, "Data/Ships/petrel_gs1.json")), "petrel_gs1.json");
    var g = new ShipState(petrelDef, catalog);
    var t = g.Turrets.Single();
    var target = Vector3.Normalize(new Vector3(-1f, 0.2f, -0.5f));
    var gb = new Body();
    bool early = t.Track(target, 800f, 4200f);
    for (int i = 0; i < 180; i++) { t.Track(target, 800f, 4200f); Fly(g, gb, idle, true, dt); }
    Check(!early && t.Track(target, 800f, 4200f), "AI gunner: holds fire while slewing, fires once on target");
    Check(!t.Track(target, 5000f, 4200f), "AI gunner: holds fire beyond the guns' reach");
    Check(!t.Track(new Vector3(0f, -1f, -0.2f), 800f, 4200f), "AI gunner: holds fire at a target below the turret's depression limit (it would hit its own hull)");
    t.Restore(0.5f, 0.1f);
    Check(t.Yaw == 0.5f && t.Pitch == 0.1f && t.AimError < 1e-6f, "a client's turret copy takes the host's angles");
}

Section("Factions at war, a simulated month (TD-091)");
{
    var eco = EconomyData.FromJson(File.ReadAllText(Path.Combine(root, "Data/Economy/halden_economy.json")), "halden_economy.json");
    var factions = FactionData.FromJson(File.ReadAllText(Path.Combine(root, "Data/Factions/halden_factions.json")), "halden_factions.json");
    var belt = BeltDefinition.FromJson(File.ReadAllText(Path.Combine(root, "Data/Asteroids/kessin_belt.json")), "kessin_belt.json");
    var drive = (LongRangeDriveDefinition)catalog.Get("hw_lr1_drive");
    Check(factions.Factions.Count(f => f.Forces != null) == 2 && Throws(() => FactionData.FromJson("""{"factions":[{"id":"x","forces":{"doctrine":"navy"}}]}""", "bad.json")),
          "authority and pirates have forces in the data; bad forces are rejected");

    // Warship legs: flown locally, jumped (drive time) when far.
    var host0 = new TestFactionHost(() => new ShipState(definition, catalog), drive);
    var w0 = new WarshipAgent("t-1", "pirates", host0.NewShip(), new UniversePosition(0, 0, 0)) { Drive = host0.TripSeconds };
    w0.Assign(WarshipTask.Home, new UniversePosition(5000, 0, 0));
    w0.Tick(30);
    bool flown = !w0.Jumping && w0.Position.X > 0 && w0.Position.X < 5000;
    w0.Tick(3600);
    bool arrived = w0.Position.DistanceTo(new UniversePosition(5000, 0, 0)) < 1e-6 && w0.OnStation;
    w0.Assign(WarshipTask.Home, new UniversePosition(2.3e11, 0, 0));
    Check(flown && arrived && w0.Jumping && w0.Velocity == System.Numerics.Vector3.Zero, $"a warship flies 5 km, holds at home, and jumps 1.5 AU on its drive ({w0.LegJumpS:F0} s, out of combat)");

    (string Summary, bool Ok, string Detail) Month(bool record)
    {
        var host = new TestFactionHost(() => new ShipState(definition, catalog), drive);
        var fw = new FactionWorld(factions.Factions, eco, host);
        var w = new TestMinerWorld(eco, belt, new UniversePosition(3.9e11, 0, 0), () => new ShipState(definition, catalog));
        w.RaidHook = (a, b, v) => fw.Raid(a, b, v);
        w.StolenHook = (g, t) => { host.PirateStash.Add(eco.Commodity(g), t); fw.Stolen(t); };
        foreach (var md in eco.Miners) w.AddMiner(md.Name);
        var traders = eco.Traders.Select(t => new Trader(t.Name, t.Start, 8, eco.TraderCredits, eco.DockSeconds) { Goods = t.Goods.Count > 0 ? t.Goods.ToHashSet() : null }).ToList();
        var at = new Dictionary<string, UniversePosition>
        {
            ["veyra_highport"] = new(1.62e11, 0, 2.2e7), ["ores_outpost"] = new(8.4e10, 1e7, 0), ["kessin_claim"] = w.DockPoint("kessin_claim"),
            ["ores_surface"] = new(8.4e10 + 3.1e6, 1e7, 0), ["veyra_down"] = new(1.62e11, 0, 2.2e7 + 6.3e6), ["tull_ice"] = new(1.62e11, 0, 2.2e7 - 4.1e8),
        };
        double Trip(string x, string y) => LongRangeDrive.EstimateTripSeconds(drive, at[x].DistanceTo(at[y]));
        bool books = true, bounded = true;
        int pirateHoursAlive = 0, hours = 0, lieLowHours = 0, minPir = 99, maxPir = 0, minAuth = 99, maxAuth = 0;
        double maxTreasury = 0;
        for (int step = 0; step < 30 * 24 * 60; step++)
        {
            foreach (var m in w.Markets.Values) m.Tick(60);
            foreach (var t in traders)
            {
                int raided = t.TimesRaided;
                t.Tick(60, w.Markets, eco, Trip, (x, y) => fw.RaidRisk(at[x], at[y]), (x, y) => fw.Raid(at[x], at[y], t.Name));
                if (t.TimesRaided != raided) foreach (var (id, tonnes) in t.Stolen) { host.PirateStash.Add(eco.Commodity(id), tonnes); fw.Stolen(tonnes); }
            }
            foreach (var m in w.Miners) m.Tick(60, w, w.Miners);
            fw.Tick(60);
            if (step % 60 == 0)
            {
                hours++;
                int pir = fw.Pirates!.Ships.Count, auth = fw.Authority!.Ships.Count;
                (minPir, maxPir, minAuth, maxAuth) = (Math.Min(minPir, pir), Math.Max(maxPir, pir), Math.Min(minAuth, auth), Math.Max(maxAuth, auth));
                if (pir > 0) pirateHoursAlive++;
                if (fw.Pirates.Posture == Posture.LieLow) lieLowHours++;
                books &= fw.Forces.Values.All(f => f.BooksBalance && f.Ships.Count <= f.Definition.MaxShips && double.IsFinite(f.Treasury));
                bounded &= fw.Ships.All(s => double.IsFinite(s.Position.X) && s.Position.DistanceTo(new UniversePosition(3.9e11, 0, 0)) < 2e12);
                maxTreasury = Math.Max(maxTreasury, fw.Forces.Values.Max(f => f.Treasury));
            }
        }
        double stash = host.PirateStash.Goods.Sum(host.PirateStash.Tonnes);
        bool cargo = Math.Abs(fw.StolenTonnes - (fw.FencedTonnes + stash + fw.LoadedTonnes)) < 1e-6 * Math.Max(1, fw.StolenTonnes);
        var a = fw.Authority!; var p = fw.Pirates!;
        string summary = $"authority {a.Ships.Count} ships (built {a.Built}, lost {a.Lost}, kills {a.Kills}, {a.Treasury:F0} cr), " +
                         $"pirates {p.Ships.Count} (built {p.Built}, lost {p.Lost}, kills {p.Kills}, {p.Treasury:F0} cr); raids {fw.Raids}, beaten off {fw.RaidsBeaten}, strikes {fw.Strikes}";
        string detail = $"pirates {minPir}–{maxPir}, authority {minAuth}–{maxAuth} ships; pirates flying {pirateHoursAlive}/{hours} h, lying low {lieLowHours} h; stolen {fw.StolenTonnes:F1} t = fenced {fw.FencedTonnes:F1} + stash {stash:F1} + loaded {fw.LoadedTonnes:F1}; richest treasury {maxTreasury:F0} cr; miners {string.Join("/", w.Miners.Select(m => m.Trips))} trips";
        if (record) foreach (var n in fw.News.TakeLast(4)) Console.WriteLine($"    news t={n.At / 3600:F0} h: {n.Text}");
        bool trading = traders.All(t => t.Account.Credits >= 500 || t.State == Trader.TraderState.Travelling);
        detail += $"; traders' credits {string.Join("/", traders.Select(t => t.Account.Credits))}";
        bool ok = trading && books && bounded && cargo && pirateHoursAlive > hours * 0.8 && minAuth >= 1 && maxTreasury < 2_000_000 && fw.Raids > 0 && fw.RaidsBeaten + fw.Strikes > 0 && lieLowHours > 0
                  && w.Miners.All(m => m.Trips > 30);
        return (summary, ok, detail);
    }
    var first = Month(record: true);
    var second = Month(record: false);
    Check(first.Ok, $"a month: books balance every hour (start + built − lost = flying), no faction collapses or runs away; {first.Detail}");
    Check(first.Summary == second.Summary, $"deterministic: the same month twice ends the same: {first.Summary}");

    // Save round trip mid-month.
    var h1 = new TestFactionHost(() => new ShipState(definition, catalog), drive);
    var f1 = new FactionWorld(factions.Factions, eco, h1);
    for (int i = 0; i < 50; i++) { f1.Tick(3600); f1.Raid(new UniversePosition(3.9e11 + 6000, 0, 4300), new UniversePosition(1.62e11, 0, 2.2e7), "T"); }
    var json = WorldSave.Serialize(new WorldSaveData { ShipJson = AnyShip.Json, Factions = f1.Capture() });
    var back = WorldSave.Deserialize(json).Factions!;
    var f2 = new FactionWorld(factions.Factions, eco, new TestFactionHost(() => new ShipState(definition, catalog), drive));
    f2.Restore(back, ws => ShipSave.Deserialize(ws.ShipJson, definition, catalog));
    for (int i = 0; i < 50; i++)
        foreach (var fw in new[] { f1, f2 }) { fw.Tick(3600); fw.Raid(new UniversePosition(3.9e11 + 6000, 0, 4300), new UniversePosition(1.62e11, 0, 2.2e7), "T"); }
    string S(FactionWorld fw) => string.Join(";", fw.Forces.Values.Select(f => $"{f.Ships.Count},{f.Treasury:F3},{f.Lost},{string.Join(",", f.Ships.Select(s => s.Position.ToString()))}")) + fw.Raids;
    Check(S(f1) == S(f2), "the faction world saved mid-month and loaded carries on exactly");
    var badSave = f1.Capture(); badSave.Forces[0].Treasury = double.NaN;
    Check(Throws(() => WorldSave.Deserialize(WorldSave.Serialize(new WorldSaveData { ShipJson = AnyShip.Json, Factions = badSave }))), "a faction save with invalid numbers is rejected");
}

Section("Co-op input packets (TD-092)");
{
    ByteNOVA.Networking.Replication.InputPacket.Frame F(uint seq, float yaw = 0.5f) =>
        new(seq, 0b1010_0000_0001u, seq % 2 == 0, new(yaw, -0.2f), new(0.3f, -0.4f), new(1.2f, 0.3f), Quaternion.CreateFromYawPitchRoll(0.4f, 0.1f, -0.2f));
    var sent = new[] { F(uint.MaxValue), F(0), F(1) }; // the sequence wraps
    var bytes = ByteNOVA.Networking.Replication.InputPacket.Encode(sent);
    Check(ByteNOVA.Networking.Replication.InputPacket.Decode(bytes).SequenceEqual(sent), $"three input frames survive the wire ({bytes.Length} bytes)");
    Check(ThrowsInvalidData(() => ByteNOVA.Networking.Replication.InputPacket.Decode(Array.Empty<byte>()))
          && ThrowsInvalidData(() => ByteNOVA.Networking.Replication.InputPacket.Decode(bytes[..^1]))
          && ThrowsInvalidData(() => ByteNOVA.Networking.Replication.InputPacket.Decode(bytes.Append((byte)0).ToArray()))
          && ThrowsInvalidData(() => ByteNOVA.Networking.Replication.InputPacket.Decode(new byte[] { 200 })), "empty, short, long and over-counted packets are rejected");
    Check(ThrowsInvalidData(() => ByteNOVA.Networking.Replication.InputPacket.Decode(ByteNOVA.Networking.Replication.InputPacket.Encode(new[] { F(1, float.NaN) })))
          && ThrowsInvalidData(() => ByteNOVA.Networking.Replication.InputPacket.Decode(ByteNOVA.Networking.Replication.InputPacket.Encode(new[] { F(1) with { Suit = default } }))),
          "non-finite numbers and a rotation that isn't one are rejected");
    ByteNOVA.Networking.Replication.ShipSnapshot At(double time, double x) => new() { HostTimeS = time, Position = new[] { x, 0, 0 } };
    double X(double time) => ByteNOVA.Networking.Replication.ShipSnapshot.LerpPosition(At(10, 0), At(10.05, 100), time).X;
    Check(Math.Abs(X(10.025) - 50) < 1e-6 && Math.Abs(X(10.15) - 300) < 1e-6 && Math.Abs(X(99) - 600) < 1e-6 && X(9) == 0,
          "a late snapshot: positions carry on for a quarter second at 2 km/s, then hold");
    Check(ByteNOVA.Networking.Replication.InputPacket.Presses.Distinct().Count() == ByteNOVA.Networking.Replication.InputPacket.Presses.Length, "every key press has its own index");
}

Section("Co-op players' ships in the world save (TD-092)");
{
    WorldSaveData.CoopPlayerSave P() => new() { Credits = 1234, ShipModel = "kestrel_mk1", ShipJson = AnyShip.Json, Cargo = new() { ["ice"] = 2.5 }, Position = new[] { 2.3e11, 1, -4 }, DockedAt = "veyra_highport" };
    var bad = P(); bad.Position[1] = double.NaN;
    string Save(Dictionary<string, WorldSaveData.CoopPlayerSave>? p) => WorldSave.Serialize(new WorldSaveData { ShipJson = AnyShip.Json, CoopPlayers = p });
    var good = WorldSave.Deserialize(Save(new() { ["steam:76561190000000001"] = P() }));
    var one = good.CoopPlayers!["steam:76561190000000001"];
    Check(good.Version == 7 && one is { Credits: 1234, DockedAt: "veyra_highport" } && one.Cargo["ice"] == 2.5 && one.Position[0] == 2.3e11, "a friend's ship, cargo and credits survive the save, still version 7");
    Check(WorldSave.Deserialize(Save(null)).CoopPlayers == null, "a save without co-op players loads as before");
    var broken = P(); broken.ShipJson = "{nope";
    var mixed = Save(new() { ["steam:1"] = P(), ["steam:2"] = broken });
    Check(WorldSave.Deserialize(mixed).CoopPlayers!.Keys.SequenceEqual(new[] { "steam:1" }), "a friend's damaged record is dropped; the world and the others load");
    Check(!bad.Valid && P().Valid, "a record with a position that isn't a number is not valid");
}

Section("Co-op snapshots per client and prediction (TD-092)");
{
    var snap = new ByteNOVA.Networking.Replication.ShipSnapshot
    {
        Reference = "veyra_highport", Position = new[] { 120.5, -3.25, 48_000.125 }, ShipId = 12, ShipOffset = new[] { 1f, 2f, 3f },
        Components = new byte[] { 255, 0, 128 }, Stores = new ushort[] { 600, 4, 8, 1 }, LockId = 9, LockStatus = 2, LockProgress = 1f, Drive = 2, DriveSpeedMps = 6.5e7, Destination = "Veyra",
        You = new(77, 2, true, true, 1f, 2f, 3f, 5000, 580f, 0f, 0f, "", "food", 0.5f, 21f, "Stowed"),
    };
    snap.Crew.Add(new(5, 1f, 2f, 3f, 0f, true, On: ByteNOVA.Networking.Replication.ShipSnapshot.Floating, Qx: 0f, Qy: 0.6f, Qz: 0f, Qw: 0.8f));
    snap.Crew.Add(new(6, 1f, 2f, 3f, 0f, true, On: ByteNOVA.Networking.Replication.ShipSnapshot.OnStation));
    snap.Crew.Add(new(7, 1f, 2f, 3f, 0f, true, On: 31));
    var back = ByteNOVA.Networking.Replication.ShipSnapshot.Decode(snap.Encode());
    Check(back.Encode().SequenceEqual(snap.Encode()) && back.You == snap.You && back.Reference == "veyra_highport" && back.Position[2] == 48_000.125 && back.Crew.SequenceEqual(snap.Crew)
          && back.Stores.SequenceEqual(snap.Stores) && back.LockId == 9 && back.Destination == "Veyra",
          "a client's own part survives the wire: its body, suit, account, vessel, lock and drive, and people on decks, outside and aboard other ships");
    bool Rejects(byte[] d) { try { ByteNOVA.Networking.Replication.ShipSnapshot.Decode(d); return false; } catch (InvalidDataException) { return true; } }
    var tumbling = new ByteNOVA.Networking.Replication.ShipSnapshot(); tumbling.Crew.Add(new(5, 0f, 0f, 0f, 0f, true, On: ByteNOVA.Networking.Replication.ShipSnapshot.Floating, Qw: 3f));
    Check(Rejects(tumbling.Encode()) && Rejects(new ByteNOVA.Networking.Replication.ShipSnapshot { Drive = 9 }.Encode()) && Rejects(new ByteNOVA.Networking.Replication.ShipSnapshot { You = new(Where: 7) }.Encode())
          && Rejects(new ByteNOVA.Networking.Replication.ShipSnapshot { DriveSpeedMps = double.NaN }.Encode()), "a bad attitude, drive state, whereabouts or speed is rejected");

    for (int i = 1; i <= 80; i++) snap.Ships.Add(new(i, i * 100f, 0f, 0f, 0f, 0f, 0f, 1f, i % 9 == 0 ? "res://Scenes/Ships/Kestrel.tscn" : ""));
    for (int i = 0; i < 96; i++) snap.Rounds.Add(new(i, 0f, 0f, 0f, 0f, 1f));
    var packed = snap.Encode(ByteNOVA.Networking.Replication.ShipSnapshot.PacketBytes);
    var crowded = ByteNOVA.Networking.Replication.ShipSnapshot.Decode(packed);
    Check(packed.Length <= ByteNOVA.Networking.Replication.ShipSnapshot.PacketBytes && crowded.Ships.Count is > 15 and < 80 && crowded.Ships[0].NetId == 1 && crowded.You == snap.You && crowded.Crew.Count == 3,
          $"a crowded sky is cut to one datagram ({packed.Length} bytes): the nearest {crowded.Ships.Count} ships stay, the client's own part whole");

    // A body predicted at 60 Hz with the host's answers 12 ticks late; the host was pushed by something the client did not see.
    var p = new ByteNOVA.Networking.Replication.Prediction();
    var (mine, mineV) = (new UniversePosition(4.8e10, 0, 0), new System.Numerics.Vector3(50f, 0f, 0f));
    var (real, realV) = (mine, mineV);
    var host = new List<ByteNOVA.Networking.Replication.Prediction.Pose>();
    float worstStep = 0f, before = 0f;
    for (uint n = 0; n < 240; n++)
    {
        host.Add(new(real, realV, System.Numerics.Quaternion.Identity, default));
        if (n >= 12 && n % 3 == 0 && p.Answer(n - 12, host[(int)n - 12]) is { } c)
        {
            mine += c.Move; mineV += c.Velocity;
            worstStep = MathF.Max(worstStep, c.Move.Length());
        }
        p.Record(n, new(mine, mineV, System.Numerics.Quaternion.Identity, default));
        if (n == 60) realV += new System.Numerics.Vector3(0f, 4f, 0f);
        mine += mineV / 60f; real += realV / 60f;
        if (n == 70) before = (real - mine).Length();
    }
    float after = (real - mine).Length();
    Check(before > 0.5f && after < 0.02f && (realV - mineV).Length() < 0.02f && worstStep < 0.6f,
          $"an unseen push is caught up with smoothly (off by {before:F2} m, then {after * 1000:F1} mm; no step over {worstStep:F2} m), at 0.3 AU from the star");
    // Two ships side by side in orbit, 69 m a tick: rounds fired straight at the other hit, whatever their phase to the ticks.
    int orbitHits = 0;
    var orbiting = new System.Numerics.Vector3(-4121f, 0f, 0f);
    for (int phase = 0; phase < 25; phase++)
    {
        var guns = new ByteNOVA.Simulation.Combat.ProjectileSystem();
        var struck = new List<ByteNOVA.Simulation.Combat.ProjectileHit>();
        var (own, other) = (System.Numerics.Vector3.Zero, new System.Numerics.Vector3(-700f - phase, 80f, -100f));
        guns.Spawn(new ByteNOVA.Simulation.Combat.Projectile { Position = own, Velocity = orbiting + System.Numerics.Vector3.Normalize(other) * 1500f, Damage = 1f, Lifetime = 3f, OwnerId = 0 });
        for (int n = 0; n < 60; n++, other += orbiting / 60f)
            guns.Step(1f / 60f, new[] { new ByteNOVA.Simulation.Combat.HitTarget(1, other, System.Numerics.Quaternion.Identity, new(5.5f, 1.5f, 7f), orbiting) }, struck);
        orbitHits += struck.Count;
    }
    Check(orbitHits == 25, $"in orbit, rounds aimed at a ship alongside hit it ({orbitHits} of 25)");
    // In orbit, 7.6 km/s past the reference; the host now and then applies a frame a tick late. Nothing is wrong, so nothing may move.
    p.Clear();
    var orbit = new System.Numerics.Vector3(0f, 0f, 7600f);
    int slip = 0;
    float twitch = 0f;
    for (uint n = 0; n < 200; n++)
    {
        p.Record(n, new(new UniversePosition(0, 0, 7600.0 * (n + 12) / 60), orbit, System.Numerics.Quaternion.Identity, default, n / 60.0));
        if (n % 7 == 0) slip = slip == 0 ? 1 : 0;
        double hostTime = (n + 12 + slip) / 60.0;
        if (p.Answer(n, new(new UniversePosition(0, 0, 7600.0 * hostTime), orbit, System.Numerics.Quaternion.Identity, default, hostTime), leadS: 12 / 60.0) is { } c)
            twitch = MathF.Max(twitch, c.Move.Length());
        p.Clear();
    }
    Check(twitch < 0.01f, $"in orbit, input applied a tick early or late doesn't shake the ship (127 m a tick; {twitch * 1000:F1} mm)");
    p.Clear();
    p.Record(5, new(default, default, System.Numerics.Quaternion.Identity, default));
    var turned = System.Numerics.Quaternion.CreateFromAxisAngle(System.Numerics.Vector3.UnitY, 0.4f);
    var jump = p.Answer(5, new(new UniversePosition(500, 0, 0), default, turned, default));
    Check(jump is { Jump: true } j && MathF.Abs(j.Move.X - 500f) < 1e-3f && MathF.Abs(System.Numerics.Quaternion.Dot(j.Turn, turned)) > 0.9999f && p.Answer(4, default) == null,
          "far off, it goes there at once; an answer about a frame never predicted changes nothing");
}

Section("Airlocks without teleporting (TD-083)");
{
    var k = NewShip(); var kb = new Body();
    var dorsal = k.Airlocks.Single();
    Check(dorsal.Id == "dorsal_airlock" && dorsal.State == AirlockCycle.Phase.Pressurised && !dorsal.OpenOuter() && !dorsal.OuterOpen,
          "the Kestrel's dorsal airlock: pressurised, its outer hatch won't open");
    dorsal.CycleOut(); Fly(k, kb, idle, true, 30f);
    Check(dorsal.State == AirlockCycle.Phase.Vacuum && dorsal.OpenOuter() && dorsal.OuterOpen, $"pumped down in under 30 s ({dorsal.Zone.PressurePa:F0} Pa), the outer hatch opens");
    Check(!dorsal.CycleIn(), "it won't cycle in with the outer hatch open");
    dorsal.CloseOuter();
    Check(dorsal.CycleIn(), "shut, it cycles in");
    Fly(k, kb, idle, true, 15f);
    Check(dorsal.State == AirlockCycle.Phase.Pressurised && !dorsal.InnerDoor.Locked && dorsal.Zone.PressurePa > 101_000f, "refilled; the inner door unlocks");

    var dead = NewShip(); var db = new Body();
    Slot(dead, "reactor").Damage(1e9f);
    var manual = dead.Airlocks.Single();
    float cabinBefore = dead.Atmosphere!.Zone("cabin")!.AirMassKg;
    manual.CycleOut(); Fly(dead, db, idle, true, 2f);
    Check(manual.State == AirlockCycle.Phase.Vacuum && manual.Zone.AirMassKg == 0f, "no power: the manual valve vents the chamber at once");
    manual.CycleIn(); Fly(dead, db, idle, true, dt);
    Check(manual.State == AirlockCycle.Phase.Pressurised && !manual.InnerDoor.Locked, "no power: cycling in unlocks the inner door by hand");
    manual.InnerDoor.Open = true; Fly(dead, db, idle, true, 10f);
    var cabinZone = dead.Atmosphere!.Zone("cabin")!;
    Check(MathF.Abs(manual.Zone.PressurePa - cabinZone.PressurePa) < 1000f && cabinZone.AirMassKg < cabinBefore,
          $"opened, the chamber fills from the cabin ({manual.Zone.PressurePa / 1000f:F0} / {cabinZone.PressurePa / 1000f:F0} kPa)");

    // Handover: the same world position and velocity on both sides, on a ship moving and turning.
    var frame = new Handover.Frame(new Vector3(1200f, -40f, 9e4f), Quaternion.CreateFromYawPitchRoll(0.7f, -0.2f, 0.4f),
                                   new Vector3(-4110f, 2f, -333f), new Vector3(0.02f, -0.05f, 0.01f));
    Vector3 local = new(-1.6f, 2.7f, 3.4f), localV = new(-1.2f, 0.1f, 0f);
    var (wp, wv) = Handover.ToWorld(frame, local, localV);
    var (lp, lv) = Handover.ToLocal(frame, wp, wv);
    Check(Vector3.Distance(lp, local) < 1e-2f && Vector3.Distance(lv, localV) < 1e-3f, "grid → world → grid gives the same position and velocity back");
    var station = new Handover.Frame(new Vector3(1150f, -45f, 9e4f), Quaternion.CreateFromYawPitchRoll(0.1f, 0f, 0f), new Vector3(-4110f, 2f, -333f), Vector3.Zero);
    var (sp, sv) = Handover.ToLocal(station, wp, wv);
    var (wp2, wv2) = Handover.ToWorld(station, sp, sv);
    Check(Vector3.Distance(wp2, wp) < 1e-2f && Vector3.Distance(wv2, wv) < 1e-3f, "ship grid → station grid: the world position and velocity don't change");
    var (pa, _) = Handover.ToWorld(frame, local, localV);
    var (pb, _) = Handover.ToWorld(frame, local + localV * dt, localV);
    Check(Vector3.Distance(pa, pb) < 0.1f, "a tick's walk is centimetres in the world too (no jump at a 4 km/s ship)");

    var door = new Doorway(new Vector3(-0.9f, 2.7f, 3.4f), new Vector3(-1f, 0f, 0f), Vector3.UnitY, 0.45f, 0.95f);
    Check(!door.SteppedOut(new Vector3(-1.5f, 2.7f, 3.4f)) && door.SteppedOut(new Vector3(-1.9f, 2.7f, 3.4f)), "out past 0.9 m from the opening: stepped out");
    Check(door.CameIn(new Vector3(-1.3f, 2.7f, 3.4f)) && !door.CameIn(new Vector3(-1.3f, 2.7f, 4.2f)) && !door.CameIn(new Vector3(-1.6f, 2.7f, 3.4f)),
          "into the doorway within its frame: came in (not beside it, not 0.7 m out)");
    Check(!door.SteppedOut(new Vector3(0.5f, 2.7f, 3.4f)) && !door.Outside(new Vector3(0f, 0f, 3.4f)) && door.Outside(new Vector3(-1.2f, 2.7f, 3.4f)),
          "inside the hull is neither out nor outside");
}

Section("Character and suits (TD-088)");
{
    var suits = new SuitCatalog();
    foreach (var file in Directory.GetFiles(Path.Combine(root, "Data/Suits"), "*.json")) suits.AddJson(File.ReadAllText(file), Path.GetFileName(file));
    var flight = suits[SuitCatalog.StarterSuit];
    var rig = suits["eva_rig"];
    var armour = suits["combat_armor"];
    Check(suits.Contains(SuitCatalog.StationClothing) && suits.PlayerSuits.All(x => !x.NpcOnly && x.Helmet) && suits.PlayerSuits.Count() == 3,
          "Data/Suits loads: three player suits with helmets, and the station coverall for NPCs");

    string good = File.ReadAllText(Path.Combine(root, "Data/Suits/flight_suit.json"));
    bool Rejects(string json) { try { new SuitCatalog().AddJson(json, "t"); return false; } catch (InvalidOperationException) { return true; } catch (System.Text.Json.JsonException) { return true; } }
    Check(Rejects(good.Replace("\"helmet\": true", "\"helmet\": false")) && Rejects(good.Replace("\"packDeltaVMps\": 30", "\"packDeltaVMps\": 0"))
          && Rejects(good.Replace("\"armor\": 0.05", "\"armor\": 1.5")) && Rejects(good.Replace("\"massKg\": 9", "\"massKg\": -1"))
          && Rejects(good.Replace("\"price\": 1800", "\"price\": 0")) && Rejects(good.Replace("[0.80, 0.82, 0.86]", "[0.8, 2]"))
          && Rejects(good.Replace("\"build\": \"light\"", "\"build\": \"cape\"")),
          "bad suit data is rejected: a pack or visor without a helmet, a pack without gas, armour > 0.9, negative mass, sold for nothing, bad colours, unknown build");
    var twice = new SuitCatalog(); twice.AddJson(good, "a");
    Check(Throws(() => twice.AddJson(good, "b")), "a suit defined twice is rejected");

    Check(flight.OxygenSecondsFor(SuitDefinition.ReferenceWearerKg) == flight.OxygenS && flight.OxygenSecondsFor(100f) < flight.OxygenS
          && rig.OxygenSecondsFor(75f) > 3f * flight.OxygenSecondsFor(75f),
          $"oxygen: the quoted figure for a 75 kg wearer, less for a bigger body (100 kg: {flight.OxygenSecondsFor(100f) / 60f:F1} min), the EVA rig lasts > 3× the flight suit");
    var light = flight.PackFor(60f); var heavy = flight.PackFor(100f);
    Check(MathF.Abs(light.AccelerationMps2 - flight.PackThrustN / (60f + flight.MassKg)) < 1e-4f
          && MathF.Abs(heavy.DeltaVCapacityMps * (100f + flight.MassKg) - flight.PackDeltaVMps * (75f + flight.MassKg)) < 1e-2f
          && heavy.AccelerationMps2 < light.AccelerationMps2 && heavy.DeltaVCapacityMps < light.DeltaVCapacityMps,
          "pack: acceleration = thrust / (wearer + suit); the gas is a fixed impulse, so a heavier wearer gets less Δv and less push");
    var pushed = rig.PackFor(75f);
    var dv = pushed.Step(new Vector3(0, 0, -1), Quaternion.Identity, Vector3.Zero, false, Vector3.Zero, 1f);
    var loaded = rig.PackFor(75f); loaded.LoadKg = 500f;
    var dvLoaded = loaded.Step(new Vector3(0, 0, -1), Quaternion.Identity, Vector3.Zero, false, Vector3.Zero, 1f);
    Check(MathF.Abs(dv.Length() - pushed.AccelerationMps2) < 1e-4f && rig.PackFor(75f).DeltaVCapacityMps > 2f * flight.PackFor(75f).DeltaVCapacityMps
          && MathF.Abs(dvLoaded.Length() - pushed.AccelerationMps2 * (75f + rig.MassKg) / (75f + rig.MassKg + 500f)) < 1e-4f,
          $"the EVA rig's pack: {pushed.AccelerationMps2:F2} m/s², {pushed.DeltaVCapacityMps:F0} m/s (> 2× the flight suit's), and a held crate counts against the suited mass");
    Check(flight.WalkSpeedFactorFor(75f) > 0.95f && rig.WalkSpeedFactorFor(75f) < 0.7f && rig.WalkSpeedFactorFor(40f) == 0.6f
          && armour.WalkSpeedFactorFor(75f) is > 0.7f and < 0.9f,
          $"walking: the flight suit barely slows you ({flight.WalkSpeedFactorFor(75f):P0}), the armour more ({armour.WalkSpeedFactorFor(75f):P0}), the rig most ({rig.WalkSpeedFactorFor(75f):P0}), never below 60 %");

    var who = new CharacterProfile();
    var wallet = new Account(20000);
    Check(SuitShop.Buy(who, rig, wallet, "ores_outpost") == SuitPurchase.NotSoldHere && wallet.Credits == 20000, "a suit isn't sold where its data doesn't say");
    Check(SuitShop.Buy(who, armour, wallet, "veyra_highport") == SuitPurchase.NotEnoughCredits && wallet.Credits == 20000 && !who.OwnedSuits.Contains(armour.Id),
          "not enough credits: no sale, nothing taken");
    Check(SuitShop.Buy(who, rig, wallet, "veyra_highport") == SuitPurchase.Bought && wallet.Credits == 20000 - rig.Price && who.OwnedSuits.Contains(rig.Id)
          && SuitShop.Buy(who, rig, wallet, "veyra_highport") == SuitPurchase.AlreadyOwned && wallet.Credits == 20000 - rig.Price,
          "buying pays its price once and puts the suit in your lockers; a second purchase is refused");
    Check(SuitShop.Buy(who, suits[SuitCatalog.StationClothing], wallet, "veyra_highport") == SuitPurchase.NotSoldHere, "NPC clothing can't be bought");
    Check(SuitShop.NextOwned(who) == rig.Id && SuitShop.NextOwned(new CharacterProfile { SuitId = rig.Id, OwnedSuits = new() { flight.Id, rig.Id } }) == flight.Id
          && SuitShop.NextOwned(new CharacterProfile()) == flight.Id,
          "a locker offers the next owned suit, round the wardrobe; with one suit there is nothing to change into");

    var odd = new CharacterProfile { Name = " Ana\u0007 Kessler ", HeightM = float.NaN, Build = 7f, HeadShape = 9, SkinTone = -1, HairStyle = 5, HairColor = 8,
                                     SuitId = "station_coverall", OwnedSuits = new() { "nonsense", rig.Id, rig.Id } }.Sanitized(suits);
    Check(odd.Name == "Ana Kessler" && odd.HeightM == 1.78f && odd.Build == 1f && odd.HeadShape == 0 && odd.SkinTone == 0 && odd.HairStyle == 0 && odd.HairColor == 0
          && odd.SuitId == SuitCatalog.StarterSuit && odd.OwnedSuits.SequenceEqual(new[] { SuitCatalog.StarterSuit, rig.Id }),
          "a character from a save or a peer is put in range: name cleaned, NaN height reset, indices clamped, NPC/unknown suits dropped, starter always owned, no duplicates");
    Check(new CharacterProfile { HeightM = 1.55f, Build = 0f }.BodyMassKg is > 45f and < 50f && new CharacterProfile { HeightM = 2.0f, Build = 1f }.BodyMassKg is > 110f and < 120f,
          "body mass from height and build: 1.55 m slim ≈ 48 kg, 2.00 m heavy-set ≈ 116 kg");

    var me = new CharacterProfile { Name = "Ana", HeightM = 1.66f, Build = 0.2f, HeadShape = 2, SkinTone = 5, HairStyle = 3, HairColor = 4, SuitId = rig.Id,
                                    OwnedSuits = new() { SuitCatalog.StarterSuit, rig.Id } };
    var saved = WorldSave.Deserialize(WorldSave.Serialize(new WorldSaveData { ShipJson = AnyShip.Json, Character = me })).Character;
    Check(saved.SameAs(me), "the world save (v7) keeps the character, the suit worn and the suits owned");
    var v6 = WorldSave.Serialize(new WorldSaveData { ShipJson = AnyShip.Json, Character = me }).Replace($"\"version\": {WorldSave.CurrentVersion}", "\"version\": 6");
    var migrated = WorldSave.Deserialize(v6);
    Check(migrated.Version == WorldSave.CurrentVersion && migrated.Character.SameAs(new CharacterProfile().Sanitized()),
          "a v6 save loads as the default character in the starter flight suit, owning only that");
    Check(Throws(() => WorldSave.Deserialize(WorldSave.Serialize(new WorldSaveData { ShipJson = AnyShip.Json }).Replace("\"character\": {", "\"character\": null, \"ignored\": {"))),
          "a save without a character is rejected cleanly");

    var crew = new ByteNOVA.Networking.Replication.ShipSnapshot();
    crew.Crew.Add(new ByteNOVA.Networking.Replication.ShipSnapshot.CrewEntry(5, 1f, 0f, 2f, 0.5f, true).WithLook(me));
    var seen = ByteNOVA.Networking.Replication.ShipSnapshot.Decode(crew.Encode()).Crew.Single();
    var look = seen.Look();
    Check(seen.SuitId == rig.Id && look.HeightM == me.HeightM && MathF.Abs(look.Build - me.Build) < 0.003f && look.HeadShape == 2 && look.SkinTone == 5
          && look.HairStyle == 3 && look.HairColor == 4,
          "co-op crew entries (snapshot v4) carry the suit worn and the body, so peers see the same person");
    bool SnapRejects(byte[] d) { try { ByteNOVA.Networking.Replication.ShipSnapshot.Decode(d); return false; } catch (InvalidDataException) { return true; } }
    var tall = new ByteNOVA.Networking.Replication.ShipSnapshot();
    tall.Crew.Add(new ByteNOVA.Networking.Replication.ShipSnapshot.CrewEntry(5, 0f, 0f, 0f, 0f, true, HeightM: 3.1f));
    var weird = new ByteNOVA.Networking.Replication.ShipSnapshot();
    weird.Crew.Add(new ByteNOVA.Networking.Replication.ShipSnapshot.CrewEntry(5, 0f, 0f, 0f, 0f, true, Hair: 40));
    Check(SnapRejects(tall.Encode()) && SnapRejects(weird.Encode()), "a crew entry with an impossible height or an unknown hair style is rejected");
}

Section("Planet surface landing sites");
{
    var eco = EconomyData.FromJson(File.ReadAllText(Path.Combine(root, "Data/Economy/halden_economy.json")), "halden_economy.json");
    var halden = StarSystem.FromJson(File.ReadAllText(Path.Combine(root, "Data/Systems/halden.json")), "halden.json");
    var mine = new Market(eco.Markets.First(m => m.Id == "ores_surface"), eco);
    var downs = new Market(eco.Markets.First(m => m.Id == "veyra_down"), eco);
    var ice = new Market(eco.Markets.First(m => m.Id == "tull_ice"), eco);
    var highport = new Market(eco.Markets.First(m => m.Id == "veyra_highport"), eco);
    var outpost = new Market(eco.Markets.First(m => m.Id == "ores_outpost"), eco);
    Check(mine.AskPrice("ore") < highport.BidPrice("ore") && downs.AskPrice("food") < outpost.BidPrice("food") && ice.AskPrice("water") < highport.BidPrice("water"),
          "each planet surface sells what it makes cheaply: Ores ore, Veyra food, Tull water");
    double ore0 = mine.Stock("ore"), metal0 = mine.Stock("metal"); mine.Tick(3600);
    Check(Math.Abs(mine.Stock("ore") - (ore0 + 50 - 16)) < 1e-6 && Math.Abs(mine.Stock("metal") - (metal0 + 8)) < 1e-6,
          "the Ores surface smelter turns ore into metal");
    double water0 = downs.Stock("water"), food0 = downs.Stock("food"); downs.Tick(3600);
    Check(Math.Abs(downs.Stock("food") - (food0 + 50 + 10)) < 1e-6 && Math.Abs(downs.Stock("water") - (water0 + 45 - 18 - 20)) < 1e-6,
          "the Veyra greenhouse turns water into food");
    double prop0 = ice.Stock("propellant"), iceWater0 = ice.Stock("water"); ice.Tick(3600);
    Check(Math.Abs(ice.Stock("propellant") - (prop0 + 16 + 8)) < 1e-6 && Math.Abs(ice.Stock("water") - (iceWater0 + 70 - 12 - 16)) < 1e-6,
          "the Tull cryo still turns water into propellant");
    foreach (var (id, g) in new[] { ("ores", 2.01), ("veyra", 9.42), ("tull", 2.08) })
    {
        var b = halden.Body(id)!;
        var at = halden.PositionOf(id, 0) + new ByteNOVA.Simulation.Universe.UniversePosition(b.RadiusM, 0, 0);
        var gg = halden.GravityOf(b, at, 0);
        double mag = Math.Sqrt(gg.X * gg.X + gg.Y * gg.Y + gg.Z * gg.Z);
        Check(Math.Abs(mag - g) < 0.05, $"{b.Name} surface gravity {mag:F2} m/s² matches the site's deck gravity {g:F2}");
    }
    string main = File.ReadAllText(Path.Combine(root, "Scenes/Main.tscn"));
    Check(main.Contains("OresMinehead") && main.Contains("VeyraDowns") && main.Contains("TullCryoworks"),
          "Ores, Veyra and Tull each have a landing site in the main scene");
}

Section("Emotes (TD-094)");
{
    var emotes = new EmoteCatalog();
    foreach (var file in Directory.GetFiles(Path.Combine(root, "Data/Emotes"), "*.json")) emotes.AddJson(File.ReadAllText(file), Path.GetFileName(file));
    Check(emotes.All.Count == 12 && emotes.Wheel.Select(e => e.Slot).SequenceEqual(Enumerable.Range(0, 12))
          && new[] { "wave", "point", "salute", "thumbs_up", "shrug", "beckon", "nod", "head_shake", "clap", "sit", "lean", "cross_arms" }.All(id => emotes.Find(id) != null),
          "Data/Emotes loads all twelve emotes, one per wheel slot");
    string wave = File.ReadAllText(Path.Combine(root, "Data/Emotes/wave.json"));
    bool EmoteRejects(string json) { try { new EmoteCatalog().AddJson(json, "t"); return false; } catch (InvalidOperationException) { return true; } catch (System.Text.Json.JsonException) { return true; } }
    Check(EmoteRejects(wave.Replace("\"motion\": \"wave\"", "\"motion\": \"moonwalk\"")) && EmoteRejects(wave.Replace("\"durationS\": 2.4", "\"durationS\": 0.1"))
          && EmoteRejects(wave.Replace("\"hands\": 1", "\"hands\": 3")) && EmoteRejects(wave.Replace("\"slot\": 0", "\"slot\": 0, \"blendS\": 2"))
          && EmoteRejects(wave.Replace("\"slot\": 0", "\"slot\": 0, \"needsFloor\": true")) && EmoteRejects(wave.Replace("\"slot\": 0", "\"slot\": 0, \"blockedFor\": [\"tutu\"]")),
          "bad emote data is rejected: unknown motion, too short, three hands, blend longer than half, an upper-body pose that needs a floor, an unknown suit build");
    var two = new EmoteCatalog(); two.AddJson(wave, "a");
    Check(Throws(() => two.AddJson(wave.Replace("\"id\": \"wave\"", "\"id\": \"wave2\""), "b")) && Throws(() => two.AddJson(wave, "c")),
          "two emotes can't share a wheel slot, nor an id");

    Check(EmoteRules.Sector(0f, -100f, 12, 40f) == 0 && EmoteRules.Sector(100f, 0f, 12, 40f) == 3 && EmoteRules.Sector(0f, 100f, 12, 40f) == 6
          && EmoteRules.Sector(-100f, 0f, 12, 40f) == 9 && EmoteRules.Sector(-26f, -100f, 12, 40f) == 0 && EmoteRules.Sector(-30f, -100f, 12, 40f) == 11,
          "wheel: twelve sectors clockwise from the top (screen +Y down); a sector spans ±15° around its centre");
    Check(EmoteRules.Sector(10f, 10f, 12, 40f) == -1 && EmoteRules.Sector(float.NaN, 0f, 12, 40f) == -1 && EmoteRules.Sector(0f, -100f, 0, 40f) == -1,
          "wheel: inside the dead zone (or nonsense, or an empty wheel) nothing is picked");

    var w = emotes["wave"]; var sit = emotes["sit"]; var lean = emotes["lean"]; var nod = emotes["nod"]; var cross = emotes["cross_arms"];
    var still = new EmoteSituation(0f, false, false, false, false, false, false, false, "light", false);
    Check(EmoteRules.CanStart(w, still) == EmoteBlock.None && EmoteRules.CanStart(sit, still) == EmoteBlock.None,
          "standing still on a deck: anything may start");
    Check(EmoteRules.CanStart(w, still with { SpeedMps = 1.0f }) == EmoteBlock.None && EmoteRules.CanStart(sit, still with { SpeedMps = 1.0f }) == EmoteBlock.Moving
          && EmoteRules.CanStart(w, still with { SpeedMps = 3.2f }) == EmoteBlock.Moving,
          "walking slowly: upper-body emotes only; walking briskly: none");
    Check(EmoteRules.CanStart(w, still with { AtControls = true }) == EmoteBlock.AtControls
          && EmoteRules.CanStart(w, still with { PassengerSeat = true }) == EmoteBlock.None && EmoteRules.CanStart(sit, still with { PassengerSeat = true }) == EmoteBlock.AtControls,
          "not at the controls; in a passenger seat only upper-body ones");
    Check(EmoteRules.CanStart(sit, still with { Weightless = true }) == EmoteBlock.NoFloor && EmoteRules.CanStart(w, still with { Weightless = true }) == EmoteBlock.None
          && EmoteRules.CanStart(w, still with { Weightless = true, Thrusting = true }) == EmoteBlock.Moving,
          "on EVA: nothing that needs a floor, and not with the pack firing");
    Check(EmoteRules.CanStart(lean, still) == EmoteBlock.NoWall && EmoteRules.CanStart(lean, still with { WallInReach = true }) == EmoteBlock.None,
          "leaning needs a wall in reach");
    Check(EmoteRules.CanStart(sit, still with { SuitBuild = "heavy" }) == EmoteBlock.Suit && EmoteRules.CanStart(cross, still with { SuitBuild = "armored" }) == EmoteBlock.Suit,
          "suit limits: no sitting on the deck in the EVA rig, no crossed arms in armour");
    Check(EmoteRules.CanStart(w, still with { HandsFull = true }) == EmoteBlock.HandsFull && EmoteRules.CanStart(nod, still with { HandsFull = true }) == EmoteBlock.None
          && EmoteRules.CanStart(w, still with { Interacting = true }) == EmoteBlock.Busy && EmoteRules.CanStart(w, still with { Hurt = true }) == EmoteBlock.Busy,
          "something in the hands blocks hand emotes (not a nod); interacting or getting hurt blocks all");
    Check(!EmoteRules.MustEnd(w, still) && EmoteRules.MustEnd(w, still with { SpeedMps = 3f }) && !EmoteRules.MustEnd(w, still with { SpeedMps = 1f })
          && EmoteRules.MustEnd(sit, still with { SpeedMps = 0.5f }) && EmoteRules.MustEnd(w, still with { Interacting = true }) && EmoteRules.MustEnd(w, still with { Hurt = true })
          && EmoteRules.MustEnd(w, still with { Weightless = true, Thrusting = true }) && EmoteRules.MustEnd(cross, still with { AtControls = true })
          && !EmoteRules.MustEnd(lean, still),
          "an emote ends on walking (upper-body ones survive a slow walk), interacting, getting hurt, pack thrust, or sitting at the controls; a lean keeps its wall");

    Check(EmoteRules.Weight(w, 0f) == 0f && EmoteRules.Weight(w, w.BlendS) == 1f && EmoteRules.Weight(w, w.DurationS / 2f) == 1f
          && EmoteRules.Weight(w, w.DurationS) == 0f && EmoteRules.Weight(w, w.DurationS - w.BlendS / 2f) is > 0f and < 1f
          && EmoteRules.Weight(cross, 600f) == 1f && EmoteRules.Weight(w, float.NaN) == 0f,
          "blend: in over blendS, held, out at the end of a one-shot; a loop holds until stopped");
    Check(EmoteRules.Finished(w, w.DurationS) && !EmoteRules.Finished(w, w.DurationS - 0.01f) && !EmoteRules.Finished(cross, 1e6f),
          "a one-shot finishes after its duration; a loop never does on its own");

    var snap = new ByteNOVA.Networking.Replication.ShipSnapshot();
    snap.Crew.Add(new ByteNOVA.Networking.Replication.ShipSnapshot.CrewEntry(4, 0f, 0f, 0f, 0f, true, EmoteId: "wave", EmoteStartS: 123.25));
    snap.Crew.Add(new ByteNOVA.Networking.Replication.ShipSnapshot.CrewEntry(6, 0f, 0f, 0f, 0f, true));
    var back = ByteNOVA.Networking.Replication.ShipSnapshot.Decode(snap.Encode()).Crew;
    Check(back[0].EmoteId == "wave" && back[0].EmoteStartS == 123.25 && back[1].EmoteId == "",
          "co-op (snapshot v7): the emote and when it started reach peers, so they play it in sync; none is none");
    bool SnapshotRejects(byte[] d) { try { ByteNOVA.Networking.Replication.ShipSnapshot.Decode(d); return false; } catch (InvalidDataException) { return true; } }
    var bad = new ByteNOVA.Networking.Replication.ShipSnapshot();
    bad.Crew.Add(new ByteNOVA.Networking.Replication.ShipSnapshot.CrewEntry(4, 0f, 0f, 0f, 0f, true, EmoteId: new string('x', 40)));
    var nan = new ByteNOVA.Networking.Replication.ShipSnapshot();
    nan.Crew.Add(new ByteNOVA.Networking.Replication.ShipSnapshot.CrewEntry(4, 0f, 0f, 0f, 0f, true, EmoteId: "wave", EmoteStartS: double.NaN));
    Check(SnapshotRejects(bad.Encode()) && SnapshotRejects(nan.Encode()), "an overlong emote id or a NaN start time is rejected");
}

Section("Player station construction (TD-100)");
{
    var moduleCatalog = StationModuleCatalog.LoadDirectory(Path.Combine(root, "Data/StationModules"));
    Check(moduleCatalog.Count == 6 && moduleCatalog.Modules.Select(m => m.KindType).Distinct().Count() == 6
          && moduleCatalog.Modules.Any(m => m.KindType == StationModuleKind.Core) && moduleCatalog.Modules.Any(m => m.KindType == StationModuleKind.Habitat)
          && moduleCatalog.Modules.Any(m => m.KindType == StationModuleKind.DockingRing) && moduleCatalog.Modules.Any(m => m.KindType == StationModuleKind.Storage)
          && moduleCatalog.Modules.Any(m => m.KindType == StationModuleKind.SolarRadiator) && moduleCatalog.Modules.Any(m => m.KindType == StationModuleKind.Smelter),
          $"Data/StationModules loads all six module kinds ({string.Join(", ", moduleCatalog.Modules.Select(m => m.Id))})");
    var coreDef = moduleCatalog.Get("core");
    var habitatDef = moduleCatalog.Get("habitat");
    var smelterDef = moduleCatalog.Get("smelter");
    Check(coreDef.BuildSeconds == 1800 && coreDef.KitPrice == 18000 && coreDef.Materials["metal"] == 40 && coreDef.Materials["electronics"] == 8
          && habitatDef.BuildSeconds == 1200 && habitatDef.Materials["metal"] == 25 && habitatDef.Materials["electronics"] == 6
          && smelterDef.Recipe is { } sRecipe && sRecipe.Inputs["ore"] == 2 && sRecipe.Outputs["metal"] == 1 && sRecipe.CyclesPerHour == 6
          && moduleCatalog.Get("solar_radiator").Recipe is { } eRecipe && eRecipe.Inputs["water"] == 1 && eRecipe.Outputs["propellant"] == 0.5,
          "module data: core 18,000 cr / 40 t metal + 8 t electronics / 30 min; habitat 25 t + 6 t / 20 min; smelter 2 t ore -> 1 t metal 6/h; electrolysis water -> propellant");
    string coreJson = File.ReadAllText(Path.Combine(root, "Data/StationModules/core.json"));
    string smelterJson = File.ReadAllText(Path.Combine(root, "Data/StationModules/smelter.json"));
    bool RejectModule(string json) { try { new StationModuleCatalog().AddJson(json, "bad.json"); return false; } catch (InvalidOperationException) { return true; } catch (System.Text.Json.JsonException) { return true; } }
    Check(RejectModule(coreJson.Replace("\"buildSeconds\": 1800", "\"buildSeconds\": 0"))
          && RejectModule(coreJson.Replace("\"kind\": \"core\"", "\"kind\": \"tower\""))
          && RejectModule(coreJson.Replace("\"metal\": 40", "\"metal\": -1"))
          && RejectModule(coreJson.Replace("\"metal\": 40", "\"gold\": 40"))
          && RejectModule(coreJson.Replace("\"kitPrice\": 18000", "\"kitPrice\": -5"))
          && RejectModule(smelterJson.Replace("\"ore\": 2", "\"gold\": 2")),
          "bad module data rejected: zero build time, unknown kind, negative/unknown material, negative kit price, recipe over a good the module doesn't trade");
    var dupCatalog = new StationModuleCatalog();
    dupCatalog.AddJson(coreJson, "a.json");
    Check(Throws(() => dupCatalog.AddJson(coreJson, "b.json")), "a module id defined twice is rejected");

    var starSystem = StarSystem.FromJson(File.ReadAllText(Path.Combine(root, "Data/Systems/halden.json")), "halden.json");
    var program = new StationProgram();
    var account = new Account(50000);
    Check(program.PlaceCore(starSystem, 0, new UniversePosition(0, 0, 0), out _) == null && !program.BuyKit("core", moduleCatalog, new Account(100)),
          "no kit or no credits: buying and placing are refused");
    Check(program.ChooseOrbit(starSystem, "veyra", 200_000, out _) && program.PlannedBodyId == "veyra" && program.PlannedAltitudeM == 200_000,
          "orbit chosen: 200 km above Veyra");
    Check(!program.ChooseOrbit(starSystem, "veyra", 10_000, out _) && !program.ChooseOrbit(starSystem, "nowhere", 200_000, out _),
          "an orbit inside the planet or around an unknown body is refused");
    Check(program.BuyKit("core", moduleCatalog, account) && account.Credits == 50000 - 18000 && program.KitsOf("core") == 1,
          "a construction kit is bought at the terminal for 18,000 cr");
    var veyra = starSystem.Body("veyra")!;
    double orbitRadius = veyra.RadiusM + 200_000;
    var bodyAt0 = starSystem.PositionOf("veyra", 0);
    var orbitAt0 = bodyAt0 + new UniversePosition(orbitRadius, 0, 0);
    Check(program.PlaceCore(starSystem, 0, bodyAt0 + new UniversePosition(orbitRadius + 50_000, 0, 0), out _) == null && program.Sites.Count == 0,
          "placing the core off the chosen orbit is refused");
    var placedSite = program.PlaceCore(starSystem, 0, orbitAt0, out var placeError);
    Check(placedSite != null && placedSite.CoreBuilt == false && placedSite.FindModule("core") is { Phase: StationBuildPhase.AwaitingMaterials }
          && placedSite.BodyId == "veyra" && Math.Abs(placedSite.OrbitRadiusM - orbitRadius) < 1 && program.KitsOf("core") == 0,
          $"the core is placed on the chosen orbit and the kit is used ({(placedSite == null ? placeError : placedSite.Id)})");
    var site = placedSite!;
    var startOnOrbit = site.OrbitPosition(starSystem, 0);
    double period = site.OrbitPeriodS(starSystem);
    var afterQuarter = site.OrbitPosition(starSystem, period / 4);
    var centerAfter = starSystem.PositionOf("veyra", period / 4);
    Check((startOnOrbit - orbitAt0).Length() < 1e-3f && Math.Abs(afterQuarter.DistanceTo(centerAfter) - orbitRadius) < 1
          && Math.Abs(period - 2 * Math.PI * Math.Sqrt(Math.Pow(orbitRadius, 3) / (StarSystem.GravitationalConstant * veyra.MassKg))) < 1e-6,
          $"the site follows a real Kepler orbit around Veyra (period {period / 3600:F1} h, at {orbitRadius / 1000:0} km)");

    var data = EconomyData.FromJson(File.ReadAllText(Path.Combine(root, "Data/Economy/halden_economy.json")), "halden_economy.json");
    var markets = new Dictionary<string, Market>();
    markets[site.MarketId] = new Market(program.BuildMarketDefinition(site, moduleCatalog), data);
    void RefreshSiteMarket()
    {
        var previous = markets[site.MarketId];
        var definition = program.BuildMarketDefinition(site, moduleCatalog);
        var next = new Market(definition, data);
        foreach (var g in definition.Goods)
            if (previous.Trades(g.Commodity)) next.SetStock(g.Commodity, previous.Stock(g.Commodity));
        markets[site.MarketId] = next;
    }
    var siteMarket = markets[site.MarketId];
    Check(siteMarket.Trades("metal") && siteMarket.Trades("electronics") && siteMarket.Stock("metal") == 0 && siteMarket.Stock("electronics") == 0,
          "the site has its own market, buying metal and electronics for construction");
    Check(program.PlaceModule(site, "habitat", moduleCatalog) == null && program.PlaceModule(site, "core", moduleCatalog) == null,
          "a core cannot be placed twice and other modules wait until the core is built");

    var hold = new CargoHold(200);
    hold.Add(data.Commodity("metal"), 50);
    hold.Add(data.Commodity("electronics"), 12);
    var delivered = program.DeliverAllFromHold(site, siteMarket, hold, data);
    Check(Math.Abs(delivered.Metal - 50) < 1e-9 && Math.Abs(delivered.Electronics - 12) < 1e-9
          && hold.Tonnes("metal") == 0 && hold.Tonnes("electronics") == 0
          && siteMarket.Stock("metal") == 50 && siteMarket.Stock("electronics") == 12,
          "delivering from the hold hands 50 t metal and 12 t electronics to the site's construction stock");
    var finished = new List<(StationSite Site, string ModuleId)>();
    program.Tick(data, moduleCatalog, markets, 1, finished);
    Check(site.FindModule("core") is { Phase: StationBuildPhase.Building, RemainingS: 1799 } && finished.Count == 0
          && Math.Abs(siteMarket.Stock("metal") - 10) < 1e-9 && Math.Abs(siteMarket.Stock("electronics") - 4) < 1e-9,
          "with the materials delivered the core starts building: it used exactly 40 t metal and 8 t electronics, 1,799 s left");
    program.Tick(data, moduleCatalog, markets, 1797, finished);
    Check(site.FindModule("core") is { Phase: StationBuildPhase.Building, RemainingS: 2 } && finished.Count == 0,
          "two seconds before its build time the core is still building");
    program.Tick(data, moduleCatalog, markets, 2.5, finished);
    Check(site.FindModule("core") is { Phase: StationBuildPhase.Built, RemainingS: 0 } && finished.Count == 1 && finished[0].ModuleId == "core",
          "after 1,800 s of game time the core is built");
    RefreshSiteMarket();
    Check(markets[site.MarketId].Trades("propellant") && markets[site.MarketId].Stock("metal") == 10,
          "the built core's market keeps its construction stock and adds the core's own good");

    // One big tick gives the same result as many small ones.
    var bigProgram = new StationProgram();
    var bigAccount = new Account(50000);
    bigProgram.ChooseOrbit(starSystem, "veyra", 200_000, out _);
    bigProgram.BuyKit("core", moduleCatalog, bigAccount);
    var bigSite = bigProgram.PlaceCore(starSystem, 0, orbitAt0, out _)!;
    var bigMarkets = new Dictionary<string, Market> { [bigSite.MarketId] = new Market(bigProgram.BuildMarketDefinition(bigSite, moduleCatalog), data) };
    bigMarkets[bigSite.MarketId].SetStock("metal", 40);
    bigMarkets[bigSite.MarketId].SetStock("electronics", 8);
    var bigFinished = new List<(StationSite Site, string ModuleId)>();
    bigProgram.Tick(data, moduleCatalog, bigMarkets, 1800, bigFinished);
    Check(bigSite.FindModule("core") is { Phase: StationBuildPhase.Built, RemainingS: 0 } && bigFinished.Count == 1,
          "one 1,800 s tick builds the core just like many small ticks");

    // Ordering further modules at the station terminal, building them and the production they bring.
    account.Credits = 200000;
    Check(program.BuyAndPlace(site, "habitat", account, moduleCatalog, out var orderMessage) && account.Credits == 200000 - habitatDef.KitPrice,
          $"habitat ordered at the station: {orderMessage}");
    hold.Add(data.Commodity("metal"), 25); hold.Add(data.Commodity("electronics"), 6);
    program.DeliverAllFromHold(site, markets[site.MarketId], hold, data);
    program.Tick(data, moduleCatalog, markets, 1, finished);
    Check(site.FindModule("habitat") is { Phase: StationBuildPhase.Building } && Math.Abs(markets[site.MarketId].Stock("metal") - 10) < 1e-9,
          "habitat uses 25 t metal and 6 t electronics and starts building");
    program.Tick(data, moduleCatalog, markets, 1200, finished);
    Check(site.IsBuilt("habitat"), "habitat built after 1,200 s of game time");
    RefreshSiteMarket();
    Check(markets[site.MarketId].Trades("food") && markets[site.MarketId].Trades("water"), "the built habitat adds food and water to the station market");

    Check(program.BuyAndPlace(site, "smelter", account, moduleCatalog, out _), "smelter ordered at the station");
    hold.Add(data.Commodity("metal"), 35); hold.Add(data.Commodity("electronics"), 10);
    program.DeliverAllFromHold(site, markets[site.MarketId], hold, data);
    program.Tick(data, moduleCatalog, markets, 2400, finished);
    Check(site.IsBuilt("smelter"), "smelter built after 2,400 s of game time");
    RefreshSiteMarket();
    var builtMarket = markets[site.MarketId];
    Check(builtMarket.Recipes.Any(r => r.Id == "smelter") && builtMarket.Trades("ore"), "the built smelter adds its recipe and ore trade to the station market");
    double oreBefore = builtMarket.Stock("ore"), metalBefore = builtMarket.Stock("metal");
    builtMarket.Tick(3600);
    Check(Math.Abs(builtMarket.Stock("ore") - (oreBefore - 12)) < 1e-6 && Math.Abs(builtMarket.Stock("metal") - (metalBefore + 6)) < 1e-6
          && builtMarket.Status("smelter") == RecipeStatus.Running,
          $"an hour of production at the station: 12 t ore -> 6 t metal ({oreBefore:0} -> {builtMarket.Stock("ore"):0} ore, {metalBefore:0} -> {builtMarket.Stock("metal"):0} metal)");

    foreach (var id in new[] { "docking_ring", "storage", "solar_radiator" })
    {
        Check(program.BuyAndPlace(site, id, account, moduleCatalog, out _), $"{id} ordered at the station terminal");
        var def = moduleCatalog.Get(id);
        foreach (var (good, tonnes) in def.Materials) hold.Add(data.Commodity(good), tonnes);
        program.DeliverAllFromHold(site, markets[site.MarketId], hold, data);
        program.Tick(data, moduleCatalog, markets, def.BuildSeconds + 1, finished);
        RefreshSiteMarket();
        Check(site.IsBuilt(id), $"{id} built over {def.BuildSeconds:0} s of game time from {StationProgram.DescribeMaterials(def)}");
    }
    Check(markets[site.MarketId].Trades("propellant") && program.BuildMarketDefinition(site, moduleCatalog).Recipes.Any(r => r.Id == "electrolysis")
          && program.BuildMarketDefinition(site, moduleCatalog).Recipes.Any(r => r.Id == "smelter"),
          "with every module built the station market trades all goods and runs both production recipes");

    // Haulers bring construction materials to the site market (TD-087 economy).
    var haulerMarkets = new Dictionary<string, Market>
    {
        ["ores_outpost"] = new Market(data.Markets.First(m => m.Id == "ores_outpost"), data),
        [site.MarketId] = new Market(program.BuildMarketDefinition(site, moduleCatalog), data),
    };
    double siteMetalBefore = haulerMarkets[site.MarketId].Stock("metal");
    var hauler = new Trader("Test Metal Hauler", "ores_outpost", 8, 4000, 600) { Goods = new HashSet<string> { "metal" } };
    hauler.Tick(600, haulerMarkets, data, (_, _) => 100);
    string? haulerDestination = hauler.Destination;
    hauler.Tick(100, haulerMarkets, data, (_, _) => 100);
    Check(haulerDestination == site.MarketId && hauler.Location == site.MarketId && hauler.State == Trader.TraderState.Docked
          && haulerMarkets[site.MarketId].Stock("metal") > siteMetalBefore,
          $"a metal hauler buys at the outpost and delivers to the station's high bid ({siteMetalBefore:0.#} -> {haulerMarkets[site.MarketId].Stock("metal"):0.#} t metal)");

    // Save round trip (optional v7 field).
    var stationSave = new WorldSaveData { TimeS = 10, ShipJson = AnyShip.Json, PlayerStations = program.Capture() };
    var back = WorldSave.Deserialize(WorldSave.Serialize(stationSave));
    Check(back.PlayerStations is { Sites.Count: 1 } bs && bs.Sites[0].Modules.Count == 6
          && bs.Sites[0].Modules.Any(m => m.ModuleId == "smelter" && m.Phase == StationBuildPhase.Built),
          "the station (orbit, six modules and their built state) round trips in the optional v7 world save field");
    Check(WorldSave.Deserialize(WorldSave.Serialize(new WorldSaveData { TimeS = 1, ShipJson = AnyShip.Json })).PlayerStations == null,
          "a world save without the optional station field still loads (older saves and no station)");
    var restored = new StationProgram();
    restored.Restore(back.PlayerStations, moduleCatalog);
    Check(restored.Sites.Count == 1 && restored.Sites[0].BodyId == "veyra" && restored.Sites[0].OrbitRadiusM == site.OrbitRadiusM
          && Math.Abs(restored.Sites[0].PhaseRad - site.PhaseRad) < 1e-12 && restored.Sites[0].IsBuilt("core") && restored.Sites[0].IsBuilt("smelter")
          && restored.Sites[0].OrbitPosition(starSystem, 100).DistanceTo(site.OrbitPosition(starSystem, 100)) < 1e-6,
          "a restored station keeps its orbit, modules and built state and sits at the same place on the orbit");
    var badStation = program.Capture()!;
    badStation.Sites[0].OrbitRadiusM = -1;
    Check(Throws(() => WorldSave.Deserialize(WorldSave.Serialize(new WorldSaveData { TimeS = 1, ShipJson = AnyShip.Json, PlayerStations = badStation }))),
          "a station record with invalid numbers is rejected cleanly");
}

Section("Every ship in Data/Ships");
foreach (var file in Directory.GetFiles(Path.Combine(root, "Data/Ships"), "*.json").OrderBy(f => f, StringComparer.Ordinal))
{
    string id = Path.GetFileNameWithoutExtension(file);
    var def = ShipDefinition.FromJson(File.ReadAllText(file), file);
    var ship = new ShipState(def, catalog);
    Check(def.Id == id && def.Manufacturer != "" && def.Model != "" && def.Classification != "", $"{id}: named by its file, with manufacturer, model and class");
    float g = ship.Limits.Forward / ship.Mass / 9.81f;
    Check(g > 0.1f && g < 12f, $"{id}: its own drives push it at {g:F1} g");
    Check(ShipSave.Serialize(ShipSave.Deserialize(ShipSave.Serialize(ship), def, catalog)) == ShipSave.Serialize(ship), $"{id}: survives a save round trip");
}

Console.WriteLine(failures == 0 ? "\nAll tests passed." : $"\n{failures} test(s) failed.");
return failures == 0 ? 0 : 1;

CargoHold CargoHoldWith(EconomyData e, string id, double tonnes) { var h = new CargoHold(1000); h.Add(e.Commodity(id), tonnes); return h; }

float ShipReactorEfficiency(ShipState ship) => ship.Components.Select(c => c.Definition).OfType<ReactorDefinition>().First().ConversionEfficiency;

float NewShipHeatIn() { var n = NewShip(); var nb = new Body(); Fly(n, nb, idle, true, dt); return n.Thermal.HeatIn; }

static bool ThrowsInvalidData(Action action)
{
    try { action(); return false; }
    catch (System.IO.InvalidDataException) { return true; }
}

static bool Throws(Action action)
{
    try { action(); return false; }
    catch (InvalidOperationException) { return true; }
    catch (ArgumentException) { return true; }
    catch (System.Text.Json.JsonException) { return true; }
}

Section("Ship voice lines");
{
    // Priority: missile_incoming, hull_critical, shields_down, brownout, then the rest.
    Check(ShipVoiceLogic.Priority(VoiceLine.MissileIncoming) < ShipVoiceLogic.Priority(VoiceLine.HullCritical), "missile beats hull critical");
    Check(ShipVoiceLogic.Priority(VoiceLine.HullCritical) < ShipVoiceLogic.Priority(VoiceLine.ShieldsDown), "hull critical beats shields down");
    Check(ShipVoiceLogic.Priority(VoiceLine.ShieldsDown) < ShipVoiceLogic.Priority(VoiceLine.Brownout), "shields down beats brownout");
    Check(ShipVoiceLogic.Priority(VoiceLine.Brownout) < ShipVoiceLogic.Priority(VoiceLine.Docked), "brownout beats docked");
    Check(ShipVoiceLogic.Priority(VoiceLine.Docked) == ShipVoiceLogic.Priority(VoiceLine.LockAcquired), "non-urgent lines share priority");

    // Repeat cooldown: same line at most once every 20 s.
    var v = new ShipVoiceLogic();
    Check(v.CanPlay(VoiceLine.Docked, 100.0, false, null), "first play allowed");
    v.MarkPlayed(VoiceLine.Docked, 100.0);
    Check(!v.CanPlay(VoiceLine.Docked, 119.9, false, null), "same line blocked before 20 s");
    Check(v.CanPlay(VoiceLine.Docked, 120.0, false, null), "same line allowed at 20 s");
    Check(v.CanPlay(VoiceLine.Undocked, 101.0, false, null), "different line not blocked by other's cooldown");

    // Interrupt: more urgent interrupts less urgent; less urgent does not interrupt.
    var v2 = new ShipVoiceLogic();
    Check(v2.CanPlay(VoiceLine.Brownout, 0, true, VoiceLine.Docked), "more urgent interrupts less urgent");
    Check(!v2.CanPlay(VoiceLine.Docked, 0, true, VoiceLine.Brownout), "less urgent does not interrupt more urgent");
    Check(!v2.CanPlay(VoiceLine.Docked, 0, true, VoiceLine.Undocked), "same priority does not interrupt");
    Check(v2.CanPlay(VoiceLine.MissileIncoming, 0, true, VoiceLine.HullCritical), "missile interrupts hull critical");

    // Welcome: once per ship, and again only after more than 60 s out of the seat.
    var w = new ShipVoiceLogic();
    Check(w.UpdatePilotSeat(true, "kestrel_mk1", 10.0), "welcome on first sit in pilot seat");
    w.MarkPlayed(VoiceLine.Welcome, 10.0);
    Check(!w.UpdatePilotSeat(true, "kestrel_mk1", 11.0), "no welcome while still seated");
    w.UpdatePilotSeat(false, "kestrel_mk1", 20.0); // leave seat
    Check(!w.UpdatePilotSeat(true, "kestrel_mk1", 70.0), "no welcome when away only 50 s");
    Check(!w.UpdatePilotSeat(true, "kestrel_mk1", 70.0), "still seated after failed re-entry");
    w.UpdatePilotSeat(false, "kestrel_mk1", 71.0); // leave again
    Check(w.UpdatePilotSeat(true, "kestrel_mk1", 131.1), "welcome again after more than 60 s away");
    w.MarkPlayed(VoiceLine.Welcome, 131.1);

    // Welcome plays again for a different ship.
    var w2 = new ShipVoiceLogic();
    Check(w2.UpdatePilotSeat(true, "kestrel_mk1", 0), "welcome ship A");
    w2.MarkPlayed(VoiceLine.Welcome, 0);
    w2.UpdatePilotSeat(false, "kestrel_mk1", 1);
    Check(w2.UpdatePilotSeat(true, "petrel_gs1", 2), "welcome ship B after swap");
    w2.MarkPlayed(VoiceLine.Welcome, 2);

    // Hull critical: once below 30%, and again only after a repair.
    var h = new ShipVoiceLogic();
    Check(!h.UpdateHullFraction(0.50f), "healthy hull: no critical");
    Check(h.UpdateHullFraction(0.29f), "crossing below 30% triggers");
    Check(!h.UpdateHullFraction(0.10f), "still below 30%: no repeat");
    Check(!h.UpdateHullFraction(0.29f), "still below 30% after another hit: no repeat");
    Check(!h.UpdateHullFraction(0.30f), "repair to exactly 30% clears latch but does not trigger");
    Check(h.UpdateHullFraction(0.29f), "below 30% after repair triggers again");

    // Brand key from manufacturer.
    Check(ShipVoiceLogic.BrandFromManufacturer("Averline Coachworks") == "averline", "brand from manufacturer");
    Check(ShipVoiceLogic.BrandFromManufacturer("Halden Orbital Works") == "halden", "brand halden");
    Check(ShipVoiceLogic.BrandFromManufacturer("") == null, "empty manufacturer gives null");
    Check(ShipVoiceLogic.BrandFromManufacturer(null) == null, "null manufacturer gives null");
}

sealed class Body { public Vector3 V, W; }

/// <summary>The faction world's host for tests: fresh Kestrels, the den's stash, the real drive's trip times.</summary>
sealed class TestFactionHost : IFactionHost
{
    readonly Func<ShipState> _newShip;
    readonly LongRangeDriveDefinition _drive;
    public TestFactionHost(Func<ShipState> newShip, LongRangeDriveDefinition drive) { _newShip = newShip; _drive = drive; }
    public ShipState NewShip() => _newShip();
    public CargoHold PirateStash { get; } = new(1e6);
    public double TripSeconds(double distanceM) => LongRangeDrive.EstimateTripSeconds(_drive, distanceM);
}

/// <summary>Sectors for the agent tests: one belt field around the start point, everything within 100 km loaded.</summary>
sealed class TestSectors : ByteNOVA.Simulation.Agents.ISectorQuery
{
    public RockField Field = null!;
    public List<UniversePosition> Positions = new();
    public Func<UniversePosition, bool> Loaded = _ => false;
    public bool IsLoaded(UniversePosition p) => Loaded(p);
    public RockField? Field_(string id) => id == "kessin_belt" ? Field : null;
    RockField? ByteNOVA.Simulation.Agents.ISectorQuery.Field(string id) => Field_(id);
    public UniversePosition RockPosition(string fieldId, int index) => Positions[index];
#pragma warning disable CS0067 // the test field never streams
    public event Action<string>? SectorLoaded, SectorUnloaded;
#pragma warning restore CS0067
}

/// <summary>The miners' world for unit tests: the real economy data and belt, a 600-rock field laid out like the game's.</summary>
sealed class TestMinerWorld : ByteNOVA.Simulation.Agents.IMinerWorld
{
    readonly TestSectors _sectors = new();
    readonly Func<ShipState> _newShip;
    readonly UniversePosition _start;
    public EconomyData Data { get; }
    public ByteNOVA.Simulation.Agents.ISectorQuery Sectors => _sectors;
    public Dictionary<string, Market> Markets { get; }
    public List<ByteNOVA.Simulation.Agents.MinerAgent> Miners { get; } = new();
    public double StolenTonnes { get; private set; }
    public RockField Field => _sectors.Field;
    public double MinedTonnes => Miners.Sum(m => m.MinedKg) / 1000;

    public TestMinerWorld(EconomyData data, BeltDefinition belt, UniversePosition start, Func<ShipState> newShip, bool certainRaids = false)
    {
        Data = certainRaids
            ? EconomyData.FromJson(System.Text.Json.JsonSerializer.Serialize(data, DataJson.Options).Replace("\"chancePerPass\":0.3", "\"chancePerPass\":1"), "raids.json")
            : data;
        Markets = Data.Markets.ToDictionary(m => m.Id, m => new Market(m, Data));
        _newShip = newShip;
        _start = start;
        var rng = new Random(1337);
        var volumes = new List<double>();
        for (int i = 0; i < 600; i++)
        {
            double x, y, z, r;
            do { x = rng.NextDouble() * 2 - 1; y = (rng.NextDouble() * 2 - 1) * 0.25; z = rng.NextDouble() * 2 - 1; r = Math.Sqrt(x * x + y * y + z * z) * 4000; }
            while (r < 200 || r > 4000);
            _sectors.Positions.Add(new UniversePosition(start.X + x * 4000, start.Y + y * 4000, start.Z + z * 4000));
            double size = 3 + 87 * Math.Pow(rng.NextDouble(), 3);
            volumes.Add(RockField.EllipsoidVolume(size, size * 0.75, size * 1.05));
        }
        _sectors.Field = new RockField(belt, 1337, volumes);
    }

    public Market? Market(string id) => Markets.GetValueOrDefault(id);
    public UniversePosition DockPoint(string marketId) => new(_start.X + 6000, _start.Y + 6, _start.Z + 4300);
    public void Stolen(string good, double tonnes) { StolenTonnes += tonnes; StolenHook?.Invoke(good, tonnes); }
    public ShipState NewShip() => _newShip();
    readonly Random _raids = new(7);
    /// <summary>Raids decided by a faction world instead of the plain zone roll (TD-091), and where stolen goods go.</summary>
    public Func<UniversePosition, UniversePosition, string, bool>? RaidHook;
    public Action<string, double>? StolenHook;
    public bool Raided(UniversePosition from, UniversePosition to, string victim) => RaidHook?.Invoke(from, to, victim) ?? _raids.NextDouble() < Data.RaidChance(from, to);
    public double RockMass() => Field.Rocks.Sum(r => r.MassKg);

    public ByteNOVA.Simulation.Agents.MinerAgent AddMiner(string name)
    {
        var m = new ByteNOVA.Simulation.Agents.MinerAgent(name, "kessin_claim", "kessin_belt", _newShip(), Data.MinerCredits, DockPoint("kessin_claim"), Data.DockSeconds);
        Miners.Add(m);
        return m;
    }
}


static class AnyShip { public const string Json = "{}"; }
