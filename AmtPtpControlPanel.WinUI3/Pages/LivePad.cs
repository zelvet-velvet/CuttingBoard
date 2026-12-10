using Windows.UI;

namespace AmtPtpControlPanel.WinUI3.Pages
{
    /// <summary>The user's live-preview choices (pad colour, what to show), applied the same way on every page.</summary>
    internal static class LivePad
    {
        // The two pad colours of the live view (TrackpadLiveView's gradients, middle), to check the finger colour against.
        private static readonly Color WhitePad = Color.FromArgb(255, 0xF4, 0xF4, 0xF6);
        private static readonly Color BlackPad = Color.FromArgb(255, 0x2B, 0x2B, 0x2E);

        public static TrackpadLiveView Create()
        {
            var view = new TrackpadLiveView { ShowHint = false };
            Apply(view);
            return view;
        }

        /// <summary>
        /// The saved choices, onto <paramref name="view"/>. Fingers take the theme's accent, or the theme's text or
        /// paper colour when the accent wouldn't show on that pad (Ink's white accent on the white pad); palms the dim colour.
        /// </summary>
        public static void Apply(TrackpadLiveView view)
        {
            bool dark = LiveViewSettings.DarkPad;
            view.DarkPad = dark;
            view.ShowContactSize = LiveViewSettings.ShowContactSize;
            view.ShowPressure = LiveViewSettings.ShowPressure;
            view.ShowPalms = LiveViewSettings.ShowPalms;
            Color pad = dark ? BlackPad : WhitePad;
            Color fallback = Themes.Contrast(Themes.Color("text"), pad) >= 3 ? Themes.Color("text") : Themes.Color("paper");
            view.SetTouchColors(Themes.Readable(Themes.Color("accent"), pad, fallback), Themes.Color("dim"));
        }
    }
}
