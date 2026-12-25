using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;

namespace ByteNOVA.Networking.Replication;

/// <summary>
/// What a co-op client sends every tick (TD-092): its latest input frames, newest last, so a lost packet costs nothing.
/// Decoding is a trust boundary: sizes and numbers are checked, anything else throws <see cref="InvalidDataException"/>.
/// </summary>
public static class InputPacket
{
    /// <summary>One tick of controls. Mouse-driven values are absolute, so the host can't drift out of step with the client.</summary>
    /// <param name="Held">Held actions, bit n = <c>PlayerControls.HeldActions[n]</c>.</param>
    /// <param name="Look">On foot: yaw, pitch, rad.</param>
    /// <param name="Stick">The pilot's virtual stick.</param>
    /// <param name="Aim">A gunner's line of sight: yaw, pitch, rad.</param>
    /// <param name="Suit">On EVA: which way the suit faces, universe axes.</param>
    public readonly record struct Frame(uint Seq, uint Held, bool Crouch, Vector2 Look, Vector2 Stick, Vector2 Aim, Quaternion Suit);

    /// <summary>Keys that do something once when pressed; sent reliably as an index. Append only.</summary>
    public static readonly string[] Presses =
    {
        "interact", "recenter_stick", "toggle_flight_assist", "power_balanced", "power_shields", "power_weapons",
        "power_first_propulsion", "power_first_shields", "power_first_systems", "cycle_weapon_group", "mode_nav", "mode_scan",
        "mode_mining", "dock_toggle", "launch_missile", "deploy_countermeasure", "lock_target", "nav_next", "drive_toggle",
    };

    public const int MaxFrames = 3;
    const int FrameBytes = 49;

    public static byte[] Encode(IReadOnlyList<Frame> frames)
    {
        using var stream = new MemoryStream(1 + frames.Count * FrameBytes);
        using var w = new BinaryWriter(stream);
        w.Write((byte)frames.Count);
        foreach (var f in frames)
        {
            w.Write(f.Seq); w.Write(f.Held); w.Write(f.Crouch);
            w.Write(f.Look.X); w.Write(f.Look.Y); w.Write(f.Stick.X); w.Write(f.Stick.Y); w.Write(f.Aim.X); w.Write(f.Aim.Y);
            w.Write(f.Suit.X); w.Write(f.Suit.Y); w.Write(f.Suit.Z); w.Write(f.Suit.W);
        }
        return stream.ToArray();
    }

    public static List<Frame> Decode(byte[] data)
    {
        if (data.Length < 1 || data[0] is 0 or > MaxFrames || data.Length != 1 + data[0] * FrameBytes) throw new InvalidDataException("bad input packet size");
        using var r = new BinaryReader(new MemoryStream(data, 1, data.Length - 1));
        var frames = new List<Frame>(data[0]);
        Vector2 V() => new(r.ReadSingle(), r.ReadSingle());
        for (int i = 0; i < data[0]; i++)
        {
            var f = new Frame(r.ReadUInt32(), r.ReadUInt32(), r.ReadByte() != 0, V(), V(), V(), new Quaternion(r.ReadSingle(), r.ReadSingle(), r.ReadSingle(), r.ReadSingle()));
            float sum = f.Look.X + f.Look.Y + f.Stick.X + f.Stick.Y + f.Aim.X + f.Aim.Y;
            if (!float.IsFinite(sum) || !(MathF.Abs(f.Suit.LengthSquared() - 1f) < 0.01f)) throw new InvalidDataException("bad number in input packet");
            frames.Add(f);
        }
        return frames;
    }
}
