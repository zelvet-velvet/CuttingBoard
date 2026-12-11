using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace CuttingBoard.Agent;

/// <summary>
/// The firm press (Phase 4): pressing harder than a click runs the action picked in the settings app's Gestures list,
/// its Firm press row (<c>FirmPress.On</c>, <c>FirmPress.Action</c>, <c>FirmPress.Shortcut</c> in settings.ini), instead of clicking. A left click made while a finger is on the trackpad
/// is held back for up to 120 ms (a low-level mouse hook swallows the button-down) to see whether the press turns firm
/// (pressure 150: Phase 2 measured normal clicks peaking at 65-128, presses made hard in one go passing 150 after
/// 23-44 ms):
/// <list type="bullet">
/// <item>the pressure reaches 150: the action runs, the click (down and up) never reaches the app;</item>
/// <item>the finger lifts first: the click is replayed at once, down and up;</item>
/// <item>the pointer moves more than 4 px: the down is replayed, so a drag starts;</item>
/// <item>120 ms pass: the down is replayed and the button stays down as long as it is held.</item>
/// </list>
/// Runs on its own thread with its own hidden window, so the hook never waits on the tray's work (a battery read):
/// a slow hook delays every click and Windows drops hooks that time out. Hook and touch input are only on while an
/// action is on; off costs nothing.
/// </summary>
internal static unsafe class FirmPress
{
    private static int s_threshold = Settings.FirmPressThresholdDefault;   // set on the Click page (130-220)
    private const uint HoldMs = 120;
    private const int MoveSlopPx = 4;
    private const long TouchFreshMs = 100;   // a frame with a finger this recent: the click comes from the trackpad

    private const string WindowClass = "CuttingBoard.Agent.Input";
    private const uint WmReload = Native.WM_APP + 1, WmReplayDown = Native.WM_APP + 2, WmReplayClick = Native.WM_APP + 3;
    private const nuint HoldTimer = 1;

    private enum State { Idle, Holding, Firm, Replayed }

    private static IntPtr s_hwnd, s_hook;
    private static State s_state;
    private static int s_downX, s_downY;
    private static long s_lastTouchMs = long.MinValue;
    private static string s_action = Settings.FirmPressDefault;
    private static string s_shortcut = "";

    /// <summary>Starts the input thread; it reads the settings and turns itself on when the firm press is on.</summary>
    public static void Start()
    {
        var t = new Thread(Run) { IsBackground = true, Name = "CuttingBoard input" };
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
    }

    /// <summary>Settings changed (from the tray's thread): read them again on the input thread.</summary>
    public static void Reload()
    {
        if (s_hwnd != IntPtr.Zero)
            Native.PostMessage(s_hwnd, WmReload, IntPtr.Zero, IntPtr.Zero);
    }

    private static void Run()
    {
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
                return;
            // hidden, not message-only: Raw Input with INPUTSINK goes to a real window
            s_hwnd = Native.CreateWindowEx(Native.WS_EX_TOOLWINDOW, cls, cls, Native.WS_POPUP, 0, 0, 0, 0,
                IntPtr.Zero, IntPtr.Zero, instance, IntPtr.Zero);
        }
        if (s_hwnd == IntPtr.Zero)
            return;
        TouchReader.Frame = OnFrame;
        Apply();

        Native.MSG msg;
        while (Native.GetMessage(&msg, IntPtr.Zero, 0, 0) > 0)
        {
            Native.TranslateMessage(&msg);
            Native.DispatchMessage(&msg);
        }
    }

    /// <summary>Reads the settings; hook and touch input on while the firm press is on, off otherwise.</summary>
    private static void Apply()
    {
        s_action = Settings.Get(Settings.FirmPressAction, Settings.FirmPressDefault);
        s_shortcut = Settings.Get(Settings.FirmPressShortcut, "");
        s_threshold = Settings.FirmThreshold;
        bool on = Settings.GetBool(Settings.FirmPressOn, false) && (s_action != "Custom shortcut" || Keys.Parse(s_shortcut).Length > 0);
        if (on && s_hook == IntPtr.Zero)
        {
            TouchReader.Start(s_hwnd);
            s_hook = Native.SetWindowsHookEx(Native.WH_MOUSE_LL, &Hook, Native.GetModuleHandle(null), 0);
        }
        else if (!on && s_hook != IntPtr.Zero)
        {
            if (s_state == State.Holding)
                ReplayDown();   // don't leave a held click behind
            Native.UnhookWindowsHookEx(s_hook);
            s_hook = IntPtr.Zero;
            TouchReader.Stop();
            s_state = State.Idle;
        }
    }

    [UnmanagedCallersOnly]
    private static IntPtr WndProc(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam)
    {
        try
        {
            switch (msg)
            {
                case Native.WM_INPUT:
                    TouchReader.OnInput(lParam);
                    break;   // DefWindowProc cleans up after WM_INPUT
                case WmReload:
                    Apply();
                    return 0;
                case WmReplayDown:
                    ReplayDown();
                    return 0;
                case WmReplayClick:
                    Click(down: true, up: true);
                    return 0;
                case Native.WM_TIMER when wParam == (IntPtr)HoldTimer:
                    Native.KillTimer(hwnd, HoldTimer);
                    if (s_state == State.Holding)
                    {
                        s_state = State.Replayed;
                        ReplayDown();
                    }
                    return 0;
            }
        }
        catch
        {
        }
        return Native.DefWindowProc(hwnd, msg, wParam, lParam);
    }

    private static void OnFrame(bool touch, int pressure)
    {
        if (touch)
            s_lastTouchMs = Environment.TickCount64;
        if (s_state != State.Holding || pressure < s_threshold)
            return;
        s_state = State.Firm;
        Native.KillTimer(s_hwnd, HoldTimer);
        RunAction(s_action, s_shortcut);
        Haptic.TapIfWanted();   // felt: the action ran, not just a click
    }

    /// <summary>The hook only compares and posts: it must return fast or every click waits.</summary>
    [UnmanagedCallersOnly]
    private static IntPtr Hook(int code, IntPtr wParam, IntPtr lParam)
    {
        try
        {
            var m = (Native.MSLLHOOKSTRUCT*)lParam;
            if (code >= 0 && (m->flags & Native.LLMHF_INJECTED) == 0)
            {
                switch ((uint)wParam)
                {
                    case Native.WM_LBUTTONDOWN:
                        if (s_state != State.Idle && s_state != State.Holding)
                            s_state = State.Idle;   // the last up never came
                        if (s_state == State.Idle && Environment.TickCount64 - s_lastTouchMs <= TouchFreshMs)
                        {
                            s_state = State.Holding;
                            s_downX = m->X;
                            s_downY = m->Y;
                            Native.SetTimer(s_hwnd, HoldTimer, HoldMs, IntPtr.Zero);
                            return 1;   // held back for now
                        }
                        break;
                    case Native.WM_MOUSEMOVE when s_state == State.Holding:
                        if (Math.Abs(m->X - s_downX) > MoveSlopPx || Math.Abs(m->Y - s_downY) > MoveSlopPx)
                        {
                            s_state = State.Replayed;
                            Native.KillTimer(s_hwnd, HoldTimer);
                            Native.PostMessage(s_hwnd, WmReplayDown, IntPtr.Zero, IntPtr.Zero);   // a drag
                        }
                        break;
                    case Native.WM_LBUTTONUP when s_state == State.Holding:
                        s_state = State.Idle;
                        Native.KillTimer(s_hwnd, HoldTimer);
                        Native.PostMessage(s_hwnd, WmReplayClick, IntPtr.Zero, IntPtr.Zero);
                        return 1;
                    case Native.WM_LBUTTONUP when s_state == State.Firm:
                        s_state = State.Idle;
                        return 1;   // the firm press's click never reaches the app
                    case Native.WM_LBUTTONUP when s_state == State.Replayed:
                        s_state = State.Idle;
                        break;
                }
            }
        }
        catch
        {
        }
        return Native.CallNextHookEx(s_hook, code, wParam, lParam);
    }

    private static void ReplayDown() => Click(down: true, up: false);

    private static void Click(bool down, bool up)
    {
        Native.INPUT* inputs = stackalloc Native.INPUT[2];
        uint n = 0;
        if (down)
            inputs[n++] = new Native.INPUT { type = Native.INPUT_MOUSE, u = { mi = new Native.MOUSEINPUT { dwFlags = Native.MOUSEEVENTF_LEFTDOWN } } };
        if (up)
            inputs[n++] = new Native.INPUT { type = Native.INPUT_MOUSE, u = { mi = new Native.MOUSEINPUT { dwFlags = Native.MOUSEEVENTF_LEFTUP } } };
        Native.SendInput(n, inputs, sizeof(Native.INPUT));
    }

    /// <summary>The actions offered in the Gestures list's Firm press row (keep in step with GesturesPage.FirmActions).</summary>
    private static void RunAction(string action, string shortcut)
    {
        switch (action)
        {
            case "Copy":
                Keys.Send(Keys.Parse("Ctrl+C"));
                break;
            case "Paste":
                Keys.Send(Keys.Parse("Ctrl+V"));
                break;
            case "Show desktop":
                Keys.Send(Keys.Parse("Win+D"));
                break;
            case "Custom shortcut":
                Keys.Send(Keys.Parse(shortcut));
                break;
            case "Open Calculator":
                // not on this thread: starting a program can take a moment and the hook must stay quick
                ThreadPool.UnsafeQueueUserWorkItem(_ => Native.ShellExecute(IntPtr.Zero, "open", "calc.exe", null, null, 1), null);
                break;
        }
    }
}

/// <summary>Key shortcuts as text ("Ctrl+Shift+S"), sent as injected key presses.</summary>
internal static unsafe class Keys
{
    private const ushort VK_SHIFT = 0x10, VK_CONTROL = 0x11, VK_MENU = 0x12, VK_LWIN = 0x5B;

    /// <summary>The virtual keys of a shortcut, modifiers first; empty when it can't be read (or has no main key).</summary>
    public static ushort[] Parse(string text)
    {
        string[] parts = text.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length == 0)
            return Array.Empty<ushort>();
        var keys = new ushort[parts.Length];
        for (int i = 0; i < parts.Length; i++)
        {
            ushort vk = Key(parts[i]);
            bool modifier = vk is VK_SHIFT or VK_CONTROL or VK_MENU or VK_LWIN;
            if (vk == 0 || modifier != (i < parts.Length - 1))
                return Array.Empty<ushort>();   // unknown key, or a modifier last / a main key in the middle
            keys[i] = vk;
        }
        return keys;
    }

    private static ushort Key(string name)
    {
        string k = name.ToUpperInvariant();
        if (k.Length == 1 && (k[0] is >= 'A' and <= 'Z' || k[0] is >= '0' and <= '9'))
            return k[0];
        if (k.Length is 2 or 3 && k[0] == 'F' && int.TryParse(k.AsSpan(1), out int f) && f is >= 1 and <= 24)
            return (ushort)(0x6F + f);
        return k switch
        {
            "CTRL" or "CONTROL" => VK_CONTROL,
            "SHIFT" => VK_SHIFT,
            "ALT" => VK_MENU,
            "WIN" or "WINDOWS" => VK_LWIN,
            "TAB" => 0x09,
            "ENTER" or "RETURN" => 0x0D,
            "ESC" or "ESCAPE" => 0x1B,
            "SPACE" => 0x20,
            "PAGEUP" or "PGUP" => 0x21,
            "PAGEDOWN" or "PGDN" => 0x22,
            "END" => 0x23,
            "HOME" => 0x24,
            "LEFT" => 0x25,
            "UP" => 0x26,
            "RIGHT" => 0x27,
            "DOWN" => 0x28,
            "PRINTSCREEN" or "PRTSC" => 0x2C,
            "INSERT" or "INS" => 0x2D,
            "DELETE" or "DEL" => 0x2E,
            "BACKSPACE" => 0x08,
            _ => 0,
        };
    }

    /// <summary>Presses the keys in order and lets them go in reverse.</summary>
    public static void Send(ushort[] keys)
    {
        if (keys.Length == 0 || keys.Length > 8)
            return;
        Native.INPUT* inputs = stackalloc Native.INPUT[16];
        uint n = 0;
        foreach (ushort vk in keys)
            inputs[n++] = KeyInput(vk, up: false);
        for (int i = keys.Length - 1; i >= 0; i--)
            inputs[n++] = KeyInput(keys[i], up: true);
        Native.SendInput(n, inputs, sizeof(Native.INPUT));
    }

    private static Native.INPUT KeyInput(ushort vk, bool up)
    {
        // arrows, Home / End, Page Up / Down, Insert / Delete and Win are extended keys
        bool extended = vk is >= 0x21 and <= 0x2E or VK_LWIN;
        uint flags = (up ? Native.KEYEVENTF_KEYUP : 0) | (extended ? Native.KEYEVENTF_EXTENDEDKEY : 0);
        return new Native.INPUT { type = Native.INPUT_KEYBOARD, u = { ki = new Native.KEYBDINPUT { wVk = vk, dwFlags = flags } } };
    }
}
