using Godot;

namespace ByteNOVA.Presentation.Menus;

/// <summary>
/// Shared look for the main and pause menus. Colours come from the Halden system data: sunlight text from the star,
/// Veyra's blue for focus. Fonts are system fonts with fallbacks (the project ships none yet).
/// </summary>
public static class MenuTheme
{
    public static readonly Color Space = new(0f, 0f, 0f);
    public static readonly Color Sunlight = new("f2ebdd");
    public static readonly Color Shadow = new("7a828c");
    public static readonly Color Veyra = new("5a80a0");
    public static readonly Color Hairline = new("2a3038");

    static Theme? _theme;
    public static Theme Shared => _theme ??= Build();

    static readonly string[] SansNames = { "Adwaita Sans", "Noto Sans", "Inter", "Segoe UI", "Helvetica Neue", "sans-serif" };

    static SystemFont Sans(int weight) => new() { FontNames = SansNames, FontWeight = weight };

    static Theme Build()
    {
        var t = new Theme
        {
            DefaultFont = Sans(400),
            DefaultFontSize = 18,
        };
        var mono = new SystemFont { FontNames = new[] { "JetBrains Mono", "DejaVu Sans Mono", "Liberation Mono", "monospace" } };
        var light = Sans(300);
        var title = new FontVariation { BaseFont = Sans(200) };
        title.SetSpacing(TextServer.SpacingType.Glyph, 3);

        t.SetColor("font_color", "Label", Sunlight);

        Variation(t, "Title", "Label");
        t.SetFont("font", "Title", title);
        t.SetFontSize("font_size", "Title", 88);

        Variation(t, "Heading", "Label");
        t.SetFont("font", "Heading", light);
        t.SetFontSize("font_size", "Heading", 34);

        Variation(t, "Caption", "Label");
        t.SetColor("font_color", "Caption", Shadow);
        t.SetFontSize("font_size", "Caption", 16);

        Variation(t, "Section", "Label");
        t.SetColor("font_color", "Section", Veyra);
        t.SetFontSize("font_size", "Section", 15);

        Variation(t, "Readout", "Label");
        t.SetFont("font", "Readout", mono);
        t.SetFontSize("font_size", "Readout", 15);
        t.SetColor("font_color", "Readout", Shadow);

        // Text-only buttons: a Veyra bar at the left edge marks hover and keyboard focus.
        foreach (var type in new[] { "Button", "CheckButton" })
        {
            var idle = Box(0f);
            var lit = Box(1f);
            t.SetStylebox("normal", type, idle);
            t.SetStylebox("pressed", type, lit);
            t.SetStylebox("hover", type, lit);
            t.SetStylebox("hover_pressed", type, lit);
            t.SetStylebox("disabled", type, idle);
            t.SetStylebox("focus", type, lit);
            t.SetColor("font_color", type, Sunlight * new Color(1, 1, 1, 0.78f));
            t.SetColor("font_hover_color", type, Sunlight);
            t.SetColor("font_focus_color", type, Sunlight);
            t.SetColor("font_pressed_color", type, Sunlight);
            t.SetColor("font_hover_pressed_color", type, Sunlight);
        }

        Variation(t, "MenuItem", "Button");
        t.SetFont("font", "MenuItem", light);
        t.SetFontSize("font_size", "MenuItem", 28);

        t.SetIcon("checked", "CheckButton", Switch(true));
        t.SetIcon("unchecked", "CheckButton", Switch(false));

        // Slider: hairline track, sunlight fill, small round grabber.
        t.SetStylebox("slider", "HSlider", Track(Hairline));
        t.SetStylebox("grabber_area", "HSlider", Track(Sunlight));
        t.SetStylebox("grabber_area_highlight", "HSlider", Track(Sunlight));
        var knob = Knob(Sunlight);
        t.SetIcon("grabber", "HSlider", knob);
        t.SetIcon("grabber_highlight", "HSlider", Knob(Veyra));
        t.SetIcon("grabber_disabled", "HSlider", knob);
        var sliderFocus = new StyleBoxFlat { DrawCenter = false, BorderColor = Veyra, BorderWidthBottom = 1 };
        t.SetStylebox("focus", "HSlider", sliderFocus);

        t.SetStylebox("panel", "PanelContainer", new StyleBoxFlat
        {
            BgColor = new Color(0f, 0f, 0f, 0.82f),
            BorderColor = Hairline,
            BorderWidthLeft = 1,
            ContentMarginLeft = 40, ContentMarginRight = 40, ContentMarginTop = 32, ContentMarginBottom = 32,
        });
        return t;
    }

    static void Variation(Theme t, string name, string baseType) => t.SetTypeVariation(name, baseType);

    static StyleBox Box(float barAlpha)
    {
        var sb = new StyleBoxFlat
        {
            DrawCenter = false,
            BorderColor = Veyra * new Color(1, 1, 1, barAlpha),
            BorderWidthLeft = barAlpha > 0 ? 2 : 0,
            ContentMarginLeft = 20, ContentMarginRight = 0, ContentMarginTop = 6, ContentMarginBottom = 6,
        };
        return sb;
    }

    static StyleBoxFlat Track(Color c) => new()
    {
        BgColor = c,
        ContentMarginTop = 1, ContentMarginBottom = 1,
    };

    static ImageTexture Knob(Color c) => Paint(14, 14, (x, y) => Circle(x, y, 7f, 7f, 5f) * c);

    /// <summary>Pill switch: outline and dim knob when off, Veyra fill and sunlight knob when on.</summary>
    static ImageTexture Switch(bool on) => Paint(40, 20, (x, y) =>
    {
        float pill = Pill(x, y, 40f, 20f, 9.5f);
        float ring = pill - Pill(x, y, 40f, 20f, 8.5f);
        float knob = Circle(x, y, on ? 30f : 10f, 10f, 6f);
        Color bg = on ? Veyra * new Color(1, 1, 1, pill) : Shadow * new Color(1, 1, 1, ring);
        Color k = (on ? Sunlight : Shadow) * new Color(1, 1, 1, knob);
        return bg.Blend(k);
    });

    static float Circle(float x, float y, float cx, float cy, float r) =>
        Mathf.Clamp(r - new Vector2(x + 0.5f - cx, y + 0.5f - cy).Length() + 0.5f, 0f, 1f);

    static float Pill(float x, float y, float w, float h, float r)
    {
        float cx = Mathf.Clamp(x + 0.5f, h / 2f, w - h / 2f);
        return Mathf.Clamp(r - new Vector2(x + 0.5f - cx, y + 0.5f - h / 2f).Length() + 0.5f, 0f, 1f);
    }

    static ImageTexture Paint(int w, int h, System.Func<int, int, Color> px)
    {
        var img = Image.CreateEmpty(w, h, false, Image.Format.Rgba8);
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                img.SetPixel(x, y, px(x, y));
        return ImageTexture.CreateFromImage(img);
    }
}
