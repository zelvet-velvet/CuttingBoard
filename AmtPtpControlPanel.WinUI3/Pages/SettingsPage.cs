using CuttingBoard.Agent;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Imaging;

namespace AmtPtpControlPanel.WinUI3.Pages
{
    /// <summary>
    /// Settings (Vellum Settings): startup and the tray icon, the theme, driver access and the kitchen scale's
    /// calibration. The theme and the tray icon style take effect at once.
    /// </summary>
    public sealed class SettingsPage : PageBase
    {
        private static readonly (string Key, string Name)[] ThemeNames =
            { ("ink", "Ink"), ("graphite", "Graphite"), ("maple", "Maple"), ("aluminium", "Aluminium"), ("paper", "Paper") };   // dark to light

        public static Action? Rethemed;

        public SettingsPage() : base("Settings", "CuttingBoard itself")
        {
            var page = Ui.Rows(Ui.SettingsCardHeight(true, 3), 16, 52 + 74 + 30 + 20, 16, Ui.SettingsCardHeight(false, 2), 16, Ui.SettingsCardHeight(true, 1));
            page.Children.Add(Ui.SettingsCard("Startup and tray",
                ("Start with Windows", null, "power", StartupSwitch()),
                ("Tray icon", "How the trackpad's battery shows in the taskbar", "panel-bottom", TrayPicker()),
                ("Low battery alert", null, "battery-warning", Ui.Dropdown(Settings.Get(Settings.LowBatteryAlert, "At 20%"), 140,
                    new[] { "Off", "At 10%", "At 20%", "At 30%" }, v => { Settings.Set(Settings.LowBatteryAlert, v); TellAgent(); }))));
            page.Children.Add(Ui.At(ThemeCard(), 2));

            // Driver access: the driver's AllowNonAdminAccess; not allowed yet, a button sets it (one admin prompt)
            FrameworkElement access = Ui.Status("Allowed", "circle-check", "good");
            if (!DriverSettings.AccessAllowed)
            {
                var allow = Ui.Button("Allow", icon: "shield");
                allow.Click += async (_, _) =>
                {
                    allow.IsEnabled = false;
                    string? error = await DriverSettings.AllowAccess();
                    if (error is null)
                        Go?.Invoke("app");
                    else
                    {
                        ToolTipService.SetToolTip(allow, error);
                        allow.IsEnabled = true;
                    }
                };
                access = allow;
            }
            var scale = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12 };
            scale.Children.Add(Ui.Text("2.0 g per unit", 13, font: "CbMonoFont"));
            var calibrate = Ui.Button("Calibrate", width: 96);
            ToolTipService.SetToolTip(calibrate, "Comes with the kitchen scale (Phase 4)");
            scale.Children.Add(calibrate);
            page.Children.Add(Ui.At(Ui.SettingsCard(null,
                ("Driver access", "Battery over USB and haptic taps without admin", "shield",
                 access),
                ("Kitchen scale", "Put a known weight on with a finger resting", "weight", scale)), 4));
            // the Tap back panel's built-in patterns (Double, Rising, Heartbeat) shown or not; Single always is
            page.Children.Add(Ui.At(Ui.SettingsCard("Tap back",
                ("Built-in patterns", "Double, Rising and Heartbeat on the Tap back panel, beside your own", "vibrate",
                 Ui.Switch(Settings.GetBool(Settings.GesturesTapBackBuiltIns, true), on => Settings.SetBool(Settings.GesturesTapBackBuiltIns, on)))), 6));
            // taller than the window now: the page scrolls
            Body.Children.Add(new ScrollViewer { Content = page, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(0, 0, 12, 0), Margin = new Thickness(0, 0, -12, 0) });
        }

        /// <summary>
        /// The tray icon styles as a segmented control of icons: a paper frame 36 high, 44 per style, the chosen one on
        /// the accent pill. Each icon is the agent's own drawing at 45 %; a pick is saved and the tray icon follows.
        /// </summary>
        private static Border TrayPicker()
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            var buttons = new List<Pressable>();
            void Show()
            {
                char current = TrayIconStyle.Current;
                for (int i = 0; i < buttons.Count; i++)
                {
                    char id = TrayIconStyle.All[i].Id;
                    bool on = id == current;
                    buttons[i].Fill = on ? "accent" : null;
                    buttons[i].Hover = on ? null : "selection";
                    // light glyphs on a dark background, as the taskbar draws them
                    bool darkUnder = on ? Themes.Luminance(Themes.Color("accent")) < 0.5 : Themes.IsDark;
                    buttons[i].Child = Icon(id, !darkUnder);
                }
            }
            foreach (var (id, name) in TrayIconStyle.All)
            {
                var b = new Pressable(name) { Width = 44, Height = 32, CornerRadius = new CornerRadius(6) };
                ToolTipService.SetToolTip(b, name);
                b.Pressed += () =>
                {
                    TrayIconStyle.Current = id;
                    Show();
                    TellAgent();
                };
                buttons.Add(b);
                row.Children.Add(b);
            }
            Show();
            return new Border
            {
                Height = 36, Padding = new Thickness(1), CornerRadius = new CornerRadius(8), Background = Ui.B("paper"),
                BorderBrush = Ui.B("edge"), BorderThickness = new Thickness(1), Child = row,
            };
        }

        /// <summary>
        /// Start with Windows: the agent's entry in the user's Run key (the same switch as the tray menu's). Turning it
        /// on also starts the agent when it isn't running. Off and dimmed when the agent isn't next to the app.
        /// </summary>
        private static FrameworkElement StartupSwitch()
        {
            if (!Startup.AgentPresent)
            {
                var off = Ui.Switch(false, _ => { });
                off.IsHitTestVisible = false;
                off.Opacity = 0.4;
                ToolTipService.SetToolTip(off, $"{Startup.AgentExe} isn't next to the app");
                return off;
            }
            return Ui.Switch(Startup.IsOn, on =>
            {
                Startup.Set(on);
                if (on && FindWindowW("CuttingBoard.Agent", null) == IntPtr.Zero)
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Startup.AgentPath) { UseShellExecute = true });
            });
        }

        [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        private static extern IntPtr FindWindowW(string cls, string? title);

        /// <summary>
        /// Tells the agent a setting it uses changed, so it takes it at once: the tray icon, the firm press (the agent's window class
        /// and message: CuttingBoard.Agent Program.cs, WindowClass and SettingsChangedMessage). No agent running: nothing.
        /// </summary>
        internal static void TellAgent()
        {
            IntPtr agent = FindWindowW("CuttingBoard.Agent", null);
            uint msg = Native.RegisterWindowMessage("CuttingBoard.SettingsChanged");
            if (agent != IntPtr.Zero && msg != 0)
                Native.PostMessage(agent, msg, IntPtr.Zero, IntPtr.Zero);
        }

        private static Image Icon(char style, bool lightTaskbar)
        {
            const int px = 48;
            var bmp = new WriteableBitmap(px, px);
            byte[] bgra = TrayIconStyle.Render(style, 45, lightTaskbar, px).ToBgra();
            using (var stream = System.Runtime.InteropServices.WindowsRuntime.WindowsRuntimeBufferExtensions.AsStream(bmp.PixelBuffer))
                stream.Write(bgra, 0, bgra.Length);
            bmp.Invalidate();
            return new Image { Source = bmp, Width = 24, Height = 24 };
        }

        /// <summary>
        /// Five tiles, each a small window in its theme's colours (paper, a card with two lines and the accent, the
        /// sidebar's selection), 74 high, sharing the width 16 apart; the name under it. A click applies and saves it.
        /// </summary>
        private static Border ThemeCard()
        {
            var g = new Grid();
            Ui.CardHead(g, "Theme");
            var tiles = Ui.Columns(null, 16, null, 16, null, 16, null, 16, null);
            tiles.Margin = new Thickness(20, 52, 20, 0);
            tiles.Height = 74 + 30;
            tiles.VerticalAlignment = VerticalAlignment.Top;
            for (int i = 0; i < ThemeNames.Length; i++)
            {
                var (key, name) = ThemeNames[i];
                bool sel = key == Themes.Current;
                var mini = new Grid();
                mini.Children.Add(new Border { Margin = new Thickness(10, 10, 34, 10), CornerRadius = new CornerRadius(5), Background = Themes.Brush(key, "tile"), BorderBrush = Themes.Brush(key, "line"), BorderThickness = new Thickness(1) });
                mini.Children.Add(Bar(60, 6, 3, 18, 20, Themes.Brush(key, "text")));
                mini.Children.Add(Bar(40, 5, 2.5, 18, 32, Themes.Brush(key, "dim")));
                // on the card's bottom, 6 px above its edge (Vellum: bottom gravity, 16 up)
                var pill = Bar(22, 12, 6, 18, 0, Themes.Brush(key, "accent"));
                pill.VerticalAlignment = VerticalAlignment.Bottom;
                pill.Margin = new Thickness(18, 0, 0, 16);
                mini.Children.Add(pill);
                mini.Children.Add(new Border { Width = 20, Margin = new Thickness(0, 10, 10, 10), HorizontalAlignment = HorizontalAlignment.Right, CornerRadius = new CornerRadius(4), Background = Themes.Brush(key, "selection") });
                var tile = new Button
                {
                    Content = mini, Height = 74, Padding = new Thickness(0), CornerRadius = new CornerRadius(8),
                    HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Top,
                    HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Stretch,
                    BorderThickness = new Thickness(1),   // the same on every tile: the pick is a ring around it
                };
                tile.Background = Themes.Brush(key, "paper");
                tile.Resources["ButtonBackground"] = tile.Background;
                tile.Resources["ButtonBackgroundPointerOver"] = tile.Background;
                tile.Resources["ButtonBackgroundPressed"] = tile.Background;
                tile.BorderBrush = Ui.B("line");
                tile.Resources["ButtonBorderBrush"] = tile.BorderBrush;
                tile.Resources["ButtonBorderBrushPointerOver"] = Ui.B("edge");
                tile.Resources["ButtonBorderBrushPressed"] = tile.BorderBrush;
                Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(tile, $"{name} theme");
                tile.Click += (_, _) =>
                {
                    Themes.Saved = key;
                    Themes.Apply(key);
                    Rethemed?.Invoke();
                };
                var label = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Bottom, Height = 20 };
                label.Children.Add(Lucide.Icon(sel ? "circle-check" : "circle", 16, sel ? "accent" : "dim"));
                label.Children.Add(Ui.Text(name, 13, semibold: sel));
                var cell = new Grid();
                if (sel)   // the pick: a 2 px accent ring 4 px outside the tile (as Windows' theme picker), nothing inside moves
                    cell.Children.Add(new Border
                    {
                        Height = 74 + 8, Margin = new Thickness(-4, -4, -4, 0), VerticalAlignment = VerticalAlignment.Top,
                        CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(2), BorderBrush = Ui.B("accent"),
                    });
                cell.Children.Add(tile);
                cell.Children.Add(label);
                tiles.Children.Add(Ui.At(cell, 0, i * 2));
            }
            g.Children.Add(tiles);
            return Ui.Card(g);
        }

        private static Border Bar(double w, double h, double r, double x, double y, Microsoft.UI.Xaml.Media.Brush fill) => new()
        {
            Width = w, Height = h, CornerRadius = new CornerRadius(r), Background = fill,
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(x, y, 0, 0),
        };
    }
}
