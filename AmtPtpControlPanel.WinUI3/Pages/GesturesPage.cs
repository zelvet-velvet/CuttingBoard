using CuttingBoard.Agent;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Shapes;

namespace AmtPtpControlPanel.WinUI3.Pages
{
    /// <summary>
    /// Gestures, two tabs, Swipes first and the one it opens on (user 2026-12-15), then Your gestures. Your gestures (Vellum Gestures, Record gesture; laid out as Zones): the picked gesture drawn on
    /// the pad, the list with its switches, its settings under it. The firm press is built in and always first; the others
    /// are recorded in a window of their own (GestureWindow, the Gesture editor). Removing is at once, with Undo in its
    /// place for a few seconds. Windows (Vellum Gestures · Windows): what Windows does with 3 and 4 fingers, read live, and
    /// Loop desktops.
    /// </summary>
    public sealed class GesturesPage : PageBase
    {
        /// <summary>What a zone can run, until zones work (Phase 5).</summary>
        public static readonly string[] Actions =
            { "Copy", "Paste", "Open Calculator", "Show desktop", "Switch apps", "Switch desktops", "Switch tabs", "Volume", "Number pad", "Custom shortcut" };

        private const string YoursSub = "Taps, swipes, presses and shapes", WindowsSub = "What 3, 4 and 5 fingers do";
        private const int FirmPress = -1;   // the list's first row
        private const int UndoMs = 6000;

        private bool _windowsTab;

        // your gestures
        private List<Gesture> _mine = Settings.Gestures.ToList();
        private int _selected = FirmPress;
        private readonly Grid _padHost = new(), _listHost = new(), _editorHost = new();
        // made once: a panel put into a new parent while the old one still holds it ends the app
        private readonly Grid _right = new();
        private GestureArt? _art;
        private (int At, Gesture Gesture)? _removed;
        private DispatcherQueueTimer? _undo;

        private GestureWindow? _window;        // the Gesture editor
        private (int Row, long Ms) _pressed = (-2, 0);

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern uint GetDoubleClickTime();


        // the Windows tab, drawn again when one is changed in Windows while the page is open
        private readonly Grid _windows = new();
        private WindowsGesturesWatch? _watch;
        private (WindowsGestures.Row, WindowsGestures.Row, bool) _shown;
        private bool _redraw;

        public GesturesPage(bool windows = true) : base("Gestures", windows ? WindowsSub : YoursSub)
        {
            Settings.UpgradeFirmPress();
            _windowsTab = windows;
            MoveFive();
            _right.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            _right.RowDefinitions.Add(new RowDefinition { Height = new GridLength(16) });
            _right.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            _right.Children.Add(_listHost);
            _right.Children.Add(Ui.At(_editorHost, 2));
            Show();
        }

        public override void Leave()
        {
            _window?.Close(null);
            _undo?.Stop();
            _art?.Stop();
            _watch?.Dispose();
            _watch = null;
        }

        private void Show()
        {
            // the tabs 39 down, as Vellum, lower than other pages' buttons: their line 9 above the cards (user 2026-12-14)
            HeaderRight.Margin = new Thickness(0, 38, 24, 0);
            HeaderRight.Children.Clear();
            HeaderRight.Children.Add(Ui.Tabs(new[] { "Swipes", "Your gestures" }, _windowsTab ? 0 : 1, i =>
            {
                Leave();
                _removed = null;
                _windowsTab = i == 0;
                Show();
            }));
            Subtitle = _windowsTab ? WindowsSub : YoursSub;
            Body.Children.Clear();
            Body.ColumnDefinitions.Clear();
            if (_windowsTab)
            {
                _windows.Children.Clear();
                ShowWindows();
                _watch = new WindowsGesturesWatch(DispatcherQueue, ShowWindows);
                Body.Children.Add(_windows);
                return;
            }
            TwoColumns(_padHost, _right);
            ShowAll();
        }

        private void ShowAll()
        {
            ShowPad();
            ShowList();
            ShowEditor();
        }

        private static void Put(Grid host, UIElement e)
        {
            host.Children.Clear();
            host.Children.Add(e);
            Corners.Soon();
        }

        /// <summary>The gestures into the settings file, and the agent told.</summary>
        private void Persist()
        {
            Settings.SetGestures(_mine);
            SettingsPage.TellAgent();
        }

        // ------------------------------------------------------------ the pad

        private static string FingerWords(int n) => n == 1 ? "1 finger" : $"{n} fingers";

        /// <summary>Firm Press, then Draw is on (Vellum Gestures · Press, then draw).</summary>
        // gestures are drawn after lifting, always (user 2026-12-17: Without lifting was bad to use, the Draw choice is gone)
        private static bool PressDraw => true;
        private const string PressDrawName = "Firm press";   // the list's head: one switch for how every gesture starts (user 2026-12-16)
        private static bool FirmOn => Settings.GetBool(Settings.FirmPressOn, false);

        /// <summary>A gesture that can only run after a firm press: 3 or 4 fingers while Windows uses that many.</summary>
        private static bool NeedsPressDraw(int fingers) => WindowsGestures.Uses(fingers);

        private void ShowPad()
        {
            _art?.Stop();
            _art = null;
            GestureTake? take = _selected >= 0 ? _mine[_selected].Takes[0] : null;
            _art = new GestureArt(take, PadW, PadH);
            Put(_padHost, PadHead(take is null ? "Firm press" : _mine[_selected].Name,
                take is null ? !FirmOn ? "Off: a firm press is a click" : PressDraw ? "Press firmly, lift, then draw" : "Press firmly and draw"
                : $"{FingerWords(take.Fingers)}, {(!take.Firm ? "starts on touch" : "starts with a firm press")}, {Math.Max(0.1, take.Ms / 1000.0).ToString("0.0", System.Globalization.CultureInfo.CurrentCulture)} s",
                _art, take));
        }

        private Border PadHead(string title, string sub, GestureArt art, GestureTake? take)
        {
            FrameworkElement? left = null;
            if (take is null)
            {
                var how = Ui.Button("Set how hard", icon: "gauge");
                ToolTipService.SetToolTip(how, "On the Click page");
                how.Click += (_, _) => Go?.Invoke("click");
                left = how;
            }
            else if (!take.Still)
            {
                var b = Ui.Button("Play", icon: "play");
                ToolTipService.SetToolTip(b, "See it drawn");
                b.Click += (_, _) => art.Play();
                left = b;
            }
            // recorded before Windows took these fingers, or Windows' gestures turned back on since
            bool windows = take is not null && WindowsGestures.Uses(take.Fingers);
            if (windows)
                sub = $"Windows uses {take!.Fingers} fingers too, so both may run";
            if (!windows && take is not null && _mine[_selected].Slides)
                sub = SlideWords(_mine[_selected]);
            string? slide = take is null ? null : SlideOver(take, _selected);
            if (!windows && slide is not null)
                sub = $"{slide} slides with these fingers, so this one won't run";
            return PadCard(title, sub, Pad(art.Drawing), left, null, warn: windows || slide is not null);
        }

        // ------------------------------------------------------------ recording

        /// <summary>The Gesture editor: a new gesture (<paramref name="again"/> -1), or one of the list.</summary>
        private void Edit(int again, int step = 0)
        {
            if (_window is not null)
                return;
            _removed = null;
            _undo?.Stop();
            ShowList();
            _window = GestureWindow.Open(this, _mine, again, step, g =>
            {
                _window = null;
                if (g is null)
                    return;
                if (again >= 0)
                    _mine[_selected = again] = g;
                else
                {
                    _mine.Add(g);
                    _selected = _mine.Count - 1;
                }
                Persist();
                ShowAll();
            });
        }

        /// <summary>The slide that has this take's fingers and direction for itself; null for none.</summary>
        private string? SlideOver(GestureTake t, int but)
        {
            for (int i = 0; i < _mine.Count; i++)
                if (i != but && _mine[i].On && _mine[i].SlideTakes(t))
                    return _mine[i].Name;
            return null;
        }

        // ------------------------------------------------------------ the list

        private void ShowList()
        {
            // the head is Firm Press, then Draw (Vellum option B, user 2026-12-14): its name, what it does, its switch in
            // line with every row's; a click on it shows its settings. Then a line, then the gestures.
            // as Vellum: the line at 68, the first row 10 under it; the head shows it is picked by its title alone, no fill
            var g = Ui.Rows(68, null, 46);
            var head = new Pressable(PressDrawName) { Hover = "selection", CornerRadius = new CornerRadius(10, 10, 0, 0) };
            head.Pressed += () =>
            {
                if (_selected != FirmPress)
                    Pick(FirmPress);
            };
            g.Children.Add(head);
            Ui.CardHead(g, PressDrawName, "Starts every gesture");
            var headOn = Ui.Switch(FirmOn, v =>
            {
                Settings.SetBool(Settings.FirmPressOn, v);
                SettingsPage.TellAgent();
                ShowAll();
            });
            headOn.HorizontalAlignment = HorizontalAlignment.Right;
            headOn.VerticalAlignment = VerticalAlignment.Top;
            headOn.Margin = new Thickness(0, 24, 20, 0);
            g.Children.Add(headOn);
            var line0 = Ui.Divider(new Thickness(20, 0, 20, 0));
            line0.VerticalAlignment = VerticalAlignment.Bottom;
            g.Children.Add(line0);
            var rows = new StackPanel { Spacing = 4 };
            var scroll = Ui.StopAtEnds(new ScrollViewer { Content = rows, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(0, 10, 0, 0) });
            bool pressDraw = PressDraw, firmOn = Settings.GetBool(Settings.FirmPressOn, false);
            FrameworkElement? picked = null;
            FrameworkElement Row(int i, UIElement art, string name, string fingers, bool on, Action<bool> switched)
            {
                var r = new Grid { Height = 36, Margin = new Thickness(8, 0, 8, 0) };
                var open = new Pressable(name) { CornerRadius = new CornerRadius(7), Fill = i == _selected ? "selection" : null, Hover = "selection" };
                open.Pressed += () =>
                {
                    // pressed twice: the editor. The first press picks it and draws the list again, so it is told by its place
                    long now = Environment.TickCount64;
                    bool twice = _pressed.Row == i && now - _pressed.Ms <= GetDoubleClickTime();
                    _pressed = twice ? (-2, 0) : (i, now);
                    if (twice)
                        Edit(i);
                    else if (_selected != i)
                        Pick(i);
                };
                ToolTipService.SetToolTip(open, "Double-click to edit");
                r.Children.Add(open);
                var line = Ui.Columns(12, 36, 10, null, 12, 10, 4, 44, 14, 36, 12);
                line.Children.Add(Ui.At((FrameworkElement)art, 0, 1));
                var n = Ui.Text(name, 13);
                n.TextTrimming = TextTrimming.CharacterEllipsis;
                line.Children.Add(Ui.At(n, 0, 3));
                string[] f = fingers.Split(' ');
                var num = Ui.Text(f[0], 12, "dim");
                num.HorizontalAlignment = HorizontalAlignment.Right;
                line.Children.Add(Ui.At(num, 0, 5));
                line.Children.Add(Ui.At(Ui.Text(f.Length > 1 ? f[1] : "", 12, "dim"), 0, 7));
                var sw = Ui.Switch(on, switched);
                sw.VerticalAlignment = VerticalAlignment.Center;
                line.Children.Add(Ui.At(sw, 0, 9));
                r.Children.Add(line);
                if (i == _selected)
                    picked = r;
                return r;
            }
            void Undo()
            {
                var r = new Grid { Height = 36, Margin = new Thickness(8, 0, 8, 0) };
                var t = Ui.Text($"{_removed!.Value.Gesture.Name} removed", 13, "dim");
                t.TextTrimming = TextTrimming.CharacterEllipsis;
                t.Margin = new Thickness(58, 0, 90, 0);
                r.Children.Add(t);
                var b = Ui.Button("Undo", icon: "rotate-ccw");
                b.Height = 28;
                b.HorizontalAlignment = HorizontalAlignment.Right;
                b.Margin = new Thickness(0, 0, 4, 0);
                b.Click += (_, _) =>
                {
                    var (at, gesture) = _removed!.Value;
                    _removed = null;
                    _undo?.Stop();
                    _mine.Insert(Math.Min(at, _mine.Count), gesture);
                    _selected = Math.Min(at, _mine.Count - 1);
                    Persist();
                    ShowAll();
                };
                r.Children.Add(b);
                rows.Children.Add(r);
            }

            if (_mine.Count == 0 && _removed is null)
            {
                var none = Ui.Text("No gestures yet", 13, "dim");
                none.Margin = new Thickness(20, 10, 0, 0);
                rows.Children.Add(none);
            }
            for (int i = 0; i < _mine.Count; i++)
            {
                if (_removed?.At == i)
                    Undo();
                int at = i;
                Gesture m = _mine[i];
                var row = Row(i, new GestureArt(m.Takes[0], 36, 26).Tile(), m.Name, FingerWords(m.Fingers), m.On, v =>
                {
                    _mine[at] = _mine[at] with { On = v };
                    Persist();
                });
                if (!pressDraw && NeedsPressDraw(m.Fingers))
                {
                    // Windows takes 3 and 4 fingers: without Firm Press, then Draw this one can't run
                    row.Opacity = 0.45;
                    ToolTipService.SetToolTip(row, $"Windows uses {m.Fingers} fingers: set Draw to After lifting");
                }
                else if (!firmOn && m.Takes[0].Firm)
                {
                    // starts with a firm press, and Firm press is off: a firm press is a click then (user 2026-12-16)
                    row.Opacity = 0.45;
                    ToolTipService.SetToolTip(row, "Needs Firm press on");
                }
                rows.Children.Add(row);
            }
            if (_removed is { } gone && gone.At >= _mine.Count)
                Undo();
            g.Children.Add(Ui.At(scroll, 1));

            var addRow = new Grid { Height = 36, Margin = new Thickness(8, 0, 8, 10) };
            var add = new Pressable("Add gesture") { CornerRadius = new CornerRadius(7), Hover = "selection" };
            add.Pressed += () => Edit(-1);
            addRow.Children.Add(add);
            var plus = Lucide.Icon("plus", 16, "dim");
            plus.HorizontalAlignment = HorizontalAlignment.Left;
            plus.Margin = new Thickness(22, 0, 0, 0);
            plus.IsHitTestVisible = false;
            addRow.Children.Add(plus);
            var words = Ui.Text("Add gesture", 13, "dim");
            words.Margin = new Thickness(58, 0, 0, 0);
            addRow.Children.Add(words);
            g.Children.Add(Ui.At(addRow, 2));
            Put(_listHost, Ui.Card(g));
            if (picked is not null)
                scroll.SizeChanged += (_, _) => picked.StartBringIntoView(new BringIntoViewOptions { AnimationDesired = false });   // also once the settings under it took their room
        }

        private void Pick(int i)
        {
            _selected = i;
            ShowAll();
            _art?.Play();
        }

        private void Remove()
        {
            int at = _selected;
            _removed = (at, _mine[at]);
            _mine.RemoveAt(at);
            _selected = Math.Min(at, _mine.Count - 1);   // the next one; none left: the firm press
            Persist();
            ShowAll();
            _undo?.Stop();
            _undo = DispatcherQueue.CreateTimer();
            _undo.Interval = TimeSpan.FromMilliseconds(UndoMs);
            _undo.IsRepeating = false;
            _undo.Tick += (_, _) =>
            {
                _removed = null;
                ShowList();
            };
            _undo.Start();
        }

        // ------------------------------------------------------------ the settings under the list

        private void ShowEditor()
        {
            if (_selected == FirmPress)
            {
                var (action, detail) = Settings.Upgraded(Settings.Get(Settings.FirmPressAction, Settings.FirmPressDefault), Settings.Get(Settings.FirmPressShortcut, ""));
                if (action != Settings.FirmPressNothing && (Settings.IsSlide(action) || Array.IndexOf(Settings.GestureActions, action) < 0))
                    action = Settings.FirmPressDefault;
                bool pd = PressDraw, firmOn = Settings.GetBool(Settings.FirmPressOn, false);
                var firm = new List<(string, string?, string?, FrameworkElement)>();
                if (pd)
                {
                    int[] secs = { 1000, 2000, 3000 };
                    var within = Ui.Segmented(new[] { "1 s", "2 s", "3 s" }, Array.IndexOf(secs, Settings.DrawWithinMs), i =>
                    {
                        Settings.Set(Settings.GesturesDrawWithin, secs[i].ToString(System.Globalization.CultureInfo.InvariantCulture));
                        SettingsPage.TellAgent();
                    }, 170);
                    ToolTipService.SetToolTip(within, "Time to start drawing");
                    firm.Add(("Draw within", null, null, within));
                    // where the pill shows, as the number pad's (its Hidden: no pill, the front is still taken)
                    // as the number pad's Pill row: Customize opens the same picker (user 2026-12-14), Where only
                    var pill = Ui.Button("Customize", width: 104);
                    ToolTipService.SetToolTip(pill, PillPicker.Words(gestures: true));
                    pill.Click += (_, _) => PillPicker.Show(pill, () => ToolTipService.SetToolTip(pill, PillPicker.Words(gestures: true)), gestures: true);
                    firm.Add(("Pill", null, null, pill));
                }
                // Nothing: the firm press does nothing of its own (FirmPress.On off)
                string[] choices = new[] { "Nothing" }.Concat(Settings.GestureActions).Where(a => !Settings.IsSlide(a)).ToArray();   // a press doesn't slide
                var actionBox = Ui.Dropdown(action, 170, choices, v =>
                {
                    if (v != action)
                        Settings.Set(Settings.FirmPressShortcut, "");
                    Settings.Set(Settings.FirmPressAction, v);
                    SettingsPage.TellAgent();
                    ShowEditor();
                });
                actionBox.IsEnabled = firmOn;
                firm.Add(("Press alone", null, null, actionBox));
                // the gesture taps' editor, each a tab (Vellum Gestures · Tap back editor, user 2026-12-17); on and off stay
                // on the Tap back page: all off, Customize is dimmed and says where to turn them on
                var tap = Ui.Button("Customize", width: 104);
                TapMoment[] moments = TapBackPanel.GestureMoments;
                bool any = TapMoment.AllOn && moments.Any(m => m.On);
                if (any)
                    tap.Click += (_, _) => TapBackPanel.ShowMoments(tap, moments);
                else
                {
                    tap.Opacity = 0.4;
                    ToolTipService.SetToolTip(tap, "Turn tap back on on the Tap back page");
                }
                if (!firmOn || action == Settings.FirmPressNothing)
                {
                    firm.Add(("Tap back", null, null, tap));   // the card's last row, after Press alone and what it needs
                    Put(_editorHost, Ui.SettingsCard("Firm press", firm.ToArray()));
                    return;
                }
                if (Detail(action, detail, "Firm press", v =>
                {
                    Settings.Set(Settings.FirmPressAction, action);   // Open Calculator becomes Open app when changed here
                    Settings.Set(Settings.FirmPressShortcut, v);
                    SettingsPage.TellAgent();
                }) is { } fd)
                    firm.Add(fd);
                firm.Add(("Tap back", null, null, tap));
                Put(_editorHost, Ui.SettingsCard("Firm press", firm.ToArray()));
                return;
            }
            // what it is, a row for each of the editor's steps; a click opens it there. Nothing is set here: one thing, one
            // place (user 2026-12-16, the card and the editor did the same)
            int at = _selected;
            Gesture g = _mine[at];
            var card = Ui.SettingsCard(g.Name, ("", null, null, new Grid()), ("", null, null, new Grid()), ("", null, null, new Grid()));
            string words = GestureWindow.WordsOf(g.Action, g.Shortcut);
            FrameworkElement? icon = g.Action == "Open app" && AppTarget.Parse(g.Shortcut) is AppTarget app ? AppList.Icon(app) : null;
            string[] said = { FingerWords(g.Fingers), words.Length > 0 ? words : g.Action, Settings.IsSlide(g.Action) ? "By direction" : g.Match };
            for (int k = 0; k < 3; k++)
            {
                int step = k;
                var open = new Pressable($"Edit {new[] { "drawing", "action", "match" }[k]}: {said[k]}")
                {
                    Height = 47, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(8, 48 + k * 56 + 5, 8, 0), CornerRadius = new CornerRadius(7), Hover = "selection",
                };
                open.Pressed += () => Edit(at, step);
                var value = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 0, 10, 0), IsHitTestVisible = false };
                if (k == 1 && icon is not null)
                    value.Children.Add(icon);
                var t = Ui.Text(said[k], 13);
                (t.MaxWidth, t.TextTrimming) = (140, TextTrimming.CharacterEllipsis);
                value.Children.Add(t);
                value.Children.Add(Lucide.Icon("chevron-right", 16, "dim"));
                var label = Ui.Text(new[] { "Drawing", "Action", "Match" }[k], 14);
                label.Margin = new Thickness(12, 0, 0, 0);
                open.Children.Add(label);
                open.Children.Add(value);
                ((Grid)card.Child).Children.Add(open);
            }
            var delete = Ui.IconButton("trash-2", "Remove gesture");
            delete.HorizontalAlignment = HorizontalAlignment.Right;
            delete.VerticalAlignment = VerticalAlignment.Top;
            delete.Margin = new Thickness(0, 8, 12, 0);
            delete.Click += (_, _) => Remove();
            ((Grid)card.Child).Children.Add(delete);
            Put(_editorHost, card);
        }

        /// <summary>How a slide is done, under its name: "up is louder, down is quieter".</summary>
        private static string SlideWords(Gesture g)
        {
            var (one, other) = g.Kind == SlideKind.Round ? ("clockwise", "the other way") : g.SlidesUpright ? ("up", "down") : ("right", "left");
            var (more, less) = g.Action switch
            {
                Settings.PlaybackSlide => ("forward", "back"),
                Settings.BrightnessSlide => ("brighter", "darker"),
                Settings.UndoRedo => ("redo", "undo"),
                _ => ("louder", "quieter"),
            };
            return $"{FingerWords(g.Fingers)}: {one} is {more}, {other} is {less}";
        }

        /// <summary>The row under Action with what it needs: the keys, the app, or the command; null for an action without.</summary>
        private static (string, string?, string?, FrameworkElement)? Detail(string action, string detail, string gesture, Action<string> changed)
        {
            switch (action)
            {
                case "Custom shortcut":
                    return ("Keys", null, null, ShortcutBox(detail, changed));
                case "Open app":
                {
                    AppTarget? t = AppTarget.Parse(detail);
                    Button b = DetailButton(t is null ? null : AppList.Icon(t), t?.Name ?? "Choose", false);
                    b.Click += (_, _) => OpenAppPanel.Show(b, gesture, t, v =>
                    {
                        t = v;
                        changed(v.Format());
                        b.Content = DetailContent(AppList.Icon(v), v.Name, false);
                    });
                    return ("App", null, null, b);
                }
                case "Run command":
                {
                    CommandTarget c = CommandTarget.Parse(detail);
                    Button b = DetailButton(null, c.Command.Length > 0 ? c.Command : "Type it", c.Command.Length > 0);
                    b.Click += (_, _) => CommandPanel.Show(b, gesture, c, v =>
                    {
                        c = v;
                        changed(v.Format());
                        b.Content = DetailContent(null, v.Command.Length > 0 ? v.Command : "Type it", v.Command.Length > 0);
                    });
                    return ("Command", null, null, b);
                }
                default:
                    return null;
            }
        }

        /// <summary>A button 170 wide like a dropdown: the icon, what it is, a chevron right (it opens a panel).</summary>
        private static Button DetailButton(FrameworkElement? icon, string text, bool mono)
        {
            var b = new Button
            {
                Content = DetailContent(icon, text, mono), Width = 170, Height = 32, Padding = new Thickness(12, 0, 12, 0),
                CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), HorizontalContentAlignment = HorizontalAlignment.Stretch,
            };
            Ui.Paint(b, "paper", "edge");
            return b;
        }

        private static Grid DetailContent(FrameworkElement? icon, string text, bool mono)
        {
            // laid out as Ui.Dropdown: the words where a dropdown's are, the chevron 8 after them (no gap where there's no icon)
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            if (icon is not null)
            {
                icon.Margin = new Thickness(0, 0, 8, 0);
                icon.VerticalAlignment = VerticalAlignment.Center;
                g.Children.Add(icon);
            }
            var t = Ui.Text(text, mono ? 12 : 13, font: mono ? "CbMonoFont" : "CbUiFont");
            t.TextTrimming = TextTrimming.CharacterEllipsis;
            ToolTipService.SetToolTip(g, text);
            g.Children.Add(Ui.At(t, 0, 1));
            var chev = Lucide.Icon("chevron-right", 16, "dim");
            chev.Margin = new Thickness(8, 0, 0, 0);
            g.Children.Add(Ui.At(chev, 0, 2));
            return g;
        }

        /// <summary>Firm press or Touch, for three fingers and more (fewer always start with a firm press, as without one they
        /// move the pointer and scroll).</summary>
        internal static Button StartsWith(GestureTake take, Action<bool> picked)
        {
            var b = Ui.Dropdown(take.Firm ? "Firm press" : "Touch", 170, new[] { "Firm press", "Touch" }, v => picked(v == "Firm press"));
            ToolTipService.SetToolTip(b, "Firm press can't happen by accident");
            return b;
        }

        /// <summary>A keys field that records the keys pressed together ("Ctrl+Shift+S", up to 8, see KeyRecorder).</summary>
        internal static Grid ShortcutBox(string saved, Action<string> save)
        {
            var keys = Ui.TextField(saved, 170);
            // the hint ("Press keys") is the box's own text, dimmed, not its placeholder: the placeholder sits a little
            // off the text's line in this box. One brush of our own for every state, so its colour can change live.
            var ink = ((Microsoft.UI.Xaml.Media.SolidColorBrush)Ui.B("text")).Color;
            var dim = ((Microsoft.UI.Xaml.Media.SolidColorBrush)Ui.B("dim")).Color;
            var fg = new Microsoft.UI.Xaml.Media.SolidColorBrush(ink);
            foreach (string state in new[] { "", "PointerOver", "Focused", "Disabled" })
                keys.Resources["TextControlForeground" + state] = fg;
            void Show(string text, string hint)
            {
                keys.Text = text.Length > 0 ? text : hint;
                fg.Color = text.Length > 0 ? ink : dim;
                keys.Select(0, 0); // the start shows when the box is too narrow (8 keys), the rest in the tooltip
                ToolTipService.SetToolTip(keys, (text.Length > 0 ? text + "\n" : "") + "Click, then press the keys");
            }
            Show(saved, "Press keys");
            keys.IsReadOnly = true; // recorded, not typed
            keys.Padding = new Thickness(keys.Padding.Left, keys.Padding.Top, 30, keys.Padding.Bottom);   // clear of ×
            // × in the box: no shortcut (only while there is one and the box isn't recording)
            var clear = Ui.IconButton("x", "Clear the shortcut");
            clear.Width = clear.Height = 24;
            clear.HorizontalAlignment = HorizontalAlignment.Right;
            clear.VerticalAlignment = VerticalAlignment.Center;
            clear.Margin = new Thickness(0, 0, 4, 0);
            ToolTipService.SetToolTip(clear, "Clear the shortcut");
            void ShowClear() => clear.Visibility = saved.Length > 0 && !KeyRecorder.Recording ? Visibility.Visible : Visibility.Collapsed;
            var box = new Grid { Width = 170, VerticalAlignment = VerticalAlignment.Center };
            box.Children.Add(keys);
            box.Children.Add(clear);

            // cancel: a click anywhere outside the box, or the app no longer in front; the saved shortcut shows again
            Microsoft.UI.Xaml.Input.PointerEventHandler? outside = null;
            DispatcherTimer? watch = null;
            void Cancel()
            {
                KeyRecorder.Stop();
                if (outside is not null && box.XamlRoot?.Content is UIElement root)
                    root.RemoveHandler(UIElement.PointerPressedEvent, outside);
                outside = null;
                watch?.Stop();
                watch = null;
                Show(saved, "Press keys"); // keys pressed but not all let go aren't kept
                ShowClear();
            }
            void Record()
            {
                if (KeyRecorder.Recording)
                    return;
                Show("", "Press keys");
                if (box.XamlRoot?.Content is UIElement root)
                {
                    outside = (_, e) =>
                    {
                        var at = e.GetCurrentPoint(box).Position;
                        if (at.X < 0 || at.Y < 0 || at.X > box.ActualWidth || at.Y > box.ActualHeight)
                            Cancel();
                    };
                    root.AddHandler(UIElement.PointerPressedEvent, outside, true);
                }
                watch = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
                watch.Tick += (_, _) =>
                {
                    if (!KeyRecorder.AppInFront)
                        Cancel();
                };
                watch.Start();
                KeyRecorder.Start(shown => Show(shown, ""), done =>
                {
                    Cancel(); // the hook is done; take off the click and app watches
                    saved = KeyNames.Join(done); // whatever was pressed, Esc and Backspace too (× clears)
                    save(saved);
                    Show(saved, "Press keys");
                    clear.Focus(FocusState.Programmatic); // recorded: leave the box (click it to record again)
                    ShowClear();
                });
                ShowClear();
            }
            keys.GotFocus += (_, _) => Record();
            keys.AddHandler(UIElement.PointerPressedEvent, new Microsoft.UI.Xaml.Input.PointerEventHandler((_, _) => Record()), true);
            keys.LostFocus += (_, _) => Cancel();
            clear.Click += (_, _) =>
            {
                saved = "";
                save(saved);
                Show(saved, "Press keys");
                ShowClear();
            };
            ShowClear();
            return box;
        }

        // ------------------------------------------------------------ the Windows tab

        /// <summary>Draws the Windows tab, unless it already shows what Windows has now.</summary>
        private void ShowWindows()
        {
            var now = (WindowsGestures.Read(3), WindowsGestures.Read(4), WindowsGestures.FourFingerSwitchesDesktops());
            if (_windows.Children.Count > 0 && now == _shown && !_redraw)
                return;
            (_shown, _redraw) = (now, false);
            _windows.Children.Clear();
            _windows.Children.Add(WindowsTab());
        }

        /// <summary>
        /// Two cards side by side, 3 and 4 fingers (a row each 64 high for tap, up, down, left / right, as Windows has them
        /// set: CuttingBoard only reads them, decided 2026-12-14); under them Loop desktops, how it moves, and the way to
        /// Windows' own settings. Loop desktops is greyed out while Windows' 4-finger left and right don't switch desktops.
        /// </summary>
        private Grid WindowsTab()
        {
            const double row = 52;
            var page = Ui.Rows(48 + 5 * row, 16, null);
            var three = Ui.Columns(null, 16, null, 16, null);
            (string Label, string Icon)[] ways = { ("Tap", "pointer"), ("Swipe up", "arrow-up"), ("Swipe down", "arrow-down"), ("Swipe left", "arrow-left"), ("Swipe right", "arrow-right") };
            for (int i = 0; i < 3; i++)
            {
                int fingers = 3 + i;
                var g = new Grid();
                Ui.CardHead(g, $"{fingers} fingers");
                var from = Ui.Text(fingers == 5 ? "Yours to set" : "Windows", 12, "dim");
                from.HorizontalAlignment = HorizontalAlignment.Right;
                from.VerticalAlignment = VerticalAlignment.Top;
                from.Margin = new Thickness(0, 19, 20, 0);
                g.Children.Add(from);
                var w = fingers < 5 ? WindowsGestures.Read(fingers) : default;
                string[] said = { w.Tap, w.Up, w.Down, w.Left, w.Right };
                for (int k = 0; k < ways.Length; k++)
                {
                    FrameworkElement control;
                    if (fingers == 5)
                        control = FiveDropdown(Settings.FiveWays[k], ways[k].Label);
                    else
                    {
                        var v = Ui.Text(said[k], 13);
                        v.TextTrimming = TextTrimming.CharacterEllipsis;
                        v.MaxWidth = 150;
                        v.IsHitTestVisible = true;
                        ToolTipService.SetToolTip(v, said[k].Replace("Shortcut: ", "Custom shortcut "));
                        control = v;
                    }
                    var r = Ui.SettingRow(0, true, ways[k].Label, ways[k].Icon, control);
                    r.Height = row;
                    r.Margin = new Thickness(0, 48 + k * row, 0, 0);
                    g.Children.Add(r);
                }
                three.Children.Add(Ui.At(Ui.Card(g), 0, 2 * i));
            }
            page.Children.Add(three);
            var bottom = Ui.Columns(null, 16, null);
            page.Children.Add(Ui.At(bottom, 2));

            bool ready = WindowsGestures.FourFingerSwitchesDesktops();
            var how = Ui.Segmented(new[] { "Slide", "Instant" }, Settings.LoopDesktopsInstant ? 1 : 0, i =>
            {
                Settings.Set(Settings.LoopDesktopsMode, i == 1 ? "Instant" : "Slide");
                SettingsPage.TellAgent();
            });
            var sw = Ui.Switch(Settings.GetBool(Settings.LoopDesktops, false), v =>
            {
                Settings.SetBool(Settings.LoopDesktops, v);
                SettingsPage.TellAgent();
            });
            if (!ready)
                foreach (FrameworkElement e in new FrameworkElement[] { how, sw })
                {
                    e.Opacity = 0.4;
                    e.IsHitTestVisible = false;
                }
            var open = Ui.Button("Change in Windows", icon: "external-link");
            ToolTipService.SetToolTip(open, "Opens Windows' touchpad settings");
            open.Click += async (_, _) => await global::Windows.System.Launcher.LaunchUriAsync(new Uri("ms-settings:devices-touchpad"));
            bottom.Children.Add(Ui.SettingsCard("Desktops and settings",
                ("Loop desktops", ready ? "Past the last one, back to the first" : "Needs 4-finger left / right to switch desktops", "repeat", sw),
                ("How it moves", "Windows' slide, or at once", "arrow-left-right", how),
                ("Change 3 and 4 fingers", "They are set in Windows", "external-link", open)));

            // every slide's speed and pill, here and in Your gestures; their taps on the Tap back page
            var speed = Ui.Segmented(SlideTarget.Speeds, Array.IndexOf(SlideTarget.Speeds, Settings.SlideSpeed), i =>
            {
                Settings.SlideSpeed = SlideTarget.Speeds[i];
                SettingsPage.TellAgent();
            });
            ToolTipService.SetToolTip(speed, "How far your fingers go: from silent to full, from dark to full, or across a video");
            var pill = Ui.Button("Customize", width: 104);
            ToolTipService.SetToolTip(pill, PillPicker.Words(gestures: true));
            pill.Click += (_, _) => PillPicker.Show(pill, () => ToolTipService.SetToolTip(pill, PillPicker.Words(gestures: true)), gestures: true);
            var taps = Ui.Button("Open", width: 72);
            taps.Click += (_, _) => Go?.Invoke("tapback");
            var card = Ui.SettingsCard("Slides",
                ("Speed", "How far your fingers go", "gauge", speed),
                ("Pill", "Where the level or the time shows", "panel-bottom", pill),
                ("Tap back", $"Every {TapMoment.Every(Settings.VolumeSlide)}%, playback every {TapMoment.Every(Settings.PlaybackSlide)} s", "vibrate", taps));
            var all = Ui.Text("The same for every slide", 12, "dim");
            all.HorizontalAlignment = HorizontalAlignment.Right;
            all.VerticalAlignment = VerticalAlignment.Top;
            all.Margin = new Thickness(0, 19, 20, 0);
            ((Grid)card.Child).Children.Add(all);
            bottom.Children.Add(Ui.At(card, 0, 2));
            return page;
        }

        /// <summary>
        /// A five-finger way's action: Nothing, or any action (the tap no slide). A slide goes on both ways of its
        /// direction; another action on one way of a slide frees the other. Open app, Run command and Custom shortcut
        /// open their panel; once set, Change… opens it again.
        /// </summary>
        private Button FiveDropdown(string way, string name)
        {
            var (action, detail) = Settings.Five(way);
            string other = way switch { "Up" => "Down", "Down" => "Up", "Left" => "Right", "Right" => "Left", _ => "" };
            void Set(string a, string d)
            {
                var (was, _) = Settings.Five(way);
                Settings.SetFive(way, a, d);
                if (other.Length > 0 && Settings.IsSlide(a))
                    Settings.SetFive(other, a, d);   // a slide has both ways
                else if (other.Length > 0 && Settings.IsSlide(was))
                    Settings.SetFive(other, "", "");
                SettingsPage.TellAgent();
                _redraw = true;
                ShowWindows();
            }
            var b = ActionDropdown(action, detail, $"5 fingers, {name.ToLowerInvariant()}",
                Settings.GestureActions.Where(a => way != "Tap" || !Settings.IsSlide(a)), nothing: true, 120, Set);   // "Swipe down" fits beside it
            if (Settings.IsSlide(action))
                ToolTipService.SetToolTip(b, $"{action}: both ways, the other row follows");
            return b;
        }

        /// <summary>
        /// An action to pick (the Swipes tab's five fingers, a zone): Nothing (when <paramref name="nothing"/>), then
        /// <paramref name="actions"/>. Open app, Run command and Custom shortcut open their panel for the detail; once
        /// set, Change… opens it again. A slide is named by itself ("Volume"), the row says it swipes.
        /// </summary>
        /// <param name="set">The action picked and its detail ("" none; a slide's default speed).</param>
        internal static Button ActionDropdown(string action, string detail, string gesture, IEnumerable<string> actions, bool nothing, double width, Action<string, string> set)
        {
            string shown = action.Length == 0 ? "Nothing" : action switch
            {
                "Open app" when AppTarget.Parse(detail) is AppTarget t => t.Name,
                "Run command" when detail.Length > 0 => CommandTarget.Parse(detail).Command,
                "Custom shortcut" when detail.Length > 0 => detail,
                _ when Settings.IsSlide(action) => action.Replace(" slide", ""),   // the row says it swipes (user 2026-12-15: "Volume sl…")
                _ => action,
            };
            bool needs = action is "Open app" or "Run command" or "Custom shortcut";
            var choices = (needs ? new[] { "Change" } : Array.Empty<string>()).Concat(nothing ? new[] { "Nothing" } : Array.Empty<string>())
                .Concat(actions).ToArray();
            Button? b = null;
            void Ask(string a)
            {
                switch (a)
                {
                    case "Open app":
                        OpenAppPanel.Show(b!, gesture, a == action ? AppTarget.Parse(detail) : null, t => set(a, t.Format()));
                        break;
                    case "Run command":
                        CommandPanel.Show(b!, gesture, CommandTarget.Parse(a == action ? detail : ""), t => set(a, t.Format()));
                        break;
                    default:
                        TapBackPanel.ShowPanel(b!, 170, 40, _ => ShortcutBox(a == action ? detail : "", v => set(a, v)));
                        break;
                }
            }
            b = Ui.Dropdown(shown, width, choices, v =>
            {
                if (v == "Change")
                    Ask(action);
                else if (v is "Open app" or "Run command" or "Custom shortcut")
                    Ask(v);
                else if (v != (action.Length == 0 ? "Nothing" : action))
                    set(v == "Nothing" ? "" : v, Settings.IsSlide(v) ? new SlideTarget("Normal", true).Format() : "");
            });
            ToolTipService.SetToolTip(b, action == "Custom shortcut" ? $"Custom shortcut {shown}" : Settings.IsSlide(action) ? action : shown);
            return b;
        }

        /// <summary>
        /// Once: the five-finger straight slides recorded before the Swipes tab move into it (user 2026-12-14), so they
        /// keep working and the list keeps only shapes.
        /// </summary>
        private void MoveFive()
        {
            if (Settings.Get("Five.Moved", "") == "1")
                return;
            bool moved = false;
            foreach (Gesture g in _mine.ToList())
            {
                if (g.Fingers != 5 || g.Firm || !g.Slides || g.Kind != SlideKind.Straight)
                    continue;
                var (one, two) = g.SlidesUpright ? ("Up", "Down") : ("Right", "Left");
                if (Settings.Five(one).Action.Length > 0)
                    continue;
                Settings.SetFive(one, g.Action, g.Shortcut);
                Settings.SetFive(two, g.Action, g.Shortcut);
                _mine.Remove(g);
                moved = true;
            }
            Settings.Set("Five.Moved", "1");
            if (moved)
            {
                _selected = FirmPress;
                Persist();
            }
        }
    }
}
