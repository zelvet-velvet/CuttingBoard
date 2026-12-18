using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Shapes;

namespace AmtPtpControlPanel.WinUI3.Pages
{
    /// <summary>
    /// Pointer (Vellum Pointer): when a finger lifts (the driver stops the pointer at a pressure or a contact size, so
    /// it doesn't jump as the finger leaves), with your own last lift-off measured live; then touch filtering and
    /// Windows' own touchpad settings. Driver settings: Apply in the header writes them.
    /// </summary>
    public sealed class PointerPage : PageBase
    {
        private readonly TouchpadReader _reader = new();
        private readonly LiftSlider _slider = new();
        private readonly TextBlock _lastLabel = Ui.Text("Your last lift-off: –", 14);
        private readonly Button _use = Ui.Button("Use –", icon: "arrow-down-to-line");
        private readonly Dictionary<int, TouchContact> _lastSeen = new();
        private readonly Grid _stopRow, _lastRow;
        private readonly TextBlock _stopLabel;
        private int _lastLift = -1;
        private bool _running;

        public PointerPage() : base("Pointer", "How fingers move the pointer")
        {
            HeaderRight.Children.Add(new ApplyBar());
            DriverChoices c = DriverSettings.Pending;

            // When a finger lifts: head 68 with the mode on its right, then the stop value and your last lift-off
            var lift = new Grid();
            Ui.CardHead(lift, "When a finger lifts", "Stop the pointer jumping as you lift");
            var mode = Ui.Segmented(new[] { "Off", "Pressure", "Size" }, c.LiftMode, i =>
            {
                // a new mode starts at its suggested value (size 7, pressure 0: the upstream panel's advice)
                DriverSettings.Change(p => p with { LiftMode = i, LiftValue = i == 2 ? 7 : 0 });
                ShowMode();
            });
            mode.HorizontalAlignment = HorizontalAlignment.Right;
            mode.VerticalAlignment = VerticalAlignment.Top;
            mode.Margin = new Thickness(0, 18, 20, 0);
            lift.Children.Add(mode);
            _stopRow = Ui.SettingRow(0, true, "Stop at contact size", "ruler", _slider, "Lower stops sooner, higher waits longer");
            _stopRow.Margin = new Thickness(0, 68, 0, 0);
            _stopLabel = (TextBlock)_stopRow.Children.OfType<TextBlock>().First();
            _lastRow = Ui.SettingRow(1, true, "", "activity", _use, "Measured live while you use the trackpad (the tick on the slider)");
            _lastRow.Margin = new Thickness(0, 68 + 56, 0, 0);
            var lastText = _lastRow.Children.OfType<TextBlock>().First();
            _lastRow.Children.Remove(lastText);
            _lastLabel.VerticalAlignment = VerticalAlignment.Top;
            _lastLabel.Margin = lastText.Margin;
            _lastRow.Children.Add(_lastLabel);
            lift.Children.Add(_stopRow);
            lift.Children.Add(_lastRow);
            _slider.Changed += v => DriverSettings.Change(p => p with { LiftValue = v });
            _use.Click += (_, _) =>
            {
                if (_lastLift < 0)
                    return;
                _slider.Value = _lastLift;
                DriverSettings.Change(p => p with { LiftValue = _lastLift });
            };

            var win = Ui.Button("Open", icon: "external-link");
            win.Click += async (_, _) => await global::Windows.System.Launcher.LaunchUriAsync(new Uri("ms-settings:devices-touchpad"));
            var filter = Ui.SettingsCard("Touch filtering",
                ("Palm rejection", "Ignore a resting palm", "hand", Ui.Switch(c.Palm, on => DriverSettings.Change(p => p with { Palm = on }))),
                ("Ignore hovering fingers", "Near the surface but not touching", "scan", Ui.Switch(c.Hover, on => DriverSettings.Change(p => p with { Hover = on }))),
                // IgnoreButtonFinger: despite its name the driver locks every finger where it is from the press until it lifts
                // (AmtPtpHidFilter Input.c, "lock the pointer", read 2026-12-15), so no moving with another finger
                ("Hold the pointer still on a click", "From the press until your fingers lift. Off: another finger can keep moving it", "pointer-off", Ui.Switch(c.ClickFinger, on => DriverSettings.Change(p => p with { ClickFinger = on }))),
                ("Invert movement", null, "arrow-left-right", Ui.Switch(c.Invert, on => DriverSettings.Change(p => p with { Invert = on }))),
                ("Windows touchpad settings", "Speed, tap to click, scrolling, 3- and 4-finger gestures", "monitor-cog", win));

            var page = Ui.Rows(68 + 2 * 56 + 4 + 6, 16, Ui.SettingsCardHeight(true, 5) + 6, null);   // + 6 each: down to the page's bottom margin
            page.Children.Add(Ui.Card(lift));
            page.Children.Add(Ui.At(filter, 2));
            Body.Children.Add(page);
            ShowMode();

            // a change that didn't go through (or Reset): the page again, from what the drivers use
            DriverSettings.Reverted += Rebuild;
            _reader.FrameReceived += f => DispatcherQueue.TryEnqueue(() => OnFrame(f));
            Loaded += (_, _) =>
            {
                if (!_running && ShellWindow.Hwnd != IntPtr.Zero)
                    _running = _reader.Start(ShellWindow.Hwnd);
            };
        }

        /// <summary>The rows follow the mode: what the value stops at, its range; dimmed when Off.</summary>
        private void ShowMode()
        {
            DriverChoices c = DriverSettings.Pending;
            bool pressure = c.LiftMode == 1;
            _stopLabel.Text = pressure ? "Stop at pressure" : "Stop at contact size";
            _slider.Max = pressure ? 40 : 20;
            _slider.Value = c.LiftMode == 0 ? (pressure ? 0 : 7) : c.LiftValue;
            foreach (FrameworkElement e in new FrameworkElement[] { _stopRow, _lastRow })
            {
                e.Opacity = c.LiftMode == 0 ? 0.4 : 1;
                e.IsHitTestVisible = c.LiftMode != 0;
            }
            _lastLift = -1;
            ShowLast();
        }

        /// <summary>
        /// A finger's last report before it lifts: its contact size (the trackpad's raw TouchMajor, the driver's
        /// StopSize unit) or its pressure, whichever the mode stops at. Palms don't count.
        /// </summary>
        private void OnFrame(TouchFrame f)
        {
            var now = new HashSet<int>();
            foreach (TouchContact t in f.Contacts)
                if (t.Tip && !t.IsPalm)
                {
                    now.Add(t.Id);
                    _lastSeen[t.Id] = t;
                }
            foreach (int id in _lastSeen.Keys.Where(id => !now.Contains(id)).ToList())
            {
                TouchContact gone = _lastSeen[id];
                _lastSeen.Remove(id);
                int v = DriverSettings.Pending.LiftMode == 1 ? gone.Pressure : gone.MajorRaw;
                if (v >= 0)
                {
                    _lastLift = v;
                    ShowLast();
                }
            }
        }

        private void ShowLast()
        {
            string v = _lastLift < 0 ? "–" : _lastLift.ToString();
            _lastLabel.Text = $"Your last lift-off: {v}";
            ((TextBlock)((StackPanel)_use.Content).Children[1]).Text = $"Use {v}";
            _use.IsEnabled = _lastLift >= 0;
            _slider.Yours = _lastLift;
            // the range stretches to show your own value (the driver's unit is to be confirmed: 68 measured, 7 advised)
            if (_lastLift >= 0)
                _slider.Max = Math.Max(DriverSettings.Pending.LiftMode == 1 ? 40 : 20, _lastLift + 5);
        }

        private static void Rebuild() => Go?.Invoke("touch");

        public override void Leave()
        {
            DriverSettings.Reverted -= Rebuild;
            if (_running)
                _reader.Stop();
            _reader.Dispose();
            _running = false;
        }

        /// <summary>
        /// The stop value (Vellum lift_slider): a 280 track, 4 high, filled in accent to the value, an 18 thumb; your last
        /// lift-off as a 2 × 14 tick; the number in a 44 × 32 box 20 to its right. Drag or click on the track.
        /// </summary>
        private sealed class LiftSlider : Grid
        {
            private const double W = 280;
            private readonly Canvas _c = new() { Width = W, Height = 32, Background = new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.Transparent) };
            private readonly Border _track = new() { Width = W, Height = 4, CornerRadius = new CornerRadius(2) };
            private readonly Border _fill = new() { Height = 4, CornerRadius = new CornerRadius(2) };
            private readonly Rectangle _yours = new() { Width = 2, Height = 14, RadiusX = 1, RadiusY = 1 };
            private readonly Ellipse _thumb = new() { Width = 18, Height = 18, StrokeThickness = 2 };
            private readonly TextBlock _number = Ui.Text("", 14, semibold: true, font: "CbMonoFont");
            private int _value, _max = 20, _mine = -1;

            public event Action<int>? Changed;

            public LiftSlider()
            {
                Width = W + 20 + 44;
                Height = 32;
                _track.Background = Ui.B("edge");
                _fill.Background = Ui.B("accent");
                _yours.Fill = Ui.B("text");
                _thumb.Fill = Ui.B("accent");
                _thumb.Stroke = Ui.B("tile");
                Canvas.SetTop(_track, 14);
                Canvas.SetTop(_fill, 14);
                Canvas.SetTop(_yours, 9);
                Canvas.SetTop(_thumb, 7);
                _c.Children.Add(_track);
                _c.Children.Add(_fill);
                _c.Children.Add(_yours);
                _c.Children.Add(_thumb);
                _c.HorizontalAlignment = HorizontalAlignment.Left;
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
                Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(this, "Stop value");
                Draw();
            }

            public int Max { set { _max = Math.Max(value, _value); Draw(); } }
            public int Value { get => _value; set { _value = Math.Max(0, value); _max = Math.Max(_max, _value); Draw(); } }
            public int Yours { set { _mine = value; Draw(); } }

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
                double X(int v) => Math.Round(W * Math.Clamp(v, 0, _max) / Math.Max(1, _max));
                _fill.Width = X(_value);
                Canvas.SetLeft(_thumb, X(_value) - 9);
                _yours.Visibility = _mine >= 0 ? Visibility.Visible : Visibility.Collapsed;
                Canvas.SetLeft(_yours, X(_mine) - 1);
                _number.Text = _value.ToString();
            }
        }
    }
}
