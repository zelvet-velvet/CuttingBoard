using CuttingBoard.Agent;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Shapes;

namespace AmtPtpControlPanel.WinUI3.Pages
{
    /// <summary>
    /// Number pad (Vellum Number pad, Number pad · On): the keypad on the trackpad as it is now. Off, the keys faint and the
    /// press that turns it on drawn where it goes, the three steps under it; on, the keys lit and what was typed. The
    /// settings beside it, then the Hold card: what the hold feels and looks like, played on the trackpad.
    /// </summary>
    public sealed class NumberPadPage : PageBase
    {
        /// <summary>A key of a full-size keyboard's numpad: its cells, its label, and what it is with Num Lock off.</summary>
        private sealed record Key(int Row, int Col, int Rows, int Cols, string Label, string Nav = "");

        /// <summary>C, bottom left (user 2026-12-14): sends Esc, which clears Windows' Calculator; here, Typed.</summary>
        private const string ClearKey = "C";

        // the agent's NumberPad hits the same cells
        private static readonly Key[] Calculator =
        {
            new(0, 0, 1, 1, "Num\nLock"), new(0, 1, 1, 1, "/"), new(0, 2, 1, 1, "*"), new(0, 3, 1, 1, "⌫"),
            new(1, 0, 1, 1, "7", "Home"), new(1, 1, 1, 1, "8", "↑"), new(1, 2, 1, 1, "9", "PgUp"), new(1, 3, 1, 1, "−"),
            new(2, 0, 1, 1, "4", "←"), new(2, 1, 1, 1, "5"), new(2, 2, 1, 1, "6", "→"), new(2, 3, 1, 1, "+"),
            new(3, 0, 1, 1, "1", "End"), new(3, 1, 1, 1, "2", "↓"), new(3, 2, 1, 1, "3", "PgDn"), new(3, 3, 2, 1, "Enter"),
            new(4, 0, 1, 1, ClearKey, "clear"), new(4, 1, 1, 1, "0", "Ins"), new(4, 2, 1, 1, ".", "Del"),
        };

        /// <summary>The agent marks its window with this while the number pad is on (CuttingBoard.Agent Program.PadOnProp).</summary>
        private const string PadOnProp = "CuttingBoard.NumberPadOn";

        private const double Faint = 0.28;

        private readonly Grid _keys = new();
        private readonly Grid _surface = new();
        private readonly Dictionary<string, Button> _keyOf = new();
        private readonly Grid _corner = new();
        // the key held to turn the number pad on and off (Hold in the corner): Enter, bottom right (user 2026-12-13), so
        // ⌫ is free to repeat; Enter types when it's let go
        private const string CornerKey = "Enter";
        private readonly Grid _press = new() { IsHitTestVisible = false };
        private readonly TextBlock _typed = Ui.Text("", 16, semibold: true, font: "CbMonoFont");
        private readonly StackPanel _typedRow = new() { Orientation = Orientation.Horizontal, Spacing = 10, Height = 32 };
        // what was typed scrolls so its newest end shows (it used to cut the end off and keep the oldest, user 2026-12-13)
        private readonly ScrollViewer _typedView = new()
        {
            MaxWidth = 360, HorizontalScrollMode = ScrollMode.Disabled, HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden,
            VerticalScrollMode = ScrollMode.Disabled, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled, VerticalAlignment = VerticalAlignment.Center,
        };
        private readonly Button _clear = Ui.Button("Clear", width: 80);
        // the first step at the line's left end, the second under the pad's middle, the third at the line's right end
        private readonly Grid _steps = new()
        {
            ColumnDefinitions = { new() { Width = new(1, GridUnitType.Star) }, new() { Width = GridLength.Auto }, new() { Width = new(1, GridUnitType.Star) } },
            Background = new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.Transparent),   // the tooltip shows between the words too
        };
        private TextBlock? _sub;
        private bool _on;
        private readonly DispatcherTimer _watch = new() { Interval = TimeSpan.FromMilliseconds(250) };

        public NumberPadPage() : base("Number pad", "Type numbers on the trackpad")
        {
            // every choice goes into the shared settings file (the agent's number pad reads it)
            ShowKeys();
            _typedRow.Children.Add(Ui.Text("Typed", 13, "dim"));
            _typedView.Content = _typed;
            _typedRow.Children.Add(_typedView);
            _typed.SizeChanged += (_, _) => _typedView.ChangeView(_typedView.ScrollableWidth, null, null, true);
            _clear.Click += (_, _) => _typed.Text = "";
            // one strip under the divider: the steps across it while it's off, Typed and Clear while it's on
            var foot = new Grid();
            _typedRow.HorizontalAlignment = HorizontalAlignment.Left;
            _clear.HorizontalAlignment = HorizontalAlignment.Right;
            foot.Children.Add(_steps);
            foot.SizeChanged += (_, e) => FitSteps(e.NewSize.Width);
            foot.Children.Add(_typedRow);
            foot.Children.Add(_clear);
            var left = PadCard("Keypad", " ", PadView(), foot, null, TurnBar());
            // the strip's box, as wide as the card (the Parent isn't set before the card is on screen)
            if (((Grid)left.Child).Children.OfType<Grid>().FirstOrDefault(b => b.Children.Contains(foot)) is Grid box)
            {
                box.HorizontalAlignment = HorizontalAlignment.Stretch;
                box.Margin = new Thickness(20, 0, 20, 16);
            }
            _sub = ((Grid)left.Child).Children.OfType<TextBlock>().First(t => t.Text == " ");

            Loaded += (_, _) =>
            {
                XamlRoot?.Content?.AddHandler(KeyDownEvent, _keyDown, true);
                _watch.Start();
            };
            Unloaded += (_, _) =>
            {
                XamlRoot?.Content?.RemoveHandler(KeyDownEvent, _keyDown);
                _watch.Stop();
            };
            _watch.Tick += (_, _) =>
            {
                bool on = AgentSaysOn();
                if (on != _on)
                {
                    _on = on;
                    ShowState();
                }
            };
            _on = AgentSaysOn();

            var right = Ui.Rows(Ui.SettingsCardHeight(false, 5), 16, null);
            right.Children.Add(Ui.SettingsCard(null,
                ("Number pad", null, null, Ui.Switch(Settings.GetBool(Settings.NumberPadOn, false), v => { Settings.SetBool(Settings.NumberPadOn, v); SettingsPage.TellAgent(); })),
                ("Turn on", null, null, TurnOn()),
                ("Auto off", null, null, Choice(Settings.NumberPadAutoOff, "After 30 s idle", "Never", "After 10 s idle", "After 30 s idle", "After 1 min idle")),
                ("Typing", null, null, TypingButton()),
                ("Pill", null, null, PillButton())));
            right.Children.Add(Ui.At(HoldCard(), 2));
            ShowState();
            TwoColumns(left, right);
        }

        public override void Leave() => _watch.Stop();

        /// <summary>The Typing row's Customize: the Typing panel (how the keys type while it's on).</summary>
        private static Button TypingButton()
        {
            var b = Ui.Button("Customize", width: 104);
            ToolTipService.SetToolTip(b, "Click to type, resting fingers, the feel of each key, repeat");
            b.Click += (_, _) => TypingPanel.Show(b);
            return b;
        }

        private static bool AgentSaysOn()
        {
            IntPtr agent = Native.FindWindow("CuttingBoard.Agent", null);
            return agent != IntPtr.Zero && Native.GetProp(agent, PadOnProp) != IntPtr.Zero;
        }

        /// <summary>The Pill row's Customize, as Typing's (not a dropdown, user 2026-12-13): the pill picker in the middle of
        /// the window (Vellum Number pad · Pill option B); the tooltip says the pick.</summary>
        private static Button PillButton()
        {
            var b = Ui.Button("Customize", width: 104);
            ToolTipService.SetToolTip(b, PillPicker.Words());
            b.Click += (_, _) => PillPicker.Show(b, () => ToolTipService.SetToolTip(b, PillPicker.Words()));
            return b;
        }

        /// <summary>A dropdown 170 wide showing the saved choice (<paramref name="fallback"/> where none is saved) and saving a new pick.</summary>
        private static Button Choice(string key, string fallback, params string[] choices)
        {
            string saved = Settings.Get(key, fallback);
            return Ui.Dropdown(Array.IndexOf(choices, saved) >= 0 ? saved : fallback, 170, choices, v => { Settings.Set(key, v); SettingsPage.TellAgent(); });
        }

        /// <summary>
        /// Turn on (Vellum Number pad · Turn on): the dropdown's box, its menu each way's name over how it turns the pad on
        /// and off, the pick on the selection grey with an accent bar.
        /// </summary>
        private Button TurnOn()
        {
            var b = Ui.Dropdown(Settings.NumberPadTurnOnNow, 170, Settings.NumberPadTurnOns);
            var list = new StackPanel { Width = 256 };
            var presenter = new Style(typeof(FlyoutPresenter));
            presenter.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(4)));
            presenter.Setters.Add(new Setter(Control.BackgroundProperty, Ui.B("paper")));
            presenter.Setters.Add(new Setter(Control.BorderBrushProperty, Ui.B("edge")));
            presenter.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(1)));
            presenter.Setters.Add(new Setter(Control.CornerRadiusProperty, new CornerRadius(8)));
            presenter.Setters.Add(new Setter(FrameworkElement.MinWidthProperty, 0.0));
            presenter.Setters.Add(new Setter(FrameworkElement.MaxWidthProperty, 400.0));
            var flyout = new Flyout { Content = list, FlyoutPresenterStyle = presenter, Placement = Microsoft.UI.Xaml.Controls.Primitives.FlyoutPlacementMode.BottomEdgeAlignedRight };
            void Fill()
            {
                list.Children.Clear();
                string now = Settings.NumberPadTurnOnNow;
                for (int i = 0; i < Settings.NumberPadTurnOns.Length; i++)
                {
                    string way = Settings.NumberPadTurnOns[i];
                    bool picked = way == now;
                    var row = new Pressable(way) { Height = 48, CornerRadius = new CornerRadius(6) };
                    row.Fill = picked ? "selection" : null;
                    row.Hover = "selection";
                    var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(14, 0, 10, 0), Spacing = 2 };
                    words.Children.Add(Ui.Text(way, 13, semibold: picked));
                    words.Children.Add(Ui.Text(Settings.NumberPadTurnOnHints[i], 11, "dim"));
                    var g = new Grid();
                    if (picked)
                        g.Children.Add(new Border { Width = 3, Height = 18, CornerRadius = new CornerRadius(2), Background = Ui.B("accent"), HorizontalAlignment = HorizontalAlignment.Left });
                    g.Children.Add(words);
                    row.Child = g;
                    row.Pressed += () =>
                    {
                        flyout.Hide();
                        Settings.Set(Settings.NumberPadTurnOn, way);
                        if (b.Content is Grid box && box.Children[0] is TextBlock t)
                            t.Text = way;
                        ShowState();
                        SettingsPage.TellAgent();
                    };
                    list.Children.Add(row);
                }
            }
            flyout.Opening += (_, _) => Fill();
            b.Flyout = flyout;
            return b;
        }

        private static string HoldWords => Settings.HoldWords(Settings.NumberPadHoldMs);

        private static bool UsesCorner => Settings.NumberPadTurnOnNow == "Hold in the corner";

        /// <summary>A hold turns it on or off (all but the two-finger press; from the tray, the off press is a hold).</summary>
        // a hold turns it on (all but Two-finger press) or off (always: Enter held)
        private bool UsesHold => _on || Settings.NumberPadTurnOnNow != "Two-finger press";

        private string[] _stepsFull = Array.Empty<string>(), _stepsShort = Array.Empty<string>();
        private double _stepsRoom;   // the strip's width (0: not on screen yet)

        /// <summary>
        /// The steps in the room there is: the full words, or the short ones when those would be cut off (the sidebar open,
        /// a narrow window), with the full ones in the tooltip.
        /// </summary>
        private void FitSteps(double room)
        {
            _stepsRoom = room;
            DrawSteps(_stepsFull);
            _steps.Measure(new global::Windows.Foundation.Size(double.PositiveInfinity, double.PositiveInfinity));
            bool tight = room > 0 && _steps.DesiredSize.Width > room;
            if (tight)
                DrawSteps(_stepsShort);
            ToolTipService.SetToolTip(_steps, tight ? string.Join(" › ", _stepsFull) : null);
        }

        private void DrawSteps(string[] steps)
        {
            _steps.Children.Clear();
            for (int i = 0; i < steps.Length; i++)
            {
                var badge = Ui.Badge((i + 1).ToString(System.Globalization.CultureInfo.InvariantCulture));
                var words = Ui.Text(steps[i], 12);
                words.Margin = new Thickness(8, 0, 0, 0);
                words.VerticalAlignment = VerticalAlignment.Center;
                var step = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                step.Children.Add(badge);
                step.Children.Add(words);
                if (i == 1)
                {
                    _steps.Children.Add(Ui.At(step, 0, 1));
                    continue;
                }
                // an outer step and its arrow, the arrow in the middle of the gap to the second step
                var side = new Grid();
                for (int c = 0; c < 2; c++)
                    side.ColumnDefinitions.Add(new ColumnDefinition { Width = (c == 0) == (i == 0) ? GridLength.Auto : new GridLength(1, GridUnitType.Star) });
                var arrow = Lucide.Icon("chevron-right", 14, "dim");
                arrow.Margin = new Thickness(8, 0, 8, 0);
                (arrow.HorizontalAlignment, arrow.VerticalAlignment) = (HorizontalAlignment.Center, VerticalAlignment.Center);
                side.Children.Add(Ui.At(step, 0, i == 0 ? 0 : 1));
                side.Children.Add(Ui.At(arrow, 0, i == 0 ? 1 : 0));
                _steps.Children.Add(Ui.At(side, 0, i));
            }
        }

        /// <summary>
        /// The pad as it is now, and the words that go with Turn on: the subtitle, the steps, the press drawn on the pad
        /// (Enter, bottom right, for the corner, the middle for anywhere, two fingers, none for the tray).
        /// </summary>
        private void ShowState()
        {
            string turnOn = Settings.NumberPadTurnOnNow, hold = HoldWords;
            bool wide = Settings.NumberPadTurnNow == "Wide";
            _sub!.Text = (_on, turnOn) switch
            {
                (false, "Hold in the corner") => wide || !Settings.NumberPadPreviewLandscape ? "Off: hold the marked corner to turn it on"
                                                      : "Off: hold the marked corner, bottom right as held",
                (false, "Hold anywhere") => "Off: hold a firm press to turn it on",
                (false, "Two-finger press") => "Off: press firmly with two fingers to turn it on",
                (false, _) => "Off: turn it on from the tray",
                _ => $"On: hold Enter {hold} to turn it off",   // every way turns off the same
            };
            (_stepsFull, _stepsShort) = turnOn switch
            {
                "Hold in the corner" => (new[] { "Hold the marked corner", "Type numbers", "Hold it again to stop" }, new[] { "Hold corner", "Type", "Hold again" }),
                "Hold anywhere" => (new[] { "Hold a firm press", "Type numbers", "Hold Enter to stop" }, new[] { "Firm hold", "Type", "Hold Enter" }),
                "Two-finger press" => (new[] { "Two-finger press", "Type numbers", "Hold Enter to stop" }, new[] { "Two fingers", "Type", "Hold Enter" }),
                _ => (new[] { "On from the tray", "Type numbers", "Hold Enter to stop" }, new[] { "Tray", "Type", "Hold Enter" }),
            };
            FitSteps(_stepsRoom);
            _steps.Visibility = _on ? Visibility.Collapsed : Visibility.Visible;
            _typedRow.Visibility = _clear.Visibility = _on ? Visibility.Visible : Visibility.Collapsed;

            foreach (var (label, key) in _keyOf)
            {
                key.Opacity = _on ? 1 : Faint;
                key.IsHitTestVisible = _on;
            }
            // the corner key: off, the press drawn on it at full strength; on, Enter outlined with how to turn it off
            bool corner = UsesCorner;
            _corner.Visibility = !_on && corner ? Visibility.Visible : Visibility.Collapsed;
            _cornerChip.Text = UsesHold ? $"Hold {hold}" : "Press";
            Button back = _keyOf[CornerKey];
            back.Opacity = _on || !corner ? (_on ? 1 : Faint) : 0;
            Ui.Paint(back, "tile", _on ? "accent" : "line");   // on: Enter turns it off, whichever way turned it on
            _backHint.Text = $"hold {hold}";
            _backHint.Visibility = _on ? Visibility.Visible : Visibility.Collapsed;
            // a press anywhere or with two fingers: drawn in the middle of the pad
            _press.Children.Clear();
            if (!_on && turnOn is "Hold anywhere" or "Two-finger press")
            {
                var fingers = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Center };
                int n = turnOn == "Two-finger press" ? 2 : 1;
                for (int i = 0; i < n; i++)
                    fingers.Children.Add(Finger(44, 30, 12));
                var col = new StackPanel { Spacing = 6, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                col.Children.Add(fingers);
                var chip = Chip(UsesHold ? $"Hold {hold}" : "Press firmly", 12, 22);
                chip.HorizontalAlignment = HorizontalAlignment.Center;
                col.Children.Add(chip);
                _press.Children.Add(col);
            }
            ShowHoldCard();
        }

        /// <summary>A finger pressing firmly: an accent dot, its ring, and a fainter ring spreading out.</summary>
        private static Grid Finger(double wave, double ring, double dot)
        {
            var g = new Grid { Width = wave, Height = wave };
            g.Children.Add(new Ellipse { Width = wave, Height = wave, Stroke = Ui.B("accent"), StrokeThickness = 1.25, Opacity = 0.25 });
            g.Children.Add(new Ellipse { Width = ring, Height = ring, Stroke = Ui.B("accent"), StrokeThickness = 2, Opacity = 0.8 });
            g.Children.Add(new Ellipse { Width = dot, Height = dot, Fill = Ui.B("accent") });
            return g;
        }

        private static Border Chip(string words, double size, double height) => new()
        {
            Height = height, CornerRadius = new CornerRadius(height / 2), Background = Ui.B("accent"), Padding = new Thickness(height / 2, 0, height / 2, 0),
            Child = Ui.Text(words, size - 2, "onaccent", semibold: true),
        };

        private readonly TextBlock _cornerChip = Ui.Text("", 10, "onaccent", semibold: true);
        private readonly TextBlock _backHint = Ui.Text("", 12, "accent", semibold: true);

        /// <summary>The corner while it's off: Enter's place, bottom right, soft accent, a finger pressing and how long.</summary>
        private void BuildCorner()
        {
            _corner.Children.Add(new Border
            {
                CornerRadius = new CornerRadius(8), Background = Ui.B("accent"), Opacity = 0.16,
            });
            _corner.Children.Add(new Border
            {
                CornerRadius = new CornerRadius(8), BorderBrush = Ui.B("accent"), BorderThickness = new Thickness(1.5), Opacity = 0.7,
            });
            var finger = Finger(36, 24, 10);
            finger.RenderTransform = new Microsoft.UI.Xaml.Media.TranslateTransform { Y = -8 };
            _corner.Children.Add(finger);
            _cornerChip.HorizontalAlignment = HorizontalAlignment.Center;
            _cornerChip.VerticalAlignment = VerticalAlignment.Center;
            _corner.Children.Add(new Border
            {
                Height = 18, MinWidth = 62, CornerRadius = new CornerRadius(9), Background = Ui.B("accent"), Padding = new Thickness(8, 0, 8, 0),
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 5),
                Child = _cornerChip,
            });
            _corner.IsHitTestVisible = false;
        }

        /// <summary>
        /// Typed: what reaches this window from the trackpad while the number pad is on (its keys go to the window in
        /// front), and the drawn keys' clicks. Digits, . and the operators add on, Backspace takes one off; the key the
        /// trackpad pressed flashes on the drawing.
        /// </summary>
        private KeyEventHandler _keyDown => _onKey ??= (_, e) =>
        {
            var k = e.Key;
            string add = k switch
            {
                >= Windows.System.VirtualKey.Number0 and <= Windows.System.VirtualKey.Number9 => ((char)('0' + (k - Windows.System.VirtualKey.Number0))).ToString(),
                >= Windows.System.VirtualKey.NumberPad0 and <= Windows.System.VirtualKey.NumberPad9 => ((char)('0' + (k - Windows.System.VirtualKey.NumberPad0))).ToString(),
                Windows.System.VirtualKey.Decimal => ".",
                Windows.System.VirtualKey.Add => "+",
                Windows.System.VirtualKey.Subtract => "-",
                Windows.System.VirtualKey.Multiply => "*",
                Windows.System.VirtualKey.Divide => "/",
                _ => "",
            };
            if (k == Windows.System.VirtualKey.Back)
            {
                _typed.Text = _typed.Text.Length > 0 ? _typed.Text[..^1] : "";
                Flash("⌫");
            }
            else if (k == Windows.System.VirtualKey.Escape)
            {
                _typed.Text = "";
                Flash(ClearKey);
            }
            else
            {
                _typed.Text += add;
                Flash(k == Windows.System.VirtualKey.Enter ? "Enter" : add == "-" ? "−" : add);
            }
        };

        private KeyEventHandler? _onKey;

        private void Flash(string label)
        {
            if (!_on || !_keyOf.TryGetValue(label, out Button? key))
                return;
            string line = label == CornerKey && _on ? "accent" : "line";
            Ui.Paint(key, "selection", "accent");
            var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(160) };
            t.Tick += (_, _) =>
            {
                t.Stop();
                Ui.Paint(key, "tile", line);
            };
            t.Start();
        }

        /// <summary>The pad, drawn wide or standing tall as the trackpad sits; the Viewbox fits and centres it.</summary>
        private Viewbox PadView()
        {
            _surface.Children.Add(new Border { Background = Ui.B("paper"), BorderBrush = Ui.B("line"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(14) });
            // the top edge, the battery side, as on the Trackpad switch's small trackpads
            _surface.Children.Add(_edge);
            // a canvas, so the keypad standing tall isn't cut to the trackpad's shape before it turns
            _keyRoom.Children.Add(_keys);
            _surface.Children.Add(_keyRoom);
            _surface.Children.Add(_press);
            ShowTurn();
            return new Viewbox { Child = _surface, Stretch = Microsoft.UI.Xaml.Media.Stretch.Uniform, StretchDirection = StretchDirection.Both };
        }

        /// <summary>
        /// The pad as the trackpad is turned (Vellum Number pad · Turned left / right), drawn as Settings › Features ›
        /// Number pad preview says: always landscape (the trackpad as it's made, its top edge on top, only the keypad
        /// turned inside it, a quarter turn clockwise when turned left, back when turned right) or as you hold it
        /// (standing tall, the keys upright, the top edge on the side it's turned to).
        /// </summary>
        private void ShowTurn()
        {
            string turn = Settings.NumberPadTurnNow;
            bool wide = turn == "Wide", standing = !wide && !Settings.NumberPadPreviewLandscape;
            (_surface.Width, _surface.Height) = standing ? (PadH, PadW) : (PadW, PadH);
            (_keyRoom.Width, _keyRoom.Height) = (_surface.Width, _surface.Height);
            bool turned = !wide && !standing;
            (_keys.Width, _keys.Height) = wide ? (PadW, PadH) : (PadH, PadW);
            Canvas.SetLeft(_keys, turned ? (PadW - PadH) / 2 : 0);
            Canvas.SetTop(_keys, turned ? (PadH - PadW) / 2 : 0);
            _keys.RenderTransformOrigin = new Windows.Foundation.Point(0.5, 0.5);
            _keys.RenderTransform = new Microsoft.UI.Xaml.Media.RotateTransform { Angle = !turned ? 0 : turn == "Turned left" ? 90 : -90 };
            // the top edge: on top, or standing, on the side the top went to
            _edge.Width = standing ? 4 : double.NaN;
            _edge.Height = standing ? double.NaN : 4;
            _edge.Margin = standing ? new Thickness(0, 24, 0, 24) : new Thickness(24, 0, 24, 0);
            _edge.HorizontalAlignment = !standing ? HorizontalAlignment.Stretch : turn == "Turned left" ? HorizontalAlignment.Left : HorizontalAlignment.Right;
            _edge.VerticalAlignment = standing ? VerticalAlignment.Stretch : VerticalAlignment.Top;
            _edge.CornerRadius = !standing ? new CornerRadius(0, 0, 3, 3) : turn == "Turned left" ? new CornerRadius(0, 3, 3, 0) : new CornerRadius(3, 0, 0, 3);
            if (_sub is not null)
                ShowState();
        }

        // the top edge: white on the dark themes (user 2026-12-13); on the light ones their outline colour, not black (user 2026-12-18)
        private readonly Border _edge = new() { Background = Ui.B(Themes.IsDark ? "text" : "edge") };

        private readonly Canvas _keyRoom = new() { Width = PadW, Height = PadH };


        private static readonly string[] TurnHints = { "Wide", "Turned left, top on your left", "Turned right, top on your right" };

        /// <summary>
        /// Trackpad (Vellum np-turn), in the card's head: a switch of three small trackpads, the solid band on each its
        /// top edge (the battery side); the chosen one on the accent pill. Each has a brief hint, the window's own.
        /// </summary>
        private FrameworkElement TurnBar()
        {
            SwitchBar bar = null!;
            var parts = new List<Pressable>();
            int chosen = Math.Max(0, Array.IndexOf(Settings.NumberPadTurns, Settings.NumberPadTurnNow));
            void Show()
            {
                for (int i = 0; i < parts.Count; i++)
                    parts[i].Child = Mini(i, i == chosen ? "text" : "dim", bar.XamlRoot?.RasterizationScale ?? 1);
                bar.Pick(chosen);
            }
            for (int i = 0; i < 3; i++)
            {
                int index = i;
                var p = new Pressable(TurnHints[i]) { Width = 44 };
                ToolTipService.SetToolTip(p, TurnHints[i]);
                p.Pressed += () =>
                {
                    if (index == chosen)
                        return;
                    chosen = index;
                    Show();
                    Settings.Set(Settings.NumberPadTurn, Settings.NumberPadTurns[index]);
                    SettingsPage.TellAgent();
                    ShowTurn();
                };
                parts.Add(p);
            }
            bar = new SwitchBar(parts, 32);
            Show();
            bar.Loaded += (_, _) => Show();   // the monitor's scale is known once it's on screen
            return bar;
        }

        /// <summary>
        /// A small trackpad (0 wide, 1 top on the left, 2 on the right): an outline 1 pixel at 100 %, 2 at 125-150 %, its
        /// top edge a solid band 4 thick, every size in whole screen pixels at <paramref name="s"/> so it stays sharp
        /// (Design rules, Sharp at every scale).
        /// </summary>
        private static Grid Mini(int turn, string color, double s)
        {
            double Px(double dip) => Math.Max(1, Math.Round(dip * s)) / s;
            double stroke = Math.Max(1, Math.Round(1.25 * s - 0.01)) / s;
            bool tall = turn > 0;
            double longSide = Px(20), shortSide = Px(14), band = Px(4);
            var g = new Grid { Width = tall ? shortSide : longSide, Height = tall ? longSide : shortSide, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            g.Children.Add(new Border { BorderBrush = Ui.B(color), BorderThickness = new Thickness(stroke), CornerRadius = new CornerRadius(Px(3)) });
            g.Children.Add(new Border
            {
                Background = Ui.B(color), CornerRadius = new CornerRadius(Px(2)),
                Width = tall ? band : double.NaN, Height = tall ? double.NaN : band,
                HorizontalAlignment = turn == 1 ? HorizontalAlignment.Left : turn == 2 ? HorizontalAlignment.Right : HorizontalAlignment.Stretch,
                VerticalAlignment = tall ? VerticalAlignment.Stretch : VerticalAlignment.Top,
            });
            return g;
        }

        /// <summary>
        /// The numpad of a full-size keyboard, 4 × 5 cells 12 from the surface's edge and 8 apart, its tall + split into
        /// − and + and Backspace at the top right: Enter two rows tall, the wide 0 split into C and 0, what each is with Num Lock off printed
        /// small under it; all but the digits, . and Backspace dim. A click types the key; Num Lock is just a label here.
        /// </summary>
        private void ShowKeys()
        {
            _keys.Padding = new Thickness(12);
            _keys.RowSpacing = 8;
            _keys.ColumnSpacing = 8;
            for (int i = 0; i < 5; i++)
                _keys.RowDefinitions.Add(new RowDefinition());
            for (int i = 0; i < 4; i++)
                _keys.ColumnDefinitions.Add(new ColumnDefinition());
            foreach (Key k in Calculator)
            {
                bool digit = k.Label.Length == 1 && (char.IsDigit(k.Label[0]) || k.Label == ".");
                bool lined = digit || k.Label == ClearKey;   // C stands on the digits' line
                bool word = k.Label.Length > 1;
                var label = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                if (k.Label == "⌫")
                {
                    var icon = Lucide.Icon("delete", 22, "text");
                    icon.HorizontalAlignment = HorizontalAlignment.Center;
                    label.Children.Add(icon);
                }
                else
                {
                    var main = Ui.Text(k.Label, word ? 12 : 20, digit ? "text" : "dim", semibold: true, font: word ? "CbUiFont" : "CbMonoFont");
                    main.HorizontalAlignment = HorizontalAlignment.Center;
                    main.TextAlignment = TextAlignment.Center;
                    label.Children.Add(main);
                    if (k.Label == CornerKey)
                    {
                        _backHint.HorizontalAlignment = HorizontalAlignment.Center;
                        _backHint.Margin = new Thickness(0, 4, 0, 0);
                        label.Children.Add(_backHint);
                    }
                }
                // under each digit (and .) a slot of the same height (empty on 5), so the digits of a
                // row sit on one line whether an arrow, a word or nothing is under them
                if (lined)   // the digits, . and C line up; the symbols (/ * − +) and ⌫ stay centred in their keys
                {
                    string? arrow = k.Nav switch { "↑" => "arrow-up", "↓" => "arrow-down", "←" => "arrow-left", "→" => "arrow-right", _ => null };
                    var slot = new Grid { Height = 22, Margin = new Thickness(0, 2, 0, 0) };
                    if (k.Nav.Length > 0)
                    {
                        // what the key is with Num Lock off, one size for all (the preview is drawn scaled down): the arrows
                        // as icons 20 px (a 10 px arrow character was too thin to read), the words 14 px, as tall as them
                        FrameworkElement nav = arrow is not null ? Lucide.Icon(arrow, 20, "dim") : Ui.Text(k.Nav, 14, "dim", semibold: true);
                        nav.HorizontalAlignment = HorizontalAlignment.Center;
                        nav.VerticalAlignment = VerticalAlignment.Center;
                        slot.Children.Add(nav);
                    }
                    label.Children.Add(slot);
                }
                else if (k.Nav.Length > 0)
                {
                    var nav = Ui.Text(k.Nav, 10, "dim");
                    nav.HorizontalAlignment = HorizontalAlignment.Center;
                    label.Children.Add(nav);
                }
                var key = new Button
                {
                    Content = label,
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    VerticalAlignment = VerticalAlignment.Stretch,
                    CornerRadius = new CornerRadius(8),
                    BorderThickness = new Thickness(1),
                };
                Ui.Paint(key, "tile", "line");
                string typed = k.Label switch { "−" => "-", "Enter" or "Num\nLock" => "", _ => k.Label };
                key.Click += (_, _) => _typed.Text = k.Label == ClearKey ? "" : k.Label == "⌫" ? (_typed.Text.Length > 0 ? _typed.Text[..^1] : "") : _typed.Text + typed;
                Ui.At(key, k.Row, k.Col, k.Cols);
                if (k.Rows > 1)
                    Grid.SetRowSpan(key, k.Rows);
                _keys.Children.Add(key);
                _keyOf[k.Label] = key;
            }
            BuildCorner();
            Ui.At(_corner, 3, 3);
            Grid.SetRowSpan(_corner, 2);
            _keys.Children.Add(_corner);
        }

        // ------------------------------------------------------------------ the Hold card

        // the lanes' axis (Vellum np-holdcard): the hold from 54 to 254, the done taps after it, 10 px a 90 ms
        private const double AxisX = 54, AxisW = 200, DonePxPerMs = 10 / 90.0, LaneX = 48, LaneW = 232;

        private readonly Grid _feel = new() { Height = 24, Width = LaneW, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
        private readonly Border _fill = new() { Height = 8, Width = 0, CornerRadius = new CornerRadius(4), Background = Ui.B("text"), Opacity = 0.7, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
        private readonly Border _head = new() { Width = 2, Height = 50, Background = Ui.B("accent"), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Visibility = Visibility.Collapsed };
        private readonly List<FrameworkElement> _holdOnly = new();
        private DispatcherTimer? _playing;

        /// <summary>
        /// Hold (Vellum np-holdcard): the hold on one time axis, 0 to On. The top lane is the pill filling (what you see),
        /// the bottom one the taps (what you feel): the countdown's ticks, then the done taps at On. Play runs a whole hold
        /// on the trackpad and moves a line across both. the hold's length typed at the axis' end, Countdown and When done under it; picking one
        /// plays it. Turned on without a hold, only When done stays.
        /// </summary>
        private Border HoldCard()
        {
            var g = new Grid();
            Ui.CardHead(g, "Hold", "What you feel and see");
            var play = new Button
            {
                Width = 32, Height = 32, Padding = new Thickness(0), CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1),
                Content = Lucide.Icon("play", 16, "text"), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 18, 20, 0),
            };
            Ui.Paint(play, "paper", "edge");
            ToolTipService.SetToolTip(play, "Play a hold on the trackpad");
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(play, "Play a hold");
            play.Click += (_, _) => Play();
            g.Children.Add(play);

            var lanes = new Grid();
            _holdOnly.Add(lanes);
            var see = Lucide.Icon("eye", 14, "dim");
            Place(see, 20, 59);
            lanes.Children.Add(see);
            var pill = new Border { Width = LaneW, Height = 12, CornerRadius = new CornerRadius(6), Background = Ui.B("paper"), BorderBrush = Ui.B("line"), BorderThickness = new Thickness(1) };
            Place(pill, LaneX, 60);
            lanes.Children.Add(pill);
            Place(_fill, LaneX + 2, 62);
            lanes.Children.Add(_fill);
            var feel = Lucide.Icon("vibrate", 14, "dim");
            Place(feel, 20, 83);
            lanes.Children.Add(feel);
            _feel.Children.Add(new Border { CornerRadius = new CornerRadius(6), Background = Ui.B("paper"), BorderBrush = Ui.B("line"), BorderThickness = new Thickness(1) });
            Place(_feel, LaneX, 78);
            lanes.Children.Add(_feel);
            // the taps' lane opens the Hold pattern panel, as Customize… does
            _feel.Background = new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.Transparent);
            ToolTipService.SetToolTip(_feel, "Click to set the hold's taps");
            _feel.Tapped += (_, _) => Customize();
            Place(_head, AxisX, 56);
            lanes.Children.Add(_head);
            // the axis, on one line under the lanes: 0 at their left edge, the hold's length ending at their right edge
            // (user 2026-12-16); the length is the number you type (0.5 to 3 s), so the card needs no row of words for it
            var axis = new Grid { Width = LaneW, Height = 32, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(LaneX, 100, 0, 0) };
            var zero = Ui.Text("0", 11, "dim", font: "CbMonoFont");
            zero.HorizontalAlignment = HorizontalAlignment.Left;
            zero.VerticalAlignment = VerticalAlignment.Center;
            axis.Children.Add(zero);
            string Secs() => (Settings.NumberPadHoldMs / 1000.0).ToString("0.#", System.Globalization.CultureInfo.InvariantCulture);
            var len = Ui.NumberEdit(Secs(), "s", EndFieldW, 11, typed =>
            {
                if (double.TryParse(typed.Replace(",", "."), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double s))
                {
                    Settings.Set(Settings.NumberPadHold, Settings.HoldWords((int)Math.Round(Math.Clamp(s, 0.5, 3) * 10) * 100));
                    ShowState();
                    SettingsPage.TellAgent();
                }
                return Secs();
            }, tip: "How long the hold lasts: 0.5 to 3 s, then Enter");
            len.HorizontalAlignment = HorizontalAlignment.Right;
            axis.Children.Add(len);
            lanes.Children.Add(axis);
            g.Children.Add(lanes);

            _countdownBox = HoldDropdown(Settings.NumberPadCountdowns, v =>
            {
                Settings.Set(Settings.NumberPadCountdown, v);
                Settings.Set(Settings.NumberPadHoldTaps, "");   // a built-in pick: not the user's own hold any more
                RefreshHold();
                SettingsPage.TellAgent();
                PlayTaps(Ticks());
            });
            var countdown = Ui.SettingRow(0, false, "Countdown", null, _countdownBox);
            countdown.Margin = new Thickness(0, 132, 0, 0);
            countdown.Children.Insert(0, Ui.Divider(new Thickness(20, 0, 0, 0)));
            Grid.SetColumnSpan((FrameworkElement)countdown.Children[0], 2);
            _holdOnly.Add(countdown);
            g.Children.Add(countdown);
            _doneBox = HoldDropdown(Settings.NumberPadDones, v =>
            {
                Settings.Set(Settings.NumberPadDone, v);
                Settings.Set(Settings.NumberPadHoldTaps, "");
                RefreshHold();
                SettingsPage.TellAgent();
                PlayTaps(Settings.NumberPadDoneTaps(v, !_on));
            });
            var done = Ui.SettingRow(1, false, "When done", null, _doneBox);
            done.Margin = new Thickness(0, 188, 0, 0);
            g.Children.Add(done);
            RefreshHold();
            return Ui.Card(g);
        }

        private const double EndFieldW = 32;   // the hold's length field, under the lanes' right edge

        private static void Place(FrameworkElement e, double x, double y)
        {
            e.HorizontalAlignment = HorizontalAlignment.Left;
            e.VerticalAlignment = VerticalAlignment.Top;
            e.Margin = new Thickness(x, y, 0, 0);
        }

        /// <summary>A dropdown made small (Vellum np-hc-len): 22 high, the value 12, the chevron 12.</summary>
        private static Button Small(Button b)
        {
            b.Height = 22;
            b.MinHeight = 22;
            b.Padding = new Thickness(10, 0, 8, 0);
            b.CornerRadius = new CornerRadius(6);
            if (b.Content is Grid content)
            {
                if (content.Children[0] is TextBlock t)
                    t.FontSize = 12;
                if (content.Children[1] is FontIcon chev)
                {
                    chev.FontSize = 12;
                    chev.Margin = new Thickness(6, 0, 0, 0);
                }
            }
            return b;
        }

        private static PatternTap[] Ticks()
        {
            int ms = Settings.NumberPadHoldMs;
            return Settings.NumberPadHoldTicks().Select(t => t.Tap with { At = (int)Math.Round(t.At * ms) }).ToArray();
        }

        private Button? _countdownBox, _doneBox;

        /// <summary>
        /// Countdown or When done: the built-in choices, then Customize… (the Hold pattern panel). While the hold is the
        /// user's own, both show its name (a saved one's, or Your own).
        /// </summary>
        private Button HoldDropdown(string[] choices, Action<string> picked)
        {
            var b = Ui.Dropdown("", 150, choices, picked);
            if (b.Flyout is MenuFlyout menu)
            {
                menu.Items.Add(new MenuFlyoutSeparator());
                var custom = new MenuFlyoutItem { Text = "Customize", MinWidth = 142 };
                custom.Click += (_, _) => Customize();
                menu.Items.Add(custom);
            }
            return b;
        }

        private void Customize() => TapBackPanel.ShowCentered(_feel, PatternKind.Hold(RefreshHold));

        /// <summary>The hold changed (a pick, the panel closed): the dropdowns' words and the taps' lane.</summary>
        private void RefreshHold()
        {
            var own = Settings.NumberPadCustomHold;
            string? name = own.Length == 0 ? null
                : Settings.NumberPadHoldSavedList.Where(p => p.Taps.SequenceEqual(own)).Select(p => p.Name).FirstOrDefault() ?? "Your own";
            SetText(_countdownBox, name ?? Settings.NumberPadCountdownNow);
            SetText(_doneBox, name ?? Settings.NumberPadDoneNow);
            DrawFeel();
        }

        private static void SetText(Button? b, string v)
        {
            if (b?.Content is Grid g && g.Children[0] is TextBlock t)
                t.Text = v;
            if (b is not null)
                Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(b, v);
        }

        /// <summary>The taps lane: each tick a small wave at its share of the hold, its height by strength; the done taps after On.</summary>
        private void DrawFeel()
        {
            while (_feel.Children.Count > 1)
                _feel.Children.RemoveAt(1);
            var mid = new Border { Height = 1, Background = Ui.B("divider"), Margin = new Thickness(6, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center };
            _feel.Children.Add(mid);
            foreach (var (at, tap) in Settings.NumberPadHoldTicks())
                Wave(AxisX - LaneX + at * AxisW, tap.Strength, new[] { 0.6, 1, 0.75, 0.42, 0.25 }, 3);
            foreach (PatternTap t in Settings.NumberPadDoneTapsNow(!_on))
                Wave(AxisX - LaneX + AxisW + t.At * DonePxPerMs, t.Strength, new[] { 0.65, 1, 0.7, 0.45 }, 2.5);
        }

        private void Wave(double x, int strength, double[] shape, double step)
        {
            double tall = Math.Clamp(strength / 24.0 * 12, 5, 18);
            for (int i = 0; i < shape.Length; i++)
            {
                double h = Math.Max(2, Math.Round(tall * shape[i]));
                _feel.Children.Add(new Border
                {
                    Width = 2, Height = h, CornerRadius = new CornerRadius(1), Background = Ui.B("accent"),
                    HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(Math.Round(x - 1 + i * step), 0, 0, 0),
                });
            }
        }

        /// <summary>Off and turned on without a hold: the lanes, the hold's length and Countdown dim (only When done is felt).</summary>
        private void ShowHoldCard()
        {
            bool hold = UsesHold;
            foreach (var e in _holdOnly)
            {
                e.Opacity = hold ? 1 : 0.4;
                e.IsHitTestVisible = hold;
                ToolTipService.SetToolTip(e, hold ? null : "Only for the holds");
            }
            DrawFeel();
        }

        private static void PlayTaps(PatternTap[] taps)
        {
            taps = PatternPlay.AsPlayed(taps);   // as the agent plays it
            if (taps.Length > 0)
                _ = System.Threading.Tasks.Task.Run(() => Haptics.Play(taps));
        }

        /// <summary>A whole hold on the trackpad: the countdown, then the done taps; the line runs across both lanes, the pill fills.</summary>
        private void Play()
        {
            _playing?.Stop();
            int ms = Settings.NumberPadHoldMs;
            PatternTap[] all = UsesHold ? Settings.NumberPadHoldPattern(ms, !_on) : Settings.NumberPadDoneTapsNow(!_on);
            PlayTaps(all);
            if (!UsesHold)
                return;
            int doneMs = all.Length > 0 ? all[^1].At - ms : 0;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            _head.Visibility = Visibility.Visible;
            _playing = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16) };
            _playing.Tick += (_, _) =>
            {
                double t = clock.ElapsedMilliseconds;
                double x = t <= ms ? AxisX + t / ms * AxisW : AxisX + AxisW + (t - ms) * DonePxPerMs;
                _head.Margin = new Thickness(Math.Round(Math.Min(x, LaneX + LaneW - 2)), 56, 0, 0);
                _fill.Width = Math.Round(Math.Min(1, t / ms) * (LaneW - 4));
                if (t > ms + doneMs + 400)
                {
                    _playing!.Stop();
                    _head.Visibility = Visibility.Collapsed;
                    _fill.Width = 0;
                }
            };
            _playing.Start();
        }
    }
}
