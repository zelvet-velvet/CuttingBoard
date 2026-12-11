using CuttingBoard.Agent;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;

namespace AmtPtpControlPanel.WinUI3.Pages
{
    /// <summary>
    /// The Tap back panel (Vellum Gestures tb-pop, option P), opened from the Tap back row's Customize: a flyout over the
    /// page, which dims behind it; a click outside or Esc closes it. Head (Snap to 10 ms, Reset, Play pattern); the
    /// presets as cards (each draws its pattern; editing makes it Custom); the time bar (a tick every 10 ms, a label every
    /// 50, each tap a pulse, the gaps measured, the picked tap's guide; drag a tap to move it); the picked tap's strip
    /// (previous and next, Starts at, the feel in words, Add tap, delete); the feel pad and Thump for the picked tap.
    /// Saved to settings.ini as it changes; the agent reads it at each tap (no driver setting: no Apply, no admin).
    /// </summary>
    internal sealed class TapBackPanel : Grid
    {
        private const double W = 680;
        private readonly List<PatternTap> _taps;
        private string _preset;
        private bool _snap;
        private int _sel;
        private TapTimeline? _timeline;
        private TextBlock? _word, _sub;
        private TextBox? _at;

        public static Flyout Flyout()
        {
            // the page dims behind the panel (user 2026-12-11)
            Application.Current.Resources["FlyoutLightDismissOverlayBackground"] = new SolidColorBrush(global::Windows.UI.Color.FromArgb(0x73, 0, 0, 0));
            var flyout = new Flyout
            {
                Placement = FlyoutPlacementMode.TopEdgeAlignedRight,
                LightDismissOverlayMode = LightDismissOverlayMode.On,
            };
            var style = new Style(typeof(FlyoutPresenter));
            style.Setters.Add(new Setter(Control.BackgroundProperty, Ui.B("tile")));
            style.Setters.Add(new Setter(Control.BorderBrushProperty, Ui.B("accent")));
            style.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(1)));
            style.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(20, 16, 20, 16)));
            style.Setters.Add(new Setter(Control.CornerRadiusProperty, new CornerRadius(12)));
            style.Setters.Add(new Setter(FrameworkElement.MaxWidthProperty, 760.0));
            style.Setters.Add(new Setter(FrameworkElement.MaxHeightProperty, 700.0));
            style.Setters.Add(new Setter(ScrollViewer.VerticalScrollBarVisibilityProperty, ScrollBarVisibility.Disabled));
            flyout.FlyoutPresenterStyle = style;
            flyout.Opening += (_, _) => flyout.Content = new TapBackPanel();
            return flyout;
        }

        private TapBackPanel()
        {
            Width = W;
            Height = 478;
            _taps = Settings.TapBackPattern.ToList();
            _preset = Settings.Get(Settings.GesturesTapBackPreset, Settings.Get(Settings.GesturesTapBackPattern, "") == "" ? "Single" : "Custom");
            _snap = Settings.GetBool(Settings.GesturesTapBackSnap, true);
            Build();
        }

        private PatternTap Sel => _taps[_sel];

        private void Save(bool custom = true)
        {
            if (custom)
                _preset = "Custom";
            Settings.Set(Settings.GesturesTapBackPattern, PatternTap.Format(_taps));
            Settings.Set(Settings.GesturesTapBackPreset, _preset);
        }

        private string Total() =>
            _taps.Count == 1 ? "1 tap" : $"{_taps.Count} taps, {_taps[^1].At - _taps[0].At} ms in all";

        private void Build()
        {
            Children.Clear();
            _sel = Math.Clamp(_sel, 0, _taps.Count - 1);

            // head: the tile and title, the total under it; Snap to 10 ms, Reset, Play pattern on the right
            Add(new Border
            {
                Width = 32, Height = 32, CornerRadius = new CornerRadius(8), Background = Ui.B("paper"), BorderBrush = Ui.B("line"),
                BorderThickness = new Thickness(1), Child = Lucide.Icon("vibrate", 16, "accent"),
            }, 0, 2);
            Add(Ui.Text("Tap-back pattern", 15, bold: true), 44, 0);
            _sub = Ui.Text(Total(), 13, "dim");
            Add(_sub, 44, 22);
            var right = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 2, 0, 0) };
            var snapLabel = Ui.Text("Snap to 10 ms", 13, "dim");
            snapLabel.Margin = new Thickness(0, 0, 4, 0);
            right.Children.Add(snapLabel);
            var snapSw = Ui.Switch(_snap, on =>
            {
                _snap = on;
                Settings.SetBool(Settings.GesturesTapBackSnap, on);
            });
            snapSw.VerticalAlignment = VerticalAlignment.Center;
            snapSw.Margin = new Thickness(0, 0, 4, 0);
            right.Children.Add(snapSw);
            var reset = Square("rotate-ccw", "Reset to Single");
            reset.Click += (_, _) => UsePreset(0);
            right.Children.Add(reset);
            var play = Ui.Button("Play pattern", primary: true, icon: "play", width: 146);
            play.Click += (_, _) =>
            {
                var taps = _taps.ToArray();
                System.Threading.Tasks.Task.Run(() => Haptics.Play(taps));
            };
            right.Children.Add(play);
            Children.Add(right);

            // the presets as cards
            double cw = (W - 4 * 8) / 5;
            var presets = PatternTap.Presets;
            for (int k = 0; k <= presets.Length; k++)
            {
                bool custom = k == presets.Length;
                string name = custom ? "Custom" : presets[k].Name;
                bool chosen = name == _preset;
                var card = new Grid { Width = cw, Height = 72, Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent) };
                card.Children.Add(new Border
                {
                    CornerRadius = new CornerRadius(10), Background = Ui.B(chosen ? "selection" : "paper"),
                    BorderBrush = Ui.B(chosen ? "accent" : "line"), BorderThickness = new Thickness(chosen ? 2 : 1),
                });
                if (custom)
                {
                    var ic = Lucide.Icon("sliders-horizontal", 18, "dim");
                    ic.HorizontalAlignment = HorizontalAlignment.Left;
                    ic.VerticalAlignment = VerticalAlignment.Top;
                    ic.Margin = new Thickness(12, 10, 0, 0);
                    card.Children.Add(ic);
                }
                else
                    card.Children.Add(MiniPattern(presets[k].Taps, cw - 24 - 22));
                var n = Ui.Text(name, 13, semibold: true);
                n.VerticalAlignment = VerticalAlignment.Bottom;
                n.Margin = new Thickness(12, 0, 0, 24);
                card.Children.Add(n);
                var d = Ui.Text(custom ? "Your own" : presets[k].Desc, 11, "dim");
                d.VerticalAlignment = VerticalAlignment.Bottom;
                d.Margin = new Thickness(12, 0, 0, 8);
                card.Children.Add(d);
                if (chosen)
                    card.Children.Add(new Border
                    {
                        Width = 18, Height = 18, CornerRadius = new CornerRadius(9), Background = Ui.B("accent"), HorizontalAlignment = HorizontalAlignment.Right,
                        VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 8, 8, 0), Child = Lucide.Icon("check", 12, "onaccent"),
                    });
                int index = k;
                card.Tapped += (_, _) =>
                {
                    if (index < presets.Length)
                        UsePreset(index);
                    else if (_preset != "Custom")
                    {
                        _preset = "Custom";
                        Save();
                        Build();
                    }
                };
                Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(card, name);
                Add(card, k * (cw + 8), 52);
            }

            // the time bar
            _timeline = new TapTimeline { Width = W, Height = 94 };
            _timeline.Show(_taps, _sel);
            _timeline.Picked += i =>
            {
                _sel = i;
                Build();
            };
            _timeline.Moved += at =>
            {
                at = Math.Clamp(_snap ? (int)Math.Round(at / 10.0) * 10 : at, 0, PatternTap.SpanMs);
                if (at == Sel.At)
                    return;
                _taps[_sel] = Sel with { At = at };
                _timeline.Show(_taps, _sel);
                if (_at is not null)
                    _at.Text = $"{at} ms";
            };
            _timeline.Released += () =>
            {
                Sort();
                Save();
                Build();
            };
            Add(_timeline, 0, 140);

            // the picked tap's strip
            Add(Ui.Divider(new Thickness(0)), 0, 242, W);
            var strip = new Grid { Width = W, Height = 44 };
            var prev = Square("chevron-left", "Previous tap", 28);
            prev.IsEnabled = _sel > 0;
            prev.Click += (_, _) => { _sel--; Build(); };
            Place(strip, prev, 0);
            var which = Ui.Text($"Tap {_sel + 1} of {_taps.Count}", 14, semibold: true);
            which.HorizontalAlignment = HorizontalAlignment.Left;
            which.TextAlignment = TextAlignment.Center;
            which.Width = 96;
            which.Margin = new Thickness(28, 0, 0, 0);   // centred between the arrows
            strip.Children.Add(which);
            var next = Square("chevron-right", "Next tap", 28);
            next.IsEnabled = _sel < _taps.Count - 1;
            next.Click += (_, _) => { _sel++; Build(); };
            Place(strip, next, 124);
            Place(strip, new Border { Width = 1, Height = 24, Background = Ui.B("divider") }, 164);
            Place(strip, Lucide.Icon("timer", 16, "dim"), 180);
            Place(strip, Ui.Text("Starts at", 13, "dim"), 202);
            _at = Ui.TextField($"{Sel.At} ms", 84);
            void Typed()
            {
                string digits = new(_at.Text.Where(char.IsDigit).ToArray());
                int at = int.TryParse(digits, out int v) ? Math.Clamp(v, 0, PatternTap.SpanMs) : Sel.At;
                if (at != Sel.At)
                {
                    _taps[_sel] = Sel with { At = at };
                    Sort();
                    Save();
                    Build();
                }
                else
                    _at.Text = $"{at} ms";
            }
            _at.LostFocus += (_, _) => Typed();
            _at.KeyDown += (_, e) =>
            {
                if (e.Key == global::Windows.System.VirtualKey.Enter)
                    Typed();
            };
            Place(strip, _at, 266);
            Place(strip, new Border { Width = 1, Height = 24, Background = Ui.B("divider") }, 366);
            _word = Ui.Text(FeelPad.Words(Sel.Strength, Sel.Snap, Sel.Thump), 13, "accent", semibold: true);
            Place(strip, _word, 382);
            var tools = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
            var add = Ui.Button("Add tap", icon: "plus");
            add.IsEnabled = _taps.Count < PatternTap.MaxTaps;
            add.Click += (_, _) => AddTap();
            tools.Children.Add(add);
            var del = Square("trash-2", "Delete this tap");
            del.IsEnabled = _taps.Count > 1;
            del.Click += (_, _) =>
            {
                _taps.RemoveAt(_sel);
                _sel = Math.Max(0, _sel - 1);
                Save();
                Build();
            };
            tools.Children.Add(del);
            strip.Children.Add(tools);
            Add(strip, 0, 242);
            Add(Ui.Divider(new Thickness(0)), 0, 286, W);

            // the feel pad and Thump for the picked tap
            var pad = new FeelPad { Width = W - 56 - 16, Height = 180 };
            pad.SetPoints(_taps.Select(t => (t.Snap, t.Strength)).ToList(), _sel);
            pad.Picked += i =>
            {
                _sel = i;
                Build();
            };
            pad.Moved += (snap, strength) =>
            {
                _taps[_sel] = Sel with { Snap = snap, Strength = strength };
                Felt();
            };
            pad.Released += () => Save();
            Add(pad, 0, 298);
            var thump = new VSlider("waves", "Thump", Sel.Thump, PatternTap.MaxThump) { Height = 180 };
            thump.Changed += v =>
            {
                _taps[_sel] = Sel with { Thump = v };
                Felt();
            };
            thump.Released += () => Save();
            Add(thump, W - 56, 298);
        }

        /// <summary>A feel changed while dragging: the words and the time bar's pulse follow (saved on release).</summary>
        private void Felt()
        {
            if (_word is not null)
                _word.Text = FeelPad.Words(Sel.Strength, Sel.Snap, Sel.Thump);
            _timeline?.Show(_taps, _sel);
        }

        private void UsePreset(int k)
        {
            _taps.Clear();
            _taps.AddRange(PatternTap.Presets[k].Taps);
            _preset = PatternTap.Presets[k].Name;
            _sel = 0;
            Save(custom: false);
            Build();
        }

        /// <summary>A new tap after the picked one: halfway to the next, or 60 ms on (inside 300), with the picked one's feel.</summary>
        private void AddTap()
        {
            int at = _sel < _taps.Count - 1 ? (Sel.At + _taps[_sel + 1].At) / 2 : Math.Min(Sel.At + 60, PatternTap.SpanMs);
            if (_snap)
                at = (int)Math.Round(at / 10.0) * 10;
            _taps.Insert(_sel + 1, Sel with { At = at });
            _sel++;
            Sort();
            Save();
            Build();
        }

        /// <summary>Taps in time order, the picked one still picked.</summary>
        private void Sort()
        {
            var picked = _taps[_sel];
            var sorted = _taps.Select((t, i) => (t, i)).OrderBy(x => x.t.At).ThenBy(x => x.i).ToList();
            _taps.Clear();
            _taps.AddRange(sorted.Select(x => x.t));
            _sel = sorted.FindIndex(x => x.t == picked);
        }

        private static Button Square(string icon, string name, double size = 32)
        {
            var b = Ui.IconButton(icon, name);
            b.Width = b.Height = size;
            b.BorderThickness = new Thickness(1);
            Ui.Paint(b, "paper", "edge");
            return b;
        }

        private static Canvas MiniPattern(PatternTap[] taps, double w)
        {
            var c = new Canvas { Width = w, Height = 20, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(12, 9, 0, 0), IsHitTestVisible = false };
            double span = taps[^1].At + 60;
            foreach (var t in taps)
                TapTimeline.Pulse(c, 9 + Math.Round((w - 18) * t.At / span), 10, Math.Min(20, 18 * Math.Sqrt(t.Strength / 255.0) * 1.6), 1);
            return c;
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

        private static void Place(Grid strip, FrameworkElement e, double x)
        {
            e.HorizontalAlignment = HorizontalAlignment.Left;
            e.VerticalAlignment = VerticalAlignment.Center;
            e.Margin = new Thickness(x, 0, 0, 0);
            strip.Children.Add(e);
        }
    }

    /// <summary>
    /// The time bar (Vellum tbp-tr): the ruler (labels every 50 ms, the last with its unit; a tick every 10, taller every
    /// 50), the track 36 high with a middle line, each tap a pulse (seven bars fading, as tall as its strength on the
    /// pad's square-root scale; the picked one solid, the others faded), the picked tap's guide line, and the gaps
    /// measured under the track. Press a tap to pick it, drag to move it.
    /// </summary>
    internal sealed class TapTimeline : Grid
    {
        private const double TrackY = 28, TrackH = 36, Inset = 15;   // the pulses' centres from Inset to the width less Inset
        private static readonly double[] Envelope = { 0.5, 1, 0.82, 0.62, 0.44, 0.3, 0.18 };
        private readonly Canvas _c = new() { Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent) };
        private List<PatternTap> _taps = new();
        private int _sel;
        private bool _drag;

        public event Action<int>? Picked;
        public event Action<int>? Moved;   // the picked tap's new time, in ms (before snapping)
        public event Action? Released;

        public TapTimeline()
        {
            Children.Add(_c);
            SizeChanged += (_, _) => Draw();
            _c.PointerPressed += (_, e) =>
            {
                var p = e.GetCurrentPoint(_c).Position;
                if (p.Y < TrackY - 4 || p.Y > TrackY + TrackH + 4)
                    return;
                int near = -1;
                double best = 14;
                for (int i = 0; i < _taps.Count; i++)
                {
                    double d = Math.Abs(X(_taps[i].At) - p.X);
                    if (d < best)
                        (best, near) = (d, i);
                }
                if (near < 0)
                    return;
                if (near != _sel)
                {
                    Picked?.Invoke(near);
                    return;
                }
                _drag = _c.CapturePointer(e.Pointer);
            };
            _c.PointerMoved += (_, e) =>
            {
                if (_drag)
                    Moved?.Invoke((int)Math.Round((e.GetCurrentPoint(_c).Position.X - Inset) / (ActualWidth - 2 * Inset) * PatternTap.SpanMs));
            };
            void End(Pointer p)
            {
                if (!_drag)
                    return;
                _drag = false;
                _c.ReleasePointerCapture(p);
                Released?.Invoke();
            }
            _c.PointerReleased += (_, e) => End(e.Pointer);
            _c.PointerCaptureLost += (_, e) => End(e.Pointer);
        }

        public void Show(List<PatternTap> taps, int selected)
        {
            _taps = taps.ToList();
            _sel = selected;
            Draw();
        }

        private double X(int at) => Math.Round(Inset + at / (double)PatternTap.SpanMs * (ActualWidth - 2 * Inset));

        /// <summary>A pulse centred at x: seven bars 2 wide, 3 apart, mirrored about mid, the tallest amp high.</summary>
        public static void Pulse(Canvas c, double x, double mid, double amp, double opacity)
        {
            for (int k = 0; k < Envelope.Length; k++)
            {
                double h = Math.Max(2, Math.Round(amp * Envelope[k]));
                var bar = new Border { Width = 2, Height = h, CornerRadius = new CornerRadius(1), Background = Ui.B("accent"), Opacity = opacity };
                Canvas.SetLeft(bar, x - 9 + k * 3);
                Canvas.SetTop(bar, Math.Round(mid - h / 2));
                c.Children.Add(bar);
            }
        }

        private void Draw()
        {
            _c.Children.Clear();
            double w = ActualWidth;
            if (w <= 0)
                return;
            for (int k = 0; k <= PatternTap.SpanMs; k += 10)
            {
                bool major = k % 50 == 0;
                Add(new Border { Width = 1, Height = major ? 8 : 4, Background = Ui.B(major ? "line" : "divider") }, X(k), major ? 16 : 20);
                if (!major)
                    continue;
                var t = Ui.Text(k == PatternTap.SpanMs ? $"{k} ms" : k.ToString(), 11, "dim", font: "CbMonoFont");
                t.Measure(new global::Windows.Foundation.Size(200, 40));
                double tw = t.DesiredSize.Width;
                Add(t, k == 0 ? X(k) : k == PatternTap.SpanMs ? X(k) - tw + 1 : X(k) - tw / 2, 0);
            }
            Add(new Border { Width = w, Height = TrackH, CornerRadius = new CornerRadius(8), Background = Ui.B("paper"), BorderBrush = Ui.B("line"), BorderThickness = new Thickness(1) }, 0, TrackY);
            Add(new Border { Width = w - 16, Height = 1, Background = Ui.B("divider") }, 8, TrackY + TrackH / 2);
            for (int i = 0; i < _taps.Count; i++)
                Pulse(_c, X(_taps[i].At), TrackY + TrackH / 2, Math.Min(TrackH - 8, (TrackH - 8) * Math.Sqrt(_taps[i].Strength / 255.0) * 1.4), i == _sel ? 1 : 0.45);
            if (_taps.Count > 0)
                Add(new Border { Width = 1, Height = TrackH, Background = Ui.B("accent") }, X(_taps[_sel].At), TrackY);
            // the gaps, under the track: a line with end ticks and "+80 ms"
            double y = TrackY + TrackH + 8;
            for (int i = 1; i < _taps.Count; i++)
            {
                double x1 = X(_taps[i - 1].At), x2 = X(_taps[i].At);
                if (x2 - x1 < 2)
                    continue;
                Add(new Border { Width = x2 - x1, Height = 1, Background = Ui.B("edge") }, x1, y + 4);
                Add(new Border { Width = 1, Height = 9, Background = Ui.B("edge") }, x1, y);
                Add(new Border { Width = 1, Height = 9, Background = Ui.B("edge") }, x2, y);
                if (x2 - x1 >= 44)
                {
                    var t = Ui.Text($"+{_taps[i].At - _taps[i - 1].At} ms", 11, "dim", font: "CbMonoFont");
                    t.Measure(new global::Windows.Foundation.Size(200, 40));
                    Add(t, Math.Round((x1 + x2 - t.DesiredSize.Width) / 2), y + 8);
                }
            }
        }

        private void Add(FrameworkElement e, double x, double y)
        {
            Canvas.SetLeft(e, x);
            Canvas.SetTop(e, y);
            _c.Children.Add(e);
        }
    }
}
