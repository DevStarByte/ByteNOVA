using System;
using ByteNOVA.Core.Bootstrap;
using ByteNOVA.Gameplay.Combat;
using ByteNOVA.Gameplay.Player;
using ByteNOVA.Gameplay.Ships;
using ByteNOVA.Simulation.Combat;
using ByteNOVA.Simulation.Flight;
using System.Linq;
using Godot;

namespace ByteNOVA.Presentation.HUD;

/// <summary>
/// Helmet HUD (immediate mode). On foot: aim dot and interaction prompt. Seated: virtual stick, boresight,
/// velocity markers and telemetry. Read-only view of game state; never writes to the simulation.
/// shortcut: screen-space overlay; flight readouts move onto physical cockpit displays later (roadmap Phase 3).
/// </summary>
public partial class FlightHud : Control
{
    [Export] public ShipController Ship { get; set; } = null!;
    [Export] public PlayerShipInput PlayerInput { get; set; } = null!;
    [Export] public PlayerCharacter Player { get; set; } = null!;
    [Export] public CombatWorld Combat { get; set; } = null!;
    [Export] public PlayerRespawn Respawn { get; set; } = null!;
    [Export] public PilotSuit Suit { get; set; } = null!;
    [Export] public Gameplay.Ships.NavigationComputer Nav { get; set; } = null!;
    [Export] public Gameplay.Ships.MiningLaser? Mining { get; set; }
    [Export] public World.Universe.GravityField Gravity { get; set; } = null!;
    [Export] public World.Economy.TrafficController? Traffic { get; set; }

    static readonly Color Primary = new(0.55f, 0.9f, 1f, 0.95f);
    static readonly Color Dim = new(0.55f, 0.9f, 1f, 0.35f);
    static readonly Color Warn = new(1f, 0.68f, 0.25f, 0.95f);
    static readonly Color Panel = new(0.02f, 0.05f, 0.08f, 0.55f);
    const int FontSize = 15;
    const float StickRadius = 110f;

    readonly Font _font = new SystemFont { FontNames = new[] { "JetBrains Mono", "DejaVu Sans Mono", "Liberation Mono", "monospace" } };
    bool _showHelp = true;
    float _hitPip;          // seconds left to show the hit-confirm pip
    bool _hitPipHull;       // pip colour: hull hit (orange) vs shield hit (cyan)
    float _killText;        // seconds left to show "TARGET DESTROYED"
    float _damageFlash;     // 0..1 red edge flash when our hull is hit
    float _time;

    public override void _Ready() => Combat.ShipEventRaised += OnShipEvent;
    public override void _ExitTree() => Combat.ShipEventRaised -= OnShipEvent;

    void OnShipEvent(ShipController ship, Simulation.Ships.ShipEvent e)
    {
        if (ship == Ship)
        {
            if (e.Kind == Simulation.Ships.ShipEventKind.HullHit) _damageFlash = MathF.Min(1f, _damageFlash + 0.35f + e.Amount / 100f);
            return;
        }
        if (e.SourceId < 0 || e.SourceId != Combat.IdOf(Ship)) return;
        switch (e.Kind)
        {
            case Simulation.Ships.ShipEventKind.ShieldHit: _hitPip = 0.16f; _hitPipHull = false; break;
            case Simulation.Ships.ShipEventKind.HullHit: _hitPip = 0.16f; _hitPipHull = true; break;
            case Simulation.Ships.ShipEventKind.Destroyed: _killText = 2f; break;
        }
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (e.IsActionPressed("toggle_help")) _showHelp = !_showHelp;
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        _time += dt;
        _hitPip = MathF.Max(0f, _hitPip - dt);
        _killText = MathF.Max(0f, _killText - dt);
        _damageFlash = MathF.Max(0f, _damageFlash - dt * 2.5f);
        QueueRedraw();
    }

    public override void _Draw()
    {
        var camera = GetViewport().GetCamera3D();
        if (camera == null || Ship.State == null) return;
        var center = Size / 2f;
        DrawDamageFlash();
        // Hypoxia: vision fades to black over the seconds of useful consciousness left.
        if (Suit.Oxygen.HypoxiaS > 0f)
            DrawRect(new Rect2(Vector2.Zero, Size), new Color(0f, 0f, 0f, MathF.Min(0.97f, Suit.Oxygen.HypoxiaS / Suit.Oxygen.ConsciousSeconds)));
        DrawWarnings(center);
        DrawComms();
        DrawContracts();
        if (Respawn.RespawnIn > 0f)
        {
            string banner = $"{Respawn.LastCause}  —  WAKING IN {Mathf.CeilToInt(Respawn.RespawnIn)}";
            float bw = _font.GetStringSize(banner, fontSize: FontSize + 8).X;
            DrawRect(new Rect2(center.X - bw / 2f - 16f, center.Y - 130f, bw + 32f, FontSize + 22f), Panel);
            DrawString(_font, new Vector2(center.X - bw / 2f, center.Y - 130f + FontSize + 10f), banner, fontSize: FontSize + 8, modulate: Danger);
        }
        if (Player.State == PlayerCharacter.Mode.Eva)
        {
            DrawEva(center);
            return;
        }
        if (Player.State == PlayerCharacter.Mode.OnFoot)
        {
            DrawCircle(center, 2.5f, Dim);
            if (Player.Focus is { } focus)
            {
                string prompt = $"[F]  {focus.Prompt}";
                float width = _font.GetStringSize(prompt, fontSize: FontSize + 2).X;
                DrawString(_font, center + new Vector2(-width / 2f, 48f), prompt, fontSize: FontSize + 2, modulate: Primary);
            }
            var eva = Player.Eva;
            if (eva.Carried != null || eva.Notice != "")
                DrawBlock(new Vector2(24, 24), new (string, Color)[]
                {
                    (eva.Carried is { } c ? $"CARRYING  {c.Tonnes:0.000} t {c.Good.ToUpperInvariant()}" : "", Warn),
                    (eva.Notice, Dim),
                    (Player.Interior.BaseGravity < 0.1f ? "WEIGHTLESS" : "", Dim),
                });
            DrawBeacon(center);
            if (_showHelp) DrawHelp(InputBindings.OnFootHelp);
            return;
        }
        var ship = Ship.GetGlobalTransformInterpolated();

        // Virtual stick: ring, deadzone and current deflection.
        DrawArc(center, StickRadius, 0f, MathF.Tau, 96, Dim, 1.5f, true);
        DrawArc(center, StickRadius * PlayerInput.StickDeadzone, 0f, MathF.Tau, 24, Dim, 1f, true);
        var stick = center + new Vector2(PlayerInput.VirtualStick.X, -PlayerInput.VirtualStick.Y) * StickRadius;
        DrawLine(center, stick, Dim, 1f, true);
        DrawCircle(stick, 4f, Primary);

        // Boresight (where the nose points), prograde and retrograde (where the ship is actually going).
        if (Project(camera, ship.Origin - ship.Basis.Z * 5000f) is { } nose)
        {
            DrawLine(nose + new Vector2(-14, 0), nose + new Vector2(-5, 0), Primary, 2f);
            DrawLine(nose + new Vector2(5, 0), nose + new Vector2(14, 0), Primary, 2f);
            DrawLine(nose + new Vector2(0, 5), nose + new Vector2(0, 12), Primary, 2f);
            if (_hitPip > 0f)
            {
                // Hit-confirm pip: four diagonal ticks around the reticle.
                var c = _hitPipHull ? Warn : Primary;
                foreach (var d in new[] { new Vector2(1, 1), new Vector2(-1, 1), new Vector2(1, -1), new Vector2(-1, -1) })
                    DrawLine(nose + d * 7f, nose + d * 15f, c, 2.5f);
            }
        }
        if (_killText > 0f)
        {
            const string kill = "TARGET DESTROYED";
            float w = _font.GetStringSize(kill, fontSize: FontSize + 4).X;
            DrawString(_font, center + new Vector2(-w / 2f, -70f), kill, fontSize: FontSize + 4, modulate: Warn);
        }
        var velocity = Ship.LinearVelocity - Ship.ReferenceVelocity; // relative to what flight assist holds against
        float speed = velocity.Length();
        if (speed > 0.5f)
        {
            var dir = velocity / speed;
            if (Project(camera, ship.Origin + dir * 5000f) is { } pro)
            {
                DrawArc(pro, 9f, 0f, MathF.Tau, 24, Primary, 2f, true);
                DrawLine(pro + new Vector2(0, -9), pro + new Vector2(0, -17), Primary, 2f);
                DrawLine(pro + new Vector2(9, 0), pro + new Vector2(17, 0), Primary, 2f);
                DrawLine(pro + new Vector2(-9, 0), pro + new Vector2(-17, 0), Primary, 2f);
                DrawString(_font, pro + new Vector2(22, 5), $"{speed:F0} m/s", fontSize: FontSize, modulate: Primary);
            }
            if (Project(camera, ship.Origin - dir * 5000f) is { } retro)
            {
                DrawArc(retro, 9f, 0f, MathF.Tau, 24, Warn, 2f, true);
                DrawLine(retro + new Vector2(-6, -6), retro + new Vector2(6, 6), Warn, 2f);
                DrawLine(retro + new Vector2(-6, 6), retro + new Vector2(6, -6), Warn, 2f);
            }
        }

        DrawCombat(camera);
        DrawNavMarker(camera);
        DrawTelemetry(speed);
        if (_showHelp) DrawHelp(InputBindings.FlightHelp);
    }

    void DrawTelemetry(float speed)
    {
        var v = Ship.LocalVelocity;
        var w = Ship.LocalAngularVelocity * (180f / MathF.PI);
        var state = Ship.State;
        var spec = state.Definition;
        float propFraction = state.Propellant / spec.PropellantCapacityKg;
        float accelG = state.LastOutput.Force.Length() / Ship.Mass / FlightComputer.StandardGravity;

        var lines = new (string Text, Color Color)[]
        {
            ($"{spec.Manufacturer.ToUpperInvariant()} {spec.Model.ToUpperInvariant()}", Dim),
            (Ship.FlightAssist ? "FLIGHT ASSIST  ON   COUPLED" : "FLIGHT ASSIST  OFF  DECOUPLED", Ship.FlightAssist ? Primary : Warn),
            ($"SPEED     {speed,8:F1} m/s  REL {(Ship.ReferenceName ?? "LOCAL FRAME").ToUpperInvariant()}", Primary),
            ($"VEL  FWD  {-v.Z,8:F1}   LAT {v.X,7:F1}   VRT {v.Y,7:F1}", Primary),
            ($"RATE PIT  {w.X,8:F1}   YAW {-w.Y,7:F1}   ROL {-w.Z,7:F1}  °/s", Primary),
            ($"THRUST    {accelG,8:F2} g", Primary),
            ($"PROPELLANT{propFraction * 100f,7:F1} %   {state.Propellant,6:F0} kg", propFraction < 0.15f ? Warn : Primary),
            ($"SHIELD    {state.ShieldCharge,8:F0} / {state.ShieldCapacity:F0}   HULL {state.HullHealth * 100f:F0} %", state.HullHealth < 0.5f ? Warn : Primary),
            ($"WEAPONS   {GroupText(state),-6}  CAP {CapacitorPercent(state),3:F0} %  AMMO {AmmoText(state)}  MSL {state.MissilesLeft}  DCY {state.DecoysLeft}", CapacitorPercent(state) < 20f ? Warn : Primary),
            ($"SCORE     KILLS {Respawn.Kills}   DEATHS {Respawn.Deaths}", Dim),
            ModeText(state),
            RockText(state),
            (NavText(), Nav.Ship.State.Drive?.State is Simulation.Ships.LongRangeDrive.DriveState.Idle or null ? Primary : Warn),
            (Gravity.Frame is { } frame
                ? $"GRAVITY   {frame.Name.ToUpperInvariant()}  ALT {FormatDistance(Gravity.AltitudeM)}  {Gravity.Acceleration.Length():F2} m/s²"
                : "GRAVITY   FREE FALL (STAR ORBIT)", Gravity.Frame != null && Gravity.AltitudeM < 200_000 ? Warn : Dim),
            (DockText(), Warn),
            ("SYSTEMS AND RADAR ON THE CONSOLE DISPLAYS", Dim),
        };
        DrawBlock(new Vector2(24, 24), lines);
    }

    static readonly Color Danger = new(1f, 0.25f, 0.2f, 0.95f);

    /// <summary>Accepted contracts (TD-080), top right: what to do and the time left.</summary>
    void DrawContracts()
    {
        if (GetTree().GetFirstNodeInGroup(World.Economy.EconomyWorld.Group) is not World.Economy.EconomyWorld eco || eco.Contracts.Active.Count == 0) return;
        double now = eco.Now;
        float y = 140f;
        foreach (var c in eco.Contracts.Active)
        {
            string line = $"CONTRACT  {c.Describe(eco.Data).ToUpperInvariant()}  {System.Math.Max(0, c.UntilS - now) / 3600:0.0} h";
            float width = _font.GetStringSize(line, fontSize: FontSize).X;
            DrawString(_font, new Vector2(Size.X - width - 24f, y), line, fontSize: FontSize, modulate: Primary);
            y += FontSize + 6f;
        }
    }

    /// <summary>Radio traffic (maydays, outcomes): top centre, below the warnings, for 20 s.</summary>
    void DrawComms()
    {
        if (Traffic == null || string.IsNullOrEmpty(Traffic.Comms) || Traffic.CommsAge > 20) return;
        string line = $"COMMS  {Traffic.Comms}";
        float width = _font.GetStringSize(line, fontSize: FontSize + 2).X;
        var at = new Vector2(Size.X / 2f - width / 2f, 96f);
        DrawRect(new Rect2(at - new Vector2(12f, FontSize + 8f), new Vector2(width + 24f, FontSize + 16f)), Panel);
        DrawString(_font, at, line, fontSize: FontSize + 2, modulate: Traffic.Comms.StartsWith("MAYDAY") ? Danger : Primary);
    }

    string DockText() => Ship.DockedAt != null ? "DOCKED    CLAMPS ON  [K] RELEASE  (leave the seat; the hatch leads to the deck)"
        : PlayerInput.NearestPort() is { } port ? (port.RelativeSpeed(Ship) <= port.MaxSpeedMps ? "DOCK      PAD IN RANGE  [K] DOCK" : $"DOCK      PAD IN RANGE  CLOSING {port.RelativeSpeed(Ship):F1} m/s: SLOW BELOW {port.MaxSpeedMps:F0}")
        : "";

    (string, Color) ModeText(Simulation.Ships.ShipState state) => state.Mode switch
    {
        Simulation.Ships.ShipMode.Nav => ($"MODE      NAV   WEAPONS SAFE  DRIVE {(state.Drive is { } d ? d.Charged ? "READY" : $"SPOOLING {d.ChargeS:F1}/{d.Definition.SpoolS:F0} s" : "NONE")}  [B] FLIGHT", Warn),
        Simulation.Ships.ShipMode.Scan => ($"MODE      SCAN  WEAPONS SAFE  SENSORS {state.SensorRange / 1000f:F0} km  YOU ARE LOUD  [V] FLIGHT", Warn),
        Simulation.Ships.ShipMode.Mining => ($"MODE      MINING  WEAPONS SAFE  FIRE CUTS  [H] FLIGHT", Warn),
        _ => ("MODE      FLIGHT  WEAPONS LIVE  [B] NAV  [V] SCAN  [H] MINING", Primary),
    };

    /// <summary>The rock on the nose: its make-up once scanned (Scan mode), the cut and the hold (Mining mode).</summary>
    (string, Color) RockText(Simulation.Ships.ShipState state)
    {
        if (Mining == null || state.Mode is not (Simulation.Ships.ShipMode.Scan or Simulation.Ships.ShipMode.Mining)) return ("", Dim);
        string hold = $"HOLD {state.Cargo.UsedM3:F2}/{state.Cargo.CapacityM3:F0} m³";
        if (Mining.Aimed is not { } aim)
            return (state.Mode == Simulation.Ships.ShipMode.Mining ? $"ROCK      NONE IN {state.MiningLaser?.RangeM ?? 0f:F0} m  {hold}" : $"ROCK      NONE ON THE NOSE WITHIN {Gameplay.Ships.MiningLaser.ScanRangeM / 1000f:F0} km", Dim);
        var rock = aim.Field.Rocks!.Rocks[aim.Index];
        bool known = aim.Field.Rocks.Scanned.Contains(aim.Index);
        string makeUp = known ? string.Join("  ", rock.Fractions.Select(f => $"{f.Key.ToUpperInvariant()} {f.Value * 100f:F0} %")) : state.Mode == Simulation.Ships.ShipMode.Scan ? "SCANNING..." : "MAKE-UP UNKNOWN (SCAN IT)";
        string mass = rock.MassKg >= 1e6 ? $"{rock.MassKg / 1e6:F1} kt" : $"{rock.MassKg / 1000:F0} t";
        string cut = state.Mode == Simulation.Ships.ShipMode.Mining ? (state.LaserCutKgPerS > 0f ? $"  CUTTING {state.LaserCutKgPerS:F1} kg/s, LOADING {Mining.LoadedKgPerS:F2} kg/s  {hold}" : $"  {hold}") : "";
        return ($"ROCK      {FormatDistance(aim.DistanceM)}  {mass}  {makeUp}{cut}", known ? Primary : Dim);
    }

    string NavText()
    {
        var drive = Nav.Ship.State.Drive;
        string state = drive?.State switch
        {
            Simulation.Ships.LongRangeDrive.DriveState.Spooling => $"SPOOLING {drive.SpoolLeftS:F1} s",
            Simulation.Ships.LongRangeDrive.DriveState.Cruising => $"DRIVE {FormatDistance(drive.SpeedMps)}/s",
            null => "NO DRIVE",
            _ when Nav.Ship.State.Mode != Simulation.Ships.ShipMode.Nav => "[B] NAV MODE TO JUMP",
            _ => $"ETA {drive.EtaSeconds(Nav.DistanceM):F0} s  [J] ENGAGE",
        };
        return $"NAV       {Nav.Target.Name.ToUpperInvariant()}  {FormatDistance(Nav.DistanceM)}  {state}  [N] NEXT";
    }

    static string FormatDistance(double m) => m switch
    {
        < 10_000 => $"{m:F0} m",
        < 1e7 => $"{m / 1000:F0} km",
        < 1.5e10 => $"{m / 1e6:F0} Mm",
        _ => $"{m / 1.495978707e11:F2} AU",
    };

    /// <summary>Destination marker: a ring on the sky where the selected destination lies.</summary>
    void DrawNavMarker(Camera3D camera)
    {
        if (Nav.Ship.State.Mode == Simulation.Ships.ShipMode.Nav)
            for (int i = 0; i < Nav.Destinations.Count; i++) // every destination, so you can point at one
            {
                if (i == Nav.Selected) continue;
                var dest = Nav.Destinations[i];
                var dir = Nav.DirectionTo(dest);
                if (dir == Vector3.Zero || Project(camera, camera.GlobalPosition + dir * 10_000f) is not { } q) continue;
                DrawArc(q, 9f, 0f, Mathf.Tau, 16, Dim, 1f);
                DrawString(_font, q + new Vector2(13f, 4f), $"{dest.Name.ToUpperInvariant()}  {FormatDistance(Nav.Here.DistanceTo(Nav.AimPointFor(dest)))}", fontSize: FontSize - 2, modulate: Dim);
            }
        var aim = Nav.AimPoint;
        var here = Nav.Here;
        double dx = aim.X - here.X, dy = aim.Y - here.Y, dz = aim.Z - here.Z;
        double d = Math.Sqrt(dx * dx + dy * dy + dz * dz);
        if (d < 1) return;
        var direction = new Vector3((float)(dx / d), (float)(dy / d), (float)(dz / d));
        if (Project(camera, camera.GlobalPosition + direction * 10_000f) is not { } p) return;
        DrawArc(p, 14f, 0f, Mathf.Tau, 24, Primary, 1.5f);
        DrawString(_font, p + new Vector2(18f, 5f), Nav.Target.Name.ToUpperInvariant(), fontSize: FontSize, modulate: Primary);
    }

    /// <summary>EVA: suit readouts relative to the ship we left, the hatch prompt, and a marker on the hatch.</summary>
    void DrawEva(Vector2 center)
    {
        var eva = Player.Eva;
        DrawCircle(center, 2.5f, Dim);
        var relative = eva.Velocity - eva.ShipPointVelocity();
        float range = eva.Ship == null ? 0f : eva.GlobalPosition.DistanceTo(eva.Ship.GlobalPosition);
        var o2 = Suit.Oxygen;
        var lines = new (string Text, Color Color)[]
        {
            ("EVA  SUIT", Dim),
            ($"REL SPEED {relative.Length(),7:F2} m/s", relative.Length() > 3f ? Warn : Primary),
            ($"RANGE     {range,7:F1} m", range > 100f ? Warn : Primary),
            ($"PACK ΔV   {eva.Pack.RemainingDeltaV,7:F1} m/s", eva.Pack.RemainingDeltaV < 5f ? Warn : Primary),
            ($"SUIT O2   {(int)o2.RemainingS / 60}:{(int)o2.RemainingS % 60:D2}", o2.RemainingS < 60f ? Danger : Primary),
            (eva.MatchShip ? "MATCHING SHIP VELOCITY" : "", Warn),
            (eva.Carried is { } crate ? $"CARRYING  {crate.Tonnes:0.00} t {crate.Good.ToUpperInvariant()}" : "", Warn),
            (eva.Notice, Dim),
        };
        DrawBlock(new Vector2(24, 24), lines);
        string? prompt = eva.NearHatch is not { } hatch ? null
            : eva.Carried is { } held
                ? !eva.NearOwnHatch ? "Hands full: the hatch needs both"
                : Ship.State.Cargo.FreeM3 > 0 ? $"[F]  Stow the {held.Good} in the hold" : $"[F]  Hold full: let go of the {held.Good}"
            : $"[F]  {(eva.NearOwnHatch ? "Enter" : "Board")} the {hatch.Label(Ship)} through the hatch";
        if (prompt != null)
        {
            float width = _font.GetStringSize(prompt, fontSize: FontSize + 2).X;
            DrawString(_font, center + new Vector2(-width / 2f, 48f), prompt, fontSize: FontSize + 2, modulate: Primary);
        }
        DrawBeacon(center);
        // Hatch marker: where to go to get back in.
        if (GetViewport().GetCamera3D() is { } camera && eva.Ship != null)
            foreach (var node in GetTree().GetNodesInGroup(Gameplay.Interaction.Airlock.Group))
                if (node is Gameplay.Interaction.Airlock a && a.Ship == eva.Ship && Project(camera, a.OuterWorldPoint) is { } p)
                    DrawArc(p, 10f, 0f, Mathf.Tau, 20, Primary, 2f);
        if (_showHelp) DrawHelp(InputBindings.EvaHelp);
    }

    /// <summary>The suit's distress beacon (TD-083): who is coming, and how far off.</summary>
    void DrawBeacon(Vector2 center)
    {
        if (!Respawn.BeaconOn) return;
        string text = Respawn.Rescuer is { } r
            ? $"DISTRESS BEACON  —  {r.Ship.Name} INBOUND, {r.Ship.GlobalPosition.DistanceTo(Player.Eva.Active ? Player.Eva.GlobalPosition : Player.Interior.Host.GlobalPosition) / 1000f:0.0} km"
            : "DISTRESS BEACON  —  NO ANSWER";
        float width = _font.GetStringSize(text, fontSize: FontSize).X;
        DrawString(_font, center + new Vector2(-width / 2f, 84f), text, fontSize: FontSize, modulate: Respawn.Rescuer != null ? Primary : Warn);
    }

    /// <summary>Blinking master-caution line, top centre: what is wrong with our ship right now.</summary>
    void DrawWarnings(Vector2 center)
    {
        if (Respawn.ShipLost) return; // nothing to warn about: the ship is gone
        var s = Ship.State;
        var warnings = new System.Collections.Generic.List<(string, Color)>();
        if (Simulation.Crew.Evacuation.Doomed(s) is { } doom) warnings.Add(($"ABANDON SHIP: {doom}", Danger));
        if (s.ShieldCapacity > 0f && s.ShieldCharge <= 0f) warnings.Add(("SHIELDS DOWN", Danger));
        else if (s.ShieldCapacity > 0f && s.ShieldCharge < 0.25f * s.ShieldCapacity) warnings.Add(("SHIELDS LOW", Warn));
        if (s.Brownout) warnings.Add(("POWER BROWNOUT", Warn));
        if (s.Atmosphere is { } air)
        {
            foreach (var zone in air.Zones)
            {
                float kPa = zone.PressurePa / 1000f;
                if (kPa < 90f) warnings.Add(($"{zone.Name.ToUpperInvariant()} {kPa:F0} kPa", kPa < 50f ? Danger : Warn));
            }
            if (air.Breaches.Count > 0) warnings.Add(($"HULL BREACH x{air.Breaches.Count}", Danger));
            if (s.Fires is { } fires)
                foreach (var zone in air.Zones)
                    if (System.Linq.Enumerable.Count(fires.In(zone)) is > 0 and var n)
                        warnings.Add(($"FIRE {zone.Name.ToUpperInvariant()}{(n > 1 ? $" x{n}" : "")}{(zone.Foul ? "  SMOKE" : "")}", Danger));
        }
        var o2 = Suit.Oxygen;
        if (o2.HypoxiaS > 0f) warnings.Add(("HYPOXIA", Danger));
        else if (o2.OnSuitSupply) warnings.Add(($"SUIT O2 {(int)o2.RemainingS / 60}:{(int)o2.RemainingS % 60:D2}", o2.RemainingS < 60f ? Danger : Warn));
        var (incoming, nearest) = Combat.IncomingMissiles(Ship);
        if (incoming > 0) warnings.Add(($"MISSILE {nearest:F0} m", Danger));
        if (s.HullHealth < 0.5f) warnings.Add(("HULL DAMAGE", Danger));
        if (s.Thermal.Temperature > s.Definition.Hull.MaxTemperatureK * 0.9f) warnings.Add(("OVERHEAT", Danger));
        if (warnings.Count == 0 || (_time % 0.8f) > 0.55f) return; // blink
        float y = 30f;
        foreach (var (text, color) in warnings)
        {
            float w = _font.GetStringSize(text, fontSize: FontSize + 2).X;
            DrawRect(new Rect2(center.X - w / 2f - 10f, y - FontSize - 4f, w + 20f, FontSize + 12f), Panel);
            DrawString(_font, new Vector2(center.X - w / 2f, y), text, fontSize: FontSize + 2, modulate: color);
            y += FontSize + 16f;
        }
    }

    /// <summary>Brief red edge flash when our hull takes damage.</summary>
    void DrawDamageFlash()
    {
        if (_damageFlash <= 0f) return;
        var c = new Color(1f, 0.1f, 0.05f, 0.35f * _damageFlash);
        float edge = MathF.Min(Size.X, Size.Y) * 0.08f;
        DrawRect(new Rect2(0, 0, Size.X, edge), c);
        DrawRect(new Rect2(0, Size.Y - edge, Size.X, edge), c);
        DrawRect(new Rect2(0, edge, edge, Size.Y - 2 * edge), c);
        DrawRect(new Rect2(Size.X - edge, edge, edge, Size.Y - 2 * edge), c);
    }

    void DrawCombat(Camera3D camera)
    {
        var sensors = Ship.State.Sensors;
        foreach (var contact in sensors.Contacts)
        {
            if (Project(camera, ToGodot(contact.Position)) is not { } p) continue;
            bool isLock = contact.Id == sensors.LockTargetId;
            float r = isLock ? 22f : 12f;
            var color = isLock && sensors.LockStatus == LockStatus.Locked ? Warn : Primary;
            DrawRect(new Rect2(p - new Vector2(r, r), new Vector2(r, r) * 2f), color, filled: false, width: isLock ? 2f : 1f);
            if (Ship.State.Mode == Simulation.Ships.ShipMode.Scan && Combat.ShipById(contact.Id) is { } scanned) // identify everything in view
            {
                var def = scanned.State.Definition;
                DrawString(_font, p + new Vector2(r + 6f, isLock ? 30f : 4f),
                    $"{def.Manufacturer.ToUpperInvariant()} {def.Model.ToUpperInvariant()}  {(Combat.Reputation.Faction(scanned.Faction)?.Name ?? scanned.Faction).ToUpperInvariant()} ({Combat.Reputation.Attitude(scanned.Faction)})  {contact.Distance / 1000f:F1} km  HULL {scanned.State.HullHealth * 100f:F0} %",
                    fontSize: FontSize - 2, modulate: Dim);
            }
            if (!isLock) continue;

            var target = Combat.ShipById(contact.Id)?.State;
            string status = sensors.LockStatus == LockStatus.Locked
                ? $"LOCK  {contact.Distance / 1000f:F2} km"
                : $"LOCKING {sensors.LockProgress * 100f:F0} %";
            DrawString(_font, p + new Vector2(r + 6f, -6f), status, fontSize: FontSize, modulate: color);
            if (target != null)
                DrawString(_font, p + new Vector2(r + 6f, 12f), $"SHD {target.ShieldCharge:F0}  HULL {target.HullHealth * 100f:F0} %", fontSize: FontSize, modulate: color);
        }

        // Lead markers: where to point the nose so rounds meet the locked target, one per selected weapon type
        // (amber for ballistic guns, blue for energy weapons, which fly slower and need more lead).
        if (sensors.LockStatus != LockStatus.Locked || sensors.LockedContact is not { } locked) return;
        var origin = Ship.GlobalPosition;
        foreach (bool energy in new[] { false, true })
        {
            float? speed = null;
            foreach (var w in Ship.State.Weapons)
                if (Ship.State.IsSelected(w) && w.Definition.UsesAmmo != energy) { speed = w.Definition.MuzzleVelocityMps; break; }
            if (speed is not { } muzzle) continue;
            var lead = Gunnery.LeadPoint(ToN(origin), ToN(Ship.LinearVelocity), locked.Position, locked.Velocity, muzzle);
            if (lead is not { } aim || Project(camera, ToGodot(aim)) is not { } lp) continue;
            var c = energy ? new Color(0.45f, 0.8f, 1f) : Warn;
            DrawLine(lp + new Vector2(0, -9), lp + new Vector2(9, 0), c, 2f);
            DrawLine(lp + new Vector2(9, 0), lp + new Vector2(0, 9), c, 2f);
            DrawLine(lp + new Vector2(0, 9), lp + new Vector2(-9, 0), c, 2f);
            DrawLine(lp + new Vector2(-9, 0), lp + new Vector2(0, -9), c, 2f);
        }
    }

    static string GroupText(Simulation.Ships.ShipState s) => s.WeaponGroup switch { 1 => "GUNS", 2 => "PLASMA", _ => "ALL" };

    static float CapacitorPercent(Simulation.Ships.ShipState s) => s.CapacitorCapacity <= 0f ? 0f : s.CapacitorCharge / s.CapacitorCapacity * 100f;

    static string AmmoText(Simulation.Ships.ShipState s)
    {
        int ammo = 0;
        foreach (var w in s.Weapons) ammo += w.Ammo;
        return ammo.ToString();
    }

    static Vector3 ToGodot(System.Numerics.Vector3 v) => new(v.X, v.Y, v.Z);
    static System.Numerics.Vector3 ToN(Vector3 v) => new(v.X, v.Y, v.Z);

    void DrawHelp((string Binding, string Description)[] help)
    {
        var lines = new (string, Color)[help.Length + 1];
        lines[0] = ("CONTROLS", Dim);
        for (int i = 0; i < help.Length; i++)
            lines[i + 1] = ($"{help[i].Binding,-20}{help[i].Description}", Primary);
        float height = lines.Length * (FontSize + 6) + 16;
        DrawBlock(new Vector2(24, Size.Y - height - 24), lines);
    }

    void DrawBlock(Vector2 origin, (string Text, Color Color)[] lines)
    {
        float lineHeight = FontSize + 6;
        float width = 0f;
        foreach (var (text, _) in lines) width = MathF.Max(width, _font.GetStringSize(text, fontSize: FontSize).X);
        DrawRect(new Rect2(origin, new Vector2(width + 24, lines.Length * lineHeight + 16)), Panel);
        DrawLine(origin, origin + new Vector2(0, lines.Length * lineHeight + 16), Primary, 2f);
        for (int i = 0; i < lines.Length; i++)
            DrawString(_font, origin + new Vector2(12, 8 + FontSize + i * lineHeight), lines[i].Text, fontSize: FontSize, modulate: lines[i].Color);
    }

    static Vector2? Project(Camera3D camera, Vector3 world) =>
        camera.IsPositionBehind(world) ? null : camera.UnprojectPosition(world);
}
