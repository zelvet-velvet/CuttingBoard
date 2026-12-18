using CuttingBoard.Agent;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using Microsoft.UI.Xaml.Shapes;
using Point = Windows.Foundation.Point;
using Size = Windows.Foundation.Size;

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
        private List<AppEntry> _all = new(), _open = new(), _suggested = new();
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
        private GestureTake? _tried;   // the last try, kept when Match changes: the bar shows where it lands for each level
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
            if (step == 0)
                _tried = null;   // other takes: the last try says nothing about them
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

        private static bool PressDraw => true;   // always after lifting (user 2026-12-17)

        private void ShowRail()
        {
            // the rail: a light wash of the theme's accent and a line beside it (was 24 % black, grey in the light themes)
            Put(_panel, new Border { Background = Ui.B("accent"), Opacity = 0.10, CornerRadius = new CornerRadius(11, 0, 0, 11) }, 0, 0, RailW, H);
            Put(_panel, new Border { Background = Ui.B("line") }, RailW, 0, 1, H);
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
                var row = new Pressable(Steps[i]) { CornerRadius = new CornerRadius(8), Fill = now ? "tile" : null };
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
                    badge.Children.Add(Ui.Digits($"{i + 1}", 13, now ? "onaccent" : "dim", 26));
                badge.IsHitTestVisible = false;
                Put(row, badge, 10, 13, 26, 26);
                Put(row, Ui.Text(Steps[i], 14, now || done ? "text" : "dim", semibold: true), 48, 7);
                Put(row, Line(sub, 12, "dim", RailW - 18 - 48 - 8), 48, 27);
                Put(_panel, row, 10, 62 + i * 56, RailW - 20, 52);
            }
            // the gesture so far: its drawing, what it is called
            const double pw = RailW - 40, ph = 126, py = H - 20 - 58 - ph;
            if (_checking)
            {
                // as the Draw step (user 2026-12-17): the ring closing in, Get ready, Draw now and the time left, over the
                // live drawing; gone while fingers draw
                Put(_panel, PageBase.Pad((_live = new LiveArt()).Drawing), 20, py, pw, ph);
                // made for this box (user 2026-12-17: the Draw step's, shrunk, sat off to the left and spilled): a smaller
                // ring, the words, a shorter line, centred
                _say = new StackPanel { Spacing = 6, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                _guide = Put(_panel, new Grid { Children = { _say }, IsHitTestVisible = false }, 20, py, pw, ph);
                ShowHeld();
            }
            else if (_step == Steps.Length - 1 && _takes.Count >= 3 && _tried is GestureTake go && !go.Still && !Settings.IsSlide(_action))
                Put(_panel, PageBase.Pad(Overlay(Nearest(go), go, Check(go).Item2 == "good")), 20, py, pw, ph);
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
            if (!_checking && _step == Steps.Length - 1 && _takes.Count >= 3 && _tried is GestureTake shown && !shown.Still && !Settings.IsSlide(_action))
            {
                // under the preview, which line is which
                var key = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
                bool good = Check(shown).Item2 == "good";
                foreach (var (word, color, op) in new[] { ("Yours", "dim", 0.6), ("Your try", good ? "good" : "warn", 1.0) })
                {
                    key.Children.Add(new Border { Width = 14, Height = 4, CornerRadius = new CornerRadius(2), Background = Ui.B(color), Opacity = op, VerticalAlignment = VerticalAlignment.Center });
                    key.Children.Add(new Border { Width = 0 });
                    key.Children.Add(Ui.Text(word, 12, "dim"));
                    key.Children.Add(new Border { Width = 8 });
                }
                Put(_panel, key, 20, py + ph + 33);
            }
            else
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
                    g.Children.Add(Ui.Digits($"{i + 1}", 22, now ? "text" : "edge", 40));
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
                if (i != _again && takes.Any(t => _mine[i].Measure(t) is Gesture.Fit f && _mine[i].Accepts(f)))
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
                _suggested = AppList.Suggested(_all);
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
            _results = Put(_panel, new Grid(), X, Y + AY, CW, AH - AY);
            Fill();
        }

        private Action? _first;   // what Enter picks: the first one found

        // the Action step's cards reach down to 16 above the buttons, as the buttons sit 16 above the edge (user
        // 2026-12-17: the space under them was empty)
        private const double AH = H - 16 - 32 - 16 - Y;
        // the cards start this much lower, so they sit as far below the search box as above the buttons (34, user 2026-12-17)
        private const double AY = 8;

        private void Pick(string action, string detail)
        {
            if ((_action, _detail) != (action, detail))
                Changed(1);
            (_action, _detail) = (action, detail);
            Show();
        }

        /// <summary>
        /// One thing to pick: its icon, its name; picked, a grey row with a short accent bar at its left edge, the name in
        /// regular weight, and <paramref name="mark"/> at its right if it has one (option A, user 2026-12-17: the accent
        /// fill, near white in Ink, was the loudest thing in the window).
        /// </summary>
        private Pressable Row(FrameworkElement icon, string name, bool picked, Action press, string? off = null, string? mark = null)
        {
            var r = new Pressable(name) { CornerRadius = new CornerRadius(7), Fill = picked ? "selection" : null, Hover = "selection" };
            if (picked)
                r.Children.Add(new Border
                {
                    Width = 3, Height = 14, CornerRadius = new CornerRadius(1.5), Background = Ui.B("accent"),
                    HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false,
                });
            icon.HorizontalAlignment = HorizontalAlignment.Center;
            icon.VerticalAlignment = VerticalAlignment.Center;
            var box = new Grid { Width = 20, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(8, 0, 0, 0), IsHitTestVisible = false };
            box.Children.Add(icon);
            r.Children.Add(box);
            var t = Ui.Text(name, 13, "text");
            t.Margin = new Thickness(36, 0, picked && mark is not null ? 32 : 8, 0);
            t.TextTrimming = TextTrimming.CharacterEllipsis;
            r.Children.Add(t);
            if (picked && mark is not null)
            {
                var ok = Lucide.Icon(mark, 15, "text");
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

        /// <summary>An app to open; picked, a click opens its options (Arguments, If open, If in front: user 2026-12-17,
        /// they were out of reach but by Another app).</summary>
        private Pressable AppRow(AppTarget t)
        {
            bool picked = _action == "Open app" && AppTarget.Parse(_detail) is AppTarget now && Same(now, t);
            var r = Row(AppList.Icon(t), t.Name, picked, picked ? () => Ask("Open app") : () => Pick("Open app", t.Format()),
                mark: "sliders-horizontal");
            if (picked)
                ToolTipService.SetToolTip(r, "Options: arguments, if open, if in front");
            return r;
        }

        /// <summary>If open and If in front of the app picked now, kept when another app is picked.</summary>
        private string Front => _action == "Open app" && AppTarget.Parse(_detail) is AppTarget now ? now.Front : "Blink";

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
            return Row(Lucide.Icon(icon, 16, picked ? "text" : "dim"), name, picked, () => Ask(action),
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

        /// <summary>
        /// The apps to pick at once: those other gestures open, then those open now, then the suggested ones (Calculator,
        /// the browsers, ...), so the card is never half empty (user 2026-12-18). Picking one leaves it
        /// where it is (user 2026-12-17: it jumped to the top); one picked from Another app takes the first place.
        /// </summary>
        private List<AppTarget> Near()
        {
            var near = new List<AppTarget>();
            void Add(AppTarget? t)
            {
                if (t is not null && near.Count < 4 && !near.Any(n => Same(n, t)))
                    near.Add(t);
            }
            foreach (Gesture g in _mine.Where(g => g.Action == "Open app"))
                Add(AppTarget.Parse(g.Shortcut));
            foreach (AppEntry a in _open)
                Add(a.Target(Front));
            foreach (AppEntry a in _suggested)
                Add(a.Target(Front));
            if (_loaded)
                Add(AppTarget.Calculator);   // the suggested list couldn't be read
            if (_action == "Open app" && AppTarget.Parse(_detail) is AppTarget picked)
            {
                int at = near.FindIndex(n => Same(n, picked));
                if (at >= 0)
                    near[at] = picked;   // in its place, with its own options
                else
                {
                    near.Insert(0, picked);
                    if (near.Count > 4)
                        near.RemoveAt(4);
                }
            }
            return near;
        }

        private void Fill()
        {
            if (_results is not Grid g)
                return;
            g.Children.Clear();
            _first = null;
            // each group a card of its own, two by two, the same height side by side (user 2026-12-16: told apart only by a
            // small grey word before). Its title, an icon and its name, sits above the card, outside it, as Windows
            // Settings' groups, so only the rows look pressable (option C, user 2026-12-17: titles in the cards looked like
            // choices); the card holds only its rows, 6 from its edges. Both rows of cards fit in AH.
            const double gap = 12, w = (CW - gap) / 2, between = 14, title = 20, underTitle = 6, pad = 6, row = 28;   // gap: between the columns; between: the rows of cards
            double High(int rows) => title + underTitle + pad + rows * row + pad;
            void Group(double x, double y, string icon, string name, int high, IEnumerable<FrameworkElement> rows, string? note = null)
            {
                var head = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
                var ic = Lucide.Icon(icon, 14, "dim");
                ic.VerticalAlignment = VerticalAlignment.Center;
                head.Children.Add(ic);
                var called = Ui.Text(name, 13, semibold: true);
                called.VerticalAlignment = VerticalAlignment.Center;
                head.Children.Add(called);
                Put(g, head, x + 2, y, double.NaN, title);
                if (note is not null)
                {
                    var n = Ui.Text(note, 11, "dim");
                    n.HorizontalAlignment = HorizontalAlignment.Right;
                    n.VerticalAlignment = VerticalAlignment.Center;
                    var right = new Grid { Children = { n } };
                    Put(g, right, x, y, w - 4, title);
                }
                var card = new Grid { Background = Ui.B("paper"), BorderBrush = Ui.B("line"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10) };
                double at = pad;
                foreach (FrameworkElement r in rows)
                {
                    Put(card, r, 3, at, w - 8, row - 1);
                    at += row;
                }
                Put(g, card, x, y + title + underTitle, w, High(high) - title - underTitle);
            }
            if (_find.Length > 0)
            {
                // found: the actions left, the apps right, as many as fit
                bool Has(string s) => s.Contains(_find, StringComparison.CurrentCultureIgnoreCase);
                var actions = Groups.SelectMany(x => x.Rows).Where(r => Has(r.Action) || (r.Action == "Custom shortcut" && Has("Your own keys"))).Take(9).ToList();
                var apps = _all.Where(a => Has(a.Name)).OrderBy(a => a.Name.StartsWith(_find, StringComparison.CurrentCultureIgnoreCase) ? 0 : 1).Take(9).Select(a => a.Target(Front)).ToList();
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
            double under = High(5) + between;
            // Another app always on the card's last row, however many apps are above it (user 2026-12-17)
            int loading = _loaded ? 0 : 4 - near.Count;
            Group(0, 0, "app-window", "Apps", 5, near.Select(t => (FrameworkElement)AppRow(t))
                .Concat(Enumerable.Range(0, loading).Select(i => Ui.SkeletonRow(i, 10, 16, 36)))
                .Concat(Enumerable.Range(0, 4 - near.Count - loading).Select(_ => new Grid()))
                .Append(Row(Lucide.Icon("plus", 16, "dim"), "Another app", false, () => Ask("Open app"))));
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
            // the top row: Name alone, full width (user 2026-12-17: no Turn on; a new gesture is on when saved)
            const double fieldH = 40;
            Put(_panel, Ui.Text("Name", 13, semibold: true), X, Y - 1);
            bool needs = _takes.Count > 0 && _takes[0].Firm && !Settings.GetBool(Settings.FirmPressOn, false);
            if (needs)
            {
                var off = Ui.Text("Firm press is off: turn it on in the list too", 12, "warn");
                off.HorizontalAlignment = HorizontalAlignment.Right;
                Put(_panel, new Grid { Children = { off } }, X, Y, _takes[0].Fingers >= 3 ? CW - 170 - 16 : CW, 18);
            }
            // 3 fingers and more: Starts with beside Name, so Match keeps all the room below
            bool starts = _takes[0].Fingers >= 3;   // one and two fingers always start with a firm press
            const double startsW = 170, startsGap = 16;
            if (starts)
            {
                Put(_panel, Ui.Text("Starts with", 13, semibold: true), X + CW - startsW, Y - 1);
                var pick = GesturesPage.StartsWith(_takes[0], firm =>
                {
                    for (int i = 0; i < 3; i++)
                        _slots[i] = _slots[i]! with { Firm = firm };
                    (_checked, _changed) = (null, true);
                    Show();
                });
                pick.Height = fieldH;
                Put(_panel, pick, X + CW - startsW, Y + 25, startsW, fieldH);
            }
            var name = Ui.TextField(_name ?? AutoName(), starts ? CW - startsW - startsGap : CW);
            name.MaxLength = 24;
            name.Height = name.MinHeight = fieldH;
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
            // Match and Check it are one block (option A, user 2026-12-17): Try and its words on the title line, the gauge
            // and what was compared on the left, the levels as a list on the right, each saying what the try would do there
            const double titleY = 86, blockTop = 125;
            Put(_panel, Ui.Text("Match", 13, semibold: true), X, Y + titleY);
            // Try sits in the gauge's top-right corner, free as the arc is a half circle (user 2026-12-17): round and small, an
            // icon only, so it reads as part of the gauge and never reaches the S letter; Stop while waiting for a drawing
            // drawn from shapes (user 2026-12-17: the font's ▶ sat left of the middle, and a rounded border broke into pieces
            // at the monitor's scaling): a whole ellipse for the ring, the triangle by its centroid, Stop a rounded square
            var tryIt = Ui.IconButton("play", _checking ? "Testing: draw it now, Esc stops" : "Try it: draw once, nothing runs");
            tryIt.CornerRadius = new CornerRadius(16);
            var face = new Grid { Width = 32, Height = 32 };
            face.Children.Add(new Microsoft.UI.Xaml.Shapes.Ellipse { Stroke = Ui.B(_checking ? "accent" : "edge"), StrokeThickness = 1.5 });
            if (_checking)
            {
                // it only starts (user 2026-12-17): while testing it says it is listening, a dot that breathes, and can't be pressed
                var dot = new Microsoft.UI.Xaml.Shapes.Ellipse { Width = 10, Height = 10, Fill = Ui.B(Ui.Finger) };
                face.Children.Add(dot);
                if (s_moves)
                {
                    var breathe = new Storyboard();
                    Animate(breathe, dot, "Opacity", 1, 0.3, 700, again: true, new SineEase { EasingMode = EasingMode.EaseInOut });
                    ((DoubleAnimation)breathe.Children[0]).AutoReverse = true;
                    dot.Loaded += (_, _) => breathe.Begin();
                    dot.Unloaded += (_, _) => breathe.Stop();
                }
                tryIt.IsHitTestVisible = tryIt.IsTabStop = false;
            }
            else
            {
                // 10 wide, 12 high; its centroid ((12.5 + 12.5 + 22.5) / 3, 16) is the circle's middle
                var play = new Microsoft.UI.Xaml.Shapes.Polygon { Fill = Ui.B(Ui.Finger), StrokeLineJoin = PenLineJoin.Round, Stroke = Ui.B(Ui.Finger), StrokeThickness = 1 };
                foreach (var (px, py) in new[] { (12.5, 10.0), (12.5, 22.0), (22.5, 16.0) })
                    play.Points.Add(new Point(px, py));
                face.Children.Add(new Canvas { Width = 32, Height = 32, Children = { play } });
            }
            tryIt.Content = face;
            tryIt.ClickMode = ClickMode.Press;   // as the press goes down, not when it lets go
            tryIt.Click += (_, _) =>
            {
                if (!_checking)
                    StartCheck();
            };
            // the words at the title line's right end
            var said = Ui.Text(_checking ? "Draw it now, nothing runs, Esc stops" : _checked?.Words ?? "Press ▶ and draw it once, nothing runs", 12, _checking ? "dim" : _checked?.Color ?? "dim");
            said.HorizontalAlignment = HorizontalAlignment.Right;
            said.VerticalAlignment = VerticalAlignment.Center;
            said.TextTrimming = TextTrimming.CharacterEllipsis;
            Put(_panel, new Grid { Children = { said } }, X + 64, Y + titleY - 7, CW - 64, 34);

            // the block takes everything down to the buttons
            const double end = H - 16 - 32 - 12;
            double top = Y + blockTop, block = end - top;

            // the left column (the gauge over what was compared) and the list never share a pixel: 24 between them
            const double leftW = 272, listX = leftW + 24, lgap = 12, checkH = 20, checkGap = 12;
            bool ready = !slide && _takes.Count >= 3;
            // the levels' top and foot level with the gauge column's (align option C, user 2026-12-17)
            double colTop = top, colH = block;
            if (ready)
            {
                double table = TableH(checkH), r = Math.Min(block - table - checkGap - 44, leftW / 2 - 34), gh = r + 44, group = gh + checkGap + table;
                double gy = top + Math.Floor((block - group) / 2);   // the gauge and the checks, as one, in the middle
                (colTop, colH) = (gy, group);
                Put(_panel, Gauge(leftW, gh), X, gy);
                Put(_panel, Compared(leftW, checkH), X, gy + gh + checkGap, leftW, table);
            }
            else
            {
                var why = Ui.Text(slide ? "A slide goes by its fingers and direction, not by how close" : "Draw it three times first", 12, "dim");
                why.TextWrapping = TextWrapping.Wrap;
                why.TextAlignment = TextAlignment.Center;
                why.VerticalAlignment = VerticalAlignment.Center;
                Put(_panel, new Grid { Children = { why } }, X, top, leftW, block);
            }
            Put(_panel, tryIt, X + leftW - 32, colTop, 32, 32);
            double lh = Math.Floor((colH - 2 * lgap) / 3), listTop = colTop;
            bool three = lh >= 70;   // tall enough: how it feels too
            double[] icon = { 14, 11, 8 };   // the rings' sizes, Loose the widest
            for (int i = 0; i < 3; i++)
            {
                string m = Gesture.Matches[i];
                bool now = m == _match && !slide;
                double rw = CW - listX;
                var c = new Pressable(m) { CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(now ? 1.5 : 1), BorderBrush = Ui.B(now ? "accent" : "divider"), Fill = now ? "selection" : "paper", Hover = "selection" };
                var ring = new Microsoft.UI.Xaml.Shapes.Ellipse { Width = icon[i], Height = icon[i], Stroke = Ui.B(now ? "good" : "edge"), StrokeThickness = now ? 2 : 1 };
                if (now)
                    ring.Fill = new SolidColorBrush(global::Windows.UI.Color.FromArgb(46, 111, 207, 151));
                Put(c, new Grid { Width = 16, Height = 16, Children = { ring } }, 16, (lh - 16) / 2);
                var words = new StackPanel { Spacing = three ? 3 : 1, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(46, 0, 130, 0) };
                words.Children.Add(Ui.Text(m, 14, semibold: true));
                if (three || !ready)
                    words.Children.Add(Ui.Text(MatchWords[i], 12, "dim"));
                if (ready)
                    words.Children.Add(Ui.Text($"Needs {Needs(m)}% alike", 12, three ? "text" : "dim"));
                c.Children.Add(words);
                if (!three)
                    ToolTipService.SetToolTip(c, MatchWords[i]);
                if (ready && !_checking && _tried is GestureTake tried)
                {
                    bool runs = Check(tried, m).Item2 == "good", can = Alike(tried) is not null;
                    var v = Ui.Text(!can ? "Can't compare" : runs ? "Your try runs" : "Your try wouldn't", 12, runs ? "good" : "dim", semibold: runs);
                    v.HorizontalAlignment = HorizontalAlignment.Right;
                    v.VerticalAlignment = VerticalAlignment.Center;
                    v.Margin = new Thickness(0, 0, 16, 0);
                    c.Children.Add(v);
                }
                c.Pressed += () =>
                {
                    (_match, _changed) = (m, true);
                    _checked = _tried is GestureTake t ? Check(t) : null;   // the same try, judged at this level
                    Show();
                };
                if (slide)
                {
                    c.Opacity = 0.4;
                    c.IsHitTestVisible = c.IsTabStop = false;
                }
                Put(_panel, c, X + listX, listTop + i * (lh + lgap), rw, lh);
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
            (_go, _ringMs, _ringFor) = (false, Now, FirstMs);
            StartReading();
            // at once, the finger that pressed Try may still be down (user 2026-12-17: Try didn't start until it lifted); a
            // touch that doesn't move isn't a try (Lifted), so pressing doesn't count
            SetHeld(true);
            Show();
        }

        private void EndCheck((string, string)? found)
        {
            StopReading();
            (_checking, _checked) = (false, found);
            Show();
        }

        // ------------------------------------------------------------ how alike a try is (detail option C, user 2026-12-17)

        /// <summary>The try over yours on the preview's pad: each set on its own middle (where it was drawn doesn't count),
        /// one scale for both, so a size difference shows as it is and the same size shows the shape alone.</summary>
        private static Canvas Overlay(GestureTake mine, GestureTake go, bool good)
        {
            double w = PageBase.PadW, h = PageBase.PadH, margin = 56;
            var c = new Canvas { Width = w, Height = h };
            static Point[] Mid(GestureTake t)
            {
                int n = t.Paths.Min(p => p.Length);
                var m = new Point[n];
                for (int k = 0; k < n; k++)
                    m[k] = new Point(t.Paths.Average(p => p[k].X), t.Paths.Average(p => p[k].Y));
                double cx = m.Average(p => p.X), cy = m.Average(p => p.Y);
                return m.Select(p => new Point(p.X - cx, p.Y - cy)).ToArray();
            }
            Point[] a = Mid(mine), b = Mid(go);
            double reach = a.Concat(b).Max(p => Math.Max(Math.Abs(p.X) / (w / 2 - margin), Math.Abs(p.Y) / (h / 2 - margin)));
            double k = reach > 0 ? 1 / reach : 1;
            void Draw(Point[] path, string color, double thick, double op)
            {
                var pts = new PointCollection();
                foreach (Point p in path)
                    pts.Add(new Point(w / 2 + p.X * k, h / 2 + p.Y * k));
                c.Children.Add(new Polyline { Points = pts, Stroke = Ui.B(color), StrokeThickness = thick, Opacity = op, StrokeLineJoin = PenLineJoin.Round, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round });
                var start = new Microsoft.UI.Xaml.Shapes.Ellipse { Width = thick * 2.2, Height = thick * 2.2, Fill = Ui.B(color), Opacity = op };
                Canvas.SetLeft(start, w / 2 + path[0].X * k - thick * 1.1);
                Canvas.SetTop(start, h / 2 + path[0].Y * k - thick * 1.1);
                c.Children.Add(start);
            }
            Draw(a, "dim", 16, 0.5);
            Draw(b, good ? "good" : "warn", 7, 1);
            return c;
        }

        // the matcher's difference as a share: 0 the same, 0.3 and over another gesture; 0.4 and over shows as 0% alike
        private const float NoneAlike = 0.4f;

        private static int Percent(float d) => (int)Math.Round(Math.Clamp(1 - d / NoneAlike, 0, 1) * 100);

        /// <summary>How alike a try is to this gesture, %; null when it can't be compared (other fingers, size, speed).</summary>
        private int? Alike(GestureTake go)
        {
            Gesture g = Made();
            return go.Fingers == g.Fingers && g.Difference(go with { Firm = g.Firm }) is float d ? Percent(d) : null;
        }

        /// <summary>How alike a try must be for this level to run it, %.</summary>
        private int Needs(string match) => (int)Math.Ceiling(Math.Clamp(1 - (Made() with { Match = match }).Limit / NoneAlike, 0, 1) * 100);

        /// <summary>The take of yours this try is closest to in size: the one it's compared with when it can't be in shape.</summary>
        private GestureTake Nearest(GestureTake go)
        {
            Gesture g = Made();
            GestureTake best = _takes[0];
            float bestD = float.MaxValue, bestR = float.MaxValue;
            foreach (GestureTake t in _takes)
            {
                if (go.Fingers == g.Fingers && GestureTake.Difference(t, go with { Firm = t.Firm }, !g.AnyHand) is float d)
                {
                    if (d < bestD)
                        (best, bestD) = (t, d);
                }
                else if (bestD == float.MaxValue && Math.Abs(Math.Log(Math.Max(go.Size, 0.1f) / Math.Max(t.Size, 0.1f))) is double r && r < bestR)
                    (best, bestR) = (t, (float)r);
            }
            return best;
        }

        /// <summary>
        /// A half circle from Different (left) to Same (right): ticks where each level starts (L, N, S, the picked one bold),
        /// green from the picked level on, a knob on the arc where the last try landed and its % in the middle; a try that
        /// can't be compared has no knob and a dash. Everything inside its own box: the labels sit outside the arc, the
        /// number inside it, nothing on top of anything else.
        /// </summary>
        private FrameworkElement Gauge(double w, double h)
        {
            const double sw = 10, tickOut = 4, labelGap = 9, under = 18;   // under: Different and Same below the ends
            double cx = w / 2, cy = h - under, r = Math.Min(cy - sw / 2 - tickOut - labelGap - 8, w / 2 - 34);
            var c = new Canvas { Width = w, Height = h, IsHitTestVisible = false };
            Point At(double pct, double radius)
            {
                double a = Math.PI - Math.PI * pct / 100;
                return new Point(cx + radius * Math.Cos(a), cy - radius * Math.Sin(a));
            }
            void Arc(double p0, double p1, string color, double op)
            {
                if (p1 - p0 < 0.5)
                    return;
                var fig = new PathFigure { StartPoint = At(p0, r), IsClosed = false, IsFilled = false };
                fig.Segments.Add(new ArcSegment { Point = At(p1, r), Size = new Size(r, r), SweepDirection = SweepDirection.Clockwise });
                var geo = new PathGeometry();
                geo.Figures.Add(fig);
                c.Children.Add(new Microsoft.UI.Xaml.Shapes.Path { Data = geo, Stroke = Ui.B(color), StrokeThickness = sw, Opacity = op });
            }
            void Place(FrameworkElement e, Point centre, double ew, double eh)
            {
                e.Width = ew;
                e.Height = eh;
                Canvas.SetLeft(e, centre.X - ew / 2);
                Canvas.SetTop(e, centre.Y - eh / 2);
                c.Children.Add(e);
            }
            TextBlock Centred(string v, double size, string color, bool semi = false)
            {
                var t = Ui.Text(v, size, color, semibold: semi);
                t.TextAlignment = TextAlignment.Center;
                return t;
            }
            int from = Needs(_match);
            // the arc in parts, a small gap where each level starts (ticks option A, user 2026-12-17: a dark notch and a
            // white tip looked broken); green from the picked level on
            var cuts = Gesture.Matches.Select(Needs).Append(0).Append(100).Distinct().OrderBy(p => p).ToArray();
            const double gap = 1.2;   // % of the arc, about 2 px
            for (int i = 0; i + 1 < cuts.Length; i++)
            {
                bool green = cuts[i] >= from;
                Arc(cuts[i] + (cuts[i] > 0 ? gap : 0), cuts[i + 1] - (cuts[i + 1] < 100 ? gap : 0), green ? "good" : "edge", green ? 0.85 : 0.7);
            }
            // the letters just outside the arc, each on its level's start; the picked one white and bold
            foreach (string m in Gesture.Matches)
            {
                bool now = m == _match;
                Place(Centred(m[..1], 11, now ? "text" : "dim", now), At(Needs(m), r + sw / 2 + 9), 14, 15);
            }
            // under each end of the arc, centred on it: which way is which
            Place(Centred("Different", 11, "dim"), new Point(cx - r, cy + 10), 60, 15);
            Place(Centred("Same", 11, "dim"), new Point(cx + r, cy + 10), 60, 15);
            // in the middle, one group: the number and, right under it, the word
            int? alike = !_checking && _tried is GestureTake t ? Alike(t) : null;
            bool tried = !_checking && _tried is not null;
            string color = alike is int a2 && a2 >= from ? "good" : tried ? "warn" : "dim";
            double inner = r - sw / 2, font = r >= 80 ? 24 : r >= 60 ? 20 : 15, numH = Math.Ceiling(font * 1.3), wordH = 15;
            double groupTop = cy - (r >= 60 ? 4 : 1) - (numH + wordH);   // the group's foot a little above the arc's ends
            Place(Centred(alike is int a1 ? $"{a1}%" : tried ? "–" : "", font, alike is null ? "dim" : "text", true), new Point(cx, groupTop + numH / 2), inner * 1.2, numH);
            Place(Centred(alike is not null ? "alike" : tried ? "can't compare" : "try it", 11, alike is null && tried ? "warn" : "dim"), new Point(cx, groupTop + numH + wordH / 2 - 2), inner * 1.6, wordH);
            if (alike is int pct)
            {
                Point k = At(pct, r);
                var knob = new Microsoft.UI.Xaml.Shapes.Ellipse { Fill = Ui.B(color == "good" ? "text" : "warn"), Stroke = Ui.B("paper"), StrokeThickness = 2 };
                Place(knob, k, sw + 6, sw + 6);
            }
            return c;
        }

        /// <summary>What was compared before the shape, each a line: fingers, size (up to 2.5 times), speed (up to 3 times);
        /// a cross says what kept a try from being compared at all.</summary>
        // the table under the gauge: a title row and three rows, a line under each; no frame (user 2026-12-17)
        private const double TitleH = 20;
        private static double TableH(double lineH) => TitleH + 1 + 5 * (lineH + 1);

        private FrameworkElement Compared(double w, double lineH)
        {
            // columns at fixed places: what, the try, what is allowed, the mark (user 2026-12-17: organized, plain numbers)
            // name | 16 | the try, right-aligned | 24 | allowed, right-aligned | the rest | mark: numbers line up on their right
            // edge as in any table, the same gaps between every column (user 2026-12-17)
            const double whatW = 60, tryW = 60, allowedW = 76, markW = 16, gap1 = 16, gap2 = 24;
            var list = new StackPanel { IsHitTestVisible = false, Width = w };
            Grid Row(double h)
            {
                var g = new Grid { Height = h };
                foreach (double cw in new[] { whatW, gap1, tryW, gap2, allowedW, -1, markW })
                    g.ColumnDefinitions.Add(new ColumnDefinition { Width = cw < 0 ? new GridLength(1, GridUnitType.Star) : new GridLength(cw) });
                return g;
            }
            void Cell(Grid g, int col, FrameworkElement e, bool right = false)
            {
                (e.VerticalAlignment, e.HorizontalAlignment) = (VerticalAlignment.Center, right ? HorizontalAlignment.Right : HorizontalAlignment.Left);
                Grid.SetColumn(e, col);
                g.Children.Add(e);
            }
            void Rule() => list.Children.Add(new Border { Height = 1, Background = Ui.B("divider") });
            var head = Row(TitleH);
            Cell(head, 2, Ui.Text("Your try", 11, "dim"), right: true);
            Cell(head, 4, Ui.Text("Allowed", 11, "dim"), right: true);
            list.Children.Add(head);
            Rule();
            void Line(string name, string? value, string allowed, bool ok)
            {
                var row = Row(lineH);
                Cell(row, 0, Ui.Text(name, 12, "dim"));
                var v = Ui.Text(value ?? "–", 12, value is null ? "edge" : ok ? "text" : "warn", semibold: value is not null && !ok);
                v.TextTrimming = TextTrimming.CharacterEllipsis;
                Cell(row, 2, v, right: true);
                Cell(row, 4, Ui.Text(allowed, 12, "dim"), right: true);
                // no try yet: a dashed circle, not checked yet (user 2026-12-17: the column shouldn't be empty)
                Cell(row, 6, value is null ? Lucide.Icon("circle-dashed", 13, "edge") : Lucide.Icon(ok ? "check" : "x", 13, ok ? "good" : "warn"), right: true);
                list.Children.Add(row);
                Rule();
            }
            Gesture g = Made();
            int fingers = g.Fingers;
            string Times(double r) => r >= 9.95 ? $"{r:0}×" : $"{r:0.0}×";
            // the shape, at the level picked: its worst gap (in % of its size) and how long its line is against yours
            string worstAllowed = g.WorstLimit is float wl ? $"≤ {wl * 100:0}%" : "any";
            string wobbleAllowed = g.WobbleLimit is float xl ? $"{1 / xl:0.00}–{xl:0.00}×" : "any";
            if (_checking || _tried is not GestureTake go)
            {
                Line("Fingers", null, $"{fingers}", true);
                Line("Size", null, "0.4–2.5×", true);
                Line("Speed", null, "0.3–3×", true);
                Line("Worst gap", null, worstAllowed, true);
                Line("Wobble", null, wobbleAllowed, true);
                return list;
            }
            GestureTake mine = Nearest(go);
            Line("Fingers", $"{go.Fingers}", $"{fingers}", go.Fingers == fingers);
            if (go.Still != mine.Still)
                Line("Size", go.Still ? "still" : "moved", mine.Still ? "still" : "0.4–2.5×", false);
            else if (go.Still)
                Line("Size", "still", "still", true);
            else
            {
                double r = go.Size / Math.Max(mine.Size, 0.1f);
                Line("Size", Times(r), "0.4–2.5×", r <= 2.5 && r >= 1 / 2.5);
            }
            // time taken against yours: over 1 slower, under 1 faster
            double sp = (double)go.Ms / Math.Max(mine.Ms, 1);
            bool fast = mine.Ms > go.Ms * 3 + 250, slow = go.Ms > mine.Ms * 3 + 250;
            Line("Speed", Times(sp), "0.3–3×", !fast && !slow);
            if (go.Fingers == fingers && g.Measure(go with { Firm = g.Firm }) is Gesture.Fit f)
            {
                Line("Worst gap", $"{f.Worst * 100:0}%", worstAllowed, g.WorstLimit is not float wMax || f.Worst <= wMax);
                Line("Wobble", Times(f.Wobble), wobbleAllowed, g.WobbleLimit is not float xMax || (f.Wobble <= xMax && f.Wobble >= 1 / xMax));
            }
            else
            {
                Line("Worst gap", null, worstAllowed, true);
                Line("Wobble", null, wobbleAllowed, true);
            }
            return list;
        }

        /// <summary>One go, matched as the agent matches it: against this gesture and the others that are on.</summary>
        /// <summary>A try's numbers into gestures.log, beside the agent's, to set the limits by (user 2026-12-17).</summary>
        private static void TryLog(string line)
        {
            try
            {
                System.IO.File.AppendAllText(System.IO.Path.Combine(Settings.Folder, "gestures.log"), $"{DateTime.Now:HH:mm:ss.fff} {line}{Environment.NewLine}");
            }
            catch (System.IO.IOException)
            {
                // the agent is writing: this one is left out
            }
        }

        private (string, string) Check(GestureTake go, string? match = null)
        {
            Gesture g = match is null ? Made() : Made() with { Match = match };
            if (go.Fingers != g.Fingers)
                return ($"That was {Fingers(go.Fingers)}, it needs {g.Fingers}", "warn");
            go = go with { Firm = g.Firm };
            if (g.Slides)
                return g.SlideTakes(go) ? ("It matches", "good") : ("Not the same direction", "warn");
            var others = _mine.Where((m, i) => i != _again && m.On && !m.Slides);
            Gesture? best = Gesture.Find(others.Append(g), go, anyStart: PressDraw);
            if (ReferenceEquals(best, g))
                return g.Difference(go) is float near ? ($"{Percent(near)}% alike: close enough for {g.Match}", "good") : ($"Close enough for {g.Match}", "good");
            if (best is not null)
                return ($"{best.Name} is closer: it would run", "warn");
            if (g.Difference(go) is not float d)
            {
                GestureTake mine = Nearest(go);
                double r = go.Size / Math.Max(mine.Size, 0.1f);
                return (go.Still != mine.Still ? (go.Still ? "Can't compare: it stayed still" : "Can't compare: yours stays still")
                    : r > 2.5 ? $"Can't compare: {r:0.0}× bigger than yours" : r < 1 / 2.5 ? $"Can't compare: {1 / r:0.0}× smaller than yours"
                    : go.Ms > mine.Ms * 3 + 250 ? "Can't compare: far slower than yours" : "Can't compare: far faster than yours", "warn");
            }
            int alike = Percent(d);
            if (g.Measure(go) is Gesture.Fit f && f.Average <= g.Limit)
            {
                // close on average, but not at its worst or in how its line goes (user 2026-12-17: a zigzag passed Strict)
                if (g.WorstLimit is float w && f.Worst > w)
                    return ($"{alike}% alike, but one part is far off: too different for {g.Match}", "warn");
                if (g.WobbleLimit is float x && f.Wobble > x)
                    return ($"{alike}% alike, but shakier than yours: too different for {g.Match}", "warn");
                if (g.WobbleLimit is float y && f.Wobble < 1 / y)
                    return ($"{alike}% alike, but smoother than yours: too different for {g.Match}", "warn");
            }
            return d <= (g with { Match = "Loose" }).Limit ? ($"{alike}% alike: too different for {g.Match}", "warn") : ($"{alike}% alike: too different, even for Loose", "warn");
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
        private Grid Cue(double room = 84, double dot = 26)
        {
            var g = new Grid { Width = room, Height = room, IsHitTestVisible = false };
            var ring = new Ellipse { Width = dot, Height = dot, Stroke = Ui.B(Ui.Finger), StrokeThickness = 1.5, RenderTransformOrigin = new global::Windows.Foundation.Point(0.5, 0.5) };
            var size = new ScaleTransform();
            ring.RenderTransform = size;
            g.Children.Add(ring);
            g.Children.Add(new Ellipse { Width = dot, Height = dot, Fill = _go ? Ui.B(Ui.Finger) : Ui.B("selection"), Stroke = Ui.B(_go ? Ui.Finger : "edge"), StrokeThickness = 1.5 });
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
        private Grid TimeLeft(double width = 120)
        {
            var g = new Grid { Width = width, Height = 3, Margin = new Thickness(0, 4, 0, 0), Opacity = _go ? 1 : 0, IsHitTestVisible = false };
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

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern IntPtr CreateCursor(IntPtr inst, int hotX, int hotY, int w, int h, byte[] and, byte[] xor);
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern IntPtr CopyIcon(IntPtr icon);
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool SetSystemCursor(IntPtr cursor, uint id);
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool SystemParametersInfo(uint action, uint param, IntPtr value, uint ini);

        // Windows' standard pointers: arrow, I-beam, wait, cross, up, the sizes, no, hand, starting, help
        private static readonly uint[] Pointers = { 32512, 32513, 32514, 32515, 32516, 32642, 32643, 32644, 32645, 32646, 32648, 32649, 32650, 32651 };
        private static bool s_hidden, s_restoreSet;

        /// <summary>
        /// The pointer out of sight while the trackpad draws, or back (user 2026-12-17: hiding it for this window only did
        /// nothing under WinUI): each of Windows' pointers made a blank one, then the user's own scheme read back. Read back
        /// too as the app ends however it ends, so it can't stay blank.
        /// </summary>
        private static void HidePointer(bool hide)
        {
            if (hide == s_hidden)
                return;
            s_hidden = hide;
            if (hide)
            {
                if (!s_restoreSet)
                {
                    s_restoreSet = true;
                    AppDomain.CurrentDomain.ProcessExit += (_, _) => HidePointer(false);
                    AppDomain.CurrentDomain.UnhandledException += (_, _) => HidePointer(false);
                }
                byte[] and = Enumerable.Repeat((byte)0xFF, 32 * 32 / 8).ToArray(), xor = new byte[32 * 32 / 8];
                IntPtr blank = CreateCursor(IntPtr.Zero, 0, 0, 32, 32, and, xor);
                if (blank == IntPtr.Zero)
                    return;
                foreach (uint id in Pointers)
                    SetSystemCursor(CopyIcon(blank), id);   // each takes its own copy
            }
            else
                SystemParametersInfo(0x57, 0, IntPtr.Zero, 0);   // SPI_SETCURSORS: the user's scheme again
        }

        private void SetHeld(bool held)
        {
            if (_held == held)
                return;
            _held = held;
            // the pointer hidden meanwhile, drawing or testing (user 2026-12-17); it stands still anyway, the agent holds it
            HidePointer(held);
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
            if (_checking && _say is not null)
            {
                _say.Children.Clear();
                _say.Children.Add(Cue(52, 16));
                _say.Children.Add(Ui.Text(_go ? "Draw now" : "Get ready", 13, _go ? "text" : "dim", semibold: true));
                _say.Children.Add(TimeLeft(96));
                foreach (FrameworkElement e in _say.Children.Cast<FrameworkElement>())
                    e.HorizontalAlignment = HorizontalAlignment.Center;
                return;
            }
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
                if (c.Tip && (!c.IsPalm || (_held && _capture.Tracks(c.Id))))   // a followed finger stays one, palm or not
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
            if ((_drawing || _checking) && _held && !_go && Now - _ringMs >= _ringFor)
            {
                _go = true;
                ShowHeld();
            }
            if (!_dirty)
                return;
            _dirty = false;
            bool drawing = _last is not null && _held;
            if (drawing && (_drawing || _checking) && !_go)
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
                _tried = go;
                var said = Check(go);
                Gesture made = Made();
                if (made.Measure(go with { Firm = made.Firm }) is Gesture.Fit fit)
                    TryLog($"try: {Called} at {made.Match}: average {fit.Average:0.00} of {made.Limit:0.00}, worst {fit.Worst:0.00}{(made.WorstLimit is float wl ? $" of {wl:0.00}" : "")}, wobble {fit.Wobble:0.00}{(made.WobbleLimit is float xl ? $" of {xl:0.00}" : "")}: {said.Item1}");
                EndCheck(said);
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
