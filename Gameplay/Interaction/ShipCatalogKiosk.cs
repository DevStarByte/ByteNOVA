using System;
using System.Collections.Generic;
using System.Linq;
using ByteNOVA.Gameplay.Player;
using ByteNOVA.Simulation.Economy;
using ByteNOVA.Simulation.Ships;
using Godot;

namespace ByteNOVA.Gameplay.Interaction;

/// <summary>
/// A read-only ship catalog screen: browse every hull in Data/Ships with its stats, like a store page without a purchase.
/// Look at it and press interact to step to the next ship. Discovery only: nothing is bought here.
/// </summary>
public partial class ShipCatalogKiosk : Interactable
{
    [Export] public float HoldSeconds { get; set; } = 0f;
    [Export] public Vector2 ScreenM { get; set; } = new(1.0f, 0.7f);

    readonly List<ShipDefinition> _defs = new();
    readonly Dictionary<string, System.Text.Json.JsonElement> _comp = new();
    int _index;
    SubViewport _viewport = null!;
    readonly Font _font = new SystemFont { FontNames = new[] { "JetBrains Mono", "DejaVu Sans Mono", "Liberation Mono", "monospace" } };

    World.Economy.EconomyWorld? Economy => GetTree().GetFirstNodeInGroup(World.Economy.EconomyWorld.Group) as World.Economy.EconomyWorld;

    public override void _Ready()
    {
        // Load ship definitions from res://Data/Ships.
        try
        {
            using var dir = DirAccess.Open("res://Data/Ships");
            if (dir != null)
            {
                dir.ListDirBegin();
                string name;
                while ((name = dir.GetNext()) != "")
                {
                    if (dir.CurrentIsDir() || !name.EndsWith(".json", StringComparison.OrdinalIgnoreCase)) continue;
                    using var f = FileAccess.Open("res://Data/Ships/" + name, FileAccess.ModeFlags.Read);
                    if (f == null) continue;
                    try { _defs.Add(ShipDefinition.FromJson(f.GetAsText(), name)); } catch { }
                }
                dir.ListDirEnd();
            }
        }
        catch { }
        _defs.Sort((a, b) => string.Compare(a.Manufacturer, b.Manufacturer, StringComparison.Ordinal) != 0
            ? string.Compare(a.Manufacturer, b.Manufacturer, StringComparison.Ordinal)
            : string.Compare(a.Model, b.Model, StringComparison.Ordinal));

        // Load component names.
        try
        {
            using var cdir = DirAccess.Open("res://Data/Components");
            if (cdir != null)
            {
                cdir.ListDirBegin();
                string cname;
                while ((cname = cdir.GetNext()) != "")
                {
                    if (cdir.CurrentIsDir() || !cname.EndsWith(".json", StringComparison.OrdinalIgnoreCase)) continue;
                    using var cf = FileAccess.Open("res://Data/Components/" + cname, FileAccess.ModeFlags.Read);
                    if (cf == null) continue;
                    var arr = System.Text.Json.JsonSerializer.Deserialize<List<System.Text.Json.JsonElement>>(cf.GetAsText());
                    if (arr == null) continue;
                    foreach (var el in arr)
                    {
                        if (el.TryGetProperty("id", out var idEl))
                            _comp[idEl.GetString() ?? ""] = el;
                    }
                }
                cdir.ListDirEnd();
            }
        }
        catch { }

        _viewport = new SubViewport { Size = new Vector2I(640, 480), Disable3D = true, RenderTargetUpdateMode = SubViewport.UpdateMode.Once };
        _viewport.AddChild(new Presentation.Cockpit.MfdCanvas { Size = new Vector2(640, 480), Paint = Paint });
        AddChild(_viewport);
        AddChild(new MeshInstance3D
        {
            Mesh = new QuadMesh { Size = ScreenM },
            MaterialOverride = new StandardMaterial3D { AlbedoTexture = _viewport.GetTexture(), ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded },
        });
        AddChild(new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(ScreenM.X + 0.08f, ScreenM.Y + 0.08f, 0.06f) }, Position = new Vector3(0f, 0f, -0.04f),
            MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.15f, 0.16f, 0.17f), Metallic = 0.6f, Roughness = 0.5f },
        });
        Prompt = "Ship catalog: press to browse ships";
    }

    public override void _Process(double delta)
    {
        if (_defs.Count == 0) return;
        Prompt = $"Ship catalog: {_defs[_index].Model} ({_index + 1}/{_defs.Count}) - press to next";
        if (GetViewport().GetCamera3D() is { } camera && camera.GlobalPosition.DistanceTo(GlobalPosition) < 25f)
        {
            _viewport.GetChild<Control>(0).QueueRedraw();
            _viewport.RenderTargetUpdateMode = SubViewport.UpdateMode.Once;
        }
    }

    public override void Interact(PlayerCharacter player)
    {
        if (_defs.Count == 0) return;
        _index = (_index + 1) % _defs.Count;
    }

    void Paint(Presentation.Cockpit.MfdCanvas c)
    {
        var bg = new Color(0.01f, 0.03f, 0.05f);
        var fg = new Color(0.55f, 0.9f, 1f);
        var dim = new Color(0.55f, 0.9f, 1f, 0.4f);
        var warn = new Color(1f, 0.68f, 0.25f);
        c.DrawRect(new Rect2(Vector2.Zero, c.Size), bg);
        int row = 0;
        void Line(string text, Color color, int size = 18) { c.DrawString(_font, new Vector2(20, 30 + row * 26), text, HorizontalAlignment.Left, -1, size, color); row++; }
        if (_defs.Count == 0) { Line("NO SHIPS LOADED", dim); return; }
        var s = _defs[_index];
        Line($"SHIP CATALOG  ({_index + 1}/{_defs.Count})", fg, 22);
        Line(s.Manufacturer.ToUpperInvariant(), dim, 16);
        Line(s.Model.ToUpperInvariant(), fg, 24);
        Line($"{s.Classification}  ·  ID {s.Id}", dim, 16);
        Line($"SIZE   {s.Hull.Width:F1} x {s.Hull.Height:F1} x {s.Hull.Length:F1} m", dim);
        Line($"MASS   {s.Hull.StructureMassKg:N0} kg      HULL {s.Hull.Integrity:N0}", dim);
        Line($"PROPELLANT {s.PropellantCapacityKg:N0} kg   MAX SPEED {s.Assist.MaxForwardSpeed:F0} m/s", dim);
        Line($"CABIN  {s.Cabin?.VolumeM3 ?? 0:F1} m3   ZONES {s.Cabin?.Zones?.Count ?? 1}", dim);
        Line($"INTERIOR G {s.InteriorGravity:F2}   SIGNATURE {s.Hull.Signature:F2}", dim);
        Line($"CONVERGENCE {s.WeaponConvergenceM:F0} m", dim);
        Line("", dim);
        Line("WEAPONS / FITTINGS", fg, 18);
        foreach (var w in WeaponNames(s))
            Line("  " + w, dim, 16);
        Line("", dim);
        Line($"CARGO  {string.Join(", ", CargoNames(s))}", dim, 16);
        Line($"ENGINES {string.Join(", ", EngineNames(s))}", dim, 16);
        Line($"REACTOR {string.Join(", ", ReactorNames(s))}", dim, 16);
        Line($"SHIELD  {ShieldName(s) ?? "—"}", dim, 16);
        Line($"MINING  {(HasType(s, "mining_laser") ? "yes" : "no")}   TURRET {(HasType(s, "turret") ? "yes" : "no")}", dim, 16);
        Line("", dim);
        var o = Economy?.Data?.Shipyard?.FirstOrDefault(x => x.Ship == s.Id);
        if (o != null)
            Line($"YARD PRICE  {o.Price:N0} cr", warn, 18);
        else
            Line("NOT SOLD AT THE YARD", dim, 16);
        Line("", dim);
        Line("PRESS INTERACT (F) FOR NEXT SHIP", dim, 14);
    }

    IEnumerable<string> WeaponNames(ShipDefinition s)
    {
        var outList = new List<string>();
        foreach (var m in s.Components)
        {
            var c = Comp(m.Component);
            if (c != null && c.Value.TryGetProperty("type", out var t) && t.GetString() == "weapon")
            {
                if (c.Value.TryGetProperty("name", out var n)) outList.Add(n.GetString() ?? m.Component);
            }
            if (c != null && c.Value.TryGetProperty("type", out var t2) && t2.GetString() == "mining_laser")
                if (c.Value.TryGetProperty("name", out var n2)) outList.Add(n2.GetString() + " (mining)");
            if (c != null && c.Value.TryGetProperty("type", out var t3) && t3.GetString() == "missile_rack")
                if (c.Value.TryGetProperty("name", out var n3)) outList.Add(n3.GetString() ?? m.Component);
        }
        // turret
        string? turret = null, turretWeapon = null;
        foreach (var m in s.Components)
        {
            var c = Comp(m.Component);
            if (c != null && c.Value.TryGetProperty("type", out var t) && t.GetString() == "turret")
                if (c.Value.TryGetProperty("name", out var n)) turret = n.GetString();
        }
        foreach (var m in s.Components)
        {
            if (m.Hardpoint != null && m.Hardpoint.Contains("turret"))
            {
                var c = Comp(m.Component);
                if (c != null && c.Value.TryGetProperty("type", out var t) && t.GetString() == "weapon")
                    if (c.Value.TryGetProperty("name", out var n)) turretWeapon = n.GetString();
            }
        }
        if (turret != null)
            outList.Add(turretWeapon != null ? $"{turret} with {turretWeapon}" : turret);
        if (s.Components.Any(m => Comp(m.Component) is { } cc && cc.TryGetProperty("type", out var tt) && tt.GetString() == "countermeasure"))
            outList.Add("Decoy dispenser");
        if (outList.Count == 0) outList.Add("(none)");
        return outList;
    }

    IEnumerable<string> CargoNames(ShipDefinition s) =>
        s.Components.Select(m => Comp(m.Component)).Where(c => c != null && c.Value.TryGetProperty("type", out var t) && t.GetString() == "cargo")
            .Select(c => c!.Value.TryGetProperty("name", out var n) ? (n.GetString() ?? "") : "").Where(x => x.Length > 0).Distinct();

    IEnumerable<string> EngineNames(ShipDefinition s) =>
        s.Components.Select(m => Comp(m.Component)).Where(c => c != null && c.Value.TryGetProperty("type", out var t) && t.GetString() == "engine")
            .Select(c => c!.Value.TryGetProperty("name", out var n) ? (n.GetString() ?? "") : "").Where(x => x.Length > 0).Distinct();

    IEnumerable<string> ReactorNames(ShipDefinition s) =>
        s.Components.Select(m => Comp(m.Component)).Where(c => c != null && c.Value.TryGetProperty("type", out var t) && t.GetString() == "reactor")
            .Select(c => c!.Value.TryGetProperty("name", out var n) ? (n.GetString() ?? "") : "").Where(x => x.Length > 0).Distinct();

    string? ShieldName(ShipDefinition s)
    {
        foreach (var m in s.Components)
        {
            var c = Comp(m.Component);
            if (c != null && c.Value.TryGetProperty("type", out var t) && t.GetString() == "shield")
                if (c.Value.TryGetProperty("name", out var n)) return n.GetString();
        }
        return null;
    }

    bool HasType(ShipDefinition s, string type) =>
        s.Components.Any(m => Comp(m.Component) is { } c && c.TryGetProperty("type", out var t) && t.GetString() == type);

    System.Text.Json.JsonElement? Comp(string id)
    {
        if (_comp.TryGetValue(id, out var el)) return el;
        return null;
    }
}
