using System;
using ByteNOVA.Gameplay.Ships;
using Godot;

namespace ByteNOVA.World.Planets;

/// <summary>
/// Builds the geometry of a planet landing site around its docking pad: the ground, the pad, a small open-fronted
/// trade shelter with a sign, landing beacons, and the site's theme props (mining camp: smelter, ore rocks,
/// headframe; colony: habitat domes, greenhouse rows, pond, mast; ice works: ice spires, fuel tanks, drilling rig).
/// Everything is grid-local under the site's Hull, so it is solid to walk on. Coordinates: pad centre at (0,0,0),
/// shelter at the back (-Z), ground top at y = 0.
/// </summary>
public partial class PlanetSurfaceBuilder : Node3D
{
    string _theme = "mining";
    string _title = "LANDING SITE";
    string _detail = "";
    Material _ground = null!, _structure = null!, _accent = null!, _dark = null!, _glass = null!, _glow = null!, _rock = null!;
    RandomNumberGenerator _rng = new();
    Node3D _root = null!;
    Node _owner = null!;
    bool _built;

    public override void _Ready()
    {
        _root = GetParent<Node3D>(); // the Hull grid
        _owner = _root.Owner ?? _root;
        for (var n = GetParent(); n != null; n = n.GetParent())
            if (n is PlanetSite site) { _theme = site.Theme; _title = site.SiteTitle; _detail = site.SiteDetail; break; }
        _rng.Seed = (ulong)(_title.GetHashCode() & 0x7fffffff) + 7;
        SetPalette();
        // Defer the geometry so the anchor can finish its first place pass first.
        _built = false;
    }

    public override void _PhysicsProcess(double delta)
    {
        if (!_built)
        {
            _built = true;
            BuildCommon();
            switch (_theme)
            {
                case "colony": BuildColony(); break;
                case "ice": BuildIce(); break;
                default: BuildMining(); break;
            }
        }
    }

    void SetPalette()
    {
        (Color ground, Color structure, Color accent, Color rock) = _theme switch
        {
            "colony" => (new Color(0.27f, 0.4f, 0.29f), new Color(0.72f, 0.74f, 0.73f), new Color(0.35f, 0.72f, 1f), new Color(0.3f, 0.34f, 0.3f)),
            "ice" => (new Color(0.55f, 0.67f, 0.76f), new Color(0.8f, 0.85f, 0.89f), new Color(0.4f, 0.88f, 1f), new Color(0.45f, 0.62f, 0.72f)),
            _ => (new Color(0.36f, 0.26f, 0.19f), new Color(0.48f, 0.38f, 0.29f), new Color(0.95f, 0.62f, 0.18f), new Color(0.24f, 0.2f, 0.18f)),
        };
        _ground = Mat(ground, 1f);
        _structure = Mat(structure, 0.7f, 0.2f);
        _accent = Mat(accent, 0.6f, 0.3f, 0.15f);
        _dark = Mat(new Color(0.16f, 0.17f, 0.19f), 0.8f);
        _rock = Mat(rock, 1f);
        _glass = _theme == "colony" ? Mat(new Color(0.35f, 0.78f, 0.4f), 0.3f, 0f, 0f, 0.55f)
               : _theme == "ice" ? Mat(new Color(0.6f, 0.85f, 0.98f), 0.15f, 0f, 0.05f, 0.55f)
               : Mat(new Color(0.3f, 0.8f, 1f), 0.3f, 0f, 0.1f, 0.4f);
        _glow = Mat(accent, 0.4f, 0f, 1.6f);
    }

    void BuildCommon()
    {
        // Ground slab (top at y = 0) and the landing pad marking.
        Box("Ground", new Vector3(-34f, -1.2f, -34f), new Vector3(34f, 0f, 34f), _ground, collider: true);
        Box("Pad", new Vector3(-9f, 0f, -9f), new Vector3(9f, 0.05f, 9f), _dark, collider: false);
        Box("PadStripeA", new Vector3(-8f, 0.05f, -0.4f), new Vector3(8f, 0.08f, 0.4f), _accent, collider: false);
        Box("PadStripeB", new Vector3(-0.4f, 0.05f, -8f), new Vector3(0.4f, 0.08f, 8f), _accent, collider: false);

        // Open-fronted shelter behind the pad: back wall, side walls, roof.
        Box("ShelterBack", new Vector3(-9f, 0f, -20f), new Vector3(9f, 5f, -19.5f), _structure);
        Box("ShelterLeft", new Vector3(-9f, 0f, -20f), new Vector3(-8.5f, 5f, -14f), _structure);
        Box("ShelterRight", new Vector3(8.5f, 0f, -20f), new Vector3(9f, 5f, -14f), _structure);
        Box("ShelterRoof", new Vector3(-9.4f, 5f, -20.4f), new Vector3(9.4f, 5.4f, -13.6f), _structure);
        Box("Counter", new Vector3(-2.2f, 0f, -17.5f), new Vector3(2.2f, 1.05f, -16.9f), _structure);
        Light(new Vector3(0f, 4.4f, -16.5f), 1.8f, 16f, new Color(1f, 0.94f, 0.85f));

        AddLabel(_title, new Vector3(0f, 3.75f, -13.5f), 64, WorldScreen.Bright);
        if (_detail != "") AddLabel(_detail, new Vector3(0f, 2.95f, -13.5f), 32, WorldScreen.Dim);

        // Four landing beacons at the pad corners.
        foreach (var (x, z) in new[] { (-10.5f, -10.5f), (10.5f, -10.5f), (-10.5f, 10.5f), (10.5f, 10.5f) })
        {
            Cyl("BeaconPost", new Vector3(x, 0f, z), 0.12f, 0.12f, 2.2f, _dark);
            Sphere("BeaconLamp", new Vector3(x, 2.4f, z), 0.22f, _glow);
            Light(new Vector3(x, 2.8f, z), 1.2f, 14f, _theme == "mining" ? new Color(1f, 0.72f, 0.35f) : new Color(0.6f, 0.9f, 1f));
        }
    }

    // ---- Mining camp (Ores): smelter, ore rocks, headframe, stockpiles --------------------------------
    void BuildMining()
    {
        // Smelter with a glowing throat.
        Cyl("SmelterStack", new Vector3(-13f, 0f, -8f), 2.2f, 2.6f, 7f, _structure);
        Cyl("SmelterThroat", new Vector3(-13f, 3.1f, -8f), 2.25f, 2.25f, 0.45f, _glow);
        Cyl("SmelterChimney", new Vector3(-13f, 8.6f, -8f), 0.7f, 0.9f, 4.5f, _dark);
        Light(new Vector3(-13f, 3.6f, -6.8f), 1.6f, 12f, new Color(1f, 0.5f, 0.2f));
        AddLabel("SMELTER", new Vector3(-13f, 7.5f, -5.6f), 40, WorldScreen.Bright);

        // Ore stockpile crates beside the pad.
        for (int i = 0; i < 3; i++)
            for (int j = 0; j < 2; j++)
                Box($"OreCrate{i}{j}", new Vector3(-14f - i * 2.2f, j * 1.6f, 3f + i * 0.3f), new Vector3(-12.4f - i * 2.2f, 1.5f + j * 1.6f, 4.6f + i * 0.3f), i == 1 ? _rock : _structure);
        AddLabel("ORE STOCKPILE", new Vector3(-13.5f, 4.2f, 4f), 34, WorldScreen.Dim);

        // Mine headframe: A-frame beams with a winding wheel.
        Box("HeadBeamA", new Vector3(11f, 0f, -12f), new Vector3(11.5f, 9f, -11.5f), _dark);
        Box("HeadBeamB", new Vector3(15.5f, 0f, -12f), new Vector3(16f, 9f, -11.5f), _dark);
        Box("HeadCross", new Vector3(10.8f, 8.8f, -12.2f), new Vector3(16.2f, 9.2f, -11.3f), _structure);
        Box("HeadBrace", new Vector3(11.3f, 0f, -11.4f), new Vector3(15.6f, 0.35f, -10.8f), _structure);
        Cyl("HeadWheel", new Vector3(13.5f, 10.2f, -11.75f), 1.6f, 1.6f, 0.4f, _accent);
        Light(new Vector3(13.5f, 10.5f, -10.5f), 1.0f, 10f, new Color(1f, 0.75f, 0.4f));
        AddLabel("ORES MINEHEAD", new Vector3(13.5f, 12.4f, -11.75f), 40, WorldScreen.Bright);

        // Ore boulders scattered round the rim (some with bright veins).
        for (int i = 0; i < 12; i++)
        {
            double a = i * Math.PI * 2.0 / 12 + 0.35;
            float r = 25f + (float)_rng.RandfRange(0f, 5f);
            var at = new Vector3((float)(Math.Cos(a) * r), 0f, (float)(Math.Sin(a) * r));
            float s = _rng.RandfRange(1.8f, 3.6f);
            Ellipsoid("Boulder", at + Vector3.Up * s * 0.35f, new Vector3(s, s * 0.75f, s * _rng.RandfRange(0.8f, 1.2f)), _rock);
            if (i % 4 == 0)
            {
                Box("Vein", at + new Vector3(-0.4f, s * 0.55f, 0.5f), at + new Vector3(0.4f, s * 0.85f, 1.1f), _accent);
                AddLabel("RICH ORE SEAM", at + Vector3.Up * (s + 1.2f), 30, WorldScreen.Dim);
            }
        }
    }

    // ---- Colony (Veyra Downs): habitat domes, greenhouse rows, pond, comms mast -----------------------
    void BuildColony()
    {
        foreach (var (x, z) in new[] { (-15f, -8f), (15f, -11f), (16f, 9f) })
        {
            Ellipsoid("HabitatDome", new Vector3(x, 0f, z), new Vector3(4.2f, 3.1f, 4.2f), _structure);
            Box("DomeWindow", new Vector3(x - 1.4f, 1.6f, z - 4.05f), new Vector3(x + 1.4f, 2.5f, z - 3.75f), _glass);
            Light(new Vector3(x, 3.6f, z), 1.2f, 12f, new Color(1f, 0.95f, 0.8f));
        }
        AddLabel("HABITAT", new Vector3(-15f, 5.8f, -8f), 38, WorldScreen.Bright);

        // Greenhouse beds: soil strips under translucent green covers, with rows of plants.
        for (int i = 0; i < 4; i++)
        {
            float x = -16f + i * 2.2f;
            Box($"Soil{i}", new Vector3(x - 0.7f, 0f, 4f), new Vector3(x + 0.7f, 0.35f, 14f), _rock);
            Box($"Crop{i}", new Vector3(x - 0.6f, 0.35f, 4.2f), new Vector3(x + 0.6f, 2.2f, 13.8f), _glass, collider: false);
            for (int j = 0; j < 6; j++)
                Sphere($"Plant{i}{j}", new Vector3(x, 0.55f, 5f + j * 1.7f), 0.35f, Mat(new Color(0.3f, 0.62f, 0.25f), 0.9f));
        }
        AddLabel("HYDROPONIC FARM", new Vector3(-12.7f, 3.6f, 9f), 34, WorldScreen.Dim);

        // Pond and comms mast.
        Cyl("Pond", new Vector3(17f, 0.02f, 11f), 5f, 5f, 0.06f, Mat(new Color(0.2f, 0.45f, 0.68f), 0.15f, 0f, 0f, 0.85f));
        AddLabel("FRESH WATER", new Vector3(17f, 1.4f, 11f), 30, WorldScreen.Dim);
        Cyl("Mast", new Vector3(19f, 0f, -16f), 0.2f, 0.3f, 15f, _dark);
        Box("MastArmA", new Vector3(16.5f, 10f, -16.1f), new Vector3(21.5f, 10.2f, -15.9f), _structure);
        Box("MastArmB", new Vector3(17.2f, 12.5f, -16.1f), new Vector3(20.8f, 12.7f, -15.9f), _structure);
        Sphere("MastLamp", new Vector3(19f, 15.3f, -16f), 0.35f, _glow);
        Light(new Vector3(19f, 15f, -16f), 1.2f, 18f, new Color(0.6f, 0.9f, 1f));
    }

    // ---- Ice works (Tull): ice spires, fuel tanks, drilling rig ----------------------------------------
    void BuildIce()
    {
        // Ice spires round the rim.
        for (int i = 0; i < 11; i++)
        {
            double a = i * Math.PI * 2.0 / 11 + 0.2;
            float r = 24f + (float)_rng.RandfRange(0f, 7f);
            float h = _rng.RandfRange(5f, 12f);
            var at = new Vector3((float)(Math.Cos(a) * r), 0f, (float)(Math.Sin(a) * r));
            Cyl("IceSpire", at, 0.08f, _rng.RandfRange(1.2f, 2.4f), h, _glass);
            if (i % 3 == 0) Box("IceBlock", at + new Vector3(2.2f, 0f, 1.2f), at + new Vector3(3.6f, 1.4f, 2.6f), _glass);
        }
        AddLabel("ICE CLIFFS", new Vector3(-24f, 7.5f, -6f), 30, WorldScreen.Dim);

        // Propellant depot: two tanks with bright bands.
        foreach (float z in new[] { -11f, -6.5f })
        {
            Cyl("FuelTank", new Vector3(-14f, 0f, z), 2.1f, 2.1f, 6f, _structure);
            Cyl("TankBand", new Vector3(-14f, 2f, z), 2.14f, 2.14f, 0.5f, _accent);
            Cyl("TankCap", new Vector3(-14f, 6f, z), 1.2f, 2.1f, 1f, _dark);
        }
        AddLabel("PROPELLANT DEPOT", new Vector3(-14f, 8f, -8.75f), 36, WorldScreen.Bright);
        Light(new Vector3(-14f, 4f, -5f), 1.4f, 12f, new Color(0.6f, 0.9f, 1f));

        // Drilling rig: four legs, a deck and a derrick.
        foreach (var (x, z) in new[] { (11f, -13f), (16f, -13f), (11f, -8f), (16f, -8f) })
            Box("RigLeg", new Vector3(x - 0.3f, 0f, z - 0.3f), new Vector3(x + 0.3f, 4f, z + 0.3f), _dark);
        Box("RigDeck", new Vector3(10.5f, 4f, -13.5f), new Vector3(16.5f, 4.4f, -7.5f), _structure);
        Box("DerrickA", new Vector3(12f, 4.4f, -11.3f), new Vector3(12.4f, 13f, -10.9f), _dark);
        Box("DerrickB", new Vector3(14.6f, 4.4f, -11.3f), new Vector3(15f, 13f, -10.9f), _dark);
        Box("DerrickTop", new Vector3(11.8f, 12.6f, -11.4f), new Vector3(15.2f, 13f, -10.8f), _structure);
        Cyl("DrillPipe", new Vector3(13.5f, 4.4f, -10.6f), 0.35f, 0.35f, 7f, _accent);
        Light(new Vector3(13.5f, 8f, -9f), 1.2f, 12f, new Color(0.6f, 0.9f, 1f));
        AddLabel("TULL CRYOWORKS", new Vector3(13.5f, 14.6f, -11.1f), 40, WorldScreen.Bright);
    }

    // ---- Primitive helpers ----------------------------------------------------------------------------
    static StandardMaterial3D Mat(Color c, float rough = 0.9f, float metal = 0f, float emission = 0f, float alpha = 1f)
    {
        var m = new StandardMaterial3D { AlbedoColor = c with { A = alpha }, Roughness = rough, Metallic = metal };
        if (alpha < 1f) m.Transparency = BaseMaterial3D.TransparencyEnum.Alpha;
        if (emission > 0f) { m.EmissionEnabled = true; m.Emission = c; m.EmissionEnergyMultiplier = emission; }
        return m;
    }

    void Box(string name, Vector3 min, Vector3 max, Material m, bool collider = true)
    {
        var mesh = new MeshInstance3D { Name = name, Mesh = new BoxMesh { Size = max - min }, MaterialOverride = m, Position = (min + max) / 2 };
        AddMesh(mesh);
    }

    void Cyl(string name, Vector3 baseAt, float topRadius, float bottomRadius, float height, Material m)
    {
        var mesh = new MeshInstance3D
        {
            Name = name, Mesh = new CylinderMesh { TopRadius = topRadius, BottomRadius = bottomRadius, Height = height, RadialSegments = 16 },
            MaterialOverride = m, Position = baseAt + Vector3.Up * (height / 2f),
        };
        AddMesh(mesh);
    }

    void Sphere(string name, Vector3 at, float radius, Material m)
    {
        var mesh = new MeshInstance3D { Name = name, Mesh = new SphereMesh { Radius = radius, Height = radius * 2f, RadialSegments = 16, Rings = 8 }, MaterialOverride = m, Position = at };
        AddMesh(mesh);
    }

    void Ellipsoid(string name, Vector3 at, Vector3 radii, Material m)
    {
        var mesh = new MeshInstance3D { Name = name, Mesh = new SphereMesh { Radius = 1f, Height = 2f, RadialSegments = 16, Rings = 8 }, MaterialOverride = m, Position = at, Scale = radii };
        AddMesh(mesh);
    }

    void AddMesh(MeshInstance3D mesh)
    {
        _root.AddChild(mesh);
        mesh.Owner = _owner;
    }

    void AddLabel(string text, Vector3 at, int fontSize, Color color) => _root.AddChild(new Label3D
    {
        Text = text, Position = at, PixelSize = 0.006f, FontSize = fontSize, OutlineSize = 0, Modulate = color,
    });

    void Light(Vector3 at, float energy, float range, Color color) => _root.AddChild(new OmniLight3D
    {
        Position = at, LightEnergy = energy, OmniRange = range, LightColor = color,
    });

    static class WorldScreen
    {
        public static readonly Color Bright = new(0.6f, 0.95f, 1f);
        public static readonly Color Dim = new(0.5f, 0.68f, 0.78f);
    }
}
