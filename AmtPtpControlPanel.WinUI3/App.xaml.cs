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

        private struct RECT { public int Left, Top, Right, Bottom; }

        private struct MONITORINFO { public int Size; public RECT Monitor, Work; public uint Flags; }

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool GetMonitorInfo(IntPtr monitor, ref MONITORINFO info);

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr hwnd, out RECT r);

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int w, int h, uint flags);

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
                    if (CuttingBoard.Agent.Native.IsIconic(open))
                        CuttingBoard.Agent.Native.ShowWindow(open, CuttingBoard.Agent.Native.SW_RESTORE);
                    ToCursorMonitor(open);
                    CuttingBoard.Agent.Native.SetForegroundWindow(open);
                }
                Environment.Exit(0);
                return;
            }

            // The theme picked in Settings (Ink until one is picked).
            Themes.Apply(Themes.Saved);
            var window = new ShellWindow();

            PlaceOnCursorMonitor(window);
            window.FitInside(1000, 680);

            _window = window;
            window.Activate();
        }

        /// <summary>
        /// Opened again while open (the tray, a second start): if the window is on another monitor than the mouse, it
        /// moves to the middle of the mouse's monitor (user 2026-12-14); Windows rescales it if that monitor's scale
        /// differs. On the same monitor it stays where it is.
        /// </summary>
        private static void ToCursorMonitor(IntPtr hwnd)
        {
            GetCursorPos(out POINT cursor);
            IntPtr there = MonitorFromPoint(cursor, 2), now = MonitorFromWindow(hwnd, 2);
            if (there == IntPtr.Zero || there == now)
                return;
            var mi = new MONITORINFO { Size = System.Runtime.InteropServices.Marshal.SizeOf<MONITORINFO>() };
            if (!GetMonitorInfo(there, ref mi) || !GetWindowRect(hwnd, out RECT r))
                return;
            int w = Math.Min(r.Right - r.Left, mi.Work.Right - mi.Work.Left), h = Math.Min(r.Bottom - r.Top, mi.Work.Bottom - mi.Work.Top);
            int x = mi.Work.Left + (mi.Work.Right - mi.Work.Left - w) / 2, y = mi.Work.Top + (mi.Work.Bottom - mi.Work.Top - h) / 2;
            SetWindowPos(hwnd, IntPtr.Zero, x, y, 0, 0, 0x0001 | 0x0004 | 0x0010);   // SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE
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
