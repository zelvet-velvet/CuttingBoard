using System;
using System.IO;
using System.Runtime.InteropServices;

namespace CuttingBoard.Agent;

/// <summary>
/// CuttingBoard's background agent. One hidden window and a message loop that sleeps in GetMessage:
/// the process only runs when Windows hands it a message (a tray click, the 60 s battery timer,
/// a theme change), so it costs ~0 % CPU while idle.
/// </summary>
internal static unsafe class Program
{
    private const string MutexName = @"Local\CuttingBoard.Agent";
    private const string WindowClass = "CuttingBoard.Agent";
    private const string SettingsExe = "AmtPtpControlPanel.WinUI3.exe";
    /// <summary>The settings app's window: WinUI 3's window class, the title set in ShellWindow.xaml.</summary>
    private const string SettingsWindowClass = "WinUIDesktopWin32WindowClass", SettingsWindowTitle = "CuttingBoard";

    private const nuint BatteryTimer = 1;
    private const nuint SoonTimer = 2;          // one read shortly after a device change or a manual refresh
    private const nuint LinkTimer = 3;          // the Bluetooth trackpad's connected flag, every few seconds
    private const uint LinkIntervalMs = 3_000;  // Windows keeps its HID device ~30 s after it goes off: the flag drops at once
    private static bool? s_link;
    private const uint SoonDelayMs = 1500;     // the driver needs a moment after plug-in before its pipe answers
    private const uint SoonRetryMs = 3000;
    private static int s_soonRetries;
    private const uint BatteryIntervalMs = 60_000; // the driver itself refreshes the level every 60 s
    private const uint PendingIntervalMs = 5_000;  // not reported yet: the driver publishes ~3 s after the trackpad connects

    // Charging is asked of the trackpad itself every 5 s over Bluetooth (user 2026-12-29: a minute was too long after
    // plugging in), on a thread of its own so a slow answer never holds up the tray or the flyout; a change posts
    // PowerChanged and the main thread reads it all again. The level stays on its minute. USB needs no asking: plugging
    // in or out is a device change.
    private const int PowerIntervalMs = 5_000;
    private const uint PowerChanged = Native.WM_APP + 0x50;
    private static volatile int s_shownPower = (int)Power.Unknown;   // what the last reading said, for the power thread
    private static volatile bool s_onBluetooth;

    private const nuint CmdOpen = 1, CmdStartup = 2, CmdQuit = 3, CmdRefresh = 4, CmdNumberPad = 5;
    private const nuint CmdStyleBase = 100; // + index in TrayIconStyle.All
    private const nuint CmdColourBase = 200; // + index in TrayIconStyle.Colours

    /// <summary>Posted by the settings app after it changes a setting the agent uses (tray icon style, firm press).</summary>
    private const string SettingsChangedMessage = "CuttingBoard.SettingsChanged", RecordingMessage = "CuttingBoard.Recording",
                         PausedMessage = "CuttingBoard.GesturesPaused", AgentChangedMessage = "CuttingBoard.AgentChanged";

    private static IntPtr s_hwnd;

    /// <summary>The window property saying the number pad is on, so the app's Number pad page draws it as it is now.</summary>
    internal const string PadOnProp = "CuttingBoard.NumberPadOn";

    /// <summary>Marks the agent's window with the number pad's state (read by the app's Number pad page).</summary>
    internal static void ShowPadState(bool on) => Native.SetProp(s_hwnd, PadOnProp, on ? 1 : 0);
    private static TrayIcon s_tray = null!;
    private static uint s_taskbarCreated;
    private static uint s_settingsChanged, s_recording, s_paused;
    private static BatteryReading s_battery = new(-1, Connection.None, BatteryProblem.NotFound);

    [STAThread]
    private static int Main()
    {
        // One agent per user session.
        IntPtr mutex = Native.CreateMutex(IntPtr.Zero, true, MutexName);
        if (mutex == IntPtr.Zero || Marshal.GetLastPInvokeError() == Native.ERROR_ALREADY_EXISTS)
            return 0;

        IntPtr instance = Native.GetModuleHandle(null);
        fixed (char* cls = WindowClass)
        {
            Native.WNDCLASSEXW wc = new()
            {
                cbSize = (uint)sizeof(Native.WNDCLASSEXW),
                lpfnWndProc = &WndProc,
                hInstance = instance,
                lpszClassName = cls,
            };
            if (Native.RegisterClassEx(&wc) == 0)
                return 1;

            // A top-level window that is never shown (not message-only: it must receive the
            // TaskbarCreated broadcast to put the icon back after Explorer restarts).
            s_hwnd = Native.CreateWindowEx(Native.WS_EX_TOOLWINDOW, cls, cls, Native.WS_POPUP,
                0, 0, 0, 0, IntPtr.Zero, IntPtr.Zero, instance, IntPtr.Zero);
        }
        if (s_hwnd == IntPtr.Zero)
            return 1;

        s_taskbarCreated = Native.RegisterWindowMessage("TaskbarCreated");
        s_settingsChanged = Native.RegisterWindowMessage(SettingsChangedMessage);
        s_recording = Native.RegisterWindowMessage(RecordingMessage);
        s_paused = Native.RegisterWindowMessage(PausedMessage);
        MenuTheme.Apply(TrayIcon.TaskbarIsLight());
        s_tray = new TrayIcon(s_hwnd);
        Flyout.OpenApp = OpenSettings;
        Flyout.Changed = () =>
        {
            // as when the app changes a setting (SettingsChangedMessage), and the app draws its pages again
            s_tray.Redraw(s_battery);
            FirmPress.Reload();
            TellApp();
        };
        Launcher.Problem = (title, text) => s_tray.Notify(title, text);
        Launcher.Log = Gestures.Log;
        s_tray.Add();
        RefreshBattery();
        Native.SetTimer(s_hwnd, BatteryTimer, BatteryIntervalMs, IntPtr.Zero);
        s_link = Battery.BluetoothLink();
        Native.SetTimer(s_hwnd, LinkTimer, LinkIntervalMs, IntPtr.Zero);
        FirmPress.Start();   // its own thread: the click hook never waits on the tray's work
        new System.Threading.Thread(WatchPower) { IsBackground = true, Name = "CuttingBoard power",
            Priority = System.Threading.ThreadPriority.BelowNormal }.Start();

        Native.MSG msg;
        while (Native.GetMessage(&msg, IntPtr.Zero, 0, 0) > 0)
        {
            Native.TranslateMessage(&msg);
            Native.DispatchMessage(&msg);
        }

        GameZones.Release();
        System.Threading.Thread.Sleep(50);   // a held key's release is sent from a thread of its own
        Profiles.Leave();   // quit while a game is in front: the right-click zone back
        s_tray.Remove();
        return 0;
    }

    [UnmanagedCallersOnly]
    private static IntPtr WndProc(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam)
    {
        try
        {
            switch (msg)
            {
                case TrayIcon.CallbackMessage:
                    OnTray(Native.LoWord(lParam), Native.SignedLoWord(wParam), Native.SignedHiWord(wParam));
                    return 0;

                case Native.WM_TIMER when wParam == (IntPtr)BatteryTimer:
                    RefreshBattery();
                    return 0;

                case PowerChanged:
                    RefreshBattery();
                    return 0;

                // off or on again: read now (on: the driver may need a moment, so again shortly while not readable)
                case Native.WM_TIMER when wParam == (IntPtr)LinkTimer:
                {
                    bool? link = Battery.BluetoothLink();
                    if (link != s_link)
                    {
                        s_link = link;
                        RefreshBattery();
                        if (link == true)
                            RefreshSoon();
                    }
                    return 0;
                }

                case Native.WM_TIMER when wParam == (IntPtr)SoonTimer:
                    Native.KillTimer(hwnd, SoonTimer);
                    RefreshBattery();
                    if (!s_battery.Ok && s_soonRetries-- > 0)
                        Native.SetTimer(hwnd, SoonTimer, SoonRetryMs, IntPtr.Zero);
                    return 0;

                // A device came or went (sent to every top-level window, no registration): the trackpad may have
                // been plugged in, unplugged or connected. Read again shortly rather than at the next minute.
                case Native.WM_DEVICECHANGE when wParam == (IntPtr)Native.DBT_DEVNODES_CHANGED:
                    RefreshSoon();
                    break;

                case Native.WM_POWERBROADCAST when wParam == (IntPtr)Native.PBT_APMRESUMEAUTOMATIC:
                    RefreshBattery();
                    break;

                case Native.WM_SETTINGCHANGE:
                    MenuTheme.Apply(TrayIcon.TaskbarIsLight());
                    s_tray.Redraw(s_battery);
                    break;

                case Native.WM_DISPLAYCHANGE:
                case Native.WM_DPICHANGED:
                    s_tray.Redraw(s_battery); // light/dark taskbar or scale
                    break;

                case Native.WM_QUERYENDSESSION:
                    return 1;

                case Native.WM_DESTROY:
                    Native.PostQuitMessage(0);
                    return 0;
            }

            if (msg == s_settingsChanged && s_settingsChanged != 0)
            {
                s_tray.Redraw(s_battery);
                FirmPress.Reload();
                return 0;
            }

            // the settings app records a gesture (wParam: its window) or is done (0)
            if (msg == s_recording && s_recording != 0)
            {
                FirmPress.Record(wParam);
                return 0;
            }

            // the settings app shows the touches (wParam: its window), or no longer (0): gestures rest while it is in front
            if (msg == s_paused && s_paused != 0)
            {
                FirmPress.Pause(wParam);
                return 0;
            }

            if (msg == s_taskbarCreated && s_taskbarCreated != 0)
            {
                s_tray.Add();
                s_tray.Show(s_battery);
                return 0;
            }
        }
        catch
        {
            // An exception must not cross into Windows' callback: it would end the process.
        }
        return Native.DefWindowProc(hwnd, msg, wParam, lParam);
    }

    /// <summary>Reads the battery in a moment, then up to twice more while it isn't readable yet (the driver
    /// starting after plug-in). Repeated calls only restart the wait, so a burst of device changes reads once.</summary>
    private static void RefreshSoon()
    {
        s_soonRetries = 2;
        Native.SetTimer(s_hwnd, SoonTimer, SoonDelayMs, IntPtr.Zero);
    }

    private static void RefreshBattery()
    {
        s_battery = Battery.Read();
        s_shownPower = (int)s_battery.Power;
        s_onBluetooth = s_battery.Ok && s_battery.Connection == Connection.Bluetooth;
        s_tray.Show(s_battery);
        Flyout.Battery = s_battery;
        if (s_battery.Ok)
            Flyout.BatteryAt = DateTime.Now;
        Flyout.Redraw();
        // every 5 s while the level isn't reported yet, then back to every minute (same timer: restarted)
        Native.SetTimer(s_hwnd, BatteryTimer,
            s_battery.Problem == BatteryProblem.Pending ? PendingIntervalMs : BatteryIntervalMs, IntPtr.Zero);
    }

    /// <summary>The power thread: every <see cref="PowerIntervalMs"/>, while the trackpad reads over Bluetooth, asks it
    /// whether it is on power; posts <see cref="PowerChanged"/> when that differs from what is shown.</summary>
    private static void WatchPower()
    {
        while (true)
        {
            System.Threading.Thread.Sleep(PowerIntervalMs);
            try
            {
                if (s_onBluetooth && Battery.ReadPower() is Power now && (int)now != s_shownPower)
                {
                    s_shownPower = (int)now;   // once per change, until the main thread's reading says otherwise
                    Native.PostMessage(s_hwnd, PowerChanged, IntPtr.Zero, IntPtr.Zero);
                }
            }
            catch
            {
                // a failed read waits for the next one
            }
        }
    }

    private static void OnTray(int evt, int x, int y)
    {
        switch ((uint)evt)
        {
            // one click (or Enter on the icon): the flyout, at once; CuttingBoard from its last row (user 2026-12-18)
            case Native.NIN_SELECT:
            case Native.NIN_KEYSELECT:
                Flyout.Toggle(s_hwnd);
                break;
            case Native.WM_CONTEXTMENU:
                ShowMenu(x, y);
                break;
        }
    }

    private static void ShowMenu(int x, int y)
    {
        IntPtr menu = Native.CreatePopupMenu();
        Native.AppendMenu(menu, Native.MF_STRING, CmdOpen, "Open CuttingBoard");
        Native.AppendMenu(menu, Native.MF_STRING, CmdRefresh, "Refresh Battery Status");
        if (FirmPress.PadAllowed || NumberPad.IsOn)
            Native.AppendMenu(menu, Native.MF_STRING | (NumberPad.IsOn ? Native.MF_CHECKED : 0), CmdNumberPad, "Number pad");
        Native.AppendMenu(menu, Native.MF_SEPARATOR, 0, null);
        Native.AppendMenu(menu, Native.MF_STRING | (Startup.IsOn ? Native.MF_CHECKED : 0), CmdStartup, "Start with Windows");

        // Tray icon style: also on the settings app's Settings page; both write the shared settings file.
        IntPtr styles = Native.CreatePopupMenu();
        char current = TrayIconStyle.Current;
        for (int i = 0; i < TrayIconStyle.All.Length; i++)
        {
            var (id, name) = TrayIconStyle.All[i];
            string label = id == TrayIconStyle.Default ? $"{name} (default)" : name;
            Native.AppendMenu(styles, Native.MF_STRING | Native.MFT_RADIOCHECK | (id == current ? Native.MF_CHECKED : 0),
                CmdStyleBase + (nuint)i, label);
        }
        Native.AppendMenu(styles, Native.MF_SEPARATOR, 0, null);
        for (int i = 0; i < TrayIconStyle.Colours.Length; i++)
            Native.AppendMenu(styles, Native.MF_STRING | Native.MFT_RADIOCHECK | (TrayIconStyle.Colours[i] == TrayIconStyle.Colour ? Native.MF_CHECKED : 0),
                CmdColourBase + (nuint)i, TrayIconStyle.Colours[i]);
        Native.AppendMenu(menu, Native.MF_POPUP, (nuint)styles, "Tray icon");
        Native.AppendMenu(menu, Native.MF_SEPARATOR, 0, null);
        Native.AppendMenu(menu, Native.MF_STRING, CmdQuit, "Quit");

        // Without the foreground switch the menu wouldn't close on a click elsewhere.
        Native.SetForegroundWindow(s_hwnd);
        int cmd = Native.TrackPopupMenuEx(menu,
            Native.TPM_RETURNCMD | Native.TPM_NONOTIFY | Native.TPM_RIGHTBUTTON | Native.TPM_BOTTOMALIGN,
            x, y, s_hwnd, IntPtr.Zero);
        Native.PostMessage(s_hwnd, Native.WM_NULL, IntPtr.Zero, IntPtr.Zero);
        Native.DestroyMenu(menu); // destroys the submenu too

        if ((nuint)cmd >= CmdStyleBase && (nuint)cmd < CmdStyleBase + (nuint)TrayIconStyle.All.Length)
        {
            TrayIconStyle.Current = TrayIconStyle.All[(int)((nuint)cmd - CmdStyleBase)].Id;
            s_tray.Redraw(s_battery);
            return;
        }
        if ((nuint)cmd >= CmdColourBase && (nuint)cmd < CmdColourBase + (nuint)TrayIconStyle.Colours.Length)
        {
            TrayIconStyle.Colour = TrayIconStyle.Colours[(int)((nuint)cmd - CmdColourBase)];
            s_tray.Redraw(s_battery);
            return;
        }

        switch ((nuint)cmd)
        {
            case CmdOpen:
                OpenSettings();
                break;
            case CmdRefresh:
                RefreshBattery();
                break;
            case CmdNumberPad:
                FirmPress.TogglePad();
                break;
            case CmdStartup:
                Startup.Set(!Startup.IsOn);
                break;
            case CmdQuit:
                Native.DestroyWindow(s_hwnd);
                break;
        }
    }

    /// <summary>Tells the settings app, if open, that a feature was switched in the flyout: it draws its page again.</summary>
    private static void TellApp()
    {
        IntPtr open = Native.FindWindow(SettingsWindowClass, SettingsWindowTitle);
        uint msg = Native.RegisterWindowMessage(AgentChangedMessage);
        if (open != IntPtr.Zero && msg != 0)
            Native.PostMessage(open, msg, IntPtr.Zero, IntPtr.Zero);
    }

    /// <summary>
    /// Brings the settings app's window to the front when it is open (restored if minimised), else starts it from the
    /// agent's own folder. It runs without admin; driver settings ask once, on their first Apply.
    /// </summary>
    private static void OpenSettings()
    {
        IntPtr open = Native.FindWindow(SettingsWindowClass, SettingsWindowTitle);
        if (open != IntPtr.Zero)
        {
            if (Native.IsIconic(open))
                Native.ShowWindow(open, Native.SW_RESTORE);
            Native.SetForegroundWindow(open);
            return;
        }
        string path = Path.Combine(AppContext.BaseDirectory, SettingsExe);
        if (!File.Exists(path))
        {
            Native.MessageBox(s_hwnd, $"The settings app isn't next to the agent:\n{path}", "CuttingBoard",
                Native.MB_ICONINFORMATION);
            return;
        }
        Native.ShellExecute(s_hwnd, "open", path, null, AppContext.BaseDirectory, 1 /*SW_SHOWNORMAL*/);
    }
}
