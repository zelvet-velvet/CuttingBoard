using CuttingBoard.Agent;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace AmtPtpControlPanel.WinUI3.Pages
{
    /// <summary>
    /// Gestures (Vellum Gestures): Windows gestures (what Windows does with 3 and 4 fingers, read live from Windows, and
    /// Loop desktops on top of its 4-finger swipe), then CuttingBoard's own gestures (one row each: fingers, the gesture, its action, edit,
    /// on/off), then the gesture options. Add gesture and the pencil open
    /// Record gesture.
    /// </summary>
    public sealed class GesturesPage : PageBase
    {
        public static readonly string[] Actions =
            { "Copy", "Paste", "Open Calculator", "Show desktop", "Switch apps", "Switch desktops", "Switch tabs", "Volume", "Number pad", "Custom shortcut" };

        // three examples (a firm press, a drawn shape, one switched off), as in the screen. The first is real since
        // Phase 4: the firm press (the agent runs it, see CuttingBoard.Agent FirmPress); the others until Phase 5.
        private static readonly (string Fingers, string Gesture, string Icon, string Action, bool On)[] Mine =
        {
            ("1 finger", "Firm press", "circle-dot", "Copy", true),
            ("2 fingers", "Draw C", "spline", "Open Calculator", true), ("5 fingers", "Pinch", "shrink", "Show desktop", false),
        };

        // the Windows gestures card, drawn again when one is changed in Windows while the page is open
        private readonly Grid _windows = new();
        private readonly WindowsGesturesWatch _watch;
        private (WindowsGestures.Row, WindowsGestures.Row, bool) _shown;

        public GesturesPage() : base("Gestures", "Taps, swipes, presses and shapes")
        {
            var add = Ui.Button("Add gesture", icon: "plus");
            add.Click += (_, _) => Go?.Invoke("gesture-record");
            HeaderRight.Children.Add(add);

            var page = Ui.Rows(48 + 24 + 2 * 40 + 56 + 4, 16, 45 + Mine.Length * 56 + 4, 16, Ui.SettingsCardHeight(false, 1), null);
            ShowWindows();
            _watch = new WindowsGesturesWatch(DispatcherQueue, ShowWindows);
            page.Children.Add(_windows);
            page.Children.Add(Ui.At(Table(), 2));
            page.Children.Add(Ui.At(Ui.SettingsCard(null,
                ("Tap back when a gesture runs", "The trackpad plays a short pattern, so you feel it ran", "vibrate", TapBack())), 4));
            Body.Children.Add(page);
        }

        public override void Leave() => _watch.Dispose();

        /// <summary>Draws the Windows gestures card, unless it already shows what Windows has now.</summary>
        private void ShowWindows()
        {
            var now = (WindowsGestures.Read(3), WindowsGestures.Read(4), WindowsGestures.FourFingerSwitchesDesktops());
            if (_windows.Children.Count > 0 && now == _shown)
                return;
            _shown = now;
            _windows.Children.Clear();
            _windows.Children.Add(WindowsCard());
        }

        /// <summary>
        /// Windows gestures (Vellum gs-win): the head with Change in Windows on its right (Windows' touchpad page: the
        /// gestures are set there, CuttingBoard only reads them, decided 2026-12-14); a line at 48, the column heads
        /// TAP / UP / DOWN / LEFT / RIGHT (11 bold, dim, at 52); one row 40 high per finger count, a divider on top, the
        /// label at 20 and the four values in equal columns from 168 to the card's right edge, less 20 (Vellum: 175
        /// apart; user 2026-12-14: no empty strip on the right, the values further from the labels). Then Loop desktops (a row at 152): Slide | Instant and
        /// its switch, greyed out while Windows' 4-finger left and right don't switch desktops.
        /// </summary>
        private static Border WindowsCard()
        {
            var g = new Grid();
            Ui.CardHead(g, "Windows gestures");
            var open = Ui.Button("Change in Windows", icon: "external-link");
            open.HorizontalAlignment = HorizontalAlignment.Right;
            open.VerticalAlignment = VerticalAlignment.Top;
            open.Margin = new Thickness(0, 8, 20, 0);
            ToolTipService.SetToolTip(open, "Opens Windows' touchpad settings, where these gestures are set");
            open.Click += async (_, _) => await global::Windows.System.Launcher.LaunchUriAsync(new Uri("ms-settings:devices-touchpad"));
            g.Children.Add(open);

            Grid Line(double top, double height)
            {
                var r = Ui.Columns(20, 148, null, null, null, null, 20);
                r.Height = height;
                r.VerticalAlignment = VerticalAlignment.Top;
                r.Margin = new Thickness(0, top, 0, 0);
                r.Children.Add(Ui.At(Ui.Divider(new Thickness(20, 0, 0, 0)), 0, 0, 7));
                return r;
            }
            var head = Line(48, 24);
            string[] heads = { "TAP", "UP", "DOWN", "LEFT / RIGHT" };
            for (int c = 0; c < heads.Length; c++)
            {
                var h = Ui.Text(heads[c], 11, "dim", bold: true);
                h.CharacterSpacing = 60;
                h.VerticalAlignment = VerticalAlignment.Top;
                h.Margin = new Thickness(0, 4, 0, 0);
                head.Children.Add(Ui.At(h, 0, 2 + c));
            }
            g.Children.Add(head);
            for (int i = 0; i < 2; i++)
            {
                int fingers = 3 + i;
                var w = WindowsGestures.Read(fingers);
                var r = Line(72 + i * 40, 40);
                r.Children.Add(Ui.At(Ui.Text($"{fingers} fingers", 14), 0, 1));
                string[] values = { w.Tap, w.Up, w.Down, w.Sideways };
                for (int c = 0; c < values.Length; c++)
                {
                    var t = Ui.Text(values[c], 13);
                    t.TextTrimming = TextTrimming.CharacterEllipsis;
                    t.Margin = new Thickness(0, 0, 12, 0);
                    t.IsHitTestVisible = true;
                    ToolTipService.SetToolTip(t, $"{fingers}-finger {heads[c].ToLowerInvariant()}: {values[c].Replace("Shortcut: ", "custom shortcut ")}");
                    r.Children.Add(Ui.At(t, 0, 2 + c));
                }
                g.Children.Add(r);
            }

            bool ready = WindowsGestures.FourFingerSwitchesDesktops();
            var loop = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 16 };
            loop.Children.Add(Ui.Segmented(new[] { "Slide", "Instant" }, Settings.LoopDesktopsInstant ? 1 : 0, i =>
            {
                Settings.Set(Settings.LoopDesktopsMode, i == 1 ? "Instant" : "Slide");
                SettingsPage.TellAgent();
            }));
            var sw = Ui.Switch(Settings.GetBool(Settings.LoopDesktops, false), v =>
            {
                Settings.SetBool(Settings.LoopDesktops, v);
                SettingsPage.TellAgent();
            });
            sw.VerticalAlignment = VerticalAlignment.Center;
            loop.Children.Add(sw);
            if (!ready)
            {
                loop.Opacity = 0.4;
                loop.IsHitTestVisible = false;
            }
            var loopRow = Ui.SettingRow(0, false, "Loop desktops", "repeat", loop, ready
                ? "A 4-finger swipe past the last desktop goes to the first, and back"
                : "Needs 4-finger left / right set to Switch desktops in Windows");
            loopRow.Margin = new Thickness(0, 152, 0, 0);
            loopRow.Children.Insert(0, Ui.At(Ui.Divider(new Thickness(20, 0, 0, 0)), 0, 0, 2));
            g.Children.Add(loopRow);
            return Ui.Card(g);
        }

        /// <summary>
        /// Columns: fingers at 20, the gesture at 148, the action at 428 (up to 300 wide, narrower with the sidebar
        /// open), edit 76 and on/off 26 from the right. Header 11 bold at 18, a line at 44, rows 56 high.
        /// </summary>
        private static Border Table()
        {
            Grid Row()
            {
                var r = Ui.Columns(20, 128, 280, null, 32, 32, 14, 36, 20); // switches 20 from the edge, as in every card
                // GESTURE gives way to ACTION in a narrow window (up to 280 as drawn, down to 150), so the firm
                // press's dropdown keeps its words next to the shortcut field
                r.ColumnDefinitions[2].Width = new GridLength(1, GridUnitType.Star);
                r.ColumnDefinitions[2].MinWidth = 150;
                r.ColumnDefinitions[2].MaxWidth = 280;
                r.ColumnDefinitions[3].Width = new GridLength(2, GridUnitType.Star);
                return r;
            }
            var g = new Grid();
            var head = Row();
            head.Height = 44;
            head.VerticalAlignment = VerticalAlignment.Top;
            foreach (var (t, col, span) in new[] { ("FINGERS", 1, 1), ("GESTURE", 2, 1), ("ACTION", 3, 1), ("ON/OFF", 7, 1) })
            {
                var h = Ui.Text(t, 11, "dim", bold: true);
                h.CharacterSpacing = 60;
                h.VerticalAlignment = VerticalAlignment.Top;
                h.Margin = new Thickness(0, 18, 0, 0);
                if (t == "ON/OFF")
                {
                    h.HorizontalAlignment = HorizontalAlignment.Right;
                    Grid.SetColumnSpan(h, 2);
                    Grid.SetColumn(h, 6);
                    head.Children.Add(h);
                    continue;
                }
                head.Children.Add(Ui.At(h, 0, col));
            }
            g.Children.Add(head);
            g.Children.Add(Ui.Divider(new Thickness(20, 44, 0, 0)));
            for (int i = 0; i < Mine.Length; i++)
            {
                var (fingers, gesture, icon, action, on) = Mine[i];
                var r = Row();
                r.Height = 56;
                r.VerticalAlignment = VerticalAlignment.Top;
                r.Margin = new Thickness(0, 45 + i * 56, 0, 0);
                if (i > 0)
                    r.Children.Add(Ui.At(Ui.Divider(new Thickness(20, 0, 0, 0)), 0, 0, 9));
                r.Children.Add(Ui.At(Ui.Text(fingers, 13, "dim"), 0, 1));
                var gs = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, VerticalAlignment = VerticalAlignment.Center };
                gs.Children.Add(new Border
                {
                    Width = 32, Height = 32, CornerRadius = new CornerRadius(8), Background = Ui.B("paper"), BorderBrush = Ui.B("line"),
                    BorderThickness = new Thickness(1), Child = Lucide.Icon(icon, 16, "dim"),
                });
                gs.Children.Add(Ui.Text(gesture, 14));
                r.Children.Add(Ui.At(gs, 0, 2));
                if (i == 0)
                {
                    // the firm press: real, saved to settings.ini; nothing to record, so no pencil
                    r.Children.Add(Ui.At(LeftUpTo(FirmPressAction(), 300), 0, 3));
                    r.Children.Add(Ui.At(Ui.Switch(Settings.GetBool(Settings.FirmPressOn, false), v =>
                    {
                        Settings.SetBool(Settings.FirmPressOn, v);
                        SettingsPage.TellAgent();
                    }), 0, 7));
                    g.Children.Add(r);
                    continue;
                }
                var dd = Ui.Dropdown(action, double.NaN, Actions);
                dd.HorizontalAlignment = HorizontalAlignment.Stretch;
                r.Children.Add(Ui.At(LeftUpTo(dd, 300), 0, 3));
                var edit = Ui.IconButton("pencil", "Record again");
                edit.Click += (_, _) => Go?.Invoke("gesture-record");
                r.Children.Add(Ui.At(edit, 0, 5));
                var sw = Ui.Switch(on, _ => { });
                r.Children.Add(Ui.At(sw, 0, 7));
                g.Children.Add(r);
            }
            return Ui.Card(g);
        }

        /// <summary>
        /// Tap back: Customize (the Tap back panel, a flyout in the middle of the app: the pattern, see TapBackPanel) 14 left of the
        /// switch, so its right edge lines up with the pencils in the list above. Saved to settings.ini as it changes; the agent reads it at each tap.
        /// </summary>
        private static StackPanel TapBack()
        {
            var edit = Ui.Button("Customize", width: 110);
            edit.Click += (_, _) => TapBackPanel.ShowCentered(edit);   // in the middle of the app
            var sw = Ui.Switch(Settings.GetBool(Settings.GesturesTapBack, true), v =>
            {
                Settings.SetBool(Settings.GesturesTapBack, v);
                edit.IsEnabled = v;
            });
            edit.IsEnabled = Settings.GetBool(Settings.GesturesTapBack, true);
            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 14, HorizontalAlignment = HorizontalAlignment.Right };
            row.Children.Add(edit);
            row.Children.Add(sw);
            return row;
        }

        /// <summary>
        /// <paramref name="e"/> from the column's left edge, as wide as the column up to <paramref name="max"/> (an
        /// element stretched with a MaxWidth is centred instead, away from its column head).
        /// </summary>
        private static Grid LeftUpTo(FrameworkElement e, double max)
        {
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1000, GridUnitType.Star), MaxWidth = max });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.Children.Add(e);
            return g;
        }

        /// <summary>What a firm press can run (keep in step with the agent's FirmPress.RunAction).</summary>
        private static readonly string[] FirmActions = { "Copy", "Paste", "Open Calculator", "Show desktop", "Custom shortcut" };

        /// <summary>
        /// The firm press's action: the dropdown as in the other rows, and for Custom shortcut a keys field (130) 8 to its
        /// right that records the keys pressed together ("Ctrl+Shift+S", up to 8, see KeyRecorder), the dropdown narrower by as much. Saved at once and the
        /// agent told.
        /// </summary>
        private static Grid FirmPressAction()
        {
            string action = Settings.Get(Settings.FirmPressAction, Settings.FirmPressDefault);
            if (Array.IndexOf(FirmActions, action) < 0)
                action = Settings.FirmPressDefault;
            var host = new Grid();
            host.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            host.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            host.VerticalAlignment = VerticalAlignment.Center;
            string saved = Settings.Get(Settings.FirmPressShortcut, "");
            var keys = Ui.TextField(saved, 130);
            // as wide as its keys (Ctrl+Alt+Shift+K+L): 130 up to 190, the dropdown left of it giving way (to its 110)
            keys.Width = double.NaN;
            keys.MinWidth = 130;
            keys.MaxWidth = 190;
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
                keys.Select(0, 0); // the start shows when even 190 is too few (8 keys), the rest in the tooltip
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
            Button? dd = null;
            var box = new Grid { Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            box.Visibility = action == "Custom shortcut" ? Visibility.Visible : Visibility.Collapsed;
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
                    Settings.Set(Settings.FirmPressShortcut, saved);
                    SettingsPage.TellAgent();
                    Show(saved, "Press keys");
                    dd?.Focus(FocusState.Programmatic); // recorded: leave the box (click it to record again)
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
                Settings.Set(Settings.FirmPressShortcut, saved);
                SettingsPage.TellAgent();
                Show(saved, "Press keys");
                ShowClear();
            };
            ShowClear();
            dd = Ui.Dropdown(action, double.NaN, FirmActions, v =>
            {
                Settings.Set(Settings.FirmPressAction, v);
                box.Visibility = v == "Custom shortcut" ? Visibility.Visible : Visibility.Collapsed;
                SettingsPage.TellAgent();
            });
            dd.HorizontalAlignment = HorizontalAlignment.Stretch;
            dd.MinWidth = 110; // never just the chevron: at least "Custom sh…"
            host.Children.Add(dd);
            host.Children.Add(Ui.At(box, 0, 1));
            return host;
        }
    }
}
