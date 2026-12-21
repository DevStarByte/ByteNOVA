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
    public const byte FormatVersion = 1;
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

    /// <summary>Someone aboard: ship-local position of the body's centre, look yaw, and whether to draw them.</summary>
    public readonly record struct CrewEntry(long PeerId, float X, float Y, float Z, float Yaw, bool Visible);
    /// <summary>Another ship near the shared one, by a host-assigned id.</summary>
    public readonly record struct ShipEntry(int NetId, double X, double Y, double Z, float Qx, float Qy, float Qz, float Qw);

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
        foreach (var c in Crew) { w.Write(c.PeerId); w.Write(c.X); w.Write(c.Y); w.Write(c.Z); w.Write(c.Yaw); w.Write(c.Visible); }
        w.Write((ushort)Ships.Count);
        foreach (var s in Ships) { w.Write(s.NetId); w.Write(s.X); w.Write(s.Y); w.Write(s.Z); w.Write(s.Qx); w.Write(s.Qy); w.Write(s.Qz); w.Write(s.Qw); }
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
                s.Crew.Add(new CrewEntry(r.ReadInt64(), Finite(r.ReadSingle()), Finite(r.ReadSingle()), Finite(r.ReadSingle()), Finite(r.ReadSingle()), r.ReadBoolean()));
            int ships = r.ReadUInt16();
            if (ships > MaxEntries) throw new InvalidDataException("Too many ships in snapshot");
            for (int i = 0; i < ships; i++)
                s.Ships.Add(new ShipEntry(r.ReadInt32(), Finite(r.ReadDouble()), Finite(r.ReadDouble()), Finite(r.ReadDouble()),
                                          Finite(r.ReadSingle()), Finite(r.ReadSingle()), Finite(r.ReadSingle()), Finite(r.ReadSingle())));
            if (r.BaseStream.Position != data.Length) throw new InvalidDataException("Trailing bytes in snapshot");
            return s;
        }
        catch (EndOfStreamException) { throw new InvalidDataException("Truncated snapshot"); }
    }

    static float[] Floats(BinaryReader r, int n)
    {
        var a = new float[n];
        for (int i = 0; i < n; i++) a[i] = Finite(r.ReadSingle());
        return a;
    }

    static float Finite(float v) => float.IsFinite(v) ? v : throw new InvalidDataException("Non-finite value in snapshot");
    static double Finite(double v) => double.IsFinite(v) ? v : throw new InvalidDataException("Non-finite value in snapshot");

    /// <summary>Position between two snapshots by host time (positions in double, rotation by normalised lerp).</summary>
    public static (double X, double Y, double Z) LerpPosition(ShipSnapshot a, ShipSnapshot b, double hostTimeS)
    {
        double span = b.HostTimeS - a.HostTimeS;
        double t = span <= 0 ? 1 : Math.Clamp((hostTimeS - a.HostTimeS) / span, 0, 1);
        return (a.Position[0] + (b.Position[0] - a.Position[0]) * t, a.Position[1] + (b.Position[1] - a.Position[1]) * t, a.Position[2] + (b.Position[2] - a.Position[2]) * t);
    }
}
