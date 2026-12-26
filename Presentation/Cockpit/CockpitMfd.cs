using System;
using System.Linq;
using ByteNOVA.Gameplay.Combat;
using ByteNOVA.Gameplay.Ships;
using ByteNOVA.Simulation.Combat;
using Godot;

namespace ByteNOVA.Presentation.Cockpit;

/// <summary>
/// Physical multi-function display in the cockpit: a screen in the world that renders a page (ship systems or radar)
/// through a SubViewport onto a quad. Read-only view of the simulation. Renders only while a camera is close
/// (AI ships carry the same cockpit but nobody is looking at their screens).
/// </summary>
public partial class CockpitMfd : Node3D
{
    public const string Group = "cockpit_mfd";

    public enum PageKind { Systems, Radar, Damage, Nav, Power, Caution }

    [Export] public ShipController Ship { get; set; } = null!;
    [Export] public PageKind Page { get; set; }
    /// <summary>The navigation this screen shows (Nav page only).</summary>
    [Export] public NavigationComputer? Nav { get; set; }
    [Export] public Vector2 SizeM { get; set; } = new(0.5f, 0.4f);
    [Export] public Vector2I Resolution { get; set; } = new(512, 410);
    [Export] public float RefreshInterval { get; set; } = 0.1f;
    [Export] public float ActiveDistanceM { get; set; } = 30f;
    [Export] public float RadarRangeM { get; set; } = 8000f;

    // The manufacturer's look. Warnings keep the same colours in every ship, so a pilot never has to relearn them.
    [Export] public Color Tint { get; set; } = Diegetic.WorldScreen.Primary;
    [Export] public Color Background { get; set; } = new(0.01f, 0.03f, 0.05f);
    [Export] public Color Bezel { get; set; } = new(0.08f, 0.085f, 0.09f);
    [Export] public Font? Typeface { get; set; }

    Color Primary => Tint;
    Color Dim => new(Tint, 0.35f);
    static readonly Color Warn = new(1f, 0.68f, 0.25f);
    static readonly Color Danger = new(1f, 0.3f, 0.25f);
    static readonly Color Friendly = new(0.45f, 1f, 0.55f);
    const int Font = 20;

    Font _font = new SystemFont { FontNames = new[] { "JetBrains Mono", "DejaVu Sans Mono", "Liberation Mono", "monospace" } };
    SubViewport _viewport = null!;
    MfdCanvas _canvas = null!;
    CombatWorld? _combat;
    double _sinceRefresh;

    /// <summary>The last rendered page (diagnostics: <c>--dump-mfd</c>).</summary>
    public Image Snapshot() => _viewport.GetTexture().GetImage();

    public override void _Ready()
    {
        AddToGroup(Group);
        _font = Typeface ?? _font;
        if (Page == PageKind.Nav) Nav ??= GetTree().GetFirstNodeInGroup(NavigationComputer.Group) as NavigationComputer; // a ship scene can't link the scene's computer
        _viewport = new SubViewport
        {
            Size = Resolution,
            Disable3D = true,
            TransparentBg = false,
            RenderTargetUpdateMode = SubViewport.UpdateMode.Once,
        };
        _canvas = new MfdCanvas { Size = Resolution, Paint = Draw };
        _viewport.AddChild(_canvas);
        AddChild(_viewport);

        AddChild(new MeshInstance3D
        {
            Mesh = new QuadMesh { Size = SizeM },
            MaterialOverride = new StandardMaterial3D
            {
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                AlbedoTexture = _viewport.GetTexture(),
            },
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        });
        AddChild(new MeshInstance3D // bezel behind the glass
        {
            Mesh = new BoxMesh { Size = new Vector3(SizeM.X + 0.04f, SizeM.Y + 0.04f, 0.04f) },
            Position = new Vector3(0f, 0f, -0.025f),
            MaterialOverride = new StandardMaterial3D { AlbedoColor = Bezel, Roughness = 0.6f, Metallic = 0.4f },
        });
    }

    public override void _Process(double delta)
    {
        _sinceRefresh += delta;
        if (_sinceRefresh < RefreshInterval || Ship.State == null) return;
        _sinceRefresh = 0;
        if (GetViewport().GetCamera3D() is not { } camera || camera.GlobalPosition.DistanceTo(GlobalPosition) > ActiveDistanceM) return;
        _combat ??= GetTree().GetFirstNodeInGroup(CombatWorld.WorldGroup) as CombatWorld;
        _canvas.QueueRedraw();
        _viewport.RenderTargetUpdateMode = SubViewport.UpdateMode.Once;
    }

    void Draw(MfdCanvas c)
    {
        var size = new Vector2(Resolution.X, Resolution.Y);
        c.DrawRect(new Rect2(Vector2.Zero, size), Background);
        c.DrawRect(new Rect2(new Vector2(3, 3), size - new Vector2(6, 6)), Dim, filled: false, width: 2f);
        switch (Page)
        {
            case PageKind.Systems: DrawSystems(c, size); break;
            case PageKind.Radar: DrawRadar(c, size); break;
            case PageKind.Nav: DrawNav(c, size); break;
            case PageKind.Power: DrawPower(c, size); break;
            case PageKind.Caution: DrawCaution(c, size); break;
            default: DrawDamage(c, size); break;
        }
    }

    void Text(MfdCanvas c, Vector2 at, string text, Color color, int size = Font) =>
        c.DrawString(_font, at, text, HorizontalAlignment.Left, -1, size, color);

    void Bar(MfdCanvas c, float y, string label, float fraction, string value, Color color)
    {
        fraction = Mathf.Clamp(float.IsFinite(fraction) ? fraction : 0f, 0f, 1f);
        Text(c, new Vector2(16, y), label, Dim, 17);
        var bar = new Rect2(150, y - 15, 200, 16);
        c.DrawRect(bar, new Color(color, 0.15f));
        c.DrawRect(new Rect2(bar.Position, new Vector2(bar.Size.X * fraction, bar.Size.Y)), color);
        Text(c, new Vector2(362, y), value, color, 17);
    }

    /// <summary>The glare-shield caution strip (TD-089): every caution and warning in two columns, and the last radio call.</summary>
    void DrawCaution(MfdCanvas c, Vector2 size)
    {
        var cautions = Warnings.Ship(Ship, _combat);
        Text(c, new Vector2(12, 28), cautions.Count == 0 ? "NO CAUTIONS" : $"CAUTION  {cautions.Count}", cautions.Count == 0 ? Dim : Primary, 22);
        for (int i = 0; i < System.Math.Min(6, cautions.Count); i++)
            Text(c, new Vector2(12 + (i % 2) * size.X / 2f, 62 + (i / 2) * 30), cautions[i].Text, cautions[i].Danger ? Danger : Warn, 20);
        var traffic = GetTree().CurrentScene?.GetNodeOrNull<World.Economy.TrafficController>("TrafficController");
        bool radio = traffic is { Comms.Length: > 0 } && traffic.CommsAge < 120;
        if (radio)
            c.DrawString(_font, new Vector2(12, size.Y - 14), $"COMMS {traffic!.Comms}", HorizontalAlignment.Left, size.X - 24f, 15, traffic.Comms.StartsWith("MAYDAY") ? Danger : Dim);
        if (GetTree().CurrentScene?.GetNodeOrNull<World.Economy.EconomyWorld>("EconomyWorld") is { } eco && eco.FleetComms.Length > 0 && eco.FleetCommsAge < 120)
            c.DrawString(_font, new Vector2(12, size.Y - (radio ? 30 : 14)), $"FLEET {eco.FleetComms}", HorizontalAlignment.Left, size.X - 24f, 15, Primary);
    }

    void DrawSystems(MfdCanvas c, Vector2 size)
    {
        var s = Ship.State;
        var hull = s.Definition.Hull;
        Text(c, new Vector2(16, 32), "SYS", Primary, 24);
        Text(c, new Vector2(80, 32), Ship.FlightAssist ? "FA ON" : "FA OFF", Ship.FlightAssist ? Primary : Warn);
        Text(c, new Vector2(200, 32), $"PWR {s.PowerMode?.ToString().ToUpperInvariant() ?? "CUSTOM"}", Primary);
        Text(c, new Vector2(370, 32), $"GRAV {s.InteriorGravity / 9.81f:F2} g", s.InteriorGravity < 0.1f ? Warn : Dim); // deck plating (TD-083)

        float y = 76f;
        const float step = 34f;
        Bar(c, y, "POWER", s.Power.Satisfaction, $"{s.Power.Delivered / 1e6f:F2} MW", s.Power.Satisfaction < 0.999f ? Warn : Primary); y += step;
        float heat = (s.Thermal.Temperature - 250f) / (hull.MaxTemperatureK - 250f);
        Bar(c, y, "TEMP", heat, $"{s.Thermal.Temperature:F0} K", heat > 0.9f ? Danger : heat > 0.7f ? Warn : Primary); y += step;
        Bar(c, y, "SHIELD", s.ShieldCapacity > 0f ? s.ShieldCharge / s.ShieldCapacity : 0f, $"{s.ShieldCharge:F0}", s.ShieldCharge <= 0f ? Danger : Primary); y += step;
        Bar(c, y, "HULL", s.HullHealth, $"{s.HullHealth * 100f:F0} %", s.HullHealth < 0.5f ? Danger : Primary); y += step;
        Bar(c, y, "CAPACITOR", s.CapacitorCapacity > 0f ? s.CapacitorCharge / s.CapacitorCapacity : 0f, $"{s.CapacitorCharge / 1000f:F0} kJ", Primary); y += step;
        float prop = s.Propellant / s.Definition.PropellantCapacityKg;
        Bar(c, y, "PROPELLANT", prop, $"{s.Propellant:F0} kg", prop < 0.15f ? Warn : Primary); y += step + 8f;

        int ammo = 0;
        foreach (var w in s.Weapons) ammo += w.Ammo;
        string group = s.WeaponGroup switch { 1 => "GUNS", 2 => "PLASMA", _ => "ALL" };
        Text(c, new Vector2(16, y), $"WPN {group,-6}  AMMO {ammo}", Primary); y += 28f;
        Text(c, new Vector2(16, y), $"MSL {s.MissilesLeft}   DECOY {s.DecoysLeft}", s.MissilesLeft == 0 ? Dim : Primary); y += 28f;
        if (s.Atmosphere is { } air)
        {
            float kPa = air.PressurePa / 1000f;
            Text(c, new Vector2(16, y), $"BREACH {air.Breaches.Count}  AIR RESERVE {air.ReserveKg:F0} kg", air.Breaches.Count > 0 ? Danger : Primary);
            y += 28f;
            var zones = new System.Text.StringBuilder();
            foreach (var zone in air.Zones)
                zones.Append($"{zone.Name.ToUpperInvariant()} {zone.PressurePa / 1000f:F0}{(s.Fires?.In(zone).Any() == true ? " FIRE" : "")}  ");
            foreach (var door in air.Doors) zones.Append(door.OpenFraction >= 1f ? "DOOR OPEN" : door.OpenFraction <= 0f ? "DOOR SHUT" : "DOOR MOVING");
            Text(c, new Vector2(16, y), $"kPa {zones}", s.Fires?.Fires.Count > 0 || kPa < 50f ? Danger : kPa < 90f ? Warn : Primary, 17);
            y += 28f;
        }
        int offline = 0;
        foreach (var comp in s.Components) if (comp.Destroyed) offline++;
        Text(c, new Vector2(16, y), offline == 0 ? "ALL SYSTEMS NOMINAL" : $"{offline} COMPONENT(S) OFFLINE", offline == 0 ? Dim : Danger);
        if (Simulation.Crew.Evacuation.Doomed(s) is { } doom) Text(c, new Vector2(16, y + 30f), $"ABANDON SHIP: {doom} - LEAVE BY THE AIRLOCK", Danger);
    }

    /// <summary>Every component's integrity in two columns: where the ship is hurt and what is offline.</summary>
    void DrawDamage(MfdCanvas c, Vector2 size)
    {
        var s = Ship.State;
        Text(c, new Vector2(16, 32), "DMG", Primary, 24);
        Text(c, new Vector2(90, 32), $"HULL {s.HullHealth * 100f:F0} %", s.HullHealth < 0.5f ? Danger : Primary);
        int rows = (s.Components.Count + 1) / 2;
        float rowH = Mathf.Min(34f, (size.Y - 60f) / Mathf.Max(1, rows));
        float colW = (size.X - 24f) / 2f;
        for (int i = 0; i < s.Components.Count; i++)
        {
            var comp = s.Components[i];
            float x = 12f + (i / rows) * colW, y = 62f + (i % rows) * rowH;
            var color = comp.Destroyed ? Danger : comp.Health < 0.5f ? Warn : Primary;
            Text(c, new Vector2(x + 4, y + 14), comp.Slot.ToUpperInvariant().Replace('_', ' '), comp.Health < 1f ? color : Dim, 14);
            var bar = new Rect2(x + 4, y + 18, colW - 70f, 6f);
            c.DrawRect(bar, new Color(color, 0.15f));
            c.DrawRect(new Rect2(bar.Position, new Vector2(bar.Size.X * Mathf.Clamp(comp.Health, 0f, 1f), bar.Size.Y)), color);
            Text(c, new Vector2(x + colW - 60f, y + 24), comp.Destroyed ? "OFF" : $"{comp.Health * 100f:F0}%", color, 14);
        }
    }

    void DrawRadar(MfdCanvas c, Vector2 size)
    {
        var s = Ship.State;
        Text(c, new Vector2(16, 32), "RADAR", Primary, 24);
        Text(c, new Vector2(size.X - 130, 32), $"{RadarRangeM / 1000f:F0} KM", Dim);

        var center = new Vector2(size.X * 0.5f, 215f);
        float radius = 165f;
        for (int ring = 1; ring <= 4; ring++) c.DrawArc(center, radius * ring / 4f, 0f, Mathf.Tau, 64, Dim, 1f);
        c.DrawLine(center + new Vector2(0, -radius), center + new Vector2(0, radius), new Color(Dim, 0.2f));
        c.DrawLine(center + new Vector2(-radius, 0), center + new Vector2(radius, 0), new Color(Dim, 0.2f));
        c.DrawColoredPolygon(new[] { center + new Vector2(0, -9), center + new Vector2(7, 7), center + new Vector2(-7, 7) }, Primary);

        var t = Ship.GlobalTransform;
        var toLocal = t.AffineInverse();
        float scale = radius / RadarRangeM;
        Vector2 Plot(System.Numerics.Vector3 world, out float up, out bool clipped)
        {
            var local = toLocal * new Vector3(world.X, world.Y, world.Z);
            up = local.Y;
            var p = new Vector2(local.X, local.Z) * scale; // nose (-Z) is up on the scope
            clipped = p.Length() > radius;
            if (clipped) p = p.Normalized() * radius;
            return center + p;
        }

        int me = _combat?.IdOf(Ship) ?? -1;
        foreach (var contact in s.Sensors.Contacts)
        {
            var p = Plot(contact.Position, out float up, out bool clipped);
            bool hostile = _combat?.AreHostile(Ship, contact.Id) ?? true;
            var color = hostile ? Danger : Friendly;
            float stalk = Mathf.Clamp(-up * scale, -40f, 40f); // height above/below our plane
            c.DrawLine(p, p + new Vector2(0, stalk), new Color(color, 0.6f), 1f);
            if (clipped) c.DrawArc(p, 5f, 0f, Mathf.Tau, 12, color, 2f);
            else c.DrawCircle(p, 5f, color);
            if (s.Sensors.LockTargetId == contact.Id)
                c.DrawRect(new Rect2(p - new Vector2(10, 10), new Vector2(20, 20)), s.Sensors.LockStatus == LockStatus.Locked ? Warn : Dim, false, 2f);
        }

        if (_combat != null)
        {
            foreach (var m in _combat.Missiles)
            {
                var p = Plot(m.Position, out _, out _);
                var color = m.TargetId == me && m.DecoyId < 0 ? Danger : m.OwnerId == me ? Primary : Dim;
                c.DrawRect(new Rect2(p - new Vector2(3, 3), new Vector2(6, 6)), color);
            }
            foreach (var d in _combat.Decoys) c.DrawCircle(Plot(d.Position, out _, out _), 2.5f, Warn);
        }

        if (s.Sensors.LockedContact is { } locked && s.Sensors.LockStatus == LockStatus.Locked)
        {
            var rel = locked.Velocity - new System.Numerics.Vector3(Ship.LinearVelocity.X, Ship.LinearVelocity.Y, Ship.LinearVelocity.Z);
            var dir = System.Numerics.Vector3.Normalize(locked.Position - new System.Numerics.Vector3(t.Origin.X, t.Origin.Y, t.Origin.Z));
            float closing = -System.Numerics.Vector3.Dot(rel, dir);
            string health = _combat?.ShipById(locked.Id)?.State is { } ts ? $"SHD {ts.ShieldCharge:F0} HULL {ts.HullHealth * 100f:F0}%" : "";
            Text(c, new Vector2(16, size.Y - 16), $"LOCK {locked.Distance:F0} m  Vc {closing:F0}  {health}", Warn, 17);
        }
        else Text(c, new Vector2(16, size.Y - 16), $"{s.Sensors.Contacts.Count} CONTACT(S)", Dim, 17);
    }

    /// <summary>
    /// Top-down map of the system to true (linear) scale: orbits, bodies, stations, the ship and the selected destination,
    /// plus the destination list with distance and drive ETA. N/J in the seat change the pick and engage, as everywhere.
    /// </summary>
    void DrawNav(MfdCanvas c, Vector2 size)
    {
        if (Nav == null) return;
        var system = Nav.System.System;
        double time = Nav.System.TimeS;
        Text(c, new Vector2(16, 32), "NAV", Primary, 24);
        Text(c, new Vector2(80, 32), system.Name.ToUpperInvariant(), Dim);
        Text(c, new Vector2(200, 32), Ship.State.Mode.ToString().ToUpperInvariant(), Ship.State.Mode == Simulation.Ships.ShipMode.Nav ? Primary : Dim, 14);

        double extent = 0; // fit the widest orbit around the star (moons ride on their planets)
        foreach (var b in system.Bodies) if (b.Parent == Simulation.Universe.StarSystem.StarId) extent = Math.Max(extent, b.OrbitRadiusM);
        var here = Nav.Here;
        extent = Math.Max(extent, Math.Sqrt(here.X * here.X + here.Z * here.Z)) * 1.08;
        float radius = 150f;
        var center = new Vector2(170f, 215f);
        Vector2 Map(Simulation.Universe.UniversePosition p) => center + new Vector2((float)(p.X / extent), (float)(p.Z / extent)) * radius;

        c.DrawCircle(center, 4f, new Color(1f, 0.92f, 0.78f));
        foreach (var b in system.Bodies)
        {
            if (b.Parent == Simulation.Universe.StarSystem.StarId) c.DrawArc(center, (float)(b.OrbitRadiusM / extent) * radius, 0f, Mathf.Tau, 96, new Color(Dim, 0.25f), 1f);
            var p = Map(system.PositionOf(b.Id, time));
            c.DrawCircle(p, b.Kind == "moon" ? 2f : 3.5f, new Color(b.Color[0], b.Color[1], b.Color[2]));
            if (b.Kind != "moon") Text(c, p + new Vector2(6, -4), b.Name.ToUpperInvariant(), Dim, 13);
        }

        var aim = Map(Nav.AimPoint);
        var ship = Map(here);
        c.DrawLine(ship, aim, new Color(Warn, 0.7f), 1f);
        c.DrawArc(aim, 7f, 0f, Mathf.Tau, 16, Warn, 2f);
        c.DrawColoredPolygon(new[] { ship + new Vector2(0, -6), ship + new Vector2(5, 5), ship + new Vector2(-5, 5) }, Primary);

        // Destination list (the same list N steps through).
        float x = 336f, y = 62f;
        for (int i = 0; i < Nav.Destinations.Count && y < size.Y - 70; i++, y += 20f)
        {
            bool picked = i == Nav.Selected;
            string name = Nav.Destinations[i].Name.ToUpperInvariant();
            if (name.Length > 18) name = name[..18];
            if (picked) c.DrawRect(new Rect2(x - 6, y - 15, size.X - x, 19), new Color(Warn, 0.18f));
            Text(c, new Vector2(x, y), name, picked ? Warn : Dim, 14);
        }

        var drive = Ship.State.Drive;
        double distance = Nav.DistanceM;
        string state = drive?.State switch
        {
            Simulation.Ships.LongRangeDrive.DriveState.Spooling => $"SPOOL {drive.SpoolLeftS:F1} s",
            Simulation.Ships.LongRangeDrive.DriveState.Cruising => $"DRIVE {Distance(drive.SpeedMps)}/s",
            null => "NO DRIVE",
            _ when distance < drive.Definition.MinJumpM => "TOO CLOSE FOR DRIVE",
            _ when Ship.State.Mode != Simulation.Ships.ShipMode.Nav => "DRIVE NEEDS NAV MODE",
            _ => drive.Charged ? "READY  [J] ENGAGE" : $"CHARGING {drive.ChargeS / drive.Definition.SpoolS * 100:F0} %",
        };
        double eta = drive?.EtaSeconds(distance) ?? double.PositiveInfinity;
        string etaText = double.IsInfinity(eta) ? "--" : eta >= 3600 ? $"{eta / 3600:F1} h" : eta >= 60 ? $"{(int)eta / 60}:{(int)eta % 60:00} min" : $"{eta:F0} s";
        Text(c, new Vector2(16, size.Y - 22), $"{Nav.Target.Name.ToUpperInvariant()}  {Distance(distance)}  ETA {etaText}", Warn, 17);
        Text(c, new Vector2(336, 32), state, drive?.State is Simulation.Ships.LongRangeDrive.DriveState.Idle ? Dim : Warn, 14);
    }

    /// <summary>Power distribution: the tiers in the order the bus serves them, what each asks for and gets (TD-068).</summary>
    void DrawPower(MfdCanvas c, Vector2 size)
    {
        var s = Ship.State;
        Text(c, new Vector2(16, 32), "PWR", Primary, 24);
        Text(c, new Vector2(90, 32), s.PowerMode?.ToString().ToUpperInvariant() ?? "CUSTOM", s.PowerMode == null ? Warn : Primary);
        Text(c, new Vector2(250, 32), $"REACTOR {s.Power.Supply / 1e6f:F2} MW", Dim, 17);
        float y = 84f;
        for (int i = 0; i < s.PowerOrder.Length; i++, y += 62f)
        {
            var tier = s.PowerOrder[i];
            float demand = s.Power.TierDemand(tier), sat = s.Power.TierSatisfaction(tier);
            var color = sat < 0.999f ? (sat < 0.5f ? Danger : Warn) : Primary;
            string name = tier switch
            {
                Simulation.Ships.PowerTier.Essential => "ESSENTIAL",
                Simulation.Ships.PowerTier.Propulsion => "[4] ENGINES",
                Simulation.Ships.PowerTier.Shields => "[5] SHIELDS",
                _ => "[6] SENSORS + WEAPONS",
            };
            Text(c, new Vector2(16, y), $"{i + 1}", Dim, 24);
            Text(c, new Vector2(50, y), name, tier == Simulation.Ships.PowerTier.Essential ? Dim : Primary);
            Text(c, new Vector2(size.X - 130, y), $"{demand / 1e6f:F2} MW", color, 17);
            var bar = new Rect2(50, y + 10, size.X - 70, 12);
            c.DrawRect(bar, new Color(color, 0.15f));
            c.DrawRect(new Rect2(bar.Position, new Vector2(bar.Size.X * Mathf.Clamp(sat, 0f, 1f), bar.Size.Y)), color);
        }
        Text(c, new Vector2(16, size.Y - 44), "SERVED TOP DOWN UNTIL SUPPLY RUNS OUT", Dim, 14);
        Text(c, new Vector2(16, size.Y - 20), "[1] BALANCED [2] SHIELDS [3] WEAPONS  [4-6] FIRST", Dim, 14);
    }

    static string Distance(double m) => m switch
    {
        < 10_000 => $"{m:F0} m",
        < 1e7 => $"{m / 1000:F0} km",
        < 1.5e10 => $"{m / 1e6:F0} Mm",
        _ => $"{m / 1.495978707e11:F2} AU",
    };
}
