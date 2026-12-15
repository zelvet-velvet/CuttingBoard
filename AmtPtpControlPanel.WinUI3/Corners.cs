using System.Numerics;
using System.Runtime.CompilerServices;
using Microsoft.UI.Composition;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Media;

namespace AmtPtpControlPanel.WinUI3
{
    /// <summary>
    /// Smooth rounded frames (user 2026-12-13). At 100 % a 1 px frame's straight edges are one solid pixel, but its
    /// corners are smoothed across two half-lit pixels, and half-lit pixels look darker than half as bright, so the arc
    /// reads as a fainter line that doesn't meet the edges (browsers draw it the same way). Over each corner of every
    /// framed element (a Border, Grid or ContentPresenter with a uniform border and rounded corners, controls'
    /// templates included) the very same arc is drawn once more, same width and place, clipped to the corner's square:
    /// its solid pixels stay as they are and its half-lit ones come up to about three quarters, so the corner is as
    /// bright as the edges without getting thicker (a heavier arc was tried first and looked heavy). Drawn with
    /// Composition on top of the element; follows its size and border colour (a hover's too). The window and open
    /// popups are looked over right after layout, before it is drawn, so a new frame never shows without them (they came
    /// up to 150 ms later, seen as a blink, user 2026-12-14); while layouts keep coming, at most every 150 ms, unless a
    /// page says it has made new frames (<see cref="Soon"/>).
    /// </summary>
    internal static class Corners
    {
        private sealed class Overlay
        {
            public ContainerVisual? Root;
            public CompositionColorBrush? Brush;
            public Vector2 Size;
            public CornerRadius Radius;
            public double Thickness;
        }

        private static readonly ConditionalWeakTable<FrameworkElement, Overlay> s_done = new();
        private static FrameworkElement? s_root;
        private static DispatcherQueueTimer? s_timer;

        public static void Attach(FrameworkElement root)
        {
            s_root = root;
            s_timer = DispatcherQueue.GetForCurrentThread().CreateTimer();
            s_timer.Interval = TimeSpan.FromMilliseconds(150);
            s_timer.IsRepeating = false;
            s_timer.Tick += (_, _) =>
            {
                if (!s_again)
                    return;
                s_again = false;
                Sweep();
            };
            root.LayoutUpdated += (_, _) =>
            {
                if (s_timer.IsRunning && !s_soon)
                {
                    s_again = true;
                    return;
                }
                s_soon = false;
                Sweep();
                s_timer.Start();
            };
        }

        private static bool s_soon, s_again;

        /// <summary>New frames were just made: their corners at the next layout, however recent the last look was.</summary>
        public static void Soon() => s_soon = true;

        private static void Sweep()
        {
            if (s_root is null)
                return;
            Walk(s_root);
            if (s_root.XamlRoot is XamlRoot xr)
                foreach (var popup in VisualTreeHelper.GetOpenPopupsForXamlRoot(xr))
                    if (popup.Child is not null)
                        Walk(popup.Child);
        }

        private static void Walk(DependencyObject d)
        {
            if (d is FrameworkElement fe)
                Consider(fe);
            int n = VisualTreeHelper.GetChildrenCount(d);
            for (int i = 0; i < n; i++)
                Walk(VisualTreeHelper.GetChild(d, i));
        }

        private static (Brush? Brush, Thickness T, CornerRadius R) Frame(FrameworkElement e) => e switch
        {
            Border b => (b.BorderBrush, b.BorderThickness, b.CornerRadius),
            Grid g => (g.BorderBrush, g.BorderThickness, g.CornerRadius),
            ContentPresenter c => (c.BorderBrush, c.BorderThickness, c.CornerRadius),
            _ => (null, default, default),
        };

        private static void Consider(FrameworkElement e)
        {
            var (brush, t, r) = Frame(e);
            bool framed = brush is SolidColorBrush && t.Left > 0 && t.Left == t.Top && t.Top == t.Right && t.Right == t.Bottom
                && Math.Max(Math.Max(r.TopLeft, r.TopRight), Math.Max(r.BottomLeft, r.BottomRight)) >= 3;
            if (s_done.TryGetValue(e, out Overlay? o))
            {
                Update(e, o, framed, brush as SolidColorBrush, t.Left, r);
                return;
            }
            if (!framed)
                return;
            o = new Overlay();
            s_done.Add(e, o);
            e.SizeChanged += (_, _) => Consider(e);
            // a hover or press changes the frame's colour without a layout: follow it at once
            DependencyProperty? prop = e switch
            {
                Border => Border.BorderBrushProperty,
                Grid => Grid.BorderBrushProperty,
                ContentPresenter => ContentPresenter.BorderBrushProperty,
                _ => null,
            };
            if (prop is not null)
                e.RegisterPropertyChangedCallback(prop, (_, _) => Consider(e));
            Update(e, o, true, (SolidColorBrush)brush!, t.Left, r);
        }

        private static void Update(FrameworkElement e, Overlay o, bool framed, SolidColorBrush? brush, double thickness, CornerRadius r)
        {
            var size = new Vector2((float)e.ActualWidth, (float)e.ActualHeight);
            if (!framed || brush is null || size.X < 6 || size.Y < 6)
            {
                if (o.Root is not null)
                    o.Root.IsVisible = false;
                return;
            }
            var compositor = ElementCompositionPreview.GetElementVisual(e).Compositor;
            var c = brush.Color;
            var color = global::Windows.UI.Color.FromArgb((byte)Math.Round(c.A * brush.Opacity * e.Opacity), c.R, c.G, c.B);
            if (o.Brush is null)
                o.Brush = compositor.CreateColorBrush(color);
            else
                o.Brush.Color = color;
            if (o.Root is not null && o.Size == size && o.Radius == r && o.Thickness == thickness)
            {
                o.Root.IsVisible = true;
                return;
            }
            (o.Size, o.Radius, o.Thickness) = (size, r, thickness);
            var root = compositor.CreateContainerVisual();
            root.Size = size;
            float heavy = (float)thickness;   // the very same line: not thicker, only its faint edge pixels brighter
            // the line runs exactly along the frame's own band
            var shape = compositor.CreateRoundedRectangleGeometry();
            shape.Offset = new Vector2(heavy / 2, heavy / 2);
            shape.Size = size - new Vector2(heavy, heavy);
            (double tl, double tr, double bl, double br) = (r.TopLeft, r.TopRight, r.BottomLeft, r.BottomRight);
            foreach (var (radius, x, y) in new[] { (tl, 0.0, 0.0), (tr, size.X - tr, 0.0), (bl, 0.0, size.Y - bl), (br, size.X - br, size.Y - br) })
            {
                if (radius < 3)
                    continue;
                // one corner: a square as big as its radius, the rounded line inside it is only the arc
                shape.CornerRadius = new Vector2((float)(radius - heavy / 2), (float)(radius - heavy / 2));
                var sv = compositor.CreateShapeVisual();
                sv.Size = new Vector2((float)radius, (float)radius);
                sv.Offset = new Vector3((float)x, (float)y, 0);
                sv.Clip = compositor.CreateInsetClip();
                var corner = compositor.CreateRoundedRectangleGeometry();
                corner.Offset = shape.Offset - new Vector2((float)x, (float)y);
                corner.Size = shape.Size;
                corner.CornerRadius = shape.CornerRadius;
                var sprite = compositor.CreateSpriteShape(corner);
                sprite.StrokeBrush = o.Brush;
                sprite.StrokeThickness = heavy;
                sv.Shapes.Add(sprite);
                root.Children.InsertAtTop(sv);
            }
            o.Root = root;
            ElementCompositionPreview.SetElementChildVisual(e, root);
        }
    }
}
