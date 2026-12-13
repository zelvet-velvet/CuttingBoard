using CuttingBoard.Agent;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Shapes;

namespace AmtPtpControlPanel.WinUI3.Pages
{
    /// <summary>
    /// The Typing panel (Vellum Number pad · Typing panel), from the Number pad page's Typing row: how the keys type
    /// while the number pad is on. Left, a small keypad with a hand on it (two fingers resting on 1 and 2, a third
    /// clicking 3) and what each means; right, Type with, Resting fingers, Feel per key, Hold to repeat and Between two
    /// keys. Saved as it changes; the agent reads it at once.
    /// </summary>
    internal sealed class TypingPanel : Grid
    {
        private const double W = 640, H = 386, PadW = 236, PadH = 206, RowsX = PadW + 24, RowH = 64;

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

            Add(HowItWorks(), 0, 70);

            // the settings, one row each
            var with = Ui.Segmented(Settings.NumberPadTypeWiths, Array.IndexOf(Settings.NumberPadTypeWiths, Settings.NumberPadTypeWithNow),
                i => Save(Settings.NumberPadTypeWith, Settings.NumberPadTypeWiths[i]));
            Row(0, "Type with", "Firm: for a hand that rests heavily", with,
                "Click: any click types. Firm click: press a little harder, for a hand that rests heavily on the keys.");
            TextBlock? restDesc = null;
            var rest = Ui.Switch(Settings.GetBool(Settings.NumberPadResting, true), on =>
            {
                Settings.SetBool(Settings.NumberPadResting, on);
                SettingsPage.TellAgent();
                if (restDesc is not null)
                    restDesc.Text = RestWords(on);
            });
            restDesc = Row(1, "Resting fingers", RestWords(Settings.GetBool(Settings.NumberPadResting, true)), rest, null);
            var feel = Ui.Segmented(Settings.NumberPadFeels, Array.IndexOf(Settings.NumberPadFeels, Settings.NumberPadFeelNow), i =>
            {
                Save(Settings.NumberPadFeel, Settings.NumberPadFeels[i]);
                // picked: felt at once, as a key would be
                PatternTap? tap = i switch { 1 => new PatternTap(0, 20, 6, 0), 2 => new PatternTap(0, 32, 10, 8), _ => null };
                if (tap is PatternTap t)
                    _ = System.Threading.Tasks.Task.Run(() => Haptics.Play(new[] { t }));
            });
            Row(2, "Feel per key", "A tap on each key; Enter taps twice", feel, null);
            var repeat = Ui.Switch(Settings.GetBool(Settings.NumberPadRepeat, true), on =>
            {
                Settings.SetBool(Settings.NumberPadRepeat, on);
                SettingsPage.TellAgent();
            });
            Row(3, "Hold to repeat", "Hold ⌫ or an arrow to keep it going", repeat, null);
            var between = Ui.Dropdown(Settings.NumberPadBetweenNow, 170, Settings.NumberPadBetweens, v => Save(Settings.NumberPadBetween, v));
            Row(4, "Between two keys", "Which key a click on the line types", between,
                "The nearer key: where the finger is when it clicks. The key you were on: where it first landed.");
        }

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
            d.MaxWidth = W - RowsX - (control is Grid ? 64 : 190);   // a switch is narrow
            Add(d, RowsX, y + 34);
            control.HorizontalAlignment = HorizontalAlignment.Right;
            control.VerticalAlignment = VerticalAlignment.Top;
            control.Margin = new Thickness(0, y + (RowH - 32) / 2, 0, 0);
            Children.Add(control);
            if (tip is not null)
                ToolTipService.SetToolTip(name, tip);
            return d;
        }

        /// <summary>The small keypad with a hand on it, and under it what resting and clicking do.</summary>
        private StackPanel HowItWorks()
        {
            var panel = new StackPanel { Width = PadW, Spacing = 0 };
            var pad = new Grid { Width = PadW, Height = PadH };
            pad.Children.Add(new Border { CornerRadius = new CornerRadius(10), Background = Ui.B("paper"), BorderBrush = Ui.B("edge"), BorderThickness = new Thickness(1) });
            const double m = 8, gap = 5;
            double kw = (PadW - 2 * m - 3 * gap) / 4, kh = (PadH - 2 * m - 4 * gap) / 5;
            var c = new Canvas();
            (int R, int C, int Rs, int Cs, string L)[] keys =
            {
                (0, 0, 1, 1, "Num"), (0, 1, 1, 1, "/"), (0, 2, 1, 1, "*"), (0, 3, 1, 1, "⌫"),
                (1, 0, 1, 1, "7"), (1, 1, 1, 1, "8"), (1, 2, 1, 1, "9"), (1, 3, 1, 1, "−"),
                (2, 0, 1, 1, "4"), (2, 1, 1, 1, "5"), (2, 2, 1, 1, "6"), (2, 3, 1, 1, "+"),
                (3, 0, 1, 1, "1"), (3, 1, 1, 1, "2"), (3, 2, 1, 1, "3"), (3, 3, 2, 1, "Enter"),
                (4, 0, 1, 2, "0"), (4, 2, 1, 1, "."),
            };
            foreach (var k in keys)
            {
                double x = m + k.C * (kw + gap), y = m + k.R * (kh + gap);
                double w = k.Cs * kw + (k.Cs - 1) * gap, h = k.Rs * kh + (k.Rs - 1) * gap;
                bool clicked = k.L == "3", held = k.L is "1" or "2";
                var key = new Grid { Width = w, Height = h };
                key.Children.Add(new Border
                {
                    CornerRadius = new CornerRadius(6), Background = Ui.B(clicked ? "selection" : "tile"),
                    BorderBrush = Ui.B(clicked ? "accent" : "line"), BorderThickness = new Thickness(clicked ? 1.5 : 1),
                });
                var t = Ui.Text(k.L, k.L.Length > 1 ? 10 : 12, clicked ? "text" : "dim", semibold: clicked, font: k.L.Length > 1 ? "CbUiFont" : "CbMonoFont");
                t.HorizontalAlignment = HorizontalAlignment.Center;
                t.VerticalAlignment = VerticalAlignment.Center;
                if (held || clicked)
                    t.Margin = new Thickness(0, 0, 24, 0);   // the finger sits beside the digit, which stays readable
                key.Children.Add(t);
                Canvas.SetLeft(key, x);
                Canvas.SetTop(key, y);
                c.Children.Add(key);
                if (held)
                    Place(c, Resting(), x + w / 2 + 12, y + h / 2);
                if (clicked)
                    Place(c, Clicking(), x + w / 2 + 12, y + h / 2);
            }
            pad.Children.Add(c);
            panel.Children.Add(pad);

            panel.Children.Add(Legend(Resting(14), "Resting: ignored", new Thickness(0, 16, 0, 0)));
            panel.Children.Add(Legend(Clicking(14), "Clicks: types its key", new Thickness(0, 8, 0, 0)));
            var note = Ui.Text("Rest your hand, click with any finger", 12, "dim");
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
        private static Grid Resting(double d = 16)
        {
            var g = new Grid { Width = d, Height = d };
            g.Children.Add(new Ellipse { Fill = Ui.B("dim"), Opacity = 0.35 });
            g.Children.Add(new Ellipse { Stroke = Ui.B("dim"), StrokeThickness = 1.5, Opacity = 0.6 });
            return g;
        }

        /// <summary>The clicking finger: an accent dot in a ring, a faint wave around it.</summary>
        private static Grid Clicking(double d = 22)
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
