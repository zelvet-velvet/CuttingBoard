using CuttingBoard.Agent;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;

namespace AmtPtpControlPanel.WinUI3.Pages
{
    /// <summary>
    /// The Tap back panel (Vellum Gestures tb-pop, option B), opened from the Tap back page (New pattern, a double click on a card, its ⋯): a flyout in the
    /// middle of the app, which dims behind it; a click outside or Esc closes it. Head (Move taps in 10 ms steps, Reset, Play
    /// pattern; Snap is "Move taps in 10 ms steps"); the patterns as cards (Single built in, then the user's own, each with ⋯ to save over, rename or delete
    /// it; a change to a built-in one is kept as a new card of yours); the time bar with Add tap at its end (drag a tap to move it); then, as
    /// on the Click page's Fine-tune, the feel pad, Thump and the feel row (words, the three numbers to type), and right of
    /// them the picked tap's inspector (previous and next, Starts at, copy its feel to all, delete). Saved to settings.ini
    /// as it changes; the agent reads it at each tap (no driver setting: no Apply, no admin).
    /// </summary>
    /// <summary>
    /// What a pattern panel edits: the tap back (300 ms, Single to reset to) or the number pad's hold (the hold and 300 ms
    /// after it, the On line between the countdown and the done taps). Times here are ms from the pattern's start.
    /// </summary>
    internal sealed class PatternKind
    {
        public required string Title, Icon, PlayText, ResetName;
        public required int Span, MaxTaps;
        public PatternTap[]? Reset;   // none: the first built-in
        public int OnLine = -1;   // where the hold turns on (ms), -1: no line
        public required Func<PatternTap[]> Load;
        public required Action<PatternTap[]> Save;
        public required Func<(string Name, string Desc, PatternTap[] Taps)[]> BuiltIns;   // the first is Reset's
        public required Func<List<(string Name, PatternTap[] Taps)>> GetSaved;
        public required Action<List<(string Name, PatternTap[] Taps)>> SetSaved;
        public required Func<List<PatternTap>, string> Total;
        public Action? Closed;

        /// <summary>The user's own card the panel opens on (-1: none): every edit is kept on it too, not only as the pattern now.</summary>
        public int Own = -1;
        /// <summary>A card just made (New pattern): its name is typed first.</summary>
        public bool Naming;

        /// <summary>Tabs in the head in place of the title (the gesture taps, user 2026-12-17): their names, the one open,
        /// which can be opened (one turned off is dimmed and says why), and how another is opened.</summary>
        public string[]? Tabs;
        public int Tab;
        public bool[]? TabOn;
        public string? TabOffTip;
        public Action<int>? PickTab;

        /// <summary>The lengths the bar can have (none: it has one of its own, the hold's), and the one picked.</summary>
        public int[] Lengths = Array.Empty<int>();
        public Action<int>? SetLength;

        /// <summary>A moment's pattern (the Tap back page).</summary>
        public static PatternKind For(TapMoment m, Action closed) => new()
        {
            Title = "Pattern", Icon = "vibrate", PlayText = "Play", ResetName = $"Reset to {m.First}", Reset = PatternTap.Preset(m.First),
            Span = m.Length, MaxTaps = m.OneTap ? 1 : PatternTap.MaxTaps, Closed = closed,
            Lengths = m.OneTap ? Array.Empty<int>() : PatternTap.Lengths, SetLength = v => m.Length = v,
            Load = () => m.Taps,
            Save = taps => m.Taps = taps,
            BuiltIns = () => PatternTap.Presets.Where(p => !m.OneTap || p.Taps.Length == 1).ToArray(),
            GetSaved = () => Settings.TapBackSaved,
            SetSaved = list => Settings.TapBackSaved = list,
            Total = taps => $"{m.Name}: " + (taps.Count == 1 ? "1 tap" : $"{taps.Count} taps, {taps[^1].At - taps[0].At} ms in all"),
        };

        /// <summary>
        /// The number pad's hold (Vellum Number pad · Hold pattern): the bar from 0 to 300 ms past On at, the countdown
        /// before the On line, the done taps after it. The built-in cards are the Countdown choices with When done after
        /// them; a pattern equal to one of those is saved as that pick, anything else as the user's own hold.
        /// </summary>
        public static PatternKind Hold(Action closed)
        {
            int hold = Settings.NumberPadHoldMs;
            PatternTap[] Real(PatternTap[] own) => own.Select(t => t with { At = Settings.HoldRealMs(t.At, hold) }).ToArray();
            PatternTap[] Own(PatternTap[] real) => real.Select(t => t with { At = Settings.HoldOwnTime(t.At, hold) }).OrderBy(t => t.At).ToArray();
            string[] descs = { "Built in, a tick each third", "Built in, faster to the end", "Built in, one tap near the end", "Built in, only when done" };
            string holdWords = Settings.Get(Settings.NumberPadHold, "1 s");
            return new PatternKind
            {
                Title = "Hold pattern", Icon = "timer", PlayText = "Play hold", ResetName = "Reset to Thirds",
                Span = hold + Settings.HoldDoneMs, MaxTaps = Settings.HoldMaxTaps, OnLine = hold, Closed = closed,
                Load = () => Real(Settings.NumberPadHoldTapsNow(true)),
                Save = taps =>
                {
                    var own = Own(taps);
                    string done = Settings.NumberPadDoneNow;
                    string? builtIn = Settings.NumberPadCountdowns.FirstOrDefault(c => Settings.NumberPadBuiltInHold(c, done, true).SequenceEqual(own));
                    if (builtIn is not null)
                        Settings.Set(Settings.NumberPadCountdown, builtIn);
                    Settings.Set(Settings.NumberPadHoldTaps, builtIn is null ? PatternTap.Format(own) : "");
                    SettingsPage.TellAgent();
                },
                BuiltIns = () => Settings.NumberPadCountdowns.Select((c, i) => (c, descs[i], Real(Settings.NumberPadBuiltInHold(c, Settings.NumberPadDoneNow, true)))).ToArray(),
                GetSaved = () => Settings.NumberPadHoldSavedList.Select(p => (p.Name, Real(p.Taps))).ToList(),
                SetSaved = list => Settings.NumberPadHoldSavedList = list.Select(p => (p.Name, Own(p.Taps))).ToList(),
                Total = taps =>
                {
                    int before = taps.Count(t => t.At < hold);
                    return $"{before} countdown {(before == 1 ? "tap" : "taps")}, {taps.Count - before} when done, a {holdWords} hold";
                },
            };
        }
    }

    internal sealed class TapBackPanel : Grid
    {
        private const double W = 880, H = 482;   // wider for the inspector beside the pad (was 760)
        private const double L = W - 232 - 16;   // the pad, Thump and the feel row; the inspector 232 right of them
        internal const int MaxSaved = 12;
        private readonly PatternKind _kind;
        private readonly List<PatternTap> _taps;
        private bool _snap;
        private int _sel;
        private int _renaming = -2;   // the saved card whose name is being typed (-2: none)
        private int _own = -1;        // the user's own card being edited along with the pattern (-1: none)
        private int _from, _to = -1;  // what Play plays, ms (-1: to the end); not saved
        private double _scrollX;      // the cards' scroll, kept when the panel is built again
        private TapTimeline? _timeline;
        private TextBlock? _word, _sub;
        private FeelNumbers? _numbers;
        private TextBox? _at;

        /// <summary>
        /// A panel in a flyout in the middle of the app window (not by the button that asked for it), the page dimmed
        /// behind it; a click outside or Esc closes it. <paramref name="w"/> and <paramref name="h"/> are its content's
        /// size: the flyout adds 20 / 16 padding and a 1 px border.
        /// </summary>
        public static Flyout ShowPanel(FrameworkElement from, double w, double h, Func<Flyout, FrameworkElement> make, Action? closed = null)
        {
            // the page dims behind the panel (user 2026-12-11)
            Application.Current.Resources["FlyoutLightDismissOverlayBackground"] = new SolidColorBrush(global::Windows.UI.Color.FromArgb(0x73, 0, 0, 0));
            var flyout = new Flyout { LightDismissOverlayMode = LightDismissOverlayMode.On };
            var style = new Style(typeof(FlyoutPresenter));
            style.Setters.Add(new Setter(Control.BackgroundProperty, Ui.B("tile")));
            style.Setters.Add(new Setter(Control.BorderBrushProperty, Ui.B("accent")));
            style.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(1)));
            style.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(20, 16, 20, 16)));
            style.Setters.Add(new Setter(Control.CornerRadiusProperty, new CornerRadius(12)));
            style.Setters.Add(new Setter(FrameworkElement.MaxWidthProperty, w + 80));
            style.Setters.Add(new Setter(FrameworkElement.MaxHeightProperty, 700.0));
            style.Setters.Add(new Setter(ScrollViewer.VerticalScrollBarVisibilityProperty, ScrollBarVisibility.Disabled));
            flyout.FlyoutPresenterStyle = style;
            flyout.Opening += (_, _) =>
            {
                try
                {
                    flyout.Content = make(flyout);
                }
                catch (Exception ex)
                {
                    // a panel that fails to build says so instead of not opening (the details go to the crash log)
                    System.IO.File.WriteAllText(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "CuttingBoard-crash.txt"), ex.ToString());
                    flyout.Content = Ui.Text($"This panel could not be built: {ex.Message}", 13, "loud");
                }
            };
            if (closed is not null)
                flyout.Closed += (_, _) => closed();
            if (from.XamlRoot?.Content is FrameworkElement root)
            {
                double pw = w + 40 + 2, ph = h + 32 + 2;
                flyout.ShowAt(root, new FlyoutShowOptions
                {
                    Position = new global::Windows.Foundation.Point(Math.Max(0, Math.Round((root.ActualWidth - pw) / 2)), Math.Max(0, Math.Round((root.ActualHeight - ph) / 2))),
                    Placement = FlyoutPlacementMode.BottomEdgeAlignedLeft,
                });
            }
            return flyout;
        }

        /// <summary>The pattern window in the middle of the app window.</summary>
        public static void ShowCentered(FrameworkElement from, PatternKind kind) => ShowPanel(from, W, H, _ => new TapBackPanel(kind), kind.Closed);

        /// <summary>
        /// The pattern window for several moments at once, each a tab in its head (the gesture taps, from Firm press,
        /// Vellum Gestures · Tap back editor): opens on the first that is on; one that is off can't be opened.
        /// </summary>
        /// <param name="start">The tab it opens on (-1: the first that is on).</param>
        /// <param name="closed">When it closes (the Tap back page draws itself again).</param>
        /// <param name="tab">Each tab opened, the first included (the Tap back page picks that moment too).</param>
        /// <param name="own">Your card the first tab opens on (-1: none); <paramref name="naming"/>: its name typed first.</param>
        public static void ShowMoments(FrameworkElement from, TapMoment[] moments, int start = -1, Action? closed = null,
                                       Action<TapMoment>? tab = null, int own = -1, bool naming = false)
        {
            int first = start >= 0 ? start : Math.Max(0, Array.FindIndex(moments, m => m.On));
            ShowPanel(from, W, H, fly => Tabbed(fly, moments, first, tab, own, naming), closed);
        }

        /// <summary>The gesture taps, a tab each: the same window from Firm press and from the Tap back page (user 2026-12-17).</summary>
        public static readonly TapMoment[] GestureMoments = { TapMoment.Ready, TapMoment.Run, TapMoment.No };   // in the order they come; the Tap back page lists them so too (user 2026-12-17)

        private static TapBackPanel Tabbed(Flyout fly, TapMoment[] moments, int open, Action<TapMoment>? tab = null, int own = -1, bool naming = false)
        {
            tab?.Invoke(moments[open]);
            var kind = PatternKind.For(moments[open], () => { });
            kind.Own = own;
            kind.Naming = naming;
            kind.Tabs = moments.Select(m => m.Name).ToArray();
            kind.Tab = open;
            kind.TabOn = moments.Select(m => m.On).ToArray();
            kind.TabOffTip = "Off: turn it on on the Tap back page";
            kind.Total = taps => taps.Count == 1 ? "1 tap" : $"{taps.Count} taps, {taps[^1].At - taps[0].At} ms in all";   // the tab names it
            kind.PickTab = i => fly.Content = Tabbed(fly, moments, i, tab);
            return new TapBackPanel(kind);
        }

        /// <summary>The head's tabs, drawn as Ui.Segmented's; one that can't be opened is dimmed, its tip says why.</summary>
        private Border TabBar(string[] tabs)
        {
            double segW = 0;
            foreach (var o in tabs)
            {
                var probe = Ui.Text(o, 13, semibold: true);
                probe.Measure(new global::Windows.Foundation.Size(double.PositiveInfinity, double.PositiveInfinity));
                segW = Math.Max(segW, probe.DesiredSize.Width);
            }
            segW = Math.Ceiling(segW) + 20;
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            for (int i = 0; i < tabs.Length; i++)
            {
                bool open = i == _kind.Tab, can = open || (_kind.TabOn?[i] ?? true);   // the open one shows as open, off or not (the Tap back page edits one that's off)
                var t = Ui.Text(tabs[i], 13, open ? "onaccent" : "dim", semibold: open);
                t.HorizontalAlignment = HorizontalAlignment.Center;
                t.VerticalAlignment = VerticalAlignment.Center;
                var p = new Pressable(tabs[i]) { Width = segW, Height = 28, CornerRadius = new CornerRadius(6), Child = t, Fill = open ? "accent" : null, Hover = open || !can ? null : "selection" };
                if (!can)
                {
                    p.Opacity = 0.35;
                    ToolTipService.SetToolTip(p, _kind.TabOffTip);
                }
                else if (!open)
                {
                    int k = i;
                    p.Pressed += () => _kind.PickTab?.Invoke(k);
                }
                row.Children.Add(p);
            }
            return new Border
            {
                Height = 32, Padding = new Thickness(1), CornerRadius = new CornerRadius(8), Background = Ui.B("paper"),
                BorderBrush = Ui.B("edge"), BorderThickness = new Thickness(1), Child = row,
            };
        }

        private TapBackPanel(PatternKind kind)
        {
            Width = W;
            Height = H;
            _kind = kind;
            _taps = kind.Load().ToList();
            _own = kind.Own;
            // the pattern in use is one of your cards: edits go on to it, as if it had just been picked (opened again,
            // a change made a new card each time, user 2026-12-16)
            if (_own < 0)
                _own = kind.GetSaved().FindIndex(p => p.Taps.SequenceEqual(_taps));
            if (kind.Naming && kind.Own >= 0)
            {
                _renaming = kind.Own;
                _scrollX = 1e6;   // the new card in view
            }
            _snap = Settings.GetBool(Settings.GesturesTapBackSnap, true);
            Build();
        }

        private PatternTap Sel => _taps[_sel];

        private void Save()
        {
            _kind.Save(_taps.ToArray());
            var list = _kind.GetSaved();
            if (_own >= list.Count)
                _own = -1;
            if (_own >= 0)
            {
                // the card being edited follows (user 2026-12-15: New pattern makes a card of your own, then you shape it)
                if (!list[_own].Taps.SequenceEqual(_taps))
                {
                    list[_own] = (list[_own].Name, _taps.ToArray());
                    _kind.SetSaved(list);
                }
                return;
            }
            if (OnACard(list))
                return;
            // changed from a built-in one: kept as a card of your own, the built-in one stays as it was (no Save as new,
            // user 2026-12-15: it was greyed until a tap changed, and asked for one change first)
            if (list.Count >= MaxSaved)
            {
                Said($"Not on a card: {MaxSaved} of your own already");
                return;
            }
            string name = NextName(list);
            list.Add((name, _taps.ToArray()));
            _kind.SetSaved(list);
            _own = list.Count - 1;
            _scrollX = 1e6;   // the new card in view (ChangeView stops at the end)
            DispatcherQueue.TryEnqueue(() =>
            {
                Build();
                Said($"Kept as {name}, yours: ⋯ to rename");
            });
        }

        private bool OnACard(List<(string Name, PatternTap[] Taps)> saved) =>
            saved.Any(p => p.Taps.SequenceEqual(_taps)) || _kind.BuiltIns().Any(b => b.Taps.SequenceEqual(_taps));

        /// <summary>The line under the title: why nothing played (warn), or the pattern's length again.</summary>
        private void Said(string? problem)
        {
            if (_sub is null)
                return;
            _sub.Text = problem ?? (_kind.Tabs is null ? Total() : "");
            ToolTipService.SetToolTip(_sub, problem);
            _sub.Foreground = Ui.B(problem is null ? "dim" : "warn");
        }

        private string Total() => _kind.Total(_taps);

        private static string Count(PatternTap[] taps) => taps.Length == 1 ? "1 tap" : $"{taps.Length} taps";

        private void Build()
        {
            Children.Clear();
            _sel = Math.Clamp(_sel, 0, _taps.Count - 1);

            // head: the tile and title, the total under it; Move taps in 10 ms steps, Reset, Play pattern on the right
            Add(new Border
            {
                Width = 32, Height = 32, CornerRadius = new CornerRadius(8), Background = Ui.B("paper"), BorderBrush = Ui.B("line"),
                BorderThickness = new Thickness(1), Child = Lucide.Icon(_kind.Icon, 16, "accent"),
            }, 0, 2);
            Border? tabBar = _kind.Tabs is { } tabs ? TabBar(tabs) : null;
            if (tabBar is not null)
                Add(tabBar, 44, 0);
            else
                Add(Ui.Text(_kind.Title, 15, bold: true), 44, 0);
            _sub = Ui.Text(Total(), 13, "dim");
            _sub.TextWrapping = TextWrapping.Wrap;
            _sub.MaxLines = 2;
            _sub.LineHeight = 15;
            _sub.TextTrimming = TextTrimming.CharacterEllipsis;
            if (tabBar is not null)
            {
                // under the tabs, only when something is wrong (why nothing played): the head has no room for the length,
                // and the tab says which tap it is (user 2026-12-17: the Length control ran over the tabs)
                _sub.FontSize = 11;
                _sub.MaxLines = 1;
                _sub.Text = "";
                Add(_sub, 44, 34, 600);
            }
            else
                Add(_sub, 44, 22, _kind.Lengths.Length > 0 ? 296 - 44 - 12 : 400);   // left of Length (user 2026-12-15: ran under it)
            var right = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 2, 0, 0) };
            var snapLabel = Ui.Text("10 ms steps", 13, "dim");
            const string snapTip = "On: dragging or adding a tap lands on 10, 20, 30 ms… so gaps are round numbers. Off: any millisecond. A time you type is kept as typed.";
            ToolTipService.SetToolTip(snapLabel, snapTip);
            snapLabel.Margin = new Thickness(0, 0, 4, 0);
            right.Children.Add(snapLabel);
            var snapSw = Ui.Switch(_snap, on =>
            {
                _snap = on;
                Settings.SetBool(Settings.GesturesTapBackSnap, on);
            });
            snapSw.VerticalAlignment = VerticalAlignment.Center;
            ToolTipService.SetToolTip(snapSw, snapTip);
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(snapSw, "Move taps in 10 ms steps");
            snapSw.Margin = new Thickness(0, 0, 4, 0);
            right.Children.Add(snapSw);
            var reset = Square("rotate-ccw", _kind.ResetName);
            reset.Click += (_, _) =>
            {
                _own = -1;   // the moment goes back; your card stays as it is
                Use(_kind.Reset ?? _kind.BuiltIns()[0].Taps);
            };
            right.Children.Add(reset);
            var play = Ui.Button(_kind.PlayText, primary: true, icon: "play", width: _kind.PlayText.Length > 6 ? 146 : 84);
            ToolTipService.SetToolTip(play, "Plays from one mark over the bar to the other, the whole length unless you drag them");
            play.Click += (_, _) => PatternPlay.Run(_taps.ToArray(), _from, _to < 0 ? _kind.Span : _to, _timeline, Said);
            right.Children.Add(play);
            Children.Add(right);
            if (_kind.Lengths.Length > 0)
            {
                var length = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
                length.Children.Add(Ui.Text("Length", 13, "dim"));
                length.Children.Add(Ui.Segmented(_kind.Lengths.Select(l => l == _kind.Lengths[^1] ? $"{l} ms" : l.ToString()).ToArray(), Array.IndexOf(_kind.Lengths, _kind.Span), i =>
                {
                    if (_taps[^1].At > _kind.Lengths[i])
                    {
                        string why = $"The last tap is at {_taps[^1].At} ms: move it first";
                        DispatcherQueue.TryEnqueue(() =>
                        {
                            Build();
                            Said(why);
                        });
                        return;
                    }
                    _kind.Span = _kind.Lengths[i];
                    _kind.SetLength?.Invoke(_kind.Span);
                    (_from, _to) = (0, -1);
                    DispatcherQueue.TryEnqueue(Build);
                }));
                ToolTipService.SetToolTip(length, "300 ms fits a gesture: a tap is only felt with a finger on the trackpad, and they are off soon after. Longer is for a finger that stays");
                if (tabBar is not null)
                {
                    // with tabs, at the head of the right-hand group, its word only in the tip
                    length.Children.RemoveAt(0);
                    length.Margin = new Thickness(0, -2, 8, 0);
                    right.Children.Insert(0, length);
                }
                else
                    Add(length, 296, 2);
            }

            // the patterns: the built-in ones (Single, then the rest when Settings shows them), then the user's own;
            // five fit, more scroll sideways (the wheel scrolls them too)
            var saved = _kind.GetSaved();
            var cards = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            foreach (var b in _kind.BuiltIns())
                cards.Children.Add(PatternCard(b.Name, b.Desc, b.Taps, -1));
            for (int i = 0; i < saved.Count; i++)
                cards.Children.Add(PatternCard(saved[i].Name, "Yours, " + Count(saved[i].Taps), saved[i].Taps, i));
            var scroll = new ScrollViewer
            {
                Content = cards, Height = 84, Width = W, HorizontalScrollMode = ScrollMode.Enabled, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                VerticalScrollMode = ScrollMode.Disabled, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled, Padding = new Thickness(0, 0, 0, 12),
            };
            Ui.StopAtEnds(scroll);   // a mouse wheel turns sideways here: the cards only scroll that way
            if (_scrollX > 0)
                scroll.Loaded += (_, _) => scroll.ChangeView(_scrollX, null, null, disableAnimation: true);
            scroll.ViewChanged += (_, _) => _scrollX = scroll.HorizontalOffset;
            Add(scroll, 0, 52);

            // the time bar, Add tap at its end (level with the track)
            _timeline = new TapTimeline { Width = W - 120, Height = 94, Span = _kind.Span, OnLine = _kind.OnLine };
            _timeline.SetRange(_from, _to < 0 ? _kind.Span : _to);
            _timeline.Ranged += (from, to) => (_from, _to) = (from, to >= _kind.Span ? -1 : to);
            _timeline.Show(_taps, _sel);
            _timeline.Picked += i =>
            {
                _sel = i;
                Build();
            };
            _timeline.Moved += at =>
            {
                at = Math.Clamp(_snap ? (int)Math.Round(at / 10.0) * 10 : at, 0, _kind.Span);
                if (at == Sel.At)
                    return;
                _taps[_sel] = Sel with { At = at };
                _timeline.Show(_taps, _sel);
                if (_at is not null)
                    _at.Text = at.ToString();   // the digits; ms is beside them
            };
            _timeline.Released += () =>
            {
                Sort();
                Save();
                Build();
            };
            Add(_timeline, 0, 140);
            var add = Ui.Button("Add tap", icon: "plus", width: 104);
            add.IsEnabled = _taps.Count < _kind.MaxTaps;
            add.Click += (_, _) => AddTap();
            Add(add, W - 104, 140 + 30);
            Add(Ui.Divider(new Thickness(0)), 0, 244, W);

            // as on the Click page's Fine-tune: the pad and Thump, the feel row under them
            const double top = 256, padH = 168;
            var pad = new FeelPad { Width = L - 72, Height = padH };
            pad.SetPoints(_taps.Select(t => (t.Snap, t.Strength)).ToList(), _sel);
            pad.Picked += i =>
            {
                _sel = i;
                Build();
            };
            pad.Moved += (snap, strength) =>
            {
                _taps[_sel] = Sel with { Snap = snap, Strength = strength };
                Felt();
            };
            pad.Released += () => Save();
            bool quiet = PatternPlay.Quiet;
            pad.SnapOff = quiet;
            Add(pad, 0, top);
            if (quiet)
            {
                // silent clicking drops Snap and Thump as it plays: said where they're set (user 2026-12-16)
                var note = Ui.Text("Silent clicks: Snap and Thump don't play", 11, "dim");
                ToolTipService.SetToolTip(note, "Turn Quiet with silent clicks off on the Tap back page to hear them");
                Add(note, 8, top + 6);
            }
            var thump = new VSlider("waves", "Thump", Sel.Thump, PatternTap.MaxThump) { Height = padH };
            if (quiet)
            {
                thump.Opacity = 0.35;
                ToolTipService.SetToolTip(thump, "Not played with silent clicks (Tap back page: Quiet with silent clicks)");
            }
            thump.Changed += v =>
            {
                _taps[_sel] = Sel with { Thump = v };
                Felt();
            };
            thump.Released += () => Save();
            Add(thump, L - 64, top);
            Add(Ui.Divider(new Thickness(0)), 0, top + padH + 10, L);
            var row = new Grid { Width = L, Height = H - (top + padH + 11) };
            var ic = Lucide.Icon("vibrate", 18, "dim");
            ic.HorizontalAlignment = HorizontalAlignment.Left;
            row.Children.Add(ic);
            _word = Ui.Text(FeelWords(), 14, "accent", semibold: true);
            _word.VerticalAlignment = VerticalAlignment.Center;
            _word.TextTrimming = TextTrimming.CharacterEllipsis;
            _word.Margin = new Thickness(32, 0, 264, 0);   // clear of the numbers (as on the Click page)
            row.Children.Add(_word);
            _numbers = new FeelNumbers(PatternTap.MaxThump, size: 14, editable: true, color: "text");
            _numbers.Show(Sel.Strength, Sel.Snap, Sel.Thump);
            _numbers.Typed += (strength, snap, thumpV) =>
            {
                _taps[_sel] = Sel with { Strength = strength, Snap = snap, Thump = thumpV };
                Save();
                Build();
            };
            _numbers.HorizontalAlignment = HorizontalAlignment.Right;
            _numbers.VerticalAlignment = VerticalAlignment.Center;
            _numbers.Margin = new Thickness(0, 0, 0, 2);   // mono digits sit low in their line (measured on the Click page)
            row.Children.Add(_numbers);
            Add(row, 0, top + padH + 11);

            Add(Inspector(), L + 16, top);
        }

        /// <summary>The picked tap: previous and next, Starts at, its feel copied to all the taps, delete.</summary>
        private Border Inspector()
        {
            var g = new Grid();
            var prev = Square("chevron-left", "Previous tap", 28);
            prev.IsEnabled = _sel > 0;
            prev.Click += (_, _) => { _sel--; Build(); };
            prev.HorizontalAlignment = HorizontalAlignment.Left;
            prev.VerticalAlignment = VerticalAlignment.Top;
            g.Children.Add(prev);
            var which = Ui.Text($"Tap {_sel + 1} of {_taps.Count}", 14, semibold: true);
            which.HorizontalAlignment = HorizontalAlignment.Center;
            which.VerticalAlignment = VerticalAlignment.Top;
            which.Margin = new Thickness(0, 4, 0, 0);
            g.Children.Add(which);
            var next = Square("chevron-right", "Next tap", 28);
            next.IsEnabled = _sel < _taps.Count - 1;
            next.Click += (_, _) => { _sel++; Build(); };
            next.HorizontalAlignment = HorizontalAlignment.Right;
            next.VerticalAlignment = VerticalAlignment.Top;
            g.Children.Add(next);
            g.Children.Add(new Border { Height = 1, Background = Ui.B("divider"), VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 40, 0, 0) });

            var starts = new Grid { Height = 32, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 52, 0, 0) };
            var timer = Lucide.Icon("timer", 16, "dim");
            timer.HorizontalAlignment = HorizontalAlignment.Left;
            starts.Children.Add(timer);
            var label = Ui.Text("Starts at", 13, "dim");
            label.VerticalAlignment = VerticalAlignment.Center;
            label.Margin = new Thickness(24, 0, 0, 0);
            starts.Children.Add(label);
            // a number you type (design rule: as the Click page's numbers): the digits, then ms
            var at = Ui.NumberEdit(Sel.At.ToString(), "ms", 52, 14, typed =>
            {
                string digits = new(typed.Where(char.IsDigit).ToArray());
                int v = int.TryParse(digits, out int n) ? Math.Clamp(n, 0, _kind.Span) : Sel.At;
                if (v != Sel.At)
                {
                    _taps[_sel] = Sel with { At = v };
                    Sort();
                    Save();
                    DispatcherQueue.TryEnqueue(Build);   // not while the field is still committing
                }
                return v.ToString();
            }, tip: "When this tap starts, in ms, then Enter");
            at.HorizontalAlignment = HorizontalAlignment.Right;
            _at = at.Children.OfType<TextBox>().First();
            starts.Children.Add(at);
            g.Children.Add(starts);
            var gap = Ui.Text(_sel == 0 ? "The first tap: it starts here" : $"+{Sel.At - _taps[_sel - 1].At} ms after tap {_sel}", 12, "dim");
            gap.VerticalAlignment = VerticalAlignment.Top;
            gap.Margin = new Thickness(24, 90, 0, 0);
            g.Children.Add(gap);

            var copy = Ui.Button("Same feel for every tap", icon: "copy");
            copy.HorizontalAlignment = HorizontalAlignment.Stretch;
            copy.VerticalAlignment = VerticalAlignment.Bottom;
            copy.Margin = new Thickness(0, 0, 0, 40);
            copy.IsEnabled = _taps.Count > 1 && _taps.Any(t => (t.Strength, t.Snap, t.Thump) != (Sel.Strength, Sel.Snap, Sel.Thump));
            copy.Click += (_, _) =>
            {
                for (int i = 0; i < _taps.Count; i++)
                    _taps[i] = _taps[i] with { Strength = Sel.Strength, Snap = Sel.Snap, Thump = Sel.Thump };
                Save();
                Build();
            };
            ToolTipService.SetToolTip(copy, "Give all the taps this tap's strength, snap and thump");
            g.Children.Add(copy);
            var del = Ui.Button("Delete this tap", icon: "trash-2");
            del.HorizontalAlignment = HorizontalAlignment.Stretch;
            del.VerticalAlignment = VerticalAlignment.Bottom;
            del.IsEnabled = _taps.Count > 1;
            del.Click += (_, _) =>
            {
                _taps.RemoveAt(_sel);
                _sel = Math.Max(0, _sel - 1);
                Save();
                Build();
            };
            g.Children.Add(del);
            return new Border
            {
                Width = W - L - 16, Height = H - 256, CornerRadius = new CornerRadius(10), Background = Ui.B("paper"), BorderBrush = Ui.B("line"),
                BorderThickness = new Thickness(1), Padding = new Thickness(12), Child = g,
            };
        }

        private static readonly double CardW = Math.Floor((W - 4 * 8) / 5);

        /// <summary>
        /// A pattern's card: its taps drawn small, its name and what it is; picked (accent) when it is the pattern now.
        /// The user's own (<paramref name="index"/> 0 up) have ⋯: save the pattern now over it, rename, delete.
        /// </summary>
        private Grid PatternCard(string name, string desc, PatternTap[] taps, int index)
        {
            bool chosen = taps.SequenceEqual(_taps);
            var card = new Grid { Width = CardW, Height = 72 };
            var bg = new Border
            {
                CornerRadius = new CornerRadius(10), Background = Ui.B(chosen ? "selection" : "paper"),
                BorderBrush = Ui.B(chosen ? "accent" : "line"), BorderThickness = new Thickness(chosen ? 2 : 1),
            };
            card.Children.Add(bg);
            card.Children.Add(Surface(bg, chosen ? "selection" : "paper", name, index >= 0 ? $"{name}: click to use it, ⋯ to save over, rename or delete it" : "Click to use it", () =>
            {
                if (_renaming == index)
                    return;
                _own = index;   // your own card: edits now go to it; a built-in one stays as it is
                if (chosen)
                    Build();
                else
                    Use(taps);
            }));
            card.Children.Add(MiniPattern(taps, CardW - 24 - 58, _kind.OnLine >= 0 ? _kind.Span : -1, _kind.OnLine));
            if (index >= 0 && _renaming == index)
            {
                var box = Ui.TextField(name, CardW - 16);
                box.MinHeight = 0;
                box.Height = 30;
                box.VerticalAlignment = VerticalAlignment.Bottom;
                box.Margin = new Thickness(8, 0, 8, 8);
                box.MaxLength = 24;
                void Done(bool keep)
                {
                    if (_renaming != index)
                        return;
                    _renaming = -2;
                    string clean = Settings.CleanName(box.Text);
                    var list = _kind.GetSaved();
                    if (keep && clean.Length > 0 && index < list.Count)
                    {
                        list[index] = (clean, list[index].Taps);
                        _kind.SetSaved(list);
                    }
                    Build();
                }
                box.KeyDown += (_, e) =>
                {
                    if (e.Key is global::Windows.System.VirtualKey.Enter or global::Windows.System.VirtualKey.Escape)
                    {
                        e.Handled = true;   // Esc ends the typing, not the panel
                        Done(e.Key == global::Windows.System.VirtualKey.Enter);
                    }
                };
                box.LostFocus += (_, _) => Done(true);
                box.Loaded += (_, _) => box.Focus(FocusState.Programmatic);
                card.Children.Add(box);
            }
            else
            {
                var n = Ui.Text(name, 13, semibold: true);
                n.VerticalAlignment = VerticalAlignment.Bottom;
                n.TextTrimming = TextTrimming.CharacterEllipsis;
                n.Margin = new Thickness(12, 0, 12, 24);
                card.Children.Add(n);
                var d = Ui.Text(desc, 11, "dim");
                d.VerticalAlignment = VerticalAlignment.Bottom;
                d.Margin = new Thickness(12, 0, 0, 8);
                card.Children.Add(d);
            }
            if (chosen)
                card.Children.Add(new Border
                {
                    Width = 18, Height = 18, CornerRadius = new CornerRadius(9), Background = Ui.B("accent"), HorizontalAlignment = HorizontalAlignment.Right,
                    VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 8, index >= 0 ? 36 : 8, 0), Child = Lucide.Icon("check", 12, "onaccent"),
                });
            if (index >= 0)
            {
                var more = Ui.IconButton("ellipsis", $"More for {name}");
                more.Width = more.Height = 24;
                more.HorizontalAlignment = HorizontalAlignment.Right;
                more.VerticalAlignment = VerticalAlignment.Top;
                more.Margin = new Thickness(0, 5, 6, 0);
                more.Tapped += (_, e) => e.Handled = true;   // the menu, not the card
                var menu = new MenuFlyout();
                var over = new MenuFlyoutItem { Text = "Save the pattern now here", IsEnabled = !chosen };
                over.Click += (_, _) =>
                {
                    var list = _kind.GetSaved();
                    if (index < list.Count)
                    {
                        list[index] = (list[index].Name, _taps.ToArray());
                        _kind.SetSaved(list);
                    }
                    Build();
                };
                var rename = new MenuFlyoutItem { Text = "Rename" };
                rename.Click += (_, _) =>
                {
                    _renaming = index;
                    Build();
                };
                var remove = new MenuFlyoutItem { Text = "Delete" };
                remove.Click += (_, _) =>
                {
                    var list = _kind.GetSaved();
                    if (index < list.Count)
                    {
                        list.RemoveAt(index);
                        _kind.SetSaved(list);
                    }
                    _own = _own == index ? -1 : _own > index ? _own - 1 : _own;
                    Build();
                };
                menu.Items.Add(over);
                menu.Items.Add(rename);
                menu.Items.Add(new MenuFlyoutSeparator());
                menu.Items.Add(remove);
                more.Flyout = menu;
                card.Children.Add(more);
            }
            ClickThrough(card);
            return card;
        }

        /// <summary>The card's text, drawing and check let clicks through to its button (⋯ and a name being typed don't).</summary>
        private static void ClickThrough(Grid card)
        {
            foreach (var c in card.Children.OfType<FrameworkElement>())
                if (c is not Button && c is not TextBox)
                    c.IsHitTestVisible = false;
        }

        /// <summary>Pattern 1, 2…: the first not taken.</summary>
        internal static string NextName(List<(string Name, PatternTap[] Taps)> saved)
        {
            var names = saved.Select(p => p.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
            int k = saved.Count + 1;
            while (names.Contains($"Pattern {k}"))
                k++;
            return $"Pattern {k}";
        }

        /// <summary>
        /// A card's click: a button with no look of its own across the whole card, under its text and drawing (those
        /// let clicks through); the card's background shows hover and press. Also what Tab, Enter and screen readers use.
        /// </summary>
        internal static Button Surface(Border bg, string fill, string name, string tip, Action click)
        {
            var b = new Button
            {
                HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Stretch, Padding = new Thickness(0),
                Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent), BorderThickness = new Thickness(0), CornerRadius = new CornerRadius(10),
            };
            foreach (string state in new[] { "PointerOver", "Pressed" })
            {
                b.Resources["ButtonBackground" + state] = new SolidColorBrush(Microsoft.UI.Colors.Transparent);
                b.Resources["ButtonBorderBrush" + state] = new SolidColorBrush(Microsoft.UI.Colors.Transparent);
            }
            b.PointerEntered += (_, _) => bg.Background = Ui.B("selection");
            b.PointerExited += (_, _) => bg.Background = Ui.B(fill);
            b.Click += (_, _) => click();
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(b, name);
            ToolTipService.SetToolTip(b, tip);
            return b;
        }

        /// <summary>A feel changed while dragging: the words and the time bar's pulse follow (saved on release).</summary>
        /// <summary>The picked tap in words, as it plays (with silent clicks, without Snap and Thump).</summary>
        private string FeelWords() => PatternPlay.Quiet ? FeelPad.Words(Sel.Strength, 0, 0) : FeelPad.Words(Sel.Strength, Sel.Snap, Sel.Thump);

        private void Felt()
        {
            if (_word is not null)
                _word.Text = FeelWords();
            _numbers?.Show(Sel.Strength, Sel.Snap, Sel.Thump);
            _timeline?.Show(_taps, _sel);
        }

        /// <summary>A card's pattern becomes the one being edited (and the one the agent plays).</summary>
        private void Use(PatternTap[] taps)
        {
            _taps.Clear();
            _taps.AddRange(taps);
            _sel = 0;
            Save();
            Build();
        }

        /// <summary>A new tap after the picked one: halfway to the next, or 60 ms on (inside 300), with the picked one's feel.</summary>
        private void AddTap()
        {
            int at = _sel < _taps.Count - 1 ? (Sel.At + _taps[_sel + 1].At) / 2 : Math.Min(Sel.At + 60, _kind.Span);
            if (_snap)
                at = (int)Math.Round(at / 10.0) * 10;
            _taps.Insert(_sel + 1, Sel with { At = at });
            _sel++;
            Sort();
            Save();
            Build();
        }

        /// <summary>Taps in time order, the picked one still picked.</summary>
        private void Sort()
        {
            var picked = _taps[_sel];
            var sorted = _taps.Select((t, i) => (t, i)).OrderBy(x => x.t.At).ThenBy(x => x.i).ToList();
            _taps.Clear();
            _taps.AddRange(sorted.Select(x => x.t));
            _sel = sorted.FindIndex(x => x.t == picked);
        }

        private static Button Square(string icon, string name, double size = 32)
        {
            var b = Ui.IconButton(icon, name);
            b.Width = b.Height = size;
            b.BorderThickness = new Thickness(1);
            Ui.Paint(b, "paper", "edge");
            return b;
        }

        /// <summary>A card's taps drawn small: across their own length, or a fixed <paramref name="span"/> with the On line.</summary>
        internal static Canvas MiniPattern(PatternTap[] taps, double w, int span = -1, int onLine = -1)
        {
            var c = new Canvas { Width = w, Height = 20, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(12, 9, 0, 0), IsHitTestVisible = false };
            double length = span > 0 ? span : taps.Length > 0 ? taps[^1].At + 60 : 60;
            if (onLine >= 0)
            {
                var on = new Border { Width = 1, Height = 20, Background = Ui.B("accent"), Opacity = 0.35 };
                Canvas.SetLeft(on, 9 + Math.Round((w - 18) * onLine / length));
                c.Children.Add(on);
            }
            foreach (var t in taps)
                TapTimeline.Pulse(c, 9 + Math.Round((w - 18) * t.At / length), 10, Math.Min(20, 18 * Math.Sqrt(t.Strength / 255.0) * 1.6), 1, t, 0.6);
            return c;
        }

        private void Add(FrameworkElement e, double x, double y, double width = double.NaN)
        {
            e.HorizontalAlignment = HorizontalAlignment.Left;
            e.VerticalAlignment = VerticalAlignment.Top;
            if (!double.IsNaN(width))
                e.Width = width;
            e.Margin = new Thickness(x, y, 0, 0);
            Children.Add(e);
        }
    }

    /// <summary>
    /// The time bar (Vellum tbp-tr): the ruler (labels every 50 ms, the last with its unit; a tick every 10, taller every
    /// 50), the track 36 high with a middle line, each tap a pulse drawn from its feel (<see cref="Pulse"/>), as tall as its strength on the
    /// pad's square-root scale; the picked one solid, the others faded), the picked tap's guide line, and the gaps
    /// measured under the track. Press a tap to pick it, drag to move it.
    /// </summary>
    internal sealed class TapTimeline : Grid
    {
        private const double TrackY = 28, TrackH = 36, Inset = 15;   // the pulses' centres from Inset to the width less Inset
        private readonly Canvas _c = new() { Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent) };
        private List<PatternTap> _taps = new();
        private int _sel;
        private bool _drag;
        private double _grab;   // where in its pulse the tap was taken, px from its start: a drag keeps it under the pointer

        public event Action<int>? Picked;
        public event Action<int>? Moved;   // the picked tap's new time, in ms (before snapping)

        /// <summary>How long the bar is (ms) and where its On line is (-1: none; the hold's).</summary>
        public int Span { get; init; } = PatternTap.Lengths[0];
        /// <summary>Only shown: no tap picked or moved, no marks to drag.</summary>
        public bool Still { get; init; }
        public int OnLine { get; init; } = -1;
        public event Action? Released;

        public TapTimeline()
        {
            Children.Add(_c);
            SizeChanged += (_, _) => Draw();
            _c.PointerPressed += (_, e) =>
            {
                var p = e.GetCurrentPoint(_c).Position;
                if (Still)
                    return;
                if (p.Y < TrackY - 4 && _to > 0)
                {
                    // the ruler: the nearer of the two marks, what Play plays
                    _mark = Math.Abs(p.X - X(_from)) <= Math.Abs(p.X - X(_to)) ? 1 : 2;
                    if (!_c.CapturePointer(e.Pointer))
                        _mark = 0;
                    MoveMark(p.X);
                    return;
                }
                if (p.Y < TrackY - 4 || p.Y > TrackY + TrackH + 4)
                    return;
                // the pulse starts at its time and runs right as long as it is drawn: anywhere on it takes it
                int near = -1;
                double best = 8;
                for (int i = 0; i < _taps.Count; i++)
                {
                    double x0 = X(_taps[i].At), x1 = x0 + PulseWidth(_taps[i]);
                    double d = (p.X < x0 - 6 ? x0 - 6 - p.X : p.X > x1 ? p.X - x1 : 0) + Math.Abs(p.X - x0) * 0.001;
                    if (d < best)
                        (best, near) = (d, i);
                }
                if (near < 0)
                    return;
                if (near != _sel)
                {
                    Picked?.Invoke(near);
                    return;
                }
                _grab = Math.Max(0, p.X - X(_taps[near].At));
                _drag = _c.CapturePointer(e.Pointer);
            };
            _c.PointerMoved += (_, e) =>
            {
                if (_mark != 0)
                    MoveMark(e.GetCurrentPoint(_c).Position.X);
                else if (_drag)
                    Moved?.Invoke((int)Math.Round((e.GetCurrentPoint(_c).Position.X - _grab - Inset) / (ActualWidth - 2 * Inset) * Span));
            };
            _c.DoubleTapped += (_, e) =>
            {
                if (_to <= 0 || e.GetPosition(_c).Y >= TrackY - 4)
                    return;
                (_from, _to) = (0, Span);   // the whole again
                Ranged?.Invoke(_from, _to);
                Draw();
            };
            void End(Pointer p)
            {
                if (_mark != 0)
                {
                    _mark = 0;
                    _c.ReleasePointerCapture(p);
                    Ranged?.Invoke(_from, _to);
                    return;
                }
                if (!_drag)
                    return;
                _drag = false;
                _c.ReleasePointerCapture(p);
                Released?.Invoke();
            }
            _c.PointerReleased += (_, e) => End(e.Pointer);
            _c.PointerCaptureLost += (_, e) => End(e.Pointer);
        }

        // ------------------------------------------------------------ what Play plays

        private int _from, _to, _mark;   // ms; the mark being dragged: 1 the start, 2 the end
        private const int Shortest = 50;

        /// <summary>The two marks were moved (told when let go): Play plays from one to the other.</summary>
        public event Action<int, int>? Ranged;

        public void SetRange(int from, int to)
        {
            (_from, _to) = (from, to);
            Draw();
        }

        private void MoveMark(double x)
        {
            int at = (int)Math.Round((x - Inset) / (ActualWidth - 2 * Inset) * Span / 10) * 10;
            if (_mark == 1)
                _from = Math.Clamp(at, 0, _to - Shortest);
            else if (_mark == 2)
                _to = Math.Clamp(at, _from + Shortest, Span);
            Draw();
        }

        private Border? _line;
        private EventHandler<object>? _tick;

        /// <summary>The line of Play: from one time to the other at real speed, then gone.</summary>
        public void RunLine(int from, int to)
        {
            StopLine();
            _line = new Border { Width = 2, Height = TrackH + 8, CornerRadius = new CornerRadius(1), Background = Ui.B("text"), IsHitTestVisible = false };
            Add(_line, X(from), TrackY - 4);
            var clock = System.Diagnostics.Stopwatch.StartNew();
            _tick = (_, _) =>
            {
                double at = from + clock.Elapsed.TotalMilliseconds;
                if (_line is not null)
                    Canvas.SetLeft(_line, Inset + Math.Min(at, to) / Span * (ActualWidth - 2 * Inset) - 1);
                if (at > to + 150)
                    StopLine();
            };
            CompositionTarget.Rendering += _tick;
        }

        private void StopLine()
        {
            if (_tick is not null)
                CompositionTarget.Rendering -= _tick;
            _tick = null;
            if (_line is not null)
                _c.Children.Remove(_line);
            _line = null;
        }

        public void Show(List<PatternTap> taps, int selected)
        {
            _taps = taps.ToList();
            _sel = selected;
            Draw();
        }

        private double X(int at) => Math.Round(Inset + at / (double)Span * (ActualWidth - 2 * Inset));

        /// <summary>A ruler label: the tap back's plain ms (the last with its unit), the hold's "250 ms", "1.25 s".</summary>
        private string Label(int k) => OnLine < 0 ? (k == Span ? $"{k} ms" : k.ToString())
            : k == 0 ? "0" : k < 1000 ? $"{k} ms" : $"{(k / 1000.0).ToString("0.##", System.Globalization.CultureInfo.InvariantCulture)} s";

        /// <summary>How far right of its time a pulse is drawn, px.</summary>
        public static double PulseWidth(PatternTap t, double scale = 1)
        {
            double thump = Math.Clamp(t.Thump / (double)PatternTap.MaxThump, 0, 1);
            return (5 + Math.Round(thump * 6)) * (3 + thump) * scale + 2 * scale;
        }

        /// <summary>
        /// A tap's pulse, its bars mirrored about mid and starting at x, the tap's time. Not measured (the trackpad
        /// plays it in its own chip and says nothing back): a shape that follows the three numbers (user 2026-12-15).
        /// Strength: how tall (<paramref name="amp"/>). Snap: how sudden the rise and how fine the ripple on it. Thump:
        /// how long it rings and how far apart its bars, a deeper, slower swing. <paramref name="scale"/> shrinks it for a card.
        /// </summary>
        public static void Pulse(Canvas c, double x, double mid, double amp, double opacity, PatternTap t, double scale = 1)
        {
            double snap = Math.Clamp(t.Snap / (double)PatternTap.MaxSnap, 0, 1), thump = Math.Clamp(t.Thump / (double)PatternTap.MaxThump, 0, 1);
            int n = 6 + (int)Math.Round(thump * 6);                 // 6 to 12 bars: thump rings longer
            double gap = (3 + thump) * scale, w = 2 * scale;        // and swings slower
            int peak = (int)Math.Round((0.35 - 0.35 * snap) * (n - 1));   // the tallest bar: snap gets there at once
            double tau = (0.18 + 0.34 * thump) * (n - 1);                  // the decay after it, in bars
            for (int k = 0; k < n; k++)
            {
                double e = k < peak ? 0.3 + 0.7 * Math.Pow(k / (double)peak, 1.6 - snap) : Math.Exp(-(k - peak) / tau);
                if (k > peak && (k - peak) % 2 == 1)
                    e *= 1 - 0.3 * snap;                                    // snap: a fine ripple, crisp
                double h = Math.Max(2, Math.Round(amp * e));
                var bar = new Border { Width = w, Height = h, CornerRadius = new CornerRadius(w / 2), Background = Ui.B("accent"), Opacity = opacity };
                Canvas.SetLeft(bar, Math.Round(x - w / 2 + k * gap));
                Canvas.SetTop(bar, Math.Round(mid - h / 2));
                c.Children.Add(bar);
            }
        }

        private void Draw()
        {
            StopLine();
            _c.Children.Clear();
            double w = ActualWidth;
            if (w <= 0)
                return;
            // the tap back: a tick every 10 ms, a label every 50; the hold (longer): every 50, a label every 250
            int step = Span <= 400 ? 10 : Span <= 800 ? 20 : 50, every = Span <= 400 ? 50 : Span <= 800 ? 100 : 250;
            double onX = OnLine >= 0 ? X(OnLine) : double.NaN;
            for (int k = 0; k <= Span; k += step)
            {
                bool major = k % every == 0;
                Add(new Border { Width = 1, Height = major ? 8 : 4, Background = Ui.B(major ? "line" : "divider") }, X(k), major ? 16 : 20);
                if (!major || (OnLine >= 0 && Math.Abs(X(k) - onX) < 60))
                    continue;   // the On line has its own label
                var t = Ui.Text(Label(k), 11, "dim", font: "CbMonoFont");
                t.Measure(new global::Windows.Foundation.Size(200, 40));
                double tw = t.DesiredSize.Width;
                Add(t, k == 0 ? X(k) : k + every > Span ? X(k) - tw + 1 : X(k) - tw / 2, 0);
            }
            Add(new Border { Width = w, Height = TrackH, CornerRadius = new CornerRadius(8), Background = Ui.B("paper"), BorderBrush = Ui.B("line"), BorderThickness = new Thickness(1) }, 0, TrackY);
            if (OnLine >= 0)
            {
                // after On: the done taps' part, tinted; the line through the ruler and track, named in accent
                Add(new Border { Width = Math.Max(0, w - onX - 1), Height = TrackH - 2, CornerRadius = new CornerRadius(0, 7, 7, 0), Background = Ui.B("selection") }, onX, TrackY + 1);
                var on = Ui.Text("On at " + Label(OnLine), 11, "accent", semibold: true, font: "CbMonoFont");
                on.Measure(new global::Windows.Foundation.Size(200, 40));
                Add(on, Math.Round(onX - on.DesiredSize.Width / 2), 0);
            }
            Add(new Border { Width = w - 16, Height = 1, Background = Ui.B("divider") }, 8, TrackY + TrackH / 2);
            for (int i = 0; i < _taps.Count; i++)
                Pulse(_c, X(_taps[i].At), TrackY + TrackH / 2, Math.Min(TrackH - 8, (TrackH - 8) * Math.Sqrt(_taps[i].Strength / 255.0) * 1.4), i == _sel || _sel < 0 ? 1 : 0.45, _taps[i]);
            if (_sel >= 0 && _taps.Count > 0)
                Add(new Border { Width = 1, Height = TrackH, Background = Ui.B("accent") }, X(_taps[_sel].At), TrackY);
            double y = TrackY + TrackH + 8;
            // the hold's two parts named under the track, beside the On line; a gap's words don't go over them
            var named = new List<(double L, double R)>();
            if (OnLine >= 0)
            {
                Add(new Border { Width = 1.5, Height = TrackH + 12, Background = Ui.B("accent") }, onX, TrackY - 6);
                // the widths read before Add: once in the canvas a text's DesiredSize is 0 until the next layout (so the
                // gaps' words used to go over these, user 2026-12-13)
                var cd = Ui.Text("Countdown", 11, "dim");
                cd.Measure(new global::Windows.Foundation.Size(200, 40));
                double cdW = cd.DesiredSize.Width;
                var wd = Ui.Text("When done", 11, "dim");
                wd.Measure(new global::Windows.Foundation.Size(200, 40));
                double wdW = wd.DesiredSize.Width;
                Add(cd, onX - 8 - cdW, y + 8);
                Add(wd, onX + 8, y + 8);
                named.Add((onX - 8 - cdW, onX + 8 + wdW));
            }
            // the gaps, under the track: a line with end ticks and "+80 ms"
            for (int i = 1; i < _taps.Count; i++)
            {
                double x1 = X(_taps[i - 1].At), x2 = X(_taps[i].At);
                if (x2 - x1 < 2)
                    continue;
                Add(new Border { Width = x2 - x1, Height = 1, Background = Ui.B("edge") }, x1, y + 4);
                Add(new Border { Width = 1, Height = 9, Background = Ui.B("edge") }, x1, y);
                Add(new Border { Width = 1, Height = 9, Background = Ui.B("edge") }, x2, y);
                if (x2 - x1 >= 44)
                {
                    var t = Ui.Text($"+{_taps[i].At - _taps[i - 1].At} ms", 11, "dim", font: "CbMonoFont");
                    t.Measure(new global::Windows.Foundation.Size(200, 40));
                    double tx = Math.Round((x1 + x2 - t.DesiredSize.Width) / 2);
                    if (!named.Any(n => tx < n.R + 12 && tx + t.DesiredSize.Width > n.L - 12))
                        Add(t, tx, y + 8);
                }
            }
            DrawRange(w);
        }

        /// <summary>The marks' grips on the ruler, what they leave out dimmed on the track.</summary>
        private void DrawRange(double w)
        {
            if (Still || _to <= 0)
                return;
            foreach (var (l, r) in new[] { (1.0, X(_from)), (X(_to), w - 1) })
                if ((l == 1.0 && _from > 0) || (l != 1.0 && _to < Span))
                    Add(new Border { Width = Math.Max(0, r - l), Height = TrackH - 2, Background = Ui.B("paper"), Opacity = 0.7, IsHitTestVisible = false }, l, TrackY + 1);
            foreach (int at in new[] { _from, _to })
            {
                Add(new Border { Width = 1, Height = TrackH + 6, Background = Ui.B("text"), Opacity = 0.6, IsHitTestVisible = false }, X(at), TrackY - 6);
                Add(new Border { Width = 9, Height = 12, CornerRadius = new CornerRadius(3), Background = Ui.B("text"), BorderBrush = Ui.B("tile"), BorderThickness = new Thickness(1), IsHitTestVisible = false }, X(at) - 4, TrackY - 14);
            }
        }

        private void Add(FrameworkElement e, double x, double y)
        {
            Canvas.SetLeft(e, x);
            Canvas.SetTop(e, y);
            _c.Children.Add(e);
        }
    }
}
