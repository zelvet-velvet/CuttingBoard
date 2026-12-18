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

        /// <summary>Held while this app runs: a second start finds it taken.</summary>
        private static System.Threading.Mutex? s_single;

        protected override void OnLaunched(LaunchActivatedEventArgs args)
        {
            // One window only: a second start (double-click, the tray clicked twice) brings the open window to the
            // front, restored if minimised, and quits. While the first is still starting there's no window yet: just quit.
            s_single = new System.Threading.Mutex(true, @"Local\CuttingBoard.Settings", out bool first);
            if (!first)
            {
                IntPtr open = CuttingBoard.Agent.Native.FindWindow("WinUIDesktopWin32WindowClass", "CuttingBoard");
                if (open != IntPtr.Zero)
                {
                    // on another monitor than the mouse: to the middle of the mouse's (user 2026-12-14), before it is restored
                    CuttingBoard.Agent.Launcher.ToCursorMonitor(open);
                    if (CuttingBoard.Agent.Native.IsIconic(open))
                        CuttingBoard.Agent.Native.ShowWindow(open, CuttingBoard.Agent.Native.SW_RESTORE);
                    CuttingBoard.Agent.Native.SetForegroundWindow(open);
                    System.Threading.Thread.Sleep(CuttingBoard.Agent.Launcher.SettleMs);
                }
                Environment.Exit(0);
                return;
            }

            // the pointer as the user's scheme has it, in case a test that blanked it ended with the app killed (GestureWindow)
            SystemParametersInfo(0x57, 0, IntPtr.Zero, 0);

            // The theme picked in Settings (Ink until one is picked).
            Themes.Apply(Themes.Saved);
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
            string icon = System.IO.Path.Combine(AppContext.BaseDirectory, "Resources", "CuttingBoard.ico");
            if (System.IO.File.Exists(icon))
                app.SetIcon(icon); // the taskbar and Alt+Tab

            // Onto that monitor first, so the client size below is taken at its scale.
            app.Move(new Windows.Graphics.PointInt32(work.X + 40, work.Y + 40));
            int w = Math.Min((int)Math.Round(W * scale), work.Width - 40);
            int h = Math.Min((int)Math.Round(H * scale), work.Height - 80);
            app.ResizeClient(new Windows.Graphics.SizeInt32(w, h));
            var size = app.Size;
            app.Move(new Windows.Graphics.PointInt32(work.X + Math.Max(0, (work.Width - size.Width) / 2),
                                                     work.Y + Math.Max(0, (work.Height - size.Height) / 2)));
        }
    
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool SystemParametersInfo(uint action, uint param, IntPtr value, uint ini);
    }
}
