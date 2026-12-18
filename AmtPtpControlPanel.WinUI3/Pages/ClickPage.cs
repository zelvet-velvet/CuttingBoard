using CuttingBoard.Agent;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Shapes;

namespace AmtPtpControlPanel.WinUI3.Pages
{
    /// <summary>
    /// Click (Vellum Click): right, the presets (Light / Medium / Firm / Custom, silent, feedback) and Fine-tune for the
    /// press or the release (the feel pad and Thump; the release follows the press unless turned off); left, Try it:
    /// the pressure bar standing in the middle, the numbers under it, the firm press set there (drag its tag or type
    /// it). Driver settings: Apply writes them, Reset drops them; the firm press is saved at once (the agent's).
    /// </summary>
    public sealed class ClickPage : PageBase
    {
        private readonly TouchpadReader _reader = new();
        private readonly Grid _presetsHost = new(), _fineHost = new();
        private readonly PressBar _bar = new(Settings.FirmThreshold);
        private readonly TextBox _firmBox = Ui.InlineField(Settings.FirmThreshold.ToString(), 72, 18, semibold: true);
        private readonly TextBlock _now = Number("–"), _clickAt = Number("–"), _releaseAt = Number("–");
        private readonly List<int> _downs = new(), _ups = new();
        private bool _editRelease, _down, _running;
        private const double FineH = 308;   // Fine-tune's card: the page's cards end 24 above the window's bottom
        private int _last;   // the pressure on the frame before (a release frame may already read 0)


        public ClickPage() : base("Click", "How the click feels")
        {
            HeaderRight.Children.Add(new ApplyBar());

            var left = Ui.Rows(Ui.SettingsCardHeight(true, 3), 16, FineH, null);
            left.Children.Add(_presetsHost);
            left.Children.Add(Ui.At(_fineHost, 2));
            // Try it on the left (300), the settings on the right (Vellum Click, 2026-12-10)
            Body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(300) });
            Body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) });
            Body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            // Try it ends level with Fine-tune's bottom
            Border tryIt = TryIt();
            tryIt.VerticalAlignment = VerticalAlignment.Top;
            tryIt.Height = Ui.SettingsCardHeight(true, 3) + 16 + FineH;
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
                ("Strength", P.Silent ? "How strong the soft tap feels" : "How strong the click feels", "mouse-pointer-click", strength),
                ("Silent clicking", "No snap or thump: a soft, quiet tap", "volume-x", silent)));
        }

        /// <summary>
        /// Fine-tune (Vellum ck-ft): head (68) with Press / Release on its right; the feel pad (across Snap, up
        /// Intensity) 160 high with Thump centred in the room on its right; under a line, the feel in words and Release
        /// follows press. With the release following, its pad and Thump show the values it follows with and are dimmed.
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
            // Release follows press: a round chain badge on the seam between Press and Release (Vellum Click ckd-link),
            // in a 20 gap with a divider through it, so neither segment slides under it; linked and accent when the
            // release copies the press, broken and dim when it has its own feel
            bool follows = P.ReleaseFollows;
            var gap = new Grid();
            gap.Children.Add(new Border { Width = 1, Background = Ui.B("divider"), HorizontalAlignment = HorizontalAlignment.Center });
            var link = Lucide.Icon(follows ? "link-2" : "unlink-2", 12, follows ? "accent" : "dim");
            link.HorizontalAlignment = HorizontalAlignment.Center;
            link.VerticalAlignment = VerticalAlignment.Center;
            var badge = new Border
            {
                Width = 20, Height = 20, CornerRadius = new CornerRadius(10), Background = Ui.B("paper"),
                BorderBrush = Ui.B("edge"), BorderThickness = new Thickness(1), Child = link,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            };
            badge.PointerEntered += (_, _) => badge.Background = Ui.B("selection");
            badge.PointerExited += (_, _) => badge.Background = Ui.B("paper");
            badge.Tapped += (_, _) =>
            {
                bool on = !P.ReleaseFollows;
                DriverSettings.Change(p => p with { ReleaseFollows = on, Release = on ? DriverChoices.Follow(p.Press) : p.Release });
                ShowPresets();
                ShowFine();
            };
            ToolTipService.SetToolTip(badge, follows ? "Release follows press. Click to give the release its own feel." : "Release has its own feel. Click to make it follow press.");
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(badge, "Release follows press");
            gap.Children.Add(badge);
            Dim(badge, normal);
            which.Seam(gap, 20);
            which.HorizontalAlignment = HorizontalAlignment.Right;
            which.VerticalAlignment = VerticalAlignment.Top;
            which.Margin = new Thickness(0, 18, 20, 0);
            g.Children.Add(which);

            // a change of feel (the preset becomes Custom); the release follows the press if it does
            void Set(Func<Feel, Feel> set) =>
                DriverSettings.Change(p => _editRelease ? p with { Release = set(p.Release) } : p.WithPress(set(p.Press)));

            var word = Ui.Text(FeelPad.Words(f.Strength, f.Sharpness, f.Depth), 14, "accent", semibold: true);
            var numbers = new FeelNumbers(Feel.MaxDepth, size: 14, editable: true, color: "text");
            numbers.Show(f.Strength, f.Sharpness, f.Depth);
            numbers.Typed += (strength, snap, depth) =>
            {
                Set(x => x with { Strength = strength, Sharpness = snap, Depth = depth });
                ShowPresets();
                ShowFine();
            };
            void Word()
            {
                Feel now = _editRelease ? P.Release : P.Press;
                word.Text = FeelPad.Words(now.Strength, now.Sharpness, now.Depth);
                numbers.Show(now.Strength, now.Sharpness, now.Depth);
            }
            var area = new Grid { Height = 172, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(20, 68, 20, 0) };
            area.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            area.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(112) });   // Thump centred in it (the pad 40 narrower than the card allows)
            var pad = new FeelPad();
            pad.SetPoints(new[] { (f.Sharpness, f.Strength) }, 0);
            pad.Moved += (snap, strength) =>
            {
                Set(x => x with { Sharpness = snap, Strength = strength });
                Word();
            };
            pad.Released += ShowPresets;
            var thump = new VSlider("waves", "Thump", f.Depth, Feel.MaxDepth) { HorizontalAlignment = HorizontalAlignment.Center };
            thump.Changed += v =>
            {
                Set(x => x with { Depth = v });
                Word();
            };
            thump.Released += ShowPresets;
            area.Children.Add(pad);
            area.Children.Add(Ui.At(thump, 0, 1));
            Dim(area, normal && !locked);
            g.Children.Add(area);

            g.Children.Add(Ui.Divider(new Thickness(20, 252, 0, 0)));
            var row = Ui.Columns(52, null, 20);
            row.Height = 56;
            row.VerticalAlignment = VerticalAlignment.Top;
            row.Margin = new Thickness(0, 252, 0, 0);
            var ic = Lucide.Icon("mouse-pointer-click", 18, "dim");
            ic.HorizontalAlignment = HorizontalAlignment.Left;
            ic.Margin = new Thickness(20, 0, 0, 0);
            row.Children.Add(ic);
            // the feel: its words at the left, its three numbers at the right in fixed cells (Vellum Click ckd-row)
            word.TextTrimming = TextTrimming.CharacterEllipsis;
            word.Margin = new Thickness(0, 0, 264, 0);   // clear of the numbers (3 × 68 + 2 × 25 + 10)
            numbers.HorizontalAlignment = HorizontalAlignment.Right;
            numbers.VerticalAlignment = VerticalAlignment.Center;
            numbers.Margin = new Thickness(0, 0, -8, 2);   // the last field's own padding past the edge, so its % ends under the controls above;
            // mono digits sit low in their line: up 1 to the words' middle (measured)
            row.Children.Add(Ui.At(word, 0, 1));
            row.Children.Add(Ui.At(numbers, 0, 1));
            Dim(numbers, normal && !locked);
            g.Children.Add(row);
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
            var cells = new (string Label, FrameworkElement Value)[] { ("Now", _now), ("Clicks at", _clickAt), ("Releases at", _releaseAt), ("Firm press", _firmBox) };
            // the firm press: typed here or dragged on the bar (130-220), saved at once and the agent told
            // an inline number like its neighbours (18 semibold mono), typed in after a click
            _firmBox.Padding = new Thickness(0, 2, 0, 0);
            _firmBox.TextAlignment = TextAlignment.Center;
            _firmBox.VerticalAlignment = VerticalAlignment.Bottom;
            // its digits level with the other numbers' (measured: the field put them 5 higher)
            _firmBox.RenderTransform = new Microsoft.UI.Xaml.Media.TranslateTransform { Y = 5 };
            ToolTipService.SetToolTip(_firmBox, "Firm press: type 130-220, then Enter (or drag the orange tag)");
            void Typed()
            {
                int v = int.TryParse(_firmBox.Text.Trim(), out int n) ? n : Settings.FirmThreshold;
                SaveFirm(v);
            }
            _firmBox.LostFocus += (_, _) => Typed();
            _firmBox.KeyDown += (_, e) =>
            {
                if (e.Key == global::Windows.System.VirtualKey.Enter)
                    Typed();
            };
            _bar.FirmMoved += v => _firmBox.Text = v.ToString();
            _bar.FirmSet += SaveFirm;
            for (int k = 0; k < 4; k++)
            {
                // the key (the mark's own shape on the bar, so the grid is its legend) and the name on one line,
                // the number under them, both centred in their half
                var cell = new Grid { Height = 44, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 8, 0, 0) };
                var (kw, kh, kc) = k switch { 0 => (10.0, 10.0, "accent"), 1 => (12.0, 2.0, "text"), 2 => (12.0, 2.0, "dim"), _ => (12.0, 2.0, "warn") };
                var head = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, Height = 16 };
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

        private void SaveFirm(int v)
        {
            v = Math.Clamp(v, Settings.FirmPressThresholdMin, Settings.FirmPressThresholdMax);
            _firmBox.Text = v.ToString();
            _bar.Firm = v;
            if (v == Settings.FirmThreshold)
                return;
            Settings.Set(Settings.FirmPressThreshold, v.ToString());
            SettingsPage.TellAgent();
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
            private readonly (Border Line, FrameworkElement Label, TextBlock Value)[] _lines;
            private readonly int?[] _at = { null, null, null };   // firm, click, release
            private bool _dragFirm;

            /// <summary>The firm press while its tag is dragged; and where it was let go.</summary>
            public event Action<int>? FirmMoved, FirmSet;

            public int Firm
            {
                set
                {
                    _at[0] = value;
                    Layout();
                }
            }
            private int _now;
            private bool _down;

            public PressBar(int firm)
            {
                _at[0] = firm;
                _track.Background = Ui.B("paper");
                _track.BorderBrush = Ui.B("line");
                _track.BorderThickness = new Thickness(1);
                foreach (UIElement e in new UIElement[] { _track, _fill, _nowT, _s255, _s0 })
                    _c.Children.Add(e);
                _lines = new[] { ("Firm", "warn"), ("Click", "text"), ("Release", "dim") }.Select(m =>
                {
                    bool firm = m.Item1 == "Firm";
                    var line = new Border { Width = firm ? 34 : 24, Height = 2, CornerRadius = new CornerRadius(1), Background = Ui.B(m.Item2) };
                    var value = Ui.Text("", 12, firm ? "text" : m.Item2, semibold: firm, font: "CbMonoFont");
                    var label = new StackPanel { Orientation = Orientation.Horizontal, Spacing = firm ? 5 : 6 };
                    label.Children.Add(Ui.Text(m.Item1, 12, m.Item2, semibold: firm));
                    label.Children.Add(value);
                    foreach (FrameworkElement t in label.Children.OfType<FrameworkElement>())
                        t.VerticalAlignment = VerticalAlignment.Center;
                    if (!firm)
                        label.Height = 18;   // centred on its line (Layout)
                    FrameworkElement shown = label;
                    if (firm)
                    {
                        // the firm press: a tag on its line, dragged up or down to set it (Vellum ck-try-firm-tag)
                        var tag = new Border
                        {
                            Height = 24, Padding = new Thickness(8, 0, 8, 0), CornerRadius = new CornerRadius(12), Background = Ui.B("tile"),
                            BorderBrush = Ui.B("warn"), BorderThickness = new Thickness(1.5), Child = label,
                        };
                        ToolTipService.SetToolTip(tag, "Drag to set how hard a firm press is");
                        tag.PointerPressed += (_, e) => _dragFirm = tag.CapturePointer(e.Pointer);
                        tag.PointerMoved += (_, e) =>
                        {
                            if (!_dragFirm || ActualHeight <= 0)
                                return;
                            double y = e.GetCurrentPoint(_c).Position.Y;
                            int v = Math.Clamp((int)Math.Round(255 * (ActualHeight - y) / ActualHeight), Settings.FirmPressThresholdMin, Settings.FirmPressThresholdMax);
                            if (v == _at[0])
                                return;
                            _at[0] = v;
                            Layout();
                            FirmMoved?.Invoke(v);
                        };
                        void Let(Microsoft.UI.Xaml.Input.Pointer p)
                        {
                            if (!_dragFirm)
                                return;
                            _dragFirm = false;
                            tag.ReleasePointerCapture(p);
                            FirmSet?.Invoke(_at[0] ?? Settings.FirmPressThresholdDefault);
                        }
                        tag.PointerReleased += (_, e) => Let(e.Pointer);
                        tag.PointerCaptureLost += (_, e) => Let(e.Pointer);
                        shown = tag;
                    }
                    _c.Children.Add(line);
                    _c.Children.Add(shown);
                    return (line, shown, value);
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
                    double half = i == 0 ? 12 : 9;   // the firm tag is 24 high, the labels 18
                    Place(_lines[i].Line, i == 0 ? -16 : -12, y - 1);
                    _lines[i].Value.Text = _at[i]!.Value.ToString();
                    double ly = Math.Max(y - half, next);
                    Place(_lines[i].Label, i == 0 ? 18 : 22, ly);
                    next = ly + 2 * half;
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
