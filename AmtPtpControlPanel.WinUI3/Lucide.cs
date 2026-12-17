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
            ["battery-warning"] = 0xe3ac, ["check"] = 0xe06c, ["chevron-down"] = 0xe06d, ["circle-check"] = 0xe226,
            ["circle-dot"] = 0xe345, ["circle-dashed"] = 0xe4b0, ["square"] = 0xe167, ["delete"] = 0xe0ae, ["external-link"] = 0xe0b9, ["panel-bottom"] = 0xe42c,
            ["pencil"] = 0xe1f9, ["play"] = 0xe13c, ["plus"] = 0xe13d, ["power"] = 0xe140, ["repeat"] = 0xe146,
            ["rotate-ccw"] = 0xe148, ["shield"] = 0xe158, ["shrink"] = 0xe220, ["spline"] = 0xe38b, ["target"] = 0xe180,
            ["timer"] = 0xe1e0, ["volume-2"] = 0xe1ab, ["waves"] = 0xe283, ["link"] = 0xe102, ["link-2"] = 0xe103, ["ellipsis"] = 0xe0b6, ["copy"] = 0xe09e, ["x"] = 0xe1b2, ["unlink-2"] = 0xe19d, ["ruler"] = 0xe14b, ["arrow-down-to-line"] = 0xe455, ["scan"] = 0xe257, ["pointer-off"] = 0xe57f, ["arrow-left-right"] = 0xe24a, ["monitor-cog"] = 0xe603, ["trash-2"] = 0xe18e, ["toggle-left"] = 0xe18b, ["toggle-right"] = 0xe18c, ["vibrate"] = 0xe223, ["eye"] = 0xe0ba, ["arrow-up"] = 0xe04a, ["arrow-down"] = 0xe042, ["arrow-left"] = 0xe048, ["arrow-right"] = 0xe049, ["eye-off"] = 0xe0bb, ["mouse-pointer-2"] = 0xe1c3,
            ["volume-x"] = 0xe1ac, ["weight"] = 0xe530, ["zap"] = 0xe1b4,
            ["biceps-flexed"] = 0xe5eb, ["feather"] = 0xe0be, ["chevron-up"] = 0xe070, ["chevron-right"] = 0xe06f, ["chevron-left"] = 0xe06e,
            ["sliders-horizontal"] = 0xe29a, ["globe"] = 0xe0e8, ["app-window"] = 0xe426, ["gamepad-2"] = 0xe0df, ["search"] = 0xe151, ["brush"] = 0xe1d3, ["chevrons-up-down"] = 0xe211,
            ["keyboard"] = 0xe284, ["clipboard-paste"] = 0xe3e8, ["undo-2"] = 0xe2a1, ["monitor"] = 0xe11d, ["terminal"] = 0xe181, ["sun"] = 0xe178, ["fast-forward"] = 0xe0bd,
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
