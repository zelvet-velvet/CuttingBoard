using System;
using Microsoft.Win32;

namespace CuttingBoard.Agent;

/// <summary>
/// The notification-area icon: the battery drawn in the chosen style (<see cref="TrayIconStyle"/>), a tooltip
/// with the % and the connection, and the callback message the agent window receives for clicks. Redraws only when what
/// it shows changes: the level, the style, the taskbar's light/dark theme or the icon size.
/// </summary>
internal sealed unsafe class TrayIcon
{
    public const uint CallbackMessage = Native.WM_APP + 1;
    private const uint IconId = 1;

    private readonly IntPtr _hwnd;
    private IntPtr _icon;
    private string _drawn = "";          // what the current icon shows: style, level, theme, size
    private int? _level;
    private bool _charging;
    private string _tip = "";

    public TrayIcon(IntPtr hwnd) => _hwnd = hwnd;

    /// <summary>Adds the icon; also called again after Explorer restarts (TaskbarCreated).</summary>
    public void Add()
    {
        EnsureIcon(force: true);
        Native.NOTIFYICONDATAW d = Data(Native.NIF_MESSAGE | Native.NIF_ICON | Native.NIF_TIP | Native.NIF_SHOWTIP);
        Native.Shell_NotifyIcon(Native.NIM_DELETE, &d); // in case a stale one is left
        Native.Shell_NotifyIcon(Native.NIM_ADD, &d);
        d.uVersion = Native.NOTIFYICON_VERSION_4;
        Native.Shell_NotifyIcon(Native.NIM_SETVERSION, &d);
    }

    public void Remove()
    {
        Native.NOTIFYICONDATAW d = Data(0);
        Native.Shell_NotifyIcon(Native.NIM_DELETE, &d);
        if (_icon != IntPtr.Zero)
        {
            Native.DestroyIcon(_icon);
            _icon = IntPtr.Zero;
        }
    }

    /// <summary>Shows a reading in the chosen style. Battery colour rule shared with the screens: the
    /// taskbar's text colour above 20 %, orange from 20 % to 10 %, red below 10 %.</summary>
    public void Show(BatteryReading r)
    {
        _level = r.Ok ? r.Level : null;
        _charging = r.Charging;
        string tip = r.Ok
            ? $"{r.Level} % · {(r.Charging ? "charging · " : r.Charged ? "charged · " : "")}{(r.Connection == Connection.Usb ? "USB" : "Bluetooth")}"
            : r.Problem switch
            {
                BatteryProblem.NoAccess => "Battery unknown over USB: the driver\nneeds AllowNonAdminAccess = 1 (see README)",
                BatteryProblem.Pending => "Battery not reported yet\n(the driver updates it every minute)",
                BatteryProblem.Failed => "Battery unknown: the driver didn't answer",
                _ => "Trackpad not connected",
            };

        bool iconChanged = EnsureIcon(force: false);
        if (iconChanged || tip != _tip)
        {
            _tip = tip;
            Native.NOTIFYICONDATAW d = Data(Native.NIF_ICON | Native.NIF_TIP | Native.NIF_SHOWTIP);
            Native.Shell_NotifyIcon(Native.NIM_MODIFY, &d);
        }
    }

    /// <summary>A notification from the tray icon (Windows shows it as a toast).</summary>
    public void Notify(string title, string text)
    {
        Native.NOTIFYICONDATAW d = Data(Native.NIF_INFO);
        int n = Math.Min(title.Length, 63);
        for (int i = 0; i < n; i++)
            d.szInfoTitle[i] = title[i];
        d.szInfoTitle[n] = '\0';
        n = Math.Min(text.Length, 255);
        for (int i = 0; i < n; i++)
            d.szInfo[i] = text[i];
        d.szInfo[n] = '\0';
        d.dwInfoFlags = 2;   // NIIF_WARNING
        Native.Shell_NotifyIcon(Native.NIM_MODIFY, &d);
    }

    /// <summary>Taskbar theme or scale changed, or the style setting: redraw if the icon would differ.</summary>
    public void Redraw(BatteryReading last) => Show(last);

    private Native.NOTIFYICONDATAW Data(uint flags)
    {
        Native.NOTIFYICONDATAW d = default;
        d.cbSize = (uint)sizeof(Native.NOTIFYICONDATAW);
        d.hWnd = _hwnd;
        d.uID = IconId;
        d.uFlags = flags;
        d.uCallbackMessage = CallbackMessage;
        d.hIcon = _icon;
        int n = Math.Min(_tip.Length, 127);
        for (int i = 0; i < n; i++)
            d.szTip[i] = _tip[i];
        d.szTip[n] = '\0';
        return d;
    }

    /// <summary>Draws the icon again when the style, its colours, the level, taskbar theme or size changed. True if it did.</summary>
    private bool EnsureIcon(bool force)
    {
        char style = TrayIconStyle.Current;
        string colour = TrayIconStyle.Colour, theme = Settings.Get(Settings.Theme, "ink");
        bool light = TaskbarIsLight();
        int size = IconSize();
        string key = $"{style}|{colour}|{theme}|{_level?.ToString() ?? "-"}|{_charging}|{light}|{size}";
        if (!force && key == _drawn && _icon != IntPtr.Zero)
            return false;

        IntPtr icon = TrayIconStyle.Draw(style, colour, theme, _level, light, size, _charging);
        if (icon == IntPtr.Zero)
            return false;
        IntPtr old = _icon;
        _icon = icon;
        _drawn = key;
        if (old != IntPtr.Zero)
            Native.DestroyIcon(old);
        return true;
    }

    private static int IconSize() => Native.GetSystemMetricsForDpi(Native.SM_CXSMICON, Native.GetDpiForSystem());

    /// <summary>The taskbar's (system) theme, which Windows' own tray icons and menus follow.</summary>
    public static bool TaskbarIsLight()
    {
        using RegistryKey? k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
        return k?.GetValue("SystemUsesLightTheme") is int v && v != 0;
    }
}
