using System;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace CuttingBoard.Probe;

/// <summary>The last few seconds of the highest finger pressure, with the click (button down) shaded and the
/// firm-press threshold as a line.</summary>
internal sealed class PressureGraph : Control
{
    private const int Capacity = 2048;
    private const int WindowMs = 4000;
    private const int MaxPressure = 255;

    private readonly long[] _ms = new long[Capacity];
    private readonly int[] _p = new int[Capacity];
    private readonly bool[] _btn = new bool[Capacity];
    private int _head, _count;
    private bool _dirty;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int Threshold { get; set; } = 150;

    private long Now { get; set; }

    public PressureGraph()
    {
        DoubleBuffered = true;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
        BackColor = Color.FromArgb(24, 24, 27);
    }

    public void Add(long ms, int pressure, bool button)
    {
        _ms[_head] = ms;
        _p[_head] = pressure;
        _btn[_head] = button;
        _head = (_head + 1) % Capacity;
        _count = Math.Min(_count + 1, Capacity);
        _dirty = true;
    }

    /// <summary>Repaints if something was added since the last call (called from a ~30 fps timer).</summary>
    public void Tick(long now)
    {
        Now = now;
        if (_dirty)
        {
            _dirty = false;
            Invalidate();
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.Clear(BackColor);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        int w = ClientSize.Width, h = ClientSize.Height;
        float X(long ms) => w - (Now - ms) * (float)w / WindowMs;
        float Y(int p) => h - 4 - p * (h - 8f) / MaxPressure;

        using var grid = new Pen(Color.FromArgb(50, 50, 56));
        using var font = new Font("Segoe UI", 8f);
        using var dim = new SolidBrush(Color.FromArgb(140, 140, 150));
        for (int p = 50; p < MaxPressure; p += 50)
        {
            g.DrawLine(grid, 0, Y(p), w, Y(p));
            g.DrawString(p.ToString(), font, dim, 2, Y(p) - 14);
        }

        // Click shading, then the pressure line.
        using var click = new SolidBrush(Color.FromArgb(60, 96, 165, 250));
        using var line = new Pen(Color.White, 1.6f);
        PointF? prev = null;
        float? clickStart = null;
        for (int i = 0; i < _count; i++)
        {
            int k = (_head - _count + i + Capacity) % Capacity;
            if (Now - _ms[k] > WindowMs)
                continue;
            float x = X(_ms[k]);
            if (_btn[k] && clickStart is null)
                clickStart = x;
            if (!_btn[k] && clickStart is float cs)
            {
                g.FillRectangle(click, cs, 0, x - cs, h);
                clickStart = null;
            }
            var pt = new PointF(x, Y(_p[k]));
            if (prev is PointF pp)
                g.DrawLine(line, pp, pt);
            prev = pt;
        }
        if (clickStart is float open)
            g.FillRectangle(click, open, 0, w - open, h);

        using var thr = new Pen(Color.FromArgb(247, 166, 74), 1.4f) { DashStyle = DashStyle.Dash };
        g.DrawLine(thr, 0, Y(Threshold), w, Y(Threshold));
        using var orange = new SolidBrush(Color.FromArgb(247, 166, 74));
        g.DrawString($"firm ≥ {Threshold}", font, orange, w - 70, Y(Threshold) - 15);
        g.DrawString("blue = button down", font, dim, 34, 2);
    }
}
