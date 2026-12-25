using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using ByteNOVA.Simulation.Ships;

namespace ByteNOVA.Simulation.Universe;

/// <summary>
/// A star system from Data/Systems/*.json: the star at the universe origin and bodies on circular orbits in the
/// ecliptic (XZ plane), each around the star or another body. Periods follow Kepler's third law from the parent's mass.
/// shortcut: circular, coplanar orbits and no gravity on ships yet (Phase 5 gravity step).
/// </summary>
public sealed class StarSystem
{
    public const double GravitationalConstant = 6.674e-11;
    public const string StarId = "star";

    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public BodyDefinition Star { get; set; } = new();
    public List<BodyDefinition> Bodies { get; set; } = new();
    /// <summary>Universe position [x, y, z] in metres where a new session begins.</summary>
    public double[] Start { get; set; } = { 0, 0, 0 };

    public sealed class BodyDefinition
    {
        public string Id { get; set; } = "";
        public string Name { get; set; } = "";
        public string Kind { get; set; } = "planet";
        public string Parent { get; set; } = StarId;
        public double RadiusM { get; set; }
        public double MassKg { get; set; }
        public double OrbitRadiusM { get; set; }
        public double PhaseDeg { get; set; }
        public float[] Color { get; set; } = { 1f, 1f, 1f };
    }

    public UniversePosition StartPosition => new(Start[0], Start[1], Start[2]);

    public static StarSystem FromJson(string json, string source)
    {
        var system = JsonSerializer.Deserialize<StarSystem>(json, DataJson.Options) ?? throw new InvalidOperationException($"{source}: empty star system");
        system.Validate(source);
        return system;
    }

    void Validate(string source)
    {
        if (!(Star.RadiusM > 0) || !(Star.MassKg > 0)) throw new InvalidOperationException($"{source}: star needs radiusM and massKg > 0");
        if (Start is not { Length: 3 } || Start.Any(v => !double.IsFinite(v))) throw new InvalidOperationException($"{source}: 'start' must be [x, y, z]");
        var known = new HashSet<string> { StarId };
        foreach (var b in Bodies)
        {
            if (string.IsNullOrWhiteSpace(b.Id) || !known.Add(b.Id)) throw new InvalidOperationException($"{source}: body without id or duplicate id '{b.Id}'");
            if (b.Parent == b.Id || !known.Contains(b.Parent))
                throw new InvalidOperationException($"{source}: body '{b.Id}' orbits '{b.Parent}', which must be listed before it");
            if (!(b.RadiusM > 0) || !(b.MassKg > 0) || !(b.OrbitRadiusM > 0)) throw new InvalidOperationException($"{source}: body '{b.Id}' needs radiusM, massKg and orbitRadiusM > 0");
            if (b.Color is not { Length: 3 }) throw new InvalidOperationException($"{source}: body '{b.Id}' color must be [r, g, b]");
        }
    }

    public BodyDefinition? Body(string id)
    {
        if (id == StarId) return Star;
        return Bodies.FirstOrDefault(b => b.Id == id);
    }


    /// <summary>Orbital period around the parent, seconds (Kepler: T = 2π √(a³ / GM)).</summary>
    public double PeriodS(BodyDefinition body) =>
        2 * Math.PI * Math.Sqrt(Math.Pow(body.OrbitRadiusM, 3) / (GravitationalConstant * Body(body.Parent)!.MassKg));

    /// <summary>Laplace sphere of influence: inside it the body, not its parent, dominates the motion. r = a·(m/M)^(2/5).</summary>
    public double SphereOfInfluenceM(BodyDefinition body) => body.OrbitRadiusM * Math.Pow(body.MassKg / Body(body.Parent)!.MassKg, 0.4);

    /// <summary>Universe velocity of a body, m/s (central difference of the analytic orbit).</summary>
    public UniversePosition VelocityOf(string id, double timeS)
    {
        const double h = 1;
        var a = PositionOf(id, timeS + h);
        var b = PositionOf(id, timeS - h);
        return new((a.X - b.X) / (2 * h), (a.Y - b.Y) / (2 * h), (a.Z - b.Z) / (2 * h));
    }

    /// <summary>
    /// The body whose sphere of influence holds this point (the innermost: a moon beats its planet), or null between
    /// the planets, where the local frame falls freely around the star and feels no gravity of note.
    /// </summary>
    public BodyDefinition? DominantBody(UniversePosition at, double timeS)
    {
        BodyDefinition? best = null;
        foreach (var body in Bodies)
            if (PositionOf(body.Id, timeS).DistanceTo(at) < SphereOfInfluenceM(body) && (best == null || IsInside(body, best))) best = body;
        return best;
    }

    bool IsInside(BodyDefinition child, BodyDefinition ancestor)
    {
        for (var b = child; b.Parent != StarId; b = Body(b.Parent)!)
            if (b.Parent == ancestor.Id) return true;
        return false;
    }

    /// <summary>Gravitational acceleration toward a body at a point, m/s² (as a vector).</summary>
    public UniversePosition GravityOf(BodyDefinition body, UniversePosition at, double timeS)
    {
        var c = PositionOf(body.Id, timeS);
        double dx = c.X - at.X, dy = c.Y - at.Y, dz = c.Z - at.Z;
        double r2 = dx * dx + dy * dy + dz * dz;
        double r = Math.Sqrt(r2);
        double g = GravitationalConstant * body.MassKg / r2;
        return new(dx / r * g, dy / r * g, dz / r * g);
    }

    /// <summary>Universe position of a body (or the star) at <paramref name="timeS"/> seconds of game time.</summary>
    public UniversePosition PositionOf(string id, double timeS)
    {
        if (id == StarId) return default;
        var body = Body(id);
        if (body == null) return default; // unknown body in this system: return the origin so callers that guard on data don't crash here
        double angle = body.PhaseDeg * Math.PI / 180 + 2 * Math.PI * timeS / PeriodS(body);
        return PositionOf(body.Parent, timeS) + new UniversePosition(body.OrbitRadiusM * Math.Cos(angle), 0, body.OrbitRadiusM * Math.Sin(angle));
    }
}
