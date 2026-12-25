using System;
using System.Collections.Generic;
using System.Linq;
using ByteNOVA.Gameplay.Ships;
using ByteNOVA.Networking;
using ByteNOVA.Simulation.Crew;
using ByteNOVA.Simulation.Ships;
using Godot;

namespace ByteNOVA.Gameplay.Player;

/// <summary>
/// The emote wheel (TD-094): hold B, point the mouse toward an emote, release to play it on your own <see cref="SuitBody"/>.
/// Esc closes the wheel; B again stops an emote that is playing. While the wheel is open the mouse moves the pointer, not
/// the view. Where the wheel is drawn is up to the suit (<see cref="Surface"/>): the visor projection, else the wrist
/// device (raised for you), else a small ring of labels in front of the chest, in the world. Emotes that need something
/// get it here: pointing aims at what you look at, leaning finds a wall in reach, sitting finds a seat edge behind you.
/// The rules (<see cref="EmoteRules"/>) decide what may start and what ends a playing emote. Child of the
/// <see cref="FirstPersonBody"/>, so it also runs on a co-op client (which asks the host to play it for the others).
/// </summary>
public partial class EmoteController : Node
{
    public enum WheelSurface { Visor, Wrist, Chest }

    /// <summary>The pointer's dead zone, px of mouse travel: release inside it cancels.</summary>
    public const float DeadZonePx = 40f;
    const float PointerMaxPx = 220f, ReachM = 0.75f;

    public FirstPersonBody Fp { get; init; } = null!;
    PlayerCharacter Player => Fp.Player;
    SuitBody Body => Fp.Body;

    public bool Open { get; private set; }
    public Vector2 Pointer { get; private set; }
    public IReadOnlyList<EmoteDefinition> Wheel { get; private set; } = Array.Empty<EmoteDefinition>();
    /// <summary>The sector under the pointer (-1: none).</summary>
    public int Selected => EmoteRules.Sector(Pointer.X, Pointer.Y, Wheel.Count, DeadZonePx);
    /// <summary>Why the last pick didn't play, for a moment (shown on the wheel's surface).</summary>
    public string Notice { get; private set; } = "";
    float _noticeS;
    bool _raisedWrist;
    Vector3? _targetWorld;
    Node3D? _chestRing;

    /// <summary>Where the wheel shows for the worn suit.</summary>
    public WheelSurface Surface => Fp.HelmetOn && Fp.VisorDisplay ? WheelSurface.Visor : Fp.WristDevice ? WheelSurface.Wrist : WheelSurface.Chest;

    public override void _Ready()
    {
        Wheel = EmoteLibrary.Catalog.Wheel;
        // Diagnostics: --emote=id[,delay s] plays an emote on your own body once (rendered views, tests).
        if (OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--emote=")) is { } arg)
        {
            var parts = arg["--emote=".Length..].Split(',');
            float delay = parts.Length > 1 && float.TryParse(parts[1], System.Globalization.CultureInfo.InvariantCulture, out var d) ? d : 1f;
            GetTree().CreateTimer(delay).Timeout += () => GD.Print($"[emote] {parts[0]}: {TryPlay(EmoteLibrary.Catalog[parts[0]])}");
        }
        // Diagnostics: --emote-wheel=slot opens the wheel with the pointer on that slot (rendered views).
        if (OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--emote-wheel=")) is { } wheelArg && int.TryParse(wheelArg["--emote-wheel=".Length..], out int slot))
            GetTree().CreateTimer(1f).Timeout += () =>
            {
                SetOpen(true);
                float angle = slot * Mathf.Tau / Wheel.Count;
                Pointer = new Vector2(MathF.Sin(angle), -MathF.Cos(angle)) * 150f;
            };
    }

    public override void _Input(InputEvent e)
    {
        if (GetTree().Paused || Player.InputLocked) return;
        if (e.IsActionPressed("emote_wheel") && !e.IsEcho())
        {
            if (Body.EmotePlaying) Stop(); // B again stops it
            else if (!AtControls) SetOpen(true);
            GetViewport().SetInputAsHandled();
            return;
        }
        if (!Open) return;
        if (e is InputEventMouseMotion m) Pointer = (Pointer + m.Relative).LimitLength(PointerMaxPx);
        else if (e.IsActionPressed("ui_cancel")) SetOpen(false);
        else if (e.IsActionReleased("emote_wheel"))
        {
            int pick = Selected;
            SetOpen(false);
            if (pick >= 0) TryPlay(Wheel[pick]);
        }
        else return;
        GetViewport().SetInputAsHandled();
    }

    void SetOpen(bool open)
    {
        Open = open;
        Pointer = Vector2.Zero;
        if (Surface == WheelSurface.Wrist && open != _raisedWrist) { Fp.RaiseWrist(open); _raisedWrist = open; }
        if (Surface == WheelSurface.Chest) ShowChestRing(open);
    }

    bool AtControls => Player.State == PlayerCharacter.Mode.Seated && Player.Seat is { Role: StationRole.Pilot or StationRole.Gunner };

    /// <summary>Tries an emote now; returns why it can't play, or None when it does.</summary>
    public EmoteBlock TryPlay(EmoteDefinition emote)
    {
        var block = EmoteRules.CanStart(emote, Situation(emote.NeedsWall));
        if (block != EmoteBlock.None) { Say(block); return block; }
        _targetWorld = emote.Motion switch
        {
            "point" => AimPoint(),
            "lean" => WallPoint(),
            _ => null,
        };
        Body.EmoteSeatY = emote.Motion == "sit" ? SeatEdgeHeight() : null;
        Body.PlayEmote(emote);
        if (NetSession.IsClient) Fp.Sync?.SendEmote(emote.Id);
        return EmoteBlock.None;
    }

    public void Stop()
    {
        Body.StopEmote();
        if (NetSession.IsClient) Fp.Sync?.SendEmote("");
    }

    public override void _Process(double delta)
    {
        _noticeS = MathF.Max(0f, _noticeS - (float)delta);
        if (_noticeS <= 0f) Notice = "";
        if (Open && AtControls) SetOpen(false);
        if (Body.EmotePlaying && Body.Emote is { } playing && EmoteRules.MustEnd(playing, Situation(false))) Stop();
        Body.EmoteTarget = _targetWorld is { } w && Body.EmotePlaying ? Body.GlobalTransform.AffineInverse() * w : null;
        if (_chestRing != null) UpdateChestRing();
    }

    void Say(EmoteBlock block)
    {
        Notice = block switch
        {
            EmoteBlock.AtControls => "Not at the controls",
            EmoteBlock.Moving => "Stand still for that",
            EmoteBlock.NoFloor => "Nothing to stand on",
            EmoteBlock.NoWall => "No wall in reach",
            EmoteBlock.Suit => $"Not in the {Body.Suit.Name}",
            EmoteBlock.HandsFull => "Hands full",
            _ => "Busy",
        };
        _noticeS = 2f;
    }

    /// <summary>What the body is doing, for the rules.</summary>
    EmoteSituation Situation(bool probeWall)
    {
        bool seated = Player.State == PlayerCharacter.Mode.Seated;
        bool eva = Player.State == PlayerCharacter.Mode.Eva;
        float speed = new Vector2(Fp.LastLocalVelocity.X, Fp.LastLocalVelocity.Z).Length();
        var suit = GetTree().CurrentScene?.GetNodeOrNull<PilotSuit>("PilotSuit");
        return new EmoteSituation(
            SpeedMps: speed,
            Weightless: eva || (!seated && Player.Interior.BaseGravity < 0.1f),
            AtControls: AtControls,
            PassengerSeat: seated && !AtControls,
            Thrusting: Body.Thrusting,
            Interacting: Player.Focus != null && Input.IsActionPressed("interact"),
            Hurt: suit?.Oxygen.HypoxiaS > 0f, // the only harm the body takes today: suffocating
            HandsFull: Body.Carry != SuitBody.CarryKind.None,
            SuitBuild: Body.Suit.Build,
            WallInReach: probeWall && WallPoint() != null);
    }

    // ---------------------------------------------------------------- probes (on foot, in the walkable grid's proxy space)

    bool CanProbe => !NetSession.IsClient && Player.State == PlayerCharacter.Mode.OnFoot; // shortcut: co-op clients don't probe (no lean, floor sitting only)

    Vector3? Ray(Vector3 fromProxy, Vector3 toProxy)
    {
        var hit = Player.GetWorld3D().DirectSpaceState.IntersectRay(PhysicsRayQueryParameters3D.Create(fromProxy, toProxy, ShipInterior.GridLayer));
        return hit.Count > 0 ? (Vector3)hit["position"] : null;
    }

    /// <summary>Proxy → world (the grid's interior is simulated in a proxy copy; bodies are drawn on the real ship).</summary>
    Vector3 ToWorld(Vector3 proxy) => Player.Interior.Host.GlobalTransform * Player.Interior.ToShipLocal(proxy);

    Basis Facing => new(Vector3.Up, Player.LookYaw);

    /// <summary>A wall within reach at chest height: ahead, then to the right, then to the left.</summary>
    Vector3? WallPoint()
    {
        if (!CanProbe) return null;
        var chest = Player.GlobalPosition + Vector3.Up * 0.45f;
        foreach (var dir in new[] { Vector3.Forward, Vector3.Right, Vector3.Left })
            if (Ray(chest, chest + Facing * dir * ReachM) is { } hit) return ToWorld(hit);
        return null;
    }

    /// <summary>A seat edge (0.35–0.65 m high) just behind you, as a height above the feet; null: sit on the floor.</summary>
    float? SeatEdgeHeight()
    {
        if (!CanProbe) return null;
        var feet = Player.GlobalPosition + Vector3.Down * Networking.Replication.CrewBody.CentreHeight;
        var behind = feet + Facing * Vector3.Back * 0.35f;
        if (Ray(behind + Vector3.Up * 0.8f, behind + Vector3.Up * 0.2f) is not { } top) return null;
        float h = top.Y - feet.Y;
        return h is >= 0.35f and <= 0.65f ? h : null;
    }

    /// <summary>Where you look, up to 8 m (what pointing points at).</summary>
    Vector3 AimPoint()
    {
        var eyes = Player.Eyes.GlobalTransform;
        var far = eyes.Origin - eyes.Basis.Z * 8f;
        if (!CanProbe) return far;
        var eyeProxy = Player.GlobalPosition + Vector3.Up * Player.CurrentEyeHeight;
        var lookProxy = Facing * Basis.FromEuler(new Vector3(Player.LookPitch, 0f, 0f)) * Vector3.Forward;
        return Ray(eyeProxy, eyeProxy + lookProxy * 8f) is { } hit ? ToWorld(hit) : far;
    }

    // ---------------------------------------------------------------- the chest ring (a suit with neither visor display nor wrist device)

    void ShowChestRing(bool show)
    {
        if (!show) { _chestRing?.QueueFree(); _chestRing = null; return; }
        _chestRing = new Node3D { Name = "EmoteRing" };
        Body.AddChild(_chestRing);
        for (int i = 0; i < Wheel.Count; i++)
        {
            float a = i * Mathf.Tau / Wheel.Count;
            _chestRing.AddChild(new Label3D
            {
                Text = Wheel[i].Name, FontSize = 28, PixelSize = 0.0012f, Layers = FirstPersonBody.ViewLayer, Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
                Position = new Vector3(MathF.Sin(a) * 0.22f, MathF.Cos(a) * 0.16f, 0f), NoDepthTest = true,
            });
        }
    }

    void UpdateChestRing()
    {
        _chestRing!.Position = Body.Eye + new Vector3(0f, -0.25f, -0.45f);
        for (int i = 0; i < _chestRing.GetChildCount(); i++)
            ((Label3D)_chestRing.GetChild(i)).Modulate = i == Selected ? new Color(1f, 0.8f, 0.3f) : new Color(0.55f, 0.9f, 1f, 0.7f);
    }
}
