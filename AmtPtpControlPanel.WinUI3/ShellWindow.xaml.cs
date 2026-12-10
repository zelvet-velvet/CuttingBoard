using AmtPtpControlPanel.WinUI3.Pages;
using CuttingBoard.Agent;
using Microsoft.UI;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;

namespace AmtPtpControlPanel.WinUI3
{
    /// <summary>
    /// The app's window: title bar, the current page, the sidebar. The sidebar follows the Vellum screens
    /// (vault: Tools/screens/gen_screens.py, rail()): 64 wide closed, 200 open; entries 44 × 36 at x 10 from y 28,
    /// 44 apart; at the bottom the connection, the battery and Settings.
    /// </summary>
    public sealed partial class ShellWindow : Window
    {
        private const double RailClosed = 64, RailOpen = 200;

        private sealed record NavItem(string Key, string Label, string Icon, string Subtitle);

        private static readonly NavItem[] Pages =
        {
            new("home", "Overview", "layout-dashboard", ""),
            new("click", "Click", "mouse-pointer-click", "How the click feels"),
            new("touch", "Pointer", "move", "How fingers move the pointer"),
            new("gestures", "Gestures", "hand", "Multi-finger gestures and recorded ones"),
            new("zones", "Zones", "layout-grid", "Corners, edges and areas with their own action"),
            new("numpad", "Number pad", "calculator", "The surface as a numeric keypad"),
        };
        private static readonly NavItem Settings = new("app", "Settings", "settings", "Startup, tray icon, theme, driver access");

        private readonly Dictionary<string, (Button Button, FontIcon Icon, TextBlock Label, Border Bar)> _entries = new();
        private readonly FontIcon _connIcon = Lucide.Icon("bluetooth", 18, "text");
        private readonly Ellipse _connDot = new() { Width = 8, Height = 8, StrokeThickness = 1.5 };
        private readonly TextBlock _connTitle = Ui.Text("Connected"), _connNote = Ui.Text("", 11, "dim");
        private readonly Border _batFill = new() { Height = 7, CornerRadius = new CornerRadius(1.5), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(2.5, 0, 0, 0) };
        private readonly TextBlock _batText = Ui.Text("–", 11, semibold: true, font: "CbMonoFont");
        private readonly TextBlock _batTitle = Ui.Text("Battery"), _batNote = Ui.Text("", 11, "dim");
        private readonly List<UIElement> _openOnly = new();
        private readonly List<FrameworkElement> _wide = new();
        private readonly Grid _connSlot = new(), _batSlot = new();
        private PageBase? _page;
        private string _current = "";
        private bool _open;

        public static IntPtr Hwnd { get; private set; }

        /// <summary>
        /// Once shown, makes the window's inside exactly <paramref name="width"/> × <paramref name="height"/> (the
        /// Vellum frame, title bar included). Windows sizes a window's client area without the title bar even when the
        /// app draws its own there, so the first size is off by about the bar's height; this measures and corrects it.
        /// </summary>
        public void FitInside(double width, double height)
        {
            Root.Loaded += (_, _) =>
            {
                double scale = Root.XamlRoot.RasterizationScale;
                int dw = (int)Math.Round((width - Root.ActualWidth) * scale);
                int dh = (int)Math.Round((height - Root.ActualHeight) * scale);
                if (dw == 0 && dh == 0)
                    return;
                var size = AppWindow.Size;
                var pos = AppWindow.Position;
                AppWindow.MoveAndResize(new Windows.Graphics.RectInt32(pos.X - dw / 2, pos.Y - dh / 2, size.Width + dw, size.Height + dh));
            };
        }

        public ShellWindow()
        {
            InitializeComponent();
            Hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);

            ExtendsContentIntoTitleBar = true;
            SetTitleBar(TitleBar);
            TitleIcon.FontFamily = Lucide.Font;
            TitleIcon.Glyph = Lucide.Glyph("slice");
            TitleIcon.RenderTransform = new TranslateTransform { Y = Math.Round(14 / 18.0, 1) };   // as Lucide.Icon
            var tb = AppWindow.TitleBar;
            tb.ButtonBackgroundColor = Colors.Transparent;
            tb.ButtonInactiveBackgroundColor = Colors.Transparent;
            tb.ButtonForegroundColor = Themes.Color("dim");
            tb.ButtonInactiveForegroundColor = Themes.Color("dim");
            tb.ButtonHoverBackgroundColor = Themes.Color("selection");
            tb.ButtonHoverForegroundColor = Themes.Color("text");
            tb.ButtonPressedBackgroundColor = Themes.Color("selection");
            tb.ButtonPressedForegroundColor = Themes.Color("text");
            tb.PreferredHeightOption = TitleBarHeightOption.Standard;

            BuildRail();

            DeviceStatus.Changed += ShowDevice;
            DeviceStatus.Start(DispatcherQueue);
            Closed += (_, _) =>
            {
                DeviceStatus.Changed -= ShowDevice;
                DeviceStatus.Stop();
                _page?.Leave();
            };

            Navigate("home");
            ShowDevice();
        }

        private void BuildRail()
        {
            // Top: a short line 12 down, then the pages.
            Rail.Children.Add(Line(top: 12));
            for (int i = 0; i < Pages.Length; i++)
                Rail.Children.Add(Entry(Pages[i], top: 28 + i * 44));

            // Bottom (from the rail's bottom edge): a line 163 up, the connection (40 high) 112 up, the battery
            // (44 high) 60 up, Settings 12 up.
            Rail.Children.Add(Line(bottom: 163));

            var connIcon = new Grid { Width = 44, Height = 40, HorizontalAlignment = HorizontalAlignment.Left };
            _connIcon.HorizontalAlignment = HorizontalAlignment.Center;
            connIcon.Children.Add(_connIcon);
            _connDot.Stroke = Ui.B("paper");
            _connDot.HorizontalAlignment = HorizontalAlignment.Center;
            _connDot.VerticalAlignment = VerticalAlignment.Center;
            _connDot.Margin = new Thickness(18, 0, 0, 16);   // centre 9 right, 8 up of the icon's centre
            connIcon.Children.Add(_connDot);
            Slot(_connSlot, connIcon, _connTitle, _connNote, 3, bottom: 112, height: 40);

            var batIcon = new Grid { Width = 44, Height = 44, HorizontalAlignment = HorizontalAlignment.Left };
            var gauge = new Grid { Width = 25, Height = 12, VerticalAlignment = VerticalAlignment.Top, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 9, 0, 0) };
            gauge.Children.Add(new Border { Width = 22, HorizontalAlignment = HorizontalAlignment.Left, CornerRadius = new CornerRadius(3), BorderBrush = Ui.B("dim"), BorderThickness = new Thickness(1.5) });
            gauge.Children.Add(new Border { Width = 2, Height = 5, HorizontalAlignment = HorizontalAlignment.Right, CornerRadius = new CornerRadius(1), Background = Ui.B("dim") });
            gauge.Children.Add(_batFill);
            batIcon.Children.Add(gauge);
            _batText.HorizontalAlignment = HorizontalAlignment.Center;
            _batText.VerticalAlignment = VerticalAlignment.Bottom;
            _batText.Margin = new Thickness(0, 0, 0, 6);
            batIcon.Children.Add(_batText);
            Slot(_batSlot, batIcon, _batTitle, _batNote, 6, bottom: 60, height: 44);

            var settings = Entry(Settings, top: 0);
            settings.VerticalAlignment = VerticalAlignment.Bottom;
            settings.Margin = new Thickness(10, 0, 0, 12);
            Rail.Children.Add(settings);
            SetOpen(false);
        }

        /// <summary>A 1 px divider, 8 in from the rail's left edge: 48 long closed, the rail less 16 open.</summary>
        private Border Line(double top = double.NaN, double bottom = double.NaN)
        {
            var l = Ui.Divider(new Thickness(8, double.IsNaN(top) ? 0 : top - 1, 0, double.IsNaN(bottom) ? 0 : bottom));
            l.HorizontalAlignment = HorizontalAlignment.Left;
            if (!double.IsNaN(bottom))
                l.VerticalAlignment = VerticalAlignment.Bottom;
            l.Tag = "line";
            _wide.Add(l);
            return l;
        }

        /// <summary>A bottom slot: its 44 wide icon never moves; open, a title and a dim note appear at x 53.</summary>
        private void Slot(Grid slot, Grid icon, TextBlock title, TextBlock note, double inset, double bottom, double height)
        {
            slot.Height = height;
            slot.VerticalAlignment = VerticalAlignment.Bottom;
            slot.HorizontalAlignment = HorizontalAlignment.Left;
            slot.Margin = new Thickness(10, 0, 0, bottom);
            slot.Background = new SolidColorBrush(Colors.Transparent);
            slot.Children.Add(icon);
            title.VerticalAlignment = VerticalAlignment.Top;
            title.Margin = new Thickness(53, inset, 0, 0);
            note.VerticalAlignment = VerticalAlignment.Bottom;
            note.Margin = new Thickness(53, 0, 0, inset);
            slot.Children.Add(title);
            slot.Children.Add(note);
            _openOnly.Add(title);
            _openOnly.Add(note);
            _wide.Add(slot);
            Rail.Children.Add(slot);
        }

        /// <summary>A page entry: 36 high at x 10, corners 7, icon 18. Open, the label (13) follows after 12.</summary>
        private Grid Entry(NavItem item, double top)
        {
            var icon = Lucide.Icon(item.Icon, 18, "dim");
            var label = Ui.Text(item.Label, 13, "dim");
            var content = new Grid { Height = 36 };
            var iconBox = new Grid { Width = 44, HorizontalAlignment = HorizontalAlignment.Left };
            iconBox.Children.Add(icon);
            content.Children.Add(iconBox);
            label.Margin = new Thickness(44 + 4, 0, 0, 0);
            content.Children.Add(label);
            _openOnly.Add(label);

            var button = new Button
            {
                Content = content,
                Height = 36,
                Padding = new Thickness(0),
                CornerRadius = new CornerRadius(7),
                BorderThickness = new Thickness(0),
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                HorizontalAlignment = HorizontalAlignment.Left,
            };
            ToolTipService.SetToolTip(button, item.Label);
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(button, item.Label);
            button.Click += (_, _) =>
            {
                // The current page's icon opens or closes the sidebar; another one opens its page.
                if (item.Key == _current)
                    SetOpen(!_open);
                else
                    Navigate(item.Key);
            };
            _wide.Add(button);

            // The current page's accent bar (Vellum rl-bar): 3 × 18, inside the highlight on its right edge, centred.
            var bar = new Border { Width = 3, Height = 18, CornerRadius = new CornerRadius(2), HorizontalAlignment = HorizontalAlignment.Right,
                                   VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false,
                                   Background = Ui.B("accent"), Visibility = Visibility.Collapsed };
            var host = new Grid { VerticalAlignment = VerticalAlignment.Top, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(10, top - 1, 0, 0) };
            host.Children.Add(button);
            host.Children.Add(bar);
            _entries[item.Key] = (button, icon, label, bar);
            return host;
        }

        private void Navigate(string key)
        {
            NavItem item = key == Settings.Key ? Settings : Pages.First(p => p.Key == key);
            _page?.Leave();
            _current = key;
            _page = key switch
            {
                "home" => new OverviewPage(),
                _ => new PlaceholderPage(item.Label, item.Subtitle),
            };
            PageHost.Child = _page;

            foreach (var (k, e) in _entries)
            {
                bool on = k == key;
                Ui.Paint(e.Button, on ? "selection" : null, null);
                e.Icon.Foreground = Ui.B(on ? "text" : "dim");
                e.Label.Foreground = Ui.B(on ? "text" : "dim");
                e.Label.FontWeight = on ? Microsoft.UI.Text.FontWeights.SemiBold : Microsoft.UI.Text.FontWeights.Normal;
                e.Bar.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
            }
        }

        private void SetOpen(bool open)
        {
            _open = open;
            double w = open ? RailOpen : RailClosed;
            Rail.Width = w;
            PageHost.Margin = new Thickness(0, 0, w, 0);   // the page narrows with the sidebar
            foreach (UIElement e in _openOnly)
                e.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
            foreach (FrameworkElement e in _wide)
                e.Width = e.Tag as string == "line" ? (open ? w - 16 : 48) : (open ? w - 20 : 44);
        }

        /// <summary>A click on the sidebar's empty space (not on an entry) opens or closes it.</summary>
        private void Rail_Tapped(object sender, TappedRoutedEventArgs e)
        {
            for (var d = e.OriginalSource as DependencyObject; d is not null; d = VisualTreeHelper.GetParent(d))
                if (d is Button)
                    return;
            SetOpen(!_open);
        }

        private void ShowDevice()
        {
            BatteryReading r = DeviceStatus.Current;
            bool connected = DeviceStatus.Connected(r);
            string conn = DeviceStatus.ConnectionName(r);
            _connIcon.Glyph = Lucide.Glyph(conn == "USB" ? "usb" : "bluetooth");
            _connIcon.Foreground = Ui.B(connected ? "text" : "dim");
            _connDot.Fill = Ui.B(connected ? "good" : "dim");
            _connTitle.Text = connected ? "Connected" : "Not connected";
            _connNote.Text = connected ? conn : "Turn the trackpad on";
            ToolTipService.SetToolTip(_connSlot, connected ? $"Connected · {conn}" : "Not connected");

            if (r.Ok)
            {
                // Vellum bat_color / bat_text: green above 20 %, orange 10–20 %, red below 10 %; the number keeps
                // the text colour while the charge is fine.
                string key = r.Level > 20 ? "good" : r.Level >= 10 ? "warn" : "loud";
                _batFill.Width = Math.Round(17 * r.Level / 100.0, 1);
                _batFill.Background = Ui.B(key);
                _batText.Text = $"{r.Level}%";
                _batText.Foreground = Ui.B(r.Level > 20 ? "text" : key);
                _batNote.Text = "Updated just now";
            }
            else
            {
                _batFill.Width = 0;
                _batText.Text = "–";
                _batText.Foreground = Ui.B("dim");
                _batNote.Text = r.Problem switch
                {
                    BatteryProblem.Pending => "Not reported yet",
                    BatteryProblem.NoAccess => "Needs driver access",
                    _ => "Unknown",
                };
            }
            ToolTipService.SetToolTip(_batSlot, r.Ok ? $"Battery {r.Level} %" : $"Battery: {_batNote.Text}");
            (_page as OverviewPage)?.ShowDevice(r);
        }
    }
}
