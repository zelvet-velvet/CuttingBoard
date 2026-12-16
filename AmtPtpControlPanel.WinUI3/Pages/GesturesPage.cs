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
    /// are recorded here, on the same page: three takes, then a name and an action. Removing is at once, with Undo in its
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
        private const int UndoMs = 6000, LiftMs = 150;
        private const float SameMost = 0.3f;   // takes further apart than this aren't the same gesture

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

        // recording: the gesture being made (its takes so far), or recorded again (_again: its place in the list)
        private sealed class Draft
        {
            public string Name = "", Action = "", Shortcut = "", Match = "Normal";
            public int Again = -1;
            public bool On = true;
            public readonly List<GestureTake> Takes = new();
        }
        private Draft? _draft;
        private string? _warning;      // what was wrong with the last go
        private TouchpadReader? _reader;
        private readonly GestureCapture _capture = new();
        private LiveArt _live = new();   // a new one per take: moving it to the new card could end the app (see _right)
        private bool _firm, _dirty;
        private bool _ready;           // the finger that clicked Add gesture has lifted
        private float _moved;          // how far a finger went without a firm press, of the surface
        private (int Id, float X, float Y)? _from;
        private int _most;             // the most fingers of this touch
        private long _lastMs;
        private TouchFrame? _last;
        private Button? _save;

        // the Windows tab, drawn again when one is changed in Windows while the page is open
        private readonly Grid _windows = new();
        private WindowsGesturesWatch? _watch;
        private (WindowsGestures.Row, WindowsGestures.Row, bool) _shown;
        private bool _redraw;

        public GesturesPage(bool windows = true) : base("Gestures", windows ? WindowsSub : YoursSub)
        {
            _windowsTab = windows;
            MoveFive();
            // recording, the trackpad moves no pointer: Esc is the way out
            var esc = new Microsoft.UI.Xaml.Input.KeyboardAccelerator { Key = global::Windows.System.VirtualKey.Escape };
            esc.Invoked += (_, e) =>
            {
                if (_draft is null)
                    return;
                e.Handled = true;
                CancelDraft();
            };
            KeyboardAccelerators.Add(esc);
            KeyboardAcceleratorPlacementMode = Microsoft.UI.Xaml.Input.KeyboardAcceleratorPlacementMode.Hidden;
            _right.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            _right.RowDefinitions.Add(new RowDefinition { Height = new GridLength(16) });
            _right.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            _right.Children.Add(_listHost);
            _right.Children.Add(Ui.At(_editorHost, 2));
            Show();
        }

        public override void Leave()
        {
            StopRecording();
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
                _draft = null;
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
        private static bool PressDraw => Settings.GetBool(Settings.GesturesPressDraw, false);
        private const string PressDrawName = "Firm Press, then Draw";

        /// <summary>A gesture that can only run after a firm press: 3 or 4 fingers while Windows uses that many.</summary>
        private static bool NeedsPressDraw(int fingers) => WindowsGestures.Uses(fingers);

        private void ShowPad()
        {
            _art?.Stop();
            _art = null;
            if (_draft is Draft d && d.Takes.Count < 3)
            {
                ShowRecording(d);
                return;
            }
            GestureTake? take = _draft is Draft done ? done.Takes[^1] : _selected >= 0 ? _mine[_selected].Takes[0] : null;
            _art = new GestureArt(take, PadW, PadH);
            Put(_padHost, PadHead(take is null ? PressDraw ? PressDrawName : "Firm press" : _draft is Draft n ? n.Name.Length > 0 ? n.Name : "New gesture" : _mine[_selected].Name,
                take is null ? PressDraw ? "Press firmly, lift, then draw any gesture with 1 to 5 fingers" : "1 finger, pressed harder than a click"
                : $"{FingerWords(take.Fingers)}, {(!take.Firm ? "starts on touch" : take.Fingers == 2 ? "starts with a click" : "starts with a firm press")}, {Math.Max(0.1, take.Ms / 1000.0).ToString("0.0", System.Globalization.CultureInfo.CurrentCulture)} s",
                _art, take));
        }

        private Border PadHead(string title, string sub, GestureArt art, GestureTake? take)
        {
            FrameworkElement? play = null;
            if (take is { Still: false })
            {
                var b = Ui.Button("Play", icon: "play");
                ToolTipService.SetToolTip(b, "The fingers move as you recorded it, at that speed");
                b.Click += (_, _) => art.Play();
                play = b;
            }
            if (_draft is Draft d)
            {
                string? like = Clash(d);
                return PadCard(title, like is null ? sub : like, Pad(art.Drawing), Retake(d), SaveCancel(), play, warn: like is not null);
            }
            FrameworkElement left;
            if (take is null)
            {
                var how = Ui.Button("Set how hard", icon: "gauge");
                ToolTipService.SetToolTip(how, "The firm press line on the Click page's Try it");
                how.Click += (_, _) => Go?.Invoke("click");
                left = how;
            }
            else
            {
                var again = Ui.Button("Record again", icon: "rotate-ccw");
                ToolTipService.SetToolTip(again, "Three new takes; its name and action stay");
                again.Click += (_, _) =>
                {
                    Gesture g = _mine[_selected];
                    Record(new Draft { Name = g.Name, Action = g.Action, Shortcut = g.Shortcut, Match = g.Match, On = g.On, Again = _selected });
                };
                left = again;
            }
            // recorded before Windows took these fingers, or Windows' gestures turned back on since
            bool windows = take is not null && WindowsGestures.Uses(take.Fingers);
            if (windows)
                sub = $"Windows uses {take!.Fingers} fingers too, so both may run. Record again with 1, 2 or 5";
            if (!windows && take is not null && _mine[_selected].Slides)
                sub = SlideWords(_mine[_selected]);
            string? slide = take is null ? null : SlideOver(take, _selected);
            if (!windows && slide is not null)
                sub = $"{slide} slides with these fingers, so this one won't run";
            return PadCard(title, sub, Pad(art.Drawing), left, null, play, warn: windows || slide is not null);
        }

        // ------------------------------------------------------------ recording

        private void Record(Draft d)
        {
            _removed = null;
            _undo?.Stop();
            _draft = d;
            _warning = null;
            d.Takes.Clear();
            if (_reader is null && ShellWindow.Hwnd != IntPtr.Zero)
            {
                _reader = new TouchpadReader();
                _reader.FrameReceived += OnFrame;
                _reader.Start(ShellWindow.Hwnd);
                SettingsPage.TellAgentRecording(ShellWindow.Hwnd);
                TouchpadGestures.Claim(true);   // Windows' own 3-, 4- and 5-finger gestures wait meanwhile
                Microsoft.UI.Xaml.Media.CompositionTarget.Rendering += OnTick;   // each refresh of the screen
            }
            _capture.Reset();
            _firm = _ready = false;
            _from = null;
            _moved = 0;
            _last = null;
            ShowAll();
        }

        private void StopRecording()
        {
            if (_reader is null)
                return;
            Microsoft.UI.Xaml.Media.CompositionTarget.Rendering -= OnTick;
            _reader.FrameReceived -= OnFrame;
            _reader.Dispose();
            _reader = null;
            SettingsPage.TellAgentRecording(IntPtr.Zero);
            TouchpadGestures.Claim(false);
        }

        private static long Now => Environment.TickCount64;

        /// <summary>
        /// Every frame while recording, read as the agent reads it: one or two fingers count from a firm press on (before it
        /// they move the pointer, to Cancel too), three and more from touching down.
        /// </summary>
        private void OnFrame(TouchFrame f)
        {
            if (!KeyRecorder.AppInFront)
                return;   // another app is in front: the trackpad works there as always
            var now = new List<(int Id, float X, float Y)>();
            int pressure = 0;
            foreach (TouchContact c in f.Contacts)
                if (c.Tip && !c.IsPalm)
                {
                    now.Add((c.Id, (float)c.X, (float)c.Y));
                    pressure = Math.Max(pressure, c.Pressure);
                }
            _last = f;
            _dirty = true;
            if (now.Count == 0)
            {
                Lifted();
                return;
            }
            _lastMs = Now;
            if (!_ready)
                return;   // still the click that started it
            _firm |= f.ButtonDown && (now.Count == 2 || pressure >= Settings.FirmThreshold);   // two fingers: a click will do, as in the agent
            _most = Math.Max(_most, now.Count);
            if (_firm || now.Count >= 3 || _capture.Fingers >= 3)
                _capture.Frame(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(now), _firm, Now);
            else if (_from is { } from && now.FirstOrDefault(c => c.Id == from.Id) is { X: > 0 } at)
                _moved = Math.Max(_moved, Math.Abs(at.X - from.X) + Math.Abs(at.Y - from.Y));
            else
                _from = now[0];
        }

        private void OnTick(object? sender, object e)
        {
            if (_last is not null && Now - _lastMs > LiftMs)
                Lifted();   // the trackpad doesn't always report the last finger gone
            if (!_dirty)
                return;
            _dirty = false;
            _live.Show(_capture, _last);
        }

        /// <summary>The fingers lifted: a take, if it was one and it is like those before it.</summary>
        private void Lifted()
        {
            _last = null;
            _firm = false;
            _dirty = true;
            _ready = true;
            int most = _most;
            _most = 0;
            bool drew = _moved > 0.06f && !_capture.Active;
            _from = null;
            _moved = 0;
            if (drew && _draft is { Takes.Count: < 3 })
            {
                _warning = most == 2 ? "Click with both fingers first, keep them down, then draw" : "Press hard first, keep it down, then draw";
                ShowPad();
                return;
            }
            if (_draft is not Draft d || d.Takes.Count >= 3 || !_capture.Active || _capture.Finish() is not GestureTake go)
                return;
            if (go is { Fingers: 1, Still: true })
                _warning = "Keep pressing as you draw: that was only a press";
            else if (!PressDraw && WindowsGestures.Uses(go.Fingers))
                _warning = $"Windows uses {go.Fingers} fingers for its own swipes. Use 1, 2 or 5 fingers";
            else if (d.Takes.Count > 0 && d.Takes[0].Fingers != go.Fingers)
                _warning = $"That was {FingerWords(go.Fingers)}, take 1 had {d.Takes[0].Fingers}. Once more";
            else if (d.Takes.Count > 0 && d.Takes[0].Firm != go.Firm)
                _warning = d.Takes[0].Firm ? d.Takes[0].Fingers == 2 ? "Take 1 started with a click. Once more" : "Take 1 started with a firm press. Once more" : "Take 1 started without a firm press. Once more";
            else if (d.Takes.Count > 0 && !(GestureTake.Difference(d.Takes[0], go) < SameMost))
                _warning = "Not like take 1. Once more";
            else
            {
                _warning = null;
                d.Takes.Add(go);
            }
            if (d.Takes.Count == 3)
                StopRecording();
            ShowPad();
            if (d.Takes.Count == 3)
                ShowEditor();
        }

        private void ShowRecording(Draft d)
        {
            string sub = _warning ?? (d.Takes.Count == 0 ? PressDraw ? "Do it three times, with 1 to 5 fingers" : "Use 1, 2 or 5 fingers. 1: press hard and draw. 2: click and draw" : d.Takes.Count == 1 ? "Good. Now the same again" : "Once more");
            _live = new LiveArt();
            Put(_padHost, PadCard(d.Again >= 0 ? d.Name : "New gesture", sub, Pad(_live.Drawing), Takes(d), Cancel("Cancel [ Esc ]"), Ui.Status("Recording", "circle-dot", "loud"), warn: _warning is not null));
        }

        private StackPanel Takes(Draft d)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            for (int i = 0; i < 3; i++)
                row.Children.Add(i < d.Takes.Count ? Ui.Status($"Take {i + 1}", "circle-check", "good")
                    : i == d.Takes.Count ? _warning is null ? Ui.Status($"Take {i + 1}", "circle-dot", "accent") : Ui.Status($"Take {i + 1}", "rotate-ccw", "warn")
                    : Ui.Status($"Take {i + 1}", "circle", "dim"));
            return row;
        }

        private void CancelDraft()
        {
            StopRecording();
            _draft = null;
            ShowAll();
        }

        private Button Cancel(string label)
        {
            var b = Ui.Button(label);
            b.Click += (_, _) => CancelDraft();
            return b;
        }

        /// <summary>Three takes are done: throws them away and records again, the name and action stay.</summary>
        private Button Retake(Draft d)
        {
            var b = Ui.Button("Record again", icon: "rotate-ccw");
            b.Click += (_, _) => Record(d);
            return b;
        }

        private StackPanel SaveCancel()
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            _save = Ui.Button("Save", primary: true, icon: "check", width: 84);
            _save.Click += (_, _) => SaveDraft();
            row.Children.Add(Cancel("Cancel"));
            row.Children.Add(_save);
            ShowSave();
            return row;
        }

        private void ShowSave()
        {
            if (_save is null || _draft is not Draft d)
                return;
            bool ready = d.Action switch
            {
                "" => false,
                "Open app" => AppTarget.Parse(d.Shortcut) is not null,
                "Run command" => CommandTarget.Parse(d.Shortcut).Command.Length > 0,
                "Custom shortcut" => KeyNames.Parse(d.Shortcut).Length > 0,
                _ when Settings.IsSlide(d.Action) => d.Takes.Count == 3 && Gesture.KindOf(d.Takes) != SlideKind.None,
                _ => true,
            };
            _save.IsEnabled = d.Takes.Count == 3 && ready;
            ToolTipService.SetToolTip(_save, d.Takes.Count < 3 ? "After three takes" : d.Action.Length == 0 ? "Pick its action first"
                : !ready ? d.Action switch { "Open app" => "Pick the app first", "Run command" => "Type the command first", _ when Settings.IsSlide(d.Action) => "A slide needs a straight swipe or a circle: record again", _ => "Record the keys first" } : null);
        }

        private void SaveDraft()
        {
            if (_draft is not { Takes.Count: 3 } d || d.Action.Length == 0)
                return;
            var g = new Gesture(d.Name.Length > 0 ? d.Name : NextName(), d.Action, d.Shortcut, d.On, d.Match, d.Takes.ToArray());
            if (d.Again >= 0)
                _mine[_selected = d.Again] = g;
            else
            {
                _mine.Add(g);
                _selected = _mine.Count - 1;
            }
            _draft = null;
            Persist();
            ShowAll();
        }

        private string NextName()
        {
            int n = _mine.Count + 1;
            while (_mine.Any(g => g.Name == $"Gesture {n}"))
                n++;
            return $"Gesture {n}";
        }

        /// <summary>The slide that has this take's fingers and direction for itself; null for none.</summary>
        private string? SlideOver(GestureTake t, int but)
        {
            for (int i = 0; i < _mine.Count; i++)
                if (i != but && _mine[i].On && _mine[i].SlideTakes(t))
                    return _mine[i].Name;
            return null;
        }

        /// <summary>A warning when another gesture, or Windows, would answer to the one just recorded too; null for none.</summary>
        private string? Clash(Draft d)
        {
            if (SlideOver(d.Takes[0], d.Again) is string slide)
                return $"{slide} slides with these fingers, so this one won't run";
            string? like = Like(d);
            return like is null ? null : $"Looks like {like}: either may run";
        }

        private string? Like(Draft d)
        {
            for (int i = 0; i < _mine.Count; i++)
                if (i != d.Again && d.Takes.Any(t => _mine[i].Difference(t) is float x && x <= _mine[i].Limit))
                    return _mine[i].Name;
            return WindowsGestures.Uses(d.Takes[0].Fingers) ? $"Windows' own {d.Takes[0].Fingers}-finger gestures" : null;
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
                if (_draft is null && _selected != FirmPress)
                    Pick(FirmPress);
            };
            g.Children.Add(head);
            Ui.CardHead(g, PressDrawName, "Starts every gesture");
            var headOn = Ui.Switch(PressDraw, v =>
            {
                Settings.SetBool(Settings.GesturesPressDraw, v);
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
            if (_draft is not null)
                head.IsHitTestVisible = headOn.IsHitTestVisible = false;
            var rows = new StackPanel { Spacing = 4 };
            var scroll = Ui.StopAtEnds(new ScrollViewer { Content = rows, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(0, 10, 0, 0) });
            bool pressDraw = PressDraw;
            FrameworkElement? picked = null;
            FrameworkElement Row(int i, UIElement art, string name, string fingers, bool on, Action<bool> switched)
            {
                var r = new Grid { Height = 36, Margin = new Thickness(8, 0, 8, 0) };
                var open = new Pressable(name) { CornerRadius = new CornerRadius(7), Fill = _draft is null && i == _selected ? "selection" : null, Hover = "selection" };
                open.Pressed += () =>
                {
                    if (_draft is null && _selected != i)
                        Pick(i);
                };
                r.Children.Add(open);
                var line = Ui.Columns(8, 36, 10, null, 12, 10, 4, 44, 14, 36, 12);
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
                if (_draft is not null)
                    r.Opacity = 0.5;
                r.IsHitTestVisible = _draft is null;
                if (i == _selected)
                    picked = r;
                return r;
            }
            void Undo()
            {
                var r = new Grid { Height = 36, Margin = new Thickness(8, 0, 8, 0) };
                var t = Ui.Text($"{_removed!.Value.Gesture.Name} removed", 13, "dim");
                t.TextTrimming = TextTrimming.CharacterEllipsis;
                t.Margin = new Thickness(54, 0, 90, 0);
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
                if (!pressDraw && _draft is null && NeedsPressDraw(m.Fingers))
                {
                    // Windows takes 3 and 4 fingers: without Firm Press, then Draw this one can't run
                    row.Opacity = 0.45;
                    ToolTipService.SetToolTip(row, $"Needs {PressDrawName}: Windows uses {m.Fingers} fingers for its own gestures");
                }
                rows.Children.Add(row);
            }
            if (_removed is { } gone && gone.At >= _mine.Count)
                Undo();
            g.Children.Add(Ui.At(scroll, 1));

            var addRow = new Grid { Height = 36, Margin = new Thickness(8, 0, 8, 10) };
            var add = new Pressable("Add gesture") { CornerRadius = new CornerRadius(7), Hover = "selection", Fill = _draft is { Again: < 0 } ? "selection" : null };
            add.Pressed += () =>
            {
                if (_draft is null)
                    Record(new Draft());
            };
            addRow.Children.Add(add);
            var plus = Lucide.Icon(_draft is { Again: < 0 } ? "circle-dot" : "plus", 16, _draft is { Again: < 0 } ? "loud" : "dim");
            plus.HorizontalAlignment = HorizontalAlignment.Left;
            plus.Margin = new Thickness(18, 0, 0, 0);
            plus.IsHitTestVisible = false;
            addRow.Children.Add(plus);
            var words = Ui.Text(_draft is { Again: < 0 } ? "New gesture" : "Add gesture", 13, _draft is { Again: < 0 } ? "text" : "dim");
            words.Margin = new Thickness(54, 0, 0, 0);
            addRow.Children.Add(words);
            if (_draft is { Again: >= 0 })
                addRow.Opacity = 0.5;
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
            if (_draft is Draft d)
            {
                var make = new List<(string, string?, string?, FrameworkElement)>
                {
                    ("Name", null, null, NameBox(d.Name, NextName(), v => d.Name = v)),
                    ("Action", null, null, Ui.Dropdown(d.Action.Length > 0 ? d.Action : "Choose…", 170, ActionsFor(d.Takes), v =>
                    {
                        if (v != d.Action)
                            d.Shortcut = "";
                        d.Action = v;
                        ShowSave();
                        ShowEditor();
                    })),
                };
                if (Detail(d.Action, d.Shortcut, d.Name.Length > 0 ? d.Name : NextName(), v =>
                {
                    d.Shortcut = v;
                    ShowSave();
                }) is { } dd)
                    make.Add(dd);
                if (d.Takes.Count == 3 && d.Takes[0].Fingers >= 3)
                    make.Add(("Starts with", null, null, StartsWith(d.Takes[0], firm =>
                    {
                        for (int i = 0; i < d.Takes.Count; i++)
                            d.Takes[i] = d.Takes[i] with { Firm = firm };
                        ShowPad();
                    })));
                if (!Settings.IsSlide(d.Action))   // a slide goes by fingers and direction, not by shape
                    make.Add(("Match", null, null, MatchPick(d.Match, v => d.Match = v)));
                Put(_editorHost, Ui.SettingsCard("When it matches", make.ToArray()));
                return;
            }
            if (_selected == FirmPress)
            {
                var (action, detail) = Settings.Upgraded(Settings.Get(Settings.FirmPressAction, Settings.FirmPressDefault), Settings.Get(Settings.FirmPressShortcut, ""));
                if (Settings.IsSlide(action) || Array.IndexOf(Settings.GestureActions, action) < 0)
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
                    ToolTipService.SetToolTip(within, "How long you have to start a gesture once the firm press is let go. Once you start moving, you can finish it");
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
                firm.Add((pd ? "No gesture" : "Action", null, null, Ui.Dropdown(firmOn ? action : "Nothing", 170, choices, v =>
                {
                    Settings.SetBool(Settings.FirmPressOn, v != "Nothing");
                    if (v != "Nothing")
                    {
                        if (v != action)
                            Settings.Set(Settings.FirmPressShortcut, "");
                        Settings.Set(Settings.FirmPressAction, v);
                    }
                    SettingsPage.TellAgent();
                    ShowEditor();
                })));
                if (!firmOn)
                {
                    Put(_editorHost, Ui.SettingsCard(pd ? PressDrawName : "Firm press", firm.ToArray()));
                    return;
                }
                if (Detail(action, detail, "Firm press", v =>
                {
                    Settings.Set(Settings.FirmPressAction, action);   // Open Calculator becomes Open app when changed here
                    Settings.Set(Settings.FirmPressShortcut, v);
                    SettingsPage.TellAgent();
                }) is { } fd)
                    firm.Add(fd);
                Put(_editorHost, Ui.SettingsCard(pd ? PressDrawName : "Firm press", firm.ToArray()));
                return;
            }
            int at = _selected;
            void Change(Func<Gesture, Gesture> f)
            {
                if (at >= _mine.Count)
                    return;
                _mine[at] = f(_mine[at]);
                Persist();
            }
            Gesture g = _mine[at];
            var rows = new List<(string, string?, string?, FrameworkElement)>
            {
                ("Name", null, null, NameBox(g.Name, g.Name, v =>
                {
                    if (v.Length == 0 || at >= _mine.Count || v == _mine[at].Name)
                        return;
                    Change(m => m with { Name = v });
                    if (_draft is null && _selected == at)
                        ShowAll();
                })),
                ("Action", null, null, Ui.Dropdown(g.Action, 170, ActionsFor(g.Takes), v =>
                {
                    Change(m => m with { Action = v, Shortcut = v == m.Action ? m.Shortcut : "" });
                    ShowEditor();
                    ShowPad();   // a slide can keep others from running
                })),
            };
            if (Detail(g.Action, g.Shortcut, g.Name, v => Change(m => m with { Shortcut = v })) is { } gd)
                rows.Add(gd);
            if (g.Fingers >= 3)   // one and two fingers always start with a firm press: nothing to pick
                rows.Add(("Starts with", null, null, StartsWith(g.Takes[0], firm =>
            {
                Change(m => m with { Takes = m.Takes.Select(t => t with { Firm = firm }).ToArray() });
                ShowPad();
            })));
            if (!Settings.IsSlide(g.Action))
                rows.Add(("Match", null, null, MatchPick(g.Match, v => Change(m => m with { Match = v }))));
            var card = Ui.SettingsCard(g.Name, rows.ToArray());
            var delete = Ui.IconButton("trash-2", "Remove gesture");
            delete.HorizontalAlignment = HorizontalAlignment.Right;
            delete.VerticalAlignment = VerticalAlignment.Top;
            delete.Margin = new Thickness(0, 8, 12, 0);
            delete.Click += (_, _) => Remove();
            ((Grid)card.Child).Children.Add(delete);
            Put(_editorHost, card);
        }

        /// <summary>What these takes can run: the slides only for a straight swipe or a round shape (none yet: all).</summary>
        private static string[] ActionsFor(IReadOnlyCollection<GestureTake> takes) =>
            takes.Count > 0 && Gesture.KindOf(takes) == SlideKind.None ? Settings.GestureActions.Where(a => !Settings.IsSlide(a)).ToArray() : Settings.GestureActions;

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
                    Button b = DetailButton(t is null ? null : AppList.Icon(t), t?.Name ?? "Choose…", false);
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
                    Button b = DetailButton(null, c.Command.Length > 0 ? c.Command : "Type it…", c.Command.Length > 0);
                    b.Click += (_, _) => CommandPanel.Show(b, gesture, c, v =>
                    {
                        c = v;
                        changed(v.Format());
                        b.Content = DetailContent(null, v.Command.Length > 0 ? v.Command : "Type it…", v.Command.Length > 0);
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

        private static TextBox NameBox(string name, string hint, Action<string> changed)
        {
            var box = Ui.TextField(name, 170);
            box.PlaceholderText = hint;
            box.MaxLength = 24;
            box.LostFocus += (_, _) => changed(box.Text.Trim().Replace("|", ""));
            box.KeyDown += (_, e) =>
            {
                if (e.Key == global::Windows.System.VirtualKey.Enter)
                    changed(box.Text.Trim().Replace("|", ""));
            };
            return box;
        }

        /// <summary>Firm press or Touch, for three fingers and more (fewer always start with a firm press, as without one they
        /// move the pointer and scroll).</summary>
        private static Button StartsWith(GestureTake take, Action<bool> picked)
        {
            var b = Ui.Dropdown(take.Firm ? "Firm press" : "Touch", 170, new[] { "Firm press", "Touch" }, v => picked(v == "Firm press"));
            ToolTipService.SetToolTip(b, "Touch: just do it. Firm press: press harder first, so it can't happen by accident");
            return b;
        }

        private static Border MatchPick(string match, Action<string> picked)
        {
            var s = Ui.Segmented(Gesture.Matches, Array.IndexOf(Gesture.Matches, match), i => picked(Gesture.Matches[i]));
            ToolTipService.SetToolTip(s, "How close it has to be to what you recorded. Strict: when others go off by mistake. Loose: when it doesn't go off");
            return s;
        }

        /// <summary>A keys field that records the keys pressed together ("Ctrl+Shift+S", up to 8, see KeyRecorder).</summary>
        private static Grid ShortcutBox(string saved, Action<string> save)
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
                ToolTipService.SetToolTip(keys, (text.Length > 0 ? text + "\n" : "") + "Click, then press the keys together and let go (any keys, Esc too). Click outside the box to cancel.");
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
                Show("", "Press keys…");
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
                Settings.GestureActions.Where(a => way != "Tap" || !Settings.IsSlide(a)), nothing: true, 150, Set);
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
            var choices = (needs ? new[] { "Change…" } : Array.Empty<string>()).Concat(nothing ? new[] { "Nothing" } : Array.Empty<string>())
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
                if (v == "Change…")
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
