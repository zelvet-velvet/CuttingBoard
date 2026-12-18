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
            new("gestures", "Gestures", "hand", "Taps, swipes, presses and shapes"),
            new("zones", "Zones", "layout-grid", "Give parts of the surface their own action"),
            new("numpad", "Number pad", "calculator", "Type numbers on the trackpad"),
            new("tapback", "Tap back", "vibrate", "What you feel, and when"),
        };
        private static readonly NavItem Settings = new("app", "Settings", "settings", "CuttingBoard itself");

        private readonly Dictionary<string, (Button Button, FontIcon Icon, TextBlock Label, Border Bar)> _entries = new();
        private readonly FontIcon _connIcon = Lucide.Icon("bluetooth", 18, "text");
        private readonly Ellipse _connDot = new() { Width = 8, Height = 8, StrokeThickness = 1.5 };
        private readonly TextBlock _connTitle = Ui.Text("Connected"), _connNote = Ui.Text("", 11, "dim");
        private readonly Border _batFill = new() { HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center };
        private readonly Border _batBody = new() { HorizontalAlignment = HorizontalAlignment.Left };
        private readonly Border _batCap = new() { HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        private readonly Grid _batGauge = new() { VerticalAlignment = VerticalAlignment.Top, HorizontalAlignment = HorizontalAlignment.Center };
        private readonly TextBlock _batText = Ui.Text("–", 11, semibold: true);   // the UI font: mono's wide "1" looked like a gap
        private int _batLevel = -1;
        private readonly TextBlock _batTitle = Ui.Text("Battery"), _batNote = Ui.Text("", 11, "dim");
        private readonly List<UIElement> _openOnly = new();
        private readonly List<(FrameworkElement Target, string Text)> _hints = new();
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
            HearAgent();

            ExtendsContentIntoTitleBar = true;
            SetTitleBar(TitleBar);
            PaintTitleBar();
            BuildRail();
            if (Content is FrameworkElement root)
                Corners.Attach(root);   // rounded frames drawn joined at their corners

            PageBase.Go = Navigate;
            SettingsPage.Rethemed = () =>
            {
                // the brushes have their new colours; the title bar's buttons and the page are drawn again
                PaintTitleBar();
                Navigate(_current, force: true);
                ShowDevice();
            };

            DeviceStatus.Changed += ShowDevice;
            DeviceStatus.Start(DispatcherQueue);
            Closed += (_, _) =>
            {
                DeviceStatus.Changed -= ShowDevice;
                DeviceStatus.Stop();
                if (_agentHook is not null)
                    RemoveWindowSubclass(Hwnd, _agentHook, AgentHookId);
                _page?.Leave();
            };

            Navigate("home");
            // for testing: --page <key> [--after <ms>] opens that page, later if asked, as pressing its icon would
            string[] args = Environment.GetCommandLineArgs();
            int at = Array.IndexOf(args, "--page");
            // (and gestures-yours, the page on its Your gestures tab); --tap-editor then opens the gesture taps' editor
            if (at > 0 && at + 1 < args.Length && (Array.Exists(Pages, p => p.Key == args[at + 1]) || args[at + 1] == Settings.Key || args[at + 1] == "gestures-yours"))
            {
                string key = args[at + 1];
                int after = Array.IndexOf(args, "--after") is int w && w > 0 && w + 1 < args.Length && int.TryParse(args[w + 1], out int ms) ? ms : 0;
                bool editor = Array.IndexOf(args, "--tap-editor") > 0;
                var queue = DispatcherQueue;
                _ = System.Threading.Tasks.Task.Delay(Math.Max(1, after)).ContinueWith(_ => queue.TryEnqueue(() => Navigate(key)));
                if (editor)
                    _ = System.Threading.Tasks.Task.Delay(Math.Max(1, after) + 1500).ContinueWith(_ => queue.TryEnqueue(() =>
                    {
                        if (Content is FrameworkElement root)
                            AmtPtpControlPanel.WinUI3.Pages.TapBackPanel.ShowMoments(root, TapBackPanel.GestureMoments);
                    }));
            }
            DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, AmtPtpControlPanel.WinUI3.Pages.AppList.Preload);
            ShowDevice();
        }

        private void PaintTitleBar()
        {
            TitleIconEdge.Visibility = Themes.Contrast(Themes.Color("paper"), Windows.UI.Color.FromArgb(255, 0xED, 0xB5, 0x7C)) < 1.25
                ? Visibility.Visible : Visibility.Collapsed;   // the icon's board is this colour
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
            _batBody.BorderBrush = Ui.B("dim");
            _batCap.Background = Ui.B("dim");
            _batGauge.Children.Add(_batBody);
            _batGauge.Children.Add(_batCap);
            _batGauge.Children.Add(_batFill);
            batIcon.Children.Add(_batGauge);
            // sized in whole screen pixels for the monitor's scale, again when the window moves to another monitor
            Root.Loaded += (_, _) =>
            {
                SizeGauge();
                Root.XamlRoot.Changed += (_, _) => SizeGauge();
            };
            _batText.HorizontalAlignment = HorizontalAlignment.Center;
            _batText.VerticalAlignment = VerticalAlignment.Bottom;
            // 1 right of centre: the text's box has more room after the "%" than before the first digit, so centred
            // its ink sat 1 px left of the battery's (measured: battery ink 10-35, number 9-34 in the 44 slot)
            _batText.Margin = new Thickness(2, 0, 0, 6);
            batIcon.Children.Add(_batText);
            Slot(_batSlot, batIcon, _batTitle, _batNote, 6, bottom: 60, height: 44);

            var settings = Entry(Settings, top: 0);
            settings.VerticalAlignment = VerticalAlignment.Bottom;
            settings.Margin = new Thickness(10, 0, 0, 12);
            Rail.Children.Add(settings);
            SetOpen(false);
        }

        /// <summary>
        /// The battery gauge (Vellum battery(): body 22 × 12, 3 px corners, a 1.5 outline, the terminal 2 × 5, the fill
        /// 1 inside the outline as long as the charge), every size rounded to whole screen pixels at this monitor's scale
        /// so its edges are sharp (1.5 at 125 % would be 1.875 pixels, smeared over two). The outline is 1 pixel at
        /// 100 %, 2 at 125-150 %.
        /// </summary>
        private void SizeGauge()
        {
            double s = Root.XamlRoot?.RasterizationScale ?? 1;
            double Px(double dip) => Math.Max(1, Math.Round(dip * s)) / s;
            double stroke = Math.Max(1, Math.Round(1.5 * s - 0.01)) / s;
            double w = Px(22), h = Px(12), cap = Px(2), gap = Px(1);
            _batGauge.Width = w + Px(1) + cap;
            _batGauge.Height = h;
            _batGauge.Margin = new Thickness(0, Px(9), 0, 0);
            _batBody.Width = w;
            _batBody.BorderThickness = new Thickness(stroke);
            _batBody.CornerRadius = new CornerRadius(Px(3));
            _batCap.Width = cap;
            _batCap.Height = Px(5);
            _batCap.CornerRadius = new CornerRadius(0, cap / 2, cap / 2, 0);
            double inset = stroke + gap, room = w - 2 * inset;
            _batFill.Margin = new Thickness(inset, 0, 0, 0);
            _batFill.Height = h - 2 * inset;
            _batFill.CornerRadius = new CornerRadius(Px(1.5));
            _batFill.Width = _batLevel <= 0 ? 0 : Math.Max(1 / s, Math.Round(room * s * _batLevel / 100.0) / s);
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
            _hints.Add((button, item.Label));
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

        /// <summary>Shows a page by its key; the Gestures page opens on Swipes, its Your gestures tab has a key of its own ("gestures-yours").</summary>
        private void Navigate(string key) => Navigate(key, force: false);

        private void Navigate(string key, bool force)
        {
            string entry = key is "gestures-windows" or "gestures-yours" ? "gestures" : key;
            NavItem item = entry == Settings.Key ? Settings : Pages.First(p => p.Key == entry);
            _page?.Leave();
            _current = key;
            try
            {
                _page = Create(key, item);
            }
            catch (Exception ex)
            {
                // a page that fails to build says so (and the details go to the crash log) instead of leaving the old one
                System.IO.File.WriteAllText(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "CuttingBoard-crash.txt"), ex.ToString());
                _page = new PlaceholderPage(item.Label, $"This page could not be built: {ex.Message}");
            }
            PageHost.Child = _page;

            foreach (var (k, e) in _entries)
            {
                bool on = k == entry;
                Ui.Paint(e.Button, on ? "selection" : null, null);
                e.Icon.Foreground = Ui.B(on ? "text" : "dim");
                e.Label.Foreground = Ui.B(on ? "text" : "dim");
                e.Label.FontWeight = on ? Microsoft.UI.Text.FontWeights.SemiBold : Microsoft.UI.Text.FontWeights.Normal;
                e.Bar.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
            }
        }

        private static PageBase Create(string key, NavItem item) => key switch
        {
            "home" => new OverviewPage(),
            "click" => new ClickPage(),
            "touch" => new PointerPage(),
            "gestures" => new GesturesPage(),   // Swipes first (user 2026-12-15)
            "gestures-yours" => new GesturesPage(windows: false),
            "gestures-windows" => new GesturesPage(windows: true),
            "zones" => new ZonesPage(),
            "numpad" => new NumberPadPage(),
            "tapback" => new TapBackPage(),
            "app" => new SettingsPage(),
            _ => new PlaceholderPage(item.Label, item.Subtitle),
        };

        private void SetOpen(bool open)
        {
            _open = open;
            double w = open ? RailOpen : RailClosed;
            Rail.Width = w;
            PageHost.Margin = new Thickness(0, 0, w, 0);   // the page narrows with the sidebar
            foreach (UIElement e in _openOnly)
                e.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
            // closed, an entry's name is a hint beside it; open, the name is written there, so no hint
            foreach (var (target, text) in _hints)
                Hint(target, open ? null : text);
            foreach (FrameworkElement e in _wide)
                e.Width = e.Tag as string == "line" ? (open ? w - 16 : 48) : (open ? w - 20 : 44);
        }

        /// <summary>
        /// A sidebar hint: to the left of what it names, centred on it (the sidebar sits on the window's
        /// right edge, so above or below would cover the next entry). null: no hint.
        /// </summary>
        private static void Hint(FrameworkElement target, string? text)
        {
            if (text is null)
            {
                ToolTipService.SetToolTip(target, null);
                return;
            }
            ToolTipService.SetToolTip(target, new ToolTip
            {
                Content = text,
                Placement = Microsoft.UI.Xaml.Controls.Primitives.PlacementMode.Left,
                PlacementTarget = target,
            });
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
            Hint(_connSlot, connected ? $"Connected over {conn}" : "Not connected");

            if (r.Ok)
            {
                // Vellum bat_color / bat_text: green above 20 %, orange 10–20 %, red below 10 %; the number keeps
                // the text colour while the charge is fine.
                string key = r.Level > 20 ? "good" : r.Level >= 10 ? "warn" : "loud";
                _batLevel = r.Level;
                SizeGauge();
                _batFill.Background = Ui.B(key);
                _batText.Text = $"{r.Level}%";
                _batText.Foreground = Ui.B(r.Level > 20 ? "text" : key);
                _batNote.Text = "Updated just now";
            }
            else
            {
                _batLevel = -1;
                SizeGauge();
                _batText.Text = "–";
                _batText.Foreground = Ui.B("dim");
                _batNote.Text = r.Problem switch
                {
                    BatteryProblem.Pending => "Not reported yet",
                    BatteryProblem.NoAccess => "Needs driver access",
                    _ => "Unknown",
                };
            }
            Hint(_batSlot, r.Ok ? $"Battery {r.Level} %" : $"Battery: {_batNote.Text}");
            (_page as OverviewPage)?.ShowDevice(r);
        }

        // ------------------------------------------------------------------ the agent's flyout

        private delegate IntPtr SubclassProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam, UIntPtr id, UIntPtr data);
        private static readonly UIntPtr AgentHookId = (UIntPtr)0x43424147;   // "CBAG"
        private SubclassProc? _agentHook;   // kept: Windows calls it

        /// <summary>
        /// A feature switched in the tray flyout (CuttingBoard.Agent Program.cs, AgentChangedMessage): the page is drawn
        /// again, so its switches show it.
        /// </summary>
        private void HearAgent()
        {
            uint changed = Native.RegisterWindowMessage("CuttingBoard.AgentChanged");
            if (changed == 0)
                return;
            _agentHook = (h, msg, w, l, id, data) =>
            {
                if (msg == changed)
                    DispatcherQueue.TryEnqueue(() => Navigate(_current, force: true));
                return DefSubclassProc(h, msg, w, l);
            };
            if (!SetWindowSubclass(Hwnd, _agentHook, AgentHookId, UIntPtr.Zero))
                _agentHook = null;
        }

        [System.Runtime.InteropServices.DllImport("comctl32.dll")]
        private static extern bool SetWindowSubclass(IntPtr hWnd, SubclassProc proc, UIntPtr id, UIntPtr data);

        [System.Runtime.InteropServices.DllImport("comctl32.dll")]
        private static extern bool RemoveWindowSubclass(IntPtr hWnd, SubclassProc proc, UIntPtr id);

        [System.Runtime.InteropServices.DllImport("comctl32.dll")]
        private static extern IntPtr DefSubclassProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);
    }
}
