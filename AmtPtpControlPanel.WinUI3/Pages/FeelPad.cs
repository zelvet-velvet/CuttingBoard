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
    /// press into the pad's bottom edge. The reticle runs nearly the pad's full height (the axis labels may sit under
    /// it at the ends); Shift while dragging moves it at a quarter of the pointer's speed, for single steps.
    /// </summary>
    internal sealed class FeelPad : Grid
    {
        private const double Side = 14, TopBand = 16;   // points keep 16 from the edges
        private const double Fine = 0.25;               // Shift: a quarter of the pointer's movement
        private readonly Canvas _c = new() { Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent) };
        private (int Snap, int Strength)[] _points = Array.Empty<(int, int)>();
        private int _sel;
        private bool _drag;
        private double _vx, _vy;         // where the reticle is dragged to, moved by the pointer's steps (a quarter with Shift)
        private double _lastX, _lastY;   // the pointer at the last step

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
                // taken on the reticle: it moves with the pointer from where it is (no jump, so a plain up-down drag
                // leaves Snap be); pressed elsewhere: the reticle goes there
                _drag = _c.CapturePointer(e.Pointer);
                (_lastX, _lastY) = (p.X, p.Y);
                if (_points.Length > 0 && Math.Abs(X(_points[_sel].Snap) - p.X) <= 12 && Math.Abs(Y(_points[_sel].Strength) - p.Y) <= 12)
                    (_vx, _vy) = (X(_points[_sel].Snap), Y(_points[_sel].Strength));
                else
                {
                    (_vx, _vy) = (p.X, p.Y);
                    MoveTo();
                }
            };
            _c.PointerMoved += (_, e) =>
            {
                if (!_drag)
                    return;
                var p = e.GetCurrentPoint(_c).Position;
                double k = (e.KeyModifiers & global::Windows.System.VirtualKeyModifiers.Shift) != 0 ? Fine : 1;
                _vx = Math.Clamp(_vx + (p.X - _lastX) * k, Side, W - Side);
                _vy = Math.Clamp(_vy + (p.Y - _lastY) * k, TopBand, H - TopBand);
                (_lastX, _lastY) = (p.X, p.Y);
                MoveTo();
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

        private bool _snapOff;

        /// <summary>Snap isn't played (patterns quiet with silent clicking): its labels fade; the points still move across.</summary>
        public bool SnapOff
        {
            get => _snapOff;
            set
            {
                _snapOff = value;
                Draw();
            }
        }

        private double W => ActualWidth;
        private double H => ActualHeight;
        private double X(int snap) => Side + snap / 32.0 * (W - 2 * Side);
        private double Y(int strength) => TopBand + (1 - Math.Sqrt(Math.Clamp(strength, 0, 255) / 255.0)) * (H - 2 * TopBand);

        private void MoveTo()
        {
            if (_points.Length == 0 || W <= 2 * Side || H <= 2 * TopBand)
                return;
            int snap = (int)Math.Round(Math.Clamp((_vx - Side) / (W - 2 * Side), 0, 1) * 32);
            double up = 1 - Math.Clamp((_vy - TopBand) / (H - 2 * TopBand), 0, 1);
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
            var quiet = Label("volume-x", "Quiet");
            var crisp = Label("volume-2", "Crisp");
            crisp.Measure(new global::Windows.Foundation.Size(double.PositiveInfinity, double.PositiveInfinity));
            if (_snapOff)
                quiet.Opacity = crisp.Opacity = 0.35;   // Snap isn't played (silent clicking)
            Add(quiet, 10, cy - 24);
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
                    dot.Children.Add(Ui.Digits((i + 1).ToString(), 10, "onaccent"));   // centred on the digit itself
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

        /// <summary>
        /// Intensity as a percentage of the pad's height (its square-root scale), so the number says where the reticle
        /// sits: 76 of 255 is 55 %.
        /// </summary>
        public static int IntensityPercent(int strength) => (int)Math.Round(Math.Sqrt(Math.Clamp(strength, 0, 255) / 255.0) * 100);

        /// <summary>A value as a percentage of its range (snap of 32, thump of its slider).</summary>
        public static int Percent(int value, int max) => max <= 0 ? 0 : (int)Math.Round(Math.Clamp(value, 0, max) * 100.0 / max);

        /// <summary>
        /// The feel in words: how strong (against macOS's Light 21, Medium 23, Firm 30), and which of snap (a third of
        /// its range) and thump (a third of its range) it has. All three at 0 is no haptic at all; silent Light (21, no
        /// snap or thump) is still a soft tap.
        /// </summary>
        public static string Words(int strength, int snap, int thump)
        {
            if (strength == 0 && snap == 0 && thump == 0)
                return "Nothing felt, no click";
            bool sn = snap > 32 / 3, th = thump > 64 / 3;
            string kind = sn && th ? "full click" : sn ? "crisp click" : th ? "deep knock" : snap > 0 || thump > 0 ? "faint click" : "soft tap";
            if (strength == 0)
                return $"No tap, only a {kind}";
            string s = strength < 15 ? "Very light" : strength < 22 ? "Light" : strength < 28 ? "Medium" : strength < 64 ? "Firm" : "Strong";
            return $"{s}, {kind}";
        }
    }

    /// <summary>
    /// The feel's three numbers as percentages of where its control sits (intensity up the pad on its square-root
    /// scale, snap across it, thump up its slider), each after its axis's icon (biceps, speaker, waves).
    /// Editable (the Click page's feel row, 14): each icon keeps the left of its cell and its number is a field
    /// (60 wide, room for "100%") at the cell's right, so nothing moves as the digits change; a divider (1 × 16, 12
    /// each side) between the three. Type a percentage and press Enter (or leave the field): <see cref="Typed"/> gets
    /// the driver's values; Esc puts the shown one back. Read-only (the Tap back panel, 12): they just follow each
    /// other. On hover: the driver's own values.
    /// </summary>
    internal sealed class FeelNumbers : StackPanel
    {
        private const double Field = 50;   // just "100%" in 14 mono (3 left, the % in the right 17) and the 1 px outline
        private readonly int _maxThump;
        private readonly double _size;
        private readonly bool _edit;
        private readonly string _color;
        private readonly List<Action<string>> _show = new();
        private (int Strength, int Snap, int Thump) _raw;

        /// <summary>A number was typed: the feel's new (strength, snap, thump) in the driver's units.</summary>
        public event Action<int, int, int>? Typed;

        public FeelNumbers(int maxThump, double size = 12, bool editable = false, string color = "dim")
        {
            (_maxThump, _size, _edit, _color) = (maxThump, size, editable, color);
            Orientation = Orientation.Horizontal;
            Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent);
            Spacing = editable ? 0 : 10;
            Part(0, "biceps-flexed", "Intensity");
            Divider();
            Part(1, "volume-2", "Snap");
            Divider();
            Part(2, "waves", "Thump");
        }

        public void Show(int strength, int snap, int thump)
        {
            _raw = (strength, snap, thump);
            _show[0](FeelPad.IntensityPercent(strength) + "%");
            _show[1](FeelPad.Percent(snap, 32) + "%");
            _show[2](FeelPad.Percent(thump, _maxThump) + "%");
            ToolTipService.SetToolTip(this, $"Intensity {strength} of 255 · Snap {snap} of 32 · Thump {thump} of {_maxThump}");
        }

        private void Divider()
        {
            if (_edit)
                Children.Add(new Border { Width = 1, Height = 16, Margin = new Thickness(12, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center, Background = Ui.B("divider") });
        }

        /// <summary>A typed percentage (0-100) as the driver's value of number <paramref name="i"/>.</summary>
        private int Raw(int i, int percent) => i switch
        {
            0 => (int)Math.Round(percent / 100.0 * (percent / 100.0) * 255),
            1 => (int)Math.Round(percent / 100.0 * 32),
            _ => (int)Math.Round(percent / 100.0 * _maxThump),
        };

        private void Part(int i, string icon, string name)
        {
            var ic = Lucide.Icon(icon, _size, "dim");
            ic.VerticalAlignment = VerticalAlignment.Center;
            if (!_edit)
            {
                var t = Ui.Text("", _size, _color, font: "CbMonoFont");
                t.VerticalAlignment = VerticalAlignment.Center;
                var s = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
                s.Children.Add(ic);
                s.Children.Add(t);
                Children.Add(s);
                _show.Add(v => t.Text = v);
                return;
            }
            // an inline number: plain text at rest, a soft rounded tint on hover, a thin outline and a caret while typing;
            // the selection a quiet grey so the selected digits stay readable (the accent can be as light as the text)
            var box = Ui.InlineField("", Field, _size, color: _color);
            box.TextAlignment = TextAlignment.Right;
            box.HorizontalAlignment = HorizontalAlignment.Right;
            box.VerticalAlignment = VerticalAlignment.Center;
            box.Padding = new Thickness(6, 7, 8, 0);   // digits on the row's centre line (measured)
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(box, name);
            ToolTipService.SetToolTip(box, $"{name}: type a percentage, then Enter");
            string shown = "";
            _show.Add(v =>
            {
                v = v.TrimEnd('%');   // the field holds the digits only
                shown = v;
                if (box.FocusState == FocusState.Unfocused)
                    box.Text = v;
            });
            void Commit()
            {
                string digits = new(box.Text.Where(char.IsDigit).ToArray());
                if (!int.TryParse(digits, out int pc) || digits.Length == 0)
                {
                    box.Text = shown;
                    return;
                }
                pc = Math.Clamp(pc, 0, 100);
                if (pc.ToString() == shown)
                {
                    box.Text = shown;
                    return;
                }
                int raw = Raw(i, pc);
                var next = i switch { 0 => _raw with { Strength = raw }, 1 => _raw with { Snap = raw }, _ => _raw with { Thump = raw } };
                box.Text = pc.ToString();
                Typed?.Invoke(next.Strength, next.Snap, next.Thump);
            }
            box.LostFocus += (_, _) => Commit();
            box.KeyDown += (_, e) =>
            {
                if (e.Key == global::Windows.System.VirtualKey.Enter)
                {
                    Commit();
                    e.Handled = true;
                }
                else if (e.Key == global::Windows.System.VirtualKey.Escape)
                {
                    box.Text = shown;
                    box.SelectAll();
                    e.Handled = true;
                }
            };
            ic.HorizontalAlignment = HorizontalAlignment.Left;
            ic.Margin = new Thickness(0, 0, 0, 1);   // centred on its digits (measured)
            // the % inside the field at its right, drawn over it and not part of the text: only the digits are edited
            var pct = Ui.Text("%", _size, _color, font: "CbMonoFont");
            pct.HorizontalAlignment = HorizontalAlignment.Right;
            pct.VerticalAlignment = VerticalAlignment.Center;
            pct.Margin = new Thickness(0, 0, 8, 0);
            pct.IsHitTestVisible = false;
            box.Padding = new Thickness(3, box.Padding.Top, 8 + 9, 0);   // the digits end just before the %
            var g = new Grid { Width = _size + 4 + Field };
            g.Children.Add(ic);
            g.Children.Add(box);
            g.Children.Add(pct);
            Children.Add(g);
        }
    }

    /// <summary>
    /// A vertical slider as tall as the pad beside it (Vellum fader): its icon and name at the top, the track 6 wide with
    /// quarter ticks, down to 10 above its bottom (its value is in the feel row below; on hover here too). Drag or
    /// click on the track.
    /// </summary>
    internal sealed class VSlider : Grid
    {
        private const double Top = 28, Foot = 10;   // the track ends 10 above the bottom: room for the knob's lower half
        private readonly Canvas _c = new() { Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent), Width = 56 };
        private readonly string _label;
        private readonly int _max;
        private int _value;
        private bool _drag;

        public event Action<int>? Changed;
        public event Action? Released;

        public VSlider(string icon, string label, int value, int max)
        {
            (_value, _max, _label) = (Math.Clamp(value, 0, max), max, label);
            Width = 56;
            var head = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, Height = 16, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top };
            var ic = Lucide.Icon(icon, 12, "dim");
            ic.VerticalAlignment = VerticalAlignment.Center;
            head.Children.Add(ic);
            head.Children.Add(Ui.Text(label, 11, "dim", semibold: true));
            Children.Add(head);
            Children.Add(_c);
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

        private double Track => ActualHeight - Top - Foot;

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
            ToolTipService.SetToolTip(this, $"{_label} {FeelPad.Percent(_value, _max)}% ({_value} of {_max})");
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
