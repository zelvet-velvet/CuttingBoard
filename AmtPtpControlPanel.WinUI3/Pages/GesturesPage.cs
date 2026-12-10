using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace AmtPtpControlPanel.WinUI3.Pages
{
    /// <summary>
    /// Gestures (Vellum Gestures): what Windows does with 3 and 4 fingers, then CuttingBoard's own gestures (one row
    /// each: fingers, the gesture, its action, edit, on/off), then the gesture options. Add gesture and the pencil open
    /// Record gesture.
    /// </summary>
    public sealed class GesturesPage : PageBase
    {
        public static readonly string[] Actions =
            { "Copy", "Paste", "Open Calculator", "Show desktop", "Switch apps", "Switch desktops", "Switch tabs", "Volume", "Number pad", "Custom shortcut" };

        private static readonly (string Gesture, string Action)[] Windows =
            { ("3-finger tap", "Custom shortcut"), ("4-finger tap", "Custom shortcut"), ("3-finger swipe", "Switch apps"), ("4-finger swipe", "Switch desktops") };

        private static readonly (string Fingers, string Gesture, string Icon, string Action, bool On)[] Mine =
        {
            ("1 finger", "Firm press", "circle-dot", "Copy", true), ("2 fingers", "Firm press", "circle-dot", "Paste", true),
            ("2 fingers", "Draw C", "spline", "Open Calculator", true), ("5 fingers", "Pinch", "shrink", "Show desktop", false),
        };

        public GesturesPage() : base("Gestures", "Taps, swipes, presses and shapes")
        {
            var add = Ui.Button("Add gesture", icon: "plus");
            add.Click += (_, _) => Go?.Invoke("gesture-record");
            HeaderRight.Children.Add(add);

            var page = Ui.Rows(108, 16, 45 + Mine.Length * 56 + 4, 16, Ui.SettingsCardHeight(false, 2), null);
            page.Children.Add(WindowsCard());
            page.Children.Add(Ui.At(Table(), 2));
            page.Children.Add(Ui.At(Ui.SettingsCard(null,
                ("Loop desktops", "A 4-finger swipe past the last desktop goes to the first, and back. Needs Windows' 4-finger swipe on Switch desktops", "repeat", Ui.Switch(true, _ => { })),
                ("Tap back when a gesture runs", null, "vibrate", Ui.Switch(true, _ => { }))), 4));
            Body.Children.Add(page);
        }

        /// <summary>Head and Windows settings; four columns from 20, the gesture (12 dim) over what it does (14).</summary>
        private static Border WindowsCard()
        {
            var g = new Grid();
            Ui.CardHead(g, "Used by Windows");
            var open = Ui.Button("Windows settings", icon: "external-link");
            open.HorizontalAlignment = HorizontalAlignment.Right;
            open.VerticalAlignment = VerticalAlignment.Top;
            open.Margin = new Thickness(0, 10, 16, 0);
            open.Click += async (_, _) => await global::Windows.System.Launcher.LaunchUriAsync(new Uri("ms-settings:devices-touchpad"));
            g.Children.Add(open);
            var cols = Ui.Columns(null, null, null, null);
            cols.Margin = new Thickness(20, 52, 20, 0);
            cols.Height = 40;
            cols.VerticalAlignment = VerticalAlignment.Top;
            for (int i = 0; i < Windows.Length; i++)
            {
                var cell = new Grid { Margin = new Thickness(0, 0, 12, 0) };
                var a = Ui.Text(Windows[i].Gesture, 12, "dim");
                a.VerticalAlignment = VerticalAlignment.Top;
                var b = Ui.Text(Windows[i].Action, 14);
                b.VerticalAlignment = VerticalAlignment.Bottom;
                cell.Children.Add(a);
                cell.Children.Add(b);
                cols.Children.Add(Ui.At(cell, 0, i));
            }
            g.Children.Add(cols);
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
    }
}
