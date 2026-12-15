using CuttingBoard.Agent;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;

namespace AmtPtpControlPanel.WinUI3.Pages
{
    /// <summary>
    /// The Zones page's profiles as tabs (Vellum Zones, option A1), right-aligned in the header: Default, a line, the other
    /// profiles (normal ones, then the apps'), + New. Default and + New are fixed; the ones between scroll sideways (wheel or
    /// two fingers, faded where there is more), and only when there are too many to fit. The tab edited has the accent's line under it, the profile running now a green dot on
    /// its icon: neither changes a tab's width, so nothing moves (user 2026-12-15).
    /// </summary>
    internal sealed class ProfileTabs : StackPanel
    {
        private static double s_at;   // how far the tabs are scrolled, kept as the page is built again

        private readonly Button _default;
        private readonly Strip _others = new();
        private double _room;
        private readonly Rectangle _line = new() { Width = 1, Height = 16, Fill = Ui.B("divider"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 6, 0) };
        private readonly Button _new;
        private readonly List<(string Name, Ellipse Dot)> _dots = new();

        public ProfileTabs(string shown, Action<string> open, Action<Button> makeNew)
        {
            Orientation = Orientation.Horizontal;
            Height = 32;
            var all = Settings.Profiles;
            _default = Tab("", "Default", "layout-grid", shown, true, open);
            foreach (var p in all.OrderBy(p => p.Normal ? 0 : 1))
                _others.Add(Tab(p.Name, p.Name, p.Normal ? "layout-grid" : p.Game ? "gamepad-2" : "app-window", shown, p.On, open), shown == p.Name);
            _line.Visibility = _others.Visibility = all.Count > 0 ? Visibility.Visible : Visibility.Collapsed;

            var plus = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, VerticalAlignment = VerticalAlignment.Center };
            plus.Children.Add(Lucide.Icon("plus", 16, "dim"));
            plus.Children.Add(Ui.Text("New", 13, "dim"));
            _new = Plain(plus, "New profile");
            makeNew(_new);

            Children.Add(_default);
            Children.Add(_line);
            Children.Add(_others);
            Children.Add(_new);
            _others.Start(s_at, at => s_at = at);
            Loaded += (_, _) => Fit(_room);   // the tabs' widths are known only now
        }

        /// <summary>The header has this much room: Default and + New take theirs, the others scroll in the rest if they must.</summary>
        public void Fit(double room)
        {
            static double Wide(UIElement e)
            {
                e.Measure(new global::Windows.Foundation.Size(double.PositiveInfinity, double.PositiveInfinity));
                return e.DesiredSize.Width;
            }
            _room = room;
            if (room > 0)
                _others.Fit(Math.Max(80, room - Wide(_default) - Wide(_new) - 13));   // 13: the line
        }

        /// <summary>The profile that runs now ("" Default, null none).</summary>
        public void Running(string? name)
        {
            foreach (var (n, dot) in _dots)
                dot.Visibility = n == name ? Visibility.Visible : Visibility.Collapsed;
        }

        private Button Tab(string key, string name, string icon, string shown, bool on, Action<string> open)
        {
            bool sel = key == shown;
            string color = sel ? "text" : "dim";
            var dot = new Ellipse
            {
                Width = 9, Height = 9, Fill = Ui.B("good"), Stroke = Ui.B("paper"), StrokeThickness = 1.5, Visibility = Visibility.Collapsed,
                HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, -3, -4, 0),
            };
            _dots.Add((key, dot));
            var ic = new Grid { Width = 16, Height = 16, VerticalAlignment = VerticalAlignment.Center };
            ic.Children.Add(Lucide.Icon(icon, 16, color));
            ic.Children.Add(dot);
            var text = Ui.Text(name, 13, color);
            text.MaxWidth = 130;
            text.TextTrimming = TextTrimming.CharacterEllipsis;
            text.VerticalAlignment = VerticalAlignment.Center;
            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Center, Opacity = on || sel ? 1 : 0.55 };
            row.Children.Add(ic);
            row.Children.Add(text);
            var content = new Grid { Height = 32 };
            content.Children.Add(row);
            if (sel)
                content.Children.Add(new Rectangle { Height = 2, RadiusX = 1, RadiusY = 1, Fill = Ui.B("accent"), VerticalAlignment = VerticalAlignment.Bottom });
            var b = Plain(content, on ? name : name + ", off");
            b.Click += (_, _) =>
            {
                if (!sel)
                    open(key);
            };
            return b;
        }

        private static Button Plain(UIElement content, string name)
        {
            var b = new Button
            {
                Content = content, Height = 32, MinWidth = 0, Padding = new Thickness(10, 0, 10, 0), CornerRadius = new CornerRadius(6),
                BorderThickness = new Thickness(0), VerticalContentAlignment = VerticalAlignment.Center,
            };
            Ui.Paint(b, null, null);
            ToolTipService.SetToolTip(b, name);
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(b, name);
            return b;
        }

        /// <summary>Tabs in a row that scrolls sideways when they don't fit, with no bar: its ends fade where there is more.</summary>
        private sealed class Strip : Grid
        {
            private readonly StackPanel _row = new() { Orientation = Orientation.Horizontal };
            private readonly ScrollViewer _view = new()
            {
                HorizontalScrollMode = ScrollMode.Enabled, HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden,
                VerticalScrollMode = ScrollMode.Disabled, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
            };
            private readonly Border _left = Fade(true), _right = Fade(false);
            private FrameworkElement? _shown;

            public Strip()
            {
                _view.Content = _row;
                Children.Add(_view);
                Children.Add(_left);
                Children.Add(_right);
            }

            /// <summary>Fits: as wide as its tabs and nothing scrolls, not even a nudge; doesn't: this wide, and it does.</summary>
            public void Fit(double room)
            {
                _row.Measure(new global::Windows.Foundation.Size(double.PositiveInfinity, double.PositiveInfinity));
                bool fits = _row.DesiredSize.Width <= room;
                MaxWidth = fits ? double.PositiveInfinity : room;
                _view.HorizontalScrollMode = fits ? ScrollMode.Disabled : ScrollMode.Enabled;
                _view.HorizontalScrollBarVisibility = fits ? ScrollBarVisibility.Disabled : ScrollBarVisibility.Hidden;
            }

            public void Add(Button tab, bool shown)
            {
                _row.Children.Add(tab);
                if (shown)
                    _shown = tab;
            }

            /// <summary>Scrolled as it was, then just far enough to see the picked tab; <paramref name="moved"/> hears where it is.</summary>
            public void Start(double at, Action<double>? moved)
            {
                bool placed = false;
                void Place()
                {
                    if (_view.ViewportWidth <= 0)
                        return;
                    double to = placed ? _view.HorizontalOffset : at;
                    if (_shown is not null && !placed)
                    {
                        double x = _shown.TransformToVisual(_row).TransformPoint(default).X;
                        to = Math.Max(Math.Min(to, x - 24), x + _shown.ActualWidth + 24 - _view.ViewportWidth);
                    }
                    to = Math.Clamp(to, 0, _view.ScrollableWidth);
                    // asked while the strip is still being laid out it is refused (false): once more on the next layout
                    if (Math.Abs(to - _view.HorizontalOffset) < 1 || _view.ChangeView(to, null, null, disableAnimation: true))
                        placed = true;
                    Ends();
                }
                _view.SizeChanged += (_, _) => DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, Place);
                _view.LayoutUpdated += (_, _) =>
                {
                    if (!placed && _view.ScrollableWidth > 0)
                        Place();
                };
                _view.ViewChanged += (_, _) =>
                {
                    Ends();
                    if (placed)
                        moved?.Invoke(_view.HorizontalOffset);
                };
                // a plain wheel (and two fingers up or down) scrolls it sideways too
                _view.AddHandler(PointerWheelChangedEvent, new PointerEventHandler((_, e) =>
                {
                    var p = e.GetCurrentPoint(_view).Properties;
                    if (p.IsHorizontalMouseWheel || _view.ScrollableWidth <= 0)
                        return;
                    _view.ChangeView(_view.HorizontalOffset - p.MouseWheelDelta, null, null);
                    e.Handled = true;
                }), handledEventsToo: true);
            }

            private void Ends()
            {
                _left.Visibility = _view.HorizontalOffset > 1 ? Visibility.Visible : Visibility.Collapsed;
                _right.Visibility = _view.HorizontalOffset < _view.ScrollableWidth - 1 ? Visibility.Visible : Visibility.Collapsed;
            }

            private static Border Fade(bool left)
            {
                var paper = ((SolidColorBrush)Ui.B("paper")).Color;
                var clear = global::Windows.UI.Color.FromArgb(0, paper.R, paper.G, paper.B);
                var g = new LinearGradientBrush { StartPoint = new(0, 0), EndPoint = new(1, 0) };
                g.GradientStops.Add(new GradientStop { Color = left ? paper : clear, Offset = 0 });
                g.GradientStops.Add(new GradientStop { Color = left ? clear : paper, Offset = 1 });
                return new Border
                {
                    Width = 28, Background = g, IsHitTestVisible = false, Visibility = Visibility.Collapsed,
                    HorizontalAlignment = left ? HorizontalAlignment.Left : HorizontalAlignment.Right,
                };
            }
        }
    }
}
