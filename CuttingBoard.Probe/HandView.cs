using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace CuttingBoard.Probe;

/// <summary>The trackpad with the fingers on it now, each drawn as its contact ellipse in its role's colour, and a
/// cross where the moving finger last lifted.</summary>
internal sealed class HandView : Control
{
    private readonly GameHand _hand;
    private static readonly Font LabelFont = new("Segoe UI", 9f, FontStyle.Bold);

    public HandView(GameHand hand)
    {
        _hand = hand;
        DoubleBuffered = true;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
        BackColor = ProbeUi.Tile;
    }

    internal static Color ColorOf(GameHand.Role r) => r switch
    {
        GameHand.Role.Mover => Color.FromArgb(96, 165, 250),
        GameHand.Role.Thumb => Color.FromArgb(251, 146, 60),
        GameHand.Role.Index => Color.FromArgb(74, 222, 128),
        GameHand.Role.Ring => Color.FromArgb(192, 132, 252),
        _ => Color.FromArgb(161, 161, 170),
    };

    internal static string NameOf(GameHand.Role r) => r switch
    {
        GameHand.Role.Mover => "Moves",
        GameHand.Role.Thumb => "Thumb: right",
        GameHand.Role.Index => "Index: left",
        GameHand.Role.Ring => "Ring: nothing",
        _ => "?",
    };

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        // The pad at its own proportions, as large as fits.
        double s = Math.Min((Width - 2) / _hand.WidthMm, (Height - 2) / _hand.HeightMm);
        float pw = (float)(_hand.WidthMm * s), ph = (float)(_hand.HeightMm * s);
        float ox = (Width - pw) / 2, oy = (Height - ph) / 2;
        using (var pad = new Pen(ProbeUi.Divider, 1.5f))
        using (var fill = new SolidBrush(ProbeUi.Paper))
        {
            using GraphicsPath path = Rounded(new RectangleF(ox, oy, pw, ph), 14);
            g.FillPath(fill, path);
            g.DrawPath(pad, path);
        }

        if (_hand.LastMover is { } lm)
        {
            float x = ox + (float)(lm.X * s), y = oy + (float)(lm.Y * s);
            using var cross = new Pen(ColorOf(GameHand.Role.Mover), 1.5f) { DashStyle = DashStyle.Dot };
            g.DrawLine(cross, x - 8, y - 8, x + 8, y + 8);
            g.DrawLine(cross, x - 8, y + 8, x + 8, y - 8);
        }

        Font font = LabelFont;
        foreach (GameHand.Finger f in _hand.Snapshot)
        {
            float x = ox + (float)(f.X * s), y = oy + (float)(f.Y * s);
            float a = (float)Math.Max(f.MajorMm * s, 18), b = (float)Math.Max(f.MinorMm * s, 18);
            Color c = ColorOf(f.Role);
            GraphicsState st = g.Save();
            g.TranslateTransform(x, y);
            g.RotateTransform((float)f.AngleDeg);
            using (var br = new SolidBrush(Color.FromArgb(f.Palm ? 90 : 200, c)))
                g.FillEllipse(br, -b / 2, -a / 2, b, a);
            if (f.Up != 0)
                using (var ring = new Pen(Color.White, 2f))
                    g.DrawEllipse(ring, -b / 2 - 3, -a / 2 - 3, b + 6, a + 6);
            g.Restore(st);
            using var tb = new SolidBrush(c);
            g.DrawString(NameOf(f.Role), font, tb, x + b / 2 + 6, y - 8);
        }
    }

    private static GraphicsPath Rounded(RectangleF r, float rad) => ProbeUi.Rounded(r, rad);
}

/// <summary>Windows' speed as learned: a bar per finger speed, slow to fast, its pixels per mm under it.</summary>
internal sealed class CurveView : Control
{
    public double?[] Values = new double?[6];

    public CurveView()
    {
        DoubleBuffered = true;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
        BackColor = ProbeUi.Tile;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        int n = Values.Length;
        double max = 1;
        foreach (double? v in Values)
            if (v is double d)
                max = Math.Max(max, d);
        int col = Width / n, barH = Height - 26;
        for (int i = 0; i < n; i++)
        {
            var cell = new Rectangle(i * col, 0, col, Height);
            if (Values[i] is double v)
            {
                int h = Math.Max(2, (int)(barH * v / max));
                using var b = new SolidBrush(ProbeUi.Accent);
                g.FillRectangle(b, cell.X + col / 2 - 6, 8 + barH - h, 12, h);
                TextRenderer.DrawText(g, v.ToString("0.0"), ProbeUi.Small, new Rectangle(cell.X, Height - 18, col, 18), ProbeUi.Text, TextFormatFlags.HorizontalCenter);
            }
            else
            {
                using var b = new SolidBrush(ProbeUi.Divider);
                g.FillRectangle(b, cell.X + col / 2 - 6, 8 + barH - 2, 12, 2);
                TextRenderer.DrawText(g, "–", ProbeUi.Small, new Rectangle(cell.X, Height - 18, col, 18), ProbeUi.Dim, TextFormatFlags.HorizontalCenter);
            }
        }
        TextRenderer.DrawText(g, "slow", ProbeUi.Small, new Point(0, 0), ProbeUi.Dim);
        TextRenderer.DrawText(g, "fast", ProbeUi.Small, new Rectangle(0, 0, Width, 16), ProbeUi.Dim, TextFormatFlags.Right);
    }
}

/// <summary>The live numbers: frames a second, the longest gap, a button's trip through Windows, the last finger.</summary>
internal sealed class StatsView : Control
{
    private readonly GameHand _hand;

    public StatsView(GameHand hand)
    {
        _hand = hand;
        DoubleBuffered = true;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
        BackColor = ProbeUi.Tile;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        int third = Width / 3;
        Tile(g, 0, 0, $"{_hand.FrameRate}", "frames a second", ProbeUi.Text);
        Tile(g, third, 0, $"{_hand.Bunched}", "came late, bunched", _hand.Bunched > 5 ? ProbeUi.Warn : ProbeUi.Text);
        Tile(g, 2 * third, 0, _hand.LastButtonMs < 0 ? "–" : $"{_hand.LastButtonMs:0} ms", "a click's trip", ProbeUi.Text);
        using (var pen = new Pen(ProbeUi.Divider))
            g.DrawLine(pen, 0, 62, Width, 62);
        if (_hand.LastRole is GameHand.Role r)
        {
            string name = r == GameHand.Role.Mover ? "Moves" : r.ToString();
            TextRenderer.DrawText(g, name, ProbeUi.Big, new Point(0, 72), HandView.ColorOf(r));
            TextRenderer.DrawText(g, "last finger", ProbeUi.Small, new Point(0, 104), ProbeUi.Dim);
            Tile(g, third, 72, $"{_hand.LastDx:+0;-0}", "mm across", ProbeUi.Text);
            Tile(g, 2 * third, 72, $"{_hand.LastDy:+0;-0}", "mm down", ProbeUi.Text);
        }
        else
            TextRenderer.DrawText(g, "Touch the trackpad", ProbeUi.Body, new Point(0, 80), ProbeUi.Dim);
    }

    private static void Tile(Graphics g, int x, int y, string value, string caption, Color color)
    {
        TextRenderer.DrawText(g, value, ProbeUi.Big, new Point(x, y), color);
        TextRenderer.DrawText(g, caption, ProbeUi.Small, new Point(x, y + 32), ProbeUi.Dim);
    }
}
