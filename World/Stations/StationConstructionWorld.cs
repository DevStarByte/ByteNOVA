using System;
using System.Collections.Generic;
using System.Linq;
using ByteNOVA.Gameplay.Interaction;
using ByteNOVA.Gameplay.Ships;
using ByteNOVA.Simulation.Stations;
using ByteNOVA.Simulation.Universe;
using ByteNOVA.World.Economy;
using ByteNOVA.World.Universe;
using Godot;

namespace ByteNOVA.World.Stations;

/// <summary>
/// Player station construction in the world (TD-100). Loads the module data, runs the engine-free
/// <see cref="StationProgram"/> on game time, puts the site on its real orbit around the chosen body (TD-046/049,
/// an <see cref="OrbitalAnchor"/>), gives the site its own market in the economy (TD-076), and when the core is built
/// turns it into a walkable station: a ship-grid interior, a docking pad, a gantry and a terminal on its own screen.
/// Controls: the construction page at a station terminal (buy kit, pick orbit, install modules) and P in the cockpit
/// (place the core on the chosen orbit, deliver metal and electronics to your station within 10 km).
/// </summary>
public partial class StationConstructionWorld : Node
{
    public const string Group = "station_build";
    /// <summary>How close the ship must be to the site to hand over materials from the hold, m.</summary>
    public const float DeliverRangeM = 10_000f;
    public const string DataDirectory = "res://Data/StationModules";

    [Export] public EconomyWorld Economy { get; set; } = null!;
    [Export] public StarSystemView System { get; set; } = null!;
    [Export] public WorldOrigin Origin { get; set; } = null!;

    public StationModuleCatalog Catalog { get; private set; } = null!;
    public StationProgram Program { get; private set; } = null!;

    readonly Dictionary<string, OrbitalAnchor> _anchors = new();
    readonly Dictionary<string, AnimatableBody3D> _bodies = new();
    readonly Dictionary<string, TradeTerminal> _terminals = new();

    readonly StandardMaterial3D _beaconMat = new()
    {
        AlbedoColor = new Color(1f, 0.62f, 0.16f), EmissionEnabled = true, Emission = new Color(1f, 0.48f, 0.1f), EmissionEnergyMultiplier = 2f,
    };
    readonly StandardMaterial3D _hullMat = new() { AlbedoColor = new Color(0.26f, 0.29f, 0.33f), Metallic = 0.65f, Roughness = 0.5f };
    readonly StandardMaterial3D _floorMat = new() { AlbedoColor = new Color(0.17f, 0.19f, 0.22f), Metallic = 0.75f, Roughness = 0.42f };
    readonly StandardMaterial3D _softMat = new() { AlbedoColor = new Color(0.3f, 0.42f, 0.52f), Roughness = 0.95f };

    public override void _EnterTree() => AddToGroup(Group);

    public override void _Ready()
    {
        Catalog = new StationModuleCatalog();
        using var dir = DirAccess.Open(DataDirectory);
        if (dir == null) throw new InvalidOperationException($"Station module data not found at {DataDirectory}");
        var files = dir.GetFiles();
        Array.Sort(files, StringComparer.Ordinal);
        foreach (var file in files)
        {
            if (!file.EndsWith(".json", StringComparison.OrdinalIgnoreCase)) continue;
            using var stream = FileAccess.Open($"{DataDirectory}/{file}", FileAccess.ModeFlags.Read);
            Catalog.AddJson(stream.GetAsText(), file);
        }
        if (!Catalog.Has("core")) throw new InvalidOperationException("Station module data has no core module");
        Program = new StationProgram();
    }

    public override void _PhysicsProcess(double delta) => Advance(delta);

    /// <summary>Runs construction for <paramref name="dt"/> game seconds (the physics tick in play; diagnostics in checks).</summary>
    public void Advance(double dt)
    {
        if (Program == null || Catalog == null || Catalog.Count == 0) return;
        foreach (var site in Program.Sites) EnsureAnchor(site);
        var finished = new List<(StationSite Site, string ModuleId)>();
        Program.Tick(Economy.Data, Catalog, Economy.Markets, dt, finished);
        foreach (var (site, moduleId) in finished)
        {
            RefreshMarket(site);
            OnModuleBuilt(site, moduleId);
        }
    }

    // Controls (terminal and cockpit)

    /// <summary>Terminal: buy one construction kit for a module with the player's credits.</summary>
    public bool BuyKit(string moduleId, out string message)
    {
        if (Program == null || Catalog == null || Catalog.Count == 0) { message = "Construction data is not loaded."; return false; }
        if (Catalog.Find(moduleId) is not { } def) { message = "Unknown module."; return false; }
        if (!Program.BuyKit(moduleId, Catalog, Economy.Account))
        {
            message = $"A {def.Name.ToLowerInvariant()} kit costs {def.KitPrice:N0} cr (you have {Economy.Account.Credits:N0}).";
            return false;
        }
        message = $"Bought a {def.Name.ToLowerInvariant()} construction kit for {def.KitPrice:N0} cr.";
        if (moduleId == "core" && Program.HasPlan && !Program.HasStation)
            message += " Fly to the chosen orbit and press P in the cockpit to place it.";
        return true;
    }

    /// <summary>Terminal: pick the next orbit preset around a system body (TD-046/049).</summary>
    public bool CycleOrbit(int step)
    {
        var presets = StationProgram.OrbitPresets(System.System);
        if (presets.Count == 0) return false;
        int current = presets.ToList().FindIndex(p => p.BodyId == Program.PlannedBodyId && Math.Abs(p.AltitudeM - Program.PlannedAltitudeM) < 1);
        if (current < 0) current = step >= 0 ? -1 : 0;
        int next = ((current + step) % presets.Count + presets.Count) % presets.Count;
        return Program.ChooseOrbit(System.System, presets[next].BodyId, presets[next].AltitudeM, out _);
    }

    public string OrbitDescription
    {
        get
        {
            if (!Program.HasPlan || Program.PlannedBodyId is not { } id) return "not chosen";
            string body = System.System.Bodies.FirstOrDefault(b => b.Id == id)?.Name ?? id;
            return $"{body} {Program.PlannedAltitudeM / 1000:0} km";
        }
    }

    /// <summary>Terminal at the station itself: buys a kit if needed and orders the selected module there.</summary>
    public bool InstallModule(string marketId, string moduleId, out string message)
    {
        var site = Program.SiteByMarket(marketId);
        if (site == null)
        {
            message = "Only your station's own terminal can install modules. Place a core kit from the cockpit on your chosen orbit (P).";
            return false;
        }
        return Program.BuyAndPlace(site, moduleId, Economy.Account, Catalog, out message);
    }

    /// <summary>
    /// The cockpit key P: with no station yet, places the core kit on the chosen orbit when the ship is on that orbit;
    /// with a station, hands all metal and electronics in the hold over to the station when within
    /// <see cref="DeliverRangeM"/>.
    /// </summary>
    public void CockpitAction(ShipController ship)
    {
        if (Program == null || Catalog == null || Catalog.Count == 0 || ship == null) return;
        if (!Program.HasStation)
        {
            var here = Origin.UniverseOf(ship);
            if (Program.PlaceCore(System.System, System.TimeS, here, out var error) is { } site)
            {
                EnsureAnchor(site);
                GD.Print($"[station] {site.Name} core placed in orbit around {site.BodyId} at {site.OrbitRadiusM / 1000:0} km");
            }
            else GD.Print($"[station] {error}");
            return;
        }
        var existing = Program.Sites[0];
        var stationAt = existing.OrbitPosition(System.System, System.TimeS);
        var shipAt = Origin.UniverseOf(ship);
        if ((shipAt - stationAt).Length() > DeliverRangeM)
        {
            GD.Print("[station] fly within 10 km of your station to deliver materials");
            return;
        }
        if (Economy.Market(existing.MarketId) is not { } market) return;
        var (metal, electronics) = Program.DeliverAllFromHold(existing, market, ship.State.Cargo, Economy.Data);
        if (metal + electronics <= 0) GD.Print("[station] no metal or electronics in the hold to deliver");
        else GD.Print($"[station] delivered {metal:0.##} t metal and {electronics:0.##} t electronics to {existing.Name}");
    }

    // World nodes

    void EnsureAnchor(StationSite site, bool resetMarket = false)
    {
        if (!_anchors.TryGetValue(site.Id, out var anchor))
        {
            anchor = new OrbitalAnchor
            {
                Name = site.Id, System = System, Body = site.BodyId,
                OffsetM = new Vector3((float)(site.OrbitRadiusM * Math.Cos(site.PhaseRad)), 0f, (float)(site.OrbitRadiusM * Math.Sin(site.PhaseRad))),
                DisplayName = site.Name, MarketId = site.MarketId,
            };
            anchor.AddChild(new MeshInstance3D { Name = "Beacon", Mesh = new BoxMesh { Size = new Vector3(2f, 2f, 2f) }, MaterialOverride = _beaconMat });
            GetParent().AddChild(anchor);
            _anchors[site.Id] = anchor;
        }
        if (resetMarket || Economy.Market(site.MarketId) == null)
            Economy.RegisterMarket(Program.BuildMarketDefinition(site, Catalog), resetMarket ? null : Economy.Market(site.MarketId));
    }

    void RefreshMarket(StationSite site)
    {
        var previous = Economy.Market(site.MarketId);
        Economy.RegisterMarket(Program.BuildMarketDefinition(site, Catalog), previous);
    }

    void OnModuleBuilt(StationSite site, string moduleId)
    {
        if (!_anchors.TryGetValue(site.Id, out var anchor)) return;
        if (moduleId == "core")
        {
            if (_bodies.ContainsKey(site.Id)) return;
            BuildStationBody(anchor, site);
            anchor.GetNodeOrNull<Node3D>("Beacon")?.QueueFree();
            return;
        }
        if (_bodies.TryGetValue(site.Id, out var body)) AddExteriorPiece(body, site, moduleId);
    }

    /// <summary>Turns a finished core into a walkable station: hull, room, pad, gantry and terminal on the same anchor.</summary>
    void BuildStationBody(OrbitalAnchor anchor, StationSite site)
    {
        var body = new MeshColliders { Name = "Station" };
        var hull = new ShipInterior { Name = "Hull", DeckGravity = 9.81f };
        body.AddChild(hull);

        void Box(Node3D parent, string name, Vector3 min, Vector3 max, Material material)
        {
            parent.AddChild(new MeshInstance3D
            {
                Name = name, Mesh = new BoxMesh { Size = max - min }, MaterialOverride = material, Position = (min + max) / 2f,
            });
        }

        // Hangar: x -12..12, y 0..8, z -20..0, open toward +Z; inner room behind it x -6..6, y 0..4, z -32..-20.
        Box(hull, "HangarFloor", new Vector3(-12f, -0.5f, -20f), new Vector3(12f, 0f, 0f), _floorMat);
        Box(hull, "HangarCeiling", new Vector3(-12f, 8f, -20f), new Vector3(12f, 8.4f, 0f), _hullMat);
        Box(hull, "HangarWallL", new Vector3(-12.4f, 0f, -20f), new Vector3(-12f, 8f, 0f), _hullMat);
        Box(hull, "HangarWallR", new Vector3(12f, 0f, -20f), new Vector3(12.4f, 8f, 0f), _hullMat);
        // Back wall with a 3 m doorway to the room.
        Box(hull, "HangarBackL", new Vector3(-12f, 0f, -20.4f), new Vector3(-1.5f, 8f, -20f), _hullMat);
        Box(hull, "HangarBackR", new Vector3(1.5f, 0f, -20.4f), new Vector3(12f, 8f, -20f), _hullMat);
        Box(hull, "HangarBackLintel", new Vector3(-1.5f, 3f, -20.4f), new Vector3(1.5f, 8f, -20f), _hullMat);
        Box(hull, "RoomFloor", new Vector3(-6f, -0.5f, -32f), new Vector3(6f, 0f, -20f), _floorMat);
        Box(hull, "RoomCeiling", new Vector3(-6f, 4f, -32f), new Vector3(6f, 4.4f, -20f), _hullMat);
        Box(hull, "RoomWallL", new Vector3(-6.4f, 0f, -32f), new Vector3(-6f, 4f, -20f), _hullMat);
        Box(hull, "RoomWallR", new Vector3(6f, 0f, -32f), new Vector3(6.4f, 4f, -20f), _hullMat);
        Box(hull, "RoomWallS", new Vector3(-6f, 0f, -32.4f), new Vector3(6f, 4f, -32f), _hullMat);
        Box(hull, "Console", new Vector3(-1f, 0f, -31.4f), new Vector3(1f, 1f, -30.6f), _softMat);

        body.AddChild(new OmniLight3D { Name = "HangarLight", Position = new Vector3(0f, 7f, -10f), LightEnergy = 3f, OmniRange = 30f });
        body.AddChild(new OmniLight3D { Name = "RoomLight", Position = new Vector3(0f, 3.4f, -26f), LightEnergy = 1.6f, OmniRange = 14f });

        var port = new DockingPort
        {
            Name = "DockingPort", StationGrid = hull, DeckStand = new Vector3(5f, 0f, -10f),
            Position = new Vector3(0f, 1.66f, -10f), RotationDegrees = new Vector3(0f, 180f, 0f),
        };
        body.AddChild(port);
        body.AddChild(new BoardingGantry { Name = "Gantry", Port = port, Position = new Vector3(4.5f, 1.2f, -10f) });
        var terminal = new TradeTerminal
        {
            Name = "TradeTerminal", Port = port, Desk = TradeTerminal.DeskKind.All, Position = new Vector3(0f, 1.45f, -30.5f),
            RotationDegrees = Vector3.Zero, SizeM = new Vector2(0.8f, 0.5f),
        };
        body.AddChild(terminal);
        body.AddChild(new Label3D
        {
            Name = "Sign", Text = site.Name.ToUpperInvariant(), Position = new Vector3(0f, 3.1f, -31.8f), PixelSize = 0.005f, FontSize = 48,
            OutlineSize = 0, Modulate = new Color(0.55f, 0.9f, 1f),
        });

        anchor.AddChild(body);
        _bodies[site.Id] = body;
        _terminals[site.Id] = terminal;
    }

    void AddExteriorPiece(Node3D body, StationSite site, string moduleId)
    {
        string name = $"Module_{moduleId}";
        if (body.GetNodeOrNull<Node3D>(name) != null) return;
        var (size, pos, color) = moduleId switch
        {
            "habitat" => (new Vector3(14f, 4f, 10f), new Vector3(0f, 10f, -10f), new Color(0.38f, 0.45f, 0.5f)),
            "docking_ring" => (new Vector3(30f, 1.2f, 4f), new Vector3(0f, 4f, -19f), new Color(0.35f, 0.37f, 0.4f)),
            "storage" => (new Vector3(8f, 6f, 8f), new Vector3(16f, 3f, -10f), new Color(0.45f, 0.38f, 0.28f)),
            "solar_radiator" => (new Vector3(20f, 0.3f, 6f), new Vector3(0f, 14f, -26f), new Color(0.12f, 0.2f, 0.45f)),
            "smelter" => (new Vector3(8f, 7f, 8f), new Vector3(-16f, 3.5f, -10f), new Color(0.5f, 0.3f, 0.2f)),
            _ => (new Vector3(2f, 2f, 2f), Vector3.Zero, new Color(0.5f, 0.5f, 0.5f)),
        };
        body.AddChild(new MeshInstance3D
        {
            Name = name, Mesh = new BoxMesh { Size = size }, Position = pos,
            MaterialOverride = new StandardMaterial3D { AlbedoColor = color, Metallic = 0.5f, Roughness = 0.6f },
        });
    }

    // Saves

    public StationProgramSave? Capture() => Program?.Capture();

    /// <summary>
    /// Before the economy is restored: puts saved sites on their anchors and registers their markets (so saved stock
    /// fills them). Built modules and the station interior are rebuilt here too.
    /// </summary>
    public void PrepareLoad(StationProgramSave? save)
    {
        ClearSites();
        Program.Restore(save, Catalog);
        foreach (var site in Program.Sites)
        {
            EnsureAnchor(site, resetMarket: true);
            if (_anchors.TryGetValue(site.Id, out var anchor) && site.CoreBuilt)
            {
                BuildStationBody(anchor, site);
                anchor.GetNodeOrNull<Node3D>("Beacon")?.QueueFree();
            }
            if (_bodies.TryGetValue(site.Id, out var body))
                foreach (var m in site.Modules.Where(m => m.Phase == StationBuildPhase.Built && m.ModuleId != "core"))
                    AddExteriorPiece(body, site, m.ModuleId);
        }
    }

    void ClearSites()
    {
        foreach (var anchor in _anchors.Values)
            if (IsInstanceValid(anchor)) anchor.QueueFree();
        _anchors.Clear();
        _bodies.Clear();
        _terminals.Clear();
    }

    public StationSite? SiteByMarket(string marketId) => Program?.SiteByMarket(marketId);
    public OrbitalAnchor? AnchorOf(string siteId) => _anchors.GetValueOrDefault(siteId);
    public TradeTerminal? TerminalOf(string siteId) => _terminals.GetValueOrDefault(siteId);
    public AnimatableBody3D? BodyOf(string siteId) => _bodies.GetValueOrDefault(siteId);
}
