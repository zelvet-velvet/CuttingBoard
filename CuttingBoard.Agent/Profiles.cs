using System;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

namespace CuttingBoard.Agent;

/// <summary>
/// Profiles (the Zones page): the app in front picks what the trackpad does. A usual profile has its own zones. In a game
/// profile CuttingBoard gets out of the way, so the game gets Windows' own clicks from the trackpad (no mouse hook and no
/// touch input: no held back click, gesture or number pad). In any profile a Right click zone is Windows' own right-click
/// zone, set to it while the profile runs; in a game the whole bottom of the trackpad, say, for the thumb: the middle finger moves the pointer, a thumb press is the right button, an index
/// press higher up the left one (tried 2026-12-15; with CuttingBoard listening, a press with two fingers down froze the
/// pointer and was sent again by it). The user's own zone size comes back after; it is kept in a file meanwhile, so an
/// agent that was ended in a game puts it back at its next start.
/// Runs on the input thread; the zone is set on a thread of its own (Windows tells every window about it).
/// </summary>
internal static unsafe partial class Profiles
{
    private static Settings.Profile[] s_profiles = Array.Empty<Settings.Profile>();
    private static Settings.Profile? s_now;   // null: Default
    private static Settings.Profile? s_base;  // the normal profile picked to run everywhere else (null: Default)
    private static Settings.Profile? s_try;   // the game profile open on the Zones page: it runs while the settings app's window is in front, to try it
    private static uint s_tryPid;
    private static IntPtr s_event;
    private static Action? s_changed;

    /// <summary>A game profile runs: nothing else of CuttingBoard's listens.</summary>
    public static bool Game => s_now is { Game: true };

    // each profile's Right click zone, as Windows' area ("" Default); an app's and Default's only while zones are on
    private static System.Collections.Generic.Dictionary<string, Settings.RightArea> s_areas = new();

    /// <summary>The right-click area that holds now: the running profile's Right click zone, or as set in Windows.</summary>
    public static Settings.RightArea Area => s_areas.TryGetValue(Now, out var a) ? a : Settings.RightArea.Windows;

    /// <summary>It isn't in Windows' corner: the mouse hook makes left clicks of the presses beside it.</summary>
    public static bool AreaMoved => Area.Own && !Area.InCorner;

    /// <summary>The running profile is tried on the Zones page, not in its game.</summary>
    public static bool Trying => s_wasTrying;
    private static bool s_inGame, s_wasTrying;

    /// <summary>The profile that runs, by name ("" Default).</summary>
    public static string Now => s_now?.Name ?? "";

    /// <summary>Reads the settings and looks at the app in front. <paramref name="changed"/>: called when another profile runs.
    /// Nothing runs while zones are off (the page's and the Overview's switch), a game's profile neither.</summary>
    public static void Read(Action changed)
    {
        s_changed = changed;
        bool zones = Zones.Enabled;
        Settings.MoveRightClicks();
        s_areas = new();
        foreach (Settings.Zone z in Settings.Zones)
            if (z.Action == Settings.RightClickAction && zones)
                s_areas.TryAdd(z.Profile, Settings.AreaOf(z));
        // the page's Zones switch is every profile's (a game's too, since Game mode, 2026-12-15); one app's: its own On
        s_profiles = zones ? Settings.Profiles.FindAll(p => !p.Normal && p.On).ToArray() : Array.Empty<Settings.Profile>();
        string b = Settings.BaseProfile;
        s_base = zones && b.Length > 0 ? Settings.Profiles.Find(p => p.Name == b) : null;
        string[] t = Settings.Get(Settings.ProfileTry, "").Split(',', 2);   // the app's process, the profile
        s_try = zones && t.Length == 2 && uint.TryParse(t[0], out s_tryPid) ? Settings.Profiles.Find(p => p.Name == t[1] && p.On) : null;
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
        Zone();   // also puts back what an agent ended meanwhile left behind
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
        Settings.Profile? m = (s_profiles.Length > 0 || s_try is not null) && w != IntPtr.Zero ? Match(w) : null;
        // from its page straight into its game: the same profile, but its zones run now
        bool trying = m is not null && m == s_try && !s_inGame;
        Settings.Profile? p = m ?? s_base;   // no app's: the normal one picked, or Default
        if (p == s_now && trying == s_wasTrying)
            return;
        s_wasTrying = trying;
        s_now = p;
        Gestures.Log($"profile: {p?.Name ?? "Default"}{(Game ? ", CuttingBoard rests" : "")}");
        Zone();
        s_changed?.Invoke();
    }

    /// <summary>The profile this window's app is of: a Store app by its id, a program by its file's name (a game's folder
    /// changes with updates, and a protected one may not say its path).</summary>
    private static Settings.Profile? Match(IntPtr w)
    {
        GetWindowThreadProcessId(w, out uint pid);
        s_inGame = !(s_try is not null && pid == s_tryPid);
        if (!s_inGame)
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
            {
                try
                {
                    File.WriteAllText(Settings.ProfileNowPath, Now);
                }
                catch
                {
                }
                SetZone(Area);
            }   // as it is when it runs: the last one counts
        });
    }

    /// <summary>The agent ends: the user's own size back.</summary>
    public static void Leave()
    {
        lock (s_zoneLock)
            SetZone(Settings.RightArea.Windows);
    }

    /// <summary>Windows' right-click area to this size; not <see cref="Settings.RightArea.Own"/>: back to the user's.</summary>
    private static void SetZone(Settings.RightArea to)
    {
        try
        {
            // what it was before, and what it was set to: "width height setWidth setHeight" (a first version left the third out: 100)
            string[] was = File.Exists(BeforePath) ? File.ReadAllText(BeforePath).Split(' ') : Array.Empty<string>();
            if (was.Length == 3)
                was = new[] { was[0], was[1], "100", was[2] };
            uint[] kept = was.Length == 4 ? Array.ConvertAll(was, v => uint.Parse(v, CultureInfo.InvariantCulture)) : Array.Empty<uint>();
            bool set = kept.Length == 4;
            if (to.Own ? set && kept[2] == to.BoxW && kept[3] == to.BoxH : !set)
                return;   // as it should be
            TOUCHPAD_PARAMETERS p = new() { Version = 1 };
            if (!SystemParametersInfoW(SPI_GETTOUCHPADPARAMETERS, (uint)sizeof(TOUCHPAD_PARAMETERS), &p, 0))
            {
                Gestures.Log($"profile: this Windows doesn't give the right-click zone (error {Marshal.GetLastPInvokeError()})");
                return;
            }
            // another size than was set: the user picked it in Windows' settings meanwhile, so that is their own now
            if (set && (p.ZoneWidth != kept[2] || p.ZoneHeight != kept[3]))
                (kept[0], kept[1]) = (p.ZoneWidth, p.ZoneHeight);
            if (to.Own)
            {
                var (w, h) = set ? (kept[0], kept[1]) : (p.ZoneWidth, p.ZoneHeight);
                File.WriteAllText(BeforePath, string.Create(CultureInfo.InvariantCulture, $"{w} {h} {to.BoxW} {to.BoxH}"));
                (p.ZoneWidth, p.ZoneHeight) = ((uint)to.BoxW, (uint)to.BoxH);
            }
            else
            {
                File.Delete(BeforePath);
                (p.ZoneWidth, p.ZoneHeight) = (kept[0], kept[1]);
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
