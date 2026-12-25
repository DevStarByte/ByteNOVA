using System;
using System.Collections.Generic;
using System.IO;

namespace ByteNOVA.Networking.Replication;

/// <summary>
/// What the host tells a client about the shared ship each tick (TD-077): where it is in the universe (double
/// precision, so each peer applies its own floating origin), how it moves, the ShipState values the crew's HUD and
/// cockpit screens show, the crew aboard and the ships nearby. Engine-free, with a compact binary form. Decoding is a
/// trust boundary: anything malformed throws <see cref="InvalidDataException"/>.
/// </summary>
public sealed class ShipSnapshot
{
    public const byte FormatVersion = 6;
    public const int MaxEntries = 256;

    public double HostTimeS { get; set; }
    public double SystemTimeS { get; set; }
    public double[] Position { get; set; } = new double[3];
    public float[] Rotation { get; set; } = { 0, 0, 0, 1 };
    public float[] Velocity { get; set; } = new float[3];
    public float[] AngularVelocity { get; set; } = new float[3];
    public float Hull { get; set; }
    public float Shield { get; set; }
    public float Capacitor { get; set; }
    public float Propellant { get; set; }
    public float TemperatureK { get; set; }
    public float PowerSupplyW { get; set; }
    public float[] TierDemandW { get; set; } = new float[4];
    public byte[] PowerOrder { get; set; } = { 0, 1, 2, 3 };
    public byte Mode { get; set; }
    public bool FlightAssist { get; set; }
    public bool Docked { get; set; }
    public float[] ZoneAirKg { get; set; } = Array.Empty<float>();
    public float[] DoorOpenFraction { get; set; } = Array.Empty<float>();
    public List<CrewEntry> Crew { get; set; } = new();
    public List<ShipEntry> Ships { get; set; } = new();
    /// <summary>Rounds in flight near the ship: offset from the ship (engine frame) and velocity (TD-079).</summary>
    public List<Tracer> Rounds { get; set; } = new();
    public List<Tracer> Missiles { get; set; } = new();
    /// <summary>Fires aboard the shared ship (TD-072) and its hull breaches (TD-042).</summary>
    public List<FireEntry> Fires { get; set; } = new();
    public List<BreachEntry> Breaches { get; set; } = new();
    /// <summary>The shared ship's scene (TD-086: the host may fly a Petrel); empty = the Kestrel.</summary>
    public string SharedScene { get; set; } = "";
    /// <summary>Who sits in each of the shared ship's crew seats, by seat index (0 pilot): a peer id, or 0 for empty (TD-086).</summary>
    public long[] SeatOccupants { get; set; } = Array.Empty<long>();
    /// <summary>Each turret's yaw and pitch, ship frame, rad (TD-086).</summary>
    public List<TurretEntry> Turrets { get; set; } = new();
    public readonly record struct TurretEntry(float Yaw, float Pitch);
    public const int MaxSeats = 16;

    public readonly record struct Tracer(float X, float Y, float Z, float Vx, float Vy, float Vz);
    public readonly record struct FireEntry(string Slot, float Intensity, float FuelKg);
    public readonly record struct BreachEntry(float X, float Y, float Z, float AreaM2);
    public const int MaxTracers = 96;
    public const int MaxText = 96;

    /// <summary>
    /// Someone aboard: ship-local position of the body's centre, look yaw, and whether to draw them; plus how the body is posed
    /// (TD-082): <see cref="Pose"/> 0 stand, 1 crouch, 2 seated, 3 floating; head pitch; what is in the hands (0 none, 1 crate,
    /// 2 extinguisher); which crew seat (0 pilot … , <see cref="NoSeat"/> none); and where a hand reaches (ship-local) if it does.
    /// Then who they are (TD-088, format 4): the suit worn and their body (height, build 0–255, head, skin, hair, hair colour).
    /// Then the emote they're playing (TD-094, format 6): its id ("" = none) and the host time it started, so peers play it in sync.
    /// </summary>
    public readonly record struct CrewEntry(long PeerId, float X, float Y, float Z, float Yaw, bool Visible,
        byte Pose = 0, float Pitch = 0f, byte Carry = 0, byte Seat = NoSeat, bool HasReach = false, float ReachX = 0f, float ReachY = 0f, float ReachZ = 0f,
        string SuitId = Simulation.Crew.SuitCatalog.StarterSuit, float HeightM = 1.78f, byte Build = 102, byte Head = 0, byte Skin = 3, byte Hair = 2, byte HairColor = 1,
        string EmoteId = "", double EmoteStartS = 0)
    {
        /// <summary>The same entry carrying this character's look and suit.</summary>
        public CrewEntry WithLook(Simulation.Crew.CharacterProfile p) => this with
        {
            SuitId = p.SuitId, HeightM = p.HeightM, Build = (byte)Math.Round(Math.Clamp(p.Build, 0f, 1f) * 255f),
            Head = (byte)p.HeadShape, Skin = (byte)p.SkinTone, Hair = (byte)p.HairStyle, HairColor = (byte)p.HairColor,
        };

        /// <summary>The character this entry describes (appearance and worn suit only).</summary>
        public Simulation.Crew.CharacterProfile Look() => new()
        {
            SuitId = SuitId, OwnedSuits = new() { SuitId }, HeightM = HeightM, Build = Build / 255f,
            HeadShape = Head, SkinTone = Skin, HairStyle = Hair, HairColor = HairColor,
        };
    }
    public const byte NoSeat = 255, MaxPose = 4, MaxCarry = 2;
    /// <summary>Another ship near the shared one, by a host-assigned id.</summary>
    public readonly record struct ShipEntry(int NetId, double X, double Y, double Z, float Qx, float Qy, float Qz, float Qw, string Scene = "", string Definition = "");

    public byte[] Encode()
    {
        using var ms = new MemoryStream(256);
        using var w = new BinaryWriter(ms);
        w.Write(FormatVersion);
        w.Write(HostTimeS); w.Write(SystemTimeS);
        foreach (var v in Position) w.Write(v);
        foreach (var v in Rotation) w.Write(v);
        foreach (var v in Velocity) w.Write(v);
        foreach (var v in AngularVelocity) w.Write(v);
        w.Write(Hull); w.Write(Shield); w.Write(Capacitor); w.Write(Propellant); w.Write(TemperatureK); w.Write(PowerSupplyW);
        foreach (var v in TierDemandW) w.Write(v);
        w.Write(PowerOrder);
        w.Write(Mode); w.Write(FlightAssist); w.Write(Docked);
        w.Write((byte)ZoneAirKg.Length); foreach (var v in ZoneAirKg) w.Write(v);
        w.Write((byte)DoorOpenFraction.Length); foreach (var v in DoorOpenFraction) w.Write(v);
        w.Write((ushort)Crew.Count);
        foreach (var c in Crew)
        {
            w.Write(c.PeerId); w.Write(c.X); w.Write(c.Y); w.Write(c.Z); w.Write(c.Yaw); w.Write(c.Visible);
            w.Write(c.Pose); w.Write(c.Pitch); w.Write(c.Carry); w.Write(c.Seat); w.Write(c.HasReach);
            if (c.HasReach) { w.Write(c.ReachX); w.Write(c.ReachY); w.Write(c.ReachZ); }
            w.Write(c.SuitId); w.Write(c.HeightM); w.Write(c.Build); w.Write(c.Head); w.Write(c.Skin); w.Write(c.Hair); w.Write(c.HairColor);
            w.Write(c.EmoteId); w.Write(c.EmoteStartS);
        }
        w.Write((ushort)Ships.Count);
        foreach (var s in Ships) { w.Write(s.NetId); w.Write(s.X); w.Write(s.Y); w.Write(s.Z); w.Write(s.Qx); w.Write(s.Qy); w.Write(s.Qz); w.Write(s.Qw); w.Write(s.Scene); w.Write(s.Definition); }
        foreach (var list in new[] { Rounds, Missiles })
        {
            w.Write((ushort)list.Count);
            foreach (var t in list) { w.Write(t.X); w.Write(t.Y); w.Write(t.Z); w.Write(t.Vx); w.Write(t.Vy); w.Write(t.Vz); }
        }
        w.Write((byte)Fires.Count);
        foreach (var f in Fires) { w.Write(f.Slot); w.Write(f.Intensity); w.Write(f.FuelKg); }
        w.Write((byte)Breaches.Count);
        foreach (var b in Breaches) { w.Write(b.X); w.Write(b.Y); w.Write(b.Z); w.Write(b.AreaM2); }
        w.Write(SharedScene);
        w.Write((byte)SeatOccupants.Length); foreach (var id in SeatOccupants) w.Write(id);
        w.Write((byte)Turrets.Count); foreach (var t in Turrets) { w.Write(t.Yaw); w.Write(t.Pitch); }
        return ms.ToArray();
    }

    public static ShipSnapshot Decode(byte[] data)
    {
        if (data == null || data.Length < 1) throw new InvalidDataException("Empty snapshot");
        try
        {
            using var r = new BinaryReader(new MemoryStream(data, writable: false));
            if (r.ReadByte() != FormatVersion) throw new InvalidDataException("Unknown snapshot format");
            var s = new ShipSnapshot
            {
                HostTimeS = Finite(r.ReadDouble()), SystemTimeS = Finite(r.ReadDouble()),
                Position = new[] { Finite(r.ReadDouble()), Finite(r.ReadDouble()), Finite(r.ReadDouble()) },
                Rotation = Floats(r, 4), Velocity = Floats(r, 3), AngularVelocity = Floats(r, 3),
                Hull = Finite(r.ReadSingle()), Shield = Finite(r.ReadSingle()), Capacitor = Finite(r.ReadSingle()),
                Propellant = Finite(r.ReadSingle()), TemperatureK = Finite(r.ReadSingle()), PowerSupplyW = Finite(r.ReadSingle()),
                TierDemandW = Floats(r, 4), PowerOrder = r.ReadBytes(4),
                Mode = r.ReadByte(), FlightAssist = r.ReadBoolean(), Docked = r.ReadBoolean(),
            };
            if (s.PowerOrder.Length != 4) throw new InvalidDataException("Truncated snapshot");
            s.ZoneAirKg = Floats(r, r.ReadByte());
            s.DoorOpenFraction = Floats(r, r.ReadByte());
            int crew = r.ReadUInt16();
            if (crew > MaxEntries) throw new InvalidDataException("Too many crew in snapshot");
            for (int i = 0; i < crew; i++)
            {
                var c = new CrewEntry(r.ReadInt64(), Finite(r.ReadSingle()), Finite(r.ReadSingle()), Finite(r.ReadSingle()), Finite(r.ReadSingle()), r.ReadBoolean(),
                                      r.ReadByte(), Finite(r.ReadSingle()), r.ReadByte(), r.ReadByte(), r.ReadBoolean());
                if (c.Pose > MaxPose || c.Carry > MaxCarry) throw new InvalidDataException("Unknown crew pose in snapshot");
                if (c.HasReach) c = c with { ReachX = Finite(r.ReadSingle()), ReachY = Finite(r.ReadSingle()), ReachZ = Finite(r.ReadSingle()) };
                c = c with { SuitId = Text(r), HeightM = Finite(r.ReadSingle()), Build = r.ReadByte(), Head = r.ReadByte(), Skin = r.ReadByte(), Hair = r.ReadByte(), HairColor = r.ReadByte() };
                if (c.HeightM < Simulation.Crew.CharacterProfile.MinHeightM || c.HeightM > Simulation.Crew.CharacterProfile.MaxHeightM
                    || c.Head >= Simulation.Crew.CharacterProfile.HeadShapes || c.Skin >= Simulation.Crew.CharacterProfile.SkinTones
                    || c.Hair >= Simulation.Crew.CharacterProfile.HairStyles || c.HairColor >= Simulation.Crew.CharacterProfile.HairColors)
                    throw new InvalidDataException("Crew appearance out of range in snapshot");
                c = c with { EmoteId = Text(r), EmoteStartS = Finite(r.ReadDouble()) }; // TD-094, format 6: the emote playing and when (host time) it began
                if (c.EmoteId.Length > 32) throw new InvalidDataException("Overlong emote id in snapshot");
                s.Crew.Add(c);
            }
            int ships = r.ReadUInt16();
            if (ships > MaxEntries) throw new InvalidDataException("Too many ships in snapshot");
            for (int i = 0; i < ships; i++)
                s.Ships.Add(new ShipEntry(r.ReadInt32(), Finite(r.ReadDouble()), Finite(r.ReadDouble()), Finite(r.ReadDouble()),
                                          Finite(r.ReadSingle()), Finite(r.ReadSingle()), Finite(r.ReadSingle()), Finite(r.ReadSingle()), Text(r), Text(r)));
            foreach (var list in new[] { s.Rounds, s.Missiles })
            {
                int n = r.ReadUInt16();
                if (n > MaxTracers) throw new InvalidDataException("Too many rounds in snapshot");
                for (int i = 0; i < n; i++)
                    list.Add(new Tracer(Finite(r.ReadSingle()), Finite(r.ReadSingle()), Finite(r.ReadSingle()), Finite(r.ReadSingle()), Finite(r.ReadSingle()), Finite(r.ReadSingle())));
            }
            int fires = r.ReadByte();
            for (int i = 0; i < fires; i++) s.Fires.Add(new FireEntry(Text(r), Finite(r.ReadSingle()), Finite(r.ReadSingle())));
            int breaches = r.ReadByte();
            for (int i = 0; i < breaches; i++) s.Breaches.Add(new BreachEntry(Finite(r.ReadSingle()), Finite(r.ReadSingle()), Finite(r.ReadSingle()), Finite(r.ReadSingle())));
            s.SharedScene = Text(r);
            int seats = r.ReadByte();
            if (seats > MaxSeats) throw new InvalidDataException("Too many seats in snapshot");
            s.SeatOccupants = new long[seats];
            for (int i = 0; i < seats; i++) s.SeatOccupants[i] = r.ReadInt64();
            int turrets = r.ReadByte();
            if (turrets > MaxSeats) throw new InvalidDataException("Too many turrets in snapshot");
            for (int i = 0; i < turrets; i++) s.Turrets.Add(new TurretEntry(Finite(r.ReadSingle()), Finite(r.ReadSingle())));
            if (r.BaseStream.Position != data.Length) throw new InvalidDataException("Trailing bytes in snapshot");
            return s;
        }
        catch (EndOfStreamException) { throw new InvalidDataException("Truncated snapshot"); }
        catch (FormatException) { throw new InvalidDataException("Malformed text in snapshot"); }
    }

    static string Text(BinaryReader r)
    {
        var t = r.ReadString();
        return t.Length <= MaxText ? t : throw new InvalidDataException("Overlong text in snapshot");
    }

    static float[] Floats(BinaryReader r, int n)
    {
        var a = new float[n];
        for (int i = 0; i < n; i++) a[i] = Finite(r.ReadSingle());
        return a;
    }

    static float Finite(float v) => float.IsFinite(v) ? v : throw new InvalidDataException("Non-finite value in snapshot");
    static double Finite(double v) => double.IsFinite(v) ? v : throw new InvalidDataException("Non-finite value in snapshot");

    /// <summary>When the next snapshot is late, positions carry on as they were going for this long, then hold, s.</summary>
    public const double MaxExtrapolateS = 0.25;

    /// <summary>How far along from snapshot a (0) to b (1) a host time is; past b by at most <see cref="MaxExtrapolateS"/>.</summary>
    public static double Along(ShipSnapshot a, ShipSnapshot b, double hostTimeS)
    {
        double span = b.HostTimeS - a.HostTimeS;
        return span <= 0 ? 1 : Math.Clamp((hostTimeS - a.HostTimeS) / span, 0, 1 + MaxExtrapolateS / span);
    }

    /// <summary>Position between two snapshots by host time (positions in double, rotation by normalised lerp).</summary>
    public static (double X, double Y, double Z) LerpPosition(ShipSnapshot a, ShipSnapshot b, double hostTimeS)
    {
        double t = Along(a, b, hostTimeS);
        return (a.Position[0] + (b.Position[0] - a.Position[0]) * t, a.Position[1] + (b.Position[1] - a.Position[1]) * t, a.Position[2] + (b.Position[2] - a.Position[2]) * t);
    }
}

/// <summary>
/// Combat effects since the last batch, sent reliably host → crew (TD-079): a hit or the end of a ship (by ship id:
/// -1 the shared ship, otherwise a nearby ship's id; point in that ship's frame), a missile detonation or a round
/// stopping on a rock (point offset from the shared ship).
/// </summary>
public static class EffectBatch
{
    public enum Kind : byte { ShieldHit = 0, HullHit = 1, Destroyed = 2, MissileHit = 3, MissileMiss = 4, RockHit = 5 }
    public readonly record struct Effect(Kind What, int ShipId, float X, float Y, float Z, float Amount);
    public const int MaxEffects = 256;

    public static byte[] Encode(IReadOnlyList<Effect> effects)
    {
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write((ushort)Math.Min(effects.Count, MaxEffects));
        for (int i = 0; i < effects.Count && i < MaxEffects; i++)
        {
            var e = effects[i];
            w.Write((byte)e.What); w.Write(e.ShipId); w.Write(e.X); w.Write(e.Y); w.Write(e.Z); w.Write(e.Amount);
        }
        return ms.ToArray();
    }

    public static List<Effect> Decode(byte[] data)
    {
        try
        {
            using var r = new BinaryReader(new MemoryStream(data ?? Array.Empty<byte>(), writable: false));
            int n = r.ReadUInt16();
            if (n > MaxEffects) throw new InvalidDataException("Too many effects");
            var list = new List<Effect>(n);
            for (int i = 0; i < n; i++)
            {
                var kind = r.ReadByte();
                if (kind > (byte)Kind.RockHit) throw new InvalidDataException("Unknown effect");
                var e = new Effect((Kind)kind, r.ReadInt32(), r.ReadSingle(), r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                if (!float.IsFinite(e.X) || !float.IsFinite(e.Y) || !float.IsFinite(e.Z) || !float.IsFinite(e.Amount)) throw new InvalidDataException("Non-finite effect");
                list.Add(e);
            }
            if (r.BaseStream.Position != r.BaseStream.Length) throw new InvalidDataException("Trailing bytes in effects");
            return list;
        }
        catch (EndOfStreamException) { throw new InvalidDataException("Truncated effects"); }
    }
}
