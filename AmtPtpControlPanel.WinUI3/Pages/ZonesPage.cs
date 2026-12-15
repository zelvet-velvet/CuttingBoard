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
    /// Profile, in the header: which app's zones are shown (Default: everywhere else). A game profile has no zones: its page
    /// shows what each finger does, the map its right-click area (GamePage).
    /// </summary>
    public sealed class ZonesPage : PageBase
    {
        private sealed class Zone
        {
            public string Name = "", Trigger = "", Action = "", Detail = "";
            public double X, Y, W, H;   // fractions of the surface
            public bool Haptic = true;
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
        private bool _built;

        // dragging: what is dragged, where it started, the zone as it was
        private enum Drag { None, Move, Resize, Draw }
        private Drag _drag;
        private Windows.Foundation.Point _from;
        private double _ox, _oy, _ow, _oh;
        private double _ax, _ay;   // resize / draw: the corner that stays put (surface units)
        private (double X, double Y, double W, double H) _start;
        private const double Handle = 10, SnapGap = 12, MinSize = 24;

        private static string s_profile = "";   // the one shown ("" Default), kept while the app runs
        private readonly Settings.Profile? _profile = Settings.Profiles.Find(p => p.Name == s_profile);

        public ZonesPage() : base("Zones", "Give parts of the surface their own action")
        {
            HeaderRight.Margin = new Thickness(0, 38, 24, 0);   // as the Gestures tabs: a page's own switch at one height
            var headRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, Height = 32 };
            headRow.Children.Add(Ui.Text("Profile", 13, "dim"));
            headRow.Children.Add(ProfilePicker());
            HeaderRight.Children.Add(headRow);
            if (_profile is { Game: true })
            {
                var onText = Ui.Text("On", 13);
                onText.Margin = new Thickness(12, 0, 0, 0);
                headRow.Children.Add(onText);
                var onSw = Ui.Switch(_profile.On, v =>
                {
                    Change(_profile, _profile with { On = v });
                    Open(_profile.Name);
                });
                onSw.VerticalAlignment = VerticalAlignment.Center;
                ToolTipService.SetToolTip(onSw, "Off: the profile is kept, but doesn't run in the game");
                headRow.Children.Add(onSw);
                GamePage(_profile);
                return;
            }
            if (Settings.HasZones || _profile is not null)
            {
                _zones.Clear();
                foreach (Settings.Zone z in Settings.Zones.Where(z => z.Profile == (_profile?.Name ?? "")))
                {
                    var (action, detail) = Settings.Upgraded(z.Action, z.Detail);
                    if (!ActionsFor(z.Trigger).Contains(action))   // from the page's old list ("Volume", "Switch tabs"): the first it can do
                        (action, detail) = (ActionsFor(z.Trigger).First(), z.Trigger == "Slide" ? new SlideTarget("Normal", true).Format() : "");
                    _zones.Add(new Zone { Name = z.Name, Trigger = z.Trigger, Action = action, Detail = detail, Haptic = z.Haptic, X = z.X, Y = z.Y, W = z.W, H = z.H });
                }
                _selected = Math.Min(_selected, Math.Max(0, _zones.Count - 1));
            }
            _snap = Settings.GetBool(Settings.ZonesSnap, true);
            // all zones on or off (the same switch as the Overview's)
            var all = headRow;
            var zonesText = Ui.Text("Zones", 13);
            zonesText.Margin = new Thickness(12, 0, 0, 0);
            all.Children.Add(zonesText);
            var allSw = Ui.Switch(Settings.GetBool(Settings.ZonesOn, false), on =>
            {
                Settings.SetBool(Settings.ZonesOn, on);
                SettingsPage.TellAgent();
            });
            allSw.VerticalAlignment = VerticalAlignment.Center;
            ToolTipService.SetToolTip(allSw, "Off: the whole trackpad clicks and taps as usual");
            all.Children.Add(allSw);
            var how = Ui.Text("Drag to draw a zone, drag a corner to resize", 13, "dim");
            var snap = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Height = 32 };
            snap.Children.Add(Ui.Text("Snap to edges", 13));
            var sw = Ui.Switch(_snap, v =>
            {
                _snap = v;
                Settings.SetBool(Settings.ZonesSnap, v);
            });
            sw.VerticalAlignment = VerticalAlignment.Center;
            snap.Children.Add(sw);
            how.Margin = new Thickness(4, 0, 0, 0);    // under the line's ends
            snap.Margin = new Thickness(0, 0, 4, 0);
            var left = PadCard("Map", _profile is null ? "Any size, anywhere on the surface" : $"On while {_profile.Name} is in front", Pad(_map), how, snap,
                _profile is null ? null : ChangeApp(_profile));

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
                if (_drag == Drag.None)
                    _map.Cursor(null);
            };
            _scroll.Content = _rows;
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
            };
            Show();
            _built = true;   // from here on a change is the user's: saved
        }

        // ---------------------------------------------------------------- profiles

        /// <summary>The profile shown, 220 wide: Default, each profile with its app, then New, Rename and Delete.</summary>
        private Button ProfilePicker()
        {
            var b = Ui.Dropdown(_profile?.Name ?? "Default", 220, Array.Empty<string>());
            var menu = (MenuFlyout)b.Flyout;
            void Item(string text, Action run, string side = "")
            {
                var item = new MenuFlyoutItem { Text = text, MinWidth = 212, KeyboardAcceleratorTextOverride = side };
                item.Click += (_, _) => run();
                menu.Items.Add(item);
            }
            Item("Default", () => Open(""), "Everywhere else");
            foreach (var p in Settings.Profiles)
                Item(p.Name, () => Open(p.Name), p.Game ? "Game" : "App");
            menu.Items.Add(new MenuFlyoutSeparator());
            Item("New for an app…", () => OpenAppPanel.ShowProfile(b, false, t => Add(t.Name, t.Aumid ?? t.Exe, false)));
            if (Settings.GetBool(Settings.GameProfiles, false))
            {
                // the game itself, not its client: the Start menu knows only the client
                const string League = "League of Legends.exe";
                if (!Settings.AllProfiles.Any(p => System.IO.Path.GetFileName(p.Id).Equals(League, StringComparison.OrdinalIgnoreCase)))
                    Item("New for League of Legends", () => Add("League of Legends", League, true));
                Item("New for a game…", () => OpenAppPanel.ShowProfile(b, true, t => Add(t.Name, t.Aumid ?? t.Exe, true)));
            }
            else
                Item("Games: turn on in Settings › Features", () => Go?.Invoke("app"));
            if (_profile is { } now)
            {
                menu.Items.Add(new MenuFlyoutSeparator());
                Item("Rename…", () => TapBackPanel.ShowPanel(b, 220, 40, f => NameBox(now, f)));
                Item($"Delete {now.Name}", () =>
                {
                    Settings.AllProfiles = Settings.AllProfiles.Where(p => p.Name != now.Name).ToList();
                    Settings.SetZones(Settings.Zones.Where(z => z.Profile != now.Name));
                    SettingsPage.TellAgent();
                    Open("");
                });
            }
            return b;
        }

        private static void Open(string profile)
        {
            s_profile = profile;
            Go?.Invoke("zones");
        }

        /// <summary>A profile for that app; one there already is opened. Two names the same: the second gets a number.</summary>
        private static void Add(string name, string id, bool game)
        {
            var all = Settings.AllProfiles;
            if (all.Find(p => p.Game == game && p.Id.Equals(id, StringComparison.OrdinalIgnoreCase)) is { } there)
            {
                Open(there.Name);
                return;
            }
            name = Free(name, all);
            all.Add(new Settings.Profile(name, id, game, Settings.RightClicks[0]));
            Settings.AllProfiles = all;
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
                Settings.SetZones(Settings.Zones.Select(z => z.Profile == was.Name ? z with { Profile = now.Name } : z));
            SettingsPage.TellAgent();
        }

        private static FrameworkElement NameBox(Settings.Profile p, Flyout f)
        {
            var box = Ui.TextField(p.Name, 220);
            box.Loaded += (_, _) => { box.Focus(FocusState.Programmatic); box.SelectAll(); };
            box.KeyDown += (_, e) =>
            {
                if (e.Key != global::Windows.System.VirtualKey.Enter)
                    return;
                string name = box.Text.Trim();
                f.Hide();
                if (name.Length == 0 || name == p.Name)
                    return;
                name = Free(name, Settings.AllProfiles);
                Change(p, p with { Name = name });
                Open(name);
            };
            return box;
        }

        /// <summary>The map's head: another app for this profile.</summary>
        private static Button ChangeApp(Settings.Profile p)
        {
            var b = Ui.Button("Change app", width: 110);
            ToolTipService.SetToolTip(b, System.IO.Path.GetFileName(p.Id));
            b.Click += (_, _) => OpenAppPanel.ShowProfile(b, p.Game, t =>
            {
                Change(p, p with { Id = t.Aumid ?? t.Exe });
                Open(p.Name);
            });
            return b;
        }

        /// <summary>
        /// A game profile: the map with its left- and right-click areas and the fingers live, what each finger does (the
        /// middle one moves the pointer, an index press is the left button, a thumb press low down the right one), and how
        /// much of the bottom right-clicks.
        /// The clicks are Windows' own: CuttingBoard rests while the game is in front.
        /// </summary>
        private void GamePage(Settings.Profile p)
        {
            var c = new Canvas { IsHitTestVisible = false };
            int high = p.RightClickHeight;
            // Windows' own size (0: its default, the corner, a half by a quarter) is drawn as that corner
            double w = high > 0 ? PadW : PadW / 2, h = PadH * (high > 0 ? high / 100.0 : 0.25);
            void Put(FrameworkElement e, double x, double y)
            {
                Canvas.SetLeft(e, x);
                Canvas.SetTop(e, y);
                c.Children.Add(e);
            }
            Put(new Rectangle { Width = w, Height = h, RadiusX = 10, RadiusY = 10, Fill = Ui.B("accent"), Opacity = 0.16 }, PadW - w, PadH - h);
            Put(Ui.Text("A press here is a right click", 12, "dim"), PadW - 170, PadH - 28);
            Put(Ui.Text("A press here is a left click", 12, "dim"), 16, 12);
            // the fingers on the trackpad now, plain: the Fingers card says what each does (no names on them, user 2026-12-15)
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
            var last = Ui.Text("Press the trackpad: what Windows makes of it shows here", 13, "dim");
            AddHandler(PointerPressedEvent, new PointerEventHandler((_, e) =>
            {
                var b = e.GetCurrentPoint(this).Properties;
                last.Text = $"Last press: {(b.IsRightButtonPressed ? "right click" : b.IsLeftButtonPressed ? "left click" : "another button")}";
                last.Foreground = Ui.B("text");
            }), handledEventsToo: true);

            // the profile runs on this page too, by itself while it is open (a switch for it was missed and flipped off again,
            // user 2026-12-15). What is said about it is what the agent has done: it keeps the user's own right-click size in
            // a file while a game profile runs.
            var runs = Ui.Text("", 13, "dim");
            string kept = System.IO.Path.Combine(Settings.Folder, "right-click-zone.txt");
            void Status()
            {
                bool running = p.On && (p.RightClickHeight == 0 || System.IO.File.Exists(kept));
                runs.Text = !p.On ? "Off" : running ? "Running on this page" : "Not running yet";
                runs.Foreground = Ui.B(running ? "good" : "dim");
                ToolTipService.SetToolTip(runs, !p.On ? "Turn it on at the top" : running ? "As in the game: press low for a right click" : "Click this window so it is in front. Still not: CuttingBoard's tray program isn't running");
            }
            _status = DispatcherQueue.CreateTimer();
            _status.Interval = TimeSpan.FromMilliseconds(250);
            _status.Tick += (_, _) => Status();
            _status.Start();
            Status();
            if (p.On)
                Loaded += (_, _) => { if (_reader is not null) Try(p.Name); };
            last.Margin = new Thickness(8, 0, 0, 0);   // in from the line above them, at both ends
            runs.Margin = new Thickness(0, 0, 8, 0);
            var left = PadCard("Hand", p.On ? $"On while {p.Name} is in front" : "Off: the trackpad works as usual in the game", Pad(c), last, runs, ChangeApp(p));

            FrameworkElement Says(string text) => Ui.Text(text, 13, "dim");
            var right = Ui.Rows(Ui.SettingsCardHeight(titled: true, 3), 16, null);
            right.Children.Add(Ui.SettingsCard("Fingers",
                ("Middle finger", null, null, Says("Moves the pointer")),
                ("Index finger", null, null, Says("Left click")),
                ("Thumb", null, null, Says("Right click"))));
            var area = Ui.Dropdown(p.RightClick, 150, Settings.RightClicks, v =>
            {
                Change(p, p with { RightClick = v });
                Open(p.Name);
            });
            right.Children.Add(Ui.At(Ui.SettingsCard("In this game",
                ("Right click", null, null, area),
                ("Gestures", null, null, Says("Rest")),
                ("Number pad", null, null, Says("Rests")),
                ("Zones", null, null, Says("Rest"))), 2));
            TwoColumns(left, right);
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

        /// <summary>What a zone of that trigger can do: a slide moves (Slide), the rest run once.</summary>
        private static IEnumerable<string> ActionsFor(string trigger) =>
            Settings.GestureActions.Where(a => Settings.IsSlide(a) == (trigger == "Slide"));

        /// <summary>Each zone a rounded accent area with its number; the selected one stronger, outlined, with corner handles.</summary>
        private void DrawMap()
        {
            _map.Children.Clear();
            for (int i = 0; i < _zones.Count; i++)
            {
                Zone z = _zones[i];
                bool sel = i == _selected;
                var r = new Rectangle
                {
                    Width = Math.Round(z.W * PadW), Height = Math.Round(z.H * PadH), RadiusX = 10, RadiusY = 10,
                    Fill = Ui.B("accent"), Opacity = sel ? 0.28 : 0.12,
                };
                Canvas.SetLeft(r, Math.Round(z.X * PadW));
                Canvas.SetTop(r, Math.Round(z.Y * PadH));
                _map.Children.Add(r);
                if (sel)
                {
                    var o = new Rectangle { Width = r.Width, Height = r.Height, RadiusX = 10, RadiusY = 10, Stroke = Ui.B("accent"), StrokeThickness = 1.5 };
                    Canvas.SetLeft(o, Canvas.GetLeft(r));
                    Canvas.SetTop(o, Canvas.GetTop(r));
                    _map.Children.Add(o);
                }
                var b = Ui.Badge((i + 1).ToString());
                b.IsHitTestVisible = false;
                Canvas.SetLeft(b, Canvas.GetLeft(r) + 8);
                Canvas.SetTop(b, Canvas.GetTop(r) + 8);
                _map.Children.Add(b);
            }
            if (_selected < _zones.Count)
                foreach (var (hx, hy) in Corners(_zones[_selected]))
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

        private void DrawList()
        {
            // list: head; a row per zone (badge, name, trigger 44 wide, action 92 wide), 40 apart, scrolling past
            // four; Add zone fixed under them
            _list.Children.Clear();
            Ui.CardHead(_list, "Zones");
            _rows.Children.Clear();
            for (int i = 0; i < _zones.Count; i++)
            {
                Zone z = _zones[i];
                var row = ListRow(i);
                var name = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
                name.Children.Add(Ui.Badge((i + 1).ToString()));
                var n = Ui.Text(z.Name, 13);
                n.TextTrimming = TextTrimming.CharacterEllipsis;
                name.Children.Add(n);
                row.Children.Add(Ui.At(name, 0, 1));
                row.Children.Add(Ui.At(Ui.Text(z.Trigger, 12, "dim"), 0, 3));
                var a = Ui.Text(z.Action, 12, "dim");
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
            if (_selected < _rows.Children.Count)
                ((FrameworkElement)_rows.Children[_selected]).StartBringIntoView();

            _editorHost.Children.Clear();
            if (_zones.Count == 0)
            {
                // nothing to edit: say how to make one
                var none = new Grid();
                Ui.CardHead(none, "No zones", "Drag on the map, or Add zone");
                _editorHost.Children.Add(Ui.Card(none));
                return;
            }
            _selected = Math.Min(_selected, _zones.Count - 1);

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
            var editor = Ui.SettingsCard(s.Name,
                ("Name", null, null, nameBox),
                ("Trigger", s.Trigger == "Slide" ? "Doesn't run yet" : null, null, Ui.Dropdown(s.Trigger, 150, TriggerChoices, v =>
                {
                    s.Trigger = v;
                    if (!ActionsFor(v).Contains(s.Action))
                        (s.Action, s.Detail) = (ActionsFor(v).First(), v == "Slide" ? new SlideTarget("Normal", true).Format() : "");
                    Show();
                })),
                ("Action", null, null, GesturesPage.ActionDropdown(s.Action, s.Detail, $"Zone {s.Name}", ActionsFor(s.Trigger), nothing: false, 150, (a, d) =>
                {
                    (s.Action, s.Detail) = (a, d);
                    Show();
                })),
                ("Haptic tap", null, null, Ui.Switch(s.Haptic, v => { s.Haptic = v; Persist(); })));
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
            _from = p;
            _map.Focus(FocusState.Pointer);
            int corner = CornerAt(p);
            if (corner >= 0)
            {
                Zone z = _zones[_selected];
                var c = Corners(z)[3 - corner];   // the opposite corner stays put
                _start = (z.X, z.Y, z.W, z.H);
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
                Zone z = _zones[hit];
                (_ox, _oy, _ow, _oh) = (z.X, z.Y, z.W, z.H);
                _drag = Drag.Move;
            }
            else
            {
                _zones.Add(new Zone { Name = $"Zone {_zones.Count + 1}", Trigger = "Tap", Action = "Show desktop", X = p.X / PadW, Y = p.Y / PadH });
                _selected = _zones.Count - 1;
                (_ax, _ay) = (p.X, p.Y);
                _drag = Drag.Draw;
                DrawList();
            }
            _map.CapturePointer(e.Pointer);
            e.Handled = true;
        }

        private void MapMoved(object sender, PointerRoutedEventArgs e)
        {
            var p = e.GetCurrentPoint(_map).Position;
            if (_drag == Drag.None)
            {
                // the cursor says what a drag would do
                int corner = CornerAt(p);
                _map.Cursor(
                    corner is 0 or 3 ? Microsoft.UI.Input.InputSystemCursorShape.SizeNorthwestSoutheast
                    : corner is 1 or 2 ? Microsoft.UI.Input.InputSystemCursorShape.SizeNortheastSouthwest
                    : ZoneAt(p) is not null ? Microsoft.UI.Input.InputSystemCursorShape.SizeAll
                    : Microsoft.UI.Input.InputSystemCursorShape.Cross);
                return;
            }
            Zone z = _zones[_selected];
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
            if (_selected < _zones.Count)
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
                            _selected = Math.Max(0, _zones.Count - 1);
                        }
                        else
                            (z.X, z.Y, z.W, z.H) = _drag == Drag.Resize ? _start : small;
                    }
                }
            }
            _drag = Drag.None;
            Show();
        }

        /// <summary>Does zone <paramref name="i"/> overlap another (touching edges don't count)?</summary>
        private bool Overlaps(int i)
        {
            Zone a = _zones[i];
            const double e = 0.0005;
            for (int j = 0; j < _zones.Count; j++)
            {
                Zone b = _zones[j];
                if (j != i && a.X < b.X + b.W - e && b.X < a.X + a.W - e && a.Y < b.Y + b.H - e && b.Y < a.Y + a.H - e)
                    return true;
            }
            return false;
        }

        /// <summary>The selected zone's corner under the point (0 top-left, 1 top-right, 2 bottom-left, 3 bottom-right), or -1.</summary>
        private int CornerAt(Windows.Foundation.Point p)
        {
            if (_selected >= _zones.Count)
                return -1;
            var c = Corners(_zones[_selected]);
            for (int i = 0; i < 4; i++)
                if (Math.Abs(p.X - c[i].X) <= Handle && Math.Abs(p.Y - c[i].Y) <= Handle)
                    return i;
            return -1;
        }

        /// <summary>The zone under the point, the selected one first, then the last drawn.</summary>
        private int? ZoneAt(Windows.Foundation.Point p)
        {
            bool In(Zone z) => p.X >= z.X * PadW && p.X <= (z.X + z.W) * PadW && p.Y >= z.Y * PadH && p.Y <= (z.Y + z.H) * PadH;
            if (_selected < _zones.Count && In(_zones[_selected]))
                return _selected;
            for (int i = _zones.Count - 1; i >= 0; i--)
                if (In(_zones[i]))
                    return i;
            return null;
        }

        private void ResetAdd(Microsoft.UI.Dispatching.DispatcherQueueTimer t, object o) => _addText.Text = "Add zone";

        /// <summary>Removes the selected zone; the one before it (or the first) is selected next.</summary>
        private void DeleteSelected()
        {
            if (_selected >= _zones.Count)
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
            row.Background = Ui.B(index == _selected ? "selection" : "tile");
            row.PointerEntered += (_, _) => { if (index != _selected) row.Background = Ui.B("selection"); };
            row.PointerExited += (_, _) => { if (index != _selected) row.Background = Ui.B("tile"); };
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
                var z = new Zone { Name = $"Zone {index + 1}", Trigger = "Tap", Action = "Show desktop", W = 0.2, H = 0.2 };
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
