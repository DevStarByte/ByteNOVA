using ByteNOVA.Gameplay.Interaction;
using ByteNOVA.Gameplay.Ships;
using Godot;

namespace ByteNOVA.World.Stations;

/// <summary>
/// Builds the station's living quarters behind the hangar (TD-085), station-local, as plain boxes inside the walkable
/// grid (so they are solid to walk in and part of the hull): a 33 × 26 m trading concourse with a 6 m ceiling (exchange,
/// contracts and ship-services counters, benches, an arrivals board), and behind it under a 3 m ceiling the infirmary
/// (four beds, the medic's desk), the crew mess and four two-bed cabins off a hallway. Reached from the hangar
/// corridor through a side passage. Point names in Data/Stations match these rooms. Child of the grid's node (Hull).
/// </summary>
public partial class ConcourseBuilder : Node3D
{
    [Export] public DockingPort Port { get; set; } = null!;

    /// <summary>Counter centres along the concourse's north wall (x) and what each does.</summary>
    public static readonly (float X, TradeTerminal.DeskKind Desk, string Post, string Sign)[] Counters =
    {
        (-14f, TradeTerminal.DeskKind.Exchange, "s_ex", "COMMODITY EXCHANGE"),
        (-22f, TradeTerminal.DeskKind.Contracts, "s_ct", "CONTRACTS"),
        (-30f, TradeTerminal.DeskKind.Services, "s_sv", "SHIP SERVICES"),
    };

    const float Wall = 0.4f, Partition = 0.2f, Door = 2.4f;
    // Textured station materials shared with Highport.tscn, plus a darker trim and a soft fabric.
    readonly StandardMaterial3D _hull = GD.Load<StandardMaterial3D>("res://Assets/Materials/interior_panels.tres");
    readonly StandardMaterial3D _floor = GD.Load<StandardMaterial3D>("res://Assets/Materials/deck_plate.tres");
    readonly StandardMaterial3D _fit = new() { AlbedoColor = new Color(0.17f, 0.19f, 0.22f), Metallic = 0.75f, Roughness = 0.42f };
    readonly StandardMaterial3D _soft = new() { AlbedoColor = new Color(0.3f, 0.42f, 0.52f), Roughness = 0.95f };
    readonly StandardMaterial3D _screen = new() { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = new Color(0.3f, 0.85f, 1f) };

    public override void _Ready()
    {
        // Side passage from the hangar corridor (its west wall has the gap, z -63..-66).
        Box("PassageFloor", new(-6.6f, -0.4f, -66.2f), new(-2f, 0f, -62.8f), _floor);
        Box("PassageCeiling", new(-6.6f, 3.5f, -66.4f), new(-2f, 3.9f, -62.6f), _hull);
        WallX("PassageN", -62.8f, -6.4f, -2.4f, 3.5f, Wall);
        WallX("PassageS", -66.2f, -6.4f, -2.4f, 3.5f, Wall);

        // Concourse: x -40..-6.6, z -84..-58, 6 m high.
        Box("ConcourseFloor", new(-40.2f, -0.4f, -84.2f), new(-6.4f, 0f, -57.8f), _floor);
        Box("ConcourseCeiling", new(-40.2f, 6f, -84.2f), new(-6.4f, 6.4f, -57.8f), _hull);
        WallX("ConcourseN", -58f, -40.2f, -6.4f, 6f, Wall);
        WallZ("ConcourseW", -40f, -84.2f, -57.8f, 6f, Wall);
        WallZ("ConcourseE", -6.6f, -84.2f, -57.8f, 6f, Wall, (-64.5f, 3f, 3.5f));
        WallX("ConcourseS", -84f, -40.2f, -6.4f, 6f, Wall, (-38.8f, 1.6f, Door), (-26.5f, 2f, Door), (-14f, 2f, Door));
        foreach (var (x, desk, post, sign) in Counters)
        {
            Box($"Counter{desk}", new(x - 2f, 0f, -61.4f), new(x + 2f, 1.1f, -60.6f), _fit);
            // The counter's screen faces the customer, tilted back like a desk display.
            var terminal = new TradeTerminal { Name = $"{desk}Terminal", Port = Port, Desk = desk, Post = post,
                                                 Position = new(x, 1.42f, -61.0f), RotationDegrees = new(-25f, 180f, 0f) };
            AddChild(terminal);
            Sign(sign, new(x, 3.4f, -58.25f), 180f); // read from the concourse (south of the wall)
        }
        // Suit outfitter along the east wall (TD-088): mannequins with their cards, and a locker to change in.
        AddChild(new SuitOutfitter { Name = "SuitOutfitter", Port = Port, Position = new(-7.3f, 0f, -75f), RotationDegrees = new(0f, 90f, 0f) });
        Sign("SUIT OUTFITTER", new(-6.85f, 3.4f, -75f), 270f);
        Box("Bench1", new(-31.3f, 0f, -76.3f), new(-28.7f, 0.45f, -75.7f), _soft);
        Box("Bench2", new(-17.3f, 0f, -76.3f), new(-14.7f, 0.45f, -75.7f), _soft);
        var board = new OperationsDisplay { Name = "ArrivalsBoard", Port = Port, Position = new(-39.75f, 2.6f, -69.5f), RotationDegrees = new(0f, 90f, 0f),
                                         PixelSize = 0.006f, FontSize = 48, OutlineSize = 0, Modulate = new Color(0.55f, 0.9f, 1f), HorizontalAlignment = HorizontalAlignment.Left };
        AddChild(board);
        board.Owner = Owner; // it finds its station through its owner
        Sign("CREW QUARTERS", new(-38.8f, 2.9f, -83.75f), 0f);
        Sign("MESS", new(-26.5f, 2.9f, -83.75f), 0f);
        Sign("INFIRMARY", new(-14f, 2.9f, -83.75f), 0f);

        // Behind it, 3 m high: quarters (x -40..-31.8), mess (-31.8..-21), infirmary (-21..-8).
        Box("BlockFloor", new(-40.2f, -0.4f, -100.2f), new(-7.8f, 0f, -84f), _floor);
        Box("BlockCeiling", new(-40.2f, 3f, -100.2f), new(-7.8f, 3.4f, -84f), _hull);
        WallZ("BlockW", -40f, -100.2f, -84.2f, 3f, Wall);
        WallX("BlockS", -100f, -40.2f, -7.8f, 3f, Wall);
        WallZ("BlockE", -8f, -100.2f, -84.2f, 3f, Wall);
        float[] cabins = { -84.2f, -88.1f, -92f, -95.9f, -99.8f };
        var gaps = new (float, float, float)[4];
        for (int i = 0; i < 4; i++)
        {
            float top = cabins[i], bottom = cabins[i + 1], mid = (top + bottom) / 2;
            gaps[i] = (mid, 1f, 2.1f);
            if (i > 0) WallX($"Cabin{i}Wall", top, -37.8f, -31.8f, 3f, Partition);
            Box($"Cabin{i + 1}BedA", new(-34.8f, 0f, top - 1f), new(-32.8f, 0.5f, top - 0.1f), _soft);
            Box($"Cabin{i + 1}BedB", new(-34.8f, 0f, bottom + 0.1f), new(-32.8f, 0.5f, bottom + 1f), _soft);
            Light(new(-35f, 2.6f, mid), 0.6f, 5f);
        }
        WallZ("HallwayWall", -37.8f, -99.8f, -84.2f, 3f, Partition, gaps);
        WallZ("MessWall", -31.8f, -99.8f, -84.2f, 3f, Partition);
        WallZ("InfirmaryWall", -21f, -99.8f, -84.2f, 3f, Partition);
        Box("MessTable1", new(-28f, 0f, -89.5f), new(-25f, 0.75f, -88.5f), _fit);
        Box("MessTable2", new(-28f, 0f, -95.5f), new(-25f, 0.75f, -94.5f), _fit);
        foreach (float x in new[] { -18.5f, -16f, -13.5f, -11f })
            Box($"InfirmaryBed{x:F0}", new(x - 0.45f, 0f, -99.8f), new(x + 0.45f, 0.6f, -97.8f), _soft);
        // Room kept clear in the infirmary for the new-game briefing (tutorial owner places it here).
        AddChild(new Marker3D { Name = "BriefingSpot", Position = new(-17.5f, 0f, -90f) }); // the briefer stands at layout point i_brief, 2 m east
        Box("MedicDesk", new(-11.3f, 0f, -86.9f), new(-9.7f, 0.8f, -86.1f), _fit);

        // Hangar: a cargo stack the dock crew work at.
        Box("CrateA", new(-23.5f, 0f, -52f), new(-21.5f, 2f, -50f), _fit);
        Box("CrateB", new(-23.5f, 0f, -49.5f), new(-21.5f, 2f, -47.5f), _fit);
        Box("CrateC", new(-23.5f, 2f, -52f), new(-21.5f, 4f, -50f), _fit);

        foreach (var (x, z) in new[] { (-14f, -64f), (-30f, -64f), (-14f, -77f), (-30f, -77f) }) Light(new(x, 5.5f, z), 2f, 16f);
        Light(new(-38.8f, 2.6f, -92f), 0.6f, 9f);
        Light(new(-26.5f, 2.6f, -92f), 1.2f, 10f);
        Light(new(-14.5f, 2.6f, -92f), 1.5f, 11f);
        Light(new(-4.3f, 3f, -64.5f), 0.8f, 6f);
    }

    /// <summary>A box from min to max corner, station-local; part of the walkable hull.</summary>
    void Box(string name, Vector3 min, Vector3 max, Material material)
    {
        var mesh = new MeshInstance3D { Name = name, Mesh = new BoxMesh { Size = max - min }, MaterialOverride = material, Position = (min + max) / 2 };
        AddChild(mesh);
        mesh.Owner = Owner; // the grid and the station's colliders take owned meshes only
    }

    /// <summary>A wall running along x at z, from y 0 to <paramref name="height"/>, with doorway gaps (centre x, width, height).</summary>
    void WallX(string name, float z, float x0, float x1, float height, float thick, params (float C, float W, float H)[] gaps) =>
        Segments(name, x0, x1, height, gaps, (a, b, y0, y1, i) => Box($"{name}{i}", new(a, y0, z - thick / 2), new(b, y1, z + thick / 2), _hull));

    void WallZ(string name, float x, float z0, float z1, float height, float thick, params (float C, float W, float H)[] gaps) =>
        Segments(name, z0, z1, height, gaps, (a, b, y0, y1, i) => Box($"{name}{i}", new(x - thick / 2, y0, a), new(x + thick / 2, y1, b), _hull));

    static void Segments(string name, float from, float to, float height, (float C, float W, float H)[] gaps, System.Action<float, float, float, float, int> box)
    {
        int i = 0;
        float at = from;
        foreach (var (c, w, h) in System.Linq.Enumerable.OrderBy(gaps, g => g.C))
        {
            if (c - w / 2 > at) box(at, c - w / 2, 0f, height, i++);
            if (h < height) box(c - w / 2, c + w / 2, h, height, i++); // lintel
            at = c + w / 2;
        }
        if (to > at) box(at, to, 0f, height, i);
    }

    void Sign(string text, Vector3 at, float yawDeg) => AddChild(new Label3D
    {
        Text = text, Position = at, RotationDegrees = new(0f, yawDeg, 0f), PixelSize = 0.006f, FontSize = 64, OutlineSize = 0,
        Modulate = new Color(0.55f, 0.9f, 1f),
    });

    void Light(Vector3 at, float energy, float range) => AddChild(new OmniLight3D { Position = at, LightEnergy = energy, OmniRange = range });
}
