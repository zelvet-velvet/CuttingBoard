using Microsoft.UI.Xaml;

namespace AmtPtpControlPanel.WinUI3
{
    public partial class App : Application
    {
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern uint GetDpiForSystem();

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

            // Set the size before activation so the window does not visibly resize shortly after it appears.
            // The Vellum screens are 1000 x 680 at 100 %; scale with the monitor.
            double scale = GetDpiForSystem() / 96.0;
            window.AppWindow.ResizeClient(new Windows.Graphics.SizeInt32((int)(1000 * scale), (int)(680 * scale)));

            _window = window;
            window.Activate();
        }
    }
}
