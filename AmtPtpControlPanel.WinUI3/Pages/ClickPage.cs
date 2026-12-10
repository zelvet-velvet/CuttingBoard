using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Shapes;

namespace AmtPtpControlPanel.WinUI3.Pages
{
    /// <summary>
    /// Click (Vellum Click): the click's strength and silence, haptic feedback, and Try it: your press, live, against
    /// where each click strength clicks and where the firm press starts.
    /// </summary>
    public sealed class ClickPage : PageBase
    {
        // Where each strength clicks on the pressure byte (0..255): to measure. The firm press is Phase 2's 150.
        private static readonly (string Name, int At)[] Strengths = { ("Light", 45), ("Medium", 70), ("Firm", 100) };
        private const int FirmPress = 150;

        private readonly TouchpadReader _reader = new();
        private readonly PressMeter _meter = new();
        private readonly TextBlock _now = Number("–"), _peak = Number("–");
        private int _strength = 1, _pressing, _held;
        private bool _down, _running;

        public ClickPage() : base("Click", "How the click feels")
        {
            var page = Ui.Rows(Ui.SettingsCardHeight(true, 2), 16, Ui.SettingsCardHeight(true, 1), 16, null);
            page.Children.Add(Ui.SettingsCard("Click",
                ("Strength", "How hard you press to click", "mouse-pointer-click", Ui.Segmented(new[] { "Light", "Medium", "Firm" }, _strength, i =>
                {
                    _strength = i;
                    _meter.Chosen = i;
                })),
                ("Silent clicking", "Quieter, softer click", "volume-x", Ui.Switch(true, _ => { }))));
            page.Children.Add(Ui.At(Ui.SettingsCard("Haptics",
                ("Feedback", "Off also turns the click off", "vibrate", Ui.Segmented(new[] { "Normal", "Strong", "Off" }, 0, _ => { }))), 2));
            page.Children.Add(Ui.At(TryIt(), 4));
            Body.Children.Add(page);

            _meter.Chosen = _strength;
            _reader.FrameReceived += f => DispatcherQueue.TryEnqueue(() => OnFrame(f));
            Loaded += (_, _) =>
            {
                if (!_running && ShellWindow.Hwnd != IntPtr.Zero)
                    _running = _reader.Start(ShellWindow.Hwnd);
            };
        }

        private static TextBlock Number(string v)
        {
            var t = Ui.Text(v, 20, semibold: true, font: "CbMonoFont");
            t.VerticalAlignment = VerticalAlignment.Bottom;
            return t;
        }

        /// <summary>Head and Test click; the meter 80 down; the three numbers in a grid along the bottom.</summary>
        private Border TryIt()
        {
            var g = new Grid();
            Ui.CardHead(g, "Try it", "Press on the trackpad: your press against the click strengths");
            var test = Ui.Button("Test click", icon: "play");
            test.HorizontalAlignment = HorizontalAlignment.Right;
            test.VerticalAlignment = VerticalAlignment.Top;
            test.Margin = new Thickness(0, 18, 20, 0);
            ToolTipService.SetToolTip(test, "Comes with the driver settings");
            g.Children.Add(test);

            _meter.Margin = new Thickness(20, 80, 20, 0);
            g.Children.Add(_meter);

            var stats = Ui.Columns(null, null, null);
            stats.Height = 61;
            stats.VerticalAlignment = VerticalAlignment.Bottom;
            stats.Margin = new Thickness(20, 0, 20, 16);
            stats.Children.Add(Ui.At(Ui.Divider(new Thickness(0)), 0, 0, 3));
            var firm = Number(FirmPress.ToString());
            var cells = new (string Label, TextBlock Value)[] { ("Now", _now), ("Last click", _peak), ("Firm press at", firm) };
            for (int i = 0; i < 3; i++)
            {
                var cell = new Grid { Height = 44, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(i == 0 ? 0 : 16, 0, 16, 0) };
                var l = Ui.Text(cells[i].Label, 12, "dim");
                l.VerticalAlignment = VerticalAlignment.Top;
                cell.Children.Add(l);
                cell.Children.Add(cells[i].Value);
                stats.Children.Add(Ui.At(cell, 0, i));
                if (i > 0)
                    stats.Children.Add(Ui.At(new Border { Width = 1, Height = 44, VerticalAlignment = VerticalAlignment.Bottom, HorizontalAlignment = HorizontalAlignment.Left, Background = Ui.B("divider") }, 0, i));
            }
            g.Children.Add(stats);
            return Ui.Card(g);
        }

        /// <summary>The hardest finger now; while the button is down, the peak, kept as the last click's.</summary>
        private void OnFrame(TouchFrame f)
        {
            int now = 0;
            foreach (TouchContact c in f.Contacts)
                if (c.Tip && !c.IsPalm && c.Pressure > now)
                    now = c.Pressure;
            _pressing = now;
            if (f.ButtonDown)
                _held = _down ? Math.Max(_held, now) : now;
            else if (_down)
            {
                _peak.Text = _held.ToString();
                _meter.Peak = _held;
            }
            _down = f.ButtonDown;
            _now.Text = now.ToString();
            _meter.Now = now;
        }

        public override void Leave()
        {
            if (_running)
                _reader.Stop();
            _reader.Dispose();
            _running = false;
        }

        /// <summary>
        /// The meter (Vellum ck-meter), 64 high: a 10 high track at 26 filled to the press now; the last click's peak
        /// as a 2 × 18 tick; each strength's tick and name under it (the chosen one in accent); the firm press in warn.
        /// </summary>
        private sealed class PressMeter : Grid
        {
            private readonly Canvas _c = new();
            private readonly Border _track = new() { Height = 10, CornerRadius = new CornerRadius(5), Background = Ui.B("paper"), BorderBrush = Ui.B("line"), BorderThickness = new Thickness(1) };
            private readonly Border _fill = new() { Height = 10, CornerRadius = new CornerRadius(5), Background = Ui.B("accent") };
            private readonly Rectangle _peak = Tick(18, "text"), _firm = Tick(22, "warn");
            private readonly TextBlock _firmT = Ui.Text("Firm press", 12, "warn");
            private readonly List<(Rectangle Tick, TextBlock Name, int At)> _marks = new();
            private readonly TextBlock _zero = Ui.Text("0", 11, "dim", font: "CbMonoFont"), _max = Ui.Text("255", 11, "dim", font: "CbMonoFont");
            private int _now, _peakAt = -1, _chosen;

            public PressMeter()
            {
                Height = 64;
                VerticalAlignment = VerticalAlignment.Top;
                Children.Add(_c);
                _c.Children.Add(_track);
                _c.Children.Add(_fill);
                foreach (var (name, at) in Strengths)
                {
                    var m = (Tick(18, "edge"), Ui.Text(name, 12, "dim"), at);
                    _marks.Add(m);
                    _c.Children.Add(m.Item1);
                    _c.Children.Add(m.Item2);
                }
                _c.Children.Add(_peak);
                _c.Children.Add(_firm);
                _c.Children.Add(_firmT);
                _c.Children.Add(_zero);
                _c.Children.Add(_max);
                SizeChanged += (_, _) => Layout();
            }

            public int Now { set { _now = value; Layout(); } }
            public int Peak { set { _peakAt = value; Layout(); } }
            public int Chosen { set { _chosen = value; Layout(); } }

            private static Rectangle Tick(double h, string color) => new() { Width = 2, Height = h, RadiusX = 1, RadiusY = 1, Fill = Ui.B(color) };

            private void Layout()
            {
                double w = ActualWidth;
                if (w <= 0)
                    return;
                double X(int v) => Math.Round(w * v / 255.0);
                Place(_track, 0, 26);
                _track.Width = w;
                Place(_fill, 0, 26);
                _fill.Width = Math.Max(X(Math.Clamp(_now, 0, 255)), _now > 0 ? 10 : 0);
                _fill.Visibility = _now > 0 ? Visibility.Visible : Visibility.Collapsed;
                for (int i = 0; i < _marks.Count; i++)
                {
                    var (tick, name, at) = _marks[i];
                    bool on = i == _chosen;
                    tick.Fill = Ui.B(on ? "accent" : "edge");
                    name.Foreground = Ui.B(on ? "text" : "dim");
                    name.FontWeight = on ? Microsoft.UI.Text.FontWeights.SemiBold : Microsoft.UI.Text.FontWeights.Normal;
                    Place(tick, X(at) - 1, 22);
                    Place(name, X(at) - 18, 46);
                }
                _peak.Visibility = _peakAt >= 0 ? Visibility.Visible : Visibility.Collapsed;
                Place(_peak, X(Math.Max(_peakAt, 0)) - 1, 22);
                Place(_firm, X(FirmPress) - 1, 20);
                Place(_firmT, X(FirmPress) + 6, 0);
                Place(_zero, 0, 46);
                _max.Measure(new Windows.Foundation.Size(100, 100));
                Place(_max, w - _max.DesiredSize.Width, 46);
            }

            private static void Place(FrameworkElement e, double x, double y)
            {
                e.VerticalAlignment = VerticalAlignment.Top;
                Canvas.SetLeft(e, x);
                Canvas.SetTop(e, y);
            }
        }
    }
}
