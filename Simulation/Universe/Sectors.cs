using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Text.Json;
using ByteNOVA.Simulation.Mining;
using ByteNOVA.Simulation.Ships;

namespace ByteNOVA.Simulation.Universe;

/// <summary>
/// Where the system's asteroid fields are (Data/Sectors/*.json, TD-084): hand-placed fields, and zones (belts: tori
/// around the star on a real orbit, in the ecliptic) that hold fields generated per cell from the seed.
/// </summary>
public sealed class SectorData
{
    public string Id { get; set; } = "";
    public ulong Seed { get; set; }
    /// <summary>Edge of a generation cell, m. A generated field lies wholly inside its cell.</summary>
    public double CellM { get; set; } = 50_000;
    /// <summary>A field loads when its edge comes within this distance of the player, m.</summary>
    public double LoadM { get; set; } = 100_000;
    /// <summary>A loaded field unloads only when its edge is farther than this, m (hysteresis).</summary>
    public double UnloadM { get; set; } = 120_000;
    public List<FieldDefinition> Fields { get; set; } = new();
    public List<ZoneDefinition> Zones { get; set; } = new();

    public sealed class FieldDefinition
    {
        public string Id { get; set; } = "";
        /// <summary>Composition data (Data/Asteroids/*.json).</summary>
        public string Belt { get; set; } = "";
        /// <summary>Universe position of the field's centre [x, y, z], m.</summary>
        public double[] Position { get; set; } = { 0, 0, 0 };
        public int Count { get; set; }
        public float RadiusM { get; set; }
        public float ClearRadiusM { get; set; }
        public float MinSizeM { get; set; }
        public float MaxSizeM { get; set; }
        public ulong Seed { get; set; }
    }

    public sealed class ZoneDefinition
    {
        public string Id { get; set; } = "";
        public string Belt { get; set; } = "";
        /// <summary>The zone is a torus around the star: this orbit radius ± <see cref="HalfWidthM"/>, ± <see cref="HalfThicknessM"/> off the ecliptic.</summary>
        public double OrbitRadiusM { get; set; }
        public double HalfWidthM { get; set; }
        public double HalfThicknessM { get; set; }
        /// <summary>Chance that a cell in the zone holds a field.</summary>
        public double FieldChance { get; set; }
        public int MinCount { get; set; }
        public int MaxCount { get; set; }
        public float MinRadiusM { get; set; }
        public float MaxRadiusM { get; set; }
        public float MinSizeM { get; set; }
        public float MaxSizeM { get; set; }
        /// <summary>No generated field within this distance of a hand-placed one (its stations, den and patrols), m.</summary>
        public double KeepClearM { get; set; }
    }

    public static SectorData FromJson(string json, string source)
    {
        var d = JsonSerializer.Deserialize<SectorData>(json, DataJson.Options) ?? throw new InvalidOperationException($"{source}: empty");
        if (!(d.CellM > 0) || !(d.LoadM > 0) || !(d.UnloadM > d.LoadM)) throw new InvalidOperationException($"{source}: need cellM > 0 and unloadM > loadM > 0");
        var ids = new HashSet<string>();
        foreach (var f in d.Fields)
        {
            if (string.IsNullOrWhiteSpace(f.Id) || f.Id.Contains('.') || !ids.Add(f.Id)) throw new InvalidOperationException($"{source}: field id '{f.Id}' missing, duplicate or containing '.'");
            if (f.Position is not { Length: 3 } || f.Position.Any(v => !double.IsFinite(v))) throw new InvalidOperationException($"{source}: field '{f.Id}' position must be [x, y, z]");
            CheckShape(source, f.Id, f.Count, f.Count, f.RadiusM, f.RadiusM, f.MinSizeM, f.MaxSizeM);
            if (!(f.ClearRadiusM >= 0 && f.ClearRadiusM < f.RadiusM)) throw new InvalidOperationException($"{source}: field '{f.Id}' needs 0 <= clearRadiusM < radiusM");
        }
        foreach (var z in d.Zones)
        {
            if (string.IsNullOrWhiteSpace(z.Id) || z.Id.Contains('.') || !ids.Add(z.Id)) throw new InvalidOperationException($"{source}: zone id '{z.Id}' missing, duplicate or containing '.'");
            if (!(z.OrbitRadiusM > z.HalfWidthM) || !(z.HalfWidthM > 0) || !(z.HalfThicknessM > 0) || !(z.FieldChance is >= 0 and <= 1) || !(z.KeepClearM >= 0))
                throw new InvalidOperationException($"{source}: zone '{z.Id}' needs orbitRadiusM > halfWidthM > 0, halfThicknessM > 0, 0 <= fieldChance <= 1");
            CheckShape(source, z.Id, z.MinCount, z.MaxCount, z.MinRadiusM, z.MaxRadiusM, z.MinSizeM, z.MaxSizeM);
            if (2 * (z.MaxRadiusM + z.MaxSizeM) >= d.CellM) throw new InvalidOperationException($"{source}: zone '{z.Id}' fields don't fit a cell");
        }
        return d;
    }

    static void CheckShape(string source, string id, int minCount, int maxCount, float minR, float maxR, float minSize, float maxSize)
    {
        if (!(minCount > 0 && maxCount >= minCount && minR > 0 && maxR >= minR && minSize > 0 && maxSize >= minSize && maxSize < minR))
            throw new InvalidOperationException($"{source}: '{id}' needs 0 < count, 0 < radius, 0 < size < radius, min <= max");
    }
}

/// <summary>One asteroid field to build: where it is and the parameters its rocks are drawn from.</summary>
public sealed record FieldSpec(string Id, string Belt, UniversePosition Center, int Count, float RadiusM, float ClearRadiusM, float MinSizeM, float MaxSizeM, ulong Seed)
{
    /// <summary>Radius that holds every rock, m.</summary>
    public double BoundM => RadiusM + MaxSizeM;
}

/// <summary>A field's rocks relative to its centre: position, stretch and rotation per rock (drawn from the seed).</summary>
public sealed class RockLayout
{
    public Vector3[] Positions { get; }
    public Vector3[] Scales { get; }
    public Quaternion[] Rotations { get; }

    RockLayout(int n) { Positions = new Vector3[n]; Scales = new Vector3[n]; Rotations = new Quaternion[n]; }

    /// <summary>
    /// The draw order and maths of the original in-engine field (Godot's RNG, ported in <see cref="GodotRng"/>), so
    /// the start field keeps its rocks and saved rock indices stay valid. Engine-free: runs on a worker thread.
    /// </summary>
    public static RockLayout Generate(FieldSpec spec)
    {
        var rng = new GodotRng(spec.Seed);
        var layout = new RockLayout(spec.Count);
        for (int i = 0; i < spec.Count; i++)
        {
            Vector3 p;
            float length;
            do
            {
                // Flattened belt.
                float x = rng.RandfRange(-1, 1), y = rng.RandfRange(-0.25f, 0.25f), z = rng.RandfRange(-1, 1);
                p = new Vector3(x * spec.RadiusM, y * spec.RadiusM, z * spec.RadiusM);
                length = MathF.Sqrt(p.X * p.X + p.Y * p.Y + p.Z * p.Z);
            } while (length < spec.ClearRadiusM || length > spec.RadiusM);

            float size = spec.MinSizeM + (spec.MaxSizeM - spec.MinSizeM) * MathF.Pow(rng.Randf(), 3f); // mostly small rocks
            float sx = rng.RandfRange(0.6f, 1.3f), sy = rng.RandfRange(0.5f, 1f), sz = rng.RandfRange(0.7f, 1.4f);
            float qx = rng.Randfn(), qy = rng.Randfn(), qz = rng.Randfn(), qw = rng.Randfn();
            float ql = MathF.Sqrt(qx * qx + qy * qy + qz * qz + qw * qw);
            layout.Positions[i] = p;
            layout.Scales[i] = new Vector3(sx * size, sy * size, sz * size);
            layout.Rotations[i] = new Quaternion(qx / ql, qy / ql, qz / ql, qw / ql);
        }
        return layout;
    }

    public IReadOnlyList<double> Volumes() => Scales.Select(s => RockField.EllipsoidVolume(s.X, s.Y, s.Z)).ToList();
}

/// <summary>Godot's RandomNumberGenerator (PCG32 with its float conversions), ported so rocks can be drawn off the engine.</summary>
public sealed class GodotRng
{
    const ulong Multiplier = 6364136223846793005UL;
    const ulong DefaultInc = 1442695040888963407UL;
    ulong _state;
    readonly ulong _inc = (DefaultInc << 1) | 1u;

    public GodotRng(ulong seed)
    {
        Next();
        _state += seed;
        Next();
    }

    public uint Next()
    {
        ulong old = _state;
        _state = old * Multiplier + _inc;
        uint xorshifted = (uint)(((old >> 18) ^ old) >> 27);
        int rot = (int)(old >> 59);
        return (xorshifted >> rot) | (xorshifted << (-rot & 31));
    }

    public float Randf()
    {
        uint protoExpOffset = Next();
        if (protoExpOffset == 0) return 0;
        return MathF.ScaleB((float)(Next() | 0x80000001u), -32 - System.Numerics.BitOperations.LeadingZeroCount(protoExpOffset));
    }

    public float RandfRange(float from, float to) => Randf() * (to - from) + from;

    public float Randfn(float mean = 0f, float deviation = 1f)
    {
        float temp = Randf();
        if (temp < 0.00001f) temp += 0.00001f; // Godot's CMP_EPSILON: no log(0)
        return (float)(mean + deviation * (Math.Cos(Math.Tau * Randf()) * Math.Sqrt(-2.0 * MathF.Log(temp))));
    }
}

/// <summary>
/// The fields of a star system by place (TD-084), engine-free. Finds the fields near a point (hand-placed ones and
/// those generated per cell, the same on every machine), decides which to load and unload with hysteresis, and keeps
/// each field's rock state (<see cref="RockField"/>) for as long as it differs from the untouched field, loaded or not.
/// </summary>
public sealed class SectorMap
{
    readonly SectorData _data;
    readonly Func<string, BeltDefinition> _belt;
    readonly Dictionary<string, (RockLayout Layout, RockField? Rocks)> _cache = new();

    public SectorData Data => _data;

    /// <param name="belt">Reads a composition file (cached by the caller if it likes).</param>
    public SectorMap(SectorData data, Func<string, BeltDefinition> belt) { _data = data; _belt = belt; }

    /// <summary>The field with this id (hand-placed, or "zone.i.j.k" for a generated one), or null if there is none.</summary>
    public FieldSpec? Spec(string id)
    {
        if (_data.Fields.FirstOrDefault(f => f.Id == id) is { } f)
            return new FieldSpec(f.Id, f.Belt, new UniversePosition(f.Position[0], f.Position[1], f.Position[2]), f.Count, f.RadiusM, f.ClearRadiusM, f.MinSizeM, f.MaxSizeM, f.Seed);
        var parts = id.Split('.');
        int zone = parts.Length == 4 ? _data.Zones.FindIndex(z => z.Id == parts[0]) : -1;
        if (zone < 0) return null;
        if (!long.TryParse(parts[1], out long i) || !long.TryParse(parts[2], out long j) || !long.TryParse(parts[3], out long k)) return null;
        var spec = Generate(zone, i, j, k);
        return spec?.Id == id ? spec : null; // the canonical spelling only
    }

    /// <summary>Every field whose rocks come within <paramref name="radiusM"/> of a point.</summary>
    public IEnumerable<FieldSpec> FieldsNear(UniversePosition at, double radiusM)
    {
        foreach (var f in _data.Fields)
            if (Spec(f.Id) is { } s && s.Center.DistanceTo(at) - s.BoundM <= radiusM) yield return s;
        if (_data.Zones.Count == 0) yield break;
        double cell = _data.CellM;
        long Lo(double v) => (long)Math.Floor((v - radiusM) / cell);
        long Hi(double v) => (long)Math.Floor((v + radiusM) / cell);
        for (int z = 0; z < _data.Zones.Count; z++)
            for (long i = Lo(at.X); i <= Hi(at.X); i++)
                for (long j = Lo(at.Y); j <= Hi(at.Y); j++)
                    for (long k = Lo(at.Z); k <= Hi(at.Z); k++)
                        if (Generate(z, i, j, k) is { } s && s.Center.DistanceTo(at) - s.BoundM <= radiusM) yield return s;
    }

    /// <summary>The field in a zone's cell, if the dice put one there.</summary>
    FieldSpec? Generate(int zoneIndex, long i, long j, long k)
    {
        var zone = _data.Zones[zoneIndex];
        double cell = _data.CellM;
        var c = new UniversePosition((i + 0.5) * cell, (j + 0.5) * cell, (k + 0.5) * cell);
        double rho = Math.Sqrt(c.X * c.X + c.Z * c.Z);
        if (Math.Abs(rho - zone.OrbitRadiusM) > zone.HalfWidthM || Math.Abs(c.Y) > zone.HalfThicknessM) return null;
        ulong h = Mix(_data.Seed ^ Mix((ulong)zoneIndex + 1) ^ Mix((ulong)i * 0x9E3779B97F4A7C15UL) ^ Mix((ulong)j * 0xC2B2AE3D27D4EB4FUL) ^ Mix((ulong)k * 0x165667B19E3779F9UL));
        if (Unit(ref h) >= zone.FieldChance) return null;
        float radius = zone.MinRadiusM + (zone.MaxRadiusM - zone.MinRadiusM) * (float)Unit(ref h);
        // Same rock density whatever the radius: count grows with the field's volume.
        double volumeShare = Math.Pow(radius / zone.MaxRadiusM, 3);
        int count = Math.Max(zone.MinCount, (int)Math.Round(zone.MinCount + (zone.MaxCount - zone.MinCount) * volumeShare * (0.75 + 0.5 * Unit(ref h))));
        count = Math.Min(count, zone.MaxCount);
        double slack = cell / 2 - radius - zone.MaxSizeM; // the whole field stays inside its cell
        var center = new UniversePosition(c.X + (2 * Unit(ref h) - 1) * slack, c.Y + (2 * Unit(ref h) - 1) * slack, c.Z + (2 * Unit(ref h) - 1) * slack);
        foreach (var f in _data.Fields)
            if (center.DistanceTo(new UniversePosition(f.Position[0], f.Position[1], f.Position[2])) < zone.KeepClearM) return null;
        return new FieldSpec($"{zone.Id}.{i}.{j}.{k}", zone.Belt, center, count, radius, radius * 0.05f, zone.MinSizeM, zone.MaxSizeM, Mix(h));
    }

    static ulong Mix(ulong z)
    {
        z += 0x9E3779B97F4A7C15UL;
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
        return z ^ (z >> 31);
    }

    static double Unit(ref ulong state)
    {
        state = Mix(state);
        return (state >> 11) / (double)(1UL << 53);
    }

    /// <summary>
    /// What to change for a player at <paramref name="player"/>: fields to load (nearest first) and fields to unload.
    /// A field loads when its edge is within <see cref="SectorData.LoadM"/> and unloads only beyond <see cref="SectorData.UnloadM"/>.
    /// </summary>
    public (List<FieldSpec> Load, List<string> Unload) Update(UniversePosition player, IReadOnlyCollection<string> loaded)
    {
        var load = FieldsNear(player, _data.LoadM).Where(s => !loaded.Contains(s.Id)).OrderBy(s => s.Center.DistanceTo(player) - s.BoundM).ToList();
        var unload = loaded.Where(id => Spec(id) is not { } s || s.Center.DistanceTo(player) - s.BoundM > _data.UnloadM).ToList();
        return (load, unload);
    }

    /// <summary>Within the streaming bubble: what is here is in play (loaded fields, full physics).</summary>
    public bool IsLoaded(UniversePosition at, UniversePosition player) => at.DistanceTo(player) < _data.LoadM;

    /// <summary>A field's rock layout (cached while the field is in use).</summary>
    public RockLayout Layout(FieldSpec spec) => Entry(spec).Layout;

    (RockLayout Layout, RockField? Rocks) Entry(FieldSpec spec)
    {
        if (_cache.TryGetValue(spec.Id, out var e)) return e;
        var layout = RockLayout.Generate(spec);
        return _cache[spec.Id] = (layout, null);
    }

    /// <summary>A field's rock state, loaded or not; null if the id is unknown or its rocks hold nothing to mine.</summary>
    public RockField? Field(string id)
    {
        if (Spec(id) is not { } spec || spec.Belt == "") return null;
        var (layout, rocks) = Entry(spec);
        if (rocks != null) return rocks;
        rocks = new RockField(_belt(spec.Belt), spec.Seed, layout.Volumes());
        _cache[id] = (layout, rocks);
        return rocks;
    }

    /// <summary>
    /// Takes a layout and rock state made off the main thread. If the field is already held (its rocks carry deltas,
    /// or someone asked for it meanwhile) the held state wins; returns the rock state to use.
    /// </summary>
    public RockField? Adopt(FieldSpec spec, RockLayout layout, RockField? rocks)
    {
        if (_cache.TryGetValue(spec.Id, out var held))
        {
            if (held.Rocks != null || rocks == null) return held.Rocks;
            _cache[spec.Id] = (held.Layout, rocks);
            return rocks;
        }
        _cache[spec.Id] = (layout, rocks);
        return rocks;
    }

    /// <summary>Exact universe position of a rock.</summary>
    public UniversePosition RockPosition(string id, int index)
    {
        var spec = Spec(id) ?? throw new ArgumentException($"Unknown field '{id}'");
        return spec.Center + Layout(spec).Positions[index];
    }

    /// <summary>
    /// The field left play: forget it unless its rocks carry deltas (cut or scanned), which must outlive the nodes.
    /// An untouched field is rebuilt identically from the seed when it is next needed.
    /// </summary>
    public void Release(string id)
    {
        if (_cache.TryGetValue(id, out var e) && (e.Rocks == null || (e.Rocks.CaptureCut().Count == 0 && e.Rocks.Scanned.Count == 0))) _cache.Remove(id);
    }

    /// <summary>Fields held in memory (loaded, or carrying deltas).</summary>
    public int Cached => _cache.Count;

    /// <summary>Mass cut per rock, by field id: every field with deltas, loaded or not (what the world save stores).</summary>
    public Dictionary<string, Dictionary<int, double>> CaptureCut() =>
        _cache.Where(e => e.Value.Rocks != null).Select(e => (e.Key, Cut: e.Value.Rocks!.CaptureCut())).Where(e => e.Cut.Count > 0).ToDictionary(e => e.Key, e => e.Cut);

    public Dictionary<string, List<int>> CaptureScanned() =>
        _cache.Where(e => e.Value.Rocks is { Scanned.Count: > 0 }).ToDictionary(e => e.Key, e => e.Value.Rocks!.Scanned.OrderBy(i => i).ToList());

    /// <summary>Throws if saved rock records don't fit the fields they name (call before changing anything). Unknown fields are ignored.</summary>
    public void Validate(IReadOnlyDictionary<string, Dictionary<int, double>> cut)
    {
        foreach (var (id, rocks) in cut)
        {
            if (Spec(id) is not { } spec) continue;
            foreach (var (index, kg) in rocks)
                if (index < 0 || index >= spec.Count || !double.IsFinite(kg)) throw new InvalidOperationException($"Invalid rock depletion record ({id} {index}: {kg})");
        }
    }

    /// <summary>
    /// Puts every field's rocks back to a saved state. Fields in use keep their <see cref="RockField"/> objects (loaded
    /// nodes hold them); fields the save doesn't name go back to untouched.
    /// </summary>
    public void Restore(IReadOnlyDictionary<string, Dictionary<int, double>> cut, IReadOnlyDictionary<string, List<int>> scanned)
    {
        Validate(cut);
        foreach (var id in _cache.Keys.ToList())
            if (_cache[id].Rocks is { } rocks) { rocks.RestoreCut(new Dictionary<int, double>()); rocks.RestoreScanned(Array.Empty<int>()); }
        foreach (var (id, rocks) in cut) Field(id)?.RestoreCut(rocks);
        foreach (var (id, indices) in scanned) Field(id)?.RestoreScanned(indices);
    }
}
