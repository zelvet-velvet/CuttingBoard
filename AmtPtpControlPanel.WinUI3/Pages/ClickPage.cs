using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Shapes;

namespace AmtPtpControlPanel.WinUI3.Pages
{
    /// <summary>
    /// Click (Vellum Click, option D): left, the presets (Light / Medium / Firm / Custom, silent, feedback) and the
    /// fine-tune rows for the press or the release (the release follows the press unless turned off); right, Try it:
    /// the pressure bar standing in the middle, the numbers under it. Driver settings: Apply writes them, Reset drops them.
    /// </summary>
    public sealed class ClickPage : PageBase
    {
        private const int FirmPress = 150;   // Phase 2's firm press

        private readonly TouchpadReader _reader = new();
        private readonly Grid _presetsHost = new(), _fineHost = new();
        private readonly PressBar _bar = new();
        private readonly TextBlock _now = Number("–"), _clickAt = Number("–"), _releaseAt = Number("–");
        private readonly List<int> _downs = new(), _ups = new();
        private bool _editRelease, _down, _running;
        private int _last;   // the pressure on the frame before (a release frame may already read 0)


        public ClickPage() : base("Click", "How the click feels")
        {
            HeaderRight.Children.Add(new ApplyBar());

            var left = Ui.Rows(Ui.SettingsCardHeight(true, 3), 16, 68 + 4 * 56 + 4, null);
            left.Children.Add(_presetsHost);
            left.Children.Add(Ui.At(_fineHost, 2));
            // Try it on the left (300), the settings on the right (Vellum Click, 2026-12-10)
            Body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(300) });
            Body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) });
            Body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            // Try it ends level with Fine-tune's bottom
            Border tryIt = TryIt();
            tryIt.VerticalAlignment = VerticalAlignment.Top;
            tryIt.Height = Ui.SettingsCardHeight(true, 3) + 16 + 68 + 4 * 56 + 4;
            Body.Children.Add(tryIt);
            Body.Children.Add(Ui.At(left, 0, 2));
            ShowPresets();
            ShowFine();

            // a change that didn't go through (or Reset): show what the drivers use
            DriverSettings.Reverted += Redraw;
            _reader.FrameReceived += f => DispatcherQueue.TryEnqueue(() => OnFrame(f));
            Loaded += (_, _) =>
            {
                if (!_running && ShellWindow.Hwnd != IntPtr.Zero)
                    _running = _reader.Start(ShellWindow.Hwnd);
            };
        }

        private static DriverChoices P => DriverSettings.Pending;

        /// <summary>The Click card: Feedback, Strength (a preset, Custom when fine-tuned), Silent clicking.</summary>
        private void ShowPresets()
        {
            bool normal = P.Feedback == 0;
            var strength = Ui.Segmented(new[] { "Light", "Medium", "Firm", "Custom" }, P.Preset, i =>
            {
                if (i < 3)
                    DriverSettings.Change(p => p.WithPreset(i));
                ShowPresets();
                ShowFine();
            });
            var silent = Ui.Switch(P.Silent, on =>
            {
                DriverSettings.Change(p => p.WithSilent(on));
                ShowPresets();
                ShowFine();
            });
            var feedback = Ui.Segmented(new[] { "Normal", "Strong", "Off" }, P.Feedback, i =>
            {
                DriverSettings.Change(p => p with { Feedback = i });
                ShowPresets();
                ShowFine();
            });
            Dim(strength, normal);
            Dim(silent, normal);
            _presetsHost.Children.Clear();
            _presetsHost.Children.Add(Ui.SettingsCard("Click",
                // Feedback first: it decides whether Strength and Silent apply
                ("Feedback", "Off also turns the click off", "vibrate", feedback),
                ("Strength", "How strong the click feels", "mouse-pointer-click", strength),
                ("Silent clicking", "No snap or thump: a soft, quiet tap", "volume-x", silent)));
        }

        /// <summary>
        /// Fine-tune: head (68) with Press / Release on its right; Strength, Sharpness, Depth for the one picked, and
        /// Release follows press. With the release following, its rows show the values it follows with and are dimmed.
        /// </summary>
        private void ShowFine()
        {
            bool normal = P.Feedback == 0;
            Feel f = _editRelease ? P.Release : P.Press;
            bool locked = _editRelease && P.ReleaseFollows;
            var g = new Grid();
            Ui.CardHead(g, "Fine-tune", "Apply, then click the trackpad to feel it");
            var which = Ui.Segmented(new[] { "Press", "Release" }, _editRelease ? 1 : 0, i =>
            {
                _editRelease = i == 1;
                ShowFine();
            });
            which.HorizontalAlignment = HorizontalAlignment.Right;
            which.VerticalAlignment = VerticalAlignment.Top;
            which.Margin = new Thickness(0, 18, 20, 0);
            g.Children.Add(which);

            FeelSlider Slider(int value, int max, Func<Feel, int, Feel> set)
            {
                var s = new FeelSlider(value, max);
                s.Changed += v =>
                {
                    // a slider changes the feel (the preset becomes Custom); the release follows the press if it does
                    DriverSettings.Change(p => _editRelease ? p with { Release = set(p.Release, v) } : p.WithPress(set(p.Press, v)));
                    ShowPresets();
                };
                Dim(s, normal && !locked);
                return s;
            }
            var rows = new (string Label, string Desc, string Icon, FrameworkElement Control)[]
            {
                ("Intensity", "How strong the whole tap is", "zap", Slider(f.Strength, 255, (x, v) => x with { Strength = v })),
                ("Snap", "A crisp, high click you also hear", "volume-2", Slider(f.Sharpness, Feel.MaxSharpness, (x, v) => x with { Sharpness = v })),
                ("Thump", "A low knock you feel more than hear", "waves", Slider(f.Depth, Feel.MaxDepth, (x, v) => x with { Depth = v })),
                ("Release follows press", "Off: set the release on its own", "link", Ui.Switch(P.ReleaseFollows, on =>
                {
                    DriverSettings.Change(p => p with { ReleaseFollows = on, Release = on ? DriverChoices.Follow(p.Press) : p.Release });
                    ShowPresets();
                    ShowFine();
                })),
            };
            for (int i = 0; i < rows.Length; i++)
            {
                var row = Ui.SettingRow(i, true, rows[i].Label, rows[i].Icon, rows[i].Control, rows[i].Desc);
                row.Margin = new Thickness(0, 68 + i * 56, 0, 0);
                g.Children.Add(row);
            }
            Dim(rows[3].Control, normal);
            _fineHost.Children.Clear();
            _fineHost.Children.Add(Ui.Card(g));
        }

        private static void Dim(FrameworkElement e, bool usable)
        {
            e.Opacity = usable ? 1 : 0.4;
            e.IsHitTestVisible = usable;
        }

        private static TextBlock Number(string v)
        {
            var t = Ui.Text(v, 18, semibold: true, font: "CbMonoFont");
            t.VerticalAlignment = VerticalAlignment.Bottom;
            return t;
        }

        /// <summary>
        /// Try it (level with Fine-tune's bottom): head, the bar standing in the middle from 84 down to 24 above the
        /// numbers, and the numbers in a 2 x 2 grid (52 a row) 16 from the bottom.
        /// </summary>
        private Border TryIt()
        {
            var g = new Grid();
            Ui.CardHead(g, "Try it", "Your press and where clicks happen");

            const double gridH = 2 * 56;   // two rows of 44, 12 apart with a line between
            _bar.Margin = new Thickness(20, 84, 20, 16 + gridH + 24);
            g.Children.Add(_bar);

            var grid = new Grid { Height = gridH, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(20, 0, 20, 16) };
            grid.RowDefinitions.Add(new RowDefinition());
            grid.RowDefinitions.Add(new RowDefinition());
            grid.ColumnDefinitions.Add(new ColumnDefinition());
            grid.ColumnDefinitions.Add(new ColumnDefinition());
            grid.Children.Add(Ui.At(Ui.Divider(new Thickness(0)), 0, 0, 2));
            grid.Children.Add(Ui.At(Ui.Divider(new Thickness(0, 2, 0, 0)), 1, 0, 2));   // between the rows (Vellum ck-try-g-row)
            var cells = new (string Label, TextBlock Value)[] { ("Now", _now), ("Clicks at", _clickAt), ("Releases at", _releaseAt), ("Firm press", Number(FirmPress.ToString())) };
            for (int k = 0; k < 4; k++)
            {
                // the key (the mark's own shape on the bar, so the grid is its legend) and the name on one line, 12 in;
                // the number centred in its half under them (Vellum, 2026-12-10)
                var cell = new Grid { Height = 44, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 8, 0, 0) };
                var (kw, kh, kc) = k switch { 0 => (10.0, 10.0, "accent"), 1 => (12.0, 2.0, "text"), 2 => (12.0, 2.0, "dim"), _ => (12.0, 2.0, "warn") };
                var head = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Top, Height = 16 };
                head.Children.Add(new Border { Width = kw, Height = kh, CornerRadius = new CornerRadius(kh > 2 ? 2 : 1), Background = Ui.B(kc), VerticalAlignment = VerticalAlignment.Center });
                head.Children.Add(Ui.Text(cells[k].Label, 12, "dim"));
                cell.Children.Add(head);
                cells[k].Value.Margin = new Thickness(0);
                cells[k].Value.HorizontalAlignment = HorizontalAlignment.Center;
                cell.Children.Add(cells[k].Value);
                grid.Children.Add(Ui.At(cell, k / 2, k % 2));
            }
            var mid = new Border { Width = 1, Background = Ui.B("divider"), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 8, 0, 0) };
            Grid.SetColumn(mid, 1);
            Grid.SetRowSpan(mid, 2);
            grid.Children.Add(mid);
            g.Children.Add(grid);
            return Ui.Card(g);
        }

        /// <summary>
        /// The hardest finger now; on the frame the button goes down, the pressure the click triggered at, on the frame
        /// it comes up, the pressure it released at (the firmware decides both; nothing reports them beforehand). The
        /// last ten of each, averaged, are where your clicks trigger and release.
        /// </summary>
        private void OnFrame(TouchFrame f)
        {
            int now = 0;
            foreach (TouchContact c in f.Contacts)
                if (c.Tip && !c.IsPalm && c.Pressure > now)
                    now = c.Pressure;
            if (f.ButtonDown != _down)
            {
                // a release frame may already read 0: the last pressure before it counts then
                List<int> list = f.ButtonDown ? _downs : _ups;
                list.Add(f.ButtonDown || now > 0 ? now : _last);
                if (list.Count > 10)
                    list.RemoveAt(0);
                int? Avg(List<int> l) => l.Count == 0 ? null : (int)Math.Round(l.Average());
                _clickAt.Text = Avg(_downs)?.ToString() ?? "–";
                _releaseAt.Text = Avg(_ups)?.ToString() ?? "–";
                _bar.Marks(Avg(_downs), Avg(_ups));
            }
            _down = f.ButtonDown;
            _last = now;
            _now.Text = now.ToString();
            _bar.Show(now, f.ButtonDown);
        }

        private void Redraw()
        {
            ShowPresets();
            ShowFine();
        }

        public override void Leave()
        {
            DriverSettings.Reverted -= Redraw;
            if (_running)
                _reader.Stop();
            _reader.Dispose();
            _running = false;
        }

        /// <summary>
        /// A fine-tune slider (Vellum ft_slider): the track (196) with the fill and an 18 thumb at the value, the number
        /// in a 44 × 32 box 20 to its right. Drag or click on the track.
        /// </summary>
        private sealed class FeelSlider : Grid
        {
            private const double W = 196;
            private readonly Canvas _c = new() { Width = W, Height = 32, HorizontalAlignment = HorizontalAlignment.Left, Background = new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.Transparent) };
            private readonly Border _fill = new() { Height = 4, CornerRadius = new CornerRadius(2) };
            private readonly Ellipse _thumb = new() { Width = 18, Height = 18, StrokeThickness = 2 };
            private readonly TextBlock _number = Ui.Text("", 14, semibold: true, font: "CbMonoFont");
            private readonly int _max;
            private int _value;

            public event Action<int>? Changed;

            public FeelSlider(int value, int max)
            {
                (_value, _max) = (Math.Clamp(value, 0, max), max);
                Width = W + 20 + 44;
                Height = 32;
                var track = new Border { Width = W, Height = 4, CornerRadius = new CornerRadius(2), Background = Ui.B("edge") };
                _fill.Background = Ui.B("accent");
                _thumb.Fill = Ui.B("accent");
                _thumb.Stroke = Ui.B("tile");
                Canvas.SetTop(track, 14);
                Canvas.SetTop(_fill, 14);
                Canvas.SetTop(_thumb, 7);
                _c.Children.Add(track);
                _c.Children.Add(_fill);
                _c.Children.Add(_thumb);
                Children.Add(_c);
                _number.HorizontalAlignment = HorizontalAlignment.Center;
                Children.Add(new Border
                {
                    Width = 44, Height = 32, HorizontalAlignment = HorizontalAlignment.Right, CornerRadius = new CornerRadius(8),
                    Background = Ui.B("paper"), BorderBrush = Ui.B("edge"), BorderThickness = new Thickness(1), Child = _number,
                });
                _c.PointerPressed += (_, e) =>
                {
                    _c.CapturePointer(e.Pointer);
                    Pick(e);
                };
                _c.PointerMoved += (_, e) =>
                {
                    if (e.Pointer.IsInContact)
                        Pick(e);
                };
                _c.PointerReleased += (_, e) => _c.ReleasePointerCapture(e.Pointer);
                Draw();
            }

            private void Pick(PointerRoutedEventArgs e)
            {
                int v = (int)Math.Round(Math.Clamp(e.GetCurrentPoint(_c).Position.X / W, 0, 1) * _max);
                if (v == _value)
                    return;
                _value = v;
                Draw();
                Changed?.Invoke(v);
            }

            private void Draw()
            {
                double x = Math.Round(W * _value / _max);
                _fill.Width = Math.Max(x, 1);
                Canvas.SetLeft(_thumb, x - 9);
                _number.Text = _value.ToString();
            }
        }

        /// <summary>
        /// The pressure bar standing in the middle (Vellum ck-try): 0 at the bottom, 255 at the top, the scale's two ends
        /// on its left. Your press now fills it (green while the button is down), its number on the left at the fill's
        /// top. Lines across it: where your clicks trigger (text), release (dim), the firm press (warn), each with a brief
        /// label on its right, pushed apart when close.
        /// </summary>
        private sealed class PressBar : Grid
        {
            private readonly Canvas _c = new() { Width = 0 };
            private readonly Border _track = new() { Width = 10, CornerRadius = new CornerRadius(5) };
            private readonly Border _fill = new() { Width = 10, CornerRadius = new CornerRadius(5) };
            private readonly TextBlock _nowT = Ui.Text("", 12, semibold: true, font: "CbMonoFont");
            private readonly TextBlock _s255 = Ui.Text("255", 11, "dim", font: "CbMonoFont"), _s0 = Ui.Text("0", 11, "dim", font: "CbMonoFont");
            private readonly (Border Line, StackPanel Label, TextBlock Value)[] _lines;
            private readonly int?[] _at = { FirmPress, null, null };   // firm, click, release
            private int _now;
            private bool _down;

            public PressBar()
            {
                _track.Background = Ui.B("paper");
                _track.BorderBrush = Ui.B("line");
                _track.BorderThickness = new Thickness(1);
                foreach (UIElement e in new UIElement[] { _track, _fill, _nowT, _s255, _s0 })
                    _c.Children.Add(e);
                _lines = new[] { ("Firm", "warn"), ("Click", "text"), ("Release", "dim") }.Select(m =>
                {
                    var line = new Border { Width = 24, Height = 2, CornerRadius = new CornerRadius(1), Background = Ui.B(m.Item2) };
                    var value = Ui.Text("", 12, m.Item2, font: "CbMonoFont");
                    var label = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
                    label.Children.Add(Ui.Text(m.Item1, 12, m.Item2));
                    label.Children.Add(value);
                    _c.Children.Add(line);
                    _c.Children.Add(label);
                    return (line, label, value);
                }).ToArray();
                _c.HorizontalAlignment = HorizontalAlignment.Center;
                Children.Add(_c);
                SizeChanged += (_, _) => Layout();
            }

            public void Show(int now, bool down)
            {
                (_now, _down) = (now, down);
                Layout();
            }

            public void Marks(int? clickAt, int? releaseAt)
            {
                (_at[1], _at[2]) = (clickAt, releaseAt);
                Layout();
            }

            private void Layout()
            {
                double h = ActualHeight;
                if (h <= 0)
                    return;
                double Y(int v) => Math.Round(h - h * Math.Clamp(v, 0, 255) / 255.0);
                // x 0 is the card's middle: the 10 wide bar from -5 to 5
                Place(_track, -5, 0);
                _track.Height = h;
                double top = Y(_now);
                Place(_fill, -5, top);
                _fill.Height = h - top;
                _fill.Background = Ui.B(_down ? "good" : "accent");
                _fill.Visibility = _now > 0 ? Visibility.Visible : Visibility.Collapsed;
                _nowT.Text = _now.ToString();
                _nowT.Visibility = _fill.Visibility;
                PlaceRight(_nowT, -12, Math.Min(top - 8, h - 26));
                PlaceRight(_s255, -12, -6);
                PlaceRight(_s0, -12, h - 10);

                // lines at their values; labels top-down, at least 18 apart so they never overlap
                var shown = Enumerable.Range(0, 3).Where(i => _at[i] is not null).OrderBy(i => Y(_at[i]!.Value)).ToList();
                double next = double.NegativeInfinity;
                for (int i = 0; i < 3; i++)
                {
                    bool on = shown.Contains(i);
                    _lines[i].Line.Visibility = _lines[i].Label.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
                }
                foreach (int i in shown)
                {
                    double y = Y(_at[i]!.Value);
                    Place(_lines[i].Line, -12, y - 1);
                    _lines[i].Value.Text = _at[i]!.Value.ToString();
                    double ly = Math.Max(y - 9, next);
                    Place(_lines[i].Label, 22, ly);
                    next = ly + 18;
                }
            }

            private static void Place(FrameworkElement e, double x, double y)
            {
                Canvas.SetLeft(e, x);
                Canvas.SetTop(e, y);
            }

            /// <summary>A number set right at <paramref name="right"/> (left of the bar).</summary>
            private static void PlaceRight(TextBlock t, double right, double y)
            {
                t.Measure(new global::Windows.Foundation.Size(100, 100));
                Place(t, right - t.DesiredSize.Width, y);
            }
        }
    }
}
