using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Shapes;

namespace AmtPtpControlPanel.WinUI3.Pages
{
    /// <summary>
    /// New gesture (Vellum Record gesture): left, the recorder (the pad with the takes drawn on it, Take 1-3, Record
    /// again); right, what was recorded and what happens when it matches. Cancel and Save go back to Gestures.
    /// </summary>
    public sealed class RecordGesturePage : PageBase
    {
        public RecordGesturePage() : base("New gesture", "Do it on the trackpad three times, then pick its action")
        {
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            var cancel = Ui.Button("Cancel");
            var save = Ui.Button("Save", primary: true, icon: "check", width: 84);
            cancel.Click += (_, _) => Go?.Invoke("gestures");
            save.Click += (_, _) => Go?.Invoke("gestures");
            buttons.Children.Add(cancel);
            buttons.Children.Add(save);
            HeaderRight.Children.Add(buttons);

            var takes = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            takes.Children.Add(Ui.Status("Take 1", "circle-check", "good"));
            takes.Children.Add(Ui.Status("Take 2", "circle-dot", "accent"));
            takes.Children.Add(Ui.Status("Take 3", "circle", "dim"));
            var again = Ui.Button("Record again", icon: "rotate-ccw");
            var left = PadCard("Record", "The pointer stays still while recording", Pad(Drawing()), takes, again,
                               Ui.Status("Recording", "circle-dot", "loud"), divider: false);

            var right = Ui.Rows(52 + 4 * 32 + 12, 16, Ui.SettingsCardHeight(true, 5), null);
            var got = new Grid();
            Ui.CardHead(got, "What was recorded");
            var clash = Ui.Status("No clash", "circle-check", "good");
            clash.HorizontalAlignment = HorizontalAlignment.Right;
            clash.VerticalAlignment = VerticalAlignment.Top;
            clash.Margin = new Thickness(0, 12, 20, 0);
            got.Children.Add(clash);
            var rows = new[] { ("hand", "Fingers", "2"), ("spline", "Shape", "Drawn C"), ("timer", "Duration", "0.6 s"), ("gauge", "Pressure", "Light") };
            for (int i = 0; i < rows.Length; i++)
                got.Children.Add(Ui.ValueRow(rows[i].Item1, rows[i].Item2, rows[i].Item3, 52 + i * 32));
            right.Children.Add(Ui.Card(got));
            right.Children.Add(Ui.At(Ui.SettingsCard("When it matches",
                ("Action", null, null, Ui.Dropdown("Open Calculator", 170, GesturesPage.Actions)),
                ("Starts with", null, null, Ui.Dropdown("Firm press", 170, new[] { "Firm press", "Hold 0.5 s", "3 fingers" })),
                ("Match", null, null, Ui.Segmented(new[] { "Loose", "Normal", "Strict" }, 1, _ => { })),
                ("Haptic tap", null, null, Ui.Switch(true, _ => { })),
                ("Works in", null, null, Ui.Dropdown("All apps", 170, new[] { "All apps", "One app…" }))), 2));
            TwoColumns(left, right);
        }

        /// <summary>Two takes of a drawn C (dots on an arc opening right, the first faint) and where the fingers started.</summary>
        private static Canvas Drawing()
        {
            var c = new Canvas();
            double cx = PadW / 2, cy = PadH / 2;
            void Trace(double r, double op, double off)
            {
                for (int k = 0; k < 22; k++)
                {
                    double a = (40 + 280.0 * k / 21) * Math.PI / 180;
                    var dot = new Ellipse { Width = 6, Height = 6, Fill = Ui.B("accent"), Opacity = op };
                    Canvas.SetLeft(dot, cx + off + r * Math.Cos(a) - 3);
                    Canvas.SetTop(dot, cy - r * Math.Sin(a) - 3);
                    c.Children.Add(dot);
                }
            }
            Trace(104, 0.25, -6);
            Trace(100, 0.9, 0);
            double sx = cx + 100 * Math.Cos(40 * Math.PI / 180), sy = cy - 100 * Math.Sin(40 * Math.PI / 180);
            void Finger(double x, double y, double ring)
            {
                var d = new Ellipse { Width = 22, Height = 22, Fill = Ui.B("accent"), Opacity = 0.9 };
                Canvas.SetLeft(d, x - 11);
                Canvas.SetTop(d, y - 11);
                c.Children.Add(d);
                if (ring > 0)
                {
                    var r = new Ellipse { Width = ring, Height = ring, Stroke = Ui.B("accent"), StrokeThickness = 1.5, Opacity = 0.6 };
                    Canvas.SetLeft(r, x - ring / 2);
                    Canvas.SetTop(r, y - ring / 2);
                    c.Children.Add(r);
                }
            }
            Finger(sx, sy, 34);
            Finger(sx + 30, sy + 8, 0);
            var start = Ui.Text("Start", 11, "dim");
            Canvas.SetLeft(start, sx + 50);
            Canvas.SetTop(start, sy - 26);
            c.Children.Add(start);
            return c;
        }
    }
}
