using System;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

namespace CuttingBoard.Agent;

/// <summary>
/// Profiles (the Zones page): the app in front picks what the trackpad does. A usual profile has its own zones. A game
/// profile has none: CuttingBoard gets out of the way, so the game gets Windows' own clicks from the trackpad (no mouse
/// hook and no touch input: no held back click, gesture or number pad), and Windows' right-click zone becomes the whole
/// bottom of the trackpad, for the thumb: the middle finger moves the pointer, a thumb press is the right button, an index
/// press higher up the left one (tried 2026-12-15; with CuttingBoard listening, a press with two fingers down froze the
/// pointer and was sent again by it). The user's own zone size comes back after; it is kept in a file meanwhile, so an
/// agent that was ended in a game puts it back at its next start.
/// Runs on the input thread; the zone is set on a thread of its own (Windows tells every window about it).
/// </summary>
internal static unsafe partial class Profiles
{
    private static Settings.Profile[] s_profiles = Array.Empty<Settings.Profile>();
    private static Settings.Profile? s_now;   // null: Default
    private static Settings.Profile? s_try;   // the game profile open on the Zones page: it runs while the settings app's window is in front, to try it
    private static uint s_tryPid;
    private static IntPtr s_event;
    private static Action? s_changed;

    /// <summary>A game profile runs: nothing else of CuttingBoard's listens.</summary>
    public static bool Game => s_now is { Game: true };

    /// <summary>The profile that runs, by name ("" Default).</summary>
    public static string Now => s_now?.Name ?? "";

    /// <summary>Reads the settings and looks at the app in front. <paramref name="changed"/>: called when another profile runs.
    /// Game profiles run whether or not zones are on; the others are only zones.</summary>
    public static void Read(Action changed)
    {
        s_changed = changed;
        bool zones = Zones.Enabled;
        s_profiles = Settings.Profiles.FindAll(p => p.Game ? p.On : zones).ToArray();
        string[] t = Settings.Get(Settings.ProfileTry, "").Split(',', 2);   // the app's process, the profile
        s_try = t.Length == 2 && uint.TryParse(t[0], out s_tryPid) ? Settings.Profiles.Find(p => p.Name == t[1]) : null;
        bool any = s_profiles.Length > 0 || s_try is not null;
        if (any && s_event == IntPtr.Zero)
            s_event = SetWinEventHook(EVENT_SYSTEM_FOREGROUND, EVENT_SYSTEM_FOREGROUND, IntPtr.Zero, &Front, 0, 0, WINEVENT_OUTOFCONTEXT);
        else if (!any && s_event != IntPtr.Zero)
        {
            UnhookWinEvent(s_event);
            s_event = IntPtr.Zero;
        }
        Watching = any;
        s_window = IntPtr.Zero;   // the profiles may have changed: look at the window in front anew
        Check();
        if (!Game)
            Zone();   // put back what an agent ended in a game left behind
    }

    [UnmanagedCallersOnly]
    private static void Front(IntPtr hook, uint ev, IntPtr w, int obj, int child, uint thread, uint time)
    {
        try
        {
            Check();
        }
        catch
        {
        }
    }

    /// <summary>Some profile may run: <see cref="Check"/> is to be called a few times a second.</summary>
    public static bool Watching { get; private set; }

    private static IntPtr s_window;   // the window in front as last looked at

    /// <summary>The window in front, when it is another than before. Called as Windows says the front changed, and on a
    /// timer: while the front changes (a desktop switch, a game starting) Windows still names the old window or none, and
    /// says nothing more after, so the profile stayed off with its window in front (found 2026-12-15).</summary>
    public static void Check()
    {
        IntPtr w = Native.GetForegroundWindow();
        if (w == IntPtr.Zero || w == s_window)
            return;   // none: between two windows
        s_window = w;
        Look(w);
    }

    private static void Look(IntPtr w)
    {
        Settings.Profile? p = (s_profiles.Length > 0 || s_try is not null) && w != IntPtr.Zero ? Match(w) : null;
        if (p == s_now)
            return;
        bool game = Game;
        s_now = p;
        Gestures.Log($"profile: {p?.Name ?? "Default"}{(Game ? ", CuttingBoard rests" : "")}");
        if (game || Game)
            Zone();
        s_changed?.Invoke();
    }

    /// <summary>The profile this window's app is of: a Store app by its id, a program by its file's name (a game's folder
    /// changes with updates, and a protected one may not say its path).</summary>
    private static Settings.Profile? Match(IntPtr w)
    {
        GetWindowThreadProcessId(w, out uint pid);
        if (s_try is not null && pid == s_tryPid)
            return s_try;
        string? app = Launcher.AppOf(w);
        if (app is null)
        {
            try
            {
                using var p = System.Diagnostics.Process.GetProcessById((int)pid);
                app = p.ProcessName + ".exe";
            }
            catch
            {
                return null;
            }
        }
        return Array.Find(s_profiles, p => string.Equals(Path.GetFileName(app), Path.GetFileName(p.Id), StringComparison.OrdinalIgnoreCase));
    }

    // ---------------------------------------------------------------- Windows' right-click zone

    private static readonly string BeforePath = Path.Combine(Settings.Folder, "right-click-zone.txt");
    private static readonly object s_zoneLock = new();

    private static void Zone()
    {
        ThreadPool.QueueUserWorkItem(_ =>
        {
            lock (s_zoneLock)
                SetZone(Game, s_now?.RightClickHeight ?? 0);   // as it is when it runs: the last one counts
        });
    }

    /// <summary>The agent ends: the user's own size back.</summary>
    public static void Leave()
    {
        lock (s_zoneLock)
            SetZone(false, 0);
    }

    private static void SetZone(bool on, int height)
    {
        try
        {
            bool kept = File.Exists(BeforePath);
            if (on == kept || (on && height <= 0))
                return;   // as it should be, or left to Windows
            TOUCHPAD_PARAMETERS p = new() { Version = 1 };
            if (!SystemParametersInfoW(SPI_GETTOUCHPADPARAMETERS, (uint)sizeof(TOUCHPAD_PARAMETERS), &p, 0))
            {
                Gestures.Log($"profile: this Windows doesn't give the right-click zone (error {Marshal.GetLastPInvokeError()})");
                return;
            }
            if (on)
            {
                File.WriteAllText(BeforePath, string.Create(CultureInfo.InvariantCulture, $"{p.ZoneWidth} {p.ZoneHeight} {height}"));
                (p.ZoneWidth, p.ZoneHeight) = (100, (uint)height);
            }
            else
            {
                string[] was = File.ReadAllText(BeforePath).Split(' ');
                File.Delete(BeforePath);
                // another size by now: the user picked it in Windows' settings meanwhile, so it stays
                if (was.Length != 3 || p.ZoneWidth != 100 || p.ZoneHeight != uint.Parse(was[2], CultureInfo.InvariantCulture))
                    return;
                (p.ZoneWidth, p.ZoneHeight) = (uint.Parse(was[0], CultureInfo.InvariantCulture), uint.Parse(was[1], CultureInfo.InvariantCulture));
            }
            bool ok = SystemParametersInfoW(SPI_SETTOUCHPADPARAMETERS, (uint)sizeof(TOUCHPAD_PARAMETERS), &p, SPIF_UPDATEINIFILE | SPIF_SENDCHANGE);
            Gestures.Log($"profile: right-click zone {p.ZoneWidth} x {p.ZoneHeight} %{(ok ? "" : $", failed (error {Marshal.GetLastPInvokeError()})")}");
        }
        catch (Exception e)
        {
            Gestures.Log("profile: right-click zone: " + e.Message);
        }
    }

    private const uint SPI_GETTOUCHPADPARAMETERS = 0xAE, SPI_SETTOUCHPADPARAMETERS = 0xAF, SPIF_UPDATEINIFILE = 1, SPIF_SENDCHANGE = 2;
    private const uint EVENT_SYSTEM_FOREGROUND = 3, WINEVENT_OUTOFCONTEXT = 0;

    /// <summary>TOUCHPAD_PARAMETERS, its two runs of one-bit flags as a whole number each; the zone in percent.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct TOUCHPAD_PARAMETERS
    {
        public uint Version, MaxContacts, Legacy, State, Options, Sensitivity, CursorSpeed, Feedback, ClickForce, ZoneWidth, ZoneHeight;
    }

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SystemParametersInfoW(uint action, uint size, TOUCHPAD_PARAMETERS* p, uint flags);

    [LibraryImport("user32.dll")]
    private static partial uint GetWindowThreadProcessId(IntPtr w, out uint pid);

    [LibraryImport("user32.dll")]
    private static partial IntPtr SetWinEventHook(uint min, uint max, IntPtr module, delegate* unmanaged<IntPtr, uint, IntPtr, int, int, uint, uint, void> callback, uint pid, uint thread, uint flags);

    [LibraryImport("user32.dll")]
    private static partial int UnhookWinEvent(IntPtr hook);
}
