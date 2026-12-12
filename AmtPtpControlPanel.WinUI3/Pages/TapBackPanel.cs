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
    /// The Tap back panel (Vellum Gestures tb-pop, option B), opened from the Tap back row's Customize: a flyout in the
    /// middle of the app, which dims behind it; a click outside or Esc closes it. Head (Move taps in 10 ms steps, Reset, Play
    /// pattern; Snap is "Move taps in 10 ms steps"); the patterns as cards (Single built in, then the user's own, each with ⋯ to save over, rename or delete
    /// it; Save as new keeps the one being edited); the time bar with Add tap at its end (drag a tap to move it); then, as
    /// on the Click page's Fine-tune, the feel pad, Thump and the feel row (words, the three numbers to type), and right of
    /// them the picked tap's inspector (previous and next, Starts at, copy its feel to all, delete). Saved to settings.ini
    /// as it changes; the agent reads it at each tap (no driver setting: no Apply, no admin).
    /// </summary>
    internal sealed class TapBackPanel : Grid
    {
        private const double W = 880, H = 482;   // wider for the inspector beside the pad (was 760)
        private const double L = W - 232 - 16;   // the pad, Thump and the feel row; the inspector 232 right of them
        private const int MaxSaved = 12;
        private readonly List<PatternTap> _taps;
        private bool _snap;
        private int _sel;
        private int _renaming = -2;   // the saved card whose name is being typed (-2: none)
        private double _scrollX;      // the cards' scroll, kept when the panel is built again
        private TapTimeline? _timeline;
        private TextBlock? _word, _sub;
        private FeelNumbers? _numbers;
        private TextBox? _at;

        public static Flyout Flyout()
        {
            // the page dims behind the panel (user 2026-12-11)
            Application.Current.Resources["FlyoutLightDismissOverlayBackground"] = new SolidColorBrush(global::Windows.UI.Color.FromArgb(0x73, 0, 0, 0));
            var flyout = new Flyout
            {
                Placement = FlyoutPlacementMode.TopEdgeAlignedRight,
                LightDismissOverlayMode = LightDismissOverlayMode.On,
            };
            var style = new Style(typeof(FlyoutPresenter));
            style.Setters.Add(new Setter(Control.BackgroundProperty, Ui.B("tile")));
            style.Setters.Add(new Setter(Control.BorderBrushProperty, Ui.B("accent")));
            style.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(1)));
            style.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(20, 16, 20, 16)));
            style.Setters.Add(new Setter(Control.CornerRadiusProperty, new CornerRadius(12)));
            style.Setters.Add(new Setter(FrameworkElement.MaxWidthProperty, W + 80));
            style.Setters.Add(new Setter(FrameworkElement.MaxHeightProperty, 700.0));
            style.Setters.Add(new Setter(ScrollViewer.VerticalScrollBarVisibilityProperty, ScrollBarVisibility.Disabled));
            flyout.FlyoutPresenterStyle = style;
            flyout.Opening += (_, _) => flyout.Content = new TapBackPanel();
            return flyout;
        }

        /// <summary>
        /// Opens the panel in the middle of the app window (not by the button that asked for it): the panel is
        /// W + 40 padding + 2 border wide and H + 32 + 2 high, placed with its top left at the window's centre less
        /// half of that.
        /// </summary>
        public static void ShowCentered(FrameworkElement from)
        {
            if (from.XamlRoot?.Content is not FrameworkElement root)
                return;
            const double pw = W + 40 + 2, ph = H + 32 + 2;
            var flyout = Flyout();
            flyout.ShowAt(root, new FlyoutShowOptions
            {
                Position = new global::Windows.Foundation.Point(Math.Max(0, Math.Round((root.ActualWidth - pw) / 2)), Math.Max(0, Math.Round((root.ActualHeight - ph) / 2))),
                Placement = FlyoutPlacementMode.BottomEdgeAlignedLeft,
            });
        }

        private TapBackPanel()
        {
            Width = W;
            Height = H;
            _taps = Settings.TapBackPattern.ToList();
            _snap = Settings.GetBool(Settings.GesturesTapBackSnap, true);
            Build();
        }

        private PatternTap Sel => _taps[_sel];

        private void Save() => Settings.Set(Settings.GesturesTapBackPattern, PatternTap.Format(_taps));

        /// <summary>The line under the title: why nothing played (warn), or the pattern's length again.</summary>
        private void Said(string? problem)
        {
            if (_sub is null)
                return;
            _sub.Text = problem ?? Total();
            _sub.Foreground = Ui.B(problem is null ? "dim" : "warn");
        }

        private string Total() =>
            _taps.Count == 1 ? "1 tap" : $"{_taps.Count} taps, {_taps[^1].At - _taps[0].At} ms in all";

        private static string Count(PatternTap[] taps) => taps.Length == 1 ? "1 tap" : $"{taps.Length} taps";

        private void Build()
        {
            Children.Clear();
            _sel = Math.Clamp(_sel, 0, _taps.Count - 1);

            // head: the tile and title, the total under it; Move taps in 10 ms steps, Reset, Play pattern on the right
            Add(new Border
            {
                Width = 32, Height = 32, CornerRadius = new CornerRadius(8), Background = Ui.B("paper"), BorderBrush = Ui.B("line"),
                BorderThickness = new Thickness(1), Child = Lucide.Icon("vibrate", 16, "accent"),
            }, 0, 2);
            Add(Ui.Text("Tap-back pattern", 15, bold: true), 44, 0);
            _sub = Ui.Text(Total(), 13, "dim");
            Add(_sub, 44, 22);
            var right = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 2, 0, 0) };
            var snapLabel = Ui.Text("Move taps in 10 ms steps", 13, "dim");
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
            var reset = Square("rotate-ccw", "Reset to Single");
            reset.Click += (_, _) => Use(PatternTap.Presets[0].Taps);
            right.Children.Add(reset);
            var play = Ui.Button("Play pattern", primary: true, icon: "play", width: 146);
            play.Click += async (_, _) =>
            {
                // the motor needs driver access: without it, ask for it here (one admin prompt) rather than play nothing
                if (!DriverSettings.AccessAllowed)
                {
                    string? error = await DriverSettings.AllowAccess();
                    if (error is not null || !DriverSettings.AccessAllowed)
                    {
                        Said(error ?? "Not played: driver access is off (Settings › Driver access).");
                        return;
                    }
                }
                var taps = _taps.ToArray();
                bool played = await System.Threading.Tasks.Task.Run(() => Haptics.Play(taps));
                if (!played && DriverSettings.AccessAllowed)
                {
                    // allowed, yet refused: the trackpad was connected before access was turned on and keeps its old
                    // rule until it restarts. Apply access again (the helper restarts it), then try while it reconnects.
                    Said("Restarting the trackpad so driver access applies…");
                    string? error = await DriverSettings.AllowAccess();
                    for (int i = 0; error is null && !played && i < 10; i++)
                    {
                        await System.Threading.Tasks.Task.Delay(500);
                        played = await System.Threading.Tasks.Task.Run(() => Haptics.Play(taps));
                    }
                }
                Said(played ? null : "Not played: the trackpad didn't take it. Is it on and connected?");
            };
            right.Children.Add(play);
            Children.Add(right);

            // the patterns: the built-in ones (Single, then the rest when Settings shows them), the user's own, Save as
            // new; five fit, more scroll sideways (the wheel scrolls them too)
            var saved = Settings.TapBackSaved;
            var cards = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            int builtIns = Settings.GetBool(Settings.GesturesTapBackBuiltIns, true) ? PatternTap.Presets.Length : 1;
            for (int k = 0; k < builtIns; k++)
                cards.Children.Add(PatternCard(PatternTap.Presets[k].Name, PatternTap.Presets[k].Desc, PatternTap.Presets[k].Taps, -1));
            for (int i = 0; i < saved.Count; i++)
                cards.Children.Add(PatternCard(saved[i].Name, "Yours · " + Count(saved[i].Taps), saved[i].Taps, i));
            if (saved.Count < MaxSaved)
                cards.Children.Add(SaveCard(saved));
            var scroll = new ScrollViewer
            {
                Content = cards, Height = 84, Width = W, HorizontalScrollMode = ScrollMode.Enabled, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                VerticalScrollMode = ScrollMode.Disabled, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled, Padding = new Thickness(0, 0, 0, 12),
            };
            scroll.PointerWheelChanged += (_, e) =>
            {
                // a mouse wheel turns sideways here: the cards only scroll that way
                int delta = e.GetCurrentPoint(scroll).Properties.MouseWheelDelta;
                if (scroll.ScrollableWidth > 0 && delta != 0)
                {
                    scroll.ChangeView(Math.Clamp(scroll.HorizontalOffset - delta, 0, scroll.ScrollableWidth), null, null);
                    e.Handled = true;
                }
            };
            if (_scrollX > 0)
                scroll.Loaded += (_, _) => scroll.ChangeView(_scrollX, null, null, disableAnimation: true);
            scroll.ViewChanged += (_, _) => _scrollX = scroll.HorizontalOffset;
            Add(scroll, 0, 52);

            // the time bar, Add tap at its end (level with the track)
            _timeline = new TapTimeline { Width = W - 120, Height = 94 };
            _timeline.Show(_taps, _sel);
            _timeline.Picked += i =>
            {
                _sel = i;
                Build();
            };
            _timeline.Moved += at =>
            {
                at = Math.Clamp(_snap ? (int)Math.Round(at / 10.0) * 10 : at, 0, PatternTap.SpanMs);
                if (at == Sel.At)
                    return;
                _taps[_sel] = Sel with { At = at };
                _timeline.Show(_taps, _sel);
                if (_at is not null)
                    _at.Text = $"{at} ms";
            };
            _timeline.Released += () =>
            {
                Sort();
                Save();
                Build();
            };
            Add(_timeline, 0, 140);
            var add = Ui.Button("Add tap", icon: "plus", width: 104);
            add.IsEnabled = _taps.Count < PatternTap.MaxTaps;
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
            Add(pad, 0, top);
            var thump = new VSlider("waves", "Thump", Sel.Thump, PatternTap.MaxThump) { Height = padH };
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
            _word = Ui.Text(FeelPad.Words(Sel.Strength, Sel.Snap, Sel.Thump), 14, "accent", semibold: true);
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
            _at = Ui.TextField($"{Sel.At} ms", 84);
            _at.HorizontalAlignment = HorizontalAlignment.Right;
            _at.VerticalAlignment = VerticalAlignment.Center;
            void Typed()
            {
                string digits = new(_at.Text.Where(char.IsDigit).ToArray());
                int at = int.TryParse(digits, out int v) ? Math.Clamp(v, 0, PatternTap.SpanMs) : Sel.At;
                if (at != Sel.At)
                {
                    _taps[_sel] = Sel with { At = at };
                    Sort();
                    Save();
                    Build();
                }
                else
                    _at.Text = $"{at} ms";
            }
            _at.LostFocus += (_, _) => Typed();
            _at.KeyDown += (_, e) =>
            {
                if (e.Key == global::Windows.System.VirtualKey.Enter)
                    Typed();
            };
            starts.Children.Add(_at);
            g.Children.Add(starts);
            var gap = Ui.Text(_sel == 0 ? "The first tap: the pattern starts here" : $"+{Sel.At - _taps[_sel - 1].At} ms after tap {_sel}", 12, "dim");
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
                if (_renaming != index && !chosen)
                    Use(taps);
            }));
            card.Children.Add(MiniPattern(taps, CardW - 24 - 58));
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
                    var list = Settings.TapBackSaved;
                    if (keep && clean.Length > 0 && index < list.Count)
                    {
                        list[index] = (clean, list[index].Taps);
                        Settings.TapBackSaved = list;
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
                    var list = Settings.TapBackSaved;
                    if (index < list.Count)
                    {
                        list[index] = (list[index].Name, _taps.ToArray());
                        Settings.TapBackSaved = list;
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
                    var list = Settings.TapBackSaved;
                    if (index < list.Count)
                    {
                        list.RemoveAt(index);
                        Settings.TapBackSaved = list;
                    }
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

        /// <summary>Save as new: keeps the pattern being edited as the user's own card, then its name is typed.</summary>
        private Grid SaveCard(List<(string Name, PatternTap[] Taps)> saved)
        {
            bool already = saved.Any(p => p.Taps.SequenceEqual(_taps)) || PatternTap.Presets[0].Taps.SequenceEqual(_taps);
            var card = new Grid { Width = CardW, Height = 72, Opacity = already ? 0.45 : 1 };
            var bg = new Border { CornerRadius = new CornerRadius(10), Background = Ui.B("tile"), BorderBrush = Ui.B("edge"), BorderThickness = new Thickness(1) };
            card.Children.Add(bg);
            var ic = Lucide.Icon("plus", 18, "accent");
            ic.HorizontalAlignment = HorizontalAlignment.Left;
            ic.VerticalAlignment = VerticalAlignment.Top;
            ic.Margin = new Thickness(12, 10, 0, 0);
            card.Children.Add(ic);
            var n = Ui.Text("Save as new", 13, "accent", semibold: true);
            n.VerticalAlignment = VerticalAlignment.Bottom;
            n.Margin = new Thickness(12, 0, 0, 24);
            card.Children.Add(n);
            var d = Ui.Text(already ? "Already saved" : "Keep this pattern", 11, "dim");
            d.VerticalAlignment = VerticalAlignment.Bottom;
            d.Margin = new Thickness(12, 0, 0, 8);
            card.Children.Add(d);
            card.Children.Insert(1, Surface(bg, "tile", "Save as new", already ? "This pattern is already on a card" : "Keep the pattern as your own card, then name it", () =>
            {
                if (already)
                    return;
                var names = saved.Select(p => p.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
                int k = saved.Count + 1;
                while (names.Contains($"Pattern {k}"))
                    k++;
                saved.Add(($"Pattern {k}", _taps.ToArray()));
                Settings.TapBackSaved = saved;
                _renaming = saved.Count - 1;   // straight into typing its name
                _scrollX = 1e6;   // the new card in view (ChangeView stops at the end)
                Build();
            }));
            ClickThrough(card);
            return card;
        }

        /// <summary>
        /// A card's click: a button with no look of its own across the whole card, under its text and drawing (those
        /// let clicks through); the card's background shows hover and press. Also what Tab, Enter and screen readers use.
        /// </summary>
        private static Button Surface(Border bg, string fill, string name, string tip, Action click)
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
        private void Felt()
        {
            if (_word is not null)
                _word.Text = FeelPad.Words(Sel.Strength, Sel.Snap, Sel.Thump);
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
            int at = _sel < _taps.Count - 1 ? (Sel.At + _taps[_sel + 1].At) / 2 : Math.Min(Sel.At + 60, PatternTap.SpanMs);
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

        private static Canvas MiniPattern(PatternTap[] taps, double w)
        {
            var c = new Canvas { Width = w, Height = 20, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(12, 9, 0, 0), IsHitTestVisible = false };
            double span = taps[^1].At + 60;
            foreach (var t in taps)
                TapTimeline.Pulse(c, 9 + Math.Round((w - 18) * t.At / span), 10, Math.Min(20, 18 * Math.Sqrt(t.Strength / 255.0) * 1.6), 1);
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
    /// 50), the track 36 high with a middle line, each tap a pulse (seven bars fading, as tall as its strength on the
    /// pad's square-root scale; the picked one solid, the others faded), the picked tap's guide line, and the gaps
    /// measured under the track. Press a tap to pick it, drag to move it.
    /// </summary>
    internal sealed class TapTimeline : Grid
    {
        private const double TrackY = 28, TrackH = 36, Inset = 15;   // the pulses' centres from Inset to the width less Inset
        private static readonly double[] Envelope = { 0.5, 1, 0.82, 0.62, 0.44, 0.3, 0.18 };
        private readonly Canvas _c = new() { Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent) };
        private List<PatternTap> _taps = new();
        private int _sel;
        private bool _drag;

        public event Action<int>? Picked;
        public event Action<int>? Moved;   // the picked tap's new time, in ms (before snapping)
        public event Action? Released;

        public TapTimeline()
        {
            Children.Add(_c);
            SizeChanged += (_, _) => Draw();
            _c.PointerPressed += (_, e) =>
            {
                var p = e.GetCurrentPoint(_c).Position;
                if (p.Y < TrackY - 4 || p.Y > TrackY + TrackH + 4)
                    return;
                int near = -1;
                double best = 14;
                for (int i = 0; i < _taps.Count; i++)
                {
                    double d = Math.Abs(X(_taps[i].At) - p.X);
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
                _drag = _c.CapturePointer(e.Pointer);
            };
            _c.PointerMoved += (_, e) =>
            {
                if (_drag)
                    Moved?.Invoke((int)Math.Round((e.GetCurrentPoint(_c).Position.X - Inset) / (ActualWidth - 2 * Inset) * PatternTap.SpanMs));
            };
            void End(Pointer p)
            {
                if (!_drag)
                    return;
                _drag = false;
                _c.ReleasePointerCapture(p);
                Released?.Invoke();
            }
            _c.PointerReleased += (_, e) => End(e.Pointer);
            _c.PointerCaptureLost += (_, e) => End(e.Pointer);
        }

        public void Show(List<PatternTap> taps, int selected)
        {
            _taps = taps.ToList();
            _sel = selected;
            Draw();
        }

        private double X(int at) => Math.Round(Inset + at / (double)PatternTap.SpanMs * (ActualWidth - 2 * Inset));

        /// <summary>A pulse centred at x: seven bars 2 wide, 3 apart, mirrored about mid, the tallest amp high.</summary>
        public static void Pulse(Canvas c, double x, double mid, double amp, double opacity)
        {
            for (int k = 0; k < Envelope.Length; k++)
            {
                double h = Math.Max(2, Math.Round(amp * Envelope[k]));
                var bar = new Border { Width = 2, Height = h, CornerRadius = new CornerRadius(1), Background = Ui.B("accent"), Opacity = opacity };
                Canvas.SetLeft(bar, x - 9 + k * 3);
                Canvas.SetTop(bar, Math.Round(mid - h / 2));
                c.Children.Add(bar);
            }
        }

        private void Draw()
        {
            _c.Children.Clear();
            double w = ActualWidth;
            if (w <= 0)
                return;
            for (int k = 0; k <= PatternTap.SpanMs; k += 10)
            {
                bool major = k % 50 == 0;
                Add(new Border { Width = 1, Height = major ? 8 : 4, Background = Ui.B(major ? "line" : "divider") }, X(k), major ? 16 : 20);
                if (!major)
                    continue;
                var t = Ui.Text(k == PatternTap.SpanMs ? $"{k} ms" : k.ToString(), 11, "dim", font: "CbMonoFont");
                t.Measure(new global::Windows.Foundation.Size(200, 40));
                double tw = t.DesiredSize.Width;
                Add(t, k == 0 ? X(k) : k == PatternTap.SpanMs ? X(k) - tw + 1 : X(k) - tw / 2, 0);
            }
            Add(new Border { Width = w, Height = TrackH, CornerRadius = new CornerRadius(8), Background = Ui.B("paper"), BorderBrush = Ui.B("line"), BorderThickness = new Thickness(1) }, 0, TrackY);
            Add(new Border { Width = w - 16, Height = 1, Background = Ui.B("divider") }, 8, TrackY + TrackH / 2);
            for (int i = 0; i < _taps.Count; i++)
                Pulse(_c, X(_taps[i].At), TrackY + TrackH / 2, Math.Min(TrackH - 8, (TrackH - 8) * Math.Sqrt(_taps[i].Strength / 255.0) * 1.4), i == _sel ? 1 : 0.45);
            if (_taps.Count > 0)
                Add(new Border { Width = 1, Height = TrackH, Background = Ui.B("accent") }, X(_taps[_sel].At), TrackY);
            // the gaps, under the track: a line with end ticks and "+80 ms"
            double y = TrackY + TrackH + 8;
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
                    Add(t, Math.Round((x1 + x2 - t.DesiredSize.Width) / 2), y + 8);
                }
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
