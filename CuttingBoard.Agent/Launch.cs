using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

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
    public static readonly AppTarget Calculator = new(AppsFolder + "Microsoft.WindowsCalculator_8wekyb3d8bbwe!App", "", "", "Minimise", "Calculator");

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
        return new AppTarget(p[0], p[1], p[2], Array.IndexOf(Fronts, p[3]) >= 0 ? p[3] : "Minimise", p[4]);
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

    // ---------------------------------------------------------------- Open app

    /// <summary>Opens the target, or brings its window to the front; in front already: minimises, opens another or blinks.</summary>
    public static void Open(AppTarget t)
    {
        if (!t.IsApp)
        {
            Start(t.Launch, null, t.Name);
            return;
        }
        string key = t.Format();
        IntPtr front = GetForegroundWindow();
        IntPtr mine = IntPtr.Zero;
        lock (s_lock)
            if (s_opened.TryGetValue(key, out IntPtr w) && IsWindow(w) != 0 && Is(w, t))
                mine = w;
        if (mine == IntPtr.Zero && t.Args.Length == 0)
            mine = Is(front, t) ? front : FirstWindow(t);
        if (mine == IntPtr.Zero)
        {
            StartAndRemember(t, key);
            return;
        }
        if (Root(front) == mine)
        {
            switch (t.Front)
            {
                case "New window":
                    StartAndRemember(t, key);
                    break;
                case "Blink":
                    Blink(mine);
                    break;
                default:
                    ShowWindow(mine, SW_MINIMIZE);
                    break;
            }
            return;
        }
        ToFront(mine);
    }

    private static void StartAndRemember(AppTarget t, string key)
    {
        var before = new HashSet<IntPtr>(Windows(t));
        if (!(t.Aumid is not null ? Start(t.Launch, t.Args, t.Name) : Start(t.Exe, t.Args, t.Name)))
            return;
        // the window it opens: new, of this app, within a few seconds (an editor already running opens it in its own process)
        new Thread(() =>
        {
            for (int i = 0; i < 40; i++)
            {
                Thread.Sleep(150);
                foreach (IntPtr w in Windows(t))
                    if (!before.Contains(w))
                    {
                        lock (s_lock)
                            s_opened[key] = w;
                        return;
                    }
            }
        }) { IsBackground = true, Name = "Open app" }.Start();
    }

    private static bool Start(string file, string? args, string name)
    {
        IntPtr r = ShellExecuteW(IntPtr.Zero, null, file, string.IsNullOrWhiteSpace(args) ? null : args, null, SW_SHOWNORMAL);
        if ((long)r > 32)
            return true;
        Problem?.Invoke($"Couldn't open {name}", (long)r is 2 or 3 ? "It isn't there any more. Pick it again on the Gestures page." : $"Windows said no (code {(long)r}).");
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
    }

    /// <summary>The title bar and taskbar button flash three times, so you see the app is the one in front.</summary>
    public static void Blink(IntPtr w)
    {
        var f = new FLASHWINFO { cbSize = (uint)sizeof(FLASHWINFO), hwnd = w, dwFlags = FLASHW_ALL, uCount = 3, dwTimeout = 0 };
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
        if (IsWindowVisible(w) == 0 || GetWindow(w, GW_OWNER) != IntPtr.Zero || GetWindowTextLengthW(w) == 0)
            return 1;
        if ((GetWindowLongPtrW(w, GWL_EXSTYLE) & WS_EX_TOOLWINDOW) != 0)
            return 1;
        int cloaked = 0;
        if (DwmGetWindowAttribute(w, DWMWA_CLOAKED, &cloaked, 4) == 0 && (cloaked & DWM_CLOAKED_APP) != 0)
            return 1;   // a Store app's frame left over while it is suspended
        ((List<IntPtr>)GCHandle.FromIntPtr(state).Target!).Add(w);
        return 1;
    }

    private static IntPtr Root(IntPtr w) => w == IntPtr.Zero ? w : GetAncestor(w, GA_ROOTOWNER);

    // ---------------------------------------------------------------- Win32

    private const int SW_MINIMIZE = 6, SW_RESTORE = 9, SW_SHOWNORMAL = 1;
    private const uint FLASHW_ALL = 3, GW_OWNER = 4, GA_ROOTOWNER = 3, PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;
    private const int GWL_EXSTYLE = -20, DWMWA_CLOAKED = 14, DWM_CLOAKED_APP = 1;
    private const long WS_EX_TOOLWINDOW = 0x80;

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

    [LibraryImport("shell32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial IntPtr ShellExecuteW(IntPtr hwnd, string? verb, string file, string? args, string? dir, int show);
}
