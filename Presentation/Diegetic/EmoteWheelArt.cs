using System;
using ByteNOVA.Gameplay.Player;
using ByteNOVA.Presentation.Cockpit;
using Godot;

namespace ByteNOVA.Presentation.Diegetic;

/// <summary>The emote wheel as drawn on a suit's surface (visor projection or wrist screen), TD-094.</summary>
public static class EmoteWheelArt
{
    /// <summary>Sectors clockwise from the top, the one under the pointer lit, its name in the middle; the pointer as a dot.</summary>
    public static void Draw(MfdCanvas c, Vector2 center, float radius, EmoteController wheel, int font)
    {
        int n = wheel.Wheel.Count;
        if (n == 0) return;
        float inner = radius * 0.38f, width = Mathf.Tau / n;
        c.DrawArc(center, radius, 0f, Mathf.Tau, 96, WorldScreen.Dim, 2f, true);
        c.DrawArc(center, inner, 0f, Mathf.Tau, 64, WorldScreen.Dim, 1.5f, true);
        for (int i = 0; i < n; i++)
        {
            // Sector i is centred on angle i·width clockwise from the top (screen +Y is down).
            float edge = (i - 0.5f) * width;
            var dir = new Vector2(MathF.Sin(edge), -MathF.Cos(edge));
            c.DrawLine(center + dir * inner, center + dir * radius, WorldScreen.Dim, 1.5f);
            float mid = i * width;
            var at = center + new Vector2(MathF.Sin(mid), -MathF.Cos(mid)) * (inner + radius) * 0.5f + new Vector2(0f, font * 0.35f);
            bool lit = i == wheel.Selected;
            if (lit) c.DrawArc(center, radius - 4f, mid - width / 2f - Mathf.Pi / 2f, mid + width / 2f - Mathf.Pi / 2f, 24, WorldScreen.Warn, 6f, true);
            WorldScreen.Centered(c, at, wheel.Wheel[i].Name.ToUpperInvariant(), lit ? WorldScreen.Warn : WorldScreen.Primary, (int)(font * 0.8f));
        }
        string middle = wheel.Selected >= 0 ? wheel.Wheel[wheel.Selected].Name.ToUpperInvariant() : "RELEASE: CANCEL";
        WorldScreen.Centered(c, center + new Vector2(0f, font * 0.35f), middle, wheel.Selected >= 0 ? WorldScreen.Warn : WorldScreen.Dim, font);
        c.DrawCircle(center + wheel.Pointer / 220f * (radius * 0.95f), 5f, WorldScreen.Warn);
    }
}
