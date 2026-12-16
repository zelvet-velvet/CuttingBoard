using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32;

namespace CuttingBoard.Agent;

/// <summary>
/// The tap back: the trackpad's haptic motor plays a pattern of taps, so the user feels that a gesture ran (the
/// Gestures page's "Tap back when a gesture runs" and its panel). No admin while the drivers allow it
/// (AllowNonAdminAccess, the Settings page's Driver access): Bluetooth, IOCTL_PTPFILTER_ACTUATE on
/// \\.\AmtPtpHapticDeviceUm; USB, command 0x02 on the USB driver's pipe (as the settings app's DriverSettings.Haptics
/// and tools/haptic_test.py).
/// </summary>
internal static unsafe partial class Haptic
{
    private const uint IoctlActuate = 0x0022A008;   // CTL_CODE(FILE_DEVICE_UNKNOWN, 0x802, METHOD_BUFFERED, FILE_WRITE_ACCESS)
    private const int AfterClickMs = 60;            // after the click's own tap, so the two are felt apart

    [LibraryImport("winmm.dll")]
    private static partial uint timeBeginPeriod(uint ms);

    [LibraryImport("winmm.dll")]
    private static partial uint timeEndPeriod(uint ms);

    /// <summary>
    /// Silent clicking is on (the Click page's and the Typing panel's switch): the drivers' click and release have a
    /// strength but no snap or thump. Read from the drivers' settings, the USB driver's key first (as the app's SettingsService).
    /// </summary>
    public static bool SilentClicking
    {
        get
        {
            try
            {
                using RegistryKey? usb = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion\WUDF\Services\AmtPtpDeviceUsbUm\Parameters");
                using RegistryKey? bt = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\AmtPtpHidFilter\Parameters");
                int? Get(string name) => usb?.GetValue(name) as int? ?? bt?.GetValue(name) as int?;
                return Get("FeedbackClick") is int click && Get("FeedbackRelease") is int release
                    && click is > 0 and <= 0xFF && release is >= 0 and <= 0xFF;
            }
            catch
            {
                return false;
            }
        }
    }

    /// <summary>Plays a moment's pattern (the Tap back page) when it is on, on its own thread (taps are tens of ms apart).</summary>
    /// <param name="afterClick">A click came just before: wait until its own tap is over.</param>
    public static void Moment(TapMoment m, bool afterClick = false)
    {
        // read each time: the file is cached until it changes
        if (!m.On || !TapMoment.AllOn)
            return;
        PatternTap[] taps = m.Taps;
        new Thread(() => Play(taps, afterClick ? AfterClickMs : 0)) { IsBackground = true, Name = "TapBack" }.Start();
    }

    /// <summary>A short pattern now, without waiting for a click's own tap (the number pad's ticks and keys).</summary>
    public static void Pulse(PatternTap[] taps)
    {
        if (TapMoment.AllOn)
            new Thread(() => Play(taps, 0)) { IsBackground = true, Name = "Pulse" }.Start();
    }

    /// <summary>
    /// Each tap at its time. The timer runs at 1 ms meanwhile (Windows' default 15.6 ms would smear 80 ms apart into
    /// 78-94); the device is opened once for the whole pattern.
    /// </summary>
    private static void Play(PatternTap[] taps, int after)
    {
        if (SilentClicking && TapMoment.QuietWithSilent)
            taps = PatternTap.Quiet(taps);   // as quiet as the click, whatever plays it (user 2026-12-14), unless turned off
        timeBeginPeriod(1);
        IntPtr h = Native.CreateFile(@"\\.\AmtPtpHapticDeviceUm", Native.GENERIC_WRITE, Native.FILE_SHARE_READ | Native.FILE_SHARE_WRITE,
            IntPtr.Zero, Native.OPEN_EXISTING, 0, IntPtr.Zero);
        try
        {
            var clock = Stopwatch.StartNew();
            foreach (PatternTap t in taps)
            {
                long wait = after + t.At - clock.ElapsedMilliseconds;
                if (wait > 0)
                    Thread.Sleep((int)wait);
                uint value = (uint)t.Value;
                if (value == 0)
                    continue;
                uint returned = 0;
                if (h == Native.INVALID_HANDLE_VALUE || !Native.DeviceIoControl(h, IoctlActuate, &value, 4, null, 0, &returned, IntPtr.Zero))
                    TapUsb(value);
            }
        }
        finally
        {
            if (h != Native.INVALID_HANDLE_VALUE)
                Native.CloseHandle(h);
            timeEndPeriod(1);
        }
    }

    /// <summary>USB: [0x02][strength, 3 bytes little-endian], answer [status][payload].</summary>
    private static bool TapUsb(uint strength)
    {
        IntPtr h = Native.CreateFile(@"\\.\pipe\AmtPtpControlPanelUsbUmInterface", Native.GENERIC_READ | Native.GENERIC_WRITE, 0,
            IntPtr.Zero, Native.OPEN_EXISTING, 0, IntPtr.Zero);
        if (h == Native.INVALID_HANDLE_VALUE)
            return false;
        try
        {
            byte* cmd = stackalloc byte[] { 0x02, (byte)strength, (byte)(strength >> 8), (byte)(strength >> 16) };
            byte* answer = stackalloc byte[2];
            uint n = 0;
            return Native.WriteFile(h, cmd, 4, &n, IntPtr.Zero) && n == 4
                && Native.ReadFile(h, answer, 2, &n, IntPtr.Zero) && n >= 1 && answer[0] == 0;
        }
        finally
        {
            Native.CloseHandle(h);
        }
    }
}
