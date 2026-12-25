using System;
using System.Collections.Generic;
using Godot;

namespace ByteNOVA.Gameplay.Player;

/// <summary>
/// Where a player's controls come from (TD-092): this machine's keyboard and mouse, or (on a co-op host) what a client
/// sent. The player's body, helm, suit and long-range drive read it instead of <see cref="Input"/>, so both run the same code.
/// </summary>
public class PlayerControls
{
    /// <summary>This machine's keyboard and mouse.</summary>
    public static readonly PlayerControls Local = new();

    /// <summary>Everything a player can hold down that matters to the simulation, in wire order (bit n = action n). Append only.</summary>
    public static readonly string[] HeldActions =
    {
        "move_left", "move_right", "move_forward", "move_back", "sprint", "jump", "interact", "fire_primary", "free_look",
        "thrust_left", "thrust_right", "thrust_down", "thrust_up", "thrust_forward", "thrust_back",
        "pitch_down", "pitch_up", "yaw_left", "yaw_right", "roll_left", "roll_right",
    };

    public virtual bool IsLocal => true;
    public virtual bool Held(string action) => Input.IsActionPressed(action);
    public virtual bool JustPressed(string action) => Input.IsActionJustPressed(action);
    /// <summary>The mouse steers (a menu or another window doesn't have it).</summary>
    public virtual bool Captured => Input.MouseMode == Input.MouseModeEnum.Captured;

    /// <summary>-1..1, analogue on this machine's sticks.</summary>
    public virtual float Axis(string negative, string positive) => Input.GetAxis(negative, positive);
    public virtual Vector2 Vector(string left, string right, string up, string down) => Input.GetVector(left, right, up, down);

    /// <summary>What is held now, for the wire.</summary>
    public uint HeldBits()
    {
        uint bits = 0;
        for (int i = 0; i < HeldActions.Length; i++) if (Held(HeldActions[i])) bits |= 1u << i;
        return bits;
    }
}

/// <summary>A client's controls as the host last heard them.</summary>
public sealed class RemoteControls : PlayerControls
{
    static readonly Dictionary<string, int> Bit = Index();
    uint _held, _before;

    public override bool IsLocal => false;
    public override bool Captured => true; // the client sends no trigger while its mouse is free

    /// <summary>One tick of input; unknown bits are ignored.</summary>
    public void Step(uint held) => (_before, _held) = (_held, held);

    public override bool Held(string action) => Bit.TryGetValue(action, out int i) && (_held >> i & 1) != 0;
    public override bool JustPressed(string action) => Bit.TryGetValue(action, out int i) && (_held >> i & 1) != 0 && (_before >> i & 1) == 0;
    public override float Axis(string negative, string positive) => (Held(positive) ? 1f : 0f) - (Held(negative) ? 1f : 0f);
    public override Vector2 Vector(string left, string right, string up, string down) =>
        new Vector2(Axis(left, right), Axis(up, down)).LimitLength(1f);

    static Dictionary<string, int> Index()
    {
        var d = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int i = 0; i < HeldActions.Length; i++) d[HeldActions[i]] = i;
        return d;
    }
}
