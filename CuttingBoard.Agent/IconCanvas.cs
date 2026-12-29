using System;

namespace CuttingBoard.Agent;

/// <summary>
/// A tiny vector canvas for the tray icon. Shapes are given on the 16 x 16 design grid of the tray icon
/// designs (the folio's <c>Tools/screens/tray_icons.py</c>) and drawn at the real icon size, so the icon is as
/// sharp as Windows' own at every scale. Shapes are anti-aliased from their signed distance (coverage =
/// 0.5 - distance in pixels).
/// Pixels are kept premultiplied while drawing and handed to Windows as straight alpha.
/// </summary>
internal sealed unsafe class IconCanvas
{
    private readonly int _size;
    private readonly float _scale;       // pixels per design unit
    private readonly float[] _px;        // premultiplied r, g, b, a per pixel, 0..1

    public IconCanvas(int size)
    {
        _size = size;
        _scale = size / 16f;
        _px = new float[size * size * 4];
    }

    // ------------------------------------------------------------------ shapes (design units)

    /// <summary>A rounded rectangle's outline, the stroke centred on the edge as in SVG.</summary>
    public void StrokeRoundRect(float x, float y, float w, float h, float r, float sw, uint rgb, float opacity = 1)
    {
        float cx = x + w / 2, cy = y + h / 2, hw = w / 2, hh = h / 2;
        Paint(rgb, opacity, (px, py) => MathF.Abs(RoundRect(px - cx, py - cy, hw, hh, r)) - sw / 2);
    }

    /// <summary>A filled rounded rectangle, optionally cut off to the right of <paramref name="clipRight"/>
    /// (a straight edge, as an SVG clip path).</summary>
    public void FillRoundRect(float x, float y, float w, float h, float r, uint rgb, float opacity = 1,
        float clipRight = float.PositiveInfinity)
    {
        if (w <= 0 || h <= 0)
            return;
        float cx = x + w / 2, cy = y + h / 2, hw = w / 2, hh = h / 2;
        r = MathF.Min(r, MathF.Min(hw, hh));
        Paint(rgb, opacity, (px, py) => MathF.Max(RoundRect(px - cx, py - cy, hw, hh, r), px - clipRight));
    }

    /// <summary>A full circle's outline.</summary>
    public void StrokeCircle(float cx, float cy, float r, float sw, uint rgb, float opacity = 1) =>
        Paint(rgb, opacity, (px, py) => MathF.Abs(Len(px - cx, py - cy) - r) - sw / 2);

    /// <summary>An arc from 12 o'clock, clockwise, over <paramref name="fraction"/> of the circle, round ends.</summary>
    public void StrokeArc(float cx, float cy, float r, float sw, float fraction, uint rgb, float opacity = 1)
    {
        float sweep = Math.Clamp(fraction, 0, 1) * MathF.Tau;
        float ex = cx + r * MathF.Sin(sweep), ey = cy - r * MathF.Cos(sweep);
        Paint(rgb, opacity, (px, py) =>
        {
            float dx = px - cx, dy = py - cy;
            float a = MathF.Atan2(dx, -dy);
            if (a < 0)
                a += MathF.Tau;
            if (a <= sweep)
                return MathF.Abs(Len(dx, dy) - r) - sw / 2;
            return MathF.Min(Len(px - cx, py - (cy - r)), Len(px - ex, py - ey)) - sw / 2;
        });
    }

    /// <summary>An open polyline (the check mark), round joins and ends; <paramref name="flatEnds"/>: its two ends cut
    /// straight across instead, only the first and last segments at their own ends, so a ring that nearly closes isn't cut
    /// where its end nears its start.</summary>
    public void StrokePolyline(float[] xy, float sw, uint rgb, float opacity = 1, bool flatEnds = false) =>
        Paint(rgb, opacity, (px, py) =>
        {
            float d = float.MaxValue;
            int last = xy.Length - 4;
            for (int i = 0; i <= last; i += 2)
            {
                float ax = xy[i], ay = xy[i + 1], bx = xy[i + 2], by = xy[i + 3];
                float v = Segment(px, py, ax, ay, bx, by) - sw / 2;
                if (flatEnds)
                {
                    float len = MathF.Max(Len(bx - ax, by - ay), 1e-4f);
                    float along = ((px - ax) * (bx - ax) + (py - ay) * (by - ay)) / len;
                    if (i == 0)
                        v = MathF.Max(v, -along);
                    if (i == last)
                        v = MathF.Max(v, along - len);
                }
                d = MathF.Min(d, v);
            }
            return d;
        });

    /// <summary>A filled polygon (x, y pairs), grown by <paramref name="grow"/> units all round.</summary>
    public void FillPolygon(float[] xy, float grow, uint rgb, float opacity = 1) =>
        Paint(rgb, opacity, (px, py) => Polygon(px, py, xy) - grow);

    /// <summary>Cuts a polygon, grown by <paramref name="grow"/>, out of what is drawn: it turns transparent there.</summary>
    public void ErasePolygon(float[] xy, float grow)
    {
        for (int y = 0; y < _size; y++)
            for (int x = 0; x < _size; x++)
            {
                float d = (Polygon((x + 0.5f) / _scale, (y + 0.5f) / _scale, xy) - grow) * _scale;
                float cov = Math.Clamp(0.5f - d, 0, 1);
                if (cov <= 0)
                    continue;
                int i = (y * _size + x) * 4;
                for (int k = 0; k < 4; k++)
                    _px[i + k] *= 1 - cov;
            }
    }

    // ------------------------------------------------------------------ whole pixels

    /// <summary>The icon's size in pixels.</summary>
    public int Size => _size;

    /// <summary>A block of whole pixels, not anti-aliased: the digits' pixel font, which must stay crisp.</summary>
    public void FillPixels(int x, int y, int w, int h, uint rgb, float opacity = 1)
    {
        for (int py = Math.Max(0, y); py < Math.Min(_size, y + h); py++)
            for (int px = Math.Max(0, x); px < Math.Min(_size, x + w); px++)
                Blend(px, py, rgb, opacity);
    }

    // ------------------------------------------------------------------ output

    /// <summary>The canvas as an HICON with real transparency (straight alpha). The caller destroys it.</summary>
    /// <summary>Premultiplied BGRA bytes, row by row from the top (as WriteableBitmap wants them).</summary>
    public byte[] ToBgra()
    {
        var b = new byte[_size * _size * 4];
        for (int i = 0; i < _size * _size; i++)
        {
            b[i * 4] = (byte)MathF.Round(Math.Clamp(_px[i * 4 + 2], 0, 1) * 255);
            b[i * 4 + 1] = (byte)MathF.Round(Math.Clamp(_px[i * 4 + 1], 0, 1) * 255);
            b[i * 4 + 2] = (byte)MathF.Round(Math.Clamp(_px[i * 4], 0, 1) * 255);
            b[i * 4 + 3] = (byte)MathF.Round(Math.Clamp(_px[i * 4 + 3], 0, 1) * 255);
        }
        return b;
    }

    public IntPtr ToIcon()
    {
        IntPtr dc = Native.CreateCompatibleDC(IntPtr.Zero);
        Native.BITMAPINFOHEADER bmi = new()
        {
            biSize = (uint)sizeof(Native.BITMAPINFOHEADER),
            biWidth = _size,
            biHeight = -_size,
            biPlanes = 1,
            biBitCount = 32,
        };
        void* raw;
        IntPtr color = Native.CreateDIBSection(dc, &bmi, Native.DIB_RGB_COLORS, &raw, IntPtr.Zero, 0);
        uint* ip = (uint*)raw;
        for (int i = 0; i < _size * _size; i++)
        {
            float a = _px[i * 4 + 3];
            uint A = (uint)MathF.Round(a * 255);
            uint R = 0, G = 0, B = 0;
            if (a > 0)
            {
                R = (uint)MathF.Round(Math.Clamp(_px[i * 4] / a, 0, 1) * 255);
                G = (uint)MathF.Round(Math.Clamp(_px[i * 4 + 1] / a, 0, 1) * 255);
                B = (uint)MathF.Round(Math.Clamp(_px[i * 4 + 2] / a, 0, 1) * 255);
            }
            ip[i] = (A << 24) | (R << 16) | (G << 8) | B;
        }
        IntPtr mask = Native.CreateBitmap(_size, _size, 1, 1, null); // ignored: the colour bitmap has alpha
        Native.ICONINFO info = new() { fIcon = 1, hbmMask = mask, hbmColor = color };
        IntPtr icon = Native.CreateIconIndirect(&info);
        Native.DeleteObject(color);
        Native.DeleteObject(mask);
        Native.DeleteDC(dc);
        return icon;
    }

    // ------------------------------------------------------------------ internals

    private void Paint(uint rgb, float opacity, Func<float, float, float> distance)
    {
        for (int y = 0; y < _size; y++)
        {
            for (int x = 0; x < _size; x++)
            {
                // Pixel centre in design units; distance back to pixels for the coverage.
                float d = distance((x + 0.5f) / _scale, (y + 0.5f) / _scale) * _scale;
                float cov = Math.Clamp(0.5f - d, 0, 1);
                if (cov > 0)
                    Blend(x, y, rgb, cov * opacity);
            }
        }
    }

    private void Blend(int x, int y, uint rgb, float a)
    {
        if (a <= 0)
            return;
        int i = (y * _size + x) * 4;
        float r = ((rgb >> 16) & 0xFF) / 255f, g = ((rgb >> 8) & 0xFF) / 255f, b = (rgb & 0xFF) / 255f;
        _px[i] = r * a + _px[i] * (1 - a);
        _px[i + 1] = g * a + _px[i + 1] * (1 - a);
        _px[i + 2] = b * a + _px[i + 2] * (1 - a);
        _px[i + 3] = a + _px[i + 3] * (1 - a);
    }

    private static float Len(float x, float y) => MathF.Sqrt(x * x + y * y);

    /// <summary>Signed distance from a point (relative to the centre) to a rounded rectangle.</summary>
    private static float RoundRect(float px, float py, float hw, float hh, float r)
    {
        float qx = MathF.Abs(px) - hw + r, qy = MathF.Abs(py) - hh + r;
        return Len(MathF.Max(qx, 0), MathF.Max(qy, 0)) + MathF.Min(MathF.Max(qx, qy), 0) - r;
    }

    /// <summary>Signed distance to a closed polygon: negative inside (even-odd).</summary>
    private static float Polygon(float px, float py, float[] xy)
    {
        float d = float.MaxValue;
        bool inside = false;
        int n = xy.Length;
        for (int i = 0; i < n; i += 2)
        {
            float ax = xy[i], ay = xy[i + 1], bx = xy[(i + 2) % n], by = xy[(i + 3) % n];
            d = MathF.Min(d, Segment(px, py, ax, ay, bx, by));
            if ((ay > py) != (by > py) && px < (bx - ax) * (py - ay) / (by - ay) + ax)
                inside = !inside;
        }
        return inside ? -d : d;
    }

    private static float Segment(float px, float py, float ax, float ay, float bx, float by)
    {
        float vx = bx - ax, vy = by - ay, wx = px - ax, wy = py - ay;
        float t = Math.Clamp((wx * vx + wy * vy) / (vx * vx + vy * vy), 0, 1);
        return Len(wx - vx * t, wy - vy * t);
    }
}
