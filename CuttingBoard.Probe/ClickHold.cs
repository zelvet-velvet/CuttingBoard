using System;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace CuttingBoard.Probe;

/// <summary>
/// Holds every left click back for a moment (a low-level mouse hook swallows the button-down), to see whether a
/// firm press can be told apart before the click has to go through:
/// <list type="bullet">
/// <item>the pressure passes the threshold while held: a firm press, the click is swallowed (down and up);</item>
/// <item>the finger lifts first: the click is replayed at once, down and up together;</item>
/// <item>the pointer moves more than a few pixels: the down is replayed at once, so a drag starts;</item>
/// <item>the delay runs out: the down is replayed, the button stays down as the user holds it.</item>
/// </list>
/// Replayed input is injected, and the hook lets injected input through. Runs on the UI thread (the hook needs
/// a message loop); the callback only compares and posts, so it never holds the system's mouse up.
/// </summary>
internal sealed class ClickHold : IDisposable
{
    private enum State { Idle, Holding, Firm, Replayed }

    private const int MoveSlopPx = 4;

    private readonly Control _ui;
    private readonly ProbeLog _log;
    private readonly Win32.LowLevelProc _proc; // kept alive: the hook calls it
    private readonly Timer _timer = new();
    private IntPtr _hook;
    private State _state;
    private long _downMs;
    private Win32.POINT _downPt;
    private bool _enabled;

    public int DelayMs { get; set; } = 120;
    public int Threshold { get; set; } = 150;
    public bool FirmSwallows { get; set; } = true;

    /// <summary>What happened to the last click, for the window.</summary>
    public event Action<string>? Decided;

    public ClickHold(Control ui, ProbeLog log)
    {
        _ui = ui;
        _log = log;
        _proc = Hook;
        _timer.Tick += (_, _) => OnTimeout();
    }

    public bool Enabled
    {
        get => _enabled;
        set
        {
            if (value == _enabled)
                return;
            _enabled = value;
            if (value)
            {
                _hook = Win32.SetWindowsHookEx(Win32.WH_MOUSE_LL, _proc, Win32.GetModuleHandle(null), 0);
                _log.Event(_hook != IntPtr.Zero ? $"hold-back ON ({DelayMs} ms)" : $"hold-back FAILED: SetWindowsHookEx error {Marshal.GetLastWin32Error()}");
            }
            else
            {
                if (_state == State.Holding)
                    Replay("hold-back turned off while holding", up: false);
                if (_hook != IntPtr.Zero)
                    Win32.UnhookWindowsHookEx(_hook);
                _hook = IntPtr.Zero;
                _state = State.Idle;
                _log.Event("hold-back OFF");
            }
        }
    }

    /// <summary>The highest finger pressure of each touch frame.</summary>
    public void OnPressure(int pressure)
    {
        if (_state != State.Holding || !FirmSwallows || pressure < Threshold)
            return;
        _state = State.Firm;
        _timer.Stop();
        Report($"FIRM press after {_log.Ms - _downMs} ms (pressure {pressure}): click swallowed");
    }

    private IntPtr Hook(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode < 0)
            return Win32.CallNextHookEx(_hook, nCode, wParam, lParam);

        var m = Marshal.PtrToStructure<Win32.MSLLHOOKSTRUCT>(lParam);
        if ((m.flags & Win32.LLMHF_INJECTED) != 0)
            return Win32.CallNextHookEx(_hook, nCode, wParam, lParam);

        switch ((int)wParam)
        {
            case Win32.WM_LBUTTONDOWN when _state == State.Idle:
                _state = State.Holding;
                _downMs = _log.Ms;
                _downPt = m.pt;
                _timer.Interval = Math.Max(DelayMs, 1);
                _timer.Start();
                return 1; // swallowed for now

            case Win32.WM_MOUSEMOVE when _state == State.Holding:
                if (Math.Abs(m.pt.X - _downPt.X) > MoveSlopPx || Math.Abs(m.pt.Y - _downPt.Y) > MoveSlopPx)
                {
                    _state = State.Replayed;
                    _timer.Stop();
                    _ui.BeginInvoke(() => Replay($"moved after {_log.Ms - _downMs} ms: down replayed (drag)", up: false));
                }
                break;

            case Win32.WM_LBUTTONUP when _state == State.Holding:
                _state = State.Idle;
                _timer.Stop();
                _ui.BeginInvoke(() => Replay($"released after {_log.Ms - _downMs} ms: click replayed", up: true));
                return 1;

            case Win32.WM_LBUTTONUP when _state == State.Firm:
                _state = State.Idle;
                return 1; // the firm press's click never reaches the app

            case Win32.WM_LBUTTONUP when _state == State.Replayed:
                _state = State.Idle;
                break;
        }
        return Win32.CallNextHookEx(_hook, nCode, wParam, lParam);
    }

    private void OnTimeout()
    {
        _timer.Stop();
        if (_state != State.Holding)
            return;
        _state = State.Replayed;
        Replay($"held {DelayMs} ms, no firm press: down replayed", up: false);
    }

    private void Replay(string why, bool up)
    {
        if (up)
            Win32.Mouse(Win32.MOUSEEVENTF_LEFTDOWN, Win32.MOUSEEVENTF_LEFTUP);
        else
            Win32.Mouse(Win32.MOUSEEVENTF_LEFTDOWN);
        Report(why);
    }

    private void Report(string text)
    {
        _log.Event("hold-back: " + text);
        Decided?.Invoke(text);
    }

    public void Dispose()
    {
        Enabled = false;
        _timer.Dispose();
    }
}
