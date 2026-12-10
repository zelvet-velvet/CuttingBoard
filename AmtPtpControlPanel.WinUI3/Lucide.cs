using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace AmtPtpControlPanel.WinUI3
{
    /// <summary>
    /// The Lucide icons the Vellum screens are drawn with, from Lucide's own font
    /// (Resources/Fonts/lucide.ttf, lucide-static 1.89.0, ISC licence in LUCIDE-LICENSE.txt).
    /// </summary>
    internal static class Lucide
    {
        public static readonly FontFamily Font = new("ms-appx:///Resources/Fonts/lucide.ttf#lucide");

        // Code points from lucide-static's font/codepoints.json; add one here when a screen uses a new icon.
        private static readonly Dictionary<string, int> CodePoints = new()
        {
            ["activity"] = 0xe038, ["bluetooth"] = 0xe05c, ["circle"] = 0xe076, ["gauge"] = 0xe1bf, ["calculator"] = 0xe1bc, ["cpu"] = 0xe0a9,
            ["hand"] = 0xe1d7, ["layout-dashboard"] = 0xe1c1, ["layout-grid"] = 0xe0ff,
            ["mouse-pointer-click"] = 0xe120, ["move"] = 0xe121, ["pointer"] = 0xe1e8, ["settings"] = 0xe154,
            ["slice"] = 0xe2f0, ["touchpad"] = 0xe449, ["usb"] = 0xe356,
        };

        public static string Glyph(string name) => char.ConvertFromUtf32(CodePoints[name]);

        public static FontIcon Icon(string name, double size, string color) => new()
        {
            FontFamily = Font,
            Glyph = Glyph(name),
            FontSize = size,
            Foreground = Ui.B(color),
            IsHitTestVisible = false,
            // The font's line box sits the glyphs a little high (1 px at 18): move them down to the true middle.
            RenderTransform = new TranslateTransform { Y = Math.Round(size / 18.0, 1) },
        };
    }
}
