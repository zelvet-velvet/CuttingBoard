using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace AmtPtpControlPanel.WinUI3.Pages
{
    /// <summary>
    /// A page of the window: the Vellum page header on top (76 high, a 1 px line along its top that continues the
    /// sidebar's, title 22 bold at (24, 18), the dim line at (24, 50)), then the page's cards from y 80, 24 px from
    /// the sides and the bottom.
    /// </summary>
    public abstract class PageBase : UserControl
    {
        private readonly TextBlock _subtitle;
        protected readonly Grid Body = new() { Margin = new Thickness(24, 4, 24, 24) };
        protected readonly Grid HeaderRight = new() { HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 22, 24, 0) };

        protected PageBase(string title, string subtitle)
        {
            var header = new Grid { Height = 76, BorderBrush = Ui.B("line"), BorderThickness = new Thickness(0, 1, 0, 0) };
            var t = Ui.Text(title, 22, bold: true, font: "CbDisplayFont");
            t.VerticalAlignment = VerticalAlignment.Top;
            t.Margin = new Thickness(24, 17, 0, 0);   // 18 from the block's top, less the 1 px line
            _subtitle = Ui.Text(subtitle, 13, "dim");
            _subtitle.VerticalAlignment = VerticalAlignment.Top;
            _subtitle.Margin = new Thickness(24, 49, 0, 0);
            header.Children.Add(t);
            header.Children.Add(_subtitle);
            header.Children.Add(HeaderRight);

            var root = new Grid();
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(76) });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.Children.Add(header);
            Grid.SetRow(Body, 1);
            root.Children.Add(Body);
            Content = root;
        }

        /// <summary>Opens another page by its key (set by the window): Add gesture opens Record gesture.</summary>
        public static Action<string>? Go;

        /// <summary>
        /// A drawing of the trackpad (Vellum trackpad()): the surface 532 × 382 (160 × 114.9 mm), paper, a line outline,
        /// 14 px corners, with <paramref name="content"/> drawn on it in those units, scaled to fit its room.
        /// </summary>
        public static Viewbox Pad(UIElement content)
        {
            var g = new Grid { Width = PadW, Height = PadH };
            g.Children.Add(new Border { Background = Ui.B("paper"), BorderBrush = Ui.B("line"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(14) });
            g.Children.Add(content);
            return new Viewbox { Child = g, Stretch = Microsoft.UI.Xaml.Media.Stretch.Uniform, StretchDirection = StretchDirection.Both };
        }

        public const double PadW = 532, PadH = 382;

        /// <summary>
        /// A card with the trackpad (Vellum zn-map, np-preview, as the Overview): head 68, the pad 20 from the sides
        /// and 16 above the divider, then a 65 high strip with <paramref name="left"/> and <paramref name="right"/>,
        /// 16 from the edges (null strip: the pad goes down to 20 from the bottom).
        /// </summary>
        public static Border PadCard(string title, string sub, UIElement pad, FrameworkElement? left, FrameworkElement? right,
                                     FrameworkElement? headRight = null, bool divider = true, bool warn = false)
        {
            var g = PadRows(left, right, divider);
            Ui.CardHead(g, title, sub);
            if (warn)   // the line under the title says something is wrong
                ((TextBlock)g.Children[1]).Foreground = Ui.B("warn");
            if (headRight is not null)
            {
                HeadRight(g, headRight);
                // the title and line under it stay clear of what's on the right (a narrow page: the sidebar open), ending
                // in … with the whole line on hover
                var heads = g.Children.OfType<TextBlock>().ToList();
                foreach (var t in heads)
                {
                    t.TextTrimming = TextTrimming.CharacterEllipsis;
                    t.RegisterPropertyChangedCallback(TextBlock.TextProperty, (_, _) => ToolTipService.SetToolTip(t, t.Text));
                    ToolTipService.SetToolTip(t, t.Text);
                }
                headRight.SizeChanged += (_, _) =>
                {
                    foreach (var t in heads)
                        t.Margin = new Thickness(t.Margin.Left, t.Margin.Top, headRight.ActualWidth + 20 + 16, 0);
                };
            }
            return PadBelow(g, pad, left, right, divider);
        }

        /// <summary>
        /// The same card with a control for its title (Vellum Zones): the title where the text of one is (24 high, its own
        /// padding 8), the line under it, and <paramref name="corner"/> (36) on the right at the middle of the two, 24 from
        /// the edge: clear of the pad's round corner below it.
        /// </summary>
        public static Border PadCard(FrameworkElement title, TextBlock line, UIElement pad, FrameworkElement left, FrameworkElement right, FrameworkElement corner)
        {
            var g = PadRows(left, right, true);
            line.TextTrimming = TextTrimming.CharacterEllipsis;
            line.IsHitTestVisible = true;   // for the whole line on hover
            ToolTipService.SetToolTip(line, line.Text);
            foreach (var (e, x, y, h, beside) in new[] { (title, 12.0, 14.0, HorizontalAlignment.Left, 72.0), (line, 20, 38, HorizontalAlignment.Left, 72), (corner, 0, 18, HorizontalAlignment.Right, 24) })
            {
                (e.HorizontalAlignment, e.VerticalAlignment, e.Margin) = (h, VerticalAlignment.Top, new Thickness(x, y, beside, 0));
                g.Children.Add(e);
            }
            return PadBelow(g, pad, left, right, true);
        }

        private static Grid PadRows(FrameworkElement? left, FrameworkElement? right, bool divider) =>
            Ui.Rows(68, null, left is null && right is null ? 20 : divider ? 65 : 68);

        private static void HeadRight(Grid g, FrameworkElement e)
        {
            e.HorizontalAlignment = HorizontalAlignment.Right;
            e.VerticalAlignment = VerticalAlignment.Top;
            e.Margin = new Thickness(0, 20, 20, 0);
            g.Children.Add(e);
        }

        private static Border PadBelow(Grid g, UIElement pad, FrameworkElement? left, FrameworkElement? right, bool divider)
        {
            var padHost = new Grid { Margin = new Thickness(20, 0, 20, 16) };
            padHost.Children.Add(pad);
            g.Children.Add(Ui.At(padHost, 1));
            if (left is not null || right is not null)
            {
                if (divider)
                    g.Children.Add(Ui.At(Ui.Divider(new Thickness(20, 0, 20, 0)), 2));
                foreach (var (e, h) in new[] { (left, HorizontalAlignment.Left), (right, HorizontalAlignment.Right) })
                {
                    if (e is null)
                        continue;
                    // each side in a 32 high box, centred in it, so a plain text lines up with the controls
                    e.VerticalAlignment = VerticalAlignment.Center;
                    var box = new Grid { Height = 32, HorizontalAlignment = h, VerticalAlignment = VerticalAlignment.Bottom };
                    box.Children.Add(e);
                    // with the divider 16 from the edges (as the Overview); without, 20 (Vellum rc-takes, rc-again)
                    double m = divider ? 16 : 20;
                    box.Margin = new Thickness(h == HorizontalAlignment.Left ? m : 0, 0, h == HorizontalAlignment.Right ? m : 0, m);
                    g.Children.Add(Ui.At(box, 2));
                }
            }
            return Ui.Card(g);
        }

        /// <summary>The page's two columns beside a pad (Vellum, 2026-12-10): the pad card, 16, a 300 wide column.</summary>
        protected void TwoColumns(UIElement left, UIElement right)
        {
            Body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            Body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) });
            Body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(300) });
            Body.Children.Add(left);
            Grid.SetColumn((FrameworkElement)right, 2);
            Body.Children.Add(right);
        }

        protected string Subtitle
        {
            set => _subtitle.Text = value;
        }

        /// <summary>Called before the window shows another page.</summary>
        public virtual void Leave()
        {
        }
    }

    /// <summary>A page not rebuilt yet: its header and a note.</summary>
    public sealed class PlaceholderPage : PageBase
    {
        public PlaceholderPage(string title, string subtitle) : base(title, subtitle)
        {
            var g = new Grid { Padding = new Thickness(20, 16, 20, 16) };
            g.Children.Add(Ui.Text("This page is being rebuilt from the new design (Phase 3).", 13, "dim"));
            var card = Ui.Card(g);
            card.HorizontalAlignment = HorizontalAlignment.Left;
            card.VerticalAlignment = VerticalAlignment.Top;
            Body.Children.Add(card);
        }
    }
}
