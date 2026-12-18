using System.Runtime.InteropServices;
using Microsoft.UI.Xaml.Media;
using Point = Windows.Foundation.Point;

namespace AmtPtpControlPanel.WinUI3
{
    /// <summary>
    /// Digits as outlines (Segoe UI Bold's, from Windows), for a number in a circle. Text is drawn on whole pixels, so a
    /// digit 5 px wide in a 20 px circle always sits half a pixel to one side, another amount for each digit (measured
    /// 0.3 to 0.9 px, user 2026-12-18). A shape can sit between pixels: its ink is centred exactly, at every size and scale.
    /// </summary>
    internal static class DigitShape
    {
        private const int Em = 1000;

        private sealed record Figure(Point Start, List<Point[]> Parts);   // a part: 1 point a line, 3 a Bézier curve

        private static readonly Dictionary<char, (List<Figure> Figures, double Advance)> s_glyphs = new();

        /// <summary>The digits <paramref name="size"/> high as text of that size would be, their ink centred in a square of
        /// <paramref name="box"/>; null when the font gives no outline.</summary>
        public static PathGeometry? Centred(string digits, double size, double box)
        {
            double x = 0, l = double.MaxValue, t = double.MaxValue, r = double.MinValue, b = double.MinValue;
            var placed = new List<(Figure Figure, double X)>();
            foreach (char c in digits)
            {
                if (Glyph(c) is not { } g)
                    return null;
                foreach (Figure f in g.Figures)
                {
                    placed.Add((f, x));
                    // a curve's control points can lie outside it, never by much here: the font puts points at its extremes
                    foreach (Point p in f.Parts.Select(part => part[^1]).Append(f.Start))
                        (l, t, r, b) = (Math.Min(l, p.X + x), Math.Min(t, p.Y), Math.Max(r, p.X + x), Math.Max(b, p.Y));
                }
                x += g.Advance;
            }
            if (placed.Count == 0)
                return null;
            double k = size / Em, dx = box / 2 - (l + r) / 2 * k, dy = box / 2 - (t + b) / 2 * k;
            if (digits == "1")
                dx -= size * 0.028;   // its stem is right of its middle: halfway from its outline's centre to its weight's, so it looks centred
            var shape = new PathGeometry { FillRule = FillRule.Nonzero };
            foreach (var (f, at) in placed)
            {
                Point To(Point p) => new((p.X + at) * k + dx, p.Y * k + dy);
                var figure = new PathFigure { StartPoint = To(f.Start), IsClosed = true, IsFilled = true };
                foreach (Point[] part in f.Parts)
                    figure.Segments.Add(part.Length == 1
                        ? new LineSegment { Point = To(part[0]) }
                        : new BezierSegment { Point1 = To(part[0]), Point2 = To(part[1]), Point3 = To(part[2]) });
                shape.Figures.Add(figure);
            }
            return shape;
        }

        private static (List<Figure> Figures, double Advance)? Glyph(char c)
        {
            if (s_glyphs.TryGetValue(c, out var known))
                return known;
            IntPtr dc = CreateCompatibleDC(IntPtr.Zero);
            IntPtr font = CreateFontW(-Em, 0, 0, 0, 700, 0, 0, 0, 1 /* DEFAULT_CHARSET */, 0, 0, 0, 0, "Segoe UI");
            IntPtr old = SelectObject(dc, font);
            try
            {
                var same = new MAT2 { M11 = 0x10000, M22 = 0x10000 };
                const uint Bezier = 3;   // GGO_BEZIER
                uint size = GetGlyphOutlineW(dc, c, Bezier, out GLYPHMETRICS m, 0, null, ref same);
                if (size == 0 || size == uint.MaxValue)
                    return null;
                var data = new byte[size];
                if (GetGlyphOutlineW(dc, c, Bezier, out m, size, data, ref same) == uint.MaxValue)
                    return null;
                return s_glyphs[c] = (Read(data), m.CellIncX);
            }
            finally
            {
                SelectObject(dc, old);
                DeleteObject(font);
                DeleteDC(dc);
            }
        }

        /// <summary>TTPOLYGONHEADERs (size, type, start), each with its TTPOLYCURVEs (type, count, points in 16.16, y up).</summary>
        private static List<Figure> Read(byte[] d)
        {
            Point At(int i) => new(BitConverter.ToInt32(d, i) / 65536.0, -BitConverter.ToInt32(d, i + 4) / 65536.0);
            var figures = new List<Figure>();
            for (int i = 0; i + 16 <= d.Length;)
            {
                int end = i + BitConverter.ToInt32(d, i);
                var f = new Figure(At(i + 8), new List<Point[]>());
                for (i += 16; i + 4 <= end;)
                {
                    int step = BitConverter.ToInt16(d, i) == 1 ? 1 : 3, count = BitConverter.ToInt16(d, i + 2);   // 1: TT_PRIM_LINE
                    i += 4;
                    for (int n = 0; n + step <= count; n += step)
                        f.Parts.Add(Enumerable.Range(n, step).Select(j => At(i + j * 8)).ToArray());
                    i += count * 8;
                }
                figures.Add(f);
                i = end;
            }
            return figures;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct GLYPHMETRICS
        {
            public uint BlackBoxX, BlackBoxY;
            public int OriginX, OriginY;
            public short CellIncX, CellIncY;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MAT2
        {
            public int M11, M12, M21, M22;   // 16.16
        }

        [DllImport("gdi32.dll")]
        private static extern uint GetGlyphOutlineW(IntPtr dc, uint c, uint format, out GLYPHMETRICS metrics, uint size, byte[]? data, ref MAT2 matrix);
        [DllImport("gdi32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr CreateFontW(int height, int width, int escapement, int orientation, int weight, uint italic, uint underline,
                                                 uint strikeOut, uint charSet, uint outPrecision, uint clipPrecision, uint quality, uint pitch, string face);
        [DllImport("gdi32.dll")]
        private static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")]
        private static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
        [DllImport("gdi32.dll")]
        private static extern bool DeleteObject(IntPtr o);
        [DllImport("gdi32.dll")]
        private static extern bool DeleteDC(IntPtr dc);
    }
}
