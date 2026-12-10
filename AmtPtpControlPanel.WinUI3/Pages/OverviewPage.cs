using CuttingBoard.Agent;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.UI;

namespace AmtPtpControlPanel.WinUI3.Pages
{
    /// <summary>
    /// Overview (Vellum screen "Overview", 1000 × 680): the live preview card on the left (572 wide at that size), and a
    /// 300 wide column with Device (252 high) and Features under it, 16 apart.
    /// </summary>
    public sealed class OverviewPage : PageBase
    {
        // The feature switches of the Vellum Overview; each comes alive in the phase that builds it, off until then.
        private static readonly (string Label, string? Icon, string Phase)[] Features =
        {
            ("Gestures", "hand", "Phase 5"),
            ("Zones", "layout-grid", "Phase 5"),
            ("Number pad", "calculator", "Phase 4"),
            ("Pressure actions", null, "Phase 4"),
        };

        // The two pad colours of the live view (TrackpadLiveView's gradients, middle), to check the finger colour against.
        private static readonly Color WhitePad = Color.FromArgb(255, 0xF4, 0xF4, 0xF6);
        private static readonly Color BlackPad = Color.FromArgb(255, 0x2B, 0x2B, 0x2E);

        private readonly TrackpadLiveView _live = new() { ShowHint = false };
        private readonly TextBlock _conn = Ui.Text("–"), _driver = Ui.Text("–"), _fingers = Ui.Text("0");
        private readonly FontIcon _connIcon = Lucide.Icon("bluetooth", 16, "dim");
        private bool _running;

        public OverviewPage(Action<string> navigate) : base("Overview", "Magic Trackpad 2")
        {
            Body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            Body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) });
            Body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(300) });

            Body.Children.Add(LiveCard(navigate));

            var right = new Grid();
            right.RowDefinitions.Add(new RowDefinition { Height = new GridLength(252) });
            right.RowDefinitions.Add(new RowDefinition { Height = new GridLength(16) });
            right.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            right.Children.Add(DeviceCard());
            var features = FeaturesCard();
            Grid.SetRow(features, 2);
            right.Children.Add(features);
            Grid.SetColumn(right, 2);
            Body.Children.Add(right);

            _live.Frame += f => _fingers.Text = f.Contacts.Count(c => c.Tip && !c.IsPalm).ToString();
            SetPadColour(LiveViewSettings.DarkPad, save: false);
            Loaded += (_, _) =>
            {
                if (!_running && ShellWindow.Hwnd != IntPtr.Zero)
                {
                    _live.Start(ShellWindow.Hwnd);
                    _running = true;
                }
                ShowDevice(DeviceStatus.Current);
            };
        }

        private Border LiveCard(Action<string> navigate)
        {
            var g = new Grid();
            Ui.CardHead(g, "Live", "Touch the trackpad");

            // Top right, 20 in and 18 down: the pad colour (to match the user's trackpad), then Open live view.
            var controls = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right,
                                            VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 18, 20, 0) };
            controls.Children.Add(Ui.Segmented(new[] { "White", "Black" }, LiveViewSettings.DarkPad ? 1 : 0, i => SetPadColour(i == 1)));
            var open = Ui.Button("Open live view");
            open.Click += (_, _) => navigate("live");
            controls.Children.Add(open);
            g.Children.Add(controls);

            // The pad: 115 from the card's top, centred; the view adds a 16 px soft shadow around it.
            _live.Margin = new Thickness(4, 115 - 16, 4, 47 - 16);
            _live.VerticalAlignment = VerticalAlignment.Center;
            g.Children.Add(_live);
            return Ui.Card(g);
        }

        private Border DeviceCard()
        {
            var g = new Grid();
            Ui.CardHead(g, "Device");
            g.Children.Add(ValueRow(Lucide.Icon("touchpad", 16, "dim"), "Model", Ui.Text("Magic Trackpad 2"), 60));
            g.Children.Add(ValueRow(_connIcon, "Connection", _conn, 108));
            g.Children.Add(ValueRow(Lucide.Icon("cpu", 16, "dim"), "Driver", _driver, 156));
            g.Children.Add(ValueRow(Lucide.Icon("pointer", 16, "dim"), "Fingers now", _fingers, 204));
            return Ui.Card(g);
        }

        /// <summary>Vellum value_row: 28 high, 20 in from both sides; icon, the dim label at 28, the value on the right.</summary>
        private static Grid ValueRow(FontIcon icon, string label, TextBlock value, double top)
        {
            var row = new Grid { Height = 28, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(20, top, 20, 0) };
            icon.HorizontalAlignment = HorizontalAlignment.Left;
            row.Children.Add(icon);
            var l = Ui.Text(label, 13, "dim");
            l.Margin = new Thickness(28, 0, 0, 0);
            row.Children.Add(l);
            value.HorizontalAlignment = HorizontalAlignment.Right;
            row.Children.Add(value);
            return row;
        }

        private static Border FeaturesCard()
        {
            var g = new Grid();
            Ui.CardHead(g, "Features");
            for (int i = 0; i < Features.Length; i++)
            {
                var (label, icon, phase) = Features[i];
                // Vellum settings_card rows: 56 high from y 48, a divider on top from x 20, icon 18 at 20, label 14 at 52.
                var row = new Grid { Height = 56, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 48 + i * 56, 0, 0) };
                row.Children.Add(Ui.Divider(new Thickness(20, 0, 0, 0)));
                double x = 20;
                if (icon is not null)
                {
                    var ic = Lucide.Icon(icon, 18, "dim");
                    ic.HorizontalAlignment = HorizontalAlignment.Left;
                    ic.Margin = new Thickness(20, 0, 0, 0);
                    row.Children.Add(ic);
                    x = 52;
                }
                var t = Ui.Text(label, 14);
                t.Margin = new Thickness(x, 0, 0, 0);
                row.Children.Add(t);
                var toggle = Ui.Toggle(false);
                toggle.HorizontalAlignment = HorizontalAlignment.Right;
                toggle.Margin = new Thickness(0, 0, 20, 0);
                ToolTipService.SetToolTip(toggle, $"Comes with {phase}");
                row.Children.Add(toggle);
                g.Children.Add(row);
            }
            return Ui.Card(g);
        }

        /// <summary>
        /// White or black pad, like the user's trackpad; kept for the next start. Fingers take the theme's accent, or
        /// the theme's text / paper colour when the accent wouldn't show on that pad; palms the dim colour.
        /// </summary>
        private void SetPadColour(bool dark, bool save = true)
        {
            if (save)
                LiveViewSettings.DarkPad = dark;
            _live.DarkPad = dark;
            Color pad = dark ? BlackPad : WhitePad;
            Color fallback = Themes.Contrast(Themes.Color("text"), pad) >= 3 ? Themes.Color("text") : Themes.Color("paper");
            _live.SetTouchColors(Themes.Readable(Themes.Color("accent"), pad, fallback), Themes.Color("dim"));
        }

        public override void Leave()
        {
            if (_running)
                _live.Shutdown();
            _running = false;
        }

        internal void ShowDevice(BatteryReading r)
        {
            bool connected = DeviceStatus.Connected(r);
            string conn = DeviceStatus.ConnectionName(r);
            Subtitle = connected ? $"Magic Trackpad 2 · connected over {conn}" : "Magic Trackpad 2 · not connected";
            _conn.Text = conn;
            _connIcon.Glyph = Lucide.Glyph(conn == "USB" ? "usb" : "bluetooth");
            _driver.Text = r.Problem switch
            {
                BatteryProblem.NotFound => "Not found",
                BatteryProblem.NoAccess => "Installed · access off",
                _ => "Installed",
            };
        }
    }
}
