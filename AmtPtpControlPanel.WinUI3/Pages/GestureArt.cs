using System.Numerics;
using CuttingBoard.Agent;
using Microsoft.UI.Composition;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Windows.Foundation;

namespace AmtPtpControlPanel.WinUI3.Pages
{
    /// <summary>
    /// A gesture drawn simply (user 2026-12-14): discs where the fingers start, on one soft shape when they move together;
    /// one evenly dotted line where they go, a small arrow where it ends. Fingers that go different ways (a pinch) each get
    /// a line. Centred and enlarged to fit. Null for the take: the firm press, a disc with rings. Small (the list): only
    /// what reads at 36 × 26.
    /// </summary>
    internal sealed class GestureArt
    {
        private sealed record Line(int[] Fingers, Point[] Path);

        public Canvas Drawing { get; }
        private readonly bool _small;
        private readonly double _w, _h;
        private readonly List<(Canvas Hand, Point[] Path)> _hands = new();
        private readonly int _ms;
        private bool _played;

        public GestureArt(GestureTake? take, double w, double h)
        {
            (_w, _h, _small) = (w, h, w < 100);
            Drawing = new Canvas { Width = w, Height = h };
            if (take is null)
            {
                foreach (var (r, op) in _small ? new[] { (6.4, 0.7) } : new[] { (28.0, 1.0), (44.0, 0.7), (62.0, 0.4) })
                    Dot(Drawing, w / 2, h / 2, r, null, _small ? "dim" : "line", _small ? 1 : 1.5).Opacity = op;
                Dot(Drawing, w / 2, h / 2, _small ? 3.2 : 17, Ui.Finger);
                return;
            }
            _ms = Math.Clamp(take.Ms, 300, 3000);
            var lines = Fit(Lines(take), take);
            double disc = _small ? 1.9 : 13;
            foreach (Line l in lines)
            {
                Point[] starts = l.Fingers.Select(f => _starts[f]).OrderBy(p => p.X).ToArray();
                if (!take.Still)
                    Dots(l.Path, starts, disc);
            }
            foreach (Line l in lines)
            {
                Point[] starts = l.Fingers.Select(f => _starts[f]).OrderBy(p => p.X).ToArray();
                var hand = new Canvas();
                _hands.Add((hand, l.Path));
                if (!_small && starts.Length > 1)
                {
                    var bow = new PointCollection();
                    foreach (Point p in Bow(starts))
                        bow.Add(p);
                    foreach (var (c, t) in new[] { ("line", disc * 3.3 + 3), ("tile", disc * 3.3) })
                    {
                        var points = new PointCollection();
                        foreach (Point p in bow)
                            points.Add(p);
                        hand.Children.Add(new Polyline
                        {
                            Points = points, Stroke = Ui.B(c), StrokeThickness = t, StrokeLineJoin = PenLineJoin.Round,
                            StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
                        });
                    }
                }
                else if (!_small)
                    Dot(hand, starts[0].X, starts[0].Y, disc * 1.65, "paper", "line", 1.5);
                foreach (Point p in starts)
                    Dot(hand, p.X, p.Y, disc, Ui.Finger);
                Drawing.Children.Add(hand);
            }
        }

        /// <summary>The small drawing on its tile, for the list.</summary>
        public Border Tile() => new()
        {
            Width = _w, Height = _h, CornerRadius = new CornerRadius(6), Background = Ui.B("paper"), BorderBrush = Ui.B("line"),
            BorderThickness = new Thickness(1), VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false,
            Child = new Canvas { Children = { Shifted(Drawing) } },
        };

        private static Canvas Shifted(Canvas c)   // the border's 1 px is inside the tile's size
        {
            Canvas.SetLeft(c, -1);
            Canvas.SetTop(c, -1);
            return c;
        }

        // ------------------------------------------------------------ the shape

        private Point[] _starts = Array.Empty<Point>();

        /// <summary>One line for all the fingers when they move alike, else one each (mm).</summary>
        private static List<Line> Lines(GestureTake t)
        {
            var paths = t.Paths.Select(p => Smooth(p.Select(q => new Point(q.X, q.Y)).ToArray())).ToArray();
            int n = paths.Length;
            var mid = new Point[GestureTake.Points];
            for (int k = 0; k < mid.Length; k++)
                mid[k] = new Point(paths.Average(p => p[k].X), paths.Average(p => p[k].Y));
            double off = 0;
            foreach (var p in paths)
                for (int k = 0; k < mid.Length; k++)
                    off = Math.Max(off, Apart(new Point(p[k].X - p[0].X, p[k].Y - p[0].Y), new Point(mid[k].X - mid[0].X, mid[k].Y - mid[0].Y)));
            if (t.Still || off < 0.4 * Math.Max(1, t.Size))
                return new List<Line> { new(Enumerable.Range(0, n).ToArray(), mid) };
            return paths.Select((p, i) => new Line(new[] { i }, p)).ToList();
        }

        private static double Apart(Point a, Point b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));

        /// <summary>The small shake of a finger taken out, the ends kept.</summary>
        private static Point[] Smooth(Point[] p)
        {
            for (int pass = 0; pass < 2; pass++)
            {
                var q = (Point[])p.Clone();
                for (int i = 1; i < p.Length - 1; i++)
                    q[i] = new Point((p[i - 1].X + 2 * p[i].X + p[i + 1].X) / 4, (p[i - 1].Y + 2 * p[i].Y + p[i + 1].Y) / 4);
                p = q;
            }
            return p;
        }

        /// <summary>
        /// Centred in the drawing and as large as its room allows (up to 1.6 times life size). The room is for everything
        /// the fingers pass as Play moves them along the line, not only where they start, so nothing leaves the pad.
        /// </summary>
        private List<Line> Fit(List<Line> lines, GestureTake take)
        {
            var starts = take.Paths.Select(p => new Point(p[0].X, p[0].Y)).ToArray();
            var all = starts.Concat(take.Still ? Enumerable.Empty<Point>() : lines.SelectMany(l => l.Path)).ToList();
            if (!_small && !take.Still)
                foreach (Line l in lines)
                    foreach (int f in l.Fingers)
                        all.AddRange(l.Path.Select(p => new Point(starts[f].X + p.X - l.Path[0].X, starts[f].Y + p.Y - l.Path[0].Y)));
            double x0 = all.Min(p => p.X), x1 = all.Max(p => p.X), y0 = all.Min(p => p.Y), y1 = all.Max(p => p.Y);
            double edge = _small ? 5 : 40;   // a disc with its ring is 23, the bow through the fingers swings a little past them
            double scale = Math.Min(Math.Min((_w - 2 * edge) / Math.Max(1, x1 - x0), (_h - 2 * edge) / Math.Max(1, y1 - y0)), 1.6 * _w / GestureTake.PadW);
            Point To(Point p) => new(_w / 2 + (p.X - (x0 + x1) / 2) * scale, _h / 2 + (p.Y - (y0 + y1) / 2) * scale);
            _starts = starts.Select(To).ToArray();
            return lines.Select(l => l with { Path = l.Path.Select(To).ToArray() }).ToList();
        }

        /// <summary>A smooth bow through the fingers, left to right.</summary>
        private static IEnumerable<Point> Bow(Point[] f)
        {
            if (f.Length < 3)
                return f;
            var o = new List<Point>();
            Point At(int i) => f[Math.Clamp(i, 0, f.Length - 1)];
            for (int i = 0; i < f.Length - 1; i++)
                for (int j = 0; j < 12; j++)
                {
                    double t = j / 12.0;
                    double C(double a, double b, double c, double d) => 0.5 * (2 * b + (c - a) * t + (2 * a - 5 * b + 4 * c - d) * t * t + (3 * b - a - 3 * c + d) * t * t * t);
                    o.Add(new Point(C(At(i - 1).X, At(i).X, At(i + 1).X, At(i + 2).X), C(At(i - 1).Y, At(i).Y, At(i + 1).Y, At(i + 2).Y)));
                }
            o.Add(f[^1]);
            return o;
        }

        private void Dots(Point[] path, Point[] fingers, double disc)
        {
            double gap = _small ? 3.2 : 17, r = _small ? 0.95 : 3.4, head = _small ? 0 : 15;
            double total = 0;
            for (int i = 1; i < path.Length; i++)
                total += Apart(path[i - 1], path[i]);
            int n = Math.Max(1, (int)Math.Round(total / gap));
            // the line starts clear of the fingers' shape
            Point[] hand = Bow(fingers).ToArray();
            bool clear = false;
            Point end = path[^1];
            for (int i = 0; i <= n; i++)
            {
                Point p = Along(path, total * i / n);
                clear |= Near(hand, p) > disc * (_small ? 1.6 : 2.15);
                if (clear && (_small || Apart(p, end) > head * 1.2))
                    Dot(Drawing, p.X, p.Y, r, Ui.Finger);
            }
            if (_small)
                return;
            Point back = Along(path, Math.Max(0, total - 34));   // the way it goes, not the last shake
            double a = Math.Atan2(end.Y - back.Y, end.X - back.X);
            var arrow = new PointCollection();
            foreach (double d in new[] { 142.0, 0, -142 })
                arrow.Add(d == 0 ? end : new Point(end.X + head * Math.Cos(a + d * Math.PI / 180), end.Y + head * Math.Sin(a + d * Math.PI / 180)));
            Drawing.Children.Add(new Polyline
            {
                Points = arrow, Stroke = Ui.B(Ui.Finger), StrokeThickness = 4.9, StrokeLineJoin = PenLineJoin.Round,
                StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
            });
        }

        private static Point Along(Point[] p, double at)
        {
            for (int i = 1; i < p.Length; i++)
            {
                double d = Apart(p[i - 1], p[i]);
                if (at <= d && d > 0)
                    return new Point(p[i - 1].X + (p[i].X - p[i - 1].X) * at / d, p[i - 1].Y + (p[i].Y - p[i - 1].Y) * at / d);
                at -= d;
            }
            return p[^1];
        }

        private static double Near(Point[] line, Point p)
        {
            double best = Apart(line[0], p);
            for (int i = 1; i < line.Length; i++)
            {
                double dx = line[i].X - line[i - 1].X, dy = line[i].Y - line[i - 1].Y, l = dx * dx + dy * dy;
                double t = l > 0 ? Math.Clamp(((p.X - line[i - 1].X) * dx + (p.Y - line[i - 1].Y) * dy) / l, 0, 1) : 0;
                best = Math.Min(best, Apart(new Point(line[i - 1].X + dx * t, line[i - 1].Y + dy * t), p));
            }
            return best;
        }

        internal static Ellipse Dot(Canvas c, double x, double y, double r, string? fill, string? stroke = null, double thick = 0)
        {
            var e = new Ellipse { Width = 2 * r, Height = 2 * r };
            if (fill is not null)
                e.Fill = Ui.B(fill);
            if (stroke is not null)
                (e.Stroke, e.StrokeThickness) = (Ui.B(stroke), thick);
            Canvas.SetLeft(e, x - r);
            Canvas.SetTop(e, y - r);
            c.Children.Add(e);
            return e;
        }

        // ------------------------------------------------------------ Play

        private const int HoldMs = 280, FadeMs = 140;

        /// <summary>
        /// The fingers go along the line once, as long as the gesture took, rest at the end, fade out and are back at the
        /// start. Windows' compositor runs it at the screen's own rate, whatever the app is doing meanwhile. They start and
        /// stop softly and take the bends round, the recorded points being a few mm apart.
        /// </summary>
        public void Play()
        {
            Stop();
            _played = true;
            float all = _ms + HoldMs + 2 * FadeMs;
            foreach (var (hand, path) in _hands)
            {
                ElementCompositionPreview.SetIsTranslationEnabled(hand, true);
                Visual v = ElementCompositionPreview.GetElementVisual(hand);
                CompositionEasingFunction linear = v.Compositor.CreateLinearEasingFunction();
                var move = v.Compositor.CreateVector3KeyFrameAnimation();
                move.Duration = TimeSpan.FromMilliseconds(all);
                int steps = Math.Clamp(_ms / 12, 30, 160);
                for (int i = 0; i <= steps; i++)
                {
                    double t = i / (double)steps;
                    Point p = Round(path, (t * 0.5 + t * t * (3 - 2 * t) * 0.5) * (path.Length - 1));
                    move.InsertKeyFrame((float)(t * _ms / all), new Vector3((float)(p.X - path[0].X), (float)(p.Y - path[0].Y), 0), linear);
                }
                Point end = path[^1];
                float gone = (_ms + HoldMs + FadeMs) / all;
                move.InsertKeyFrame(gone, new Vector3((float)(end.X - path[0].X), (float)(end.Y - path[0].Y), 0), linear);
                move.InsertKeyFrame(gone + 0.0005f, Vector3.Zero, linear);
                move.InsertKeyFrame(1, Vector3.Zero, linear);
                var fade = v.Compositor.CreateScalarKeyFrameAnimation();
                fade.Duration = move.Duration;
                fade.InsertKeyFrame(0, 1);
                fade.InsertKeyFrame((_ms + HoldMs) / all, 1, linear);
                fade.InsertKeyFrame(gone, 0, linear);
                fade.InsertKeyFrame(1, 1, linear);
                v.StartAnimation("Translation", move);
                v.StartAnimation("Opacity", fade);
            }
        }

        public void Stop()
        {
            if (!_played)
                return;
            _played = false;
            foreach (var (hand, _) in _hands)
            {
                Visual v = ElementCompositionPreview.GetElementVisual(hand);
                v.StopAnimation("Translation");
                v.StopAnimation("Opacity");
                v.Properties.InsertVector3("Translation", Vector3.Zero);
                v.Opacity = 1;
            }
        }

        /// <summary>The place <paramref name="at"/> points along a path, on a curve through them.</summary>
        private static Point Round(Point[] p, double at)
        {
            int i = Math.Clamp((int)at, 0, p.Length - 2);
            double t = at - i;
            Point a = p[Math.Max(0, i - 1)], b = p[i], c = p[i + 1], d = p[Math.Min(p.Length - 1, i + 2)];
            double C(double a, double b, double c, double d) => 0.5 * (2 * b + (c - a) * t + (2 * a - 5 * b + 4 * c - d) * t * t + (3 * b - a - 3 * c + d) * t * t * t);
            return new Point(C(a.X, b.X, c.X, d.X), C(a.Y, b.Y, c.Y, d.Y));
        }
    }

    /// <summary>
    /// The take under way, nearly life size (a finger at the trackpad's very edge is still drawn whole inside the pad): every finger a disc, and from where it counts its path in dots. Drawn at each refresh
    /// of the screen, so only what is new is added: the dots stay, the discs are moved.
    /// </summary>
    internal sealed class LiveArt
    {
        private const double Gap = 13, Edge = 25;
        private const double Scale = (PageBase.PadH - 2 * Edge) / GestureTake.PadH;   // the same both ways, centred
        private const double Left = (PageBase.PadW - GestureTake.PadW * Scale) / 2;

        public Canvas Drawing { get; } = new() { Width = PageBase.PadW, Height = PageBase.PadH };
        private readonly Canvas _dots = new(), _discs = new();
        private readonly (int Seen, double Left, float X, float Y)[] _drawn = new (int, double, float, float)[GestureCapture.MaxFingers];
        private readonly List<(Canvas Disc, TranslateTransform At)> _fingers = new();

        public LiveArt()
        {
            Drawing.Children.Add(_dots);
            Drawing.Children.Add(_discs);
        }

        public void Show(GestureCapture take, TouchFrame? now)
        {
            for (int f = 0; f < GestureCapture.MaxFingers; f++)
            {
                int n = f < take.Fingers ? take.Path(f).Count : 0;
                var d = _drawn[f];
                if (d.Seen > 0 && (n < d.Seen || take.Path(f)[0] != (d.X, d.Y)))
                {
                    // the take started over (another finger joined, the press turned firm) or is done
                    _dots.Children.Clear();
                    Array.Clear(_drawn);
                    break;
                }
            }
            for (int f = 0; f < take.Fingers; f++)
            {
                var p = take.Path(f);
                ref var d = ref _drawn[f];
                if (p.Count == 0)
                    continue;
                if (d.Seen == 0)
                    d = (1, 0, p[0].X, p[0].Y);
                for (; d.Seen < p.Count; d.Seen++)
                {
                    var (a, b) = (p[d.Seen - 1], p[d.Seen]);
                    double dx = (b.X - a.X) * Scale, dy = (b.Y - a.Y) * Scale, len = Math.Sqrt(dx * dx + dy * dy);
                    if (len <= 0)
                        continue;
                    double at = d.Left;
                    for (; at <= len; at += Gap)
                        GestureArt.Dot(_dots, Left + a.X * Scale + dx * at / len, Edge + a.Y * Scale + dy * at / len, 3, Ui.Finger);
                    d.Left = at - len;
                }
            }
            int shown = 0;
            if (now is not null)
                foreach (TouchContact t in now.Contacts)
                    if (t.Tip && !t.IsPalm)
                    {
                        if (shown == _fingers.Count)
                        {
                            var disc = new Canvas();
                            GestureArt.Dot(disc, 0, 0, 13 * 1.65, "paper", "line", 1.5);
                            GestureArt.Dot(disc, 0, 0, 13, Ui.Finger);
                            var move = new TranslateTransform();
                            disc.RenderTransform = move;
                            _discs.Children.Add(disc);
                            _fingers.Add((disc, move));
                        }
                        var (c, at) = _fingers[shown++];
                        (at.X, at.Y) = (Left + t.X * GestureTake.PadW * Scale, Edge + t.Y * GestureTake.PadH * Scale);
                        c.Visibility = Visibility.Visible;
                    }
            for (int i = shown; i < _fingers.Count; i++)
                _fingers[i].Disc.Visibility = Visibility.Collapsed;
        }
    }
}
