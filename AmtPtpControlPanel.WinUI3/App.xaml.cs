using Microsoft.UI.Xaml;

namespace AmtPtpControlPanel.WinUI3
{
    public partial class App : Application
    {
        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        private struct POINT { public int X, Y; }

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool GetCursorPos(out POINT p);

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern IntPtr MonitorFromPoint(POINT p, uint flags);

        [System.Runtime.InteropServices.DllImport("shcore.dll")]
        private static extern int GetDpiForMonitor(IntPtr monitor, int type, out uint dpiX, out uint dpiY);

        private Window? _window;

        public App()
        {
            InitializeComponent();
            // A crash at start leaves its error in %TEMP%\CuttingBoard-crash.txt.
            UnhandledException += (_, e) => System.IO.File.WriteAllText(
                System.IO.Path.Combine(System.IO.Path.GetTempPath(), "CuttingBoard-crash.txt"), e.Exception.ToString());
            LocalizationManager.Initialize();
        }

        protected override void OnLaunched(LaunchActivatedEventArgs args)
        {
            // The redesigned window (Phase 3). The upstream panel (MainWindow) stays in the project until its
            // driver settings move to the new pages.
            // Ink is the default theme; the Settings page will let the user pick another.
            Themes.Apply(Themes.Default);
            var window = new ShellWindow();

            PlaceOnCursorMonitor(window);
            window.FitInside(1000, 680);

            _window = window;
            window.Activate();
        }

        /// <summary>
        /// Opens the window centred on the monitor the mouse is on, its inside 1000 × 680 (the Vellum screens) at
        /// that monitor's scale: 1250 × 850 pixels at 125 %, 1000 × 680 at 100 %; smaller if the screen is.
        /// Set before activation, so the window does not visibly resize as it appears. Moved to a monitor with
        /// another scale later, Windows and WinUI rescale it themselves.
        /// </summary>
        private static void PlaceOnCursorMonitor(Window window)
        {
            const int W = 1000, H = 680;
            GetCursorPos(out POINT cursor);
            var area = Microsoft.UI.Windowing.DisplayArea.GetFromPoint(new Windows.Graphics.PointInt32(cursor.X, cursor.Y),
                                                                     Microsoft.UI.Windowing.DisplayAreaFallback.Primary);
            uint dpi = 96;
            IntPtr monitor = MonitorFromPoint(cursor, 2 /* MONITOR_DEFAULTTONEAREST */);
            if (monitor == IntPtr.Zero || GetDpiForMonitor(monitor, 0 /* MDT_EFFECTIVE_DPI */, out dpi, out _) != 0)
                dpi = 96;
            double scale = dpi / 96.0;
            var work = area.WorkArea;
            var app = window.AppWindow;

            // Onto that monitor first, so the client size below is taken at its scale.
            app.Move(new Windows.Graphics.PointInt32(work.X + 40, work.Y + 40));
            int w = Math.Min((int)Math.Round(W * scale), work.Width - 40);
            int h = Math.Min((int)Math.Round(H * scale), work.Height - 80);
            app.ResizeClient(new Windows.Graphics.SizeInt32(w, h));
            var size = app.Size;
            app.Move(new Windows.Graphics.PointInt32(work.X + Math.Max(0, (work.Width - size.Width) / 2),
                                                     work.Y + Math.Max(0, (work.Height - size.Height) / 2)));
        }
    }
}
