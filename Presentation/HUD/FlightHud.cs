using System;
using ByteNOVA.Core.Bootstrap;
using ByteNOVA.Gameplay.Combat;
using ByteNOVA.Gameplay.Player;
using ByteNOVA.Gameplay.Ships;
using ByteNOVA.Simulation.Combat;
using ByteNOVA.Simulation.Flight;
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

    static readonly Color Primary = new(0.55f, 0.9f, 1f, 0.95f);
    static readonly Color Dim = new(0.55f, 0.9f, 1f, 0.35f);
    static readonly Color Warn = new(1f, 0.68f, 0.25f, 0.95f);
    static readonly Color Panel = new(0.02f, 0.05f, 0.08f, 0.55f);
    const int FontSize = 15;
    const float StickRadius = 110f;

    readonly Font _font = new SystemFont { FontNames = new[] { "JetBrains Mono", "DejaVu Sans Mono", "Liberation Mono", "monospace" } };
    bool _showHelp = true;

    public override void _UnhandledInput(InputEvent e)
    {
        if (e.IsActionPressed("toggle_help")) _showHelp = !_showHelp;
    }

    public override void _Process(double delta) => QueueRedraw();

    public override void _Draw()
    {
        var camera = GetViewport().GetCamera3D();
        if (camera == null || Ship.State == null) return;
        var center = Size / 2f;
        if (Player.State == PlayerCharacter.Mode.OnFoot)
        {
            DrawCircle(center, 2.5f, Dim);
            if (Player.Focus is { } focus)
            {
                string prompt = $"[F]  {focus.Prompt}";
                float width = _font.GetStringSize(prompt, fontSize: FontSize + 2).X;
                DrawString(_font, center + new Vector2(-width / 2f, 48f), prompt, fontSize: FontSize + 2, modulate: Primary);
            }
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
        }
        var velocity = Ship.LinearVelocity;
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
        bool hot = state.Thermal.Temperature > spec.Hull.MaxTemperatureK * 0.9f;

        var lines = new (string Text, Color Color)[]
        {
            ($"{spec.Manufacturer.ToUpperInvariant()} {spec.Model.ToUpperInvariant()}", Dim),
            (Ship.FlightAssist ? "FLIGHT ASSIST  ON   COUPLED" : "FLIGHT ASSIST  OFF  DECOUPLED", Ship.FlightAssist ? Primary : Warn),
            ($"SPEED     {speed,8:F1} m/s", Primary),
            ($"VEL  FWD  {-v.Z,8:F1}   LAT {v.X,7:F1}   VRT {v.Y,7:F1}", Primary),
            ($"RATE PIT  {w.X,8:F1}   YAW {-w.Y,7:F1}   ROL {-w.Z,7:F1}  °/s", Primary),
            ($"THRUST    {accelG,8:F2} g", Primary),
            ($"PROPELLANT{propFraction * 100f,7:F1} %   {state.Propellant,6:F0} kg", propFraction < 0.15f ? Warn : Primary),
            ($"POWER     {state.Power.Satisfaction * 100f,7:F0} %   {state.Power.Delivered / 1e6f:F2}/{state.Power.Supply / 1e6f:F2} MW", state.Power.Satisfaction < 1f ? Warn : Primary),
            ($"TEMP      {state.Thermal.Temperature,8:F0} K", hot ? Warn : Primary),
            ($"SHIELD    {state.ShieldCharge,8:F0} / {state.ShieldCapacity:F0}   HULL {state.HullHealth * 100f:F0} %", state.HullHealth < 0.5f ? Warn : Primary),
            ($"CAPACITOR {CapacitorPercent(state),7:F0} %   AMMO {AmmoText(state)}", CapacitorPercent(state) < 20f ? Warn : Primary),
            ($"SENSORS   {state.SensorRange / 1000f,7:F1} km  {state.Sensors.Contacts.Count} contact(s)", state.SensorRange <= 0f ? Warn : Primary),
            ($"MASS      {Ship.Mass,8:F0} kg", Primary),
        };
        DrawBlock(new Vector2(24, 24), lines);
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
            if (!isLock) continue;

            var target = Combat.ShipById(contact.Id)?.State;
            string status = sensors.LockStatus == LockStatus.Locked
                ? $"LOCK  {contact.Distance / 1000f:F2} km"
                : $"LOCKING {sensors.LockProgress * 100f:F0} %";
            DrawString(_font, p + new Vector2(r + 6f, -6f), status, fontSize: FontSize, modulate: color);
            if (target != null)
                DrawString(_font, p + new Vector2(r + 6f, 12f), $"SHD {target.ShieldCharge:F0}  HULL {target.HullHealth * 100f:F0} %", fontSize: FontSize, modulate: color);
        }

        // Lead marker: where to point the nose so rounds meet the locked target.
        if (sensors.LockStatus != LockStatus.Locked || sensors.LockedContact is not { } locked || Ship.State.Weapons.Count == 0) return;
        var origin = Ship.GlobalPosition;
        var lead = Gunnery.LeadPoint(ToN(origin), ToN(Ship.LinearVelocity), locked.Position, locked.Velocity,
                                     Ship.State.Weapons[0].Definition.MuzzleVelocityMps);
        if (lead is { } aim && Project(camera, ToGodot(aim)) is { } lp)
        {
            DrawLine(lp + new Vector2(0, -9), lp + new Vector2(9, 0), Warn, 2f);
            DrawLine(lp + new Vector2(9, 0), lp + new Vector2(0, 9), Warn, 2f);
            DrawLine(lp + new Vector2(0, 9), lp + new Vector2(-9, 0), Warn, 2f);
            DrawLine(lp + new Vector2(-9, 0), lp + new Vector2(0, -9), Warn, 2f);
        }
    }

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
