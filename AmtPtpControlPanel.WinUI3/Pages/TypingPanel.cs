using CuttingBoard.Agent;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Shapes;

namespace AmtPtpControlPanel.WinUI3.Pages
{
    /// <summary>
    /// The Typing panel (Vellum Number pad · Typing panel), from the Number pad page's Typing row: how the keys type
    /// while the number pad is on. Left, a small keypad with a hand on it (two fingers resting on 1 and 2, a third
    /// clicking 3; with Touch one finger landing on 3), in the real trackpad's shape (160 × 115 mm), and what each means; right, Type with, Resting fingers,
    /// Silent clicking (the Click page's own switch, applied at once), Feel per key, Hold to repeat and Between two keys.
    /// Saved as it changes; the agent reads it at once.
    /// </summary>
    internal sealed class TypingPanel : Grid
    {
        private const double PadW = 360, PadH = PadW * 115 / 160 + 0.25, W = PadW + 24 + 440, H = 66 + 6 * RowH, RowsX = PadW + 24, RowH = 64;

        public static void Show(FrameworkElement from) => TapBackPanel.ShowPanel(from, W, H, f => new TypingPanel(f));

        private TypingPanel(Flyout flyout)
        {
            Width = W;
            Height = H;

            // head: the tile, Typing and what it's for, the close button
            Add(new Border
            {
                Width = 36, Height = 36, CornerRadius = new CornerRadius(8), Background = Ui.B("paper"), BorderBrush = Ui.B("line"),
                BorderThickness = new Thickness(1), Child = Lucide.Icon("calculator", 18, "accent"),
            }, 0, 0);
            Add(Ui.Text("Typing", 15, bold: true), 48, -1);
            Add(Ui.Text("How keys type while the number pad is on", 13, "dim"), 48, 20);
            var close = Ui.IconButton("x", "Close");
            close.Width = close.Height = 32;
            close.BorderThickness = new Thickness(1);
            Ui.Paint(close, "paper", "edge");
            close.Click += (_, _) => flyout.Hide();
            Add(close, W - 32, 2);
            Add(Ui.Divider(new Thickness(0)), 0, 52, W);

            bool touch = Settings.NumberPadTypeWithNow == "Touch";
            var how = new Grid();
            how.Children.Add(HowItWorks(touch));
            Add(how, 0, 70);

            // the settings, one row each
            TextBlock? withDesc = null, restDesc = null, feelDesc = null, betweenDesc = null;
            var restHost = new Grid { Width = 36, Height = 32 };
            Button? betweenHost = null;
            var with = Ui.Segmented(Settings.NumberPadTypeWiths, Array.IndexOf(Settings.NumberPadTypeWiths, Settings.NumberPadTypeWithNow),
                i =>
                {
                    Save(Settings.NumberPadTypeWith, Settings.NumberPadTypeWiths[i]);
                    touch = i == 0;
                    how.Children.Clear();
                    how.Children.Add(HowItWorks(touch));
                    ShowWith();
                });
            withDesc = Row(0, "Type with", "", with,
                "Touch: a finger landing on a key types it, no click. Click: any click types. Firm click: press a little harder, for a hand that rests heavily on the keys.");
            restDesc = Row(1, "Resting fingers", "", restHost, null);

            // what follows Type with: with Touch no finger can rest (the switch shows off and dims, the pick is kept for Click)
            void ShowWith()
            {
                bool resting = Settings.GetBool(Settings.NumberPadResting, true);
                withDesc!.Text = Settings.NumberPadTypeWithNow switch
                {
                    "Touch" => "A finger landing on a key",
                    "Firm click" => "For a hand that rests heavily",
                    _ => "Any click on a key",
                };
                restHost.Children.Clear();
                var rest = Ui.Switch(!touch && resting, on =>
                {
                    Settings.SetBool(Settings.NumberPadResting, on);
                    SettingsPage.TellAgent();
                    restDesc!.Text = RestWords(on);
                });
                rest.VerticalAlignment = VerticalAlignment.Center;
                restHost.Children.Add(rest);
                restHost.Opacity = touch ? 0.4 : 1;
                restHost.IsHitTestVisible = !touch;
                restDesc!.Text = touch ? "Not with Touch: every finger that lands types" : RestWords(resting);
                if (feelDesc is not null)
                    feelDesc.Text = FeelWords(touch);
                if (betweenDesc is not null)
                    betweenDesc.Text = touch ? "With Touch, the key you landed on" : "Which key a click on the line types";
                if (betweenHost is not null)
                {
                    betweenHost.Opacity = touch ? 0.4 : 1;
                    betweenHost.IsHitTestVisible = !touch;
                }
            }
            var feel = Ui.Segmented(Settings.NumberPadFeels, Array.IndexOf(Settings.NumberPadFeels, Settings.NumberPadFeelNow), i =>
            {
                Save(Settings.NumberPadFeel, Settings.NumberPadFeels[i]);
                feelDesc!.Text = FeelWords(touch);
                // picked: felt at once, as a key would be
                PatternTap? tap = i switch { 1 => new PatternTap(0, 20, 6, 0), 2 => new PatternTap(0, 32, 10, 8), _ => null };
                if (tap is PatternTap t)
                {
                    if (DriverSettings.Saved.Silent)
                        t = t with { Snap = 0, Thump = 0 };   // as the agent plays it with silent clicking
                    _ = System.Threading.Tasks.Task.Run(() => Haptics.Play(new[] { t }));
                }
            });
            SilentRow(2);
            feelDesc = Row(3, "Feel per key", "", feel, null);
            var repeat = Ui.Switch(Settings.GetBool(Settings.NumberPadRepeat, true), on =>
            {
                Settings.SetBool(Settings.NumberPadRepeat, on);
                SettingsPage.TellAgent();
            });
            Row(4, "Hold to repeat", "Hold Backspace or an arrow to keep it going", repeat, null);
            betweenHost = Ui.Dropdown(Settings.NumberPadBetweenNow, 170, Settings.NumberPadBetweens, v => Save(Settings.NumberPadBetween, v));
            betweenDesc = Row(5, "Between two keys", "", betweenHost,
                "The nearer key: where the finger is when it clicks. The key you were on: where it first landed.");
            ShowWith();
        }

        /// <summary>
        /// Silent clicking (Vellum ck-silent): the same switch as on the Click page, as the clicks that type are the
        /// trackpad's own. Applied at once through the admin helper; while that runs the switch takes no clicks, and if
        /// it doesn't go through it goes back and the line says why. Greyed out while the Click page's Feedback is
        /// Strong or Off: neither has a silent form.
        /// </summary>
        private void SilentRow(int n)
        {
            const string words = "No snap or thump: a soft, quiet tap";
            bool usable = DriverSettings.Saved.Feedback == 0;
            var host = new Grid { Width = 36, Height = 32, Opacity = usable ? 1 : 0.4, IsHitTestVisible = usable };
            TextBlock? desc = null;
            void Show()
            {
                host.Children.Clear();
                var sw = Ui.Switch(DriverSettings.Saved.Silent, async on =>
                {
                    host.IsHitTestVisible = false;
                    desc!.Text = "Applying…";
                    desc.Foreground = Ui.B("dim");
                    string? error = await DriverSettings.ApplySilent(on);
                    desc.Text = error ?? words;
                    desc.Foreground = Ui.B(error is null ? "dim" : "warn");
                    ToolTipService.SetToolTip(desc, error);
                    host.IsHitTestVisible = true;
                    Show();
                });
                sw.VerticalAlignment = VerticalAlignment.Center;
                host.Children.Add(sw);
            }
            Show();
            desc = Row(n, "Silent clicking", usable ? words : "Needs Feedback on Normal on the Click page", host,
                "The same switch as on the Click page: every click is quiet, not only while typing");
            desc.IsHitTestVisible = true;
        }

        private static string FeelWords(bool touch) => touch && Settings.NumberPadFeelNow == "Off"
            ? "Off: with Touch you won't feel a key type" : "A tap on each key; Enter taps twice";

        private static string RestWords(bool on) => on ? "The finger that clicks is the one that types" : "A click types only with one finger down";

        private static void Save(string key, string value)
        {
            Settings.Set(key, value);
            SettingsPage.TellAgent();
        }

        /// <summary>A setting's row on the right: its name over a line saying what it does, the control at the right.</summary>
        private TextBlock Row(int n, string label, string desc, FrameworkElement control, string? tip)
        {
            double y = 66 + n * RowH;
            if (n > 0)
                Add(new Border { Height = 1, Background = Ui.B("divider") }, RowsX, y, W - RowsX);
            var name = Ui.Text(label, 14, semibold: true);
            Add(name, RowsX, y + 12);
            var d = Ui.Text(desc, 12, "dim");
            d.TextTrimming = TextTrimming.CharacterEllipsis;
            d.MaxWidth = W - RowsX - (control is Grid ? 64 : n == 0 ? 256 : 190);   // a switch is narrow, Type with has three choices
            Add(d, RowsX, y + 34);
            control.HorizontalAlignment = HorizontalAlignment.Right;
            control.VerticalAlignment = VerticalAlignment.Top;
            control.Margin = new Thickness(0, y + (RowH - (double.IsNaN(control.Height) ? 32 : control.Height)) / 2, 0, 0);
            Children.Add(control);
            if (tip is not null)
                ToolTipService.SetToolTip(name, tip);
            return d;
        }

        /// <summary>The small keypad with a hand on it, and under it what resting and clicking do;
        /// with Touch one finger landing, the rest of the hand off the pad.</summary>
        private static StackPanel HowItWorks(bool touch)
        {
            var panel = new StackPanel { Width = PadW, Spacing = 0 };
            var pad = new Grid { Width = PadW, Height = PadH };
            pad.Children.Add(new Border { CornerRadius = new CornerRadius(10), Background = Ui.B("paper"), BorderBrush = Ui.B("edge"), BorderThickness = new Thickness(1) });
            const double m = 10, gap = 6;
            double kw = (PadW - 2 * m - 3 * gap) / 4, kh = (PadH - 2 * m - 4 * gap) / 5;
            var c = new Canvas();
            (int R, int C, int Rs, int Cs, string L)[] keys =
            {
                (0, 0, 1, 1, "Num"), (0, 1, 1, 1, "/"), (0, 2, 1, 1, "*"), (0, 3, 1, 1, "⌫"),
                (1, 0, 1, 1, "7"), (1, 1, 1, 1, "8"), (1, 2, 1, 1, "9"), (1, 3, 1, 1, "−"),
                (2, 0, 1, 1, "4"), (2, 1, 1, 1, "5"), (2, 2, 1, 1, "6"), (2, 3, 1, 1, "+"),
                (3, 0, 1, 1, "1"), (3, 1, 1, 1, "2"), (3, 2, 1, 1, "3"), (3, 3, 2, 1, "Enter"),
                (4, 0, 1, 1, "C"), (4, 1, 1, 1, "0"), (4, 2, 1, 1, "."),
            };
            foreach (var k in keys)
            {
                double x = m + k.C * (kw + gap), y = m + k.R * (kh + gap);
                double w = k.Cs * kw + (k.Cs - 1) * gap, h = k.Rs * kh + (k.Rs - 1) * gap;
                bool clicked = k.L == "3", held = !touch && (k.L is "1" or "2");
                var key = new Grid { Width = w, Height = h };
                key.Children.Add(new Border
                {
                    CornerRadius = new CornerRadius(6), Background = Ui.B(clicked ? "selection" : "tile"),
                    BorderBrush = Ui.B(clicked ? "accent" : "line"), BorderThickness = new Thickness(clicked ? 1.5 : 1),
                });
                if (k.L == "⌫")   // the icon, as on the Number pad page: the character's × is too small to read
                {
                    var back = Lucide.Icon("delete", 20, "text");
                    back.HorizontalAlignment = HorizontalAlignment.Center;
                    back.VerticalAlignment = VerticalAlignment.Center;
                    key.Children.Add(back);
                }
                var t = Ui.Text(k.L, k.L.Length > 1 ? 12 : 15, clicked ? "text" : "dim", semibold: clicked, font: k.L.Length > 1 ? "CbUiFont" : "CbMonoFont");
                t.HorizontalAlignment = HorizontalAlignment.Center;
                t.VerticalAlignment = VerticalAlignment.Center;
                if (held || clicked)
                    t.Margin = new Thickness(0, 0, 32, 0);   // the finger sits beside the digit, which stays readable
                if (k.L != "⌫")
                    key.Children.Add(t);
                Canvas.SetLeft(key, x);
                Canvas.SetTop(key, y);
                c.Children.Add(key);
                if (held)
                    Place(c, Resting(), x + w / 2 + 16, y + h / 2);
                if (clicked)
                    Place(c, Clicking(), x + w / 2 + 16, y + h / 2);
            }
            pad.Children.Add(c);
            panel.Children.Add(pad);

            if (!touch)
                panel.Children.Add(Legend(Resting(14), "Resting: ignored", new Thickness(0, 16, 0, 0)));
            panel.Children.Add(Legend(Clicking(14), touch ? "Lands: types its key" : "Clicks: types its key", new Thickness(0, touch ? 16 : 8, 0, 0)));
            var note = Ui.Text(touch ? "Keep your hand off the pad, touch one key at a time" : "Rest your hand, click with any finger", 12, "dim");
            note.Margin = new Thickness(0, 18, 0, 0);
            panel.Children.Add(note);
            return panel;
        }

        private static StackPanel Legend(FrameworkElement mark, string words, Thickness margin)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Margin = margin, Height = 20 };
            mark.VerticalAlignment = VerticalAlignment.Center;
            row.Children.Add(mark);
            var t = Ui.Text(words, 12, "dim");
            t.VerticalAlignment = VerticalAlignment.Center;
            row.Children.Add(t);
            return row;
        }

        /// <summary>A resting finger: a grey disc.</summary>
        private static Grid Resting(double d = 22)
        {
            var g = new Grid { Width = d, Height = d };
            g.Children.Add(new Ellipse { Fill = Ui.B("dim"), Opacity = 0.35 });
            g.Children.Add(new Ellipse { Stroke = Ui.B("dim"), StrokeThickness = 1.5, Opacity = 0.6 });
            return g;
        }

        /// <summary>The clicking finger: an accent dot in a ring, a faint wave around it.</summary>
        private static Grid Clicking(double d = 30)
        {
            var g = new Grid { Width = d, Height = d };
            if (d > 16)
                g.Children.Add(new Ellipse { Stroke = Ui.B("accent"), StrokeThickness = 1.25, Opacity = 0.3 });
            g.Children.Add(new Ellipse { Width = d * 0.7, Height = d * 0.7, Stroke = Ui.B("accent"), StrokeThickness = 2, Opacity = 0.85 });
            g.Children.Add(new Ellipse { Width = d * 0.36, Height = d * 0.36, Fill = Ui.B("accent") });
            return g;
        }

        private static void Place(Canvas c, FrameworkElement e, double cx, double cy)
        {
            Canvas.SetLeft(e, Math.Round(cx - e.Width / 2));
            Canvas.SetTop(e, Math.Round(cy - e.Height / 2));
            c.Children.Add(e);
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
}
