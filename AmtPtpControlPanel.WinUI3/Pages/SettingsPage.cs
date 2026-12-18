using CuttingBoard.Agent;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Imaging;

namespace AmtPtpControlPanel.WinUI3.Pages
{
    /// <summary>
    /// Settings (Vellum Settings, Settings · Features): two tabs, switched in the header, each one page with no scrolling.
    /// General: startup and the tray icon, the theme, driver access and the kitchen scale's calibration. Features: how the
    /// Number pad page draws a turned trackpad, and the Tap back panel's built-in patterns. The theme and the tray icon
    /// style take effect at once.
    /// </summary>
    public sealed class SettingsPage : PageBase
    {
        private static readonly (string Key, string Name)[] ThemeNames =
            { ("ink", "Ink"), ("night", "Night"), ("aluminium", "Aluminium"), ("tomato", "Tomato"), ("oak", "Oak") };   // dark to light

        public static Action? Rethemed;

        /// <summary>The tab shown, kept while the window is open (a new theme rebuilds the page).</summary>
        private static int s_tab;

        public SettingsPage() : base("Settings", "CuttingBoard itself")
        {
            // Theme first, then Startup and tray (user 2026-12-17)
            var page = Ui.Rows(52 + 74 + 30 + 20, 16, Ui.SettingsCardHeight(true, 3), 16, Ui.SettingsCardHeight(false, 2));
            page.Children.Add(ThemeCard());
            page.Children.Add(Ui.At(Ui.SettingsCard("Startup and tray",
                ("Start with Windows", null, "power", StartupSwitch()),
                ("Tray icon", "How the trackpad's battery shows in the taskbar", "panel-bottom", TrayPicker()),
                ("Low battery alert", null, "battery-warning", Ui.Dropdown(Settings.Get(Settings.LowBatteryAlert, "At 20%"), 140,
                    new[] { "Off", "At 10%", "At 20%", "At 30%" }, v => { Settings.Set(Settings.LowBatteryAlert, v); TellAgent(); }))), 2));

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
            page.Children.Add(Ui.At(Ui.SettingsCard(null,
                ("Driver access", "Battery over USB and haptic taps without admin", "shield",
                 access),
                // Kitchen scale calibration comes back with the Scales page; its row didn't fit the window as well.
                ("Scroll speed", "How far this app's lists move as you scroll", "chevrons-up-down",
                 Ui.Dropdown(Settings.Get(Settings.AppScrollSpeed, Ui.ScrollSpeedDefault), 140, Ui.ScrollSpeeds, Ui.SetScrollSpeed))), 4));
            var features = Ui.Rows(Ui.SettingsCardHeight(titled: false, 1), 16, null);
            features.Children.Add(GameCard());
            features.Children.Add(Ui.At(PreviewCard(), 2));
            void Show(int tab)
            {
                s_tab = tab;
                page.Visibility = tab == 0 ? Visibility.Visible : Visibility.Collapsed;
                features.Visibility = tab == 1 ? Visibility.Visible : Visibility.Collapsed;
            }
            HeaderRight.Children.Add(Ui.Segmented(new[] { "General", "Features" }, s_tab, Show));
            Body.Children.Add(page);
            Body.Children.Add(features);
            Show(s_tab);
        }

        /// <summary>
        /// The tray icon (Vellum Tray icon themes): its colour (Plain, Theme, Accent), then its shape, each a switch bar 36
        /// high. The icons are the agent's own drawing, in the colour picked (user 2026-12-18). A pick is saved and the tray icon follows.
        /// </summary>
        private static FrameworkElement TrayPicker()
        {
            var shapes = new List<(Pressable Button, char Id)>();
            var colours = new List<(Pressable Button, string Name)>();
            SwitchBar shapeBar = null!, colourBar = null!;
            void Show()
            {
                char shape = TrayIconStyle.Current;
                string colour = TrayIconStyle.Colour;
                foreach (var (b, id) in shapes)
                    b.Child = Icon(id, colour, 24);
                shapeBar.Pick(shapes.FindIndex(p => p.Id == shape));
                colourBar.Pick(colours.FindIndex(p => p.Name == colour));
                foreach (var (b, name) in colours)
                {
                    bool on = name == colour;
                    var words = Ui.Text(name, 12, on ? "text" : "dim", semibold: on);
                    words.VerticalAlignment = VerticalAlignment.Center;
                    b.Child = new StackPanel
                    {
                        Orientation = Orientation.Horizontal, Spacing = 6, HorizontalAlignment = HorizontalAlignment.Center,
                        Children = { Icon(shape, name, 16), words },
                    };
                }
            }
            Pressable Part(string name, string hint, double width, Action pick)
            {
                var b = new Pressable(name) { Width = width };
                ToolTipService.SetToolTip(b, hint);
                b.Pressed += () =>
                {
                    pick();
                    Show();
                    TellAgent();
                };
                return b;
            }
            foreach (string name in TrayIconStyle.Colours)
                colours.Add((Part(name, name switch
                {
                    "Theme" => "On your theme's card colour",
                    "Accent" => "On your theme's accent colour",
                    _ => "White, or black on a light taskbar",
                }, 80, () => TrayIconStyle.Colour = name), name));
            foreach (var (id, name) in TrayIconStyle.All)
                shapes.Add((Part(name, name, 38, () => TrayIconStyle.Current = id), id));
            colourBar = new SwitchBar(colours.Select(c => c.Button).ToArray(), 36);
            shapeBar = new SwitchBar(shapes.Select(c => c.Button).ToArray(), 36);
            Show();
            return new StackPanel
            {
                Orientation = Orientation.Horizontal, Spacing = 8,
                Children = { colourBar, shapeBar },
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
        internal static void TellAgent() => TellAgent("CuttingBoard.SettingsChanged", IntPtr.Zero);

        /// <summary>The agent's gestures and Loop desktops rest while this window is in front (zero: no longer).</summary>
        internal static void TellAgentPaused(IntPtr window) => TellAgent("CuttingBoard.GesturesPaused", window);

        /// <summary>A gesture is being recorded (this window) or no longer (zero): while it is in front the agent lets the
        /// trackpad move, click and scroll nothing, and runs no gesture.</summary>
        internal static void TellAgentRecording(IntPtr window) => TellAgent("CuttingBoard.Recording", window);

        private static void TellAgent(string message, IntPtr window)
        {
            IntPtr agent = FindWindowW("CuttingBoard.Agent", null);
            uint msg = Native.RegisterWindowMessage(message);
            if (agent != IntPtr.Zero && msg != 0)
                Native.PostMessage(agent, msg, window, IntPtr.Zero);
        }

        private static Image Icon(char style, string colour, double size)
        {
            const int px = 48;
            var bmp = new WriteableBitmap(px, px);
            byte[] bgra = TrayIconStyle.Render(style, colour, Themes.Current, style == 'W' ? 15 : 45, !Themes.IsDark, px).ToBgra(); // W at 15: its digits
            using (var stream = System.Runtime.InteropServices.WindowsRuntime.WindowsRuntimeBufferExtensions.AsStream(bmp.PixelBuffer))
                stream.Write(bgra, 0, bgra.Length);
            bmp.Invalidate();
            return new Image { Source = bmp, Width = size, Height = size, VerticalAlignment = VerticalAlignment.Center };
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
                tile.Resources.Remove("ButtonBorderBrushPointerOver");   // set by Paint: a key is added once
                tile.Resources["ButtonBorderBrushPointerOver"] = Ui.B("edge");
                tile.Resources["ButtonBorderBrushPressed"] = tile.BorderBrush;
                Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(tile, $"{name} theme");
                tile.Click += (_, _) =>
                {
                    Themes.Saved = key;
                    Themes.Apply(key);
                    TellAgent();   // the tray icon can be in the theme's colours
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

        /// <summary>Game profiles: off, the Zones page's profiles are for apps only (many people don't play on a trackpad).</summary>
        private static Border GameCard() => Ui.SettingsCard(null,
            ("Game profiles", "Play with the trackpad as your mouse: an app's profile on the Zones page can run as a game", "play",
                Ui.Switch(Settings.GetBool(Settings.GameProfiles, false), on =>
                {
                    Settings.SetBool(Settings.GameProfiles, on);
                    TellAgent();
                })));

        /// <summary>
        /// Number pad preview (Vellum ap-np): two pictures of a trackpad turned left, sharing the card's width 16 apart and
        /// its height: As you hold it (standing tall, its top edge the band on the left, the keys upright) and Always
        /// landscape (as it's made, the band on top, the keypad turned inside it). The corner key in accent. A click picks.
        /// </summary>
        private static Border PreviewCard()
        {
            var g = new Grid();
            Ui.CardHead(g, "Number pad preview", "How the Number pad page draws the trackpad when it's turned");
            var tiles = Ui.Columns(null, 16, null);
            tiles.Margin = new Thickness(20, 66, 20, 20);
            bool land = Settings.NumberPadPreviewLandscape;
            for (int i = 0; i < 2; i++)
            {
                string name = Settings.NumberPadPreviews[i];
                bool sel = (i == 1) == land;
                var cell = Ui.Rows(null, 8, 20);
                var tile = new Button
                {
                    Content = new Viewbox { Child = TurnedPad(i == 1), Margin = new Thickness(24), Stretch = Microsoft.UI.Xaml.Media.Stretch.Uniform },
                    Padding = new Thickness(0), CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1),
                    HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Stretch,
                    HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Stretch,
                };
                Ui.Paint(tile, "paper", "line");
                tile.Resources.Remove("ButtonBorderBrushPointerOver");   // set by Paint: a key is added once
                tile.Resources["ButtonBorderBrushPointerOver"] = Ui.B("edge");
                Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(tile, $"Number pad preview: {name}");
                tile.Click += (_, _) =>
                {
                    Settings.Set(Settings.NumberPadPreview, name);
                    Go?.Invoke("app");
                };
                if (sel)   // the pick: a 2 px accent ring 4 px outside the tile, as the theme tiles
                    cell.Children.Add(new Border
                    {
                        Margin = new Thickness(-4), CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(2), BorderBrush = Ui.B("accent"),
                    });
                cell.Children.Add(tile);
                var label = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
                label.Children.Add(Lucide.Icon(sel ? "circle-check" : "circle", 16, sel ? "accent" : "dim"));
                label.Children.Add(Ui.Text(name, 13, semibold: sel));
                cell.Children.Add(Ui.At(label, 2));
                tiles.Children.Add(Ui.At(cell, 0, i * 2));
            }
            g.Children.Add(tiles);
            return Ui.Card(g);
        }

        /// <summary>A trackpad turned left with the numpad's keys as plain shapes: standing tall, or wide with the keypad turned.</summary>
        private static Grid TurnedPad(bool landscape)
        {
            const double Long = 364, Short = 261;
            var pad = new Grid { Width = landscape ? Long : Short, Height = landscape ? Short : Long };
            pad.Children.Add(new Border { CornerRadius = new CornerRadius(10), Background = Ui.B("paper"), BorderBrush = Ui.B("edge"), BorderThickness = new Thickness(1) });
            pad.Children.Add(new Border
            {
                Background = Ui.B("text"),   // the top edge in white (the text colour), as on the Number pad preview (user 2026-12-13)
                Width = landscape ? double.NaN : 3, Height = landscape ? 3 : double.NaN,
                Margin = landscape ? new Thickness(18, 0, 18, 0) : new Thickness(0, 18, 0, 18),
                HorizontalAlignment = landscape ? HorizontalAlignment.Stretch : HorizontalAlignment.Left,
                VerticalAlignment = landscape ? VerticalAlignment.Top : VerticalAlignment.Stretch,
                CornerRadius = landscape ? new CornerRadius(0, 0, 2, 2) : new CornerRadius(0, 2, 2, 0),
            });
            var keys = new Grid { Padding = new Thickness(8), RowSpacing = 5, ColumnSpacing = 5 };
            for (int i = 0; i < (landscape ? 4 : 5); i++)
                keys.RowDefinitions.Add(new RowDefinition());
            for (int i = 0; i < (landscape ? 5 : 4); i++)
                keys.ColumnDefinitions.Add(new ColumnDefinition());
            // the numpad as held (row, column, rows, columns); wide, turned a quarter clockwise
            (int R, int C, int Rs, int Cs)[] held =
            {
                (0, 0, 1, 1), (0, 1, 1, 1), (0, 2, 1, 1), (0, 3, 1, 1), (1, 0, 1, 1), (1, 1, 1, 1), (1, 2, 1, 1), (1, 3, 1, 1),
                (2, 0, 1, 1), (2, 1, 1, 1), (2, 2, 1, 1), (2, 3, 1, 1), (3, 0, 1, 1), (3, 1, 1, 1), (3, 2, 1, 1), (3, 3, 2, 1),
                (4, 0, 1, 2), (4, 2, 1, 1),
            };
            foreach (var (r, c, rs, cs) in held)
            {
                bool corner = r == 3 && c == 3;   // Enter, the marked corner (bottom right as held)
                var key = new Border
                {
                    CornerRadius = new CornerRadius(4), BorderThickness = new Thickness(1),
                    Background = Ui.B(corner ? "accent" : "tile"), BorderBrush = Ui.B(corner ? "accent" : "line"), Opacity = corner ? 0.7 : 1,
                };
                var (row, col, rows, cols) = landscape ? (c, 5 - r - rs, cs, rs) : (r, c, rs, cs);
                Grid.SetRow(key, row);
                Grid.SetColumn(key, col);
                Grid.SetRowSpan(key, rows);
                Grid.SetColumnSpan(key, cols);
                keys.Children.Add(key);
            }
            pad.Children.Add(keys);
            return pad;
        }

        private static Border Bar(double w, double h, double r, double x, double y, Microsoft.UI.Xaml.Media.Brush fill) => new()
        {
            Width = w, Height = h, CornerRadius = new CornerRadius(r), Background = fill,
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(x, y, 0, 0),
        };
    }
}
