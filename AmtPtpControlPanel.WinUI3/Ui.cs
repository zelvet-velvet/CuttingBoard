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
        public static Button Button(string label, bool primary = false, string? icon = null, double width = double.NaN)
        {
            string fg = primary ? "onaccent" : "text";
            object content = Text(label, 13, fg, semibold: primary);
            if (icon is not null)
            {
                var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
                // play's triangle sits right of its box's middle (4 px clear on its left, under 3 on its right): the
                // icon and word together are moved back so their ink is centred (measured 3 px off, 2026-12-13)
                if (icon == "play")
                    row.RenderTransform = new Microsoft.UI.Xaml.Media.TranslateTransform { X = -2 };
                row.Children.Add(Lucide.Icon(icon, 16, fg));
                row.Children.Add((UIElement)content);
                content = row;
            }
            var b = new Button
            {
                Content = content,
                Width = width,
                Height = 32,
                Padding = new Thickness(12, 0, 12, 0),
                CornerRadius = new CornerRadius(8),
                BorderThickness = new Thickness(primary ? 0 : 1),
            };
            Paint(b, primary ? "accent" : "paper", primary ? "accent" : "edge");
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(b, label);
            return b;
        }

        /// <summary>
        /// Segmented control: a <see cref="SwitchBar"/> of words, 32 high, 13 px, every segment as wide as the longest word
        /// (measured semibold) plus 14 a side, the word centred, so the ring keeps its size as the choice moves (2026-12-11).
        /// </summary>
        public static SwitchBar Segmented(string[] options, int chosen, Action<int> picked, double width = double.NaN)
        {
            var parts = new List<Pressable>();
            SwitchBar bar = null!;
            double segW = 0;
            foreach (var o in options)
            {
                var probe = Text(o, 13, semibold: true);
                probe.Measure(new Windows.Foundation.Size(double.PositiveInfinity, double.PositiveInfinity));
                segW = Math.Max(segW, probe.DesiredSize.Width);
            }
            segW = Math.Ceiling(segW) + 28;
            if (!double.IsNaN(width))   // as wide as asked, the segments sharing it
                segW = Math.Max(segW - 8, Math.Floor(width / options.Length));   // a narrow one: 10 a side
            void Show(int c)
            {
                for (int i = 0; i < parts.Count; i++)
                {
                    bool on = i == c;
                    var t = Text(options[i], 13, on ? "text" : "dim", semibold: on);
                    t.HorizontalAlignment = HorizontalAlignment.Center;
                    t.VerticalAlignment = VerticalAlignment.Center;
                    parts[i].Child = t;
                }
                bar.Pick(c);
            }
            for (int i = 0; i < options.Length; i++)
            {
                int index = i;
                var p = new Pressable(options[i]) { Width = segW };
                p.Pressed += () =>
                {
                    if (index == chosen)
                        return;
                    chosen = index;
                    Show(index);
                    picked(index);
                };
                parts.Add(p);
            }
            bar = new SwitchBar(parts, 32);
            Show(chosen);
            return bar;
        }

        /// <summary><paramref name="v"/> to the nearest whole screen pixel at scale <paramref name="s"/>.</summary>
        public static double Px(double v, double s) => Math.Floor(v * s + 0.5) / s;

        /// <summary>Lays <paramref name="e"/> out for its monitor's scale: once it's on screen, and when the scale changes.</summary>
        public static void AtScale(FrameworkElement e, Action<double> lay)
        {
            double at = 1;
            lay(at);
            XamlRoot? root = null;
            void Check()
            {
                double s = root?.RasterizationScale ?? at;
                if (s == at)
                    return;
                at = s;
                lay(s);
            }
            void Changed(XamlRoot r, XamlRootChangedEventArgs a) => Check();
            e.Loaded += (_, _) =>
            {
                if (root is not null)
                    root.Changed -= Changed;
                root = e.XamlRoot;
                if (root is not null)
                    root.Changed += Changed;
                Check();
            };
            e.Unloaded += (_, _) =>
            {
                if (root is not null)
                    root.Changed -= Changed;
                root = null;
            };
        }

        /// <summary>
        /// A tab bar (Vellum gs-tabs), 32 high: tabs of the same width side by side with no gap, as wide as the longest
        /// word and 12 each side, the words centred. A thin line under all of them; under the open one a 2 px accent bar
        /// as wide as its tab, its word semibold, the others dim.
        /// </summary>
        public static Grid Tabs(string[] names, int open, Action<int> picked)
        {
            double w = 0;
            foreach (string n in names)
            {
                var probe = Text(n, 14, semibold: true);
                probe.Measure(new Windows.Foundation.Size(double.PositiveInfinity, double.PositiveInfinity));
                w = Math.Max(w, probe.DesiredSize.Width);
            }
            w = Math.Ceiling(w) + 24;
            var g = new Grid { Height = 32 };
            g.Children.Add(new Border { Height = 1, Background = B("divider"), VerticalAlignment = VerticalAlignment.Bottom });
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            for (int i = 0; i < names.Length; i++)
            {
                int index = i;
                var t = Text(names[i], 14, i == open ? "text" : "dim", semibold: i == open);
                t.HorizontalAlignment = HorizontalAlignment.Center;
                t.Margin = new Thickness(0, 0, 0, 2);
                var inside = new Grid();
                inside.Children.Add(t);
                if (i == open)
                    inside.Children.Add(new Border { Height = 2, Background = B("accent"), VerticalAlignment = VerticalAlignment.Bottom });
                var p = new Pressable(names[i]) { Width = w, Height = 32, Child = inside };
                if (i != open)
                    p.Pressed += () => picked(index);
                row.Children.Add(p);
            }
            g.Children.Add(row);
            return g;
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
            var knob = new Microsoft.UI.Xaml.Shapes.Ellipse
            {
                Fill = B(on ? "onaccent" : "dim"),
                HorizontalAlignment = on ? HorizontalAlignment.Right : HorizontalAlignment.Left,
            };
            g.Children.Add(knob);
            AtScale(g, s =>   // 14, with the same whole pixels round it on every side
            {
                g.Width = Px(36, s);
                g.Height = Px(20, s);
                knob.Width = knob.Height = Px(20, s) - 2 * Px(3, s);
                knob.Margin = new Thickness(Px(3, s), 0, Px(3, s), 0);
            });
            return g;
        }

        /// <summary>
        /// A chip the user turns on and off (Vellum Overview, ov-show): 32 high, 14 px padding, fully rounded. On: the
        /// selection fill, a line outline, text colour; off: an edge outline, dim text.
        /// </summary>
        public static Pressable Chip(string label, bool on, Action<bool> changed)
        {
            var b = new Pressable(label)
            {
                Height = 32,
                Padding = new Thickness(14, 0, 14, 0),
                CornerRadius = new CornerRadius(16),
                BorderThickness = new Thickness(1),
            };
            void Draw()
            {
                b.Child = Text(label, 13, on ? "text" : "dim");
                b.Fill = on ? "selection" : null;
                b.Hover = on ? null : "selection";
                b.BorderBrush = B(on ? "line" : "edge");
                Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(b, $"{label}: {(on ? "on" : "off")}");
            }
            b.Pressed += () =>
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
        /// first row without a title), icon 18 at 20, label 14 at 52 (20 without an icon) or, with a description, the
        /// label 10 from the top and the description (12, dim) 10 from the bottom; the control 20 from the right. The
        /// texts and the control are two columns, 12 apart, so a long text is cut short instead of running under it.
        /// </summary>
        public static Grid SettingRow(int index, bool titled, string label, string? icon, FrameworkElement control, string? desc = null)
        {
            var row = new Grid { Height = 56, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, (titled ? 48 : 0) + index * 56, 0, 0) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            if (index > 0 || titled)
            {
                var div = Divider(new Thickness(20, 0, 0, 0));
                Grid.SetColumnSpan(div, 2);
                row.Children.Add(div);
            }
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
            t.TextTrimming = TextTrimming.CharacterEllipsis;
            t.Margin = new Thickness(x, 0, 12, 0);
            row.Children.Add(t);
            if (desc is not null)
            {
                t.VerticalAlignment = VerticalAlignment.Top;
                t.Margin = new Thickness(x, 9, 12, 0);
                var d = Text(desc, 12, "dim");
                d.TextTrimming = TextTrimming.CharacterEllipsis;
                d.VerticalAlignment = VerticalAlignment.Bottom;
                d.Margin = new Thickness(x, 0, 12, 9);
                ToolTipService.SetToolTip(d, desc);
                row.Children.Add(d);
            }
            control.HorizontalAlignment = HorizontalAlignment.Right;
            control.VerticalAlignment = VerticalAlignment.Center;
            control.Margin = new Thickness(0, 0, 20, 0);
            Grid.SetColumn(control, 1);
            row.Children.Add(control);
            return row;
        }

        /// <summary>A card of setting rows (Vellum settings_card): an optional title, then the rows, 4 px under them.</summary>
        public static Border SettingsCard(string? title, params (string Label, string? Desc, string? Icon, FrameworkElement Control)[] rows)
        {
            var g = new Grid();
            if (title is not null)
                CardHead(g, title);
            for (int i = 0; i < rows.Length; i++)
                g.Children.Add(SettingRow(i, title is not null, rows[i].Label, rows[i].Icon, rows[i].Control, rows[i].Desc));
            return Card(g);
        }

        public static double SettingsCardHeight(bool titled, int rows) => (titled ? 48 : 0) + rows * 56 + 4;

        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<DependencyObject, object> s_stops = new();

        /// <summary>The Settings page's Scroll speed: how far the app's lists move for each step of the wheel or two fingers.
        /// Fast is how far they always went (user 2026-12-18: too fast for lists this short).</summary>
        public static readonly string[] ScrollSpeeds = { "Slow", "Medium", "Fast" };
        public const string ScrollSpeedDefault = "Medium";
        public static double ScrollFactor { get; private set; } = Factor(CuttingBoard.Agent.Settings.Get(CuttingBoard.Agent.Settings.AppScrollSpeed, ScrollSpeedDefault));

        public static void SetScrollSpeed(string speed)
        {
            CuttingBoard.Agent.Settings.Set(CuttingBoard.Agent.Settings.AppScrollSpeed, speed);
            ScrollFactor = Factor(speed);
        }

        private static double Factor(string speed) => speed switch { "Slow" => 0.35, "Fast" => 1.0, _ => 0.6 };

        /// <summary>
        /// Scrolls to the ends and no further: left to itself a ScrollViewer lets two fingers pull its content past them and
        /// springs back (user 2026-12-16: everything that scrolls stops dead, as the Zones tabs). Its own finger scrolling is
        /// off, the wheel and two fingers are followed here; the bar and ChangeView work as before. One that only scrolls
        /// sideways takes an upright wheel too. Call it once the content is set.
        /// </summary>
        public static ScrollViewer StopAtEnds(ScrollViewer v)
        {
            if (v.Content is not UIElement content || !s_stops.TryAdd(v, v))
                return v;
            bool sideways = v.VerticalScrollBarVisibility == ScrollBarVisibility.Disabled;
            v.HorizontalScrollMode = v.VerticalScrollMode = ScrollMode.Disabled;
            if (content is Panel { Background: null } p)
                p.Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent);   // heard between the rows too
            double to = 0;
            long last = 0;
            // on the content, so it comes before the ScrollViewer's own answer to a wheel
            content.PointerWheelChanged += (_, e) =>
            {
                var w = e.GetCurrentPoint(v).Properties;
                double end = sideways ? v.ScrollableWidth : v.ScrollableHeight;
                if (end <= 0 || (w.IsHorizontalMouseWheel && !sideways))
                    return;
                // the offset lags a frame behind ChangeView: steps that follow each other add up from where the last one goes
                long now = Environment.TickCount64;
                if (now - last > 250)
                    to = sideways ? v.HorizontalOffset : v.VerticalOffset;
                last = now;
                to = Math.Clamp(to + (w.IsHorizontalMouseWheel ? w.MouseWheelDelta : -w.MouseWheelDelta) * ScrollFactor, 0, end);
                // a wheel's whole notch glides; two fingers come in small steps and are followed as they are
                v.ChangeView(sideways ? to : null, sideways ? null : to, null, disableAnimation: Math.Abs(w.MouseWheelDelta) < 120);
                e.Handled = true;
            };
            void Bars()
            {
                foreach (var bar in Inside<Microsoft.UI.Xaml.Controls.Primitives.ScrollBar>(v))
                    if (s_stops.TryAdd(bar, bar))
                    {
                        FullLength(bar);
                        bar.SizeChanged += (_, _) => FullLength(bar);   // one not needed yet has no parts until it shows
                    }
            }
            v.Loaded += (_, _) => Bars();
            Bars();
            return v;
        }

        /// <summary>A scroll bar from edge to edge of what it scrolls (user 2026-12-16): its arrow buttons, hidden until it is
        /// pointed at, kept their room at both ends.</summary>
        private static void FullLength(Microsoft.UI.Xaml.Controls.Primitives.ScrollBar bar)
        {
            // 1 around the bar, and 3 clear around the line drawn in it, thin or pointed at. Upright those 3 stay: the lists are
            // in round-cornered boxes, where the line would touch the corner
            bar.Margin = bar.Orientation == Orientation.Horizontal ? new Thickness(-4, 0, -4, 0) : new Thickness(0, -1, 0, -1);
            foreach (var b in Inside<Microsoft.UI.Xaml.Controls.Primitives.RepeatButton>(bar))
                if (b.Name.Contains("Small"))
                {
                    (b.MinWidth, b.MinHeight, b.Margin, b.Padding) = (0, 0, new Thickness(0), new Thickness(0));
                    if (b.Name.StartsWith("Horizontal"))
                        b.Width = 0;
                    else
                        b.Height = 0;
                }
        }

        private static IEnumerable<T> Inside<T>(DependencyObject d) where T : DependencyObject
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(d); i++)
            {
                DependencyObject c = VisualTreeHelper.GetChild(d, i);
                if (c is T t)
                    yield return t;
                else if (c is not ContentPresenter)   // the bars are the template's, not the content's
                    foreach (T x in Inside<T>(c))
                        yield return x;
            }
        }

        /// <summary>The same for a menu too long for the screen, once it is open.</summary>
        public static void StopAtEnds(MenuFlyout menu) => menu.Opened += (_, _) =>
        {
            DependencyObject? d = menu.Items.Count > 0 ? menu.Items[0] : null;
            while (d is not null and not ScrollViewer)
                d = VisualTreeHelper.GetParent(d);
            if (d is ScrollViewer v)
                StopAtEnds(v);
        };

        /// <summary>
        /// A dropdown (Vellum dropdown): paper with an edge outline, 32 high, 8 px corners, the value 13 at 12 in and a
        /// chevron 16 at the right; a click lists the choices.
        /// </summary>
        public static Button Dropdown(string value, double width, string[] choices, Action<string>? picked = null)
        {
            var text = Text(value, 13);
            text.TextTrimming = TextTrimming.CharacterEllipsis;
            var content = new Grid();
            content.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            content.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            content.Children.Add(text);
            var chev = Lucide.Icon("chevron-down", 16, "dim");
            chev.Margin = new Thickness(8, 0, 0, 0);
            Grid.SetColumn(chev, 1);
            content.Children.Add(chev);
            var b = new Button
            {
                Content = content,
                Width = width,
                Height = 32,
                Padding = new Thickness(12, 0, 12, 0),
                CornerRadius = new CornerRadius(8),
                BorderThickness = new Thickness(1),
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
            };
            Paint(b, "paper", "edge");
            var menu = new MenuFlyout { Placement = Microsoft.UI.Xaml.Controls.Primitives.FlyoutPlacementMode.BottomEdgeAlignedLeft };
            foreach (string c in choices)
            {
                var item = new MenuFlyoutItem { Text = c };
                if (!double.IsNaN(width))
                    item.MinWidth = width - 8;
                item.Click += (_, _) =>
                {
                    text.Text = c;
                    picked?.Invoke(c);
                };
                menu.Items.Add(item);
            }
            StopAtEnds(menu);
            b.Flyout = menu;
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(b, value);
            return b;
        }

        /// <summary>
        /// A text field (Vellum textbox): the dropdown's box without the chevron. Focused: a 1 px accent outline.
        /// The selection is the quiet selection grey, so selected text stays readable (the accent can be as light as
        /// the text). No hidden 64 minimum width: it is as wide as asked.
        /// </summary>
        public static TextBox TextField(string value, double width)
        {
            var t = new TextBox
            {
                Text = value,
                Width = width,
                MinWidth = 0,
                Height = 32,
                MinHeight = 32,
                FontSize = 13,
                FontFamily = F("CbUiFont"),
                Padding = new Thickness(12, 5, 12, 0),   // typed text level with the hint and with a dropdown's (6: 1 px low)
                CornerRadius = new CornerRadius(8),
                BorderThickness = new Thickness(1),
            };
            foreach (string state in new[] { "", "PointerOver", "Focused", "Disabled" })
            {
                t.Resources["TextControlBackground" + state] = B("paper");
                t.Resources["TextControlForeground" + state] = B("text");
                t.Resources["TextControlBorderBrush" + state] = B(state == "Focused" ? "accent" : "edge");
            }
            t.Resources["TextControlBorderThemeThicknessFocused"] = new Thickness(1);
            string mark = Themes.IsDark ? "selection" : "edge";   // selected text is white: a light theme's pale selection hid it
            t.Resources["TextControlSelectionHighlightColor"] = B(mark);
            t.Resources["TextOnAccentFillColorSelectedText"] = ((SolidColorBrush)B("text")).Color;
            t.SelectionHighlightColor = (SolidColorBrush)B(mark);
            t.PlaceholderForeground = B("dim");
            // WinUI puts the hint at the top of its room, above where typed text sits: centred like every other text; and
            // right at the cursor, which touched its first letter (user 2026-12-16): 2 clear of it
            t.Loaded += (_, _) =>
            {
                if (Part(t, "PlaceholderTextContentPresenter") is TextBlock hint)
                {
                    hint.Padding = new Thickness(t.Padding.Left + 2, 0, t.Padding.Right, 0);
                    hint.VerticalAlignment = VerticalAlignment.Center;
                }
            };
            return t;
        }

        /// <summary>A named part of a control's template; null when it isn't there.</summary>
        public static FrameworkElement? Part(DependencyObject of, string name)
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(of); i++)
            {
                DependencyObject c = VisualTreeHelper.GetChild(of, i);
                if (c is FrameworkElement f && f.Name == name)
                    return f;
                if (Part(c, name) is { } found)
                    return found;
            }
            return null;
        }

        /// <summary>
        /// An inline number field: reads as plain text at rest (mono, <paramref name="size"/>), a soft rounded tint on
        /// hover says it can be typed in, and while typing it has a thin edge outline and a caret. 28 high, 6 corners.
        /// For a number shown among others (Fine-tune's row, Try it's Firm press); a field among outlined controls
        /// stays a TextField. Place its text with Padding and TextAlignment.
        /// </summary>
        public static TextBox InlineField(string value, double width, double size, bool semibold = false, string color = "text")
        {
            var t = TextField(value, width);
            t.Height = t.MinHeight = 28;
            t.CornerRadius = new CornerRadius(6);
            t.FontFamily = F("CbMonoFont");
            t.FontSize = size;
            if (semibold)
                t.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;
            var clear = new SolidColorBrush(Microsoft.UI.Colors.Transparent);
            t.Resources["TextControlBackground"] = clear;
            t.Resources["TextControlBackgroundPointerOver"] = B("selection");
            t.Resources["TextControlBackgroundFocused"] = B("paper");
            t.Resources["TextControlBorderBrush"] = clear;
            t.Resources["TextControlBorderBrushPointerOver"] = clear;
            t.Resources["TextControlBorderBrushFocused"] = B("edge");
            t.Resources["TextControlForeground"] = B(color);
            t.Resources["TextControlForegroundPointerOver"] = B(color);
            t.Resources["TextControlForegroundFocused"] = B("text");
            t.GotFocus += (_, _) => t.SelectAll();
            return t;
        }

        /// <summary>The colour of drawn fingers and strokes: white on the dark themes, the accent on the light ones, where
        /// the text colour made black dots (user 2026-12-18).</summary>
        public static string Finger => Themes.IsDark ? "text" : "accent";

        /// <summary>
        /// A number you can edit (design rule: every editable number looks like this, as the Click page's Fine-tune
        /// numbers): an optional dim icon, the digits in mono as plain text at rest (a soft tint on hover, an outline and a
        /// caret while typing), the unit right after them. Enter or leaving it commits: <paramref name="commit"/> gets
        /// what was typed and returns the digits to show (its own clamped value, or the old one).
        /// </summary>
        public static StackPanel NumberEdit(string digits, string unit, double fieldW, double size, Func<string, string> commit, string? icon = null, string tip = "")
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            if (icon is not null)
            {
                var ic = Lucide.Icon(icon, size, "dim");
                ic.VerticalAlignment = VerticalAlignment.Center;
                ic.Margin = new Thickness(0, 0, 2, 0);
                row.Children.Add(ic);
            }
            var box = InlineField(digits, fieldW, size);
            box.TextAlignment = TextAlignment.Right;
            box.VerticalAlignment = VerticalAlignment.Center;
            box.Padding = new Thickness(6, 7, 2, 0);   // the digits on the row's centre line, right against the unit
            if (tip.Length > 0)
                ToolTipService.SetToolTip(box, tip);
            string shown = digits;
            void Commit()
            {
                string next = commit(box.Text.Trim());
                shown = next;
                box.Text = next;
            }
            box.LostFocus += (_, _) => Commit();
            box.KeyDown += (_, e) =>
            {
                if (e.Key == global::Windows.System.VirtualKey.Enter)
                {
                    Commit();
                    e.Handled = true;
                }
                else if (e.Key == global::Windows.System.VirtualKey.Escape)
                {
                    box.Text = shown;
                    e.Handled = true;
                }
            };
            row.Children.Add(box);
            var u = Text(unit, size, "text", font: "CbMonoFont");
            u.VerticalAlignment = VerticalAlignment.Center;
            row.Children.Add(u);
            return row;
        }

        /// <summary>A state (Vellum status): a coloured icon 14 and a word (12, semibold) in a soft pill 28 high.</summary>
        public static Border Status(string word, string icon, string color)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, HorizontalAlignment = HorizontalAlignment.Center };
            row.Children.Add(Lucide.Icon(icon, 14, color));
            row.Children.Add(Text(word, 12, semibold: true));
            return new Border
            {
                Height = 28,
                Width = Math.Round(word.Length * 7.2 + 46),
                CornerRadius = new CornerRadius(14),
                Background = B("selection"),
                BorderBrush = B("line"),
                BorderThickness = new Thickness(1),
                Child = row,
            };
        }

        /// <summary>
        /// A number on an accent circle (Vellum zone badge): 11 bold, 20 wide. The circle is a shape, not a Border's rounded
        /// corners, which WinUI draws with a rough edge at this size (user 2026-12-15).
        /// </summary>
        public static FrameworkElement Badge(string n)
        {
            var g = new Grid { Width = 20, Height = 20, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center };
            g.Children.Add(new Microsoft.UI.Xaml.Shapes.Rectangle { RadiusX = 10, RadiusY = 10, Fill = B("accent") });
            g.Children.Add(Digits(n, 11, "onaccent", 20));
            return g;
        }

        /// <summary>
        /// Digits for the middle of a circle <paramref name="box"/> wide (the element is as big as the circle): the digits' own
        /// outline, its ink centred exactly (DigitShape). As text, they sat up to a pixel off (user 2026-12-15 and 18).
        /// </summary>
        public static FrameworkElement Digits(string n, double size, string color, double box)
        {
            if (DigitShape.Centred(n, size, box) is { } shape)
                return new Microsoft.UI.Xaml.Shapes.Path
                {
                    Data = shape, Fill = B(color), Width = box, Height = box, IsHitTestVisible = false,
                    HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                };
            return new TextBlock   // no outline to be had: text, its box trimmed to the digits' height
            {
                Text = n, FontSize = size, FontWeight = Microsoft.UI.Text.FontWeights.Bold, Foreground = B(color), FontFamily = F("CbUiFont"),
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, TextLineBounds = TextLineBounds.Tight,
            };
        }

        /// <summary>A check drawn as a line, centred on what is seen of it (the font's sits off its middle in a circle, user 2026-12-16).</summary>
        public static Microsoft.UI.Xaml.Shapes.Polyline Check(double width, string color)
        {
            double k = width / 16;   // Lucide's check: 16 wide, 11 high
            return new Microsoft.UI.Xaml.Shapes.Polyline
            {
                Points = { new(0, 6 * k), new(5 * k, 11 * k), new(16 * k, 0) }, Width = width, Height = 11 * k, Stroke = B(color), StrokeThickness = 1.75,
                StrokeLineJoin = PenLineJoin.Round, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false,
            };
        }

        /// <summary>A square icon button 32 × 32, 8 px corners, transparent until hovered.</summary>
        public static Button IconButton(string icon, string name)
        {
            var b = new Button
            {
                Content = Lucide.Icon(icon, 16, "dim"),
                Width = 32,
                Height = 32,
                Padding = new Thickness(0),
                CornerRadius = new CornerRadius(8),
                BorderThickness = new Thickness(0),
            };
            Paint(b, null, null);
            ToolTipService.SetToolTip(b, name);
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(b, name);
            return b;
        }

        /// <summary>Vellum value_row: icon 16 at 0, label 13 dim at 28, the value 13 on the right; 28 high.</summary>
        public static Grid ValueRow(string? icon, string label, string value, double top, bool mono = false)
        {
            var g = new Grid { Height = 28, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(20, top, 20, 0) };
            double x = 0;
            if (icon is not null)
            {
                var ic = Lucide.Icon(icon, 16, "dim");
                ic.HorizontalAlignment = HorizontalAlignment.Left;
                g.Children.Add(ic);
                x = 28;
            }
            var l = Text(label, 13, "dim");
            l.Margin = new Thickness(x, 0, 0, 0);
            g.Children.Add(l);
            var v = Text(value, 13, font: mono ? "CbMonoFont" : "CbUiFont");
            v.HorizontalAlignment = HorizontalAlignment.Right;
            g.Children.Add(v);
            return g;
        }

        /// <summary>Places <paramref name="e"/> in a grid cell.</summary>
        public static T At<T>(T e, int row = 0, int column = 0, int columnSpan = 1) where T : FrameworkElement
        {
            Grid.SetRow(e, row);
            Grid.SetColumn(e, column);
            if (columnSpan > 1)
                Grid.SetColumnSpan(e, columnSpan);
            return e;
        }

        /// <summary>A grid of fixed rows (a number) and star rows (null), as the Vellum pages stack their cards.</summary>
        public static Grid Rows(params double?[] heights)
        {
            var g = new Grid();
            foreach (double? h in heights)
                g.RowDefinitions.Add(new RowDefinition { Height = h is double v ? new GridLength(v) : new GridLength(1, GridUnitType.Star) });
            return g;
        }

        /// <summary>A grid of fixed columns (a number) and star columns (null).</summary>
        public static Grid Columns(params double?[] widths)
        {
            var g = new Grid();
            foreach (double? w in widths)
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = w is double v ? new GridLength(v) : new GridLength(1, GridUnitType.Star) });
            return g;
        }

        /// <summary>Something still loading (an app's icon, its name): a soft grey shape that pulses in its place (user
        /// 2026-12-16: empty until it came). Still when Windows' animation effects are off.</summary>
        public static Border Skeleton(double width, double height, double radius)
        {
            var b = new Border
            {
                Width = width, Height = height, CornerRadius = new CornerRadius(radius), Background = B("divider"), Opacity = 0.7,
                HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false,
            };
            if (!new global::Windows.UI.ViewManagement.UISettings().AnimationsEnabled)
                return b;
            var pulse = new Microsoft.UI.Xaml.Media.Animation.DoubleAnimation
            {
                From = 0.35, To = 1, Duration = new Duration(TimeSpan.FromMilliseconds(700)), AutoReverse = true,
                RepeatBehavior = Microsoft.UI.Xaml.Media.Animation.RepeatBehavior.Forever,
                EasingFunction = new Microsoft.UI.Xaml.Media.Animation.SineEase { EasingMode = Microsoft.UI.Xaml.Media.Animation.EasingMode.EaseInOut },
            };
            Microsoft.UI.Xaml.Media.Animation.Storyboard.SetTarget(pulse, b);
            Microsoft.UI.Xaml.Media.Animation.Storyboard.SetTargetProperty(pulse, "Opacity");
            var run = new Microsoft.UI.Xaml.Media.Animation.Storyboard();
            run.Children.Add(pulse);
            b.Loaded += (_, _) => run.Begin();
            b.Unloaded += (_, _) => run.Stop();
            return b;
        }

        /// <summary>A row still loading: an icon and a name's worth of grey, <paramref name="i"/> for uneven names.</summary>
        public static Grid SkeletonRow(int i, double left, double icon, double words)
        {
            var g = new Grid { IsHitTestVisible = false };
            var a = Skeleton(icon, icon, 5);
            a.Margin = new Thickness(left, 0, 0, 0);
            var t = Skeleton(new[] { 96, 132, 74, 112, 88 }[i % 5], 10, 5);
            t.Margin = new Thickness(words, 0, 0, 0);
            g.Children.Add(a);
            g.Children.Add(t);
            return g;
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

    /// <summary>
    /// A bar with a few set stops, 170 wide as a dropdown: the track with a dot for each, evenly apart whatever they stand
    /// for, filled in accent to the thumb, the chosen one's name at its right. Drag or click, or the arrow keys; it is told
    /// when let go.
    /// </summary>
    internal sealed class StopBar : Grid
    {
        private const double Wide = 122, Edge = 8, Middle = 16;   // the thumb's half, kept clear at both ends
        private readonly Canvas _c = new() { Width = Wide, Height = 32, HorizontalAlignment = HorizontalAlignment.Left, Background = new SolidColorBrush(Colors.Transparent) };
        private readonly Border _fill = new() { Height = 4, CornerRadius = new CornerRadius(2), Background = Ui.B("accent") };
        private readonly Microsoft.UI.Xaml.Shapes.Ellipse _thumb = new() { Width = 16, Height = 16, StrokeThickness = 2, Fill = Ui.B("accent"), Stroke = Ui.B("tile") };
        private readonly List<Microsoft.UI.Xaml.Shapes.Ellipse> _dots = new();
        private readonly TextBlock _name = Ui.Text("", 13);
        private readonly string[] _names;
        private readonly Action<int> _picked;
        private int _at, _told;
        private bool _drag;

        public StopBar(string name, string[] names, int at, Action<int> picked)
        {
            (_names, _picked) = (names, picked);
            _at = _told = Math.Clamp(at, 0, names.Length - 1);
            (Width, Height, VerticalAlignment) = (170, 32, VerticalAlignment.Center);
            IsTabStop = true;
            UseSystemFocusVisuals = true;
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(this, name);
            Put(new Border { Width = Wide - 2 * Edge, Height = 4, CornerRadius = new CornerRadius(2), Background = Ui.B("edge") }, Edge, Middle - 2);
            Put(_fill, Edge, Middle - 2);
            for (int i = 0; i < names.Length; i++)
            {
                var dot = new Microsoft.UI.Xaml.Shapes.Ellipse { Width = 6, Height = 6 };
                _dots.Add(dot);
                Put(dot, X(i) - 3, Middle - 3);
            }
            Put(_thumb, 0, Middle - 8);
            Children.Add(_c);
            _name.HorizontalAlignment = HorizontalAlignment.Right;
            Children.Add(_name);
            _c.PointerPressed += (_, e) =>
            {
                _drag = _c.CapturePointer(e.Pointer);
                Pick(e);
            };
            _c.PointerMoved += (_, e) =>
            {
                if (_drag)
                    Pick(e);
            };
            _c.PointerReleased += (_, e) => _c.ReleasePointerCapture(e.Pointer);
            _c.PointerCaptureLost += (_, _) =>
            {
                _drag = false;
                Tell();
            };
            KeyDown += (_, e) =>
            {
                int to = e.Key switch
                {
                    global::Windows.System.VirtualKey.Left or global::Windows.System.VirtualKey.Down => _at - 1,
                    global::Windows.System.VirtualKey.Right or global::Windows.System.VirtualKey.Up => _at + 1,
                    _ => -2,
                };
                if (to == -2)
                    return;
                e.Handled = true;
                Show(to);
                Tell();
            };
            Show(_at);
        }

        private double X(int i) => Edge + Math.Round((Wide - 2 * Edge) * i / (_names.Length - 1));

        private void Put(FrameworkElement e, double x, double y)
        {
            Canvas.SetLeft(e, x);
            Canvas.SetTop(e, y);
            _c.Children.Add(e);
        }

        private void Pick(Microsoft.UI.Xaml.Input.PointerRoutedEventArgs e) =>
            Show((int)Math.Round((e.GetCurrentPoint(_c).Position.X - Edge) / (Wide - 2 * Edge) * (_names.Length - 1)));

        private void Show(int at)
        {
            _at = Math.Clamp(at, 0, _names.Length - 1);
            _fill.Width = X(_at) - Edge;
            Canvas.SetLeft(_thumb, X(_at) - 8);
            for (int i = 0; i < _dots.Count; i++)
                _dots[i].Fill = Ui.B(i <= _at ? "accent" : "edge");
            _name.Text = _names[_at];
            _name.Foreground = Ui.B(_at == 0 ? "dim" : "text");
        }

        private void Tell()
        {
            if (_at == _told)
                return;
            _told = _at;
            _picked(_at);
        }
    }

    /// <summary>
    /// A box that acts on the press itself (not the release) and repaints at once: the parts of a segmented control, a
    /// chip, the tray icon styles. Fill and Hover are theme tokens (null: transparent / no hover colour). Space and Enter
    /// press it from the keyboard.
    /// </summary>
    internal sealed class Pressable : Grid
    {
        /// <summary>What it shows (one element).</summary>
        public UIElement Child
        {
            set
            {
                Children.Clear();
                Children.Add(value);
            }
        }

        private string? _fill, _hover;
        private bool _over;

        public event Action? Pressed;

        public Pressable(string name)
        {
            IsTabStop = true;
            UseSystemFocusVisuals = true;
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(this, name);
            Background = new SolidColorBrush(Colors.Transparent);
            PointerEntered += (_, _) => { _over = true; Paint(); };
            PointerExited += (_, _) => { _over = false; Paint(); };
            PointerPressed += (_, e) =>
            {
                if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
                {
                    e.Handled = true;
                    Pressed?.Invoke();
                }
            };
            KeyDown += (_, e) =>
            {
                if (e.Key is global::Windows.System.VirtualKey.Space or global::Windows.System.VirtualKey.Enter)
                {
                    e.Handled = true;
                    Pressed?.Invoke();
                }
            };
        }

        public string? Fill { set { _fill = value; Paint(); } }
        public string? Hover { set { _hover = value; Paint(); } }

        private void Paint()
        {
            string? token = _over && _hover is not null ? _hover : _fill;
            Background = token is null ? new SolidColorBrush(Colors.Transparent) : Ui.B(token);
        }
    }

    /// <summary>
    /// Every switch bar (Vellum Switch bars C, user 2026-12-18): its parts side by side in a thin outline, 8 px corners, a
    /// short divider between two that aren't picked. The pick is on the selection colour with a 2 px accent ring as high as
    /// the bar, over the outline: there is no gap between them to come out uneven at 125 %. Every size is a whole number of
    /// screen pixels. Only the pick has a ring: a see-through one on every part gave Corners many more frames to draw, the
    /// likely cause of a crash as the Settings page opened.
    /// </summary>
    internal sealed class SwitchBar : Grid
    {
        private readonly IReadOnlyList<Pressable> _parts;
        private readonly double[] _widths;
        private readonly CornerRadius[] _corners;
        private readonly Border[] _dividers;
        private readonly Border _ring = new()
        {
            CornerRadius = new CornerRadius(8), BorderBrush = Ui.B("accent"), HorizontalAlignment = HorizontalAlignment.Left, IsHitTestVisible = false,
        };
        private readonly StackPanel _row = new() { Orientation = Orientation.Horizontal };
        private FrameworkElement? _seam;
        private double _seamWidth;
        private int _pick = -1;

        public SwitchBar(IReadOnlyList<Pressable> parts, double height)
        {
            _parts = parts;
            _widths = parts.Select(p => p.Width).ToArray();
            // Each part (its fill, and the ring on it) takes the bar's own corners: round at the bar's two ends, square
            // between parts. A ring round on all four corners left the bar's straight frame showing past its inner
            // corners (2026-12-21).
            _corners = parts.Select((_, k) => new CornerRadius(
                k == 0 ? 8 : 0, k == parts.Count - 1 ? 8 : 0, k == parts.Count - 1 ? 8 : 0, k == 0 ? 8 : 0)).ToArray();
            for (int k = 0; k < parts.Count; k++)
            {
                parts[k].CornerRadius = _corners[k];
                _row.Children.Add(parts[k]);
            }
            Children.Add(_row);
            Children.Add(new Border { CornerRadius = new CornerRadius(8), BorderBrush = Ui.B("edge"), BorderThickness = new Thickness(1), IsHitTestVisible = false });
            _dividers = parts.Skip(1).Select(_ => new Border
            {
                Width = 1, Height = height / 2, Background = Ui.B("divider"), IsHitTestVisible = false,
                HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center,
            }).ToArray();
            foreach (Border d in _dividers)
                Children.Add(d);
            Children.Add(_ring);
            Ui.AtScale(this, s =>
            {
                Height = Ui.Px(height, s);
                for (int i = 0; i < parts.Count; i++)
                    parts[i].Width = Ui.Px(_widths[i], s);
                if (_seam is not null)
                    _seam.Width = Ui.Px(_seamWidth, s);
                Width = parts.Sum(p => p.Width) + (_seam?.Width ?? 0);
                _ring.BorderThickness = new Thickness(Ui.Px(2, s));
                Place();
            });
        }

        /// <summary>Puts something between the first two parts (the Click page's link), in place of their divider.</summary>
        public void Seam(FrameworkElement between, double width)
        {
            (_seam, _seamWidth) = (between, width);
            between.Width = width;
            _row.Children.Insert(1, between);
            Width += width;
            Place();
        }

        /// <summary>Shows part <paramref name="i"/> as the picked one (-1: none).</summary>
        public void Pick(int i)
        {
            _pick = i;
            for (int k = 0; k < _parts.Count; k++)
            {
                _parts[k].Fill = k == i ? "selection" : null;
                _parts[k].Hover = k == i ? null : "selection";
            }
            Place();
        }

        private void Place()
        {
            double x = 0;
            for (int k = 0; k < _parts.Count; k++)
            {
                if (k == 1 && _seam is not null)
                    x += _seam.Width;
                if (k > 0)
                {
                    _dividers[k - 1].Margin = new Thickness(x, 0, 0, 0);
                    _dividers[k - 1].Visibility = k == _pick || k - 1 == _pick || (k == 1 && _seam is not null) ? Visibility.Collapsed : Visibility.Visible;
                }
                if (k == _pick)
                {
                    _ring.Margin = new Thickness(x, 0, 0, 0);
                    _ring.Width = _parts[k].Width;
                    _ring.CornerRadius = _corners[k];
                }
                x += _parts[k].Width;
            }
            _ring.Visibility = _pick >= 0 && _pick < _parts.Count ? Visibility.Visible : Visibility.Collapsed;
        }
    }
}
