using System;
using ByteNOVA.Presentation.Cockpit;
using Godot;

namespace ByteNOVA.Presentation.Diegetic;

/// <summary>
/// A surface in the world that shows a 2D page (TD-089): a SubViewport drawn onto a quad, as the cockpit MFDs do. Used by
/// the helmet visor, the canopy HUD glass, the wrist device and terminals; nothing is drawn on the player's screen.
/// The quad lies in the node's XY plane and faces +Z (toward whoever reads it). <see cref="Project"/> finds where a
/// world point appears on the glass as seen from an eye, so markers sit over what they mark.
/// </summary>
public partial class WorldScreen : Node3D
{
    [Export] public Vector2 SizeM { get; set; } = new(0.5f, 0.3f);
    [Export] public Vector2I Resolution { get; set; } = new(800, 480);
    /// <summary>See-through glass (visor, canopy HUD) instead of an opaque display with a bezel.</summary>
    [Export] public bool Glass { get; set; }
    /// <summary>Seconds between redraws; 0 = every frame.</summary>
    [Export] public float RefreshS { get; set; } = 0.2f;
    /// <summary>Only redraws while a camera is this close, m.</summary>
    [Export] public float ActiveDistanceM { get; set; } = 15f;

    /// <summary>Render layers of the glass (the first-person layer for suit displays).</summary>
    public uint VisualLayers { get; set; } = 1u;
    public Action<MfdCanvas>? Paint { get; set; }
    public static readonly Font MonoFont = new SystemFont { FontNames = new[] { "JetBrains Mono", "DejaVu Sans Mono", "Liberation Mono", "monospace" } };
    public static readonly Color Primary = new(0.55f, 0.9f, 1f);
    public static readonly Color Dim = new(0.55f, 0.9f, 1f, 0.4f);
    public static readonly Color Warn = new(1f, 0.68f, 0.25f);
    public static readonly Color Danger = new(1f, 0.28f, 0.22f);

    SubViewport _viewport = null!;
    MfdCanvas _canvas = null!;
    MeshInstance3D _quad = null!;
    double _since = 1e9;

    public override void _Ready()
    {
        _viewport = new SubViewport { Size = Resolution, Disable3D = true, TransparentBg = Glass, RenderTargetUpdateMode = SubViewport.UpdateMode.Once };
        _canvas = new MfdCanvas { Size = Resolution, Paint = c => Paint?.Invoke(c) };
        _viewport.AddChild(_canvas);
        AddChild(_viewport);
        var material = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoTexture = _viewport.GetTexture() };
        if (Glass)
        {
            material.Transparency = BaseMaterial3D.TransparencyEnum.Alpha;
            material.BlendMode = BaseMaterial3D.BlendModeEnum.Add; // projected light on glass
            material.NoDepthTest = true;
            material.RenderPriority = 10;
        }
        _quad = new MeshInstance3D { Mesh = new QuadMesh { Size = SizeM }, MaterialOverride = material, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Layers = VisualLayers };
        AddChild(_quad);
        if (!Glass)
            AddChild(new MeshInstance3D
            {
                Mesh = new BoxMesh { Size = new Vector3(SizeM.X + 0.04f, SizeM.Y + 0.04f, 0.04f) },
                Position = new Vector3(0f, 0f, -0.025f),
                MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.08f, 0.085f, 0.09f), Roughness = 0.6f, Metallic = 0.4f },
            });
    }

    /// <summary>Resize the glass and its page (the visor follows the camera's field of view).</summary>
    public void Resize(Vector2 sizeM, Vector2I resolution)
    {
        if (sizeM == SizeM && resolution == Resolution) return;
        SizeM = sizeM;
        Resolution = resolution;
        if (_quad == null) return;
        ((QuadMesh)_quad.Mesh).Size = sizeM;
        _viewport.Size = resolution;
        _canvas.Size = resolution;
    }

    public override void _Process(double delta)
    {
        _since += delta;
        if (_since < RefreshS || !IsVisibleInTree()) return;
        if (GetViewport().GetCamera3D() is not { } cam || cam.GlobalPosition.DistanceTo(GlobalPosition) > ActiveDistanceM) return;
        _since = 0;
        Redraw();
    }

    public void Redraw()
    {
        if (_canvas == null) return;
        _canvas.QueueRedraw();
        _viewport.RenderTargetUpdateMode = SubViewport.UpdateMode.Once;
    }

    /// <summary>The last rendered page (diagnostics).</summary>
    public Image Snapshot() => _viewport.GetTexture().GetImage();

    /// <summary>Where <paramref name="world"/> appears on the glass seen from <paramref name="eye"/>, in page pixels; null if off the glass or behind.</summary>
    public Vector2? Project(Vector3 eye, Vector3 world)
    {
        var toLocal = GetGlobalTransformInterpolated().AffineInverse(); // where it's drawn this frame (a ship at 4 km/s moves 68 m a tick)
        var e = toLocal * eye;
        var d = toLocal * world - e;
        if (e.Z <= 0f || d.Z >= -1e-6f) return null; // the eye must be in front of the glass, looking through it
        var hit = e + d * (-e.Z / d.Z);
        var uv = new Vector2(hit.X / SizeM.X + 0.5f, 0.5f - hit.Y / SizeM.Y);
        if (uv.X < 0f || uv.X > 1f || uv.Y < 0f || uv.Y > 1f) return null;
        return uv * new Vector2(Resolution.X, Resolution.Y);
    }

    public static void Text(MfdCanvas c, Vector2 at, string text, Color color, int size = 20) =>
        c.DrawString(MonoFont, at, text, HorizontalAlignment.Left, -1, size, color);

    public static void Centered(MfdCanvas c, Vector2 at, string text, Color color, int size = 20)
    {
        float w = MonoFont.GetStringSize(text, HorizontalAlignment.Left, -1, size).X;
        c.DrawString(MonoFont, at - new Vector2(w / 2f, 0f), text, HorizontalAlignment.Left, -1, size, color);
    }

    /// <summary>Lines of text from <paramref name="origin"/> down; returns the y after the last.</summary>
    public static float Lines(MfdCanvas c, Vector2 origin, System.Collections.Generic.IEnumerable<(string Text, Color Color)> lines, int size = 20)
    {
        float y = origin.Y;
        foreach (var (text, color) in lines)
        {
            if (text.Length > 0) Text(c, new Vector2(origin.X, y), text, color, size);
            y += size + 6;
        }
        return y;
    }
}
