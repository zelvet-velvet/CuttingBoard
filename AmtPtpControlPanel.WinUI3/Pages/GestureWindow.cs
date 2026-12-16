using CuttingBoard.Agent;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using Microsoft.UI.Xaml.Shapes;

namespace AmtPtpControlPanel.WinUI3.Pages
{
    /// <summary>
    /// The Gesture editor, for a new gesture or one in the list (double-click; Vellum Record gesture, Action, Config: option
    /// C, user 2026-12-16): a window in the middle of the app, the rest dimmed. Left the steps and, at their foot, the
    /// gesture taking shape; right one question per step. A step that is done can be opened again; changing something in it
    /// dims the steps after it until they are set again. Its size and its buttons never move; no ×: Cancel or Esc drops it.
    /// The trackpad draws only once asked, by a click on the pad or Space, until the takes are done, Esc, or a while with
    /// no touch: the pointer is never held by itself (user 2026-12-16: it froze whenever it was over the pad).
    /// </summary>
    internal sealed class GestureWindow : Grid
    {
        private const double W = 880, H = 520, RailW = 216, X = RailW + 24, CW = W - X - 24, Y = 88, CH = 348;
        private const int LiftMs = 150, RestMs = 8000;   // no touch for RestMs: the pointer is free again
        private const int FirstMs = 900, NextMs = 550;       // the ring closing in: as it starts, and before each next take
        private const float SameMost = 0.3f;   // takes further apart than this aren't the same gesture
        private static readonly string[] Steps = { "Draw", "Action", "Config" };

        private readonly Grid _root;
        private readonly IReadOnlyList<Gesture> _mine;
        private readonly int _again;           // recorded again: its place in the list; -1: a new one
        private readonly Action<Gesture?> _done;
        private readonly Grid _panel = new() { Width = W, Height = H };

        private int _step;
        private readonly bool[] _set = new bool[3];             // the steps that are done: gone through, and nothing before them changed since
        private readonly GestureTake?[] _slots = new GestureTake?[3];
        private List<GestureTake> _takes => _slots.OfType<GestureTake>().ToList();
        private bool _changed;                 // something to lose
        private long _askedMs;                 // Esc was pressed once with something to lose
        private string _action, _detail, _match;
        private string? _name;                 // typed; null: named after its action
        private bool _on;
        private string? _warning;              // what was wrong with the last go
        private string _find = "";
        private List<AppEntry> _all = new(), _open = new();
        private bool _loaded;                  // the apps are read
        private Grid? _results;
        private TextBlock? _previewName;

        // the trackpad, read while drawing: the takes, or one go to check
        private TouchpadReader? _reader;
        private readonly GestureCapture _capture = new();
        private LiveArt? _live;
        private FrameworkElement? _guide;      // on the empty pad, until a finger draws
        private bool _checking;
        private (string Words, string Color)? _checked;
        private bool _firm, _dirty;
        private bool _down;                    // a finger is on the trackpad
        private bool _held;                    // the trackpad draws: the agent holds the pointer, clicks and scrolling
        private bool _drawing;                 // asked to draw: a click on the pad, or Space
        private bool _go;                      // the ring has closed: draw now
        private long _ringMs;                  // when it began to close
        private int _ringFor = FirstMs;
        private Border? _padFrame;
        private TextBlock? _hint;
        private StackPanel? _say;
        private readonly StackPanel _keys = new() { Orientation = Orientation.Horizontal, Spacing = 18, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        private readonly Grid _keysRoom;       // between Back and Cancel
        private long _lastMs, _startMs;
        private TouchFrame? _last;

        /// <summary>Opens over the whole app window. <paramref name="done"/> gets the gesture, or null when it is dropped.</summary>
        public static GestureWindow? Open(FrameworkElement from, IReadOnlyList<Gesture> mine, int again, int step, Action<Gesture?> done)
        {
            if (from.XamlRoot?.Content is not Grid root)
                return null;
            var w = new GestureWindow(root, mine, again, done) { _step = step };
            Grid.SetRowSpan(w, Math.Max(1, root.RowDefinitions.Count));
            root.Children.Add(w);
            return w;
        }

        private GestureWindow(Grid root, IReadOnlyList<Gesture> mine, int again, Action<Gesture?> done)
        {
            (_root, _mine, _again, _done) = (root, mine, again, done);
            _keysRoom = new Grid { Children = { _keys }, IsHitTestVisible = false };
            Gesture? g = again >= 0 ? mine[again] : null;
            (_name, _action, _detail, _match, _on) = g is null ? (null, "", "", "Normal", true) : (g.Name, g.Action, g.Shortcut, g.Match, g.On);
            if (g is not null)
            {
                for (int i = 0; i < 3; i++)
                    _slots[i] = g.Takes[Math.Min(i, g.Takes.Length - 1)];
                Array.Fill(_set, true);
                if (g.Name == AutoName())
                    _name = null;   // named after its action: a new action names it again
            }
            Background = new SolidColorBrush(global::Windows.UI.Color.FromArgb(0x99, 0, 0, 0));   // takes the clicks too
            TabFocusNavigation = KeyboardNavigationMode.Cycle;
            Children.Add(new Viewbox
            {
                StretchDirection = StretchDirection.DownOnly, Margin = new Thickness(16), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                Child = new Border { Background = Ui.B("tile"), BorderBrush = Ui.B("edge"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(12), Child = _panel },
            });
            KeyboardAcceleratorPlacementMode = KeyboardAcceleratorPlacementMode.Hidden;
            Key(global::Windows.System.VirtualKey.Escape, Escape);
            Key(global::Windows.System.VirtualKey.Enter, () =>
            {
                if (Complete(_step))
                    Next();
            });
            Key(global::Windows.System.VirtualKey.Space, () =>
            {
                if (!Complete(0))
                    Draw(!_drawing);
            }, 0);
            Key(global::Windows.System.VirtualKey.R, () => Redo(Array.FindLastIndex(_slots, t => t is not null)), 0);
            foreach (int i in new[] { 0, 1, 2 })
            {
                Key(global::Windows.System.VirtualKey.Number1 + i, () => Redo(i), 0);
                Key(global::Windows.System.VirtualKey.NumberPad1 + i, () => Redo(i), 0);
            }
            Loaded += (_, _) =>
            {
                Show();
                _ = LoadApps();
            };
        }

        /// <param name="step">Only on this step (-1: on all).</param>
        private void Key(global::Windows.System.VirtualKey key, Action run, int step = -1)
        {
            var k = new KeyboardAccelerator { Key = key };
            k.Invoked += (_, e) =>
            {
                // a panel open over the window (the apps, a command, keys) has the key first
                if ((step >= 0 && step != _step) || XamlRoot is null || VisualTreeHelper.GetOpenPopupsForXamlRoot(XamlRoot).Any(p => p.Child is FlyoutPresenter))
                    return;
                e.Handled = true;
                run();
            };
            KeyboardAccelerators.Add(k);
        }

        /// <summary>Esc, one thing at a time: ends the check, frees the pointer, then drops the gesture (twice when there is something to lose).</summary>
        private void Escape()
        {
            if (_checking)
                EndCheck(null);
            else if (_drawing)
                Draw(false);
            else if (_changed && Now - _askedMs > 3000)
            {
                _askedMs = Now;
                if (_hint is not null)
                    (_hint.Text, _hint.Foreground) = ("Press Esc again to drop your changes", Ui.B("warn"));
            }
            else
                Close(null);
        }

        /// <summary>Something in <paramref name="step"/> is different: it and the steps after it are to be set again.</summary>
        private void Changed(int step)
        {
            _changed = true;
            for (int i = step; i < 3; i++)
                _set[i] = false;
            _checked = null;
        }

        private bool _closed;

        /// <summary>Gone, with the gesture made or without (null).</summary>
        public void Close(Gesture? made)
        {
            if (_closed)
                return;
            _closed = true;
            StopReading();
            _root.Children.Remove(this);
            _done(made);
        }

        private void Next()
        {
            _set[_step] = true;
            if (_step < 2)
                Go(_step + 1);
            else
                Close(Made());
        }

        private void Go(int step)
        {
            StopReading();
            (_checking, _checked, _find, _drawing) = (false, null, "", false);
            _step = step;
            Show();
        }

        private Gesture Made() => new(Called, _action, _detail, _on, _match, _takes.ToArray());

        private string Called => _name is { Length: > 0 } n ? n : AutoName();

        /// <summary>Named after what it does, with a number when that name is taken.</summary>
        private string AutoName()
        {
            string n = Words.Replace("|", "").Trim();
            if (n.Length == 0)
                n = "Gesture";
            n = n.Length > 24 ? n[..24].TrimEnd() : n;
            string free = n;
            for (int i = 2; _mine.Where((_, at) => at != _again).Any(g => g.Name == free); i++)
                free = (n.Length > 21 ? n[..21].TrimEnd() : n) + $" {i}";
            return free;
        }

        /// <summary>What it does, in words: "Open Calculator", "Ctrl+Shift+S".</summary>
        private string Words => WordsOf(_action, _detail);

        public static string WordsOf(string action, string detail) => action switch
        {
            "Open app" => AppTarget.Parse(detail) is AppTarget t ? $"Open {t.Name}" : "",
            "Run command" => CommandTarget.Parse(detail).Command,
            "Custom shortcut" => detail,
            _ => action,
        };

        private bool Slidable => Gesture.KindOf(_takes) != SlideKind.None;

        private bool Complete(int step) => step == 0 ? Array.IndexOf(_slots, null) < 0 : Complete(0) && _action switch
        {
            "" => false,
            "Open app" => AppTarget.Parse(_detail) is not null,
            "Run command" => CommandTarget.Parse(_detail).Command.Length > 0,
            "Custom shortcut" => KeyNames.Parse(_detail).Length > 0,
            _ => !Settings.IsSlide(_action) || Slidable,
        };

        private static string Fingers(int n) => n == 1 ? "1 finger" : $"{n} fingers";

        // ------------------------------------------------------------ the frame

        private static T Put<T>(Grid on, T e, double x, double y, double w = double.NaN, double h = double.NaN) where T : FrameworkElement
        {
            e.HorizontalAlignment = HorizontalAlignment.Left;
            e.VerticalAlignment = VerticalAlignment.Top;
            e.Margin = new Thickness(x, y, 0, 0);
            if (!double.IsNaN(w))
                e.Width = w;
            if (!double.IsNaN(h))
                e.Height = h;
            on.Children.Add(e);
            return e;
        }

        private static TextBlock Line(string words, double size, string color, double width, bool bold = false, bool semi = false, string font = "CbUiFont")
        {
            var t = Ui.Text(words, size, color, bold, semi, font);
            t.Width = width;
            t.TextTrimming = TextTrimming.CharacterEllipsis;
            return t;
        }

        private void Show()
        {
            _panel.Children.Clear();
            _results = null;
            (_live, _guide, _padFrame, _say) = (null, null, null, null);
            ShowRail();
            var (q, hint) = _step switch
            {
                0 => Complete(0) ? ("Got it", "Click a take to redo it") : (_takes.Count == 0 ? "Draw it three times" : $"Take {Array.IndexOf(_slots, null) + 1} of 3", ""),
                1 => ("What should it do?", "One click picks it"),
                _ => ("Name and match", "Filled in for you, change what you like"),
            };
            string? wrong = _step == 0 ? (Complete(0) ? Clash() : null)
                : _step == 1 && Settings.IsSlide(_action) && !Slidable ? "A slide needs a straight swipe or a circle" : null;
            Put(_panel, Ui.Text(q, 20, bold: true, font: "CbDisplayFont"), X, 22);
            _hint = Put(_panel, Line(wrong ?? hint, 13, wrong is null ? "dim" : "warn", _step == 1 ? CW - 256 : _step == 0 && _takes.Count > 0 ? CW - 208 : CW), X, 52);
            if (_step == 0)
                ShowDraw();
            else if (_step == 1)
                ShowAction();
            else
                ShowConfig();
            ShowButtons();
            Put(_panel, _keysRoom, X + 96, H - 48, W - 24 - 104 - 8 - 96 - X - 96, 32);
            ShowHeld();
            Corners.Soon();
        }

        private static bool PressDraw => Settings.GetBool(Settings.GesturesPressDraw, false);

        private void ShowRail()
        {
            Put(_panel, new Border { Background = new SolidColorBrush(global::Windows.UI.Color.FromArgb(0x3D, 0, 0, 0)), CornerRadius = new CornerRadius(11, 0, 0, 11) }, 0, 0, RailW, H);
            Put(_panel, Ui.Text("Gesture editor", 18, bold: true, font: "CbDisplayFont"), 20, 20);
            for (int i = 0; i < 3; i++)
            {
                int at = i;
                bool now = i == _step, done = !now && _set[i];
                string sub = i switch
                {
                    0 => Complete(0) ? Fingers(_takes[0].Fingers) : "Three times",
                    1 => done && Words.Length > 0 ? Words : "What it does",
                    _ => "Name and match",
                };
                var row = new Pressable(Steps[i]) { CornerRadius = new CornerRadius(8), Fill = now ? "selection" : null };
                bool can = !now && Enumerable.Range(0, i).All(k => _set[k] && Complete(k));
                if (can)
                {
                    row.Hover = "selection";
                    row.Pressed += () => Go(at);
                }
                else
                    row.IsTabStop = false;
                var badge = new Grid();
                badge.Children.Add(new Microsoft.UI.Xaml.Shapes.Ellipse { Fill = now ? Ui.B("accent") : null, Stroke = now ? null : Ui.B(done ? "good" : "edge"), StrokeThickness = now ? 0 : 1.5 });
                if (done)
                {
                    badge.Children.Add(Ui.Check(12, "good"));
                }
                else
                    badge.Children.Add(Ui.Digits($"{i + 1}", 13, now ? "onaccent" : "dim"));
                badge.IsHitTestVisible = false;
                Put(row, badge, 10, 13, 26, 26);
                Put(row, Ui.Text(Steps[i], 14, now || done ? "text" : "dim", semibold: true), 48, 7);
                Put(row, Line(sub, 12, "dim", RailW - 18 - 48 - 8), 48, 27);
                Put(_panel, row, 10, 62 + i * 56, RailW - 20, 52);
            }
            // the gesture so far: its drawing, what it is called
            const double pw = RailW - 40, ph = 126, py = H - 20 - 58 - ph;
            if (_checking)
                Put(_panel, PageBase.Pad((_live = new LiveArt()).Drawing), 20, py, pw, ph);
            else if (_takes.Count > 0)
                Put(_panel, PageBase.Pad(new GestureArt(_takes[^1], PageBase.PadW, PageBase.PadH).Drawing), 20, py, pw, ph);
            else
            {
                var none = Lucide.Icon("spline", 26, "edge");
                (none.HorizontalAlignment, none.VerticalAlignment) = (HorizontalAlignment.Center, VerticalAlignment.Center);
                Put(_panel, new Border { Background = Ui.B("paper"), BorderBrush = Ui.B("divider"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6), Child = none }, 20, py, pw, ph);
            }
            bool named = _name is { Length: > 0 } || Words.Length > 0;
            _previewName = Put(_panel, Line(named ? Called : "Your gesture", 14, named ? "text" : "dim", pw, semi: true), 20, py + ph + 11);
            Put(_panel, Ui.Text(_takes.Count > 0 ? Fingers(_takes[0].Fingers) : "Shows up here", 12, "dim"), 20, py + ph + 33);
        }

        /// <summary>Back, Cancel, Next (Save on the last step): always the same size in the same place.</summary>
        private void ShowButtons()
        {
            Button Make(string label, string kind, string? before, string? after, double width, Action run)
            {
                string ink = kind switch { "primary" => "onaccent", "off" => "dim", _ => "text" };
                var b = Ui.Button(label, primary: kind == "primary", width: width);
                b.Padding = new Thickness(0);
                var row = new StackPanel { Orientation = Orientation.Horizontal };
                var t = Ui.Text(label, 13, ink, semibold: kind == "primary");
                // a chevron's drawing is 6 of its 14 wide box: pulled in, so what is seen is centred with its word
                FrameworkElement Icon(string name)
                {
                    var i = Lucide.Icon(name, 14, ink);
                    i.VerticalAlignment = VerticalAlignment.Center;
                    i.Margin = name == "check" ? new Thickness(0, 0, 6, 0) : name == "chevron-left" ? new Thickness(-4, 0, 2, 0) : new Thickness(2, 0, -4, 0);
                    return i;
                }
                if (before is not null)
                    row.Children.Add(Icon(before));
                row.Children.Add(t);
                if (after is not null)
                    row.Children.Add(Icon(after));
                b.Content = row;
                if (kind == "off")
                {
                    b.IsEnabled = false;
                    Ui.Paint(b, "selection", "line");
                    b.Resources["ButtonBackgroundDisabled"] = Ui.B("selection");
                    b.Resources["ButtonBorderBrushDisabled"] = Ui.B("line");
                    b.BorderThickness = new Thickness(1);
                }
                b.Click += (_, _) => run();
                return b;
            }
            const double y = H - 16 - 32;
            Put(_panel, Make("Back", _step == 0 ? "off" : "plain", "chevron-left", null, 96, () => Go(_step - 1)), X, y);
            Put(_panel, Make("Cancel", "plain", null, null, 96, () => Close(null)), W - 24 - 104 - 8 - 96, y);
            string go = Complete(_step) ? "primary" : "off";
            Put(_panel, _step < 2 ? Make("Next", go, null, "chevron-right", 104, Next) : Make("Save", go, "check", null, 104, Next), W - 24 - 104, y);
        }

        // ------------------------------------------------------------ 1 Draw

        private void ShowDraw()
        {
            double pw = Math.Round(CH * PageBase.PadW / PageBase.PadH), tx = X + pw + 12, tw = CW - pw - 12;
            bool all = Complete(0);
            int next = Array.IndexOf(_slots, null);
            UIElement art = all ? new GestureArt(_slots[2], PageBase.PadW, PageBase.PadH).Drawing : (_live = new LiveArt()).Drawing;
            Put(_panel, PageBase.Pad(art), X, Y, pw, CH);
            if (!all)
            {
                var start = new Pressable("Draw on the trackpad") { CornerRadius = new CornerRadius(13) };
                start.Pressed += () => Draw(true);
                Put(_panel, start, X, Y, pw, CH);
                // nothing drawn yet: where to draw; then a kept take, faint, to do again
                var guide = new Grid { IsHitTestVisible = false };
                if (_takes.Count > 0)
                    guide.Children.Add(new Viewbox { Child = new GestureArt(_takes[0], PageBase.PadW, PageBase.PadH).Drawing, Opacity = 0.16 });
                _guide = Put(_panel, guide, X, Y, pw, CH);
                _say = new StackPanel { Spacing = 8, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                guide.Children.Add(_say);
                _padFrame = Put(_panel, new Border { BorderBrush = Ui.B("accent"), BorderThickness = new Thickness(1.5), CornerRadius = new CornerRadius(13), IsHitTestVisible = false }, X, Y, pw, CH);
            }
            for (int i = 0; i < 3; i++)
            {
                int at = i;
                bool kept = _slots[i] is not null, now = i == next;
                var g = new Pressable(kept ? $"Redo take {i + 1}" : $"Take {i + 1}")
                {
                    CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), Fill = "paper",
                    BorderBrush = Ui.B(now ? _warning is null ? "accent" : "warn" : "divider"),
                };
                if (_slots[i] is GestureTake take)
                {
                    var drawing = new Viewbox { Child = new GestureArt(take, 44, 32).Drawing, Width = 96, Height = 70, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false };
                    g.Children.Add(drawing);
                    var ok = Lucide.Icon("circle-check", 16, "good");
                    (ok.HorizontalAlignment, ok.VerticalAlignment, ok.Margin) = (HorizontalAlignment.Right, VerticalAlignment.Top, new Thickness(0, 8, 8, 0));
                    g.Children.Add(ok);
                    // pointed at: a click does it again
                    var redo = Lucide.Icon("rotate-ccw", 22, "text");
                    (redo.HorizontalAlignment, redo.VerticalAlignment, redo.Visibility) = (HorizontalAlignment.Center, VerticalAlignment.Center, Visibility.Collapsed);
                    g.Children.Add(redo);
                    g.Hover = "selection";
                    g.PointerEntered += (_, _) => (redo.Visibility, drawing.Opacity) = (Visibility.Visible, 0.25);
                    g.PointerExited += (_, _) => (redo.Visibility, drawing.Opacity) = (Visibility.Collapsed, 1);
                    g.Pressed += () => Redo(at);
                    ToolTipService.SetToolTip(g, $"Redo take {i + 1}, or press {i + 1}");
                }
                else
                {
                    g.IsTabStop = false;
                    g.Children.Add(Ui.Digits($"{i + 1}", 22, now ? "text" : "edge"));
                }
                Put(_panel, g, tx, Y + i * 120, tw, 108);
            }
            if (_takes.Count == 0)
                return;
            var last = Ui.Button("Redo", icon: "rotate-ccw", width: 88);
            ToolTipService.SetToolTip(last, "The last take, or press R");
            last.Click += (_, _) => Redo(Array.FindLastIndex(_slots, t => t is not null));
            Put(_panel, last, W - 24 - 88, 28);
            var over = Ui.Button("Start over", width: 96);
            over.Click += (_, _) => Redo(-1);
            Put(_panel, over, W - 24 - 88 - 8 - 96, 28);
        }

        /// <summary>Take <paramref name="i"/> is to be drawn again, the others stay; -1: all three.</summary>
        private void Redo(int i)
        {
            if (_step != 0 || _takes.Count == 0 || (i >= 0 && _slots[i] is null))
                return;
            if (i < 0)
                Array.Clear(_slots);
            else
                _slots[i] = null;
            _warning = null;
            Changed(0);
            Show();
            Draw(true);   // asked for another take: it goes on by itself
        }

        /// <summary>Another gesture, or Windows, would answer to this one too; null for none.</summary>
        private string? Clash()
        {
            var takes = _takes;
            GestureTake first = takes[0];
            for (int i = 0; i < _mine.Count; i++)
                if (i != _again && _mine[i].On && _mine[i].SlideTakes(first))
                    return $"{_mine[i].Name} slides with these fingers, so this won't run";
            for (int i = 0; i < _mine.Count; i++)
                if (i != _again && takes.Any(t => _mine[i].Difference(t) is float x && x <= _mine[i].Limit))
                    return $"Looks like {_mine[i].Name}: either may run";
            return WindowsGestures.Uses(first.Fingers) && !PressDraw ? $"Windows uses {first.Fingers} fingers too" : null;
        }

        // ------------------------------------------------------------ 2 Action

        private static readonly (string Group, (string Icon, string Action)[] Rows)[] Groups =
        {
            ("Keys", new[] { ("copy", "Copy"), ("clipboard-paste", "Paste"), ("undo-2", Settings.UndoRedo), ("keyboard", "Custom shortcut") }),
            ("Windows", new[] { ("monitor", "Show desktop"), ("layout-grid", "Task View"), ("calculator", "Number pad"), ("terminal", "Run command") }),
            ("Sound and screen", new[] { ("volume-x", "Mute"), ("play", "Play / pause"), ("volume-2", Settings.VolumeSlide), ("sun", Settings.BrightnessSlide), ("fast-forward", Settings.PlaybackSlide) }),
        };

        private async Task LoadApps()
        {
            try
            {
                _all = await AppList.All();
                _open = await Task.Run(() => AppList.OpenNow(_all));
            }
            catch
            {
                // no list: the apps used before are still there, and Another app
            }
            _loaded = true;
            if (!_closed && _results is not null)
                Fill();
        }

        private void ShowAction()
        {
            var find = Ui.TextField(_find, 240);
            find.PlaceholderText = "Find an app or action";
            find.TextChanged += (_, _) =>
            {
                _find = find.Text.Trim();
                Fill();
            };
            find.KeyDown += (_, e) =>
            {
                if (e.Key != global::Windows.System.VirtualKey.Enter || _find.Length == 0)
                    return;
                e.Handled = true;
                _first?.Invoke();
            };
            Put(_panel, find, W - 24 - 240, 28);
            _results = Put(_panel, new Grid(), X, Y, CW, CH);
            Fill();
        }

        private Action? _first;   // what Enter picks: the first one found

        private void Pick(string action, string detail)
        {
            if ((_action, _detail) != (action, detail))
                Changed(1);
            (_action, _detail) = (action, detail);
            Show();
        }

        /// <summary>One thing to pick: its icon, its name; picked, an accent row with a check.</summary>
        private Pressable Row(FrameworkElement icon, string name, bool picked, Action press, string? off = null)
        {
            var r = new Pressable(name) { CornerRadius = new CornerRadius(7), Fill = picked ? "accent" : null, Hover = picked ? "accent" : "selection" };
            icon.HorizontalAlignment = HorizontalAlignment.Center;
            icon.VerticalAlignment = VerticalAlignment.Center;
            var box = new Grid { Width = 20, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(8, 0, 0, 0), IsHitTestVisible = false };
            box.Children.Add(icon);
            r.Children.Add(box);
            var t = Ui.Text(name, 13, picked ? "onaccent" : "text", semibold: picked);
            t.Margin = new Thickness(36, 0, picked ? 32 : 8, 0);
            t.TextTrimming = TextTrimming.CharacterEllipsis;
            r.Children.Add(t);
            if (picked)
            {
                var ok = Lucide.Icon("check", 15, "onaccent");
                (ok.HorizontalAlignment, ok.Margin) = (HorizontalAlignment.Right, new Thickness(0, 0, 10, 0));
                r.Children.Add(ok);
            }
            if (off is null)
                r.Pressed += press;
            else
            {
                r.Opacity = 0.4;
                r.Hover = null;
                r.IsTabStop = false;
                ToolTipService.SetToolTip(r, off);
            }
            return r;
        }

        private Pressable AppRow(AppTarget t)
        {
            bool picked = _action == "Open app" && AppTarget.Parse(_detail) is AppTarget now && Same(now, t);
            return Row(AppList.Icon(t), t.Name, picked, () => Pick("Open app", t.Format()));
        }

        private static bool Same(AppTarget a, AppTarget b) =>
            string.Equals(a.Aumid ?? (a.Exe.Length > 0 ? a.Exe : a.Launch), b.Aumid ?? (b.Exe.Length > 0 ? b.Exe : b.Launch), StringComparison.OrdinalIgnoreCase);

        private Pressable ActionRow(string icon, string action)
        {
            bool picked = _action == action;
            string name = action switch
            {
                "Custom shortcut" => picked && _detail.Length > 0 ? _detail : "Your own keys",
                "Run command" when picked && Words.Length > 0 => Words,
                _ => action,
            };
            return Row(Lucide.Icon(icon, 16, picked ? "onaccent" : "dim"), name, picked, () => Ask(action),
                Settings.IsSlide(action) && !Slidable ? "Needs a straight swipe or a circle" : null);
        }

        /// <summary>Picks an action; the keys, a command and another app ask for theirs in a panel first.</summary>
        private void Ask(string action)
        {
            string was = action == _action ? _detail : "";
            void Asked(string detail)
            {
                if ((_action, _detail) != (action, detail))
                    Changed(1);
                (_action, _detail) = (action, detail);
            }
            switch (action)
            {
                case "Open app":
                    OpenAppPanel.Show(this, "this gesture", AppTarget.Parse(was), t => Asked(t.Format()), Show);
                    break;
                case "Run command":
                    CommandPanel.Show(this, "this gesture", CommandTarget.Parse(was), t => Asked(t.Format()), Show);
                    break;
                case "Custom shortcut":
                    TapBackPanel.ShowPanel(this, 170, 40, _ => GesturesPage.ShortcutBox(was, Asked), Show);
                    break;
                default:
                    Pick(action, "");
                    break;
            }
        }

        /// <summary>The apps to pick at once: the one picked, those other gestures open, then those open now.</summary>
        private List<AppTarget> Near()
        {
            var near = new List<AppTarget>();
            void Add(AppTarget? t)
            {
                if (t is not null && near.Count < 4 && !near.Any(n => Same(n, t)))
                    near.Add(t);
            }
            if (_action == "Open app")
                Add(AppTarget.Parse(_detail));
            foreach (Gesture g in _mine.Where(g => g.Action == "Open app"))
                Add(AppTarget.Parse(g.Shortcut));
            foreach (AppEntry a in _open)
                Add(a.Target("Blink"));
            if (_loaded)
                Add(AppTarget.Calculator);
            return near;
        }

        private void Fill()
        {
            if (_results is not Grid g)
                return;
            g.Children.Clear();
            _first = null;
            // each group a card of its own, two by two, the same height side by side (user 2026-12-16: told apart only by a
            // small grey word before): an icon and its name, a line, its rows
            const double gap = 12, w = (CW - gap) / 2, head = 37, row = 28;
            double High(int rows) => head + 5 + rows * row;
            void Group(double x, double y, string icon, string name, int high, IEnumerable<FrameworkElement> rows, string? note = null)
            {
                var card = new Grid { Background = Ui.B("paper"), BorderBrush = Ui.B("line"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10) };
                var tile = new Border { Background = Ui.B("selection"), CornerRadius = new CornerRadius(6), Child = Lucide.Icon(icon, 14, "text") };
                ((FrameworkElement)tile.Child).HorizontalAlignment = HorizontalAlignment.Center;
                Put(card, tile, 8, 6, 24, 24);
                Put(card, Ui.Text(name, 13, semibold: true), 40, 10);
                if (note is not null)
                {
                    var n = Ui.Text(note, 11, "dim");
                    n.HorizontalAlignment = HorizontalAlignment.Right;
                    n.VerticalAlignment = VerticalAlignment.Top;
                    n.Margin = new Thickness(0, 11, 12, 0);
                    card.Children.Add(n);
                }
                card.Children.Add(Ui.Divider(new Thickness(0, head - 1, 0, 0)));
                double at = head + 1;
                foreach (FrameworkElement r in rows)
                {
                    Put(card, r, 3, at, w - 8, row - 1);
                    at += row;
                }
                Put(g, card, x, y, w, High(high));
            }
            if (_find.Length > 0)
            {
                // found: the actions left, the apps right, as many as fit
                bool Has(string s) => s.Contains(_find, StringComparison.CurrentCultureIgnoreCase);
                var actions = Groups.SelectMany(x => x.Rows).Where(r => Has(r.Action) || (r.Action == "Custom shortcut" && Has("Your own keys"))).Take(9).ToList();
                var apps = _all.Where(a => Has(a.Name)).OrderBy(a => a.Name.StartsWith(_find, StringComparison.CurrentCultureIgnoreCase) ? 0 : 1).Take(9).Select(a => a.Target("Blink")).ToList();
                if (_loaded && actions.Count + apps.Count == 0)
                {
                    var none = Ui.Text("Nothing found", 13, "dim");
                    none.HorizontalAlignment = HorizontalAlignment.Center;
                    g.Children.Add(none);
                    return;
                }
                if (!_loaded)
                    Group(0, 0, "app-window", "Apps", 4, Enumerable.Range(0, 4).Select(i => Ui.SkeletonRow(i, 10, 16, 36)));
                else if (apps.Count > 0)
                    Group(0, 0, "app-window", "Apps", apps.Count, apps.Select(AppRow));
                if (actions.Count > 0)
                    Group(_loaded && apps.Count == 0 ? 0 : w + gap, 0, "zap", "Actions", actions.Count, actions.Select(r => ActionRow(r.Icon, r.Action)));
                var act = actions.FirstOrDefault(r => !Settings.IsSlide(r.Action) || Slidable);
                _first = apps.Count > 0 ? () => Pick("Open app", apps[0].Format()) : act.Action is not null ? () => Ask(act.Action) : null;
                return;
            }
            var near = Near();
            double under = High(5) + gap;
            Group(0, 0, "app-window", "Apps", 5, near.Select(t => (FrameworkElement)AppRow(t)).Concat(Enumerable.Range(0, _loaded ? 0 : 4 - near.Count).Select(i => Ui.SkeletonRow(i, 10, 16, 36))).Append(Row(Lucide.Icon("plus", 16, "dim"), "Another app", false, () => Ask("Open app"))));
            void Actions(int k, double x, double y, string icon, int high, string? note = null) =>
                Group(x, y, icon, Groups[k].Group, high, Groups[k].Rows.Select(r => ActionRow(r.Icon, r.Action)), note);
            Actions(2, w + gap, 0, "volume-2", 5, Slidable ? null : "Slides need a swipe or circle");
            Actions(0, 0, under, "keyboard", 4);
            Actions(1, w + gap, under, "layout-dashboard", 4);
        }

        // ------------------------------------------------------------ 3 Config

        private static readonly string[] MatchWords = { "Rough shape is enough", "Close to your drawing", "Nearly the same" };

        private void ShowConfig()
        {
            Put(_panel, Ui.Text("Name", 13, semibold: true), X, Y - 1);
            var name = Ui.TextField(_name ?? AutoName(), CW);
            name.MaxLength = 24;
            name.Height = name.MinHeight = 40;
            name.Padding = new Thickness(12, 9, 12, 0);
            name.TextChanged += (_, _) =>
            {
                string n = name.Text.Trim().Replace("|", "");
                _changed = true;
                _name = n.Length == 0 || (_name is null && n == AutoName()) ? null : n;
                if (_previewName is not null)
                    _previewName.Text = Called;
            };
            Put(_panel, name, X, Y + 25);

            bool slide = Settings.IsSlide(_action);   // goes by fingers and direction, not by shape
            Put(_panel, Ui.Text("Match", 13, semibold: true), X, Y + 91);
            double w = (CW - 24) / 3;
            for (int i = 0; i < 3; i++)
            {
                string m = Gesture.Matches[i];
                bool now = m == _match && !slide;
                var c = new Pressable(m) { CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), BorderBrush = Ui.B(now ? "accent" : "divider"), Fill = now ? "selection" : "paper", Hover = "selection" };
                Put(c, Ui.Text(m, 14, semibold: true), 14, 14);
                Put(c, Ui.Text(MatchWords[i], 12, "dim"), 14, 36);
                c.Pressed += () =>
                {
                    (_match, _checked, _changed) = (m, null, true);
                    Show();
                };
                if (slide)
                {
                    c.Opacity = 0.4;
                    c.IsHitTestVisible = c.IsTabStop = false;
                }
                Put(_panel, c, X + i * (w + 12), Y + 117, w, 70);
            }

            var rows = new List<(string Name, string Sub, string Color, FrameworkElement Control)>();
            var tryIt = Ui.Button(_checking ? "Draw now" : "Try", icon: _checking ? "circle-dot" : "play", width: _checking ? 116 : 84);
            tryIt.Click += (_, _) =>
            {
                if (_checking)
                    EndCheck(null);
                else
                    StartCheck();
            };
            rows.Add(("Check it", _checking ? "Nothing runs, Esc stops" : _checked?.Words ?? "Draw it once, nothing runs", _checking ? "dim" : _checked?.Color ?? "dim", tryIt));
            if (_takes[0].Fingers >= 3)   // one and two fingers always start with a firm press
                rows.Add(("Starts with", "Firm press can't happen by accident", "dim", GesturesPage.StartsWith(_takes[0], firm =>
                {
                    for (int i = 0; i < 3; i++)
                        _slots[i] = _slots[i]! with { Firm = firm };
                    (_checked, _changed) = (null, true);
                    Show();
                })));
            bool needs = _takes.Count > 0 && _takes[0].Firm && !Settings.GetBool(Settings.FirmPressOn, false);
            rows.Add(("Turn on", needs ? "Firm press is off: turn it on in the list too" : "Ready as soon as you save", needs ? "warn" : "dim", Ui.Switch(_on, v => (_on, _changed) = (v, true))));
            double top = Y + 211, rh = Math.Floor((Y + CH + 4 - top) / rows.Count);
            for (int i = 0; i < rows.Count; i++)
            {
                var (n, sub, color, control) = rows[i];
                var r = new Grid();
                r.Children.Add(Ui.Divider(new Thickness(0)));
                var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left, Spacing = rows.Count > 2 ? 0 : 2 };
                words.Children.Add(Ui.Text(n, 14, semibold: true));
                words.Children.Add(Ui.Text(sub, 12, color));
                r.Children.Add(words);
                control.HorizontalAlignment = HorizontalAlignment.Right;
                control.VerticalAlignment = VerticalAlignment.Center;
                r.Children.Add(control);
                Put(_panel, r, X, top + i * rh, CW, rh);
            }
        }

        /// <summary>The trackpad draws takes from here, or moves the pointer again.</summary>
        private void Draw(bool on)
        {
            _drawing = on;
            (_go, _ringMs, _ringFor) = (false, Now, FirstMs);
            if (on)
                StartReading();
            else
                StopReading();
            ShowHeld();
        }

        private void StartCheck()
        {
            (_checking, _checked) = (true, null);
            StartReading();
            Show();
        }

        private void EndCheck((string, string)? found)
        {
            StopReading();
            (_checking, _checked) = (false, found);
            Show();
        }

        /// <summary>One go, matched as the agent matches it: against this gesture and the others that are on.</summary>
        private (string, string) Check(GestureTake go)
        {
            Gesture g = Made();
            if (go.Fingers != g.Fingers)
                return ($"That was {Fingers(go.Fingers)}, it needs {g.Fingers}", "warn");
            go = go with { Firm = g.Firm };
            if (g.Slides)
                return g.SlideTakes(go) ? ("It matches", "good") : ("Not the same direction", "warn");
            var others = _mine.Where((m, i) => i != _again && m.On && !m.Slides);
            Gesture? best = Gesture.Find(others.Append(g), go, anyStart: PressDraw);
            return ReferenceEquals(best, g) ? ("It matches", "good") : best is not null ? ($"{best.Name} is closer: that one would run", "warn") : ("Not close enough, try Loose", "warn");
        }

        // ------------------------------------------------------------ the trackpad

        private static long Now => Environment.TickCount64;

        private static readonly bool s_moves = new global::Windows.UI.ViewManagement.UISettings().AnimationsEnabled;

        private static void Animate(Storyboard on, DependencyObject what, string property, double from, double to, int ms, bool again = false, EasingFunctionBase? ease = null)
        {
            var a = new DoubleAnimation { From = from, To = to, Duration = new Duration(TimeSpan.FromMilliseconds(Math.Max(1, ms))), EasingFunction = ease };
            if (again)
                a.RepeatBehavior = RepeatBehavior.Forever;
            Storyboard.SetTarget(a, what);
            Storyboard.SetTargetProperty(a, property);
            on.Children.Add(a);
        }

        /// <summary>
        /// When to draw, seen without reading (user 2026-12-16): a ring closes in on a dot; as it lands the dot fills, and
        /// rings go out from it until a finger is down.
        /// </summary>
        private Grid Cue()
        {
            const double room = 84, dot = 26;
            var g = new Grid { Width = room, Height = room, IsHitTestVisible = false };
            var ring = new Ellipse { Width = dot, Height = dot, Stroke = Ui.B("text"), StrokeThickness = 1.5, RenderTransformOrigin = new global::Windows.Foundation.Point(0.5, 0.5) };
            var size = new ScaleTransform();
            ring.RenderTransform = size;
            g.Children.Add(ring);
            g.Children.Add(new Ellipse { Width = dot, Height = dot, Fill = _go ? Ui.B("text") : Ui.B("selection"), Stroke = Ui.B(_go ? "text" : "edge"), StrokeThickness = 1.5 });
            var run = new Storyboard();
            if (!s_moves)
                return g;
            if (_go)
            {
                foreach (string way in new[] { "ScaleX", "ScaleY" })
                    Animate(run, size, way, 1, room / dot, 1100, again: true, new CubicEase { EasingMode = EasingMode.EaseOut });
                Animate(run, ring, "Opacity", 0.8, 0, 1100, again: true);
            }
            else
            {
                // drawn again on the way (the pointer just taken): it goes on from where it was
                double done = Math.Clamp((Now - _ringMs) / (double)_ringFor, 0, 1), far = room / dot;
                int left = (int)(_ringFor * (1 - done));
                foreach (string way in new[] { "ScaleX", "ScaleY" })
                    Animate(run, size, way, far + (1 - far) * done, 1, left);
                Animate(run, ring, "Opacity", 0.3 + 0.7 * done, 1, left);
            }
            g.Loaded += (_, _) => run.Begin();
            g.Unloaded += (_, _) => run.Stop();
            return g;
        }

        /// <summary>The time left to start, as the gesture pill has it: a line that runs out, then the pointer is free.</summary>
        private Grid TimeLeft()
        {
            var g = new Grid { Width = 120, Height = 3, Margin = new Thickness(0, 4, 0, 0), Opacity = _go ? 1 : 0, IsHitTestVisible = false };
            g.Children.Add(new Border { Background = Ui.B("divider"), CornerRadius = new CornerRadius(1.5) });
            var size = new ScaleTransform();
            g.Children.Add(new Border { Background = Ui.B("dim"), CornerRadius = new CornerRadius(1.5), RenderTransform = size });
            if (!_go)
                return g;
            var run = new Storyboard();
            int left = (int)Math.Clamp(RestMs - (Now - Math.Max(_lastMs, _ringMs + _ringFor)), 1, RestMs);   // a touch before the ring landed: not more than all
            Animate(run, size, "ScaleX", left / (double)RestMs, 0, left);
            g.Loaded += (_, _) => run.Begin();
            g.Unloaded += (_, _) => run.Stop();
            return g;
        }

        private void StartReading()
        {
            if (_reader is not null || ShellWindow.Hwnd == IntPtr.Zero)
                return;
            _capture.Reset();
            (_firm, _down, _last) = (false, false, null);
            _startMs = Now;
            _reader = new TouchpadReader();
            _reader.FrameReceived += OnFrame;
            _reader.Start(ShellWindow.Hwnd);
            CompositionTarget.Rendering += OnTick;   // each refresh of the screen
        }

        private void StopReading()
        {
            if (_reader is null)
                return;
            CompositionTarget.Rendering -= OnTick;
            _reader.FrameReceived -= OnFrame;
            _reader.Dispose();
            _reader = null;
            _down = false;
            SetHeld(false);
        }

        private void SetHeld(bool held)
        {
            if (_held == held)
                return;
            _held = held;
            _capture.Reset();
            _firm = false;
            SettingsPage.TellAgentRecording(held ? ShellWindow.Hwnd : IntPtr.Zero);
            TouchpadGestures.Claim(held);   // Windows' own 3-, 4- and 5-finger gestures wait meanwhile
            ShowHeld();
        }

        /// <summary>
        /// Takes the trackpad once the finger that asked has lifted, so its click isn't a take; gives it back when another
        /// app comes in front, or nothing is drawn for a while.
        /// </summary>
        private void Hold()
        {
            if (!KeyRecorder.AppInFront || (_held && !_down && Now - Math.Max(_lastMs, Math.Max(_startMs, _ringMs + _ringFor)) > RestMs))
            {
                if (_checking)
                    EndCheck(null);
                else
                    Draw(false);
            }
            else if (!_held && !_down && Now - _startMs > LiftMs)
                SetHeld(true);
        }

        /// <summary>The keys that work now, as keycaps between Back and Cancel (user 2026-12-16): only those that do something.</summary>
        private void ShowKeys()
        {
            _keys.Children.Clear();
            if (_checking)
                Cap("Esc", "Stop");
            if (_step != 0)
                return;
            if (_drawing)
                Cap("Esc", "Free the pointer");
            else if (!Complete(0))
                Cap("Space", "Draw");
            if (_takes.Count > 0)
                Cap("R", "Redo");

            void Cap(string key, string does)
            {
                var one = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 7 };
                var k = Ui.Text(key, 11, "text", semibold: true);
                k.HorizontalAlignment = HorizontalAlignment.Center;
                // a key as it looks: a thicker edge at its foot
                one.Children.Add(new Border
                {
                    Child = k, MinWidth = 22, Height = 22, Padding = new Thickness(6, 0, 6, 0), CornerRadius = new CornerRadius(5), VerticalAlignment = VerticalAlignment.Center,
                    Background = Ui.B("selection"), BorderBrush = Ui.B("edge"), BorderThickness = new Thickness(1, 1, 1, 2),
                });
                one.Children.Add(Ui.Text(does, 12, "dim"));
                _keys.Children.Add(one);
            }
        }

        /// <summary>Says whether the trackpad draws: the pad's frame, the words on it and under the question.</summary>
        private void ShowHeld()
        {
            ShowKeys();
            if (_step != 0 || Complete(0) || _padFrame is null || _hint is null || _say is null)
                return;
            _padFrame.Visibility = _drawing && _go ? Visibility.Visible : Visibility.Collapsed;
            (_hint.Text, _hint.Foreground) = _warning is not null ? (_warning, Ui.B("warn"))
                : (PressDraw ? "With 1 to 5 fingers" : "With 1, 2 or 5 fingers", Ui.B("dim"));
            _say.Children.Clear();
            if (_drawing)
            {
                _say.Children.Add(Cue());
                _say.Children.Add(Ui.Text(_go ? "Draw now" : "Get ready", 14, _go ? "text" : "dim", semibold: true));
                _say.Children.Add(TimeLeft());
            }
            else
            {
                _say.Children.Add(Lucide.Icon("pointer", 28, "dim"));
                _say.Children.Add(Ui.Text("Click to draw", 14, semibold: true));
            }
            foreach (FrameworkElement e in _say.Children.Cast<FrameworkElement>())
                e.HorizontalAlignment = HorizontalAlignment.Center;
        }

        /// <summary>
        /// Every frame while reading: the shape only, from the touch (user 2026-12-16: why press to record?). One or two
        /// fingers start with a firm press when they run, so their takes say so; three and more start as they were done
        /// (Starts with can change it).
        /// </summary>
        private void OnFrame(TouchFrame f)
        {
            if (!KeyRecorder.AppInFront)
                return;   // another app is in front: the trackpad works there as always
            var now = new List<(int Id, float X, float Y)>();
            int pressure = 0, sum = 0;
            foreach (TouchContact c in f.Contacts)
                if (c.Tip && !c.IsPalm)
                {
                    now.Add((c.Id, (float)c.X, (float)c.Y));
                    pressure = Math.Max(pressure, c.Pressure);
                    sum += Math.Max(0, c.Pressure);
                }
            if (now.Count > 1)
                pressure = sum;   // more fingers share the force, as the agent reads it
            _down = now.Count > 0;
            _last = f;
            _dirty = true;
            if (now.Count == 0)
            {
                Lifted();
                return;
            }
            _lastMs = Now;
            if (!_held)
                return;   // it moves the pointer
            _firm |= f.ButtonDown && pressure >= Settings.FirmThreshold;
            bool few = now.Count < 3 && _capture.Fingers < 3;
            _capture.Frame(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(now), few || _firm, Now);
        }

        private void OnTick(object? sender, object e)
        {
            if (_last is not null && Now - _lastMs > LiftMs)
                Lifted();   // the trackpad doesn't always report the last finger gone
            Hold();
            if (_drawing && _held && !_go && Now - _ringMs >= _ringFor)
            {
                _go = true;
                ShowHeld();
            }
            if (!_dirty)
                return;
            _dirty = false;
            bool drawing = _last is not null && _held;
            if (drawing && _drawing && !_go)
            {
                _go = true;   // begun before the ring closed: it counts all the same
                ShowHeld();
            }
            if (_guide is not null)
                _guide.Visibility = drawing ? Visibility.Collapsed : Visibility.Visible;
            _live?.Show(_capture, _held ? _last : null);
        }

        /// <summary>The fingers lifted: a take, if it was one and it is like those before it; or the go to check.</summary>
        private void Lifted()
        {
            _last = null;
            _firm = _down = false;
            _dirty = true;
            if (!_held || !_capture.Active || _capture.Finish() is not GestureTake go)
                return;
            if (_checking)
            {
                if (go is { Fingers: 1, Still: true })
                    return;   // only a touch
                EndCheck(Check(go));
                return;
            }
            if (_step != 0 || Complete(0))
                return;
            (_go, _ringMs, _ringFor) = (false, Now, NextMs);
            var kept = _takes;
            int like = Array.FindIndex(_slots, t => t is not null) + 1;
            if (go is { Fingers: 1, Still: true })
                _warning = "Only a touch: draw the shape";
            else if (!PressDraw && WindowsGestures.Uses(go.Fingers))
                _warning = $"Windows uses {go.Fingers} fingers. Use 1, 2 or 5";
            else if (kept.Count > 0 && kept[0].Fingers != go.Fingers)
                _warning = $"That was {Fingers(go.Fingers)}, take {like} had {kept[0].Fingers}: draw again, or {like} redoes it";
            else if (kept.Count > 0 && kept[0].Firm != go.Firm)
                _warning = kept[0].Firm ? $"Take {like} started with a firm press" : $"Take {like} started without a firm press";
            else if (kept.Count > 0 && !(GestureTake.Difference(kept[0], go) < SameMost))
                _warning = $"Not like take {like}: draw again, or {like} redoes it";
            else
            {
                _warning = null;
                _slots[Array.IndexOf(_slots, null)] = go;
                Changed(0);
            }
            if (Complete(0))
                Draw(false);
            Show();
        }
    }
}
