using CuttingBoard.Agent;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;

namespace AmtPtpControlPanel.WinUI3.Pages
{
    /// <summary>
    /// The profile whose zones are shown, as the map's title (Vellum Zones): its icon and name, no box, so it reads as what
    /// you edit and not as one more setting; hovered or open, a tint that fits them. A click lists every
    /// profile by when it runs, with a search and New at the bottom. It was a row of tabs, which had to scroll sideways
    /// once there were many (user 2026-12-16). One place whichever is open.
    /// </summary>
    internal sealed class ProfilePicker : Button
    {
        public const double High = 24;
        private const double ListWide = 320, RowHigh = 32, RowsMost = 356;   // ten profiles and the two heads, then it scrolls

        /// <summary>A row under the list: what makes a new profile.</summary>
        public sealed record Maker(string Icon, string Text, Action Run);

        private readonly string _shown;
        private readonly Action<string> _open;
        private readonly Maker[] _makers;
        private readonly Func<string?> _now;
        private readonly Flyout _list;
        /// <summary>Told when the list opens and closes.</summary>
        public Action<bool>? Opened;

        private StackPanel _rows = new();   // a new one each time the list opens
        private Action? _ready;   // the list is open: its search may be clicked
        private Action? _first;   // the first one found, opened by Enter

        public ProfilePicker(Settings.Profile? shown, Action<string> open, Func<string?> now, params Maker[] makers)
        {
            (_shown, _open, _now, _makers) = (shown?.Name ?? "", open, now, makers);
            string name = shown?.Name ?? "Default";
            var g = new Grid { ColumnSpacing = 8 };
            foreach (var w in new[] { GridLength.Auto, new GridLength(1, GridUnitType.Star), GridLength.Auto })
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = w });
            g.Children.Add(IconOf(shown, 16, "text"));
            var title = Ui.Text(name, 15, bold: true);
            title.TextTrimming = TextTrimming.CharacterEllipsis;
            g.Children.Add(Ui.At(title, 0, 1));
            g.Children.Add(Ui.At(Lucide.Icon("chevrons-up-down", 14, "dim"), 0, 2));

            Content = g;
            (Height, MinWidth, Padding) = (High, 0, new Thickness(8, 0, 8, 0));
            (CornerRadius, BorderThickness) = (new CornerRadius(6), new Thickness(0));
            Ui.Paint(this, null, null);
            // no fade between the highlight and none: it goes the moment the list starts to close
            Loaded += (_, _) =>
            {
                if (VisualTreeHelper.GetChildrenCount(this) > 0 && VisualTreeHelper.GetChild(this, 0) is ContentPresenter cp)
                    cp.BackgroundTransition = null;
            };
            ToolTipService.SetToolTip(this, name);
            AutomationProperties.SetName(this, $"Profile: {name}");

            var look = new Style(typeof(FlyoutPresenter));
            look.Setters.Add(new Setter(BackgroundProperty, Ui.B("tile")));
            look.Setters.Add(new Setter(BorderBrushProperty, Ui.B("edge")));
            look.Setters.Add(new Setter(BorderThicknessProperty, new Thickness(1)));
            look.Setters.Add(new Setter(PaddingProperty, new Thickness(0)));
            look.Setters.Add(new Setter(CornerRadiusProperty, new CornerRadius(10)));
            look.Setters.Add(new Setter(MinWidthProperty, ListWide));
            look.Setters.Add(new Setter(MaxWidthProperty, ListWide));
            look.Setters.Add(new Setter(MaxHeightProperty, 700.0));
            look.Setters.Add(new Setter(ScrollViewer.VerticalScrollBarVisibilityProperty, ScrollBarVisibility.Disabled));
            _list = new Flyout { Placement = FlyoutPlacementMode.BottomEdgeAlignedLeft, FlyoutPresenterStyle = look };
            _list.Opening += (_, _) =>
            {
                Ui.Paint(this, "selection", null);
                _list.Content = List();
                Opened?.Invoke(true);
            };
            _list.Opened += (_, _) => DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () => _ready?.Invoke());
            // the highlight goes as the list starts to close, not once it has: cleared at Closed it stayed ~130 ms after the
            // list was gone, and read as a blink (user 2026-12-18, timed with a trace)
            _list.Closing += (_, _) => Ui.Paint(this, null, null);
            _list.Closed += (_, _) =>
            {
                Opened?.Invoke(false);
            };
            Flyout = _list;
        }

        private FrameworkElement List()
        {
            _rows = new StackPanel { Padding = new Thickness(6, 0, 6, 0) };
            string? now = _now();
            var box = new StackPanel { Width = ListWide - 2 };

            var find = Ui.TextField("", double.NaN);
            find.Margin = new Thickness(8);
            find.Padding = new Thickness(34, 5, 12, 0);
            // quiet until it is clicked: no cursor as the list opens, and no hint beside the cursor then (user 2026-12-16). The
            // list gives what it opens with to the first that can take it: not this one until it is open
            const string hint = "Find a profile";
            find.PlaceholderText = hint;
            find.GotFocus += (_, _) => find.PlaceholderText = "";
            find.LostFocus += (_, _) => find.PlaceholderText = hint;
            find.IsTabStop = false;
            _ready = () => find.IsTabStop = true;
            find.TextChanged += (_, _) => Fill(find.Text.Trim(), now);
            find.KeyDown += (_, e) =>
            {
                if (e.Key != global::Windows.System.VirtualKey.Enter || find.Text.Trim().Length == 0)
                    return;
                e.Handled = true;
                _first?.Invoke();
            };
            var search = new Grid();
            search.Children.Add(find);
            var glass = Lucide.Icon("search", 14, "dim");
            glass.HorizontalAlignment = HorizontalAlignment.Left;
            glass.Margin = new Thickness(19, 0, 0, 0);
            glass.RenderTransform = null;   // not moved down as other icons: its handle hangs low, so it looked below the text
            glass.IsHitTestVisible = false;
            search.Children.Add(glass);
            box.Children.Add(search);

            // as high as the profiles ask, found or not, so the list keeps its size as you type; a low window: less
            Fill("", now);
            _rows.Measure(new global::Windows.Foundation.Size(ListWide - 2, double.PositiveInfinity));
            double room = RowsMost;
            if (XamlRoot?.Content is FrameworkElement root)
                room = root.ActualHeight - TransformToVisual(root).TransformPoint(new(0, High)).Y - 12 - 48 - 19 - RowHigh * _makers.Length;
            var scroll = new ScrollViewer
            {
                Content = _rows, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                Height = Math.Clamp(Math.Min(_rows.DesiredSize.Height, room), 4 * RowHigh, RowsMost),
            };
            box.Children.Add(Ui.StopAtEnds(scroll));

            box.Children.Add(Ui.Divider(new Thickness(0, 6, 0, 6)));
            foreach (Maker m in _makers)
                box.Children.Add(Row(Lucide.Icon(m.Icon, 16, "text"), m.Text, "text", null, false, () => DispatcherQueue.TryEnqueue(() => m.Run()), new Thickness(6, 0, 6, 0)));
            box.Children.Add(new Border { Height = 6 });
            return box;
        }

        private void Fill(string q, string? now)
        {
            _rows.Children.Clear();
            _first = null;
            void Section(string head, IEnumerable<(string Key, Settings.Profile? P)> profiles)
            {
                var found = profiles.Where(x => (x.P?.Name ?? "Default").Contains(q, StringComparison.CurrentCultureIgnoreCase)).ToList();
                if (found.Count == 0)
                    return;
                var h = Ui.Text(head, 11, "dim", semibold: true);
                h.Margin = new Thickness(12, 0, 0, 0);
                var room = new Grid { Height = 26 };
                room.Children.Add(h);
                _rows.Children.Add(room);
                foreach (var (key, p) in found)
                {
                    bool off = p is { Normal: false, On: false };
                    string color = off ? "dim" : "text";
                    FrameworkElement? side = key == now ? RunsNow() : off ? Ui.Text("Off", 12, "dim") : p is { Game: true } ? Ui.Text("As a game", 12, "dim") : null;
                    void Go()
                    {
                        if (key != _shown)
                            _open(key);
                    }
                    _first ??= () => { _list.Hide(); Go(); };
                    _rows.Children.Add(Row(IconOf(p, 16, color), p?.Name ?? "Default", color, side, key == _shown, Go, default));
                }
            }
            var all = Settings.Profiles;
            Section("Everywhere", all.Where(p => p.Normal).Select(p => (p.Name, (Settings.Profile?)p)).Prepend(("", null)));
            Section("Only in its app", all.Where(p => !p.Normal).Select(p => (p.Name, (Settings.Profile?)p)));
            if (_rows.Children.Count > 0)
                return;
            var none = Ui.Text($"No profile called {q}", 13, "dim");
            none.Margin = new Thickness(12, 8, 12, 0);
            none.TextTrimming = TextTrimming.CharacterEllipsis;
            _rows.Children.Add(none);
        }

        private Grid Row(FrameworkElement icon, string name, string color, FrameworkElement? side, bool on, Action go, Thickness margin)
        {
            var g = Ui.Columns(40, null);
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            (g.Height, g.Margin) = (RowHigh, margin);
            var p = new Pressable(name) { CornerRadius = new CornerRadius(6), Fill = on ? "selection" : null, Hover = "selection" };
            p.Pressed += () =>
            {
                _list.Hide();
                go();
            };
            g.Children.Add(Ui.At(p, 0, 0, 3));
            icon.HorizontalAlignment = HorizontalAlignment.Left;
            icon.Margin = new Thickness(12, 0, 0, 0);
            g.Children.Add(icon);
            var t = Ui.Text(name, 13, color);
            t.TextTrimming = TextTrimming.CharacterEllipsis;
            t.Margin = new Thickness(0, 0, 12, 0);
            g.Children.Add(Ui.At(t, 0, 1));
            if (side is not null)
            {
                side.Margin = new Thickness(0, 0, 12, 0);
                g.Children.Add(Ui.At(side, 0, 2));
            }
            foreach (var e in g.Children.Skip(1))
                e.IsHitTestVisible = false;
            return g;
        }

        private static StackPanel RunsNow()
        {
            var s = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Center };
            s.Children.Add(Dot());
            s.Children.Add(Ui.Text("Runs now", 12, "good"));
            return s;
        }

        private static Ellipse Dot() => new() { Width = 8, Height = 8, Fill = Ui.B("good"), VerticalAlignment = VerticalAlignment.Center };

        /// <summary>The app's own icon as soon as it is read, until then (and for a profile without one) a drawn one.</summary>
        /// <param name="tight">Its sides at the drawn part of the app's picture, not at the picture's edge (a chip: a narrow logo,
        /// Obsidian's, left the padding beside it looking wider than beside the text, user 2026-12-16).</param>
        internal static Grid IconOf(Settings.Profile? p, double size, string color, bool tight = false)
        {
            var g = new Grid { Width = size, Height = size, VerticalAlignment = VerticalAlignment.Center };
            g.Children.Add(Lucide.Icon(p is null ? "layout-grid" : p.Normal ? "brush" : p.Game ? "gamepad-2" : "app-window", size, color));
            if (p is { Id.Length: > 0 })
                Own(p.Id);
            return g;

            async void Own(string id)
            {
                if (await AppList.IconOf(id) is not { } src)
                    return;
                g.Children.Clear();
                var img = new Image { Source = src, Width = size, Height = size, Stretch = Stretch.Uniform, Opacity = color == "dim" ? 0.55 : 1 };
                g.Children.Add(img);
                if (tight)
                    _ = Trim(img);   // not on Loaded: in place already, it never came
            }

            async System.Threading.Tasks.Task Trim(Image img)
            {
                try
                {
                    // the picture is drawn a moment after it is placed: until then it reads as empty
                    for (int tries = 0; tries < 20; tries++)
                    {
                        await System.Threading.Tasks.Task.Delay(50);
                        var rt = new Microsoft.UI.Xaml.Media.Imaging.RenderTargetBitmap();
                        await rt.RenderAsync(img);
                        byte[] px = System.Runtime.InteropServices.WindowsRuntime.WindowsRuntimeBufferExtensions.ToArray(await rt.GetPixelsAsync());
                        int w = rt.PixelWidth, h = rt.PixelHeight, first = w, last = -1;
                        for (int x = 0; x < w; x++)
                            for (int y = 0; y < h; y++)
                                if (px[(y * w + x) * 4 + 3] > 40)
                                {
                                    first = Math.Min(first, x);
                                    last = Math.Max(last, x);
                                    break;
                                }
                        if (last < first || w == 0)
                            continue;
                        double k = img.ActualWidth / w;   // pixels to the page's units
                        g.Margin = new Thickness(-first * k, 0, -(w - 1 - last) * k, 0);
                        return;
                    }
                }
                catch
                {
                    // as it is: a picture that can't be read keeps its edges
                }
            }
        }

        /// <summary>
        /// Which profile runs now, in the header beside the Zones switch, apart from the one whose zones are shown; a click
        /// opens it. Nothing there while none runs (Zones off, or no agent).
        /// </summary>
        internal sealed class NowRuns : Button
        {
            private readonly TextBlock _text = Ui.Text("", 13, "dim");
            private string? _name;

            public NowRuns(Action<string> open)
            {
                var s = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Center };
                s.Children.Add(Dot());
                s.Children.Add(_text);
                _text.MaxWidth = 240;
                _text.TextTrimming = TextTrimming.CharacterEllipsis;
                Content = s;
                (Height, MinWidth, Padding) = (32, 0, new Thickness(10, 0, 10, 0));
                (CornerRadius, BorderThickness, VerticalAlignment) = (new CornerRadius(6), new Thickness(0), VerticalAlignment.Center);
                Visibility = Visibility.Collapsed;
                Ui.Paint(this, null, null);
                Click += (_, _) =>
                {
                    if (_name is { } n)
                        open(n);
                };
            }

            /// <summary>The profile that runs now ("" Default, null none).</summary>
            public void Show(string? name)
            {
                if (name == _name)
                    return;
                _name = name;
                Visibility = name is null ? Visibility.Collapsed : Visibility.Visible;
                string says = name is { Length: > 0 } ? name : "Default";
                _text.Text = $"{says} runs now";
                ToolTipService.SetToolTip(this, $"Show {says}'s zones");
                AutomationProperties.SetName(this, _text.Text);
            }
        }
    }
}
