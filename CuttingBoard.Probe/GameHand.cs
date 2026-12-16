using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using AmtPtpControlPanel.WinUI3;

namespace CuttingBoard.Probe;

/// <summary>
/// The game hand (2026-12-15): playing with the trackpad as the mouse, the middle finger stays down and moves the
/// pointer while the other fingers tap. Each finger gets its role when it lands, by where it lands from the moving
/// finger (the user's hand: thumb far below and to the left, index just left and a little below, ring to the right):
/// <list type="bullet">
/// <item>the moving finger: the probe moves the pointer from it (SendInput, relative), and Windows' own pointer
/// and scrolling from the trackpad are blocked while a finger touches it (its clicks still go through);</item>
/// <item>with Finger buttons on (Windows' own clicks from the trackpad then blocked), the thumb: right button, down from the
/// first frame it is on the pad until it has fully left (League walks toward the pointer while it is held);</item>
/// <item>the index: left button, the same;</item>
/// <item>the ring and anything else: nothing, only logged.</item>
/// </list>
/// What it measures: whether the roles come out right with a real hand, and whether the pointer driven this way
/// lags or feels worse than Windows' own. Every landing goes to the log with its offset, for tuning the rules.
/// The pointer's speed is Windows' own: while the probe doesn't move the pointer, it learns from your strokes how far
/// Windows moves it per mm at each finger speed, and uses that curve. It places the pointer directly (SendInput,
/// absolute), so Windows' mouse speed and Enhance pointer precision don't apply on top.
/// Three threads, none waiting for another: the probe's input thread reads the frames and decides; a sender thread calls
/// SendInput; a hook thread only answers Windows' mouse hook. With all three on one thread the trackpad stalled ~300 ms
/// again and again while Finger buttons was on (39 times in 120 s, 2 in 291 s with it off, 2026-12-15): Windows' limit
/// for a hook that doesn't answer. The window reads <see cref="Snapshot"/> and the counters.
/// </summary>
internal sealed class GameHand : IDisposable
{
    public enum Role { Mover, Thumb, Index, Ring, Other }

    public sealed class Finger
    {
        public int Id;
        public Role Role;
        public double X, Y, MajorMm, MinorMm, AngleDeg;   // mm from the top left
        public long LandMs;
        public bool Palm;
        public uint Up;   // the button to release on lift, 0 for none
        public bool Tip;  // past a light press in the last frame
        public object Copy() => MemberwiseClone();
    }

    // Where a landing finger sits from the moving one, in mm (y grows downward). From the user's hand on 2026-12-15:
    // thumb about (-37, +66), index (-18, +17), ring (+38, -7).
    private const double ThumbBelowMm = 35, RingRightMm = 15, IndexLeftMm = 6;
    // With no moving finger down: a finger landing this close to where it lifted is the moving finger come back.
    private const double BackNearMm = 30;
    // Windows' input from the trackpad still arrives a little after the last touch frame.
    private const int ActiveAfterMs = 150;

    private readonly Action<string> _log;
    private readonly Win32.LowLevelProc _proc;
    private readonly Dictionary<int, Finger> _fingers = new();
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private IntPtr _hook;
    private volatile bool _drive, _clicks;
    private int _moverId = -1;
    private double _lastMoverX = double.NaN, _lastMoverY;
    private long _lastTouchMs = -10_000, _lastFrameMs;
    private double _carryX, _carryY;
    private uint _swallowedDowns;   // Windows' button downs blocked, so their ups are blocked too

    public double Gain { get; set; } = 14;   // pixels per mm, until Windows' curve is learned
    public bool Faster { get; set; } = true;  // quicker strokes go further (the guess, until learned)
    public bool MatchWindows { get; set; } = true;

    // Windows' curve: pixels and mm of one-finger strokes, by finger speed (mm per ms). Each 40 ms of a stroke adds
    // the pointer's travel (the hook sees Windows' moves) and the finger's to its speed's bucket.
    private static readonly double[] SpeedEdges = { 0.02, 0.05, 0.1, 0.2, 0.4 };
    private readonly double[] _learnPx = new double[SpeedEdges.Length + 1], _learnMm = new double[SpeedEdges.Length + 1];
    private const double LearnedMm = 15;   // a bucket counts once this much finger travel is in it
    private double _winPx, _winPxStart, _fingerMm;   // _winPx only grows (hook thread); the window starts at _winPxStart
    private long _windowStart = -1;
    private Win32.POINT _lastPt;
    private bool _havePt;

    public int BlockedMoves, BlockedClicks, BlockedScrolls, FrameRate, LongestGapMs, Bunched;
    // frames that came less than 3 ms after the one before, while a finger was down: the trackpad sends one every
    // ~11 ms, so these were held up on the way (Bluetooth batching them) and arrive late, all at once
    private int _bunchedThisSecond;
    public double WorkUs;
    private long _gapMax;
    public string LastLanding = "";
    // the last finger, for the window: its role and where it landed from the moving finger (mm), and the last button's
    // trip through Windows' input queue (ms, -1 none yet)
    public Role? LastRole;
    public double LastDx, LastDy, LastButtonMs = -1;
    private int _framesThisSecond, _landsThisSecond;
    private long _secondStart;

    // Where the time goes from a finger landing to the game getting its button (logged, for M3): the frame that
    // first shows the contact, the frame where it touches, the button sent, and the hook seeing it come back from
    // Windows' input queue (the hook is on this thread, so that wait includes this thread's own).
    private readonly Dictionary<int, long> _firstSeen = new();
    private long _sentTicks;
    private int _sentMsg;
    private string _sentWhat = "";

    public GameHand(Action<string> log)
    {
        _log = log;
        _proc = Hook;
    }

    /// <summary>The fingers as of the last frame, copied for the window's thread.</summary>
    public volatile Finger[] Snapshot = Array.Empty<Finger>();
    public (double X, double Y)? LastMover => double.IsNaN(_lastMoverX) ? null : (_lastMoverX, _lastMoverY);
    public double WidthMm = 160, HeightMm = 114;

    /// <summary>The probe moves the pointer from the moving finger; Windows' pointer and scrolling from the trackpad are blocked.</summary>
    public bool Drive { get => _drive; set { _drive = value; _log($"game hand: probe moves the pointer {(value ? "ON" : "OFF")}"); } }

    /// <summary>A thumb holds the right button, an index finger the left one; Windows' clicks from the trackpad are blocked.</summary>
    public bool Clicks
    {
        get => _clicks;
        set
        {
            _clicks = value;
            if (!value)
                foreach (Finger f in _fingers.Values)
                    Release(f);
            _log($"game hand: finger buttons {(value ? "ON" : "OFF")}");
        }
    }

    /// <summary>One thing to send: a move (Dx, Dy) or a button (Flag); Msg is the message the hook will see, for timing.</summary>
    private readonly record struct Send(int Dx, int Dy, uint Flag, int Msg, string What);

    private readonly BlockingCollection<Send> _sends = new();
    private Thread? _sender, _hooker;
    private uint _hookThread;
    private const int SlowSendMs = 30;

    /// <summary>Starts the sender and the hook. The hook stays in while the probe runs (it lets everything through until
    /// an option is on): it also watches Windows' own pointer to learn its speed.</summary>
    public void Start()
    {
        _sender = new Thread(SendLoop) { IsBackground = true, Priority = ThreadPriority.Highest, Name = "probe sender" };
        _sender.Start();
        using var ready = new ManualResetEventSlim();
        _hooker = new Thread(() =>
        {
            _hookThread = Win32.GetCurrentThreadId();
            _hook = Win32.SetWindowsHookEx(Win32.WH_MOUSE_LL, _proc, Win32.GetModuleHandle(null), 0);
            int error = Marshal.GetLastWin32Error();
            ready.Set();
            if (_hook == IntPtr.Zero)
            {
                _log($"game hand: hook FAILED, error {error}");
                return;
            }
            Application.Run();   // until Dispose posts WM_QUIT
            Win32.UnhookWindowsHookEx(_hook);
            _hook = IntPtr.Zero;
        }) { IsBackground = true, Priority = ThreadPriority.Highest, Name = "probe hook" };
        _hooker.SetApartmentState(ApartmentState.STA);
        _hooker.Start();
        ready.Wait();
    }

    private void SendLoop()
    {
        Send? next = null;
        while (next is not null || _sends.TryTake(out Send taken, Timeout.Infinite) && (next = taken) is not null)
        {
            Send s = next.Value;
            next = null;
            // moves that waited behind a slow send go as one
            while (s.Flag == 0 && _sends.TryTake(out Send more))
            {
                if (more.Flag != 0)
                {
                    next = more;
                    break;
                }
                s = s with { Dx = s.Dx + more.Dx, Dy = s.Dy + more.Dy };
            }
            long start = Stopwatch.GetTimestamp();
            if (s.Flag == 0)
                Win32.PlaceBy(s.Dx, s.Dy);
            else
            {
                if (s.Msg != 0)
                {
                    _sentWhat = s.What;
                    _sentMsg = s.Msg;
                    Volatile.Write(ref _sentTicks, start);
                }
                Win32.Mouse(s.Flag);
            }
            if (Ms(start) > SlowSendMs)
                _log($"game hand: SLOW send, {(s.Flag == 0 ? "move" : s.What)} took {Ms(start):0} ms");
        }
    }

    /// <summary>Windows' pixels per mm, slow to fast strokes; null where not learned yet.</summary>
    public double?[] LearnedCurve()
    {
        var v = new double?[_learnPx.Length];
        for (int i = 0; i < v.Length; i++)
            v[i] = _learnMm[i] >= LearnedMm ? _learnPx[i] / _learnMm[i] : null;
        return v;
    }

    /// <summary>Windows' speed as learned so far, slow to fast strokes, for the window.</summary>
    public string Learned
    {
        get
        {
            var parts = new List<string>();
            for (int i = 0; i < _learnPx.Length; i++)
                parts.Add(_learnMm[i] >= LearnedMm ? $"{_learnPx[i] / _learnMm[i]:0.0}" : "·");
            return string.Join("  ", parts) + " px per mm";
        }
    }

    private bool PadActive => Snapshot.Length > 0 || _clock.ElapsedMilliseconds - Volatile.Read(ref _lastTouchMs) < ActiveAfterMs;

    private IntPtr Hook(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode < 0)
            return Win32.CallNextHookEx(_hook, nCode, wParam, lParam);
        var m = Marshal.PtrToStructure<Win32.MSLLHOOKSTRUCT>(lParam);
        if ((m.flags & Win32.LLMHF_INJECTED) != 0)
        {
            if (_sentTicks != 0 && (int)wParam == _sentMsg)
            {
                LastButtonMs = Ms(_sentTicks);
                _log($"game hand: {_sentWhat} back from Windows' input queue after {LastButtonMs:0.0} ms");
                _sentTicks = 0;
            }
            return Win32.CallNextHookEx(_hook, nCode, wParam, lParam);   // ours (and any other program's)
        }

        int msg = (int)wParam;
        if (msg == Win32.WM_MOUSEMOVE)
        {
            // Windows' own pointer from the trackpad: how far it went, for learning its speed.
            if (_havePt && !_drive)
                _winPx += Math.Sqrt(Math.Pow(m.pt.X - _lastPt.X, 2) + Math.Pow(m.pt.Y - _lastPt.Y, 2));
            _lastPt = m.pt;
            _havePt = true;
        }
        uint bit = msg switch
        {
            Win32.WM_LBUTTONDOWN or Win32.WM_LBUTTONUP => 1,
            Win32.WM_RBUTTONDOWN or Win32.WM_RBUTTONUP => 2,
            Win32.WM_MBUTTONDOWN or Win32.WM_MBUTTONUP => 4,
            _ => 0,
        };
        bool down = msg is Win32.WM_LBUTTONDOWN or Win32.WM_RBUTTONDOWN or Win32.WM_MBUTTONDOWN;
        bool up = msg is Win32.WM_LBUTTONUP or Win32.WM_RBUTTONUP or Win32.WM_MBUTTONUP;

        // An up whose down was blocked is blocked too, wherever the finger is by then.
        if (up && (_swallowedDowns & bit) != 0)
        {
            _swallowedDowns &= ~bit;
            return 1;
        }
        // Only while the trackpad is touched: a real mouse keeps working (and is the way out).
        if (PadActive)
        {
            if (msg == Win32.WM_MOUSEMOVE && _drive)
            {
                BlockedMoves++;
                return 1;
            }
            // Windows' clicks (a press, a tap, two fingers' right click) go through unless the fingers are the buttons.
            if (down && _clicks)
            {
                _swallowedDowns |= bit;
                BlockedClicks++;
                return 1;
            }
            // A second finger moving would scroll: the probe drives the pointer, so none from the trackpad.
            if (msg is Win32.WM_MOUSEWHEEL or Win32.WM_MOUSEHWHEEL && _drive)
            {
                BlockedScrolls++;
                return 1;
            }
        }
        return Win32.CallNextHookEx(_hook, nCode, wParam, lParam);
    }

    public void OnFrame(TouchFrame f)
    {
        long start = Stopwatch.GetTimestamp();
        long now = _clock.ElapsedMilliseconds;
        if (f.SurfaceWidthMm > 1)
        {
            WidthMm = f.SurfaceWidthMm;
            HeightMm = f.SurfaceHeightMm;
        }

        double moveX = 0, moveY = 0;
        var seen = new HashSet<int>();
        foreach (TouchContact c in f.Contacts)
        {
            if (!_firstSeen.ContainsKey(c.Id))
                _firstSeen[c.Id] = start;
            // On the pad from the first frame it shows any contact to the last: the trackpad says "touching" (Tip) only
            // past a light press, ~10-20 ms after the finger lands and again before it has left (its size still
            // there). A button follows the whole touch, so a slow lift doesn't let go early (user 2026-12-15).
            bool onPad = c.Tip || (c.MajorRaw >= 0 && c.MajorMm > 0);
            if (!onPad)
                continue;
            seen.Add(c.Id);
            double x = c.X * WidthMm, y = c.Y * HeightMm;
            if (!_fingers.TryGetValue(c.Id, out Finger? fg))
            {
                fg = new Finger { Id = c.Id, X = x, Y = y, LandMs = now, MajorMm = c.MajorMm, MinorMm = c.MinorMm, AngleDeg = c.AngleDeg, Palm = c.IsPalm };
                Land(fg);
                _fingers[c.Id] = fg;
            }
            else if (c.Id == _moverId && c.Tip && fg.Tip)
            {
                // the pointer only from firm frames: a light landing or lift wobbles
                moveX += x - fg.X;
                moveY += y - fg.Y;
            }
            fg.Tip = c.Tip;
            fg.X = x;
            fg.Y = y;
            fg.MajorMm = c.MajorMm;
            fg.MinorMm = c.MinorMm;
            fg.AngleDeg = c.AngleDeg;
            fg.Palm = c.IsPalm;
        }
        foreach (int id in _fingers.Keys.Where(id => !seen.Contains(id)).ToList())
        {
            Lift(_fingers[id], now);
            _fingers.Remove(id);
        }
        foreach (int id in _firstSeen.Keys.Where(id => !f.Contacts.Any(c => c.Id == id)).ToList())
            _firstSeen.Remove(id);
        if (_fingers.Count > 0)
            _lastTouchMs = now;

        long dt = Math.Max(now - _lastFrameMs, 1);
        if (_drive && (moveX != 0 || moveY != 0))
            Move(moveX, moveY, dt);
        else if (!_drive)
            Learn(moveX, moveY, now);
        if (_fingers.Count > 0)
        {
            _gapMax = Math.Max(_gapMax, now - _lastFrameMs);
            if (now - _lastFrameMs < 3)
                _bunchedThisSecond++;
        }
        _lastFrameMs = now;
        Snapshot = _fingers.Values.Select(x => (Finger)x.Copy()).ToArray();

        WorkUs = (Stopwatch.GetTimestamp() - start) * 1e6 / Stopwatch.Frequency;
        _framesThisSecond++;
        if (now - _secondStart >= 1000)
        {
            FrameRate = _framesThisSecond;
            LongestGapMs = (int)_gapMax;
            Bunched = _bunchedThisSecond;
            _bunchedThisSecond = 0;
            if ((_drive || _clicks) && _landsThisSecond > 0)
                _log($"game hand: last second {FrameRate} frames, {Bunched} came bunched, longest gap while touching {LongestGapMs} ms, {_landsThisSecond} landings, in front: {Win32.FrontApp()}");
            _landsThisSecond = 0;
            _gapMax = 0;
            _framesThisSecond = 0;
            _secondStart = now;
        }
    }

    /// <summary>One finger alone moving, Windows moving the pointer: every 40 ms, the pointer's travel against the
    /// finger's goes into the bucket of that finger speed.</summary>
    private void Learn(double mmX, double mmY, long now)
    {
        bool alone = _fingers.Count == 1 && _moverId >= 0;
        if (!alone)
        {
            _windowStart = -1;
            return;
        }
        if (_windowStart < 0)
        {
            _windowStart = now;
            _winPxStart = _winPx;
            _fingerMm = 0;
            return;
        }
        _fingerMm += Math.Sqrt(mmX * mmX + mmY * mmY);
        long span = now - _windowStart;
        if (span < 40)
            return;
        double winPx = _winPx - _winPxStart;
        if (_fingerMm > 0.3 && winPx > 0)
        {
            int b = Bucket(_fingerMm / span);
            _learnPx[b] += winPx;
            _learnMm[b] += _fingerMm;
        }
        _windowStart = now;
        _winPxStart = _winPx;
        _fingerMm = 0;
    }

    private static double Ms(long since) => (Stopwatch.GetTimestamp() - since) * 1000.0 / Stopwatch.Frequency;

    private static int Bucket(double speed)
    {
        int b = 0;
        while (b < SpeedEdges.Length && speed >= SpeedEdges[b])
            b++;
        return b;
    }

    /// <summary>Pixels per mm at this finger speed: Windows' learned curve (the nearest learned bucket), else the guess.</summary>
    private double GainAt(double speed)
    {
        if (MatchWindows)
        {
            int b = Bucket(speed);
            for (int d = 0; d < _learnPx.Length; d++)
                foreach (int i in new[] { b - d, b + d })
                    if (i >= 0 && i < _learnPx.Length && _learnMm[i] >= LearnedMm)
                        return _learnPx[i] / _learnMm[i];
        }
        double gain = Gain;
        if (Faster)
            gain *= 1 + Math.Min(speed / 0.15, 1.5);   // up to 2.5x past 150 mm/s
        return gain;
    }

    private void Move(double mmX, double mmY, long dtMs)
    {
        double gain = GainAt(Math.Sqrt(mmX * mmX + mmY * mmY) / dtMs);
        _carryX += mmX * gain;
        _carryY += mmY * gain;
        int px = (int)Math.Truncate(_carryX), py = (int)Math.Truncate(_carryY);
        if (px == 0 && py == 0)
            return;
        _carryX -= px;
        _carryY -= py;
        _sends.Add(new Send(px, py, 0, 0, ""));
    }

    private Role Classify(Finger fg)
    {
        Finger? mover = _moverId >= 0 && _fingers.TryGetValue(_moverId, out Finger? m) ? m : null;
        if (mover == null)
        {
            // Nothing down: this is the moving finger. Otherwise (the thumb still held, say) it is the moving finger
            // when it lands near where that one lifted, or well above a held thumb.
            if (_fingers.Count == 0 || double.IsNaN(_lastMoverX))
                return Role.Mover;
            if (Math.Abs(fg.X - _lastMoverX) < BackNearMm && Math.Abs(fg.Y - _lastMoverY) < BackNearMm)
                return Role.Mover;
            if (_fingers.Values.Any(o => o.Role == Role.Thumb && o.Y - fg.Y > ThumbBelowMm))
                return Role.Mover;
            Role r = Relative(fg.X - _lastMoverX, fg.Y - _lastMoverY);
            return r == Role.Other ? Role.Mover : r;
        }
        return Relative(fg.X - mover.X, fg.Y - mover.Y);
    }

    private static Role Relative(double dx, double dy)
    {
        if (dy > ThumbBelowMm)
            return Role.Thumb;
        if (dx > RingRightMm)
            return Role.Ring;
        if (dx < -IndexLeftMm)
            return Role.Index;
        return Role.Other;
    }

    private void Land(Finger fg)
    {
        Finger? mover = _moverId >= 0 && _fingers.TryGetValue(_moverId, out Finger? m) ? m : null;
        fg.Role = Classify(fg);
        if (fg.Role == Role.Mover)
            _moverId = fg.Id;
        string from = mover != null ? $"{fg.X - mover.X:+0;-0} {fg.Y - mover.Y:+0;-0} mm from the moving finger"
                    : !double.IsNaN(_lastMoverX) ? $"{fg.X - _lastMoverX:+0;-0} {fg.Y - _lastMoverY:+0;-0} mm from where it lifted"
                    : "first finger";
        LastRole = fg.Role;
        (LastDx, LastDy) = mover != null ? (fg.X - mover.X, fg.Y - mover.Y)
                         : !double.IsNaN(_lastMoverX) ? (fg.X - _lastMoverX, fg.Y - _lastMoverY) : (0, 0);
        LastLanding = $"{fg.Role}: {from}, size {fg.MajorMm:0.0} x {fg.MinorMm:0.0} mm{(fg.Palm ? ", palm?" : "")}";
        _landsThisSecond++;
        if (_firstSeen.TryGetValue(fg.Id, out long seen) && Ms(seen) >= 1)
            LastLanding += $", seen {Ms(seen):0} ms before it touched";
        _log("game hand: landed " + LastLanding);

        if (!_clicks)
            return;
        (uint down, uint upFlag) = fg.Role switch
        {
            Role.Thumb => (Win32.MOUSEEVENTF_RIGHTDOWN, Win32.MOUSEEVENTF_RIGHTUP),
            Role.Index => (Win32.MOUSEEVENTF_LEFTDOWN, Win32.MOUSEEVENTF_LEFTUP),
            _ => (0u, 0u),
        };
        if (down == 0)
            return;
        bool thumb = fg.Role == Role.Thumb;
        _sends.Add(new Send(0, 0, down, thumb ? Win32.WM_RBUTTONDOWN : Win32.WM_LBUTTONDOWN, thumb ? "right down" : "left down"));
        fg.Up = upFlag;
    }

    private void Lift(Finger fg, long now)
    {
        if (fg.Id == _moverId)
        {
            _moverId = -1;
            _lastMoverX = fg.X;
            _lastMoverY = fg.Y;
        }
        if (fg.Role != Role.Mover)
            _log($"game hand: {fg.Role} lifted after {now - fg.LandMs} ms");
        Release(fg);
    }

    private void Release(Finger fg)
    {
        if (fg.Up == 0)
            return;
        _sends.Add(new Send(0, 0, fg.Up, 0, "button up"));
        fg.Up = 0;
    }

    /// <summary>Call on the input thread: lets go of any held button, then ends the sender and the hook.</summary>
    public void Dispose()
    {
        _drive = false;
        Clicks = false;
        _sends.CompleteAdding();
        _sender?.Join(1000);
        if (_hookThread != 0)
            Win32.PostThreadMessage(_hookThread, Win32.WM_QUIT, IntPtr.Zero, IntPtr.Zero);
        _hooker?.Join(1000);
    }
}
