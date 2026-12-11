using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;

namespace AmtPtpControlPanel.WinUI3.Pages
{
    /// <summary>
    /// The feel pad (Vellum Click ck-ft, Gestures tbp-pad): across is Snap (Quiet to Crisp, 0-32), up is Intensity
    /// (Soft to Strong, 0-255); Thump is the vertical slider beside it. Axes with an arrowhead at the growing end and
    /// quarter ticks; each label (icon and word) by its axis end. The picked point is a reticle; a pattern's other taps
    /// are small faded numbered dots (click one to pick it). Drag anywhere to move the picked point.
    /// Intensity runs on a square-root scale: the clicks people use sit at 15-40 of 255, which a straight scale would
    /// press into the pad's bottom edge.
    /// </summary>
    internal sealed class FeelPad : Grid
    {
        private const double Side = 14, TopBand = 41;   // points stay clear of the labels at the top and bottom
        private readonly Canvas _c = new() { Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent) };
        private (int Snap, int Strength)[] _points = Array.Empty<(int, int)>();
        private int _sel;
        private bool _drag;
        private double _grabX, _grabY;   // where in the reticle it was taken: it moves with the pointer, not under it

        /// <summary>The picked point moved to (snap, strength).</summary>
        public event Action<int, int>? Moved;

        /// <summary>Another tap was clicked.</summary>
        public event Action<int>? Picked;

        /// <summary>The drag ended (save then).</summary>
        public event Action? Released;

        public FeelPad()
        {
            Children.Add(new Border { CornerRadius = new CornerRadius(10), Background = Ui.B("paper"), BorderBrush = Ui.B("line"), BorderThickness = new Thickness(1) });
            Children.Add(_c);
            SizeChanged += (_, _) => Draw();
            _c.PointerPressed += (_, e) =>
            {
                var p = e.GetCurrentPoint(_c).Position;
                for (int i = 0; i < _points.Length; i++)
                    if (i != _sel && Math.Abs(X(_points[i].Snap) - p.X) <= 10 && Math.Abs(Y(_points[i].Strength) - p.Y) <= 10)
                    {
                        Picked?.Invoke(i);
                        return;
                    }
                // taken on the reticle: keep it where it was taken (no jump, so a plain up-down drag leaves Snap be);
                // pressed elsewhere: the reticle goes there
                (_grabX, _grabY) = (0, 0);
                if (_points.Length > 0)
                {
                    double dx = X(_points[_sel].Snap) - p.X, dy = Y(_points[_sel].Strength) - p.Y;
                    if (Math.Abs(dx) <= 12 && Math.Abs(dy) <= 12)
                        (_grabX, _grabY) = (dx, dy);
                }
                _drag = _c.CapturePointer(e.Pointer);
                if (_grabX == 0 && _grabY == 0)
                    MoveTo(e);
            };
            _c.PointerMoved += (_, e) =>
            {
                if (_drag)
                    MoveTo(e);
            };
            _c.PointerReleased += (_, e) => End(e.Pointer);
            _c.PointerCaptureLost += (_, e) => End(e.Pointer);
        }

        public void SetPoints(IReadOnlyList<(int Snap, int Strength)> points, int selected)
        {
            _points = points.ToArray();
            _sel = Math.Clamp(selected, 0, Math.Max(0, _points.Length - 1));
            Draw();
        }

        private double W => ActualWidth;
        private double H => ActualHeight;
        private double X(int snap) => Side + snap / 32.0 * (W - 2 * Side);
        private double Y(int strength) => TopBand + (1 - Math.Sqrt(Math.Clamp(strength, 0, 255) / 255.0)) * (H - 2 * TopBand);

        private void MoveTo(PointerRoutedEventArgs e)
        {
            if (_points.Length == 0 || W <= 2 * Side || H <= 2 * TopBand)
                return;
            var p = e.GetCurrentPoint(_c).Position;
            double px = p.X + _grabX, py = p.Y + _grabY;
            int snap = (int)Math.Round(Math.Clamp((px - Side) / (W - 2 * Side), 0, 1) * 32);
            double up = 1 - Math.Clamp((py - TopBand) / (H - 2 * TopBand), 0, 1);
            int strength = (int)Math.Round(up * up * 255);
            if (_points[_sel] == (snap, strength))
                return;
            _points[_sel] = (snap, strength);
            Draw();
            Moved?.Invoke(snap, strength);
        }

        private void End(Pointer pointer)
        {
            if (!_drag)
                return;
            _drag = false;
            _c.ReleasePointerCapture(pointer);
            Released?.Invoke();
        }

        private void Draw()
        {
            _c.Children.Clear();
            double w = W, h = H;
            if (w < 80 || h < 90)
                return;
            double cx = Math.Round(w / 2), cy = Math.Round(h / 2);
            // the axes: from the low end into the arrowhead's tip (chevron 14: the up one's tip 5 down, the right one's 9 in)
            Add(new Border { Width = 1, Height = h - 16 - 12, Background = Ui.B("edge") }, cx, 16);
            Add(new Border { Width = w - 12 - 16, Height = 1, Background = Ui.B("edge") }, 12, cy);
            Add(Chevron("chevron-up"), cx - 7, 10);
            Add(Chevron("chevron-right"), w - 24, cy - 7);
            for (int k = 1; k <= 3; k += 2)
            {
                Add(new Border { Width = 7, Height = 1, Background = Ui.B("edge") }, cx - 3, 16 + Math.Round((h - 28) * k / 4));
                Add(new Border { Width = 1, Height = 7, Background = Ui.B("edge") }, 12 + Math.Round((w - 28) * k / 4), cy - 3);
            }
            Add(Label("biceps-flexed", "Strong"), cx + 12, 9);
            Add(Label("feather", "Soft"), cx + 12, h - 25);
            Add(Label("volume-x", "Quiet"), 10, cy - 24);
            var crisp = Label("volume-2", "Crisp");
            crisp.Measure(new global::Windows.Foundation.Size(double.PositiveInfinity, double.PositiveInfinity));
            Add(crisp, w - 10 - crisp.DesiredSize.Width, cy - 24);

            for (int i = 0; i < _points.Length; i++)
            {
                double px = Math.Round(X(_points[i].Snap)), py = Math.Round(Y(_points[i].Strength));
                if (i == _sel)
                    continue;
                var dot = new Grid { Width = 16, Height = 16, Opacity = 0.45 };
                dot.Children.Add(new Ellipse { Fill = Ui.B("accent") });
                if (_points.Length > 1)
                {
                    var n = Ui.Text((i + 1).ToString(), 10, "onaccent", bold: true);
                    n.HorizontalAlignment = HorizontalAlignment.Center;
                    dot.Children.Add(n);
                }
                Add(dot, px - 8, py - 8);
            }
            if (_points.Length > 0)
            {
                // the picked one, on top: a reticle (a ring, four ticks outside it, a centre dot)
                double px = Math.Round(X(_points[_sel].Snap)), py = Math.Round(Y(_points[_sel].Strength));
                Add(new Ellipse { Width = 16, Height = 16, Stroke = Ui.B("accent"), StrokeThickness = 1.5 }, px - 8, py - 8);
                Add(new Ellipse { Width = 4, Height = 4, Fill = Ui.B("accent") }, px - 2, py - 2);
                foreach (var (tx, ty, tw, th) in new[] { (-1.0, -14.0, 2.0, 5.0), (-1, 9, 2, 5), (-14, -1, 5, 2), (9, -1, 5, 2) })
                    Add(new Border { Width = tw, Height = th, CornerRadius = new CornerRadius(1), Background = Ui.B("accent") }, px + tx, py + ty);
            }
        }

        private static FrameworkElement Chevron(string name)
        {
            var i = Lucide.Icon(name, 14, "edge");
            i.Width = i.Height = 14;
            return i;
        }

        private static StackPanel Label(string icon, string text)
        {
            var s = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, Height = 16, IsHitTestVisible = false };
            var ic = Lucide.Icon(icon, 12, "dim");
            ic.VerticalAlignment = VerticalAlignment.Center;
            s.Children.Add(ic);
            s.Children.Add(Ui.Text(text, 11, "dim"));
            return s;
        }

        private void Add(FrameworkElement e, double x, double y)
        {
            Canvas.SetLeft(e, x);
            Canvas.SetTop(e, y);
            _c.Children.Add(e);
        }

        /// <summary>The feel in words: how strong (against macOS's Light 21, Medium 23, Firm 30), and which of snap
        /// (a third of its range) and thump (a third of its range) it has.</summary>
        public static string Words(int strength, int snap, int thump)
        {
            string s = strength < 22 ? "Light" : strength < 28 ? "Medium" : strength < 64 ? "Firm" : "Strong";
            bool sn = snap > 32 / 3, th = thump > 64 / 3;
            return $"{s}, {(sn && th ? "full click" : sn ? "crisp click" : th ? "deep knock" : "soft tap")}";
        }
    }

    /// <summary>
    /// A vertical slider as tall as the pad beside it (Vellum fader): its icon and name at the top, the track 6 wide with
    /// quarter ticks, the value in a 44 × 28 box at the bottom. Drag or click on the track.
    /// </summary>
    internal sealed class VSlider : Grid
    {
        private const double Top = 28, Box = 28, Gap = 12;
        private readonly Canvas _c = new() { Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent), Width = 56 };
        private readonly TextBlock _number = Ui.Text("", 13, semibold: true, font: "CbMonoFont");
        private readonly int _max;
        private int _value;
        private bool _drag;

        public event Action<int>? Changed;
        public event Action? Released;

        public VSlider(string icon, string label, int value, int max)
        {
            (_value, _max) = (Math.Clamp(value, 0, max), max);
            Width = 56;
            var head = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, Height = 16, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top };
            var ic = Lucide.Icon(icon, 12, "dim");
            ic.VerticalAlignment = VerticalAlignment.Center;
            head.Children.Add(ic);
            head.Children.Add(Ui.Text(label, 11, "dim", semibold: true));
            Children.Add(head);
            Children.Add(_c);
            _number.HorizontalAlignment = HorizontalAlignment.Center;
            Children.Add(new Border
            {
                Width = 44, Height = Box, VerticalAlignment = VerticalAlignment.Bottom, HorizontalAlignment = HorizontalAlignment.Center, CornerRadius = new CornerRadius(8),
                Background = Ui.B("paper"), BorderBrush = Ui.B("edge"), BorderThickness = new Thickness(1), Child = _number,
            });
            SizeChanged += (_, _) => Draw();
            _c.PointerPressed += (_, e) =>
            {
                _drag = _c.CapturePointer(e.Pointer);
                Pick(e);
            };
            _c.PointerMoved += (_, e) =>
            {
                if (_drag)
                    Pick(e);
            };
            _c.PointerReleased += (_, e) => End(e.Pointer);
            _c.PointerCaptureLost += (_, e) => End(e.Pointer);
        }

        public int Value
        {
            get => _value;
            set
            {
                _value = Math.Clamp(value, 0, _max);
                Draw();
            }
        }

        private double Track => ActualHeight - Top - Gap - Box;

        private void Pick(PointerRoutedEventArgs e)
        {
            if (Track <= 0)
                return;
            int v = (int)Math.Round((1 - Math.Clamp((e.GetCurrentPoint(_c).Position.Y - Top) / Track, 0, 1)) * _max);
            if (v == _value)
                return;
            _value = v;
            Draw();
            Changed?.Invoke(v);
        }

        private void End(Pointer pointer)
        {
            if (!_drag)
                return;
            _drag = false;
            _c.ReleasePointerCapture(pointer);
            Released?.Invoke();
        }

        private void Draw()
        {
            _c.Children.Clear();
            _number.Text = _value.ToString();
            double th = Track;
            if (th <= 0)
                return;
            _c.Height = ActualHeight;
            double fy = Math.Round(th - th * _value / _max);
            for (int k = 0; k <= 4; k++)
                Place(new Border { Width = 16, Height = 1, Background = Ui.B("divider") }, 20, Top + Math.Round(th * k / 4));
            Place(new Border { Width = 6, Height = th, CornerRadius = new CornerRadius(3), Background = Ui.B("edge") }, 25, Top);
            Place(new Border { Width = 6, Height = Math.Max(th - fy, 6), CornerRadius = new CornerRadius(3), Background = Ui.B("accent") }, 25, Top + Math.Min(fy, th - 6));
            Place(new Ellipse { Width = 18, Height = 18, Fill = Ui.B("accent"), Stroke = Ui.B("tile"), StrokeThickness = 2 }, 19, Top + fy - 9);
        }

        private void Place(FrameworkElement e, double x, double y)
        {
            Canvas.SetLeft(e, x);
            Canvas.SetTop(e, y);
            _c.Children.Add(e);
        }
    }
}
