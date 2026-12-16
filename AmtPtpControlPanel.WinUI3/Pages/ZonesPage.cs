using CuttingBoard.Agent;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Shapes;

namespace AmtPtpControlPanel.WinUI3.Pages
{
    /// <summary>
    /// Zones (Vellum Zones): zones drawn freely on a map of the trackpad, each named by the user ("Zone n" until
    /// renamed), with a trigger and an action. The list's rows select a zone; the editor under it changes it. On the
    /// map: drag empty space to draw a zone, drag a zone to move it, drag a corner of the selected one to resize it;
    /// with Snap to edges on, an edge within 12 px of the surface's edge goes onto it. Zones may touch but never
    /// overlap: a moved zone slides along the one it meets, a resized or new one stops where it would overlap.
    /// The agent runs them (Phase 6): one finger tapping, clicking or pressing firmly in a zone runs its action; Zones in
    /// the header (and on the Overview) turns them all off. Slide zones don't run yet.
    /// The map's title picks whose zones are shown (ProfilePicker); Runs, at its bottom, when that profile runs.
    /// One that runs as a game is the same page, with the fingers live on the map; its zones answer a tap or a hold, as a press there is a click.
    /// Right click is a zone's action like any other, one a profile, pressed: CuttingBoard doesn't send it, Windows' own
    /// right-click zone is set to it while the profile runs (Profiles), so it works in a game too.
    /// </summary>
    public sealed class ZonesPage : PageBase
    {
        private sealed class Zone
        {
            public string Name = "", Trigger = "", Action = "", Detail = "";
            public double X, Y, W, H;   // fractions of the surface
            public bool Haptic = true;

            /// <summary>In Windows' bottom right corner (as a Right click zone): no press beside it is made a left click.</summary>
            public bool InCorner() => X + W >= 0.995 && Y + H >= 0.995;
        }

        private static readonly string[] TriggerChoices = { "Tap", "Press", "Firm press", "Slide" };

        // the examples from the design, until the user's own zones are saved (Persist)
        private readonly List<Zone> _zones = new()
        {
            new() { Name = "Desktop", Trigger = "Tap", Action = "Show desktop", X = 0, Y = 0, W = 0.18, H = 0.25 },
            new() { Name = "Numbers", Trigger = "Press", Action = "Number pad", X = 0.82, Y = 0, W = 0.18, H = 0.25 },
            new() { Name = "Volume", Trigger = "Slide", Action = Settings.VolumeSlide, X = 0.9, Y = 0.32, W = 0.1, H = 0.36 },
            new() { Name = "Zone 4", Trigger = "Tap", Action = "Task View", X = 0.25, Y = 0.86, W = 0.5, H = 0.14 },
        };
        private readonly MapCanvas _map = new();
        private readonly StackPanel _rows = new() { Spacing = 4 };
        private readonly ScrollViewer _scroll = new() { Margin = new Thickness(0, 46, 0, 46), VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        private TextBlock _addText = Ui.Text("Add zone", 13, "dim");
        private Microsoft.UI.Dispatching.DispatcherQueueTimer? _addReset;
        private readonly Grid _list = new();
        private readonly Grid _editorHost = new();
        private int _selected = 1;
        private bool _snap = true;
        private bool Game => _profile is { Game: true };
        private const string RightClick = Settings.RightClickAction;

        /// <summary>The selected zone (null: none, nothing to drag).</summary>
        private Zone? Picked => _selected >= 0 && _selected < _zones.Count ? _zones[_selected] : null;
        private static readonly string[] GameTriggers = { "Tap", "Hold" };
        private bool _built;

        // dragging: what is dragged, where it started, the zone as it was
        // Pending: pressed on empty space; a drag past DrawFrom draws a zone, a click picks none (user 2026-12-15)
        private enum Drag { None, Move, Resize, Draw, Pending }
        private const double DrawFrom = 4;
        private int _hover = -1;   // the zone under the pointer, outlined stronger
        private Drag _drag;
        private Windows.Foundation.Point _from;
        private double _ox, _oy, _ow, _oh;
        private double _ax, _ay;   // resize / draw: the corner that stays put (surface units)
        private (double X, double Y, double W, double H) _start;
        private readonly HashSet<Zone> _overlapped = new();   // zones the dragged one lay over as the drag began (a Right click zone moved over from before): it may stay over them
        private const double Handle = 10, SnapGap = 12, MinSize = 24;

        private static string s_profile = "";   // the one shown ("" Default), kept while the app runs
        private readonly Settings.Profile? _profile = Settings.Profiles.Find(p => p.Name == s_profile);

        public ZonesPage() : base("Zones", "Give parts of the surface their own action")
        {
            HeaderRight.Margin = new Thickness(0, 38, 24, 0);   // as the Gestures tabs: a page's own switch at one height
            // the profile that runs now, then the one Zones switch: the same row whichever is picked (user 2026-12-15)
            var headRow = new StackPanel { Orientation = Orientation.Horizontal, Height = 32 };
            _nowRuns = new ProfilePicker.NowRuns(Open);
            headRow.Children.Add(_nowRuns);
            HeaderRight.Children.Add(headRow);
            Settings.MoveRightClicks();   // Thumb right click and a game's area, from before: Right click zones
            if (Settings.HasZones || _profile is not null)
            {
                _zones.Clear();
                foreach (Settings.Zone z in Settings.Zones.Where(z => z.Profile == (_profile?.Name ?? "")))
                {
                    var (trigger, (action, detail)) = (z.Trigger, Settings.Upgraded(z.Action, z.Detail));
                    var zone = new Zone { Name = z.Name, Haptic = z.Haptic, X = z.X, Y = z.Y, W = z.W, H = z.H };
                    if (action == RightClick)
                        trigger = "Press";
                    else if (Game ? trigger is not ("Tap" or "Hold") : trigger == "Hold")
                        trigger = "Tap";   // in Game mode a press is Windows' click; out of it nothing holds keys (GameModeZones)
                    if (trigger != "Hold" && !ActionsFor(trigger, zone).Contains(action))   // from the page's old list ("Volume", "Switch tabs"), or a second Right click: the first it can do
                        (action, detail) = (ActionsFor(trigger, zone).First(), trigger == "Slide" ? new SlideTarget("Normal", true).Format() : "");
                    (zone.Trigger, zone.Action, zone.Detail) = (trigger, action, detail);
                    _zones.Add(zone);
                }
                _selected = Math.Min(_selected, Math.Max(0, _zones.Count - 1));
            }
            _snap = Settings.GetBool(Settings.ZonesSnap, true);
            {
                // all zones on or off, every profile's (the same switch as the Overview's); one profile's own is Runs
                var zonesText = Ui.Text("Zones", 13);
                zonesText.Margin = new Thickness(16, 0, 12, 0);
                headRow.Children.Add(zonesText);
                var allSw = Ui.Switch(Settings.GetBool(Settings.ZonesOn, false), on =>
                {
                    Settings.SetBool(Settings.ZonesOn, on);
                    SettingsPage.TellAgent();
                    ShowRunning();
                });
                allSw.VerticalAlignment = VerticalAlignment.Center;
                ToolTipService.SetToolTip(allSw, "Off: no profile runs, the whole trackpad clicks and taps as usual");
                headRow.Children.Add(allSw);
            }
            _running = DispatcherQueue.CreateTimer();
            _running.Interval = TimeSpan.FromMilliseconds(500);
            _running.Tick += (_, _) => ShowRunning();
            _running.Start();
            ShowRunning();
            var snap = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Height = 32 };
            snap.Children.Add(Ui.Text("Snap to edges", 13));
            var sw = Ui.Switch(_snap, v =>
            {
                _snap = v;
                Settings.SetBool(Settings.ZonesSnap, v);
            });
            sw.VerticalAlignment = VerticalAlignment.Center;
            snap.Children.Add(sw);
            snap.Margin = new Thickness(0, 0, 4, 0);
            FrameworkElement side = snap;
            UIElement map = _map;
            if (Game)
                (map, side) = Live(_profile!);
            side.Margin = new Thickness(0, 0, 4, 0);    // under the line's end
            bool normal = _profile is null or { Normal: true };
            bool off = normal ? (_profile?.Name ?? "") != Settings.BaseProfile : !_profile!.On;
            var picker = new ProfilePicker(_profile, Open, Now, Makers());
            var (runs, box) = RunsRow(normal, off);
            runs.Margin = new Thickness(4, 0, 0, 0);
            var says = SaysLine(normal, off, picker);
            picker.Opened = open => says.Opacity = open ? 0 : 1;   // a sliver of it showed above the list
            var left = PadCard(picker, says, Pad(map), runs, side, MoreButton());
            // Runs' box gives way where the strip is short (the sidebar open)
            void Fit() => box.Width = Math.Clamp(left.ActualWidth - 2 - 40 - RunsLabel - side.ActualWidth - 16, 110, RunsWide);
            left.SizeChanged += (_, _) => Fit();
            side.SizeChanged += (_, _) => Fit();

            var right = Ui.Rows(46 + 5 * 40 + 6, 16, null);
            right.Children.Add(Ui.Card(_list));
            right.Children.Add(Ui.At(_editorHost, 2));
            TwoColumns(left, right);
            _map.Background = new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.Transparent);
            _map.PointerPressed += MapPressed;
            _map.PointerMoved += MapMoved;
            _map.PointerReleased += MapReleased;
            _map.PointerCaptureLost += (_, _) => EndDrag();
            _map.PointerExited += (_, _) =>
            {
                if (_drag != Drag.None)
                    return;
                _map.Cursor(null);
                if (_hover >= 0)
                {
                    _hover = -1;
                    DrawMap();
                }
            };
            _scroll.Content = _rows;
            Ui.StopAtEnds(_scroll);
            // the map takes keyboard focus when clicked (no ring), so Delete removes the selected zone
            _map.IsTabStop = true;
            _map.UseSystemFocusVisuals = false;
            _map.KeyDown += (_, e) =>
            {
                if (e.Key == global::Windows.System.VirtualKey.Delete)
                {
                    e.Handled = true;
                    DeleteSelected();
                }
                else if (e.Key == global::Windows.System.VirtualKey.Escape && _selected >= 0)
                {
                    e.Handled = true;   // Esc: none picked, as a click on empty space
                    _selected = -1;
                    Show();
                }
            };
            Show();
            _built = true;   // from here on a change is the user's: saved
        }

        // ---------------------------------------------------------------- profiles

        // a menu row tighter than WinUI's (11, 8, 11, 9 for touch, 11, 4, 11, 7 for a mouse): its gaps read too wide (user
        // 2026-12-15). The menu sets a row's padding from these keys as it opens, over the row's own
        private static readonly Thickness MenuRow = new(11, 3, 11, 4);

        private static MenuFlyoutItem Tight(MenuFlyoutItem item)
        {
            item.Padding = MenuRow;
            item.Resources["MenuFlyoutItemThemePadding"] = MenuRow;
            item.Resources["MenuFlyoutItemThemePaddingNarrow"] = MenuRow;
            return item;
        }

        private static void Row(MenuFlyout menu, string text, string? icon, Action run, string side = "", string color = "text")
        {
            var item = Tight(new MenuFlyoutItem { Text = text, MinWidth = 200, KeyboardAcceleratorTextOverride = side });
            item.Icon = icon is null ? Lucide.Icon("check", 16, "tile") : Lucide.Icon(icon, 16, color);
            if (icon is null)
                item.Icon.Opacity = 0;   // keeps the column of the checked one's
            if (color != "text")
                item.Foreground = Ui.B(color);
            item.Click += (_, _) => run();
            menu.Items.Add(item);
        }

        /// <summary>What the list's New rows make: a normal profile (a name), or an app's (the app). When it runs is changed in Runs.</summary>
        private ProfilePicker.Maker[] Makers()
        {
            var all = new List<ProfilePicker.Maker>
            {
                new("plus", "New profile", () => TapBackPanel.ShowPanel(this, 220, 40, f => NameField("", f, name => Add(name, "", false)))),
                new("app-window", "New profile for an app", () => OpenAppPanel.ShowProfile(this, false, t => Add(t.Name, t.Aumid ?? t.Exe, false))),
            };
            // the game itself, not its client: the Start menu knows only the client
            const string League = "League of Legends.exe";
            if (Settings.GetBool(Settings.GameProfiles, false) && !Settings.AllProfiles.Any(p => System.IO.Path.GetFileName(p.Id).Equals(League, StringComparison.OrdinalIgnoreCase)))
                all.Add(new("gamepad-2", "New profile for League of Legends", () => Add("League of Legends", League, true)));
            return all.ToArray();
        }

        /// <summary>An app profile's app, as people call it: the program's own description (Google Chrome), or its file's
        /// name; a Store app's id says nothing, so the profile's.</summary>
        private static string AppName(Settings.Profile p)
        {
            if (p.Id.Contains('!'))
                return p.Name;
            string file = System.IO.Path.GetFileNameWithoutExtension(p.Id);
            if (file.Equals(p.Name, StringComparison.OrdinalIgnoreCase))
                return p.Name;
            try
            {
                if (System.IO.File.Exists(p.Id) && System.Diagnostics.FileVersionInfo.GetVersionInfo(p.Id).FileDescription?.Trim() is { Length: > 0 } says)
                    return says;
            }
            catch
            {
            }
            return file;
        }

        /// <summary>
        /// The line under the profile's name: what it does that nothing else on the page says, as dim words and chips (option
        /// C, user 2026-12-16; a sentence before, a hint on drawing zones before that). A chip with a profile opens it, +N the
        /// list; Off and As a game only say so.
        /// </summary>
        private FrameworkElement SaysLine(bool normal, bool off, ProfilePicker picker)
        {
            var line = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
            void Words(string t) => line.Children.Add(Ui.Text(t, 13, "dim"));
            void Chip(string text, FrameworkElement? icon, Action? click, string tip = "")
            {
                var inner = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 5, VerticalAlignment = VerticalAlignment.Center };
                if (icon is not null)
                    inner.Children.Add(icon);
                var t = Ui.Text(text, 12);
                (t.MaxWidth, t.TextTrimming) = (140, TextTrimming.CharacterEllipsis);
                inner.Children.Add(t);
                FrameworkElement chip;
                if (click is null)
                    chip = new Border { Child = inner, Background = Ui.B("paper"), BorderBrush = Ui.B("line") };
                else
                {
                    var b = new Button { Content = inner, MinWidth = 0, MinHeight = 0 };
                    // each colour set once: one set again (after Ui.Paint) failed in the second chip (0x800F0902)
                    (b.Background, b.BorderBrush) = (Ui.B("paper"), Ui.B("line"));
                    foreach (var (key, token) in new[] { ("ButtonBackground", "paper"), ("ButtonBackgroundPointerOver", "selection"), ("ButtonBackgroundPressed", "selection"),
                                                         ("ButtonBorderBrush", "line"), ("ButtonBorderBrushPointerOver", "line"), ("ButtonBorderBrushPressed", "line") })
                        b.Resources[key] = Ui.B(token);
                    b.Click += (_, _) => click();
                    ToolTipService.SetToolTip(b, tip);
                    chip = b;
                }
                (chip.Height, chip.VerticalAlignment) = (22, VerticalAlignment.Center);
                if (chip is Border bd)
                    (bd.CornerRadius, bd.BorderThickness, bd.Padding) = (new CornerRadius(11), new Thickness(1), new Thickness(8, 0, 8, 0));
                else if (chip is Button bt)
                    (bt.CornerRadius, bt.BorderThickness, bt.Padding) = (new CornerRadius(11), new Thickness(1), new Thickness(8, 0, 8, 0));
                line.Children.Add(chip);
            }
            string baseName = Settings.BaseProfile;   // "" Default
            var everywhere = Settings.Profiles.Find(p => p.Name == baseName);
            string everywhereName = everywhere?.Name ?? "Default";
            if (off)
            {
                Chip("Off", null, null);
                Words($"{everywhereName} runs instead");
            }
            else if (Game)
            {
                Chip("As a game", Lucide.Icon("gamepad-2", 12, "text"), null);
                Words("Windows' own clicks, no gestures or number pad");
            }
            else if (!normal)
            {
                Words("Runs in");   // its app, as the app shows itself (user 2026-12-16: what it takes over from was too much)
                Chip(AppName(_profile!), ProfilePicker.IconOf(_profile, 12, "text", tight: true), null);
            }
            else
            {
                var own = Settings.Profiles.Where(p => !p.Normal && p.On).ToList();
                if (own.Count == 0)
                    Words("Every app");
                else
                {
                    Words("Not in");
                    foreach (var p in own.Take(own.Count > 2 ? 2 : own.Count))
                        Chip(p.Name, ProfilePicker.IconOf(p, 12, "text", tight: true), () => Open(p.Name), $"Show {p.Name}'s zones");
                    if (own.Count > 2)
                        Chip($"+{own.Count - 2}", null, () => picker.Flyout.ShowAt(picker), "Every profile");
                }
            }
            return line;
        }

        private const double RunsWide = 264, RunsLabel = 40;   // Runs' box and its menu, one width; the word before it

        /// <summary>
        /// The strip's left: Runs, the one place that says when the profile runs (it was Use, Game mode, Turn off and Change
        /// app). Its menu opens upwards, as wide as its box.
        /// </summary>
        private (FrameworkElement Row, Button Box) RunsRow(bool normal, bool off)
        {
            string name = _profile?.Name ?? "";
            var row = new StackPanel { Orientation = Orientation.Horizontal, Height = 32 };
            var word = Ui.Text("Runs", 13);
            word.Width = RunsLabel;
            row.Children.Add(word);
            var b = Ui.Dropdown(off ? "Off" : normal ? "Everywhere" : Game ? "As a game" : $"{AppName(_profile!)} in front", RunsWide, Array.Empty<string>());
            ToolTipService.SetToolTip(b, off ? "It doesn't run" : normal ? "In every app without its own profile"
                : Game ? "CuttingBoard steps aside in it: Windows' own clicks, no gestures or number pad; zones are tapped or held" : $"While {AppName(_profile!)} is in front");
            var menu = (MenuFlyout)b.Flyout;
            menu.Placement = Microsoft.UI.Xaml.Controls.Primitives.FlyoutPlacementMode.TopEdgeAlignedLeft;
            menu.Opening += (_, _) =>
            {
                double wide = Math.Max(b.ActualWidth, 200);
                var look = new Style(typeof(MenuFlyoutPresenter)) { BasedOn = (Style)Application.Current.Resources["DefaultMenuFlyoutPresenterStyle"] };
                look.Setters.Add(new Setter(MinWidthProperty, wide));
                look.Setters.Add(new Setter(MaxWidthProperty, wide));
                menu.MenuFlyoutPresenterStyle = look;
                foreach (var item in menu.Items.OfType<MenuFlyoutItem>())
                {
                    item.MinWidth = 0;
                    item.Loaded += (_, _) =>
                    {
                        if (Ui.Part(item, "TextBlock") is TextBlock t)
                            t.TextTrimming = TextTrimming.CharacterEllipsis;   // an app's long name
                    };
                }
            };
            string? Check(bool now) => now ? "check" : null;

            // Everywhere is one profile's at a time: what it takes it from is named beside it
            string from = Settings.BaseProfile is { Length: > 0 } other ? other : "Default";
            Row(menu, "Everywhere", Check(normal && !off), () =>
            {
                if (normal && !off)
                    return;
                if (!normal)
                    SetRuns(_profile! with { Id = "", Game = false, On = true });
                Settings.Set(Settings.ProfileBase, name);
                SettingsPage.TellAgent();
                Open(name);
            }, normal && !off ? "" : $"now {from}");
            if (_profile is { } p)
            {
                void Pick() => OpenAppPanel.ShowProfile(b, p.Game, t =>
                {
                    string id = t.Aumid ?? t.Exe;
                    if (Settings.AllProfiles.Find(x => x.Name != p.Name && x.Id.Equals(id, StringComparison.OrdinalIgnoreCase)) is { } there)
                    {
                        Open(there.Name);   // one profile an app: that one
                        return;
                    }
                    SetRuns(p with { Id = id, On = true });
                    Open(p.Name);
                });
                if (normal)
                    Row(menu, "An app in front", null, Pick);
                else
                {
                    void To(bool game)
                    {
                        SetRuns(p with { Game = game, On = true });
                        Open(p.Name);
                    }
                    Row(menu, $"{AppName(p)} in front", Check(!off && !p.Game), () => To(false));
                    if (p.Game || Settings.GetBool(Settings.GameProfiles, false))
                        Row(menu, "As a game", Check(!off && p.Game), () => To(true));
                    Row(menu, "Another app in front", null, Pick);
                }
                Row(menu, "Off", Check(off), () =>
                {
                    if (off)
                        return;
                    if (normal)
                    {
                        Settings.Set(Settings.ProfileBase, "");   // Default runs again
                        SettingsPage.TellAgent();
                    }
                    else
                        SetRuns(p with { On = false });
                    Open(p.Name);
                }, normal && !off ? "Default runs" : "");
            }
            row.Children.Add(b);
            return (row, b);
        }

        /// <summary>⋯ at the map's top right: Rename and Delete, greyed for Default so nothing moves.</summary>
        private Button MoreButton()
        {
            var more = Ui.IconButton("ellipsis", _profile is null ? "Default can't be renamed or deleted" : "Rename or delete");
            if (_profile is { } own)
            {
                var m = new MenuFlyout { Placement = Microsoft.UI.Xaml.Controls.Primitives.FlyoutPlacementMode.BottomEdgeAlignedRight };
                Row(m, "Rename", "pencil", () => TapBackPanel.ShowPanel(more, 220, 40, f => NameField(own.Name, f, n =>
                {
                    Change(own, own with { Name = n });
                    Open(n);
                })));
                m.Items.Add(new MenuFlyoutSeparator());
                Row(m, "Delete profile", "trash-2", () => TapBackPanel.ShowPanel(more, 260, 96, f => DeleteBox(own, f)), color: "loud");
                more.Flyout = m;
            }
            else
            {
                more.IsEnabled = false;
                more.Opacity = 0.4;
            }
            (more.Width, more.Height) = (36, 36);
            more.Content = Lucide.Icon("ellipsis", 20, "dim");
            more.Resources["ButtonBackgroundDisabled"] = new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.Transparent);
            return more;
        }

        /// <summary>When the profile runs, changed: its zones go into or out of a game's kind with it, and one that gets an
        /// app no longer runs everywhere.</summary>
        private void SetRuns(Settings.Profile now)
        {
            Settings.Profile was = _profile!;
            if (was.Game != now.Game)
                Settings.SetZones(Settings.Zones.Select(z => z.Profile == was.Name ? GameModeZones(z, now.Game) : z));
            if (now.Id.Length > 0 && Settings.Get(Settings.ProfileBase, "") == was.Name)
                Settings.Set(Settings.ProfileBase, "");
            Change(was, now);
        }

        private readonly ProfilePicker.NowRuns _nowRuns;
        private readonly Microsoft.UI.Dispatching.DispatcherQueueTimer _running;

        /// <summary>The profile the agent says runs now ("" Default); null: zones are off, or no agent.</summary>
        private static string? Now()
        {
            try
            {
                return Settings.GetBool(Settings.ZonesOn, false) && Native.FindWindow("CuttingBoard.Agent", null) != IntPtr.Zero
                    ? System.IO.File.ReadAllText(Settings.ProfileNowPath) : null;
            }
            catch
            {
                return null;   // being written, or never yet
            }
        }

        private void ShowRunning() => _nowRuns.Show(Now());

        /// <summary>A zone as Game mode turns on (a press is Windows' click: Press, Firm press and Slide become Tap, a slide's
        /// action a shortcut still to set) or off (Hold becomes Tap: only a game's zones hold keys). Right click stays.</summary>
        private static Settings.Zone GameModeZones(Settings.Zone z, bool on)
        {
            if (z.Action == RightClick || (on ? z.Trigger is "Tap" or "Hold" : z.Trigger != "Hold"))
                return z;
            return Settings.IsSlide(z.Action) ? z with { Trigger = "Tap", Action = "Custom shortcut", Detail = "" } : z with { Trigger = "Tap" };
        }

        /// <summary>Delete asks first: a profile holds zones, and its app.</summary>
        private static FrameworkElement DeleteBox(Settings.Profile p, Flyout f)
        {
            int zones = Settings.Zones.Count(z => z.Profile == p.Name);
            var box = new StackPanel { Width = 260, Spacing = 12 };
            var says = Ui.Text($"Delete {p.Name}?", 14, semibold: true);
            says.TextTrimming = TextTrimming.CharacterEllipsis;
            box.Children.Add(says);
            box.Children.Add(Ui.Text(zones == 0 ? "It has no zones." : zones == 1 ? "Its zone goes with it." : $"Its {zones} zones go with it.", 13, "dim"));
            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right };
            var cancel = Ui.Button("Cancel", width: 80);
            cancel.Click += (_, _) => f.Hide();
            var delete = Ui.Button("Delete", primary: true, width: 80);
            delete.Click += (_, _) =>
            {
                f.Hide();
                Settings.AllProfiles = Settings.AllProfiles.Where(x => x.Name != p.Name).ToList();
                if (Settings.Get(Settings.ProfileBase, "") == p.Name)
                    Settings.Set(Settings.ProfileBase, "");   // Default runs everywhere else again
                Settings.SetZones(Settings.Zones.Where(z => z.Profile != p.Name));
                SettingsPage.TellAgent();
                Open("");
            };
            row.Children.Add(cancel);
            row.Children.Add(delete);
            box.Children.Add(row);
            return box;
        }

        private static void Open(string profile)
        {
            s_profile = profile;
            Go?.Invoke("zones");
        }

        /// <summary>A profile for that app (id "": a normal one); one there already is opened. Two names the same: the second gets a number.</summary>
        private static void Add(string name, string id, bool game)
        {
            var all = Settings.AllProfiles;
            if (id.Length > 0 && all.Find(p => p.Id.Equals(id, StringComparison.OrdinalIgnoreCase)) is { } there)
            {
                Open(there.Name);
                return;
            }
            name = Free(name, all);
            all.Add(new Settings.Profile(name, id, game, "As in Windows"));
            Settings.AllProfiles = all;
            if (game)   // a game starts with the thumb's: the whole bottom right-clicks
                Settings.SetZones(Settings.Zones.Append(new Settings.Zone(RightClick, "Press", RightClick, false, 0, 0.6, 1, 0.4, "", name)));
            SettingsPage.TellAgent();
            Open(name);
        }

        private static string Free(string name, List<Settings.Profile> all)
        {
            string free = name;
            for (int n = 2; free == "Default" || all.Any(p => p.Name == free); n++)
                free = $"{name} {n}";
            return free;
        }

        private static void Change(Settings.Profile was, Settings.Profile now)
        {
            Settings.AllProfiles = Settings.AllProfiles.ConvertAll(p => p.Name == was.Name ? now : p);
            if (was.Name != now.Name)
            {
                Settings.SetZones(Settings.Zones.Select(z => z.Profile == was.Name ? z with { Profile = now.Name } : z));
                if (Settings.Get(Settings.ProfileBase, "") == was.Name)
                    Settings.Set(Settings.ProfileBase, now.Name);
            }
            SettingsPage.TellAgent();
        }

        /// <summary>A profile's name, typed: Enter keeps it (one taken gets a number), empty or the same does nothing.</summary>
        private static FrameworkElement NameField(string was, Flyout f, Action<string> named)
        {
            var box = Ui.TextField(was, 220);
            box.PlaceholderText = "Name, like Drawing";
            box.Loaded += (_, _) => { box.Focus(FocusState.Programmatic); box.SelectAll(); };
            box.KeyDown += (_, e) =>
            {
                if (e.Key != global::Windows.System.VirtualKey.Enter)
                    return;
                string name = box.Text.Trim();
                f.Hide();
                if (name.Length == 0 || name == was)
                    return;
                named(Free(name, Settings.AllProfiles));
            };
            return box;
        }

        /// <summary>
        /// A game profile's map: the fingers live over it, and under it whether the profile runs, then what Windows made of the
        /// last press (it runs on this page too, to try the clicks; its zones only in the game).
        /// </summary>
        private (UIElement Map, FrameworkElement Side) Live(Settings.Profile p)
        {
            var c = new Canvas { IsHitTestVisible = false };
            // the fingers on the trackpad now, plain: no names on them (user 2026-12-15)
            var live = new Ellipse[5];
            for (int i = 0; i < live.Length; i++)
            {
                live[i] = new Ellipse { Fill = Ui.B("accent"), Opacity = 0.9, RenderTransformOrigin = new(0.5, 0.5), Visibility = Visibility.Collapsed };
                c.Children.Add(live[i]);
            }
            void Draw(TouchFrame t)
            {
                var on = t.Contacts.Where(x => x.Tip && !x.IsPalm).Take(live.Length).ToList();
                for (int i = 0; i < live.Length; i++)
                {
                    live[i].Visibility = i < on.Count ? Visibility.Visible : Visibility.Collapsed;
                    if (i >= on.Count)
                        continue;
                    var k = on[i];
                    live[i].Width = Math.Clamp(k.MinorMm * PadW / 160, 18, 70);
                    live[i].Height = Math.Clamp(k.MajorMm * PadW / 160, 18, 70);
                    live[i].RenderTransform = new Microsoft.UI.Xaml.Media.RotateTransform { Angle = k.AngleDeg };
                    Canvas.SetLeft(live[i], k.X * PadW - live[i].Width / 2);
                    Canvas.SetTop(live[i], k.Y * PadH - live[i].Height / 2);
                }
            }
            _reader = new TouchpadReader();
            _reader.FrameReceived += t => DispatcherQueue.TryEnqueue(() => { if (_reader is not null) Draw(t); });
            Loaded += (_, _) => _reader?.Start(ShellWindow.Hwnd);

            // what Windows made of the last press, anywhere in the page
            string? last = null;
            AddHandler(PointerPressedEvent, new PointerEventHandler((_, e) =>
            {
                var b = e.GetCurrentPoint(this).Properties;
                last = $"Last press: {(b.IsRightButtonPressed ? "right click" : b.IsLeftButtonPressed ? "left click" : "another button")}";
            }), handledEventsToo: true);

            // the profile runs on this page too, by itself while it is open (a switch for it was missed and flipped off again,
            // user 2026-12-15). What is said about it is what the agent says runs.
            var runs = Ui.Text("", 13, "dim");
            void Status()
            {
                bool zones = Settings.GetBool(Settings.ZonesOn, false);
                bool running = p.On && Now() == p.Name;
                runs.Text = !p.On ? "Off" : !zones ? "Zones off" : running ? last ?? "Running here, press to try" : "Not running yet";
                runs.Foreground = Ui.B(running ? "good" : "dim");
                ToolTipService.SetToolTip(runs, !p.On ? "Pick when it runs in Runs" : !zones ? "Turn Zones on at the top" : running ? "The clicks as in the game; the zones run only there" : "Click this window so it is in front. Still not: CuttingBoard's tray program isn't running");
            }
            _status = DispatcherQueue.CreateTimer();
            _status.Interval = TimeSpan.FromMilliseconds(250);
            _status.Tick += (_, _) => Status();
            _status.Start();
            Status();
            if (p.On)
                Loaded += (_, _) => { if (_reader is not null) Try(p.Name); };
            var both = new Grid();
            both.Children.Add(_map);
            both.Children.Add(c);
            return (both, runs);
        }

        private TouchpadReader? _reader;   // a game profile's live fingers
        private Microsoft.UI.Dispatching.DispatcherQueueTimer? _status;

        private static void Try(string profile)
        {
            Settings.Set(Settings.ProfileTry, profile.Length > 0 ? $"{Environment.ProcessId},{profile}" : "");
            SettingsPage.TellAgent();
        }

        public override void Leave()
        {
            _running.Stop();
            if (_reader is null)
                return;
            _status?.Stop();
            _reader.Dispose();
            _reader = null;
            if (Settings.Get(Settings.ProfileTry, "").Length > 0)
                Try("");
        }

        private void Show()
        {
            DrawMap();
            DrawList();
            Persist();
        }

        /// <summary>The zones into the shared settings file (written only when they changed), and the agent told.</summary>
        private void Persist()
        {
            if (!_built)
                return;
            string mine = _profile?.Name ?? "";
            Settings.SetZones(Settings.Zones.Where(z => z.Profile != mine)
                .Concat(_zones.Select(z => new Settings.Zone(z.Name, z.Trigger, z.Action, z.Haptic, z.X, z.Y, z.W, z.H, z.Detail, mine))));
            SettingsPage.TellAgent();
        }

        /// <summary>What zone <paramref name="z"/> with that trigger can do: a slide moves (Slide), a hold keeps keys down, the
        /// rest run once; Right click too (its trigger is then Press) while no other zone of the profile has it.</summary>
        private IEnumerable<string> ActionsFor(string trigger, Zone z)
        {
            var own = trigger == "Hold" ? new[] { "Custom shortcut" } : trigger == "Press" && Game ? Array.Empty<string>()
                : Settings.GestureActions.Where(a => Settings.IsSlide(a) == (trigger == "Slide"));
            bool free = trigger is not ("Slide" or "Hold") && !_zones.Any(o => o != z && o.Action == RightClick);
            return free ? own.Append(RightClick) : own;
        }

        /// <summary>Each zone a rounded accent area with its number; the selected one stronger, outlined, with corner handles.</summary>
        private void DrawMap()
        {
            _map.Children.Clear();
            // a Right click zone first, under the others: zones may lie over one moved in from before
            foreach (int i in Enumerable.Range(0, _zones.Count).OrderBy(k => _zones[k].Action != RightClick))
            {
                Zone z = _zones[i];
                bool sel = i == _selected, hover = i == _hover && !sel, right = z.Action == RightClick;
                // each zone framed (user 2026-12-15: one grey, no frame, they ran together): a light fill and a 1 px
                // outline; hovered, both stronger; picked, the accent's outline 1.5 and its handles. A Right click zone is
                // Windows' area under the others: dashed, nearly clear
                var r = new Rectangle
                {
                    Width = Math.Round(z.W * PadW), Height = Math.Round(z.H * PadH), RadiusX = 10, RadiusY = 10,
                    Fill = Ui.B("accent"), Opacity = right ? (sel ? 0.12 : hover ? 0.08 : 0.04) : sel ? 0.24 : hover ? 0.17 : 0.11,
                };
                Canvas.SetLeft(r, Math.Round(z.X * PadW));
                Canvas.SetTop(r, Math.Round(z.Y * PadH));
                _map.Children.Add(r);
                var o = new Rectangle
                {
                    Width = r.Width - 1, Height = r.Height - 1, RadiusX = 10, RadiusY = 10,   // inside the zone, half a pixel in
                    Stroke = Ui.B(sel ? "accent" : hover ? "dim" : "edge"), StrokeThickness = sel ? 1.5 : 1,
                };
                if (right)
                    o.StrokeDashArray = new Microsoft.UI.Xaml.Media.DoubleCollection { 4, 3 };
                Canvas.SetLeft(o, Canvas.GetLeft(r) + 0.5);
                Canvas.SetTop(o, Canvas.GetTop(r) + 0.5);
                _map.Children.Add(o);
                // its name in the top left where there is room, Right click with the mouse's icon as it is Windows'; no
                // number (user 2026-12-15: the numbered circles didn't help), one row 20 high, centred
                var head = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Height = 20, IsHitTestVisible = false };
                double room = r.Width - 10 - 8;
                if (room >= 30 && r.Height >= 28)
                {
                    if (z.Action == RightClick)
                    {
                        var ic = Lucide.Icon("mouse-pointer-click", 13, sel ? "text" : "dim");
                        ic.VerticalAlignment = VerticalAlignment.Center;
                        head.Children.Add(ic);
                    }
                    var n = Ui.Text(z.Name, 12, sel ? "text" : "dim");
                    n.TextTrimming = TextTrimming.CharacterEllipsis;
                    n.VerticalAlignment = VerticalAlignment.Center;
                    n.MaxWidth = room - (z.Action == RightClick ? 19 : 0);
                    head.Children.Add(n);
                }
                Canvas.SetLeft(head, Canvas.GetLeft(r) + 10);
                Canvas.SetTop(head, Canvas.GetTop(r) + 6);
                _map.Children.Add(head);
            }
            if (Picked is { } held)
                foreach (var (hx, hy) in Corners(held))
                {
                    var h = new Rectangle { Width = Handle, Height = Handle, RadiusX = 3, RadiusY = 3, Fill = Ui.B("tile"), Stroke = Ui.B("accent"), StrokeThickness = 1.5 };
                    Canvas.SetLeft(h, hx - Handle / 2);
                    Canvas.SetTop(h, hy - Handle / 2);
                    _map.Children.Add(h);
                }
            foreach (UIElement e in _map.Children)
                e.IsHitTestVisible = false;   // the map itself takes the pointer
        }

        private static (double X, double Y)[] Corners(Zone z) =>
            new[] { (z.X * PadW, z.Y * PadH), ((z.X + z.W) * PadW, z.Y * PadH), (z.X * PadW, (z.Y + z.H) * PadH), ((z.X + z.W) * PadW, (z.Y + z.H) * PadH) };

        /// <summary>The editor with nothing to edit: in the card's middle, what to do (not a blank card).</summary>
        private static Border Empty(string title, string how)
        {
            var col = new StackPanel { Spacing = 8, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(24, 0, 24, 0) };
            var ic = Lucide.Icon("mouse-pointer-click", 24, "dim");
            ic.HorizontalAlignment = HorizontalAlignment.Center;
            ic.Margin = new Thickness(0, 0, 0, 4);
            col.Children.Add(ic);
            var t = Ui.Text(title, 15, semibold: true);
            t.HorizontalAlignment = HorizontalAlignment.Center;
            col.Children.Add(t);
            var h = Ui.Text(how, 13, "dim");
            h.TextWrapping = TextWrapping.Wrap;
            h.TextAlignment = TextAlignment.Center;
            col.Children.Add(h);
            var g = new Grid();
            g.Children.Add(col);
            return Ui.Card(g);
        }

        private void DrawList()
        {
            // list: head; a row per zone (name, trigger 44 wide, action 92 wide), 40 apart, scrolling past
            // four; Add zone fixed under them
            _list.Children.Clear();
            Ui.CardHead(_list, "Zones");
            _rows.Children.Clear();
            for (int i = 0; i < _zones.Count; i++)
            {
                Zone z = _zones[i];
                var row = ListRow(i);
                // its name, as on the map (no number); Right click with the mouse's icon
                var name = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
                if (z.Action == RightClick)
                {
                    var ic = Lucide.Icon("mouse-pointer-click", 14, "dim");
                    ic.VerticalAlignment = VerticalAlignment.Center;
                    name.Children.Add(ic);
                }
                var n = Ui.Text(z.Name, 13);
                n.VerticalAlignment = VerticalAlignment.Center;
                n.TextTrimming = TextTrimming.CharacterEllipsis;
                name.Children.Add(n);
                row.Children.Add(Ui.At(name, 0, 1));
                row.Children.Add(Ui.At(Ui.Text(z.Trigger, 12, "dim"), 0, 3));
                var a = Ui.Text(z.Action != "Custom shortcut" ? z.Action : z.Detail.Length > 0 ? z.Detail : "No key yet", 12, "dim");
                a.TextTrimming = TextTrimming.CharacterEllipsis;
                row.Children.Add(Ui.At(a, 0, 5));
                _rows.Children.Add(row);
            }
            _list.Children.Add(_scroll);
            var addRow = ListRow(_zones.Count);
            addRow.VerticalAlignment = VerticalAlignment.Bottom;
            addRow.Margin = new Thickness(8, 0, 8, 10);
            var add = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
            add.Children.Add(Lucide.Icon("plus", 16, "dim"));
            _addText = Ui.Text(_addText.Text, 13, "dim");
            add.Children.Add(_addText);
            addRow.Children.Add(Ui.At(add, 0, 1, 5));
            _list.Children.Add(addRow);
            if (_selected >= 0 && _selected < _rows.Children.Count)
                ((FrameworkElement)_rows.Children[_selected]).StartBringIntoView();

            _editorHost.Children.Clear();
            if (_zones.Count == 0)
            {
                // nothing to edit: say how to make one
                _editorHost.Children.Add(Empty("No zones yet", "Drag on the map to draw one, or Add zone."));
                return;
            }
            _selected = Math.Min(_selected, _zones.Count - 1);
            if (_selected < 0)
            {
                _editorHost.Children.Add(Empty("No zone picked", "Click one on the map or in the list. Drag on an empty part of the map to draw a new one."));
                return;
            }

            // editor: the selected zone's name as its title, then Name, Trigger, Action, Haptic tap (no icons: 300 wide)
            Zone s = _zones[_selected];
            var nameBox = Ui.TextField(s.Name, 150);
            nameBox.LostFocus += (_, _) =>
            {
                string v = nameBox.Text.Trim();
                s.Name = v.Length > 0 ? v : $"Zone {_selected + 1}";
                Show();
            };
            nameBox.KeyDown += (_, e) =>
            {
                if (e.Key == global::Windows.System.VirtualKey.Enter)
                    _map.Focus(FocusState.Programmatic);
            };
            bool right = s.Action == RightClick;
            // a Right click zone is pressed, always: its trigger is only shown
            var trigger = Ui.Dropdown(s.Trigger, 150, right ? new[] { "Press" } : Game ? GameTriggers : TriggerChoices, v =>
            {
                s.Trigger = v;
                if (!ActionsFor(v, s).Contains(s.Action) || s.Action == RightClick)
                    (s.Action, s.Detail) = (ActionsFor(v, s).First(), v == "Slide" ? new SlideTarget("Normal", true).Format() : "");
                Show();
            });
            if (right)
                trigger.IsEnabled = false;   // the note under the rows says why
            // Right click is offered under any trigger but Slide and Hold; picked, the trigger becomes Press
            IEnumerable<string> actions = ActionsFor(s.Trigger, s).Concat(right ? ActionsFor(Game ? "Tap" : "Press", s).Where(a => a != RightClick) : Array.Empty<string>()).Distinct();
            var rows = new List<(string, string?, string?, FrameworkElement)>
            {
                ("Name", null, null, nameBox),
                ("Trigger", s.Trigger == "Slide" ? "Doesn't run yet" : null, null, trigger),
                ("Action", s.Action == "Custom shortcut" && s.Detail.Length == 0 ? "No key yet" : null, null,
                    GesturesPage.ActionDropdown(s.Action, s.Detail, $"Zone {s.Name}", actions, nothing: false, 150, (a, d) =>
                    {
                        if (a == RightClick)
                            (s.Trigger, s.Haptic) = ("Press", false);
                        else if (right)
                            s.Trigger = Game ? "Tap" : "Press";
                        (s.Action, s.Detail) = (a, d);
                        Show();
                    })),
            };
            if (!right)   // Windows' click has its own feel
                rows.Add(("Haptic tap", null, null, Ui.Switch(s.Haptic, v => { s.Haptic = v; Persist(); })));
            var editor = Ui.SettingsCard(s.Name, rows.ToArray());
            if (right)
            {
                // in the room Haptic tap leaves: what Windows does with it
                var note = Ui.Text("Windows' own right button" + (Game ? ", in games too." : ".")
                    + (s.InCorner() ? "" : "\nPresses beside it are left clicks."), 12, "dim");
                note.VerticalAlignment = VerticalAlignment.Bottom;
                note.Margin = new Thickness(20, 0, 20, 16);
                ((Grid)editor.Child).Children.Add(note);
            }
            // Delete (Vellum zn-delete): a trash button in the head, 12 from the right, 8 down
            var delete = Ui.IconButton("trash-2", "Delete zone");
            delete.HorizontalAlignment = HorizontalAlignment.Right;
            delete.VerticalAlignment = VerticalAlignment.Top;
            delete.Margin = new Thickness(0, 8, 12, 0);
            delete.Click += (_, _) => DeleteSelected();
            ((Grid)editor.Child).Children.Add(delete);
            _editorHost.Children.Add(editor);
        }

        private void MapPressed(object sender, PointerRoutedEventArgs e)
        {
            var p = e.GetCurrentPoint(_map).Position;
            if (e.GetCurrentPoint(_map).Properties.IsRightButtonPressed)
                return;   // trying the clicks, not drawing
            _from = p;
            _map.Focus(FocusState.Pointer);
            _overlapped.Clear();
            int corner = CornerAt(p);
            if (corner >= 0)
            {
                Zone z = Picked!;
                var c = Corners(z)[3 - corner];   // the opposite corner stays put
                _start = (z.X, z.Y, z.W, z.H);
                _overlapped.UnionWith(_zones.Where(o => o != z && Cross(z, o)));
                (_ax, _ay) = c;
                _drag = Drag.Resize;
            }
            else if (ZoneAt(p) is int hit)
            {
                if (hit != _selected)
                {
                    _selected = hit;
                    Show();
                }
                Zone z = Picked!;
                (_ox, _oy, _ow, _oh) = (z.X, z.Y, z.W, z.H);
                _overlapped.UnionWith(_zones.Where(o => o != z && Cross(z, o)));
                _drag = Drag.Move;
            }
            else
            {
                (_ax, _ay) = (p.X, p.Y);
                _drag = Drag.Pending;   // a zone once it's dragged, none picked if it's only a click
            }
            _map.CapturePointer(e.Pointer);
            e.Handled = true;
        }

        private void MapMoved(object sender, PointerRoutedEventArgs e)
        {
            var p = e.GetCurrentPoint(_map).Position;
            if (_drag == Drag.None)
            {
                int hover = CornerAt(p) >= 0 ? _selected : ZoneAt(p) ?? -1;
                if (hover != _hover)
                {
                    _hover = hover;
                    DrawMap();
                }
                // the cursor says what a drag would do
                int corner = CornerAt(p);
                _map.Cursor(
                    corner is 0 or 3 ? Microsoft.UI.Input.InputSystemCursorShape.SizeNorthwestSoutheast
                    : corner is 1 or 2 ? Microsoft.UI.Input.InputSystemCursorShape.SizeNortheastSouthwest
                    : ZoneAt(p) is not null ? Microsoft.UI.Input.InputSystemCursorShape.SizeAll
                    : Microsoft.UI.Input.InputSystemCursorShape.Cross);
                return;
            }
            if (_drag == Drag.Pending)
            {
                if (Math.Abs(p.X - _from.X) < DrawFrom && Math.Abs(p.Y - _from.Y) < DrawFrom)
                    return;
                _zones.Add(new Zone { Name = $"Zone {_zones.Count + 1}", Trigger = "Tap", Action = Game ? "Custom shortcut" : "Show desktop", X = _ax / PadW, Y = _ay / PadH });
                _selected = _zones.Count - 1;
                _hover = -1;
                _drag = Drag.Draw;
                DrawList();
            }
            Zone z = Picked!;
            var before = (z.X, z.Y, z.W, z.H);
            double x = Math.Clamp(p.X, 0, PadW), y = Math.Clamp(p.Y, 0, PadH);
            if (_drag == Drag.Move)
            {
                double l = Snap(_ox * PadW + p.X - _from.X, _ow * PadW, PadW) / PadW;
                double t = Snap(_oy * PadH + p.Y - _from.Y, _oh * PadH, PadH) / PadH;
                // where it would overlap, keep one axis so it slides along the other zone's edge
                foreach (var (nx, ny) in new[] { (l, t), (l, before.Y), (before.X, t) })
                {
                    (z.X, z.Y) = (nx, ny);
                    if (!Overlaps(_selected))
                        break;
                    (z.X, z.Y) = (before.X, before.Y);
                }
                DrawMap();
                return;
            }
            else
            {
                // resize or draw: the box between the fixed corner and the pointer, edges snapped, at least MinSize
                double x0 = Math.Min(_ax, x), x1 = Math.Max(_ax, x), y0 = Math.Min(_ay, y), y1 = Math.Max(_ay, y);
                if (_snap)
                {
                    if (x0 < SnapGap) x0 = 0;
                    if (y0 < SnapGap) y0 = 0;
                    if (PadW - x1 < SnapGap) x1 = PadW;
                    if (PadH - y1 < SnapGap) y1 = PadH;
                }
                z.X = x0 / PadW;
                z.Y = y0 / PadH;
                z.W = Math.Max(x1 - x0, 1) / PadW;
                z.H = Math.Max(y1 - y0, 1) / PadH;
                if (Overlaps(_selected))
                    (z.X, z.Y, z.W, z.H) = before;   // stops at the last size that fits
            }
            DrawMap();
        }

        /// <summary>A moved box's left (or top) edge: inside the surface, onto its edge when within SnapGap.</summary>
        private double Snap(double start, double size, double room)
        {
            start = Math.Clamp(start, 0, room - size);
            if (_snap)
            {
                if (start < SnapGap) start = 0;
                if (room - (start + size) < SnapGap) start = room - size;
            }
            return start;
        }

        private void MapReleased(object sender, PointerRoutedEventArgs e)
        {
            _map.ReleasePointerCapture(e.Pointer);
            EndDrag();
        }

        /// <summary>A zone drawn or resized smaller than MinSize grows to it (a click on empty space makes a small one).</summary>
        private void EndDrag()
        {
            if (_drag == Drag.None)
                return;
            if (_drag == Drag.Pending)
            {
                // a click on empty space: none picked
                _drag = Drag.None;
                _selected = -1;
                Show();
                return;
            }
            if (_selected >= 0 && _selected < _zones.Count)
            {
                Zone z = _zones[_selected];
                if (z.W * PadW < MinSize || z.H * PadH < MinSize)
                {
                    var small = (z.X, z.Y, z.W, z.H);
                    z.W = Math.Max(z.W, (_drag == Drag.Draw ? 80 : MinSize) / PadW);
                    z.H = Math.Max(z.H, (_drag == Drag.Draw ? 60 : MinSize) / PadH);
                    z.X = Math.Min(z.X, 1 - z.W);
                    z.Y = Math.Min(z.Y, 1 - z.H);
                    if (Overlaps(_selected))
                    {
                        // no room to grow it here: a new zone goes away, a resized one keeps its size before the drag
                        if (_drag == Drag.Draw)
                        {
                            _zones.RemoveAt(_selected);
                            _selected = -1;
                        }
                        else
                            (z.X, z.Y, z.W, z.H) = _drag == Drag.Resize ? _start : small;
                    }
                }
            }
            _drag = Drag.None;
            _overlapped.Clear();
            Show();
        }

        /// <summary>Does zone <paramref name="i"/> overlap another (touching edges don't count)?</summary>
        private bool Overlaps(int i)
        {
            Zone a = _zones[i];
            return _zones.Any(b => b != a && !_overlapped.Contains(b) && Cross(a, b));
        }

        private static bool Cross(Zone a, Zone b)
        {
            const double e = 0.0005;
            return a.X < b.X + b.W - e && b.X < a.X + a.W - e && a.Y < b.Y + b.H - e && b.Y < a.Y + a.H - e;
        }

        /// <summary>The selected zone's corner under the point (0 top-left, 1 top-right, 2 bottom-left, 3 bottom-right), or -1.</summary>
        private int CornerAt(Windows.Foundation.Point p)
        {
            if (Picked is not { } z)
                return -1;
            var c = Corners(z);
            for (int i = 0; i < 4; i++)
                if (Math.Abs(p.X - c[i].X) <= Handle && Math.Abs(p.Y - c[i].Y) <= Handle)
                    return i;
            return -1;
        }

        /// <summary>The zone under the point, the selected one first, then the last drawn; a Right click zone last.</summary>
        private int? ZoneAt(Windows.Foundation.Point p)
        {
            bool In(Zone z) => p.X >= z.X * PadW && p.X <= (z.X + z.W) * PadW && p.Y >= z.Y * PadH && p.Y <= (z.Y + z.H) * PadH;
            // as drawn: the zones over a Right click zone before it, so one inside it can still be picked
            foreach (bool under in new[] { false, true })
            {
                if (_selected >= 0 && _selected < _zones.Count && (_zones[_selected].Action == RightClick) == under && In(_zones[_selected]))
                    return _selected;
                for (int i = _zones.Count - 1; i >= 0; i--)
                    if ((_zones[i].Action == RightClick) == under && In(_zones[i]))
                        return i;
            }
            return null;
        }

        private void ResetAdd(Microsoft.UI.Dispatching.DispatcherQueueTimer t, object o) => _addText.Text = "Add zone";

        /// <summary>Removes the selected zone; the one before it (or the first) is selected next.</summary>
        private void DeleteSelected()
        {
            if (_selected < 0 || _selected >= _zones.Count)
                return;
            _zones.RemoveAt(_selected);
            _selected = Math.Max(0, _selected - 1);
            Show();
        }

        /// <summary>A list row 36 high, 8 in, 7 px corners; the selected one (and the hovered) on the selection colour.</summary>
        private Grid ListRow(int index)
        {
            var row = Ui.Columns(12, null, 10, 44, 10, 92, 12);
            row.Height = 36;
            row.Margin = new Thickness(8, 0, 8, 0);
            row.CornerRadius = new CornerRadius(7);
            bool sel = index == _selected && index < _zones.Count;   // Add zone is never the picked one
            row.Background = Ui.B(sel ? "selection" : "tile");
            row.PointerEntered += (_, _) => { if (!sel) row.Background = Ui.B("selection"); };
            row.PointerExited += (_, _) => { if (!sel) row.Background = Ui.B("tile"); };
            row.Tapped += (_, _) =>
            {
                Pick(index);
                _map.Focus(FocusState.Pointer);
            };
            return row;
        }

        /// <summary>The map's canvas: its pointer shape is its own, so the drag cursors show only over the map.</summary>
        private sealed class MapCanvas : Canvas
        {
            public void Cursor(Microsoft.UI.Input.InputSystemCursorShape? shape) =>
                ProtectedCursor = shape is { } s ? Microsoft.UI.Input.InputSystemCursor.Create(s) : null;
        }

        /// <summary>A zone row selects it; Add zone adds "Zone n" in the middle of the surface.</summary>
        private void Pick(int index)
        {
            if (index == _zones.Count)
            {
                // the first free place for a 20 % zone, scanning from the middle outwards; none: nothing is added
                var z = new Zone { Name = $"Zone {index + 1}", Trigger = "Tap", Action = Game ? "Custom shortcut" : "Show desktop", W = 0.2, H = 0.2 };
                _zones.Add(z);
                bool placed = false;
                var spots = new List<(double X, double Y)>();
                for (double yy = 0; yy <= 0.8001; yy += 0.05)
                    for (double xx = 0; xx <= 0.8001; xx += 0.05)
                        spots.Add((xx, yy));
                foreach (var (sx, sy) in spots.OrderBy(q => Math.Abs(q.X - 0.4) + Math.Abs(q.Y - 0.4)))
                {
                    (z.X, z.Y) = (sx, sy);
                    if (!Overlaps(_zones.Count - 1))
                    {
                        placed = true;
                        break;
                    }
                }
                if (!placed)
                {
                    // say why nothing happened, for two seconds
                    _zones.RemoveAt(_zones.Count - 1);
                    _addText.Text = "No free room: make a zone smaller";
                    _addReset ??= DispatcherQueue.CreateTimer();
                    _addReset.Interval = TimeSpan.FromSeconds(2);
                    _addReset.IsRepeating = false;
                    _addReset.Tick -= ResetAdd;
                    _addReset.Tick += ResetAdd;
                    _addReset.Start();
                    return;
                }
            }
            _selected = index;
            Show();
        }
    }
}
