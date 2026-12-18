using System.Globalization;
using CuttingBoard.Agent;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace AmtPtpControlPanel.WinUI3.Pages
{
    /// <summary>
    /// Overview (Vellum screen "Overview", 1000 × 680; Live view merged in, 2026-12-10). Left, the Trackpad card: the pad
    /// live, and under it the Show chips and the pad colour. Right, a 260 wide column: Contacts (five rows, a dash
    /// where no touch is) over Features (276 high). Every card reaches the page's bottom margin.
    /// </summary>
    public sealed class OverviewPage : PageBase
    {
        // Contacts columns (Vellum ov-contacts): heading, distance of its right edge from the card's right edge. ID: left, 20.
        // Each column as wide as its widest content (four mono characters; PRESS its heading), 18 between each.
        private static readonly (string Head, double Right)[] Columns = { ("X", 177), ("Y", 127), ("MM", 78), ("PRESS", 20) };

        private const int Rows = 5;   // the trackpad reports at most five touches

        private readonly TrackpadLiveView _live = LivePad.Create();
        private readonly StackPanel _rows = new();
        private readonly Dictionary<int, int> _numbers = new();
        private TouchFrame? _last;
        private DateTime _lastFrame;
        private bool _dirty;
        private Microsoft.UI.Dispatching.DispatcherQueueTimer? _tableTimer;
        private bool _running;

        public OverviewPage() : base("Overview", "Magic Trackpad 2")
        {
            Body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            Body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) });
            Body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(260) });

            Body.Children.Add(TrackpadCard());

            var right = new Grid();
            right.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            right.RowDefinitions.Add(new RowDefinition { Height = new GridLength(16) });
            right.RowDefinitions.Add(new RowDefinition { Height = new GridLength(48 + 4 * 56 + 4) });
            right.Children.Add(ContactsCard());
            var features = FeaturesCard();
            Grid.SetRow(features, 2);
            right.Children.Add(features);
            Grid.SetColumn(right, 2);
            Body.Children.Add(right);

            ShowContacts(Array.Empty<TouchContact>());
            _live.Frame += f =>
            {
                _last = f;
                _lastFrame = DateTime.UtcNow;
                _dirty = true;
            };
            Loaded += (_, _) =>
            {
                if (!_running && ShellWindow.Hwnd != IntPtr.Zero)
                {
                    _live.Start(ShellWindow.Hwnd);
                    _running = true;
                }
                // The table at 10 updates a second, so the numbers stay readable (the pad runs at full speed). The
                // trackpad stops reporting once nothing is on it: a quarter second without a report empties the table,
                // as it empties the pad, so a skipped last report never leaves lifted fingers listed.
                _tableTimer ??= DispatcherQueue.CreateTimer();
                _tableTimer.Interval = TimeSpan.FromMilliseconds(100);
                _tableTimer.Tick += (_, _) =>
                {
                    if (_last is not null && (DateTime.UtcNow - _lastFrame).TotalSeconds > 0.25)
                    {
                        _last = null;
                        ShowContacts(Array.Empty<TouchContact>());
                    }
                    else if (_dirty && _last is { } f)
                    {
                        _dirty = false;
                        ShowContacts(f.Contacts);
                    }
                };
                _tableTimer.Start();
                ShowDevice(DeviceStatus.Current);
                // Windows' own 3/4/5-finger gestures are paused while the Overview is open, so a swipe can be watched
                // instead of switching apps or desktops. The pointer, scrolling and clicks work as usual. Windows only
                // applies it while CuttingBoard is in front.
                TouchpadGestures.Claim(true);
            };
        }

        /// <summary>
        /// Head (68 high: title, the surface size), the pad 20 from the sides and 16 above the divider (as large as
        /// its room allows, centred in it), then the divider and the strip in the middle of the 65 under it (16 above,
        /// 16 below): the Show chips left, 8 apart, and the pad colour right.
        /// </summary>
        private Border TrackpadCard()
        {
            var g = new Grid();
            g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(68) });
            g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(65) });
            Ui.CardHead(g, "Trackpad", "160 × 115 mm, to scale, gestures paused on this page");

            _live.FitHeight = true;
            _live.Margin = new Thickness(20, 0, 20, 16);
            Grid.SetRow(_live, 1);
            g.Children.Add(_live);

            var divider = Ui.Divider(new Thickness(20, 0, 20, 0));   // as the other pad cards
            Grid.SetRow(divider, 2);
            g.Children.Add(divider);

            var chips = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Bottom,
                                         Margin = new Thickness(20, 0, 0, 16) };
            chips.Children.Add(Ui.Chip("Contact size", LiveViewSettings.ShowContactSize, on =>
            {
                LiveViewSettings.ShowContactSize = on;
                LivePad.Apply(_live);
            }));
            chips.Children.Add(Ui.Chip("Pressure", LiveViewSettings.ShowPressure, on =>
            {
                LiveViewSettings.ShowPressure = on;
                LivePad.Apply(_live);
            }));
            chips.Children.Add(Ui.Chip("Palms", LiveViewSettings.ShowPalms, on =>
            {
                LiveViewSettings.ShowPalms = on;
                LivePad.Apply(_live);
                if (_last is { } f)
                    ShowContacts(f.Contacts);
            }));
            ToolTipService.SetToolTip(chips.Children[0], "Off: every finger is the same round dot");
            ToolTipService.SetToolTip(chips.Children[1], "The ring that moves out the harder a finger presses");
            Grid.SetRow(chips, 2);
            g.Children.Add(chips);

            var colour = Ui.Segmented(new[] { "White", "Black" }, LiveViewSettings.DarkPad ? 1 : 0, i =>
            {
                LiveViewSettings.DarkPad = i == 1;
                LivePad.Apply(_live);
            });
            colour.HorizontalAlignment = HorizontalAlignment.Right;
            colour.VerticalAlignment = VerticalAlignment.Bottom;
            colour.Margin = new Thickness(0, 0, 20, 16);
            ToolTipService.SetToolTip(colour, "Pad colour, like your trackpad");
            Grid.SetRow(colour, 2);
            g.Children.Add(colour);
            return Ui.Card(g);
        }

        /// <summary>
        /// Title, column heads at 52 (11 bold dim), a line at 74; under it always five rows, 32 high (the trackpad
        /// reports at most five touches). A row with no touch shows a dash in every column, so the card never
        /// changes size.
        /// </summary>
        private Border ContactsCard()
        {
            var g = new Grid();
            g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(76) });
            g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            Ui.CardHead(g, "Contacts");
            AddCell(g, "ID", 52, left: 20, head: true);
            foreach (var (head, right) in Columns)
                AddCell(g, head, 52, right: right, head: true);
            g.Children.Add(Ui.Divider(new Thickness(20, 74, 0, 0)));
            Grid.SetRow(_rows, 1);
            g.Children.Add(_rows);
            return Ui.Card(g);
        }

        private void ShowContacts(IReadOnlyList<TouchContact> contacts)
        {
            // Number fingers from 1 as they land and free a number when its finger lifts (the trackpad's own ids keep growing).
            var ids = contacts.Select(c => c.Id).ToHashSet();
            foreach (int gone in _numbers.Keys.Where(k => !ids.Contains(k)).ToList())
                _numbers.Remove(gone);
            foreach (TouchContact c in contacts.Where(c => !c.IsPalm && !_numbers.ContainsKey(c.Id)))
            {
                int n = 1;
                while (_numbers.ContainsValue(n))
                    n++;
                _numbers[c.Id] = n;
            }

            _rows.Children.Clear();
            var shown = contacts.Where(c => c.Tip && (!c.IsPalm || LiveViewSettings.ShowPalms))
                                .OrderBy(c => c.IsPalm).ThenBy(c => _numbers.GetValueOrDefault(c.Id)).Take(Rows).ToList();
            var f = CultureInfo.InvariantCulture;
            for (int i = 0; i < Rows; i++)
            {
                var row = new Grid { Height = 32 };
                if (i > 0)
                    row.Children.Add(Ui.Divider(new Thickness(20, 0, 0, 0)));
                string id = "—", color = "dim";
                string[] values = { "—", "—", "—", "—" };
                if (i < shown.Count)
                {
                    TouchContact c = shown[i];
                    id = c.IsPalm ? "P" : _numbers[c.Id].ToString(f);
                    color = c.IsPalm ? "dim" : "text";
                    values = new[]
                    {
                        c.X.ToString("0.00", f), c.Y.ToString("0.00", f),
                        c.MajorMm > 0 ? c.MajorMm.ToString("0.0", f) : "—",
                        c.IsPalm || c.Pressure < 0 ? "—" : c.Pressure.ToString(f),
                    };
                }
                AddCell(row, id, -1, left: 20, color: color);
                for (int j = 0; j < Columns.Length; j++)
                    AddCell(row, values[j], -1, right: Columns[j].Right, color: color);
                _rows.Children.Add(row);
            }
        }

        private static void AddCell(Grid g, string text, double top, double left = -1, double right = -1, bool head = false, string color = "text")
        {
            TextBlock t = head ? Ui.Text(text, 11, "dim", bold: true) : Ui.Text(text, 13, color, font: "CbMonoFont");
            if (head)
                t.CharacterSpacing = 60;
            // top < 0: centred in its row
            t.VerticalAlignment = top < 0 ? VerticalAlignment.Center : VerticalAlignment.Top;
            t.HorizontalAlignment = left >= 0 ? HorizontalAlignment.Left : HorizontalAlignment.Right;
            t.Margin = new Thickness(left >= 0 ? left : 0, Math.Max(0, top), right >= 0 ? right : 0, 0);
            g.Children.Add(t);
        }

        /// <summary>
        /// Only what CuttingBoard can really turn on or off, each the same setting as on the feature's own page; a click
        /// on the name opens that page. The line under it follows the setting.
        /// </summary>
        private static Border FeaturesCard()
        {
            var g = new Grid();
            Ui.CardHead(g, "Features");

            string start = Settings.NumberPadTurnOnNow switch
            {
                "Hold in the corner" => "Hold the corner to start",
                "Hold anywhere" => "Hold anywhere to start",
                "Two-finger press" => "Two-finger press to start",
                _ => "Start it from the tray",
            };
            string action = Settings.Get(Settings.FirmPressAction, Settings.FirmPressDefault);
            if (action == "Custom shortcut" && Settings.Get(Settings.FirmPressShortcut, "") is { Length: > 0 } keys)
                action = keys;
            bool loops = WindowsGestures.FourFingerSwitchesDesktops();

            Feature(0, "Number pad", "calculator", start, "numpad", OnOff(Settings.NumberPadOn));
            Settings.UpgradeFirmPress();
            Feature(1, "Firm press", "circle-dot", action == Settings.FirmPressNothing ? "Press harder to start a gesture" : $"Press harder: {action}", "gestures-yours", OnOff(Settings.FirmPressOn));
            var loop = OnOff(Settings.LoopDesktops);
            if (!loops)   // as on the Gestures page
            {
                loop.Opacity = 0.4;
                loop.IsHitTestVisible = false;
            }
            Feature(2, "Loop desktops", "repeat", loops ? "Last one goes to the first" : "Off: Windows' swipe differs", "gestures-windows", loop,
                loops ? null : "Needs 4-finger left / right set to Switch desktops in Windows");
            int zones = Settings.HasZones ? Settings.Zones.Count(z => z.Trigger != "Slide" && z.Profile.Length == 0) : 0;
            Feature(3, "Zones", "layout-grid", zones == 0 ? "None set yet" : zones == 1 ? "1 zone runs its action" : $"{zones} zones run their actions", "zones", OnOff(Settings.ZonesOn));
            return Ui.Card(g);

            static Grid OnOff(string key, bool first = false) =>
                Ui.Switch(Settings.GetBool(key, first), v => { Settings.SetBool(key, v); SettingsPage.TellAgent(); });

            void Feature(int i, string label, string icon, string desc, string page, FrameworkElement control, string? tip = null)
            {
                var row = Ui.SettingRow(i, true, label, icon, control, desc);
                var open = new Pressable($"Open {label}") { Hover = "selection", Margin = new Thickness(8, 5, 4, 4), CornerRadius = new CornerRadius(7) };
                if (control is not Grid)   // no switch: the arrow opens the page too
                {
                    Grid.SetColumnSpan(open, 2);
                    open.Margin = new Thickness(8, 5, 8, 4);
                    control.IsHitTestVisible = false;
                }
                open.Pressed += () => Go?.Invoke(page);
                ToolTipService.SetToolTip(open, tip ?? $"{desc}. Click to open {(page.StartsWith("gestures") ? "Gestures" : label)}");
                row.Children.Insert(1, open);   // over the divider, under the words
                foreach (var child in row.Children)
                    if (child is TextBlock or FontIcon)
                        child.IsHitTestVisible = false;
                g.Children.Add(row);
            }
        }

        public override void Leave()
        {
            TouchpadGestures.Claim(false);
            _tableTimer?.Stop();
            if (_running)
                _live.Shutdown();
            _running = false;
        }

        internal void ShowDevice(BatteryReading r)
        {
            Subtitle = DeviceStatus.Connected(r)
                ? $"Magic Trackpad 2, connected over {DeviceStatus.ConnectionName(r)}"
                : "Magic Trackpad 2, not connected";
        }
    }
}
