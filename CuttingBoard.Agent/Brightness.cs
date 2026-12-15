using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace CuttingBoard.Agent;

/// <summary>
/// The brightness of the screen the pointer is on (Brightness slide). The laptop's own screen through its driver
/// (\\.\LCD, at once, no admin); an external one over its cable (DDC/CI, about 60 ms a change, so only the newest goes
/// out: measured on a ViewSonic VA2405, 2026-12-14). An external screen that doesn't answer can't be set. On a thread of
/// its own: the input thread only says how far.
/// </summary>
internal static unsafe partial class Brightness
{
    private static readonly object s_lock = new();
    private static readonly AutoResetEvent s_wake = new(false);
    private static Thread? s_thread;
    private static Media.State s_state;
    private static bool s_begin, s_end;
    private static IntPtr s_monitor;
    private static double s_from, s_to, s_moved;   // percent

    public static void Begin(IntPtr monitor)
    {
        lock (s_lock)
            (s_state, s_begin, s_end, s_moved, s_monitor) = (Media.State.Looking, true, false, 0, monitor);
        if (s_thread is null)
        {
            s_thread = new Thread(Run) { IsBackground = true, Name = "CuttingBoard brightness" };
            s_thread.Start();
        }
        s_wake.Set();
    }

    /// <summary>Brighter (or darker) by this many percent.</summary>
    public static void Move(double percent)
    {
        lock (s_lock)
        {
            if (s_state != Media.State.Found)
            {
                s_moved += percent;
                return;
            }
            s_to = Math.Clamp(s_to + percent, 0, 100);
        }
        s_wake.Set();
    }

    /// <summary>The fingers lifted: what it is now is kept.</summary>
    public static void End()
    {
        lock (s_lock)
            s_end = true;
        s_wake.Set();
    }

    public static (Media.State State, double At, double From) Now
    {
        get
        {
            lock (s_lock)
                return (s_state, s_to, s_from);
        }
    }

    private static void Run()
    {
        IntPtr lcd = IntPtr.Zero, ddc = IntPtr.Zero;
        uint lo = 0, hi = 100;
        int sent = -1;
        byte* b = stackalloc byte[3];   // once: room taken inside the loop would never be given back
        while (true)
        {
            s_wake.WaitOne();
            try
            {
                bool begin;
                IntPtr monitor;
                lock (s_lock)
                    (begin, s_begin, monitor) = (s_begin, false, s_monitor);
                if (begin)
                {
                    Close(ref lcd, ref ddc);
                    double at = -1;
                    if (IsInternal(monitor))
                    {
                        lcd = Native.CreateFile(@"\\.\LCD", Native.GENERIC_READ | Native.GENERIC_WRITE, Native.FILE_SHARE_READ | Native.FILE_SHARE_WRITE, IntPtr.Zero, Native.OPEN_EXISTING, 0, IntPtr.Zero);
                        uint n;
                        if (lcd != Native.INVALID_HANDLE_VALUE && Native.DeviceIoControl(lcd, QueryBrightness, null, 0, b, 3, &n, IntPtr.Zero))
                            at = OnBattery ? b[2] : b[1];
                        (lo, hi) = (0, 100);
                    }
                    else
                    {
                        PHYSICAL_MONITOR p;
                        uint cur;
                        if (GetPhysicalMonitorsFromHMONITOR(monitor, 1, &p) != 0)
                        {
                            ddc = p.Handle;
                            if (GetMonitorBrightness(ddc, out lo, out cur, out hi) != 0 && hi > lo)
                                at = (cur - lo) * 100.0 / (hi - lo);
                        }
                    }
                    lock (s_lock)
                    {
                        if (s_begin)
                            continue;   // another one began meanwhile (its wake is on its way)
                        if (at < 0)
                            s_state = Media.State.None;
                        else
                        {
                            s_from = at;
                            s_to = Math.Clamp(at + s_moved, 0, 100);
                            s_state = Media.State.Found;
                        }
                    }
                    sent = (int)Math.Round(at);
                    if (at < 0)
                        Gestures.Log("brightness: this screen can't be set");
                }
                while (true)
                {
                    int to;
                    lock (s_lock)
                    {
                        if (s_begin || s_state != Media.State.Found)
                            break;
                        to = (int)Math.Round(s_to);
                    }
                    if (to == sent)
                        break;
                    if (lcd != IntPtr.Zero)
                    {
                        (b[0], b[1], b[2]) = (3, (byte)to, (byte)to);   // plugged in and on battery
                        uint n;
                        Native.DeviceIoControl(lcd, SetBrightness, b, 3, null, 0, &n, IntPtr.Zero);
                    }
                    else
                        SetMonitorBrightness(ddc, lo + (uint)Math.Round(to * (hi - lo) / 100.0));
                    sent = to;
                }
                bool end;
                lock (s_lock)
                    (end, s_end) = (s_end && !s_begin, s_end && s_begin);
                if (!end)
                    continue;
                if (lcd != IntPtr.Zero && sent >= 0)
                    Keep((uint)sent);
                Close(ref lcd, ref ddc);
            }
            catch (Exception e)
            {
                Gestures.Log("brightness: " + e.Message);
            }
        }
    }

    /// <summary>Into Windows' power plan too, as its own slider does: else the old value comes back after sleep.</summary>
    private static void Keep(uint percent)
    {
        if (PowerGetActiveScheme(IntPtr.Zero, out Guid* scheme) != 0)
            return;
        Guid video = new("7516b95f-f776-4464-8c53-06167f40cc99"), level = new("aded5e82-b909-4619-9949-f5d71dac0bcb");
        if (OnBattery)
            PowerWriteDCValueIndex(IntPtr.Zero, scheme, &video, &level, percent);
        else
            PowerWriteACValueIndex(IntPtr.Zero, scheme, &video, &level, percent);
        PowerSetActiveScheme(IntPtr.Zero, scheme);
        LocalFree((IntPtr)scheme);
    }

    private static void Close(ref IntPtr lcd, ref IntPtr ddc)
    {
        if (lcd != IntPtr.Zero && lcd != Native.INVALID_HANDLE_VALUE)
            Native.CloseHandle(lcd);
        if (ddc != IntPtr.Zero)
            DestroyPhysicalMonitor(ddc);
        lcd = ddc = IntPtr.Zero;
    }

    private static bool OnBattery
    {
        get
        {
            byte* s = stackalloc byte[12];
            return GetSystemPowerStatus(s) != 0 && s[0] == 0;
        }
    }

    /// <summary>The laptop's own screen: Windows says how each one is connected.</summary>
    private static bool IsInternal(IntPtr monitor)
    {
        byte* info = stackalloc byte[104];   // MONITORINFOEXW: the device's name from 40
        *(uint*)info = 104;
        if (GetMonitorInfoW(monitor, info) == 0)
            return false;
        var device = new ReadOnlySpan<char>(info + 40, 32);
        const int pathSize = 72, modeSize = 64;
        if (GetDisplayConfigBufferSizes(2, out uint paths, out uint modes) != 0 || paths == 0)   // QDC_ONLY_ACTIVE_PATHS
            return false;
        var p = new byte[paths * pathSize];
        var m = new byte[Math.Max(1, modes) * modeSize];
        fixed (byte* pp = p)
        fixed (byte* mm = m)
        {
            if (QueryDisplayConfig(2, ref paths, pp, ref modes, mm, IntPtr.Zero) != 0)
                return false;
            byte* name = stackalloc byte[84];
            for (uint i = 0; i < paths; i++)
            {
                byte* path = pp + i * pathSize;
                // DISPLAYCONFIG_SOURCE_DEVICE_NAME: type 1, size, the source's adapter and id; the name from 20
                (*(uint*)name, *(uint*)(name + 4), *(long*)(name + 8), *(uint*)(name + 16)) = (1, 84, *(long*)path, *(uint*)(path + 8));
                if (DisplayConfigGetDeviceInfo(name) != 0)
                    continue;
                var source = new ReadOnlySpan<char>(name + 20, 32);
                uint technology = *(uint*)(path + 36);
                if (Trim(source).SequenceEqual(Trim(device)))
                    return technology is 0x80000000 or 6 or 11 or 13;   // internal, LVDS, embedded DisplayPort, embedded UDI
            }
        }
        return false;
    }

    private static ReadOnlySpan<char> Trim(ReadOnlySpan<char> s) => s.IndexOf('\0') is >= 0 and int n ? s[..n] : s;

    private const uint QueryBrightness = 0x230498, SetBrightness = 0x23049C;   // IOCTL_VIDEO_…_DISPLAY_BRIGHTNESS: policy, plugged in, battery

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    private struct PHYSICAL_MONITOR { public IntPtr Handle; public fixed char Description[128]; }

    [LibraryImport("dxva2.dll")]
    private static partial int GetPhysicalMonitorsFromHMONITOR(IntPtr monitor, uint n, PHYSICAL_MONITOR* all);

    [LibraryImport("dxva2.dll")]
    private static partial int DestroyPhysicalMonitor(IntPtr h);

    [LibraryImport("dxva2.dll")]
    private static partial int GetMonitorBrightness(IntPtr h, out uint min, out uint now, out uint max);

    [LibraryImport("dxva2.dll")]
    private static partial int SetMonitorBrightness(IntPtr h, uint value);

    [LibraryImport("user32.dll")]
    private static partial int GetMonitorInfoW(IntPtr m, byte* info);

    [LibraryImport("user32.dll")]
    private static partial int GetDisplayConfigBufferSizes(uint flags, out uint paths, out uint modes);

    [LibraryImport("user32.dll")]
    private static partial int QueryDisplayConfig(uint flags, ref uint paths, byte* path, ref uint modes, byte* mode, IntPtr topology);

    [LibraryImport("user32.dll")]
    private static partial int DisplayConfigGetDeviceInfo(byte* packet);

    [LibraryImport("kernel32.dll")]
    private static partial int GetSystemPowerStatus(byte* status);

    [LibraryImport("kernel32.dll")]
    private static partial IntPtr LocalFree(IntPtr p);

    [LibraryImport("powrprof.dll")]
    private static partial uint PowerGetActiveScheme(IntPtr root, out Guid* scheme);

    [LibraryImport("powrprof.dll")]
    private static partial uint PowerSetActiveScheme(IntPtr root, Guid* scheme);

    [LibraryImport("powrprof.dll")]
    private static partial uint PowerWriteACValueIndex(IntPtr root, Guid* scheme, Guid* group, Guid* setting, uint value);

    [LibraryImport("powrprof.dll")]
    private static partial uint PowerWriteDCValueIndex(IntPtr root, Guid* scheme, Guid* group, Guid* setting, uint value);
}
