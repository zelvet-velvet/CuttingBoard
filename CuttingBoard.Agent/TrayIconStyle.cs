using System;
using Microsoft.Win32;

namespace CuttingBoard.Agent;

/// <summary>
/// The tray icon styles, drawn exactly as the designs in the folio (<c>Tools/screens/tray_icons.py</c>, Vellum
/// "Tray icon · compare"): coordinates are on the 16 x 16 design grid. The choice is a per-user setting, read again
/// whenever the icon is drawn, so the settings app only has to write it.
/// </summary>
internal static class TrayIconStyle
{
    public const char Default = 'R';

    /// <summary>The styles in the order the Settings picker shows them, with their names.</summary>
    public static readonly (char Id, string Name)[] All =
    {
        ('R', "Pad filled from the left"),
        ('S', "Pad filled from the bottom"),
        ('T', "Pad with four bars"),
        ('U', "Outline as level"),
        ('V', "Solid pad meter"),
    };

    private const string Key = @"Software\CuttingBoard";
    private const string Value = "TrayIconStyle";

    public static char Current
    {
        get
        {
            using RegistryKey? k = Registry.CurrentUser.OpenSubKey(Key);
            if (k?.GetValue(Value) is string s && s.Length == 1)
            {
                char c = char.ToUpperInvariant(s[0]);
                foreach (var (id, _) in All)
                    if (id == c)
                        return c;
            }
            return Default;
        }
        set
        {
            using RegistryKey k = Registry.CurrentUser.CreateSubKey(Key);
            k.SetValue(Value, value.ToString(), RegistryValueKind.String);
        }
    }

    /// <summary>Taskbar colours, as Windows draws its own tray glyphs.</summary>
    private readonly record struct Palette(uint Fg, uint Warn, uint Loud, uint Dim);

    private static readonly Palette Dark = new(0xFFFFFF, 0xF7A64A, 0xFF6B60, 0x8A8A8A);
    private static readonly Palette Light = new(0x1A1A1A, 0x9A4A00, 0xC42B1C, 0x8A8A8A);

    /// <summary>The icon for a level (null: not connected), or 0 when drawing failed. Progress only, no digits:
    /// at 16-20 px a number is hard to read (the tooltip has the exact %). Every style is the trackpad's shape filling
    /// the square edge to edge. Nothing thinner than 1.5 units (2 px at 125 %): frames 1.5, the U trace 2.5; any level
    /// mark is at least 2 units, so 5 % still shows.</summary>
    public static IntPtr Draw(char style, int? level, bool lightTaskbar, int size) =>
        Render(style, level, lightTaskbar, size).ToIcon();

    /// <summary>The icon's pixels, for the settings app's picker as well as the tray.</summary>
    public static IconCanvas Render(char style, int? level, bool lightTaskbar, int size)
    {
        Palette p = lightTaskbar ? Light : Dark;
        uint col = level is not int v ? p.Dim : v > 20 ? p.Fg : v >= 10 ? p.Warn : p.Loud;
        uint track = level is null ? p.Dim : p.Fg;
        bool some = level is > 0;
        float frac = some ? level!.Value / 100f : 0;

        // Frame: centre line 0.75 .. 15.25 x 2.25 .. 13.75; inner edge 1.5 .. 14.5 x 3 .. 13.
        var c = new IconCanvas(size);
        switch (style)
        {
            case 'S': // outline, filled from the bottom up like a glass
                Frame(c, col);
                if (some)
                {
                    float h = MathF.Max(8 * frac, 2);
                    c.FillRoundRect(2.5f, 12 - h, 11, h, 1.1f, col);
                }
                break;

            case 'T': // outline with four bars inside, one per quarter
                Frame(c, col);
                int lit = some ? Math.Min(4, (level!.Value + 24) / 25) : 0;
                for (int i = 0; i < 4; i++)
                    c.FillRoundRect(2.5f + i * 2.9f, 4, 2.2f, 8, 0.6f, col, i < lit ? 1 : 0.22f);
                break;

            case 'U': // the outline itself is the level, traced clockwise from the top centre
                c.StrokeRoundRect(1.25f, 2.75f, 13.5f, 10.5f, 2.6f, 2.5f, track, 0.35f);
                if (some)
                    c.StrokePolyline(Trace(MathF.Max(frac, 0.06f)), 2.5f, col);
                break;

            case 'V': // the whole trackpad is the meter: solid, faint where empty, full colour up to the level
                c.FillRoundRect(0.5f, 2, 15, 12, 2.64f, track, 0.3f);
                if (some)
                    c.FillRoundRect(0.5f, 2, 15, 12, 2.64f, col, clipRight: 0.5f + MathF.Max(15 * frac, 2.5f));
                break;

            default: // 'R': outline, filled from the left like Windows' battery glyph
                Frame(c, col);
                if (some)
                    c.FillRoundRect(2.5f, 4, MathF.Max(11 * frac, 2), 8, 1.1f, col);
                break;
        }
        return c;
    }

    /// <summary>The Magic Trackpad's outline (160 x 115 mm: wider than tall) filling the square, 1.5 unit stroke.</summary>
    private static void Frame(IconCanvas c, uint col) =>
        c.StrokeRoundRect(0.75f, 2.25f, 14.5f, 11.5f, 11.5f * 0.22f, 1.5f, col);

    /// <summary>The first <paramref name="fraction"/> of the outline of style U (x 1.25..14.75, y 2.75..13.25, corner 2.6),
    /// from the top centre, clockwise, as points.</summary>
    private static float[] Trace(float fraction)
    {
        const float x0 = 1.25f, y0 = 2.75f, x1 = 14.75f, y1 = 13.25f, r = 2.6f;
        var pts = new System.Collections.Generic.List<(float X, float Y)> { (8, y0), (x1 - r, y0) };
        void Corner(float cx, float cy, float from)
        {
            for (int i = 1; i <= 8; i++)
            {
                float a = from + i * MathF.PI / 16;
                pts.Add((cx + r * MathF.Cos(a), cy + r * MathF.Sin(a)));
            }
        }
        Corner(x1 - r, y0 + r, -MathF.PI / 2);
        pts.Add((x1, y1 - r));
        Corner(x1 - r, y1 - r, 0);
        pts.Add((x0 + r, y1));
        Corner(x0 + r, y1 - r, MathF.PI / 2);
        pts.Add((x0, y0 + r));
        Corner(x0 + r, y0 + r, MathF.PI);
        pts.Add((8, y0));

        float total = 0;
        for (int i = 1; i < pts.Count; i++)
            total += MathF.Sqrt(MathF.Pow(pts[i].X - pts[i - 1].X, 2) + MathF.Pow(pts[i].Y - pts[i - 1].Y, 2));
        float left = total * Math.Clamp(fraction, 0, 1);
        var xy = new System.Collections.Generic.List<float> { pts[0].X, pts[0].Y };
        for (int i = 1; i < pts.Count && left > 0; i++)
        {
            float dx = pts[i].X - pts[i - 1].X, dy = pts[i].Y - pts[i - 1].Y, len = MathF.Sqrt(dx * dx + dy * dy);
            float k = MathF.Min(1, left / len);
            xy.Add(pts[i - 1].X + dx * k);
            xy.Add(pts[i - 1].Y + dy * k);
            left -= len;
        }
        return xy.ToArray();
    }
}
