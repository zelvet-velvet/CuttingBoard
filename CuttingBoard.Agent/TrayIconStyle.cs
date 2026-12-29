using System;

namespace CuttingBoard.Agent;

/// <summary>
/// The tray icon styles, drawn exactly as the designs in the folio (<c>Tools/screens/tray_icons.py</c>, Vellum
/// "Tray icon · compare"): coordinates are on the 16 x 16 design grid. The choice is in the shared settings file, read
/// again whenever the icon is drawn, so the settings app only has to write it (and tell the agent).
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
        ('N', "Percentage in digits"),
        ('W', "Pad, digits when low"),
    };

    /// <summary>Style W shows the digits at this level and below, the pad above it.</summary>
    public const int DigitsAtOrBelow = 20;

    /// <summary>In the shared settings file (Settings), so the app's pick and the tray menu's are the same one.</summary>
    public static char Current
    {
        get
        {
            string s = Settings.Get(Settings.TrayIconStyle, "");
            if (s.Length == 1)
            {
                char c = char.ToUpperInvariant(s[0]);
                foreach (var (id, _) in All)
                    if (id == c)
                        return c;
            }
            return Default;
        }
        set => Settings.Set(Settings.TrayIconStyle, value.ToString());
    }

    /// <summary>The colours any style can have: Plain (white, black on a light taskbar, as Windows' own), Theme (the pad
    /// filled with the app theme's card colour, the level in its accent), Accent (the whole pad in the accent). The shape keeps
    /// its size: smaller on a tile was too small to read (user 2026-12-18). The number has a square tile. The folio's "Tray
    /// icon themes".</summary>
    public static readonly string[] Colours = { "Plain", "Theme", "Accent" };

    public static string Colour
    {
        get
        {
            string s = Settings.Get(Settings.TrayIconColour, "");
            return Array.IndexOf(Colours, s) >= 0 ? s : Colours[0];
        }
        set => Settings.Set(Settings.TrayIconColour, value);
    }

    private readonly record struct Tile(uint Card, uint Text, uint Dim, uint Accent, uint OnAccent);

    /// <summary>The app themes' colours (Themes.cs), with the names they had before.</summary>
    private static Tile Of(string theme) => theme switch
    {
        "night" or "maple" => new(0x2E2529, 0xF5E9DC, 0xB3A29A, 0xEDB57C, 0x2A1B10),
        "aluminium" => new(0xF6F7F8, 0x15181C, 0x4E5661, 0x1D5FA6, 0xFFFFFF),
        "tomato" or "board" or "paper" => new(0xFBF8F3, 0x2E2826, 0x65574C, 0xB93A2B, 0xFFFFFF),
        "oak" or "wood" => new(0xF6ECDC, 0x33271E, 0x624C38, 0x7B4B22, 0xFFFFFF),
        _ => new(0x202021, 0xF5F5F5, 0x9A9A9C, 0xF5F5F5, 0x0B0B0C),
    };

    private const uint LowTile = 0xF7A64A, OnLowTile = 0x1A1005;
    private const uint RedTile = 0xD63A30, OnRedTile = 0xFFFFFF;   // Night's low one on Accent: amber is too near its wood

    /// <summary>Taskbar colours, as Windows draws its own tray glyphs.</summary>
    private readonly record struct Palette(uint Fg, uint Warn, uint Loud, uint Dim);

    private static readonly Palette Dark = new(0xFFFFFF, 0xF7A64A, 0xFF6B60, 0x8A8A8A);
    private static readonly Palette Light = new(0x1A1A1A, 0x9A4A00, 0xC42B1C, 0x8A8A8A);

    /// <summary>The icon for a level (null: not connected), or 0 when drawing failed. R-V show progress only (the
    /// tooltip has the exact %); N and W show the number in a pixel font, which stays legible at 16 px. Every pad
    /// style is the trackpad's shape filling the square edge to edge. Nothing thinner than 1.5 units (2 px at 125 %): frames 1.5, the U trace 4.5; any level
    /// mark is at least 2 units, so 5 % still shows.</summary>
    public static IntPtr Draw(char style, string colour, string theme, int? level, bool lightTaskbar, int size, bool charging = false) =>
        Render(style, colour, theme, level, lightTaskbar, size, charging).ToIcon();

    /// <summary>The icon's pixels, for the settings app's picker as well as the tray.</summary>
    /// <param name="charging">On a charger or cable and not full (folio "Tray icon charging", option B, user 2026-12-29): a
    /// bolt across the middle in the level's colour, a gap round it of the pad's colour (cut out, with no pad); the number
    /// styles show the bolt in place of the digits. Nothing low to warn about while it charges: no orange, no amber tile.</param>
    public static IconCanvas Render(char style, string colour, string theme, int? level, bool lightTaskbar, int size, bool charging = false)
    {
        Palette p = lightTaskbar ? Light : Dark;
        uint col = level is not int v ? p.Dim : v > 20 || charging ? p.Fg : v >= 10 ? p.Warn : p.Loud;
        uint track = level is null ? p.Dim : p.Fg;
        uint ink = col;   // the frame; col is the level and the digits
        bool tile = colour != Colours[0], framed = true;   // not framed: the coloured pad is the frame
        // on a colour a shape fills the whole square, as the number does: inside its line of pad it was too small as flat as the
        // trackpad (user 2026-12-18). tall: how much further up and down than the trackpad's 13
        float tall = tile ? 1.5f : 0;
        // W: style R while the level is comfortable, the exact number once it matters.
        if (style == 'W')
            style = level is int w && w <= DigitsAtOrBelow ? 'N' : 'R';
        bool some = level is > 0;
        float frac = some ? level!.Value / 100f : 0;

        // Frame: centre line 0.75 .. 15.25 x 2.25 .. 13.75; inner edge 1.5 .. 14.5 x 3 .. 13.
        var c = new IconCanvas(size);
        uint under = 0;   // the pad's colour (tile only)
        bool lowTile = false;
        if (tile)
        {
            Tile t = Of(theme);
            bool accent = colour == "Accent", low = level is int now && now <= DigitsAtOrBelow && !charging;
            lowTile = low;
            bool red = accent && t == Of("night");
            under = low ? red ? RedTile : LowTile : accent ? t.Accent : t.Card;
            ink = low ? red ? OnRedTile : OnLowTile : accent ? t.OnAccent : level is null ? t.Dim : t.Text;
            col = low || accent || level is null ? ink : t.Accent;
            track = ink;
            // a pad that stands out from the taskbar is its own outline, and nothing on it reaches its edge: a dark mark there
            // would run into a dark taskbar, a light one into a light. One that blends in has a frame, which then stands out
            // (user 2026-12-18)
            framed = Contrast(under, lightTaskbar ? 0xEEEEEEu : 0x1C1C1Cu) < 1.8;
            if (style == 'N')
                c.FillRoundRect(0, 0, 16, 16, 3.2f, under);
            else if (framed)   // a little inside the frame, so it doesn't show round it
                c.FillRoundRect(0.75f, 2.25f - tall, 14.5f, 11.5f + 2 * tall, 2.5f, under);
            else
                c.FillRoundRect(0, 1.5f - tall, 16, 13 + 2 * tall, 3.2f, under);
        }

        // the room for the level: 1 inside the frame, or 2 inside a pad without one
        float left = framed ? 2.5f : 2, room = 16 - 2 * left, top = 1.5f - tall + left, high = 13 + 2 * tall - 2 * left;

        switch (style)
        {
            case 'N': // the number itself, in a pixel font as large as the square allows
                if (charging)
                    break;   // the bolt instead: across the digits neither read (user 2026-12-29)
                if (level is not int n)
                    Digits(c, "--", col, tile);
                else if (n >= 100) // three digits don't fit: a full solid pad says it
                    c.FillRoundRect(0.5f, 2, 15, 12, 2.64f, col);
                else
                    Digits(c, Math.Max(n, 0).ToString(), col, tile);
                break;

            case 'S': // outline, filled from the bottom up like a glass
                if (framed)
                    Frame(c, ink, tall);
                if (some)
                {
                    float h = MathF.Max(high * frac, 2);
                    c.FillRoundRect(left, top + high - h, room, h, 1.1f, col);
                }
                break;

            case 'T': // outline with four bars inside, one per quarter
                if (framed)
                    Frame(c, ink, tall);
                int lit = some ? Math.Min(4, (level!.Value + 24) / 25) : 0;
                for (int i = 0; i < 4; i++)
                    c.FillRoundRect(left + i * 2.9f * room / 11, top, 2.2f * room / 11, high, 0.6f, i < lit ? col : ink, i < lit ? 1 : 0.22f);
                break;

            case 'U': // the outline itself is the level, traced clockwise from the top centre
            {
                // folio "Tray icon trace" C (user 2026-12-29): 4.5 units thick, on a faint track of the level's own colour
                // (not grey), both ends cut straight
                float inset = framed ? 0 : 1;   // a line of the pad stays round it
                var (x0, y0, x1, y1, r) = TraceBox(inset, tall);
                if (level is null)
                    c.StrokeRoundRect(x0, y0, x1 - x0, y1 - y0, r, TraceWidth, track, 0.35f);
                else
                    c.StrokeRoundRect(x0, y0, x1 - x0, y1 - y0, r, TraceWidth, col, lowTile ? 0.12f : 0.25f);
                if (some)
                    c.StrokePolyline(Trace(MathF.Max(frac, 0.06f), inset, tall), TraceWidth, col, flatEnds: true);
                break;
            }

            case 'V': // the whole trackpad is the meter: solid, faint where empty, full colour up to the level
                if (!framed)   // on a colour: a line of the pad stays round the level
                {
                    if (some)
                        c.FillRoundRect(1.25f, 2.75f - tall, MathF.Max(13.5f * frac, 2), 10.5f + 2 * tall, 1.9f, col);
                    break;
                }
                c.FillRoundRect(0.5f, 2 - tall, 15, 12 + 2 * tall, 2.64f, track, 0.3f);
                if (some)
                    c.FillRoundRect(0.5f, 2 - tall, 15, 12 + 2 * tall, 2.64f, col, clipRight: 0.5f + MathF.Max(15 * frac, 2.5f));
                break;

            default: // 'R': outline, filled from the left like Windows' battery glyph
                FillLeft(c, framed, ink, col, tall, level, lowTile);
                break;
        }
        if (charging)
        {
            float[] bolt = Bolt(8, 8, style == 'N' ? 13 : 11);
            if (style != 'N')   // a gap round it, so it stands apart from the level behind it
            {
                if (tile)
                    c.FillPolygon(bolt, 1.1f, under);
                else
                    c.ErasePolygon(bolt, 1.1f);
            }
            c.FillPolygon(bolt, 0, col);
        }
        return c;
    }

    /// <summary>Lucide's "zap" as a closed outline (its points on the 24 grid), centred on cx, cy and height units tall.</summary>
    private static float[] Bolt(float cx, float cy, float height)
    {
        ReadOnlySpan<float> zap = [13, 2, 3, 14, 12, 14, 11, 22, 21, 10, 12, 10];
        float k = height / 20;
        var pts = new float[zap.Length];
        for (int i = 0; i < zap.Length; i += 2)
        {
            pts[i] = cx + (zap[i] - 12) * k;
            pts[i + 1] = cy + (zap[i + 1] - 12) * k;
        }
        return pts;
    }

    /// <summary>A 3 x 5 pixel font, row by row from the top, bit 2 the left column. A blocky font scaled by a whole
    /// number stays sharp at every size, where an outline font (Segoe) blurs into a smudge at 16-20 px.</summary>
    private static readonly byte[][] Font =
    {
        new byte[] { 7, 5, 5, 5, 7 }, // 0
        new byte[] { 2, 6, 2, 2, 7 }, // 1
        new byte[] { 7, 1, 7, 4, 7 }, // 2
        new byte[] { 7, 1, 7, 1, 7 }, // 3
        new byte[] { 5, 5, 7, 1, 1 }, // 4
        new byte[] { 7, 4, 7, 1, 7 }, // 5
        new byte[] { 7, 4, 7, 5, 7 }, // 6
        new byte[] { 7, 1, 1, 1, 1 }, // 7
        new byte[] { 7, 5, 7, 5, 7 }, // 8
        new byte[] { 7, 5, 7, 1, 7 }, // 9
    };
    private static readonly byte[] Dash = { 0, 0, 7, 0, 0 };

    /// <summary>One or two characters of <see cref="Font"/>, centred, each font cell k x k pixels with k as large as two
    /// digits allow (16 px: 2, 20-24 px: 3, 28-32 px: 4, the settings picker's 48 px: 7), a gap of k - 1 between them.
    /// On a tile at least a pixel of it stays free on each side.</summary>
    private static void Digits(IconCanvas c, string text, uint col, bool tile)
    {
        int size = c.Size, k = 1;
        while (6 * (k + 1) + Math.Max(1, k) <= size)
            k++;
        int mid = k, gap = Math.Max(1, k - 1), edge = Math.Max(1, size / 16);
        while (tile && 2 * (2 * k + mid) + gap > size - 2 * edge)
        {
            if (mid == k && k > 2)
                mid--;   // a narrower middle column first: as tall and as bold as without a tile
            else
                mid = --k;
            gap = Math.Max(1, k - 1);
        }
        int wide = 2 * k + mid, w = text.Length * wide + (text.Length - 1) * gap;
        int x0 = (size - w) / 2, y0 = (size - 5 * k) / 2;
        for (int i = 0; i < text.Length; i++)
        {
            byte[] rows = text[i] is >= '0' and <= '9' ? Font[text[i] - '0'] : Dash;
            int gx = x0 + i * (wide + gap);
            for (int r = 0; r < 5; r++)
                for (int b = 0; b < 3; b++)
                    if ((rows[r] & (4 >> b)) != 0)
                        c.FillPixels(gx + (b == 0 ? 0 : b == 1 ? k : k + mid), y0 + r * k, b == 1 ? mid : k, k, col);
        }
    }

    /// <summary>WCAG contrast of two colours, 1 to 21.</summary>
    private static double Contrast(uint a, uint b)
    {
        static double Lum(uint c)
        {
            static double Lin(uint v) => v / 255.0 <= 0.04045 ? v / 255.0 / 12.92 : Math.Pow((v / 255.0 + 0.055) / 1.055, 2.4);
            return 0.2126 * Lin((c >> 16) & 0xFF) + 0.7152 * Lin((c >> 8) & 0xFF) + 0.0722 * Lin(c & 0xFF);
        }
        double x = Lum(a), y = Lum(b);
        return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05);
    }

    /// <summary>Style R (folio "Tray icon fill", option A4, user 2026-12-29: inside two units of pad 46 % looked like 30 %).
    /// The room for the level is one unit inside the pad (touching the frame's inside), its corners following the pad's;
    /// the part still empty is a faint wash of the level's colour, so what is left is a shape you see at 16-20 px; the
    /// level's end sits on a whole pixel, so the edge between them is sharp.</summary>
    private static void FillLeft(IconCanvas c, bool framed, uint ink, uint col, float tall, int? level, bool lowTile)
    {
        if (framed)
            Frame(c, ink, tall);
        float m = framed ? 1.5f : 1, r = framed ? 11.5f * 0.22f - 0.75f : 3.2f - 1;
        float room = 16 - 2 * m, top = 1.5f - tall + m, high = 13 + 2 * tall - 2 * m;
        if (level is not int v)
            return;
        // dark on the amber low tile: fainter, or it turns brown
        c.FillRoundRect(m, top, room, high, r, col, lowTile ? 0.12f : 0.25f);
        if (v <= 0)
            return;
        float k = c.Size / 16f;
        float w = MathF.Max(2, MathF.Round((m + MathF.Max(2, room * Math.Min(v, 100) / 100f)) * k) / k - m);
        c.FillRoundRect(m, top, room, high, r, col, clipRight: m + w);
    }

    /// <summary>The Magic Trackpad's outline (160 x 115 mm: wider than tall) filling the square, 1.5 unit stroke.</summary>
    private static void Frame(IconCanvas c, uint col, float tall) =>
        c.StrokeRoundRect(0.75f, 2.25f - tall, 14.5f, 11.5f + 2 * tall, 11.5f * 0.22f, 1.5f, col);

    /// <summary>The first <paramref name="fraction"/> of the outline of style U (x 1.25..14.75, y 2.75..13.25, corner 2.6),
    /// from the top centre, clockwise, as points.</summary>
    private const float TraceWidth = 4.5f;

    /// <summary>Style U's centre line: its outer edge <paramref name="inset"/> inside the square, the outer corner as it
    /// was at 2.5 units (3.85, less 0.6 per unit of inset).</summary>
    private static (float X0, float Y0, float X1, float Y1, float R) TraceBox(float inset, float tall)
    {
        float h = TraceWidth / 2;
        return (inset + h, 1.5f - tall + inset + h, 16 - inset - h, 14.5f + tall - inset - h, MathF.Max(0.5f, 3.85f - 0.6f * inset - h));
    }

    private static float[] Trace(float fraction, float inset, float tall)
    {
        var (x0, y0, x1, y1, r) = TraceBox(inset, tall);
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
