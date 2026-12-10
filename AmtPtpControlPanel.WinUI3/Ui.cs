using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace AmtPtpControlPanel.WinUI3
{
    /// <summary>
    /// The Vellum screens' building blocks, at their sizes (vault: Tools/screens/gen_screens.py: button, segmented,
    /// toggle, card_head, value_row, settings_card). Pages are put together from these, so every page looks alike.
    /// </summary>
    internal static class Ui
    {
        public static Brush B(string token) => (Brush)Application.Current.Resources[Themes.BrushKey(token)];
        private static FontFamily F(string key) => (FontFamily)Application.Current.Resources[key];

        public static TextBlock Text(string v, double size = 13, string color = "text", bool bold = false, bool semibold = false,
                                     string font = "CbUiFont") => new()
        {
            Text = v,
            FontSize = size,
            Foreground = B(color),
            FontFamily = F(font),
            FontWeight = bold ? Microsoft.UI.Text.FontWeights.Bold : semibold ? Microsoft.UI.Text.FontWeights.SemiBold : Microsoft.UI.Text.FontWeights.Normal,
            VerticalAlignment = VerticalAlignment.Center,
            IsHitTestVisible = false,
        };

        /// <summary>A card: tile, 1 px line border, 10 px corners. Content is placed by margins, as in Vellum.</summary>
        public static Border Card(UIElement content) => new()
        {
            Background = B("tile"),
            BorderBrush = B("line"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10),
            Child = content,
        };

        /// <summary>Card head: title 15 bold at (20, 16), optional dim line at (20, 38).</summary>
        public static void CardHead(Grid card, string title, string? sub = null)
        {
            var t = Text(title, 15, bold: true);
            t.VerticalAlignment = VerticalAlignment.Top;
            t.Margin = new Thickness(20, 16, 0, 0);
            card.Children.Add(t);
            if (sub is null)
                return;
            var s = Text(sub, 13, "dim");
            s.VerticalAlignment = VerticalAlignment.Top;
            s.Margin = new Thickness(20, 38, 0, 0);
            card.Children.Add(s);
        }

        /// <summary>A button 32 high, 12 px side padding, 8 px corners: paper with an edge outline, or accent when primary.</summary>
        public static Button Button(string label, bool primary = false)
        {
            var b = new Button
            {
                Content = Text(label, 13, primary ? "onaccent" : "text", semibold: primary),
                Height = 32,
                Padding = new Thickness(12, 0, 12, 0),
                CornerRadius = new CornerRadius(8),
                BorderThickness = new Thickness(primary ? 0 : 1),
            };
            Paint(b, primary ? "accent" : "paper", primary ? "accent" : "edge");
            return b;
        }

        /// <summary>
        /// Segmented control: a paper frame with an edge outline, 32 high, 8 px corners, 2 px inset; options 13 px,
        /// 28 high, 10 px padding. The chosen one is a solid accent pill (6 px corners, semibold), the others dim.
        /// </summary>
        public static Border Segmented(string[] options, int chosen, Action<int> picked)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            var buttons = new List<Button>();
            void Show(int c)
            {
                for (int i = 0; i < buttons.Count; i++)
                {
                    bool on = i == c;
                    buttons[i].Content = Text(options[i], 13, on ? "onaccent" : "dim", semibold: on);
                    Paint(buttons[i], on ? "accent" : null, null);
                }
            }
            for (int i = 0; i < options.Length; i++)
            {
                int index = i;
                var b = new Button
                {
                    Height = 28,
                    Padding = new Thickness(10, 0, 10, 0),
                    CornerRadius = new CornerRadius(6),
                    BorderThickness = new Thickness(0),
                };
                b.Click += (_, _) =>
                {
                    Show(index);
                    picked(index);
                };
                buttons.Add(b);
                row.Children.Add(b);
            }
            Show(chosen);
            return new Border
            {
                Height = 32,
                Padding = new Thickness(2),
                CornerRadius = new CornerRadius(8),
                Background = B("paper"),
                BorderBrush = B("edge"),
                BorderThickness = new Thickness(1),
                Child = row,
            };
        }

        /// <summary>Toggle 36 × 20: on, an accent track with the onaccent knob right; off, paper with an edge outline and a dim knob left.</summary>
        public static Grid Toggle(bool on)
        {
            var g = new Grid { Width = 36, Height = 20 };
            g.Children.Add(new Border
            {
                CornerRadius = new CornerRadius(10),
                Background = B(on ? "accent" : "paper"),
                BorderBrush = B("edge"),
                BorderThickness = new Thickness(on ? 0 : 1),
            });
            g.Children.Add(new Microsoft.UI.Xaml.Shapes.Ellipse
            {
                Width = 14,
                Height = 14,
                Fill = B(on ? "onaccent" : "dim"),
                HorizontalAlignment = on ? HorizontalAlignment.Right : HorizontalAlignment.Left,
                Margin = new Thickness(3, 0, 3, 0),
            });
            return g;
        }

        /// <summary>
        /// A chip the user turns on and off (Vellum Overview, ov-show): 32 high, 14 px padding, fully rounded. On: the
        /// selection fill, a line outline, text colour; off: an edge outline, dim text.
        /// </summary>
        public static Button Chip(string label, bool on, Action<bool> changed)
        {
            var b = new Button
            {
                Height = 32,
                Padding = new Thickness(14, 0, 14, 0),
                CornerRadius = new CornerRadius(16),
                BorderThickness = new Thickness(1),
            };
            void Draw()
            {
                b.Content = Text(label, 13, on ? "text" : "dim");
                Paint(b, on ? "selection" : null, on ? "line" : "edge");
                Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(b, $"{label}: {(on ? "on" : "off")}");
            }
            b.Click += (_, _) =>
            {
                on = !on;
                Draw();
                changed(on);
            };
            Draw();
            return b;
        }

        /// <summary>A toggle the user flips: Toggle's look, redrawn on each click, with <paramref name="changed"/> told.</summary>
        public static Grid Switch(bool on, Action<bool> changed)
        {
            var host = new Grid { Width = 36, Height = 20, Background = new SolidColorBrush(Colors.Transparent) };
            void Draw()
            {
                host.Children.Clear();
                host.Children.Add(Toggle(on));
                Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(host, on ? "On" : "Off");
            }
            host.Tapped += (_, _) =>
            {
                on = !on;
                Draw();
                changed(on);
            };
            Draw();
            return host;
        }

        /// <summary>
        /// Vellum settings_card rows: 56 high from y 48 (under a title) or 0, a divider on top from x 20 (not on the
        /// first row without a title), icon 18 at 20, label 14 at 52 (20 without an icon), control 20 from the right.
        /// </summary>
        public static Grid SettingRow(int index, bool titled, string label, string? icon, FrameworkElement control)
        {
            var row = new Grid { Height = 56, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, (titled ? 48 : 0) + index * 56, 0, 0) };
            if (index > 0 || titled)
                row.Children.Add(Divider(new Thickness(20, 0, 0, 0)));
            double x = 20;
            if (icon is not null)
            {
                var ic = Lucide.Icon(icon, 18, "dim");
                ic.HorizontalAlignment = HorizontalAlignment.Left;
                ic.Margin = new Thickness(20, 0, 0, 0);
                row.Children.Add(ic);
                x = 52;
            }
            var t = Text(label, 14);
            t.Margin = new Thickness(x, 0, 0, 0);
            row.Children.Add(t);
            control.HorizontalAlignment = HorizontalAlignment.Right;
            control.VerticalAlignment = VerticalAlignment.Center;
            control.Margin = new Thickness(0, 0, 20, 0);
            row.Children.Add(control);
            return row;
        }

        /// <summary>A 1 px divider line.</summary>
        public static Border Divider(Thickness margin) => new()
        {
            Height = 1,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = margin,
            Background = B("divider"),
            IsHitTestVisible = false,
        };

        /// <summary>
        /// Background and border of a button in every state, so the theme's colours hold on hover and press
        /// (a transparent button shows the selection colour on hover). null: transparent.
        /// </summary>
        public static void Paint(Button b, string? fill, string? stroke)
        {
            Brush bg = fill is null ? new SolidColorBrush(Colors.Transparent) : B(fill);
            Brush hover = fill is null ? B("selection") : bg;
            Brush bd = stroke is null ? new SolidColorBrush(Colors.Transparent) : B(stroke);
            b.Background = bg;
            b.BorderBrush = bd;
            b.Resources["ButtonBackground"] = bg;
            b.Resources["ButtonBackgroundPointerOver"] = hover;
            b.Resources["ButtonBackgroundPressed"] = hover;
            b.Resources["ButtonBorderBrush"] = bd;
            b.Resources["ButtonBorderBrushPointerOver"] = bd;
            b.Resources["ButtonBorderBrushPressed"] = bd;
        }
    }
}
