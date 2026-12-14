using CuttingBoard.Agent;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace AmtPtpControlPanel.WinUI3.Pages
{
    /// <summary>
    /// The pill picker (Vellum Number pad · Pill option B), from the Number pad page's Pill row: in the middle of the
    /// window over the dimmed page, a click outside closes it (no close button, user 2026-12-13). Where: six small screens
    /// with the pill drawn in place, then By the pointer and Hidden; Style: Full, Compact, Badge. Saved at once; the agent
    /// redraws the pill. The same picker for Firm Press, then Draw's pill (user 2026-12-14), with Where only: that pill
    /// always says the same.
    /// </summary>
    internal sealed class PillPicker : Grid
    {
        private const double W = 292, TileW = 92, TileH = 56, Gap = 8;
        private static readonly string[] Spots = { "Top left", "Top centre", "Top right", "Bottom left", "Bottom centre", "Bottom right" };
        private readonly Action _changed;
        private readonly bool _gestures;

        public static void Show(FrameworkElement from, Action changed, bool gestures = false) =>
            TapBackPanel.ShowPanel(from, W, gestures ? 290 : 372, _ => new PillPicker(changed, gestures));

        /// <summary>The Pill row's words: the place, and the style unless hidden.</summary>
        public static string Words(bool gestures = false)
        {
            if (gestures)
                return GesturePlace;
            string place = Settings.NumberPadPillPlaceNow;
            return place == "Hidden" ? "Hidden" : $"{place}, {Settings.NumberPadPillStyleNow.ToLowerInvariant()}";
        }

        private static string GesturePlace =>
            Settings.Get(Settings.GesturesPillPlace, "By the pointer") is var p && Array.IndexOf(Settings.NumberPadPillPlaces, p) >= 0 ? p : "By the pointer";

        private PillPicker(Action changed, bool gestures)
        {
            _changed = changed;
            _gestures = gestures;
            Width = W;
            Build();
        }

        private void Build()
        {
            Children.Clear();
            string place = _gestures ? GesturePlace : Settings.NumberPadPillPlaceNow, style = _gestures ? "Full" : Settings.NumberPadPillStyleNow;

            var head = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
            head.Children.Add(Ui.Text("Pill", 15, bold: true));
            var sub = Ui.Text(_gestures ? "Where it shows" : "Where it shows and how much it says", 12, "dim");
            sub.VerticalAlignment = VerticalAlignment.Center;
            head.Children.Add(sub);
            Add(head, 0, -2);
            Add(Ui.Divider(new Thickness(0)), 0, 30, W);

            Add(Label("Where"), 0, 42);
            for (int i = 0; i < Spots.Length; i++)
            {
                double x = i % 3 * (TileW + Gap), y = 62 + i / 3 * 80;
                Add(Tile(Spots[i], Spots[i] == place, style), x, y);
            }
            Add(Option("mouse-pointer-2", "By the pointer", place), 0, 222);
            Add(Option("eye-off", "Hidden", place), 0, 256);

            if (_gestures)
                return;
            Add(Ui.Divider(new Thickness(0)), 0, 298, W);
            Add(Label("Style"), 0, 310);
            var seg = Ui.Segmented(Settings.NumberPadPillStyles, Array.IndexOf(Settings.NumberPadPillStyles, style), i => Pick(null, Settings.NumberPadPillStyles[i]), W);
            Add(seg, 0, 332);
        }

        private static TextBlock Label(string v) => Ui.Text(v, 11, "dim", semibold: true);

        /// <summary>A small screen with its taskbar and the pill where it would show, as long as the style makes it.</summary>
        private Pressable Tile(string spot, bool chosen, string style)
        {
            var screen = new Grid { Width = TileW, Height = TileH, VerticalAlignment = VerticalAlignment.Top };
            screen.Children.Add(new Border
            {
                CornerRadius = new CornerRadius(6), Background = Ui.B("paper"), BorderBrush = Ui.B(chosen ? "accent" : "edge"),
                BorderThickness = new Thickness(chosen ? 2 : 1),
            });
            screen.Children.Add(new Border
            {
                Height = 8, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(2, 0, 2, 2),
                CornerRadius = new CornerRadius(0, 0, 4, 4), Background = Ui.B("tile"),
            });
            bool top = spot.StartsWith("Top"), left = spot.EndsWith("left"), right = spot.EndsWith("right");
            screen.Children.Add(new Border
            {
                Width = style switch { "Compact" => 28, "Badge" => 12, _ => 40 }, Height = 9, CornerRadius = new CornerRadius(4.5), Background = Ui.B("accent"),
                HorizontalAlignment = left ? HorizontalAlignment.Left : right ? HorizontalAlignment.Right : HorizontalAlignment.Center,
                VerticalAlignment = top ? VerticalAlignment.Top : VerticalAlignment.Bottom,
                Margin = new Thickness(6, top ? 6 : 0, 6, top ? 0 : 14),
            });
            var words = Ui.Text(spot, 11, chosen ? "text" : "dim", semibold: chosen);
            words.HorizontalAlignment = HorizontalAlignment.Center;
            words.VerticalAlignment = VerticalAlignment.Top;
            words.Margin = new Thickness(0, TileH + 3, 0, 0);
            var g = new Grid { Width = TileW, Height = TileH + 20 };
            g.Children.Add(screen);
            g.Children.Add(words);
            var p = new Pressable(spot) { Child = g, Hover = null };
            p.Pressed += () => Pick(spot, null);
            ToolTipService.SetToolTip(p, spot);
            return p;
        }

        /// <summary>By the pointer or Hidden: a row with its icon, on the selection grey when picked.</summary>
        private Pressable Option(string icon, string name, string place)
        {
            bool chosen = name == place;
            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0) };
            row.Children.Add(Lucide.Icon(icon, 16, chosen ? "accent" : "dim"));
            row.Children.Add(Ui.Text(name, 13, semibold: chosen));
            var p = new Pressable(name) { Child = row, Width = W, Height = 32, CornerRadius = new CornerRadius(6), Fill = chosen ? "selection" : null, Hover = "selection" };
            p.Pressed += () => Pick(name, null);
            return p;
        }

        private void Pick(string? place, string? style)
        {
            if (place is not null)
                Settings.Set(_gestures ? Settings.GesturesPillPlace : Settings.NumberPadPosition, place);
            if (style is not null)
                Settings.Set(Settings.NumberPadPillStyle, style);
            SettingsPage.TellAgent();
            _changed();
            Build();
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
