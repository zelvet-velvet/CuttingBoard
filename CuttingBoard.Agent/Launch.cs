using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32;

namespace CuttingBoard.Agent;

/// <summary>
/// What Open app opens (the Gestures page's Open app panel): an app installed from the Store (<see cref="Launch"/> is
/// <c>shell:AppsFolder\&lt;its id&gt;</c>), a program (<see cref="Exe"/>, started with <see cref="Args"/>, as PowerToys
/// Workspaces does), or a website, file or folder (<see cref="Launch"/>, opened as Explorer would). <see cref="Front"/>:
/// what happens when it is already in front. Kept in a gesture's Shortcut field as tab-separated text.
/// </summary>
internal sealed record AppTarget(string Launch, string Exe, string Args, string Front, string Name)
{
    public static readonly string[] Fronts = { "Minimise", "New window", "Blink" };
    public const string AppsFolder = @"shell:AppsFolder\";

    /// <summary>What Open Calculator was: Calculator, picked in Open app.</summary>
    public static readonly AppTarget Calculator = new(AppsFolder + "Microsoft.WindowsCalculator_8wekyb3d8bbwe!App", "", "", "Blink", "Calculator");

    /// <summary>A Store app's id, else null.</summary>
    public string? Aumid => Launch.StartsWith(AppsFolder, StringComparison.OrdinalIgnoreCase) ? Launch[AppsFolder.Length..] : null;

    /// <summary>An app with windows of its own (not a website or a file): Arguments and If in front apply.</summary>
    public bool IsApp => Aumid is not null || Exe.Length > 0;

    public string Format() => string.Join('\t', Clean(Launch), Clean(Exe), Clean(Args), Clean(Front), Clean(Name));

    public static AppTarget? Parse(string text)
    {
        string[] p = text.Split('\t');
        if (p.Length != 5 || (p[0].Length == 0 && p[1].Length == 0))
            return null;
        return new AppTarget(p[0], p[1], p[2], Array.IndexOf(Fronts, p[3]) >= 0 ? p[3] : "Blink", p[4]);
    }

    private static string Clean(string s) => s.Replace("\t", " ").Replace("\r", "").Replace("\n", " ").Trim();
}

/// <summary>What Run command runs: a command line as typed in a terminal, hidden unless <see cref="Show"/>.</summary>
internal sealed record CommandTarget(string Command, bool Show)
{
    public string Format() => (Show ? "1\t" : "0\t") + Command.Replace("\r", "").Replace("\n", " ").Trim();

    public static CommandTarget Parse(string text) =>
        text.Length > 1 && text[1] == '\t' ? new CommandTarget(text[2..], text[0] == '1') : new CommandTarget(text, false);
}

/// <summary>
/// Opens apps and runs commands for gestures (the agent) and Try it (the settings app). Finds an app's windows by its
/// program's path, or for a Store app by its id (also inside ApplicationFrameHost, which holds most of them).
/// </summary>
internal static unsafe partial class Launcher
{
    /// <summary>The window opened with arguments, by target: the gesture goes back to that one (not any of the app's).</summary>
    private static readonly Dictionary<string, IntPtr> s_opened = new();
    private static readonly object s_lock = new();

    /// <summary>Said when something went wrong (the agent: a notification), on any thread.</summary>
    public static Action<string, string>? Problem = null;   // set by the agent

    /// <summary>Where each Open app went (the agent: gestures.log).</summary>
    public static Action<string>? Log = null;

    // ---------------------------------------------------------------- Open app

    /// <summary>
    /// Opens the target. <see cref="AppTarget.Front"/> New window: always another window. Otherwise (Bring forward) an open
    /// window of it comes to the front, or it starts if none is open; already in front, it minimises or blinks.
    /// </summary>
    /// <param name="front">The window in front when the gesture began; zero: the one in front now.</param>
    public static void Open(AppTarget t, IntPtr front = default)
    {
        if (!t.IsApp)
        {
            IntPtr at = CursorMonitor();
            Later(() => Start(t.Launch, null, t.Name, at));
            return;
        }
        string key = t.Format();
        if (t.Front == "New window")
        {
            Log?.Invoke($"open app: {t.Name}: a new window, as set");
            Later(() => StartAndRemember(t, key));
            return;
        }
        if (front == IntPtr.Zero || IsWindow(front) == 0)
            front = GetForegroundWindow();
        if (IsShell(front))
            front = IntPtr.Zero;   // the desktop or the taskbar: Explorer's, but no app window
        IntPtr mine = IntPtr.Zero;
        lock (s_lock)
            if (s_opened.TryGetValue(key, out IntPtr w) && IsWindow(w) != 0 && Is(w, t))
                mine = w;
        if (mine == IntPtr.Zero && t.Args.Length == 0)
            mine = Is(front, t) ? front : FirstWindow(t);
        if (mine == IntPtr.Zero)
        {
            Log?.Invoke($"open app: {t.Name} isn't open: starting it");
            Later(() => StartAndRemember(t, key));
            return;
        }
        if (Root(front) == mine)
        {
            Log?.Invoke($"open app: {t.Name} is in front: {t.Front}");
            switch (t.Front)
            {
                case "Blink":
                    Blink(mine);
                    break;
                default:
                    ShowWindow(mine, SW_MINIMIZE);
                    break;
            }
            return;
        }
        Log?.Invoke($"open app: {t.Name} is open: to the front");
        ToCursorMonitor(mine);
        ToFront(mine);
    }

    /// <summary>
    /// Starting a program, a website or a file runs on a thread of its own: on the input thread it held the mouse hook
    /// (109 ms for a Store app, up to 3 s waiting for a program to start; user 2026-12-17). Only ToFront stays there.
    /// </summary>
    private static void Later(Action start) =>
        new Thread(() =>
        {
            try
            {
                start();
            }
            catch (Exception e)
            {
                Log?.Invoke($"open app: failed: {e.Message}");
            }
        }) { IsBackground = true, Name = "Open app start" }.Start();

    /// <summary>
    /// Starts it on the monitor the pointer is on, without it showing first somewhere else (user 2026-12-14): Windows is
    /// asked to start it there (programs that let Windows place them open there at once), and its new window is caught
    /// the moment it is shown, before it is drawn, and put there (programs and Store apps that open where they were last).
    /// That window is remembered, so the gesture goes back to it.
    /// </summary>
    private static void StartAndRemember(AppTarget t, string key)
    {
        var before = new HashSet<IntPtr>(Windows(t));
        IntPtr monitor = CursorMonitor();
        if (t.Aumid is not null)
        {
            StartStoreApp(t, key, before, monitor);
            return;
        }
        var started = new ManualResetEventSlim();
        bool ok = false;
        new Thread(() =>
        {
            // a window shown anywhere: the hook's callback runs on this thread, between the messages below
            var watch = new Watch(t, before, monitor);
            if (System.IO.Path.GetFileName(t.Exe).Equals("explorer.exe", StringComparison.OrdinalIgnoreCase) && ExplorerOpensAt(monitor, out RECT place))
                watch.Place = place;
            s_watch = watch;
            IntPtr hook = SetWinEventHook(EVENT_OBJECT_SHOW, EVENT_OBJECT_SHOW, IntPtr.Zero, &Shown, 0, 0, WINEVENT_OUTOFCONTEXT | WINEVENT_SKIPOWNPROCESS);
            ok = t.Aumid is not null ? Start(t.Launch, t.Args, t.Name, monitor) : Start(t.Exe, t.Args, t.Name, monitor);
            started.Set();
            long until = Environment.TickCount64 + 6000;
            MSG msg;
            while (ok && watch.Window == IntPtr.Zero && Environment.TickCount64 < until)
            {
                MsgWaitForMultipleObjects(0, IntPtr.Zero, 0, 50, 0x04FF);   // QS_ALLINPUT
                while (PeekMessageW(&msg, IntPtr.Zero, 0, 0, 1) != 0)
                {
                    TranslateMessage(&msg);
                    DispatchMessageW(&msg);
                }
            }
            UnhookWinEvent(hook);
            s_watch = null;
            if (!ok)
                return;
            IntPtr w = watch.Window;
            if (w == IntPtr.Zero)
            {
                Log?.Invoke($"open app: {t.Name}: no new window came (the app has only one, or it is slow)");
                return;
            }
            lock (s_lock)
                s_opened[key] = w;
            Thread.Sleep(700);   // a program may put itself back where it was as it finishes opening
            bool moved = MonitorFromWindow(w, 2) != monitor;
            if (moved)
                ToMonitor(w, monitor, centre: true);
            Log?.Invoke($"open app: {t.Name}: a new window, placed as it showed{(moved ? ", moved again after" : "")}");
        }) { IsBackground = true, Name = "Open app" }.Start();
        started.Wait(3000);
    }

    /// <summary>
    /// A Store app (Calculator): its windows are left alone while it starts. Its inside is made on its own first and only
    /// then put into its frame; moved before that, it stays a blank colour and never runs (user 2026-12-14). It is
    /// recognised once it is in its frame, that is once it has opened; then, if it opened on another monitor than the
    /// pointer's, it is moved there once. That is only the fallback: where it opens is set before (<see cref="OpensAt"/>).
    /// </summary>
    private static void StartStoreApp(AppTarget t, string key, HashSet<IntPtr> before, IntPtr monitor)
    {
        bool set = OpensAt(t.Aumid!, monitor);
        if (!Start(t.Launch, t.Args, t.Name, monitor))
            return;
        new Thread(() =>
        {
            for (int i = 0; i < 80; i++)
            {
                Thread.Sleep(100);
                foreach (IntPtr w in Windows(t))
                    if (!before.Contains(w))
                    {
                        lock (s_lock)
                            s_opened[key] = w;
                        Thread.Sleep(300);
                        bool moved = MonitorFromWindow(w, 2) != monitor;
                        if (moved)
                            ToMonitor(w, monitor);
                        Log?.Invoke($"open app: {t.Name}: opened (a Store app{(set ? ", its place set before" : "")}){(moved ? ", then moved to the pointer's monitor" : "")}");
                        return;
                    }
            }
            Log?.Invoke($"open app: {t.Name}: no new window came (the app has only one, or it is slow)");
        }) { IsBackground = true, Name = "Open app" }.Start();
    }

    /// <summary>
    /// Sets where a Store app opens: the middle of that monitor, at the size it had there or the same to the eye. Windows
    /// keeps each one's last place as a WINDOWPLACEMENT and reads it as the app starts, so it shows there at once instead
    /// of on the other monitor first (user 2026-12-14; measured with Calculator: placed while hidden, shown once). Not
    /// documented: a value that doesn't look as expected is left alone, as is an app never opened before.
    /// </summary>
    private static bool OpensAt(string aumid, IntPtr monitor)
    {
        try
        {
            int bang = aumid.IndexOf('!');
            if (bang <= 0)
                return false;
            using RegistryKey? k = Registry.CurrentUser.OpenSubKey(
                $@"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\SystemAppData\{aumid[..bang]}\ApplicationFrame\{aumid}", writable: true);
            if (k?.GetValue("Positions") is not byte[] v || v.Length != sizeof(WINDOWPLACEMENT))
                return false;
            fixed (byte* b = v)
            {
                var p = (WINDOWPLACEMENT*)b;
                RECT r = p->Normal;
                if (p->length != sizeof(WINDOWPLACEMENT) || r.Right - r.Left < 100 || r.Bottom - r.Top < 100
                    || !Middle(r, MonitorFromRect(&r, 2), monitor, out RECT to))
                    return false;
                var mi = new MONITORINFO { cbSize = (uint)sizeof(MONITORINFO) };
                if (GetMonitorInfoW(monitor, &mi) == 0)
                    return false;
                int dx = mi.Work.Left - mi.Monitor.Left, dy = mi.Work.Top - mi.Monitor.Top;   // as in PlaceOn
                p->Normal = new RECT { Left = to.Left - dx, Top = to.Top - dy, Right = to.Right - dx, Bottom = to.Bottom - dy };
            }
            k.SetValue("Positions", v, RegistryValueKind.Binary);
            return true;
        }
        catch
        {
            return false;   // it opens where it was last, then is moved
        }
    }

    /// <summary>
    /// The same for File Explorer, which keeps its last window's place as four numbers for each set of screens
    /// (WinPos, the main screen's size and scale, how many there are) and reads them for each new window. Moved only after
    /// it showed, it was seen in up to five places in a quarter of a second (user 2026-12-14). Whether it opens maximised
    /// is left as it was.
    /// </summary>
    private static bool ExplorerOpensAt(IntPtr monitor, out RECT to)
    {
        to = default;
        try
        {
            IntPtr main = MonitorFromPoint(default, 1);   // the main screen is the one at 0, 0
            var mi = new MONITORINFO { cbSize = (uint)sizeof(MONITORINFO) };
            if (GetMonitorInfoW(main, &mi) == 0)
                return false;
            string name = $"WinPos{mi.Monitor.Right - mi.Monitor.Left}x{mi.Monitor.Bottom - mi.Monitor.Top}x{DpiOf(main)}({GetSystemMetrics(SM_CMONITORS)}).";
            using RegistryKey? k = Registry.CurrentUser.OpenSubKey(@"Software\Classes\Local Settings\Software\Microsoft\Windows\Shell\Bags\AllFolders\Shell", writable: true);
            if (k?.GetValue(name + "left") is not int l || k.GetValue(name + "top") is not int t
                || k.GetValue(name + "right") is not int r || k.GetValue(name + "bottom") is not int b)
                return false;
            var was = new RECT { Left = l, Top = t, Right = r, Bottom = b };
            if (r - l < 100 || b - t < 100 || !Middle(was, MonitorFromRect(&was, 2), monitor, out to))
                return false;
            foreach (var (side, v) in new[] { ("left", to.Left), ("top", to.Top), ("right", to.Right), ("bottom", to.Bottom) })
                k.SetValue(name + side, v, RegistryValueKind.DWord);
            return true;
        }
        catch
        {
            return false;   // caught as it shows, and moved then
        }
    }

    private sealed class Watch(AppTarget t, HashSet<IntPtr> before, IntPtr monitor)
    {
        public readonly AppTarget Target = t;
        public readonly HashSet<IntPtr> Before = before;
        public readonly IntPtr Monitor = monitor;
        public IntPtr Window;
        public RECT? Place;   // where it was told to open
    }

    private static Watch? s_watch;

    /// <summary>A window was shown: a new top window of the app being started is put on its monitor before it is drawn.</summary>
    [UnmanagedCallersOnly]
    private static void Shown(IntPtr hook, uint ev, IntPtr w, int obj, int child, uint thread, uint time)
    {
        try
        {
            if (obj != 0 || child != 0 || s_watch is not { Window: 0 } watch || GetAncestor(w, GA_ROOT) != w || watch.Before.Contains(w))
                return;
            if (IsFrame(w) || IsCoreWindow(w) || !Is(w, watch.Target))
                return;   // a Store app's frame or its inside: never touched while it starts (StartStoreApp)
            watch.Window = w;
            if (watch.Place is RECT to && IsZoomed(w) == 0)
                Settle(w, watch.Monitor, to);   // there already, unless Explorer scaled it once more
            else
                ToMonitor(w, watch.Monitor, centre: watch.Place is null);
        }
        catch
        {
        }
    }

    private static bool Start(string file, string? args, string name, IntPtr monitor)
    {
        // asks Windows to open it on that monitor (SEE_MASK_HMONITOR): programs that let Windows place them open there
        var info = new SHELLEXECUTEINFOW { cbSize = (uint)sizeof(SHELLEXECUTEINFOW), fMask = SEE_MASK_HMONITOR | SEE_MASK_FLAG_NO_UI, nShow = SW_SHOWNORMAL, hMonitor = monitor };
        bool ok;
        fixed (char* f = file)
        fixed (char* a = string.IsNullOrWhiteSpace(args) ? null : args)
        {
            info.lpFile = f;
            info.lpParameters = a;
            ok = ShellExecuteExW(&info) != 0;
        }
        if (ok)
            return true;
        int err = Marshal.GetLastPInvokeError();
        Problem?.Invoke($"Couldn't open {name}", err is 2 or 3 ? "It isn't there any more. Pick it again on the Gestures page." : $"Windows said no (code {err}).");
        return false;
    }

    /// <summary>
    /// Brings a window to the front. Windows lets only the app in front do that, so this program borrows its input
    /// for a moment; restored first if minimised.
    /// </summary>
    public static void ToFront(IntPtr w)
    {
        if (IsIconic(w) != 0)
            ShowWindow(w, SW_RESTORE);
        IntPtr front = GetForegroundWindow();
        uint me = GetCurrentThreadId(), them = front != IntPtr.Zero ? GetWindowThreadProcessId(front, out _) : 0;
        bool joined = them != 0 && them != me && AttachThreadInput(me, them, 1) != 0;
        BringWindowToTop(w);
        SetForegroundWindow(w);
        if (joined)
            AttachThreadInput(me, them, 0);
        if (GetForegroundWindow() != w)
        {
            // refused: a key that is no key makes this program the last to give input, which Windows then allows
            keybd_event(0, 0, 0, UIntPtr.Zero);
            keybd_event(0, 0, 2, UIntPtr.Zero);
            SetForegroundWindow(w);
        }
    }

    private static IntPtr CursorMonitor()
    {
        GetCursorPos(out PT p);
        return MonitorFromPoint(p, 2);
    }

    /// <summary>The monitor the pointer is on.</summary>
    public static IntPtr PointerMonitor => CursorMonitor();

    /// <summary>The scale of the monitor the pointer is on, as dots per inch.</summary>
    public static uint CursorDpi() => DpiOf(CursorMonitor());

    /// <summary>To the middle of the monitor the pointer is on, if it is on another (see <see cref="ToMonitor"/>); a
    /// minimised window is restored there.</summary>
    public static void ToCursorMonitor(IntPtr w) => ToMonitor(w, CursorMonitor(), restore: true);

    /// <summary>How long after <see cref="ToCursorMonitor"/> its last look at the window comes, ms: a program that ends sooner waits this long.</summary>
    public const int SettleMs = 450;

    /// <summary>
    /// To the middle of that monitor, as big to the eye as it was: its pixels times the new scale over the old (125 % to
    /// 100 %: 1250 wide becomes 1000), no bigger than the screen. Where it goes is set twice, as PowerToys' FancyZones does:
    /// the first puts it on the monitor, where the app resizes itself for the scale in its own way (some twice over), the
    /// second puts it right. An app can be slow to resize, so it is looked at twice more shortly after. Maximised, it is
    /// maximised there; minimised, it goes back there when restored (<paramref name="restore"/>: now).
    /// On that monitor already it is left where it is, unless <paramref name="centre"/> (a window just opened). A window of a fixed size sets its own size: only centred.
    /// </summary>
    private static void ToMonitor(IntPtr w, IntPtr monitor, bool restore = false, bool centre = false)
    {
        if (monitor == IntPtr.Zero)
            return;
        if (IsZoomed(w) != 0 || IsIconic(w) != 0)
        {
            bool minimised = IsIconic(w) != 0;
            if (PlaceOn(w, monitor, out RECT place) && minimised && restore)
            {
                ShowWindow(w, SW_RESTORE);
                Settle(w, monitor, place);   // restored, the app has resized itself for the scale once more
            }
            return;
        }
        IntPtr from = MonitorFromWindow(w, 2);
        if ((from == monitor && !centre) || GetWindowRect(w, out RECT r) == 0 || !Middle(r, from, monitor, out RECT to))
            return;
        Put(w, monitor, to, Sized(w));
        Settle(w, monitor, to);
    }

    /// <summary>The window can be resized; if not, it sets its own size.</summary>
    private static bool Sized(IntPtr w) => (GetWindowLongPtrW(w, GWL_STYLE) & WS_THICKFRAME) != 0;

    /// <summary>On the monitor now: put right, and twice more in case the app is slow to resize itself.</summary>
    private static void Settle(IntPtr w, IntPtr monitor, RECT to)
    {
        bool sized = Sized(w);
        Put(w, monitor, to, sized);
        new Thread(() =>
        {
            foreach (int ms in new[] { 120, 280 })
            {
                Thread.Sleep(ms);
                Put(w, monitor, to, sized);
            }
        }) { IsBackground = true, Name = "Place" }.Start();
    }

    /// <summary>The middle of the monitor's work area for a window that is at <paramref name="r"/> on another, its size in the new scale.</summary>
    private static bool Middle(RECT r, IntPtr from, IntPtr monitor, out RECT to)
    {
        to = default;
        var mi = new MONITORINFO { cbSize = (uint)sizeof(MONITORINFO) };
        if (GetMonitorInfoW(monitor, &mi) == 0)
            return false;
        double scale = (double)DpiOf(monitor) / DpiOf(from);
        Centre(mi.Work, (int)Math.Round((r.Right - r.Left) * scale), (int)Math.Round((r.Bottom - r.Top) * scale), out to);
        return true;
    }

    private static void Centre(RECT work, int width, int height, out RECT to)
    {
        width = Math.Min(width, work.Right - work.Left);
        height = Math.Min(height, work.Bottom - work.Top);
        to.Left = work.Left + (work.Right - work.Left - width) / 2;
        to.Top = work.Top + (work.Bottom - work.Top - height) / 2;
        to.Right = to.Left + width;
        to.Bottom = to.Top + height;
    }

    /// <summary>The monitor's scale as dots per inch: 96 is 100 %, 120 is 125 %.</summary>
    private static uint DpiOf(IntPtr monitor) => GetDpiForMonitor(monitor, 0, out uint x, out _) == 0 && x > 0 ? x : 96;

    /// <summary>Puts the window there, if it isn't; a fixed-size one in the middle at the size it has now.</summary>
    private static void Put(IntPtr w, IntPtr monitor, RECT to, bool sized)
    {
        if (IsZoomed(w) != 0 || IsIconic(w) != 0 || GetWindowRect(w, out RECT r) == 0)
            return;
        if (!sized && MonitorFromWindow(w, 2) == monitor)
        {
            var mi = new MONITORINFO { cbSize = (uint)sizeof(MONITORINFO) };
            if (GetMonitorInfoW(monitor, &mi) == 0)
                return;
            Centre(mi.Work, r.Right - r.Left, r.Bottom - r.Top, out to);
        }
        if (r.Left == to.Left && r.Top == to.Top && (!sized || (r.Right == to.Right && r.Bottom == to.Bottom)))
            return;
        SetWindowPos(w, IntPtr.Zero, to.Left, to.Top, to.Right - to.Left, to.Bottom - to.Top, (sized ? 0u : 0x0001) | 0x0004 | 0x0010);   // SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE
    }

    /// <summary>
    /// A maximised or minimised window to that monitor, by the place it goes back to when restored (as FancyZones): a
    /// maximised one is restored there and maximised again; a minimised one stays so until it is restored there.
    /// False: it is on that monitor already. <paramref name="screen"/>: the place, on the screen.
    /// </summary>
    private static bool PlaceOn(IntPtr w, IntPtr monitor, out RECT screen)
    {
        screen = default;
        var p = new WINDOWPLACEMENT { length = (uint)sizeof(WINDOWPLACEMENT) };
        if (GetWindowPlacement(w, &p) == 0)
            return false;
        bool zoomed = IsZoomed(w) != 0;
        IntPtr from = zoomed ? MonitorFromWindow(w, 2) : MonitorFromRect(&p.Normal, 2);
        if (from == monitor || !Middle(p.Normal, from, monitor, out RECT to))
            return false;
        screen = to;
        // the place is kept from the work area's corner, not the screen's: apart only with a taskbar on top or at the left
        var mi = new MONITORINFO { cbSize = (uint)sizeof(MONITORINFO) };
        if (GetMonitorInfoW(monitor, &mi) != 0 && (GetWindowLongPtrW(w, GWL_EXSTYLE) & WS_EX_TOOLWINDOW) == 0)
        {
            int dx = mi.Work.Left - mi.Monitor.Left, dy = mi.Work.Top - mi.Monitor.Top;
            to = new RECT { Left = to.Left - dx, Top = to.Top - dy, Right = to.Right - dx, Bottom = to.Bottom - dy };
        }
        p.Normal = to;
        if (zoomed)
        {
            p.flags = 0;
            p.showCmd = SW_SHOWNOACTIVATE;
            SetWindowPlacement(w, &p);
            p.showCmd = SW_SHOWMAXIMIZED;
        }
        SetWindowPlacement(w, &p);
        return true;
    }

    /// <summary>The title bar blinks quickly, as Windows' own when a window asks for attention (a click outside a dialog,
    /// user 2026-12-14), so you see the app is already the one in front.</summary>
    public static void Blink(IntPtr w)
    {
        var f = new FLASHWINFO { cbSize = (uint)sizeof(FLASHWINFO), hwnd = w, dwFlags = FLASHW_CAPTION, uCount = 6, dwTimeout = 65 };
        FlashWindowEx(&f);
    }

    // ---------------------------------------------------------------- Run command

    /// <summary>Runs a command line as a terminal would (cmd.exe), hidden unless asked; null when it started, else why not.</summary>
    public static Process? Run(CommandTarget c, out string? problem)
    {
        problem = null;
        if (string.IsNullOrWhiteSpace(c.Command))
        {
            problem = "No command";
            return null;
        }
        try
        {
            var info = new ProcessStartInfo("cmd.exe", (c.Show ? "/k " : "/c ") + c.Command)
            {
                UseShellExecute = false,
                CreateNoWindow = !c.Show,
                RedirectStandardError = !c.Show,
                WorkingDirectory = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            };
            return Process.Start(info);
        }
        catch (Exception e)
        {
            problem = e.Message;
            return null;
        }
    }

    /// <summary>Runs it for a gesture: a hidden command that fails says so in a notification.</summary>
    public static void RunForGesture(CommandTarget c, string gesture)
    {
        new Thread(() =>
        {
            Process? p = Run(c, out string? problem);
            if (p is null)
            {
                Problem?.Invoke($"{gesture}: the command didn't run", problem ?? "");
                return;
            }
            if (c.Show)
                return;
            string err = "";
            var read = p.StandardError.ReadToEndAsync();
            if (!p.WaitForExit(30_000))
                return;   // still running: a server or a watcher, that's fine
            if (read.Wait(500))
                err = read.Result.Trim();
            if (p.ExitCode != 0)
                Problem?.Invoke($"{gesture}: the command failed", err.Length > 0 ? err : $"It ended with code {p.ExitCode}.");
        }) { IsBackground = true, Name = "Run command" }.Start();
    }

    // ---------------------------------------------------------------- windows

    /// <summary>The desktop or a taskbar: Explorer's windows that are no File Explorer window.</summary>
    private static bool IsShell(IntPtr w)
    {
        if (w == IntPtr.Zero)
            return false;
        Span<char> cls = stackalloc char[64];
        int n = GetClassNameW(w, ref MemoryMarshal.GetReference(cls), 64);
        ReadOnlySpan<char> c = cls[..n];
        return c.SequenceEqual("Progman") || c.SequenceEqual("WorkerW") || c.SequenceEqual("Shell_TrayWnd") || c.SequenceEqual("Shell_SecondaryTrayWnd");
    }

    /// <summary>A terminal: Ctrl+Z there suspends the program that runs, and Ctrl+Y pastes.</summary>
    public static bool IsTerminal(IntPtr w)
    {
        Span<char> cls = stackalloc char[64];
        int n = GetClassNameW(w, ref MemoryMarshal.GetReference(cls), 64);
        ReadOnlySpan<char> c = cls[..n];
        return c.SequenceEqual("CASCADIA_HOSTING_WINDOW_CLASS") || c.SequenceEqual("ConsoleWindowClass") || c.SequenceEqual("mintty")
            || c.SequenceEqual("PuTTY") || c.SequenceEqual("org.wezfurlong.wezterm");
    }

    // Ctrl+Shift+Z is their redo; Ctrl+Y does nothing there or something else (JetBrains, Android Studio: deletes the line)
    private static readonly string[] s_shiftZ =
    {
        "studio64", "idea64", "pycharm64", "webstorm64", "clion64", "rider64", "goland64", "phpstorm64", "rubymine64", "datagrip64", "rustrover64",
        "photoshop", "illustrator", "indesign", "adobe premiere pro", "afterfx", "acrobat", "adobe audition", "blender", "krita", "resolve",
    };

    /// <summary>The keys that redo in that window's app.</summary>
    public static string RedoKeys(IntPtr w) =>
        Array.IndexOf(s_shiftZ, System.IO.Path.GetFileNameWithoutExtension(AppOf(w) ?? "").ToLowerInvariant()) >= 0 ? "Ctrl+Shift+Z" : "Ctrl+Y";

    private static bool IsCoreWindow(IntPtr w)
    {
        Span<char> cls = stackalloc char[64];
        int n = GetClassNameW(w, ref MemoryMarshal.GetReference(cls), 64);
        return cls[..n].SequenceEqual("Windows.UI.Core.CoreWindow");
    }

    private static bool IsFrame(IntPtr w)
    {
        Span<char> cls = stackalloc char[64];
        int n = GetClassNameW(w, ref MemoryMarshal.GetReference(cls), 64);
        return cls[..n].SequenceEqual("ApplicationFrameWindow");
    }

    /// <summary>The window's app: a Store app's id, else its program's path; null for none (no access, no window).</summary>
    public static string? AppOf(IntPtr w)
    {
        Span<char> cls = stackalloc char[64];
        int n = GetClassNameW(w, ref MemoryMarshal.GetReference(cls), 64);
        if (cls[..n].SequenceEqual("ApplicationFrameWindow"))
        {
            // a Store app's frame: the app is in its CoreWindow
            IntPtr core = FindWindowExW(w, IntPtr.Zero, "Windows.UI.Core.CoreWindow", null);
            return core != IntPtr.Zero ? ProcessApp(core) : null;
        }
        return ProcessApp(w);
    }

    private static string? ProcessApp(IntPtr w)
    {
        GetWindowThreadProcessId(w, out uint pid);
        IntPtr p = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, 0, pid);
        if (p == IntPtr.Zero)
            return null;
        try
        {
            char* buf = stackalloc char[1024];
            uint len = 1024;
            if (GetApplicationUserModelId(p, ref len, buf) == 0)
                return new string(buf, 0, (int)Math.Max(0, len - 1));
            len = 1024;
            return QueryFullProcessImageNameW(p, 0, buf, ref len) != 0 ? new string(buf, 0, (int)len) : null;
        }
        finally
        {
            CloseHandle(p);
        }
    }

    private static bool Is(IntPtr w, AppTarget t)
    {
        if (w == IntPtr.Zero)
            return false;
        string? app = AppOf(Root(w));
        return app is not null && string.Equals(app, t.Aumid ?? t.Exe, StringComparison.OrdinalIgnoreCase);
    }

    private static IntPtr FirstWindow(AppTarget t)
    {
        foreach (IntPtr w in Windows(t))
            return w;
        return IntPtr.Zero;
    }

    private static List<IntPtr> Windows(AppTarget t)
    {
        var all = new List<IntPtr>();
        foreach (IntPtr w in AppWindows())
            if (Is(w, t))
                all.Add(w);
        return all;
    }

    /// <summary>The windows on the taskbar, front first: visible, with a title, not owned, not cloaked by their app.</summary>
    public static List<IntPtr> AppWindows()
    {
        var list = new List<IntPtr>();
        GCHandle h = GCHandle.Alloc(list);
        try
        {
            EnumWindows(&Each, GCHandle.ToIntPtr(h));
        }
        finally
        {
            h.Free();
        }
        return list;
    }

    [UnmanagedCallersOnly]
    private static int Each(IntPtr w, IntPtr state)
    {
        if (IsWindowVisible(w) == 0 || GetWindow(w, GW_OWNER) != IntPtr.Zero || GetWindowTextLengthW(w) == 0 || IsShell(w))
            return 1;
        if ((GetWindowLongPtrW(w, GWL_EXSTYLE) & WS_EX_TOOLWINDOW) != 0)
            return 1;
        int cloaked = 0;
        if (DwmGetWindowAttribute(w, DWMWA_CLOAKED, &cloaked, 4) == 0 && cloaked != 0)
            return 1;   // on another virtual desktop (bringing it forward would switch desktops), or a suspended Store app's frame
        ((List<IntPtr>)GCHandle.FromIntPtr(state).Target!).Add(w);
        return 1;
    }

    private static IntPtr Root(IntPtr w) => w == IntPtr.Zero ? w : GetAncestor(w, GA_ROOTOWNER);

    // ---------------------------------------------------------------- Win32

    private const int SW_MINIMIZE = 6, SW_RESTORE = 9, SW_SHOWNORMAL = 1, SW_SHOWMAXIMIZED = 3, SW_SHOWNOACTIVATE = 4;
    private const uint FLASHW_ALL = 3, FLASHW_CAPTION = 1, GW_OWNER = 4, GA_ROOTOWNER = 3, PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;
    private const int GWL_STYLE = -16, GWL_EXSTYLE = -20, DWMWA_CLOAKED = 14;
    private const long WS_EX_TOOLWINDOW = 0x80, WS_THICKFRAME = 0x40000;

    [StructLayout(LayoutKind.Sequential)]
    private struct FLASHWINFO
    {
        public uint cbSize;
        public IntPtr hwnd;
        public uint dwFlags, uCount, dwTimeout;
    }

    [LibraryImport("user32.dll")]
    private static partial int EnumWindows(delegate* unmanaged<IntPtr, IntPtr, int> callback, IntPtr state);

    [LibraryImport("user32.dll")]
    private static partial int IsWindowVisible(IntPtr w);

    [LibraryImport("user32.dll")]
    private static partial int IsIconic(IntPtr w);

    [LibraryImport("user32.dll")]
    private static partial int IsZoomed(IntPtr w);

    private struct PT { public int X, Y; }

    private struct RECT { public int Left, Top, Right, Bottom; }

    private struct MONITORINFO { public uint cbSize; public RECT Monitor, Work; public uint Flags; }

    private struct WINDOWPLACEMENT { public uint length, flags; public int showCmd; public PT Min, Max; public RECT Normal; }

    [LibraryImport("user32.dll")]
    private static partial int GetWindowPlacement(IntPtr w, WINDOWPLACEMENT* p);

    [LibraryImport("user32.dll")]
    private static partial int SetWindowPlacement(IntPtr w, WINDOWPLACEMENT* p);

    [LibraryImport("user32.dll")]
    private static partial IntPtr MonitorFromRect(RECT* r, uint flags);

    [LibraryImport("shcore.dll")]
    private static partial int GetDpiForMonitor(IntPtr monitor, int type, out uint x, out uint y);

    private const int SM_CMONITORS = 80;

    [LibraryImport("user32.dll")]
    private static partial int GetSystemMetrics(int index);

    [LibraryImport("user32.dll")]
    private static partial int GetCursorPos(out PT p);

    [LibraryImport("user32.dll")]
    private static partial IntPtr MonitorFromPoint(PT p, uint flags);

    [LibraryImport("user32.dll")]
    private static partial IntPtr MonitorFromWindow(IntPtr w, uint flags);

    [LibraryImport("user32.dll")]
    private static partial int GetMonitorInfoW(IntPtr m, MONITORINFO* info);

    [LibraryImport("user32.dll")]
    private static partial int GetWindowRect(IntPtr w, out RECT r);

    [LibraryImport("user32.dll")]
    private static partial int SetWindowPos(IntPtr w, IntPtr after, int x, int y, int cx, int cy, uint flags);

    [LibraryImport("user32.dll")]
    private static partial int IsWindow(IntPtr w);

    [LibraryImport("user32.dll")]
    private static partial IntPtr GetWindow(IntPtr w, uint cmd);

    [LibraryImport("user32.dll")]
    private static partial IntPtr GetAncestor(IntPtr w, uint flags);

    [LibraryImport("user32.dll")]
    private static partial int GetWindowTextLengthW(IntPtr w);

    [LibraryImport("user32.dll")]
    private static partial long GetWindowLongPtrW(IntPtr w, int index);

    [LibraryImport("user32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int GetClassNameW(IntPtr w, ref char name, int max);

    [LibraryImport("user32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial IntPtr FindWindowExW(IntPtr parent, IntPtr after, string cls, string? title);

    [LibraryImport("user32.dll")]
    private static partial uint GetWindowThreadProcessId(IntPtr w, out uint pid);

    [LibraryImport("user32.dll")]
    public static partial IntPtr GetForegroundWindow();

    [LibraryImport("user32.dll")]
    private static partial int SetForegroundWindow(IntPtr w);

    [LibraryImport("user32.dll")]
    private static partial int BringWindowToTop(IntPtr w);

    [LibraryImport("user32.dll")]
    private static partial int ShowWindow(IntPtr w, int cmd);

    [LibraryImport("user32.dll")]
    private static partial void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);

    [LibraryImport("user32.dll")]
    private static partial int AttachThreadInput(uint from, uint to, int attach);

    [LibraryImport("user32.dll")]
    private static partial int FlashWindowEx(FLASHWINFO* info);

    [LibraryImport("kernel32.dll")]
    private static partial uint GetCurrentThreadId();

    [LibraryImport("kernel32.dll")]
    private static partial IntPtr OpenProcess(uint access, int inherit, uint pid);

    [LibraryImport("kernel32.dll")]
    private static partial int CloseHandle(IntPtr h);

    [LibraryImport("kernel32.dll")]
    private static partial int QueryFullProcessImageNameW(IntPtr p, uint flags, char* name, ref uint size);

    [LibraryImport("kernel32.dll")]
    private static partial int GetApplicationUserModelId(IntPtr p, ref uint length, char* id);

    [LibraryImport("dwmapi.dll")]
    private static partial int DwmGetWindowAttribute(IntPtr w, int attribute, void* value, int size);

    private const uint EVENT_OBJECT_SHOW = 0x8002, WINEVENT_OUTOFCONTEXT = 0, WINEVENT_SKIPOWNPROCESS = 2, GA_ROOT = 2;
    private const uint SEE_MASK_HMONITOR = 0x00200000, SEE_MASK_FLAG_NO_UI = 0x00000400;

    [StructLayout(LayoutKind.Sequential)]
    private struct SHELLEXECUTEINFOW
    {
        public uint cbSize, fMask;
        public IntPtr hwnd;
        public char* lpVerb, lpFile, lpParameters, lpDirectory;
        public int nShow;
        public IntPtr hInstApp, lpIDList;
        public char* lpClass;
        public IntPtr hkeyClass;
        public uint dwHotKey;
        public IntPtr hMonitor, hProcess;   // hMonitor shares its place with hIcon
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MSG
    {
        public IntPtr hwnd;
        public uint message;
        public IntPtr wParam, lParam;
        public uint time;
        public int x, y;
    }

    [LibraryImport("shell32.dll", SetLastError = true)]
    private static partial int ShellExecuteExW(SHELLEXECUTEINFOW* info);

    [LibraryImport("user32.dll")]
    private static partial IntPtr SetWinEventHook(uint min, uint max, IntPtr module, delegate* unmanaged<IntPtr, uint, IntPtr, int, int, uint, uint, void> callback, uint pid, uint thread, uint flags);

    [LibraryImport("user32.dll")]
    private static partial int UnhookWinEvent(IntPtr hook);

    [LibraryImport("user32.dll")]
    private static partial uint MsgWaitForMultipleObjects(uint count, IntPtr handles, int waitAll, uint ms, uint wake);

    [LibraryImport("user32.dll")]
    private static partial int PeekMessageW(MSG* msg, IntPtr w, uint min, uint max, uint remove);

    [LibraryImport("user32.dll")]
    private static partial int TranslateMessage(MSG* msg);

    [LibraryImport("user32.dll")]
    private static partial IntPtr DispatchMessageW(MSG* msg);
}
