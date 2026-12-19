using System.Numerics;
using ByteNOVA.Simulation.Flight;
using ByteNOVA.Simulation.Ships;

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
    Check(MathF.Abs(s.DryMass - 22000f) < 0.5f, $"dry mass = hull structure + components ({s.DryMass} kg)");
    Check(s.Components.Count == 10, "all 10 component mounts resolved from the catalog");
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
    Check(weak.Power.Satisfaction < 1f, $"damaged reactor causes brownout under full burn (satisfaction {weak.Power.Satisfaction:F2})");
    Check(weak.Limits.Forward < 0.85f * s.Limits.Forward, $"brownout reduces available thrust ({weak.Limits.Forward / 1e3:F0} kN vs {s.Limits.Forward / 1e3:F0} kN)");

    var dead = NewShip(); var db = new Body();
    Slot(dead, "reactor").Damage(1e9f);
    Fly(dead, db, forward, false, 1f);
    // One tick of thrust leaks through the one-tick power lag (ShipState step 1), then it stops.
    Check(dead.Limits.Forward == 0f && db.V.Length() < 0.5f, $"no reactor: thrust stops after one tick (|v|={db.V.Length():F2} m/s)");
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
    Check(MathF.Abs(shieldShip.ShieldCharge - 100f) < 1f, $"shields regenerate at rated speed ({shieldShip.ShieldCharge:F0} after 5 s)");

    var wreck = NewShip();
    wreck.ApplyDamage(1e9f);
    Check(wreck.Destroyed && wreck.Step(forward, true, Vector3.Zero, Vector3.Zero, dt) == default, "destroyed hull: ship stops producing thrust");
    wreck.RepairAll();
    Check(!wreck.Destroyed && wreck.Components.All(c => c.Health == 1f), "repair restores hull and components");
}

Console.WriteLine(failures == 0 ? "\nAll tests passed." : $"\n{failures} test(s) failed.");
return failures == 0 ? 0 : 1;

static bool Throws(Action action)
{
    try { action(); return false; }
    catch (InvalidOperationException) { return true; }
    catch (System.Text.Json.JsonException) { return true; }
}

sealed class Body { public Vector3 V, W; }
