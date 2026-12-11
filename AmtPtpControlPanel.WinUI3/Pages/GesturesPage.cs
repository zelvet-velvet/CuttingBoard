using CuttingBoard.Agent;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace AmtPtpControlPanel.WinUI3.Pages
{
    /// <summary>
    /// Gestures (Vellum Gestures): Windows gestures (what Windows does with 3 and 4 fingers, and Loop desktops on top
    /// of its 4-finger swipe), then CuttingBoard's own gestures (one row each: fingers, the gesture, its action, edit,
    /// on/off), then the gesture options. Add gesture and the pencil open
    /// Record gesture.
    /// </summary>
    public sealed class GesturesPage : PageBase
    {
        public static readonly string[] Actions =
            { "Copy", "Paste", "Open Calculator", "Show desktop", "Switch apps", "Switch desktops", "Switch tabs", "Volume", "Number pad", "Custom shortcut" };

        private static readonly (string Gesture, string Icon, string Action)[] Windows =
        {
            ("3-finger tap", "pointer", "Custom shortcut"), ("4-finger tap", "pointer", "Custom shortcut"),
            ("3-finger swipe", "arrow-left-right", "Switch apps"), ("4-finger swipe", "arrow-left-right", "Switch desktops"),
        };

        // three examples (a firm press, a drawn shape, one switched off), as in the screen. The first is real since
        // Phase 4: the firm press (the agent runs it, see CuttingBoard.Agent FirmPress); the others until Phase 5.
        private static readonly (string Fingers, string Gesture, string Icon, string Action, bool On)[] Mine =
        {
            ("1 finger", "Firm press", "circle-dot", "Copy", true),
            ("2 fingers", "Draw C", "spline", "Open Calculator", true), ("5 fingers", "Pinch", "shrink", "Show desktop", false),
        };

        public GesturesPage() : base("Gestures", "Taps, swipes, presses and shapes")
        {
            var add = Ui.Button("Add gesture", icon: "plus");
            add.Click += (_, _) => Go?.Invoke("gesture-record");
            HeaderRight.Children.Add(add);

            var page = Ui.Rows(48 + 3 * 56 + 4, 16, 45 + Mine.Length * 56 + 4, 16, Ui.SettingsCardHeight(false, 1), null);
            page.Children.Add(WindowsCard());
            page.Children.Add(Ui.At(Table(), 2));
            page.Children.Add(Ui.At(Ui.SettingsCard(null,
                ("Tap back when a gesture runs", "The trackpad plays a short pattern, so you feel it ran", "vibrate", TapBack())), 4));
            Body.Children.Add(page);
        }

        /// <summary>
        /// Windows gestures (Vellum gs-win): the head, Windows' four gestures as two rows of two (56 high, a divider on
        /// top from 20; two columns 24 apart, 20 from both edges; in each an icon tile 32, the gesture at 44, what it does
        /// on the cell's right edge, dim), then Loop desktops, which builds on Windows' 4-finger swipe. No link here: Windows touchpad
        /// settings is one row on the Pointer page (one thing, one place).
        /// </summary>
        private static Border WindowsCard()
        {
            var g = new Grid();
            Ui.CardHead(g, "Windows gestures");
            for (int r = 0; r < 2; r++)
            {
                var row = Ui.Columns(20, null, 24, null, 20);
                row.Height = 56;
                row.VerticalAlignment = VerticalAlignment.Top;
                row.Margin = new Thickness(0, 48 + r * 56, 0, 0);
                row.Children.Add(Ui.At(Ui.Divider(new Thickness(20, 0, 0, 0)), 0, 0, 5));
                for (int c = 0; c < 2; c++)
                {
                    var (gesture, icon, action) = Windows[r * 2 + c];
                    var cell = Ui.Columns(32, 12, 140, null);
                    cell.VerticalAlignment = VerticalAlignment.Center;
                    cell.Children.Add(new Border
                    {
                        Width = 32, Height = 32, CornerRadius = new CornerRadius(8), Background = Ui.B("paper"), BorderBrush = Ui.B("line"),
                        BorderThickness = new Thickness(1), Child = Lucide.Icon(icon, 16, "dim"),
                    });
                    var gt = Ui.Text(gesture, 14);
                    gt.VerticalAlignment = VerticalAlignment.Center;
                    cell.Children.Add(Ui.At(gt, 0, 2));
                    var at = Ui.Text(action, 14, "dim");
                    at.VerticalAlignment = VerticalAlignment.Center;
                    at.HorizontalAlignment = HorizontalAlignment.Right;   // on the cell's right edge
                    at.TextTrimming = TextTrimming.CharacterEllipsis;
                    cell.Children.Add(Ui.At(at, 0, 3));
                    row.Children.Add(Ui.At(cell, 0, 1 + c * 2));
                }
                g.Children.Add(row);
            }
            g.Children.Add(Ui.SettingRow(2, true, "Loop desktops", "repeat", Ui.Switch(true, _ => { }),
                "A 4-finger swipe past the last desktop goes to the first, and back (needs Switch desktops)"));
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
                var r = Ui.Columns(20, 128, 280, null, 32, 32, 14, 36, 26);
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
                    r.Children.Add(Ui.At(FirmPressAction(), 0, 3));
                    r.Children.Add(Ui.At(Ui.Switch(Settings.GetBool(Settings.FirmPressOn, false), v =>
                    {
                        Settings.SetBool(Settings.FirmPressOn, v);
                        SettingsPage.TellAgent();
                    }), 0, 7));
                    g.Children.Add(r);
                    continue;
                }
                var dd = Ui.Dropdown(action, double.NaN, Actions);
                dd.MaxWidth = 300;
                dd.HorizontalAlignment = HorizontalAlignment.Stretch;
                r.Children.Add(Ui.At(dd, 0, 3));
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
        /// Tap back: Customize (the Tap back panel, a flyout over the page: the pattern, see TapBackPanel) 8 left of the
        /// switch. Saved to settings.ini as it changes; the agent reads it at each tap.
        /// </summary>
        private static StackPanel TapBack()
        {
            var edit = Ui.Button("Customize", width: 110);
            edit.Flyout = TapBackPanel.Flyout();
            var sw = Ui.Switch(Settings.GetBool(Settings.GesturesTapBack, true), v =>
            {
                Settings.SetBool(Settings.GesturesTapBack, v);
                edit.IsEnabled = v;
            });
            edit.IsEnabled = Settings.GetBool(Settings.GesturesTapBack, true);
            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right };
            row.Children.Add(edit);
            row.Children.Add(sw);
            return row;
        }

        /// <summary>What a firm press can run (keep in step with the agent's FirmPress.RunAction).</summary>
        private static readonly string[] FirmActions = { "Copy", "Paste", "Open Calculator", "Show desktop", "Custom shortcut" };

        /// <summary>
        /// The firm press's action: the dropdown as in the other rows, and for Custom shortcut a keys field (130) 8 to its
        /// right ("Ctrl+Shift+S"), the dropdown narrower by as much. Saved at once and the agent told.
        /// </summary>
        private static Grid FirmPressAction()
        {
            string action = Settings.Get(Settings.FirmPressAction, Settings.FirmPressDefault);
            if (Array.IndexOf(FirmActions, action) < 0)
                action = Settings.FirmPressDefault;
            var host = new Grid();
            host.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            host.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            host.MaxWidth = 300;
            host.VerticalAlignment = VerticalAlignment.Center;
            var keys = Ui.TextField(Settings.Get(Settings.FirmPressShortcut, ""), 130);
            keys.PlaceholderText = "Ctrl+Shift+S";
            keys.Margin = new Thickness(8, 0, 0, 0);
            keys.Visibility = action == "Custom shortcut" ? Visibility.Visible : Visibility.Collapsed;
            void SaveKeys()
            {
                Settings.Set(Settings.FirmPressShortcut, keys.Text.Trim());
                SettingsPage.TellAgent();
            }
            keys.LostFocus += (_, _) => SaveKeys();
            keys.KeyDown += (_, e) =>
            {
                if (e.Key == global::Windows.System.VirtualKey.Enter)
                    SaveKeys();
            };
            var dd = Ui.Dropdown(action, double.NaN, FirmActions, v =>
            {
                Settings.Set(Settings.FirmPressAction, v);
                keys.Visibility = v == "Custom shortcut" ? Visibility.Visible : Visibility.Collapsed;
                SettingsPage.TellAgent();
            });
            dd.HorizontalAlignment = HorizontalAlignment.Stretch;
            host.Children.Add(dd);
            host.Children.Add(Ui.At(keys, 0, 1));
            return host;
        }
    }
}
