using CuttingBoard.Agent;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace AmtPtpControlPanel.WinUI3.Pages
{
    /// <summary>
    /// Tap back (Vellum Tap back, user 2026-12-14): every tap the trackpad plays besides its own click. Left, when: the
    /// moments (<see cref="TapMoment"/>), each with its switch; the number pad's go to its own page. Right, what: the
    /// picked moment's pattern, played over its whole length, for a slide's steps how often, and the patterns, which
    /// scroll; a click picks one and saves it (Play feels it; a double click opens it, so a click doesn't play, user
    /// 2026-12-15). New pattern makes a card of your own and opens it. The pattern window (<see cref="TapBackPanel"/>) edits them.
    /// All tap back, in the header, turns everything off.
    /// </summary>
    public sealed class TapBackPage : PageBase
    {
        private static TapMoment s_now = TapMoment.Run;   // kept while the app is open

        private readonly Grid _list = new(), _nowHost = new(), _oftenHost = new(), _cardsHost = new();
        private readonly Grid _right = Ui.Rows(172, 16, 164, 16, null);
        private TapTimeline? _bar;
        private TextBlock? _said;
        private double _scrolled;

        public TapBackPage() : base("Tap back", "What you feel, and when")
        {
            var all = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, Height = 32 };
            all.Children.Add(Ui.Text("All tap back", 13));
            var sw = Ui.Switch(TapMoment.AllOn, on =>
            {
                TapMoment.AllOn = on;
                Dim();
            });
            sw.VerticalAlignment = VerticalAlignment.Center;
            ToolTipService.SetToolTip(sw, "Off: the trackpad only clicks, on the number pad too");
            all.Children.Add(sw);
            // with silent clicking, patterns lose their Snap and Thump (the sound); this keeps them as drawn
            all.Children.Insert(0, Ui.Text("Quiet with silent clicks", 13));
            var quiet = Ui.Switch(TapMoment.QuietWithSilent, on => TapMoment.QuietWithSilent = on);
            quiet.VerticalAlignment = VerticalAlignment.Center;
            quiet.Margin = new Thickness(0, 0, 12, 0);
            ToolTipService.SetToolTip(quiet, "On: while clicks are silent, every pattern plays without Snap and Thump, so the trackpad makes no sound. Off: patterns play as drawn");
            all.Children.Insert(1, quiet);
            HeaderRight.Margin = new Thickness(0, 38, 24, 0);   // as Zones: a page's own switch at one height
            HeaderRight.Children.Add(all);

            Body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(300) });
            Body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) });
            Body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            Body.Children.Add(_list);
            _right.Children.Add(_nowHost);
            _right.Children.Add(Ui.At(_oftenHost, 2));
            _right.Children.Add(Ui.At(_cardsHost, 4));
            Body.Children.Add(Ui.At(_right, 0, 2));
            ShowAll();
            Dim();
        }

        private void Dim() => _list.Opacity = _right.Opacity = TapMoment.AllOn ? 1 : 0.45;

        private static void Put(Grid host, UIElement e)
        {
            host.Children.Clear();
            host.Children.Add(e);
            Corners.Soon();
        }

        private void ShowAll()
        {
            ShowList();
            ShowNow();
            ShowOften();
            ShowCards();
        }

        private void Pick(TapMoment m)
        {
            if (m == s_now)
                return;
            s_now = m;
            _scrolled = 0;
            ShowAll();
        }

        /// <summary>A pattern's name: your card it is on (a name you gave), else the built-in one, else Your own.</summary>
        internal static string NameOf(PatternTap[] taps) =>
            Settings.TapBackSaved.FirstOrDefault(p => p.Taps.SequenceEqual(taps)).Name
            ?? PatternTap.Presets.FirstOrDefault(p => p.Taps.SequenceEqual(taps)).Name ?? "Your own";

        // ------------------------------------------------------------ when

        private void ShowList()
        {
            // each group apart (user 2026-12-14, twice): its heading above, its rows in a framed panel of their own
            var rows = new StackPanel { Padding = new Thickness(12, 4, 12, 12) };
            StackPanel? group = null;
            void Head(string words, string icon)
            {
                var head = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(4, 12, 0, 8) };
                head.Children.Add(Lucide.Icon(icon, 16, "text"));
                var t = Ui.Text(words, 13, semibold: true);
                t.VerticalAlignment = VerticalAlignment.Center;
                head.Children.Add(t);
                rows.Children.Add(head);
                group = new StackPanel();
                rows.Children.Add(new Border
                {
                    Background = Ui.B("paper"), BorderBrush = Ui.B("line"), BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(8), Padding = new Thickness(4), Child = group,
                });
            }
            void Row(string name, string now, bool picked, FrameworkElement? right, Action? click, string? tip = null)
            {
                if (group!.Children.Count > 0)
                    group.Children.Add(Ui.Divider(new Thickness(8, 2, 8, 2)));
                var r = new Grid { Height = 46 };
                if (click is not null)
                {
                    var open = new Pressable(name) { CornerRadius = new CornerRadius(5), Fill = picked ? "selection" : null, Hover = "selection" };
                    open.Pressed += click;
                    r.Children.Add(open);
                    if (tip is not null)
                        ToolTipService.SetToolTip(open, tip);
                }
                var n = Ui.Text(name, 13, click is null ? "dim" : "text", semibold: picked);
                n.VerticalAlignment = VerticalAlignment.Top;
                n.Margin = new Thickness(10, 5, 60, 0);
                r.Children.Add(n);
                var d = Ui.Text(now, 11, "dim");
                d.VerticalAlignment = VerticalAlignment.Top;
                d.TextTrimming = TextTrimming.CharacterEllipsis;
                d.Margin = new Thickness(10, 24, 60, 0);
                r.Children.Add(d);
                if (right is not null)
                {
                    right.HorizontalAlignment = HorizontalAlignment.Right;
                    right.VerticalAlignment = VerticalAlignment.Center;
                    right.Margin = new Thickness(0, 0, 10, 0);
                    r.Children.Add(right);
                }
                group.Children.Add(r);
            }
            void Moment(TapMoment m, string? more = null, string? tip = null) =>
                Row(m.Name, NameOf(m.Taps) + more, m == s_now, Ui.Switch(m.On, on => m.On = on), () => Pick(m), tip);
            void Away(string name, string now, string tip)
            {
                var go = Lucide.Icon("chevron-right", 16, "dim");
                go.IsHitTestVisible = false;
                Row(name, now, false, go, () => Go?.Invoke("numpad"), tip);
            }

            Head("Gestures", "hand");
            // in the order they come, as the gesture taps' window has its tabs (user 2026-12-17)
            Moment(TapMoment.Ready, tip: "After the firm press: you can draw now");
            Moment(TapMoment.Run);
            Moment(TapMoment.No, tip: "A shape that is none of yours, or cut off by the time. Felt only if a finger is still on the trackpad");
            Head("Slides", "sliders-horizontal");
            Moment(TapMoment.Step, $", every {TapMoment.Every(Settings.VolumeSlide)}% or {Seconds(TapMoment.Every(Settings.PlaybackSlide))}");
            Moment(TapMoment.End, tip: "The volume or brightness at 0 or 100%, playback at its start or end");
            Head("Number pad", "calculator");
            Away("A key", Settings.NumberPadFeelNow, "On the Number pad page: Typing, Feel per key");
            Away("Hold, on and off", Settings.NumberPadCustomHold.Length > 0 ? "Your own" : $"{Settings.NumberPadCountdownNow}, then {Settings.NumberPadDoneNow}", "On the Number pad page: Hold");
            Head("Zones", "layout-grid");
            Moment(TapMoment.Zone, tip: "A zone's tap, click or firm press ran its action, for zones with Haptic tap on. A tap is felt only if a finger is still on the trackpad");
            Put(_list, Ui.Card(Ui.StopAtEnds(new ScrollViewer { Content = rows, VerticalScrollBarVisibility = ScrollBarVisibility.Auto })));
        }

        private static string Seconds(int n) => n == 60 ? "1 min" : $"{n} s";

        // ------------------------------------------------------------ what

        private void ShowNow()
        {
            PatternTap[] taps = s_now.Taps;
            var g = new Grid();
            Ui.CardHead(g, s_now.Title, Words(taps));
            _said = (TextBlock)g.Children[1];
            var play = Ui.Button("Play", primary: true, icon: "play", width: 84);
            play.HorizontalAlignment = HorizontalAlignment.Right;
            play.VerticalAlignment = VerticalAlignment.Top;
            play.Margin = new Thickness(0, 18, 20, 0);
            play.Click += (_, _) => Play();
            g.Children.Add(play);
            _bar = new TapTimeline { Height = 94, Span = s_now.Length, Still = true, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(20, 68, 20, 0) };
            _bar.Show(taps.ToList(), -1);
            g.Children.Add(_bar);
            Put(_nowHost, Ui.Card(g));
        }

        private static string Words(PatternTap[] taps) => $"{NameOf(taps)}: {(taps.Length == 1 ? "1 tap" : $"{taps.Length} taps, {taps[^1].At} ms")}";

        /// <summary>The whole length, from 0 to its end, however early the last tap is (user 2026-12-14).</summary>
        private void Play()
        {
            PatternTap[] taps = s_now.Taps;
            PatternPlay.Run(taps, 0, s_now.Length, _bar, problem =>
            {
                if (_said is null)
                    return;
                _said.Text = problem ?? Words(taps);
                _said.Foreground = Ui.B(problem is null ? "dim" : "warn");
            });
        }

        /// <summary>For a slide's steps only: how far between two taps, one setting for every slide.</summary>
        private void ShowOften()
        {
            bool step = s_now == TapMoment.Step;
            _oftenHost.Children.Clear();
            _right.RowDefinitions[2].Height = new GridLength(step ? 164 : 0);
            _right.RowDefinitions[3].Height = new GridLength(step ? 16 : 0);
            if (!step)
                return;
            StopBar Bar(string name, string action, Func<int, string> words)
            {
                int[] every = SlideTarget.Choices(action);
                return new StopBar(name, every.Select(words).ToArray(), Array.IndexOf(every, TapMoment.Every(action)), i =>
                {
                    TapMoment.SetEvery(action, every[i]);
                    ShowList();
                });
            }
            Put(_oftenHost, Ui.SettingsCard("How often",
                ("Volume and brightness", "A tap every", "volume-2", Bar("Volume and brightness, a tap every", Settings.VolumeSlide, n => $"{n}%")),
                ("Playback", "A tap every", "play", Bar("Playback, a tap every", Settings.PlaybackSlide, Seconds))));
        }

        // ------------------------------------------------------------ the patterns

        private void ShowCards()
        {
            bool one = s_now.OneTap;
            var saved = Settings.TapBackSaved;
            var g = Ui.Rows(68, null);
            Ui.CardHead(g, "Patterns", one ? "One tap only: steps can come 40 ms apart" : $"{PatternTap.Presets.Length} built in, then yours");
            var make = Ui.Button("New pattern", icon: "plus");
            make.HorizontalAlignment = HorizontalAlignment.Right;
            make.VerticalAlignment = VerticalAlignment.Top;
            make.Margin = new Thickness(0, 18, 20, 0);
            bool room = saved.Count < TapBackPanel.MaxSaved;
            make.IsEnabled = room;
            ToolTipService.SetToolTip(make, room ? "A card of your own, one tap to start: name it, then shape it" : $"{TapBackPanel.MaxSaved} of your own already: delete one first");
            make.Click += (_, _) => New(make);
            g.Children.Add(make);

            var grid = new Grid { ColumnSpacing = 10, RowSpacing = 8, Margin = new Thickness(20, 4, 20, 16) };
            for (int i = 0; i < 3; i++)
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            int n = 0;
            void Card(string name, string desc, PatternTap[] taps, int own)
            {
                if (one && taps.Length > 1)
                    return;
                if (n % 3 == 0)
                    grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(56) });
                var c = PatternCard(name, desc, taps, own);
                grid.Children.Add(Ui.At(c, n / 3, n % 3));
                n++;
            }
            foreach (var p in PatternTap.Presets)
                Card(p.Name, p.Desc, p.Taps, -1);
            for (int i = 0; i < saved.Count; i++)
                Card(saved[i].Name, saved[i].Taps.Length == 1 ? "Yours, 1 tap" : $"Yours, {saved[i].Taps.Length} taps", saved[i].Taps, i);
            var scroll = Ui.StopAtEnds(new ScrollViewer { Content = grid, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
            double at = _scrolled;
            if (at > 0)
                scroll.Loaded += (_, _) => scroll.ChangeView(null, at, null, disableAnimation: true);
            scroll.ViewChanged += (_, _) => _scrolled = scroll.VerticalOffset;
            g.Children.Add(Ui.At(scroll, 1));
            Put(_cardsHost, Ui.Card(g));
        }

        private Grid PatternCard(string name, string desc, PatternTap[] taps, int own)
        {
            bool chosen = taps.SequenceEqual(s_now.Taps);
            var card = new Grid();
            var bg = new Border
            {
                CornerRadius = new CornerRadius(8), Background = Ui.B(chosen ? "selection" : "paper"),
                BorderBrush = Ui.B(chosen ? "accent" : "line"), BorderThickness = new Thickness(chosen ? 1.5 : 1), IsHitTestVisible = false,
            };
            card.Children.Add(bg);
            var click = TapBackPanel.Surface(bg, chosen ? "selection" : "paper", name, "Click to use it, Play to feel it. Double click to edit it", () =>
            {
                if (chosen)
                    return;
                s_now.Taps = taps;
                ShowList();
                ShowNow();
                ShowCards();
            });
            click.DoubleTapped += (_, _) =>
            {
                s_now.Taps = taps;   // the click before it picked it already
                Edit(this, own);   // the page: the click before may have built the card again
            };
            card.Children.Add(click);
            var t = Ui.Text(name, 13, semibold: true);
            t.VerticalAlignment = VerticalAlignment.Top;
            t.TextTrimming = TextTrimming.CharacterEllipsis;
            t.Margin = new Thickness(12, 8, 64, 0);
            card.Children.Add(t);
            var d = Ui.Text(desc, 11, "dim");
            d.VerticalAlignment = VerticalAlignment.Top;
            d.Margin = new Thickness(12, 29, 8, 0);
            card.Children.Add(d);
            var mini = TapBackPanel.MiniPattern(taps, 56, Math.Max(300, taps[^1].At + 40));
            mini.HorizontalAlignment = HorizontalAlignment.Right;
            mini.Margin = new Thickness(0, 8, own >= 0 ? 34 : 8, 0);
            card.Children.Add(mini);
            if (own >= 0)
            {
                var more = Ui.IconButton("ellipsis", $"More for {name}");
                more.Width = more.Height = 24;
                more.HorizontalAlignment = HorizontalAlignment.Right;
                more.VerticalAlignment = VerticalAlignment.Top;
                more.Margin = new Thickness(0, 4, 6, 0);
                var menu = new MenuFlyout();
                var edit = new MenuFlyoutItem { Text = "Edit or rename" };
                edit.Click += (_, _) =>
                {
                    s_now.Taps = taps;
                    Edit(this, own);   // the page: the click before may have built the card again
                };
                var remove = new MenuFlyoutItem { Text = "Delete" };
                remove.Click += (_, _) =>
                {
                    var list = Settings.TapBackSaved;
                    if (own < list.Count)
                    {
                        list.RemoveAt(own);
                        Settings.TapBackSaved = list;
                    }
                    ShowAll();
                };
                menu.Items.Add(edit);
                menu.Items.Add(remove);
                more.Flyout = menu;
                card.Children.Add(more);
            }
            return card;
        }

        /// <param name="own">Your card it opens on (-1: a built-in one): changes go to it too.</param>
        private void Edit(FrameworkElement from, int own = -1, bool naming = false)
        {
            // a gesture tap: the window Firm press opens, a tab each (user 2026-12-17: the two the same); the page shows
            // the tab last open once it closes
            int gesture = Array.IndexOf(TapBackPanel.GestureMoments, s_now);
            if (gesture >= 0)
            {
                TapBackPanel.ShowMoments(from, TapBackPanel.GestureMoments, gesture, ShowAll, m => s_now = m, own, naming);
                return;
            }
            var kind = PatternKind.For(s_now, ShowAll);
            kind.Own = own;
            kind.Naming = naming;
            TapBackPanel.ShowCentered(from, kind);
        }

        /// <summary>
        /// New pattern: a card of your own with one tap (not a copy of the one picked, user 2026-12-15), the pattern
        /// now, opened with its name to type; what you change in the window goes to it.
        /// </summary>
        private void New(FrameworkElement from)
        {
            var saved = Settings.TapBackSaved;
            if (saved.Count >= TapBackPanel.MaxSaved)
                return;
            PatternTap[] one = PatternTap.Preset("Single");
            saved.Add((TapBackPanel.NextName(saved), one));
            Settings.TapBackSaved = saved;
            s_now.Taps = one;
            _scrolled = 1e6;   // the new card in view when the window closes
            ShowAll();
            Edit(from, saved.Count - 1, naming: true);
        }
    }

    /// <summary>Plays a pattern on the trackpad with its bar's line running along, asking for driver access when it needs it.</summary>
    internal static class PatternPlay
    {
        /// <summary>Snap and Thump are dropped as patterns play (silent clicking, and Quiet with silent clicks on).</summary>
        public static bool Quiet => DriverSettings.Saved.Silent && TapMoment.QuietWithSilent;

        /// <summary>A pattern as the agent plays it.</summary>
        public static PatternTap[] AsPlayed(PatternTap[] taps) => Quiet ? PatternTap.Quiet(taps) : taps;

        /// <param name="from">From here to <paramref name="to"/>, ms: the taps in between are felt as the line passes them.</param>
        /// <param name="said">Why nothing played; null: it did.</param>
        public static async void Run(PatternTap[] taps, int from, int to, TapTimeline? bar, Action<string?> said)
        {
            // the motor needs driver access: without it, ask for it here (one admin prompt) rather than play nothing
            if (!DriverSettings.AccessAllowed)
            {
                string? error = await DriverSettings.AllowAccess();
                if (error is not null || !DriverSettings.AccessAllowed)
                {
                    said(error ?? "Not played: driver access is off (Settings › Driver access).");
                    return;
                }
            }
            PatternTap[] part = taps.Where(t => t.At >= from && t.At <= to).ToArray();
            part = AsPlayed(part);
            bar?.RunLine(from, to);
            if (part.Length == 0)
            {
                said(null);
                return;
            }
            bool played = await Task.Run(() => Haptics.Play(part, from));
            if (!played && DriverSettings.AccessAllowed)
            {
                // allowed, yet refused: the trackpad was connected before access was turned on and keeps its old
                // rule until it restarts. Apply access again (the helper restarts it), then try while it reconnects.
                said("Restarting the trackpad so driver access applies");
                string? error = await DriverSettings.AllowAccess();
                for (int i = 0; error is null && !played && i < 10; i++)
                {
                    await Task.Delay(500);
                    played = await Task.Run(() => Haptics.Play(part, from));
                }
            }
            said(played ? null : "Not played: the trackpad didn't take it. Is it on and connected?");
        }
    }
}
