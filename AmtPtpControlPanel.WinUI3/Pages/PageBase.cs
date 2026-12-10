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
