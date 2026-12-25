using System;
using Godot;

namespace ByteNOVA.Gameplay.Characters;

/// <summary>
/// Where the suit carries its displays (TD-089): the helmet's inner visor and the left forearm. Proposed to TD-082
/// (feat/fp-body): its body and helmet implement this on merge and become <see cref="SuitMounts.Factory"/>'s default.
/// </summary>
public interface ISuitMounts
{
    /// <summary>A helmet is on: the visor projection shows only then.</summary>
    bool HelmetOn { get; }
    /// <summary>Inner visor: origin at the visor centre in front of the eyes, -Z the looking direction, +Y up.</summary>
    Node3D Visor { get; }
    /// <summary>Left forearm, top face: +Y out of the screen, -Z toward the hand.</summary>
    Node3D Wrist { get; }
    /// <summary>0 = arm down, 1 = raised in front of the eyes (readable).</summary>
    float WristRaised { get; }
    void RaiseWrist(bool up);
}

public static class SuitMounts
{
    public static Func<Player.PlayerCharacter, ISuitMounts> Factory { get; set; } = p => new CameraMounts(p.Eyes);
    static readonly System.Collections.Generic.Dictionary<Player.PlayerCharacter, ISuitMounts> _made = new();
    /// <summary>The player's mounts, made on first use.</summary>
    public static ISuitMounts For(Player.PlayerCharacter player)
    {
        if (!_made.TryGetValue(player, out var m) || !GodotObject.IsInstanceValid(m.Visor)) _made[player] = m = Factory(player);
        return m;
    }
}

/// <summary>Stand-in until the articulated body lands: visor and wrist hang off the eye camera; the arm swings up in 0.3 s.</summary>
public sealed class CameraMounts : ISuitMounts
{
    readonly CameraWristMount _wrist;

    public CameraMounts(Camera3D eyes)
    {
        Visor = new Node3D { Name = "VisorMount", Position = new Vector3(0f, 0f, -0.12f) };
        _wrist = new CameraWristMount { Name = "WristMount" };
        eyes.AddChild(Visor);
        eyes.AddChild(_wrist);
    }

    public bool HelmetOn => true; // shortcut: the suit's helmet is always on until helmets can come off
    public Node3D Visor { get; }
    public Node3D Wrist => _wrist;
    public float WristRaised => _wrist.Raised;
    public void RaiseWrist(bool up) => _wrist.Up = up;
}

/// <summary>The stand-in forearm: below the view, or raised in front of the eyes, screen (+Y) toward them.</summary>
public partial class CameraWristMount : Node3D
{
    static readonly Vector3 Down = new(-0.16f, -0.42f, -0.3f), Raise = new(-0.05f, -0.1f, -0.3f);
    public bool Up { get; set; }
    public float Raised { get; private set; }

    public override void _Ready()
    {
        Rotation = new Vector3(Mathf.Pi / 2 - 0.25f, 0.2f, 0f);
        Position = Down;
    }

    public override void _Process(double delta)
    {
        Raised = Mathf.MoveToward(Raised, Up ? 1f : 0f, (float)delta / 0.3f);
        Position = Down.Lerp(Raise, Mathf.SmoothStep(0f, 1f, Raised));
    }
}
