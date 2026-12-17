using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace CuttingBoard.Agent;

/// <summary>
/// The input thread (Phase 4): the firm press and the number pad. Pressing harder than a click runs the action picked
/// in the settings app's Gestures list, its Firm press row (<c>FirmPress.On</c>, <c>FirmPress.Action</c>,
/// <c>FirmPress.Shortcut</c>), instead of clicking; the same kind of press turns the number pad on and off (the
/// Number pad page's Turn on: by default a firm press on the bottom-right corner (Enter) held for a second). A click made while a
/// finger is on the trackpad is held back for up to 120 ms (a low-level mouse hook swallows the button-down) to see
/// whether the press turns firm (pressure 150 by default: Phase 2 measured normal clicks peaking at 65-128, presses made
/// hard in one go passing 150 after 23-44 ms):
/// <list type="bullet">
/// <item>firm where the number pad's press is: the hold starts (the countdown's ticks, the pill fills); kept
/// for the hold time the pad turns on or off, let go early the firm press action runs instead (if one is on);</item>
/// <item>firm elsewhere: the action runs, the click (down and up) never reaches the app;</item>
/// <item>the finger lifts first: the click is replayed at once, down and up;</item>
/// <item>the pointer moves more than 4 px: the down is replayed, so a drag starts;</item>
/// <item>120 ms pass: the down is replayed and the button stays down as long as it is held.</item>
/// </list>
/// While the number pad is on, the trackpad's pointer moves and scrolls are dropped, and a click types the key under
/// the finger that clicked: the one whose pressure rose the most, so other fingers may rest on the keys (the Typing
/// panel). A tap types nothing: Windows' tap-to-click comes without the trackpad's button. With Type with on Touch a finger
/// types by landing on a key instead, and every click and tap is dropped (TouchTyping). Runs on its own thread with its own hidden window, so the hook never waits on the
/// tray's work (a battery read): a slow hook delays every click and Windows drops hooks that time out. Hook and touch
/// input are only on while something needs them; off costs nothing.
/// </summary>
internal static unsafe class FirmPress
{
    private static int s_threshold = Settings.FirmPressThresholdDefault;   // set on the Click page (130-220)
    private const uint HoldMs = 120;
    // a click where the number pad's press is waits longer: a press built up slowly passes the firm line later than one
    // made hard in one go (Phase 2: 23-44 ms), and a corner hold that misses the wait can't start at all
    private const uint PadWaitMs = 350;
    private const uint TwoWaitMs = 1500;   // two fingers clicking: how long the right click waits for a firm press
    private const int MoveSlopPx = 4, HoldSlopPx = 12;   // a firm hold may roll the finger a little
    private const long TouchFreshMs = 100;   // a frame with a finger this recent: the click comes from the trackpad
    // the bottom-right corner, Enter's key (two rows tall), as on the Number pad page (it was the top right, ⌫, until ⌫
    // was to repeat: user 2026-12-13)
    private const float CornerX = 0.75f, CornerY = 0.6f;

    private const string WindowClass = "CuttingBoard.Agent.Input";
    private const uint WmReload = Native.WM_APP + 1, WmReplayDown = Native.WM_APP + 2, WmReplayClick = Native.WM_APP + 3,
        WmRecord = Native.WM_APP + 8, WmPause = Native.WM_APP + 9, WmListenEnd = Native.WM_APP + 11, WmListenShow = Native.WM_APP + 12, WmTapDrag = Native.WM_APP + 13, WmReplaySent = Native.WM_APP + 14, WmHidePill = Native.WM_APP + 15, WmListenClick = Native.WM_APP + 19, WmZone = Native.WM_APP + 16, WmHand = Native.WM_APP + 17, WmZoneHold = Native.WM_APP + 18, WmPadToggle = Native.WM_APP + 4, WmHoldLetGo = Native.WM_APP + 5, WmPadKey = Native.WM_APP + 6, WmLogDown = Native.WM_APP + 7;
    private const nuint HoldTimer = 1, PadHoldTimer = 2, IdleTimer = 3, KeyTimer = 4, RepeatTimer = 5, GestureTimer = 6, ListenTimer = 7, DownTimer = 8, TimeTimer = 9, ProfileTimer = 10;
    private const uint TimeStaysMs = 900;   // a slide's pill, after the fingers lift (or until the pointer moves)
    // no frame for this long: the fingers are gone, though the trackpad never said so
    private const uint GestureLiftMs = 150;
    // Hold to repeat: ⌫ and the arrows again after this long held, then this often
    private const uint RepeatDelayMs = 450, RepeatEveryMs = 70;
    // Type with Firm click: the clicking finger presses at least this hard (normal clicks peak 65-128; under the firm line)
    private const int FirmClickPressure = 110;
    // a number pad key types this long after the press, not when it's let go: long enough to see the press turn firm
    // (the off press; Phase 2: firm presses pass 150 after 23-44 ms), short enough to feel at once
    private const uint KeyWaitMs = 45;

    // Holding: a click held back; Firm: the action ran (its up is dropped); Replayed: the click went on; PadHold: a firm
    // press held to turn the number pad on or off; PadKey: a key of the number pad is down; Dropped: the rest of this
    // press (up included) is dropped
    private enum State { Idle, Holding, Firm, Replayed, PadHold, PadKey, Dropped }

    // the press before, for the second click of a double-click
    private static long s_prevDownMs = long.MinValue / 2;
    private static int s_prevDownX, s_prevDownY;
    private static bool s_second;
    private const int DoubleSlopPx = 8;

    private static IntPtr s_hwnd, s_hook;
    private static State s_state;
    private static bool s_right;   // the press is a right click (two fingers clicking)
    private static int s_downX, s_downY;
    private static long s_lastTouchMs = long.MinValue;
    private static Touch s_touch, s_downTouch;
    private static string s_action = Settings.FirmPressDefault;
    private static string s_shortcut = "";
    private static bool s_firmOn, s_padAllowed;
    private static string s_padTurnOn = Settings.NumberPadTurnOns[0];
    private static int s_padHoldMs = 1000, s_padTicks;
    private static bool s_zoneHold;   // the hold under way was started by a zone
    private static long s_padHoldStart;
    private static (double At, PatternTap Tap)[] s_ticks = Array.Empty<(double, PatternTap)>();
    private static bool s_keyTyped;   // this press's key went out already
    private static long s_downMs;     // when this press's click went down
    private static int s_downPeak;    // the highest pressure since then, while it was held back
    private static bool s_padPlace;   // this press began where the number pad's press is
    private static uint s_upMsg;      // the button-up that ends this press

    // typing (the Typing panel): each finger on the pad, the one that clicked. The key is decided once, at the press
    // (the first frame with the trackpad's button down); letting go never types (user 2026-12-13).
    private struct Finger
    {
        public int Id, P, Rise;
        public float X, Y, FirstX, FirstY;
        public bool Pressed;   // this finger's press is used up: it can press again once it eases off
        public long LandedMs;  // when it touched down
        public bool Palm;
        public Land Key;       // Type with Touch: what its landing has come to
    }

    // Type with Touch: a finger that landed waits a moment (for a palm to show itself, or a second finger), then
    // types; on Enter it waits until it lifts, as Enter held firmly turns the pad off; Done: nothing more from it
    private enum Land { Done, Settling, Enter }
    private const int SettleMs = 20;        // two or three frames: not felt
    private const int TogetherMs = 40;      // a second finger landing this close to the one that typed: an accident
    private const int PadOnGraceMs = 100;   // fingers already there when the pad turns on type nothing
    // a tap's click comes from Windows after the finger has lifted: later than this it isn't the trackpad's
    private const long TapClickMs = 500;
    private static bool s_typeTouch;
    private static long s_padOnMs, s_landedMs;
    private static int s_repeatFinger = -1;   // the finger holding a key that repeats (-1: none)

    // a press while the button is still down from another (1-2-3 rolled fast, the earlier fingers left on): the trackpad
    // has one button for the whole surface, so the next finger's own pressure says it pressed (Phase 2 and the
    // numpad.log of 2026-12-13: presses reach 61-141 rising 45 and more; resting fingers sit under 50, a neighbour
    // pulled along by a press rises up to about 47)
    // (log of 2026-12-13, 1-2-3 rolled: the third finger pressed at 58-82 while the first held 170-200, so lower)
    private const int RollPress = 50, RollRise = 35, EasedOff = 30;
    // a finger that touched down this recently isn't one a press pulled along: it is the next key on its way down
    private const int FreshFingerMs = 150;

    private const int RiseWindowMs = 150;     // a finger's rise: its pressure now less its lowest in this long before
    private const float CloseRises = 0.85f;   // a second finger rising this much of the first: can't tell, nothing typed
    private const int FirmWindowMs = 150;     // Firm click: firm this soon after the press, or nothing
    private const int Ring = 32;              // pressure samples kept per finger (frames come every 8-11 ms)
    private static readonly Finger[] s_fingers = new Finger[TouchReader.MaxContacts], s_spare = new Finger[TouchReader.MaxContacts];
    private static int s_fingerCount;
    private static readonly Finger[] s_lifted = new Finger[TouchReader.MaxContacts];   // gone since the last frame
    private static int s_liftedCount;
    private static readonly int[,] s_ringP = new int[Ring, Ring];
    private static readonly long[,] s_ringMs = new long[Ring, Ring];
    private static readonly int[] s_ringAt = new int[Ring];
    private static bool s_typeFirm, s_resting = true, s_repeat = true, s_landed;
    private static bool s_decided;      // this press's key is known (or known to be none)
    private static bool s_noKey;        // decided: nothing to type (can't tell the finger, more than one without Resting fingers, not firm)
    private static bool s_mayType;      // the key may go out now (at once, or after the off press's wait)
    private static bool s_onRelease;    // Enter in the corner: also the off hold, so typed when let go (if the hold didn't start)
    private static Finger s_pick;
    private static Touch s_keyAt;
    // while the number pad is on, a press is the trackpad's own button going down and up (its touch frames), not
    // Windows' click: with three fingers on the pad Windows often sends no click at all, or calls it a tap
    private static bool s_button, s_buttonPress;

    /// <summary>A hold let go before it was done: no change; from off, the firm press action instead.</summary>
    private static void HoldLetGo(bool fromOff)
    {
        PadLog.Write($"hold let go or moved after {Environment.TickCount64 - s_padHoldStart} of {s_padHoldMs} ms: no change");
        Native.KillTimer(s_hwnd, PadHoldTimer);
        NumberPad.Progress(-1);
        bool zone = s_zoneHold;
        s_zoneHold = false;
        if (fromOff && s_firmOn && !zone)
        {
            RunAction(s_action, s_shortcut);
            Haptic.Moment(TapMoment.Run, afterClick: true);
        }
    }

    /// <summary>A key's press let go: nothing more types, except Enter in the corner (its hold didn't start), decided at the press.</summary>
    private static void PadKeyUp()
    {
        Native.KillTimer(s_hwnd, KeyTimer);
        Native.KillTimer(s_hwnd, RepeatTimer);
        if (!s_decided)
            PadLog.Write("a tap, not a click: nothing typed");
        else if (s_onRelease && !s_keyTyped && !s_noKey)
        {
            s_mayType = true;
            TryType();
        }
        s_keyTyped = true;
    }

    /// <summary>The trackpad's button went down while the number pad is on: a key's press starts, decided at once.</summary>
    private static void ButtonDown(Touch t, int forced = -1)
    {
        // a key decided before and waiting for its release (Enter in the corner): the next press means it was let go
        if (forced >= 0 && s_state == State.PadKey && s_onRelease && !s_keyTyped && !s_noKey)
        {
            s_mayType = true;
            TryType();
        }
        Native.KillTimer(s_hwnd, PadHoldTimer);
        Native.KillTimer(s_hwnd, RepeatTimer);
        Native.KillTimer(s_hwnd, KeyTimer);
        s_buttonPress = true;
        s_right = false;
        s_downTouch = t;
        s_downMs = Environment.TickCount64;
        s_downPeak = t.Pressure;
        s_downX = s_downY = int.MinValue;   // the hold's slop: from the pointer's place at its next move
        s_state = State.PadKey;
        (s_keyTyped, s_decided, s_noKey, s_onRelease) = (false, false, false, false);
        // in the corner's way only Enter can turn into the off hold, so the others type at once; the other ways wait 45 ms
        // to see whether the press turns firm (the off press)
        s_mayType = true;   // only Enter can turn into the off hold (every way turns off there): the others type at once
        Decide(forced);
        // this press is used up, and so is any finger it pulled along: none types again until it eases off
        for (int i = 0; i < s_fingerCount; i++)
            if (i == forced || s_fingers[i].Id == s_pick.Id
                || (s_fingers[i].Rise >= RollRise && Environment.TickCount64 - s_fingers[i].LandedMs >= FreshFingerMs))
                s_fingers[i].Pressed = true;
        TryType();
    }

    /// <summary>While the button stays down: another finger pressing in on its own (a rolled press) is the next key.</summary>
    private static void RolledPress(Touch t)
    {
        int best = -1;
        int need = s_typeFirm ? FirmClickPressure : RollPress;
        for (int i = 0; i < s_fingerCount; i++)
            if (!s_fingers[i].Pressed && s_fingers[i].P >= need && s_fingers[i].Rise >= RollRise
                && (best < 0 || s_fingers[i].Rise > s_fingers[best].Rise))
                best = i;
        if (best >= 0)
            ButtonDown(t, best);
    }

    /// <summary>
    /// Type with Touch, each frame while the number pad is on:
    /// a finger that landed types its key once settled, or as it lifts when it was quicker than that. Sliding on types
    /// nothing. Enter types as it lifts; pressed firmly it is the off hold, which ends with the trackpad's button (ButtonUp).
    /// </summary>
    private static void TouchTyping(Touch t)
    {
        long now = Environment.TickCount64;
        for (int i = 0; i < s_liftedCount; i++)
        {
            Finger f = s_lifted[i];
            if (f.Id == s_repeatFinger)
                StopRepeat();
            if (s_state == State.PadHold)
                continue;
            if (f.Key == Land.Settling)
                Landed(ref f);
            if (f.Key == Land.Enter)
                TypeTouched(f);
        }
        for (int i = 0; i < s_fingerCount; i++)
        {
            ref Finger f = ref s_fingers[i];
            if (s_state == State.PadHold)
            {
                f.Key = Land.Done;   // the pad is being turned off: nothing else counts
                continue;
            }
            if (f.Key == Land.Settling && now - f.LandedMs >= SettleMs)
                Landed(ref f);
            if (f.Key == Land.Enter && t.Button && f.P >= s_threshold)
            {
                f.Key = Land.Done;
                StopRepeat();
                s_buttonPress = true;   // ButtonUp ends it
                s_right = false;
                s_downTouch = t;
                s_downMs = now;
                s_downX = s_downY = int.MinValue;
                s_keyTyped = false;     // nothing went out for this press: nothing to take back
                PadLog.Write($"touch: Enter firm (pressure {f.P}), hold starts");
                PadPress();
            }
        }
    }

    /// <summary>A settled finger: types its key, waits (Enter), or is nothing (a palm, a second finger landing with another).</summary>
    private static void Landed(ref Finger f)
    {
        f.Key = Land.Done;
        if (f.Palm || f.LandedMs - s_landedMs < TogetherMs)
        {
            PadLog.Write($"touch: nothing ({(f.Palm ? "a palm" : "landed together with another finger")})");
            return;
        }
        s_landedMs = f.LandedMs;
        if (InCorner(KeyPlace(f)))
            f.Key = Land.Enter;
        else
            TypeTouched(f);
    }

    /// <summary>The key a finger landed on counts, wherever it slid after.</summary>
    private static Touch KeyPlace(Finger f) => new(true, f.P, 1, f.FirstX, f.FirstY);

    private static void TypeTouched(Finger f)
    {
        Touch at = KeyPlace(f);
        PadLog.Write($"touch: p{f.P} -> {NumberPad.Name(at)}");
        StopRepeat();
        NumberPad.Type(at);
        if (s_repeat && f.Key != Land.Enter && NumberPad.LastRepeats)
        {
            s_repeatFinger = f.Id;
            Native.SetTimer(s_hwnd, RepeatTimer, RepeatDelayMs, IntPtr.Zero);
        }
    }

    private static void StopRepeat()
    {
        s_repeatFinger = -1;
        Native.KillTimer(s_hwnd, RepeatTimer);
    }

    /// <summary>The trackpad's button came up: the press ends (a key, or the off hold let go early).</summary>
    private static void ButtonUp()
    {
        s_buttonPress = false;
        State was = s_state;
        s_state = State.Idle;
        if (was == State.PadHold)
            HoldLetGo(fromOff: false);
        else if (was == State.PadKey)
            PadKeyUp();
    }

    /// <summary>Starts the input thread; it reads the settings and turns itself on when something needs it.</summary>
    public static void Start()
    {
        var t = new Thread(Run) { IsBackground = true, Name = "CuttingBoard input", Priority = ThreadPriority.Highest };   // Windows waits for its hook only so long
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
    }

    /// <summary>Settings changed (from the tray's thread): read them again on the input thread.</summary>
    public static void Reload()
    {
        if (s_hwnd != IntPtr.Zero)
            Native.PostMessage(s_hwnd, WmReload, IntPtr.Zero, IntPtr.Zero);
    }

    /// <summary>The settings app records a gesture (its window), or is done (zero).</summary>
    public static void Record(IntPtr window)
    {
        if (s_hwnd != IntPtr.Zero)
            Native.PostMessage(s_hwnd, WmRecord, window, IntPtr.Zero);
    }

    /// <summary>The settings app pauses gestures and the desktop loop while it is in front (its window), or no longer (zero).</summary>
    public static void Pause(IntPtr window)
    {
        if (s_hwnd != IntPtr.Zero)
            Native.PostMessage(s_hwnd, WmPause, window, IntPtr.Zero);
    }

    /// <summary>The tray's Number pad item: on or off (on the input thread).</summary>
    public static void TogglePad()
    {
        if (s_hwnd != IntPtr.Zero)
            Native.PostMessage(s_hwnd, WmPadToggle, IntPtr.Zero, IntPtr.Zero);
    }

    /// <summary>The number pad may be used (the Number pad page's switch): the tray offers it only then.</summary>
    public static bool PadAllowed => Settings.GetBool(Settings.NumberPadOn, false);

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

    /// <summary>Reads the settings; hook and touch input on while the firm press or the number pad needs them.</summary>
    private static void Apply()
    {
        Settings.UpgradeFirmPress();
        s_action = Settings.Get(Settings.FirmPressAction, Settings.FirmPressDefault);
        s_shortcut = Settings.Get(Settings.FirmPressShortcut, "");
        (s_action, s_shortcut) = Settings.Upgraded(s_action, s_shortcut);
        s_threshold = Settings.FirmThreshold;
        // Firm Press, then Draw starts with a firm press too: off with Firm press (user 2026-12-16)
        // gestures are drawn after lifting, always (user 2026-12-17: drawing without lifting was bad to use)
        s_pressDraw = Settings.GetBool(Settings.FirmPressOn, false);
        s_drawWithin = Settings.DrawWithinMs;
        Listen.Colors(Settings.Get(Settings.Theme, "ink"));
        Listen.Place = Settings.Get(Settings.GesturesPillPlace, "By the pointer");
        // the firm press's own action: on, with one (Nothing: the press only starts gestures)
        s_firmOn = Settings.GetBool(Settings.FirmPressOn, false) && s_action != Settings.FirmPressNothing
            && (s_action != "Custom shortcut" || Keys.Parse(s_shortcut).Length > 0);
        s_padAllowed = PadAllowed;
        s_padTurnOn = Settings.NumberPadTurnOnNow;
        s_padHoldMs = Settings.NumberPadHoldMs;
        s_ticks = Settings.NumberPadHoldTicks();
        s_typeFirm = Settings.NumberPadTypeWithNow == "Firm click";
        s_typeTouch = Settings.NumberPadTypeWithNow == "Touch";
        if (!s_typeTouch && s_repeatFinger >= 0)
            StopRepeat();
        s_resting = Settings.GetBool(Settings.NumberPadResting, true);
        s_repeat = Settings.GetBool(Settings.NumberPadRepeat, true);
        s_landed = Settings.NumberPadBetweenNow == "The key you were on";
        NumberPad.Read();
        DesktopLoop.Read();
        Gestures.Read();
        Zones.Read();
        Profiles.Read(ProfileChanged);
        if (Profiles.Watching)
            Native.SetTimer(s_hwnd, ProfileTimer, 250, IntPtr.Zero);
        else
            Native.KillTimer(s_hwnd, ProfileTimer);
        if (!s_padAllowed && NumberPad.IsOn)
            SetPad(false);
        Hook();
    }

    /// <summary>The hook and touch input on when anything listens, off otherwise. The desktop loop and gestures that start
    /// on touch need only the touches, never the mouse hook.</summary>
    private static void Hook()
    {
        bool on = s_firmOn || s_pressDraw || Zones.NeedsHook || Profiles.AreaMoved || Gestures.FirmOne || Gestures.FirmMany || Gestures.RecorderOpen || NumberPad.IsOn || (s_padAllowed && s_padTurnOn != "From the tray");
        bool touches = on || DesktopLoop.On || Gestures.On;
        if (Profiles.Game)
            on = touches = GameZones.On || Profiles.AreaMoved;   // the game gets Windows' own clicks; touches only for its zones and a moved right-click area
        if (touches && !s_touching)
            s_touching = TouchReader.Start(s_hwnd);
        if (on && s_hook == IntPtr.Zero)
            s_hook = Native.SetWindowsHookEx(Native.WH_MOUSE_LL, &Hook, Native.GetModuleHandle(null), 0);
        else if (!on && s_hook != IntPtr.Zero)
        {
            if (s_state == State.Holding)
                ReplayDown();   // don't leave a held click behind
            Native.UnhookWindowsHookEx(s_hook);
            s_hook = IntPtr.Zero;
            s_out = s_replayPending = s_replayLetGo = false;   // its release can't be seen any more
            s_state = State.Idle;
            s_drawing = false;
            HideDrawPill();
        }
        if (!touches && s_touching)
        {
            TouchReader.Stop();
            s_touching = false;
        }
    }

    /// <summary>Another profile runs: its zones; in a game everything here lets go, and listens again after.</summary>
    private static void ProfileChanged()
    {
        GameZones.Release();
        if (s_gameLeft)
        {
            s_gameLeft = false;
            Send(right: false, down: false, up: true);
        }
        Zones.Use();
        if (Profiles.Game)
        {
            if (Slide.On)
                EndSlide();
            if (NumberPad.IsOn)
                SetPad(false);
            // nothing of a press or gesture under way may come out in the game as a late click
            foreach (nuint timer in new[] { HoldTimer, PadHoldTimer, KeyTimer, RepeatTimer, GestureTimer, DownTimer })
                Native.KillTimer(s_hwnd, timer);
            Gestures.Drop();
            // a press held back: the whole click now, as its release may pass before a replayed press would; one being
            // sent: let go after it. No button stays down in the game.
            if (s_state == State.Holding)
            {
                s_state = State.Idle;
                Click(down: true, up: true);
            }
            else if (s_replayPending)
                Send(s_replayRight, down: false, up: true);
            s_touchingNow = s_button = false;
        }
        Hook();
    }

    private static bool s_touching;
    private static bool s_touchingNow;   // the last frame had a finger
    private static bool s_downButton;   // the trackpad's button has been down in the press held back: a click, no tap

    private static void SetPad(bool on)
    {
        NumberPad.SetOn(on);
        s_padOnMs = Environment.TickCount64;
        if (s_repeatFinger >= 0)
            StopRepeat();
        if (on)
            Native.SetTimer(s_hwnd, IdleTimer, 1000, IntPtr.Zero);
        else
            Native.KillTimer(s_hwnd, IdleTimer);
        Hook();
    }

    /// <summary>Longer than this on one message and Windows may let mouse events past the hook: written down.</summary>
    private const int StallMs = 100;

    [UnmanagedCallersOnly]
    private static IntPtr WndProc(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam)
    {
        long began = Environment.TickCount64;
        IntPtr answer = Handle(hwnd, msg, wParam, lParam);
        long took = Environment.TickCount64 - began;
        if (took >= StallMs)
            Gestures.Log($"input: held up {took} ms by message 0x{msg:X}, {wParam}");
        return answer;
    }

    private static IntPtr Handle(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam)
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
                case WmLogDown:
                {
                    Touch u = NumberPad.Upright(s_downTouch);
                    PadLog.Write($"{(s_right ? "right " : "")}click at ({s_downTouch.X:0.00}, {s_downTouch.Y:0.00}), as held ({u.X:0.00}, {u.Y:0.00}), {Settings.NumberPadTurnNow}: "
                        + (wParam != IntPtr.Zero ? "in the corner, waits for firm" : "not in the corner (x 0.75 and over, y 0.30 and under)"));
                    return 0;
                }
                case WmRecord:
                    Gestures.Record(wParam);
                    s_drawing = false;
                    HideDrawPill();
                    if (wParam != IntPtr.Zero && NumberPad.IsOn)
                        SetPad(false);   // its presses would type
                    Hook();
                    return 0;
                case WmZone:
                    RunZone((int)wParam, afterClick: lParam != IntPtr.Zero);
                    return 0;
                case WmZoneHold:
                    if (s_state == State.PadHold)
                        ZoneHold((int)wParam);
                    return 0;
                case WmHand:
                    Gestures.Log(wParam == 2 ? $"beside the right-click area: made a left click ({lParam} finger{(lParam == 1 ? "" : "s")} down)"
                        : $"hand: {(wParam != IntPtr.Zero ? "right" : "left")} click, Windows' own ({lParam} fingers down)");
                    return 0;
                case WmTapDrag:
                    Gestures.Log($"click: Windows' tap and drag, {wParam} ms");
                    return 0;
                case WmHidePill:
                case Native.WM_TIMER when wParam == (IntPtr)TimeTimer:
                    if (msg == WmHidePill && Slide.On)
                        return 0;   // the next slide has it already
                    Native.KillTimer(s_hwnd, TimeTimer);
                    if (!Slide.On)
                        Listen.HideTime();
                    return 0;
                case Native.WM_TIMER when wParam == (IntPtr)ProfileTimer:
                    Profiles.Check();
                    return 0;
                case Native.WM_TIMER when wParam == (IntPtr)DownTimer:
                    CheckDown();
                    return 0;
                case WmListenShow:
                    Released();
                    return 0;
                case WmListenClick:
                    EndListen(null, false, why: "clicked again", clickedAgain: true);
                    return 0;
                case WmListenEnd:
                case Listen.WmKey:
                    EndListen(null, false);   // a key, or the mouse moved: no gesture, nothing runs
                    return 0;
                case Native.WM_TIMER when wParam == (IntPtr)ListenTimer:
                    ListenTick();
                    return 0;
                case WmPause:
                    Gestures.Pause(wParam);
                    return 0;
                case Native.WM_TIMER when wParam == (IntPtr)GestureTimer:
                    GestureLifted();
                    return 0;
                case WmReplayDown:
                    if (s_replayLetGo)
                    {
                        // the button came up before this replay ran: the whole click, so no button is left down (a drag
                        // that never ends, user 2026-12-14)
                        s_replayLetGo = s_replayPending = false;
                        Click(down: true, up: true);
                        Gestures.Log("click: let go before its replay, sent as a whole click");
                    }
                    else
                        ReplayDown();
                    return 0;
                case WmReplaySent:
                    ReplaySent();
                    return 0;
                case WmReplayClick:
                    if (s_padPlace)
                        PadLog.Write($"let go after {Environment.TickCount64 - s_downMs} ms, never firm (peak {s_downPeak} of {s_threshold}): a click");
                    else if (s_downPeak * 10 >= s_threshold * 7)
                        Gestures.Log($"click: peak pressure {s_downPeak} of {s_threshold}, close to firm");   // to set the threshold by (user 2026-12-17)
                    Click(down: true, up: true);
                    return 0;
                case WmPadToggle:
                    if ((s_padAllowed || NumberPad.IsOn) && !Profiles.Game)
                        SetPad(!NumberPad.IsOn);
                    return 0;
                case WmHoldLetGo:
                    HoldLetGo(fromOff: wParam != IntPtr.Zero);
                    return 0;
                case WmPadKey:
                    PadKeyUp();
                    return 0;
                case Native.WM_TIMER when wParam == (IntPtr)KeyTimer:
                    // the off press's wait is over: the key may go out (if it's decided, else when it is)
                    Native.KillTimer(hwnd, KeyTimer);
                    if (s_state == State.PadKey)
                    {
                        s_mayType = !s_onRelease;
                        TryType();
                    }
                    return 0;
                case Native.WM_TIMER when wParam == (IntPtr)RepeatTimer:
                    if (s_state == State.PadKey || (s_repeatFinger >= 0 && NumberPad.IsOn))
                    {
                        NumberPad.Repeat();
                        Native.SetTimer(hwnd, RepeatTimer, RepeatEveryMs, IntPtr.Zero);
                    }
                    else
                        Native.KillTimer(hwnd, RepeatTimer);
                    return 0;
                case Native.WM_TIMER when wParam == (IntPtr)HoldTimer:
                    Native.KillTimer(hwnd, HoldTimer);
                    if (s_state == State.Holding)
                    {
                        if (s_padPlace)
                            PadLog.Write($"not firm in {PadWaitMs} ms (peak {s_downPeak} of {s_threshold}): a click");
                        if (s_downButton && !s_button)
                        {
                            // the trackpad's button is up already and its release is on its way, or was missed: the whole
                            // click, and that release is dropped
                            s_state = State.Dropped;
                            Click(down: true, up: true);
                            Gestures.Log("click: the button was up before its replay, sent as a whole click");
                            return 0;
                        }
                        s_state = State.Replayed;
                        ReplayDown();
                    }
                    return 0;
                case Native.WM_TIMER when wParam == (IntPtr)PadHoldTimer:
                    HoldGoesOn();
                    return 0;
                case Native.WM_TIMER when wParam == (IntPtr)IdleTimer:
                    if (NumberPad.IsOn && NumberPad.AutoOffMs > 0 && s_state == State.Idle
                        && Environment.TickCount64 - NumberPad.LastUsedMs >= NumberPad.AutoOffMs)
                        SetPad(false);
                    return 0;
            }
        }
        catch
        {
        }
        return Native.DefWindowProc(hwnd, msg, wParam, lParam);
    }

    /// <summary>On the bottom-right corner (Enter) as the user holds the trackpad (turned, the corner turns with it).</summary>
    private static bool InCorner(Touch t)
    {
        t = NumberPad.Upright(t);
        return t.X >= CornerX && t.Y >= CornerY;
    }

    /// <summary>
    /// The press's key is decided at the first frame with the trackpad's button down (a tap never has it, so it never
    /// types): the finger whose pressure rose the most in the last 150 ms clicked. When a second finger rose nearly as
    /// much (four fifths), or Resting fingers is off and more than one finger is down, nothing is typed: a missed key is
    /// noticed, a wrong digit may not be. Each decision is written to numpad.log.
    /// </summary>
    private static void Decide(int forced = -1)
    {
        s_decided = true;
        if (s_fingerCount == 0)
        {
            s_noKey = true;
            return;
        }
        int best = 0, second = -1;
        for (int i = 1; i < s_fingerCount; i++)
            if (s_fingers[i].Rise > s_fingers[best].Rise)
                (second, best) = (best, i);
            else if (second < 0 || s_fingers[i].Rise > s_fingers[second].Rise)
                second = i;
        if (forced >= 0)
            (best, second) = (forced, -1);   // a rolled press: the finger that pressed in is known
        s_pick = s_fingers[best];
        s_keyAt = s_downTouch with { X = s_landed ? s_pick.FirstX : s_pick.X, Y = s_landed ? s_pick.FirstY : s_pick.Y };
        string why = "";
        if (s_fingerCount > 1 && !s_resting)
            why = "more than one finger, Resting fingers off";
        else if (second >= 0 && s_fingers[second].Rise >= CloseRises * Math.Max(1, s_pick.Rise))
            why = "two fingers rose about the same";
        s_noKey = why.Length > 0;
        // Enter in the corner is the off hold too: typed when let go, so a hold never sends a Backspace first
        s_onRelease = InCorner(s_keyAt);   // Enter: the off hold, whichever way turned it on
        if (s_onRelease)
            s_mayType = false;
        var sb = new System.Text.StringBuilder(forced >= 0 ? "rolled press: " : "press: ");
        for (int i = 0; i < s_fingerCount; i++)
        {
            string key = NumberPad.Name(s_downTouch with { X = s_fingers[i].X, Y = s_fingers[i].Y });
            sb.Append($"{key} p{s_fingers[i].P} +{s_fingers[i].Rise}{(i == best ? "*" : "")}  ");
        }
        PadLog.Write(sb.Append(s_noKey ? "-> nothing (" + why + ")" : "-> " + NumberPad.Name(s_keyAt)).ToString());
    }

    /// <summary>The decided key goes out once it may (Firm click: once the finger presses firmly, within 150 ms).</summary>
    private static void TryType()
    {
        if (s_keyTyped || !s_decided || s_noKey || !s_mayType)
            return;
        if (s_typeFirm && Pressed(s_pick.Id) < FirmClickPressure)
        {
            if (Environment.TickCount64 - s_downMs > FirmWindowMs)
            {
                s_noKey = true;
                PadLog.Write("not a firm click: nothing typed");
            }
            return;
        }
        s_keyTyped = true;
        NumberPad.Type(s_keyAt);
        if (s_repeat && !s_onRelease && NumberPad.LastRepeats)
            Native.SetTimer(s_hwnd, RepeatTimer, RepeatDelayMs, IntPtr.Zero);
    }

    /// <summary>How hard the finger with this id presses now (0: lifted).</summary>
    private static int Pressed(int id)
    {
        for (int i = 0; i < s_fingerCount; i++)
            if (s_fingers[i].Id == id)
                return s_fingers[i].P;
        return 0;
    }

    /// <summary>The fingers of this frame, matched by id to the last (a new one lands where it is), each with its rise:
    /// its pressure now less its lowest in the last 150 ms.</summary>
    private static void Track()
    {
        long now = Environment.TickCount64;
        int n = TouchReader.ContactCount;
        for (int i = 0; i < n; i++)
        {
            Contact c = TouchReader.Contacts[i];
            Finger f = new() { Id = c.Id, P = c.Pressure, X = c.X, Y = c.Y, FirstX = c.X, FirstY = c.Y, LandedMs = now, Palm = c.Palm };
            int slot = c.Id & (Ring - 1);
            bool known = false;
            for (int j = 0; j < s_fingerCount; j++)
                if (s_fingers[j].Id == c.Id)
                {
                    (f.FirstX, f.FirstY, known) = (s_fingers[j].FirstX, s_fingers[j].FirstY, true);
                    f.Pressed = s_fingers[j].Pressed && c.Pressure >= EasedOff;
                    f.LandedMs = s_fingers[j].LandedMs;
                    f.Key = s_fingers[j].Key;
                    f.Palm |= s_fingers[j].Palm;
                    break;
                }
            if (!known && NumberPad.IsOn && s_typeTouch && now - s_padOnMs > PadOnGraceMs)
                f.Key = Land.Settling;
            if (!known)
                for (int k = 0; k < Ring; k++)
                    s_ringMs[slot, k] = long.MinValue;   // a new finger: no history
            int at = s_ringAt[slot] = (s_ringAt[slot] + 1) % Ring;
            s_ringP[slot, at] = c.Pressure;
            s_ringMs[slot, at] = now;
            int low = c.Pressure;
            for (int k = 0; k < Ring; k++)
                if (now - s_ringMs[slot, k] <= RiseWindowMs)
                    low = Math.Min(low, s_ringP[slot, k]);
            f.Rise = c.Pressure - low;
            s_spare[i] = f;
        }
        s_liftedCount = 0;
        for (int j = 0; j < s_fingerCount; j++)
        {
            bool still = false;
            for (int i = 0; i < n; i++)
                still |= s_spare[i].Id == s_fingers[j].Id;
            if (!still)
                s_lifted[s_liftedCount++] = s_fingers[j];
        }
        Array.Copy(s_spare, s_fingers, n);
        s_fingerCount = n;
    }

    private static void OnFrame(Touch t)
    {
        if (Profiles.Game)
        {
            s_touchingNow = t.Touching;
            s_button = t.Button;
            if (t.Touching)
                s_touch = t;
            Track();
            WatchHand();
            GameZones.Frame(t, i => RunZone(i, afterClick: false));
            return;
        }
        DesktopLoop.OnFrame(t);
        if (s_wheelRests && t.Touching && (!s_touchingNow || Environment.TickCount64 - s_lastTouchMs > GestureLiftMs))
            EndWheelRest();   // a new touch: its scrolling is meant
        s_touchingNow = t.Touching;
        WatchDown(t);
        if (s_state == State.Holding)
            s_downButton |= t.Button;
        if (Slide.On)
        {
            s_button = t.Button;
            if (!t.Touching)
            {
                EndSlide();
                return;
            }
            s_lastTouchMs = Environment.TickCount64;
            s_touch = t;
            Native.SetTimer(s_hwnd, GestureTimer, GestureLiftMs, IntPtr.Zero);
            Slide.Frame();
            return;
        }
        if (Listen.On)
        {
            if (t.Touching)
            {
                s_lastTouchMs = Environment.TickCount64;
                s_touch = t;
            }
            s_button = t.Button;
            ListenFrame(t);
            return;
        }
        if (Zones.Frame(t) is int tapped and >= 0)
        {
            s_zoneTapMs = Environment.TickCount64;   // Windows' tap-to-click comes after it: dropped in the hook
            RunZone(tapped, afterClick: false);
        }
        if (!NumberPad.IsOn)
        {
            if (Gestures.Frame(s_drawing) || s_drawing)
            {
                if (t.Touching)
                {
                    Native.SetTimer(s_hwnd, GestureTimer, GestureLiftMs, IntPtr.Zero);
                    if (Gestures.SlideStarts() is Gesture slide)
                    {
                        StartSlide(slide);
                        return;
                    }
                    if (Gestures.Early(out Gesture? g, out bool press))
                        Answer(g, press);   // the pointer stays still until they have all lifted
                }
                else
                    GestureLifted();
            }
        }
        if (s_hook == IntPtr.Zero)
            return;   // touches on for the desktop loop or gestures on touch only
        Track();
        WatchHand();
        bool wasDown = s_button;
        s_button = t.Button;
        if (TouchReader.ButtonKnown && t.Button != wasDown)
        {
            if (t.Button && NumberPad.IsOn)
            {
                if (!s_typeTouch)
                    ButtonDown(t);
            }
            else if (!t.Button && s_buttonPress)
                ButtonUp();   // also when the press turned the pad off
        }
        else if (t.Button && s_buttonPress && s_state == State.PadKey)
            RolledPress(t);
        if (t.Touching)
        {
            s_lastTouchMs = Environment.TickCount64;
            s_touch = t;
        }
        if (NumberPad.IsOn && s_typeTouch)
        {
            TouchTyping(t);
            return;
        }
        if (s_state == State.PadKey && !s_keyTyped)
        {
            // Windows' click (a trackpad that never reports its button): decided at the next frame
            if (!s_decided && !TouchReader.ButtonKnown && t.Touching)
                Decide();
            TryType();
        }
        if (s_state == State.Holding || (s_state == State.Firm && Listen.On && !s_released))
            s_downPeak = Math.Max(s_downPeak, t.Pressure);
        // every recorded gesture starts the same way: a firm press, the fingers set down together (user 2026-12-16; two
        // fingers started on a plain click before, which depended on how they landed and couldn't be told apart)
        if (t.Button && t.Fingers >= 3 && s_state == State.Idle && !s_drawing && !s_manyLogged)
        {
            // why a press of the hand didn't start a gesture (user 2026-12-17: no pill, no tap back, pressing to draw
            // without lifting): once per press
            s_manyLogged = true;
            string why = PressNow(t) < s_threshold ? $"pressure {PressNow(t)} of {s_threshold}, not firm"
                : s_handFrame ? "the hand's own click" : NumberPad.IsOn ? "the number pad is on"
                : !(PressDraws || Gestures.StartsFirm(t.Fingers)) ? "no gesture of these fingers starts firm" : "";
            Gestures.Log($"press of {t.Fingers} fingers: {(why.Length == 0 ? $"firm (pressure {PressNow(t)} of {s_threshold})" : why)}");
        }
        else if (!t.Button)
            s_manyLogged = false;
        if (PressNow(t) < s_threshold)
            return;
        // three fingers and more pressed firmly: Windows sends no click for it, or one of its own gestures
        if (s_state == State.Idle && !s_drawing && t.Button && t.Fingers >= 3 && !s_handFrame && !NumberPad.IsOn && (PressDraws || Gestures.StartsFirm(t.Fingers)))
        {
            if (PressDraws)
                StartListen(fromClick: false);
            else
                WaitForGesture(t.Fingers);
            return;
        }
        if (s_state == State.Holding)
        {
            bool turn = s_padTurnOn switch
            {
                "Hold in the corner" => InCorner(s_downTouch),
                "Hold anywhere" => true,
                "Two-finger press" => t.Fingers >= 2,
                _ => false,
            } && s_padAllowed && !Gestures.Recording;
            // a Firm press zone: its action, unless the number pad's corner is there (that hold is set on purpose)
            int zone = Zones.At(s_downTouch, Zones.Firm);
            if (zone >= 0 && !(turn && s_padTurnOn == "Hold in the corner"))
            {
                if (ZoneHolds(zone))
                    ZoneHold(zone);
                else
                {
                    s_state = State.Firm;
                    Native.KillTimer(s_hwnd, HoldTimer);
                    RunZone(zone, afterClick: true);
                }
            }
            else if (turn)
            {
                PadLog.Write($"firm after {Environment.TickCount64 - s_downMs} ms (pressure {t.Pressure}): {(s_padTurnOn != "Two-finger press" ? "hold starts" : "turns over")}");
                PadPress();
            }
            else if (s_second)
            {
                // the second click of a double-click: only a click, however hard (user 2026-12-17: a double-click froze
                // the pointer); it stays held back and goes out as the click it is
            }
            else if (PressDraws && !s_right)
            {
                // Firm Press, then Draw: the click is held back, the pill takes the front and a gesture may follow; if
                // none does, the click is given back (EndListen)
                s_state = State.Firm;
                Native.KillTimer(s_hwnd, HoldTimer);
                StartListen(fromClick: true);
            }
            else if (Gestures.StartsFirm(t.Fingers) && (t.Fingers == 1 || !s_handFrame))
            {
                // a recorded gesture may follow: the pointer stays still and the fingers are followed until they lift
                // (GestureLifted); a firm press that stays where it is runs the firm press's own action then
                s_state = State.Firm;
                Native.KillTimer(s_hwnd, HoldTimer);
                WaitForGesture(t.Fingers);
            }
            else if (s_firmOn && !s_right)
            {
                s_state = State.Firm;
                Native.KillTimer(s_hwnd, HoldTimer);
                RunAction(s_action, s_shortcut);
                Haptic.Moment(TapMoment.Run, afterClick: true);   // felt: the action ran, not just a click
            }
        }
        else if (s_state == State.PadKey)
        {
            // the number pad is on: every way turns it off the same, Enter held firmly (user 2026-12-13), where the
            // finger that clicked is
            if (InCorner(s_decided ? s_keyAt : s_downTouch))
                PadPress();
        }
    }

    // ---------------------------------------------------------------- Firm Press, then Draw

    private static bool s_pressDraw;
    private static bool s_manyLogged;   // this press of three fingers or more is in the log

    /// <summary>Pointer moves the hook has seen, all told.</summary>
    public static long Moves;

    /// <summary>On, and gestures aren't resting (recording, the Overview in front): there a click is only a click.</summary>
    private static bool PressDraws => s_pressDraw && !Gestures.Paused;   // s_pressDraw: only while Firm press is on
    private static int s_drawWithin = 2000;
    private static long s_shownAt;      // when the pill came up: the time runs from then, fingers down or not (user 2026-12-14)

    // the press is still down (Released not yet): its time hasn't started
    private static bool s_released;
    // listening began from a held-back left click: if nothing is drawn that click is given back, and moving while still
    // pressed makes it a drag
    private static bool s_listenClick;
    // after the press is let go, a shape must start this soon, else the press was only a click (user 2026-12-17: 3 s of a
    // still pointer for a hard click)
    private const long FirstMoveMs = 500;   // was 1000: still felt as a frozen pointer (user 2026-12-17)
    private const long FirstMoveManyMs = 1000;   // more fingers take longer to land (user 2026-12-17: five fingers ran out)
    // moved this far with the button still down: a drag, not a firm press
    private const double DragMm = 4;   // as HandMovedMm: a firm press rolls the finger a little

    /// <summary>
    /// Listens for a gesture: the pill in front and the Ready tap at once, as the press turns firm (user 2026-12-17: the
    /// pointer stopped with nothing to say why until the finger let go), Windows' gestures held, every touch followed.
    /// </summary>
    private static void StartListen(bool fromClick)
    {
        if (Listen.On || Gestures.Recording)
            return;
        Gestures.Listening = true;
        s_wheels = 0;
        s_wheelRests = false;
        s_released = false;
        s_oneFrom = null;
        s_listenClick = fromClick;
        Listen.Start(s_hwnd);
        Listen.Show();
        Haptic.Moment(TapMoment.Ready, afterClick: true);
        Native.SetTimer(s_hwnd, ListenTimer, 15, IntPtr.Zero);
        s_listenAt = Environment.TickCount64;
        Gestures.Log("after the press: listening");
    }

    private static void ListenFrame(Touch t)
    {
        if (!s_released && s_listenClick && t.Button && Mm(t.X - s_downTouch.X, t.Y - s_downTouch.Y) > DragMm)
        {
            ListenDrag();   // moved while still pressed: a drag
            return;
        }
        if (!s_released && !t.Button && TouchReader.ButtonKnown)
            Released();   // the trackpad says the click came up: the finger may stay on it
        bool followed = Gestures.Frame(true);
        if (OneFingerMoved(t))
        {
            // no gesture uses one finger: one finger moving is the pointer, not a shape, so listening ends at once
            // (user 2026-12-17: the pointer stayed frozen after a hard click until the time ran out)
            EndListen(null, true, why: "one finger moved, and no gesture uses one");
            Gestures.Drop();
            s_wheelRests = false;
            return;
        }
        if (t.Touching)
        {
            Native.SetTimer(s_hwnd, GestureTimer, GestureLiftMs, IntPtr.Zero);
            if (Gestures.SlideStarts() is Gesture slide)
            {
                EndListen(null, false, slide: slide);   // the pill and its time are done: the slide lasts while the fingers stay
                StartSlide(slide);
            }
            else if (Gestures.Early(out Gesture? g, out _) && g is not null)
                EndListen(g, false);
        }
        else if (followed)
            ListenLifted();
    }

    private static (double X, double Y)? s_oneFrom;   // where one finger alone set down while listening

    /// <summary>Once the press is let go, one finger alone moved past DragMm, and no gesture of one finger is on.</summary>
    private static bool OneFingerMoved(Touch t)
    {
        if (!s_released || Gestures.OneFinger || !t.Touching || t.Fingers != 1)
        {
            s_oneFrom = null;
            return false;
        }
        s_oneFrom ??= (t.X, t.Y);
        return Mm(t.X - s_oneFrom.Value.X, t.Y - s_oneFrom.Value.Y) > DragMm;
    }

    /// <summary>The fingers lifted while listening: a gesture ends it; the press itself (fingers still) keeps it going.</summary>
    private static void ListenLifted()
    {
        Native.KillTimer(s_hwnd, GestureTimer);
        Gesture? g = Gestures.Lifted(out _);
        if (g is not null)
            EndListen(g, false);
        else if (!Gestures.LastStill)
        {
            Haptic.Moment(TapMoment.No);   // felt only where a finger still rests
            EndListen(null, false);   // a shape that is none of yours: done, nothing runs
        }
        else if (!s_released)
            Released();
    }

    /// <summary>The finger moved while still pressing: a drag. Listening ends and the press goes out, as a held-back click
    /// that moves does (user 2026-12-17).</summary>
    private static void ListenDrag()
    {
        EndListen(null, false, why: "moved while pressed, a drag");
        Gestures.Drop();
        s_wheelRests = false;
        s_state = State.Replayed;
        ReplayDown();
    }

    /// <summary>
    /// The firm press let go, as its click comes up, the finger still on the trackpad or not (user 2026-12-14): now the
    /// pill, and the time starts. The gesture is followed from here, so the finger can draw straight on; one drawn
    /// while still pressing goes on as it was (answered when the fingers lift).
    /// </summary>
    private static void Released()
    {
        if (!Listen.On || s_released)
            return;
        s_released = true;
        if (Gestures.StillSoFar)
            Gestures.Drop();
        Listen.Show();   // shown at the press already (StartListen); here only if that didn't happen
        s_shownAt = Environment.TickCount64;
    }

    /// <summary>Every 15 ms or so, once the pill is up: the line runs down steadily, drawing or not, and when it is out listening
    /// ends, even in the middle of a shape (user 2026-12-14, twice).</summary>
    private static void ListenTick()
    {
        if (!s_released)
            return;
        long now = Environment.TickCount64;
        double used = now - s_shownAt;
        Listen.Progress(1 - used / s_drawWithin);
        if (used >= s_drawWithin)
            EndListen(null, true, drawing: now - s_lastTouchMs <= 60);
        else if ((Gestures.FingersSoFar > 1 ? FirstMoveManyMs : FirstMoveMs) is var first && used >= first && Gestures.StillSoFar)
            EndListen(null, true, why: $"nothing moved in {first} ms");   // no shape started: it was a click
    }

    // Windows goes on scrolling after the fingers lift (a flick's momentum), and lifting is what ends listening: the scroll
    // messages that follow a shape belong to it, until the next touch or this long after the last
    private const long WheelRestMs = 1500;
    private static bool s_wheelRests;
    private static int s_wheels, s_wheelsAfter;   // scroll messages dropped while listening, and after it (for the log)

    private static void EndWheelRest()
    {
        s_wheelRests = false;
        if (s_wheelsAfter > 0)
            Gestures.Log($"after the press: {s_wheelsAfter} scrolls dropped after it ended");
    }

    /// <summary>Listening ends: the front back, then what runs (the gesture, or the firm press's own action when nothing was drawn in time).</summary>
    private static void EndListen(Gesture? g, bool timedOut, bool drawing = false, Gesture? slide = null, string? why = null, bool clickedAgain = false)
    {
        timedOut &= !drawing;   // cut off in the middle of a shape: nothing runs, not even No gesture
        if (!Listen.On)
            return;
        Native.KillTimer(s_hwnd, ListenTimer);
        Native.KillTimer(s_hwnd, GestureTimer);
        bool drew = !Gestures.LastStill && !timedOut;
        Gestures.Listening = false;
        if (g is not null || (timedOut && s_firmOn))
            Haptic.Moment(TapMoment.Run);   // felt at once, before the action shows
        else if (drawing)
            Haptic.Moment(TapMoment.No);   // cut off by the time: the finger is still down, so it is felt
        IntPtr before = Listen.Before;
        Listen.Stop();   // the front back first: the action (Copy, a shortcut) goes to that app
        Gestures.Log($"hold: the pointer was held {Environment.TickCount64 - s_listenAt} ms after the press (peak pressure {s_downPeak} of {s_threshold})");
        Gestures.Log($"after the press: {((g ?? slide) is Gesture ran ? ran.Name : drawing ? "time out while drawing" : timedOut ? "nothing drawn" + (s_firmOn ? $", {s_action}" : "") : drew ? "no match" : "cancelled")}{(why is null ? "" : $" ({why})")}");
        if (s_wheels + Listen.Shielded > 0)
            Gestures.Log($"after the press: scrolls dropped: {s_wheels} by the hook, {Listen.Shielded} by the shield");
        s_wheelsAfter = 0;
        s_wheelRests = (drew || drawing) && slide is null;
        if (g is not null)
            RunAction(g.Action, g.Shortcut, g.Name, before);
        else if (timedOut && s_firmOn && !s_right)
            RunAction(s_action, s_shortcut);
        else if (s_listenClick && slide is null && !drawing && ((timedOut && !drew) || clickedAgain))
        {
            // nothing was drawn: the press was a click after all, and goes out now where it was made (the pointer stayed
            // there); clicked again meanwhile, that click follows it, so a double-click is one (user 2026-12-17)
            Click(down: true, up: true);
            if (clickedAgain)
                Click(down: true, up: true);
            Gestures.Log($"after the press: its click given back{(clickedAgain ? ", and the click that ended it" : "")}");
        }
        s_listenClick = false;
    }

    // ---------------------------------------------------------------- Volume slide

    /// <summary>The fingers started a slide: it has the touches until they lift, the pointer still meanwhile.</summary>
    private static void StartSlide(Gesture g)
    {
        s_drawPill = false;   // the slide's own pill takes its place
        Gestures.Drop();
        s_drawing = true;
        Native.SetTimer(s_hwnd, GestureTimer, GestureLiftMs, IntPtr.Zero);
        Native.KillTimer(s_hwnd, TimeTimer);
        Slide.Start(g);
    }

    private static void EndSlide()
    {
        Native.KillTimer(s_hwnd, GestureTimer);
        s_drawing = false;
        Gestures.Drop();   // stops it
        Slide.ShowPill();
        if (Listen.TimeShown)
        {
            Native.SetTimer(s_hwnd, TimeTimer, TimeStaysMs, IntPtr.Zero);
        }
    }

    // a gesture is being drawn: it started with a firm press, the fingers haven't lifted yet
    /// <summary>The pointer waits for a gesture (Firm press, Draw without lifting); each wait is logged with its length,
    /// to match a frozen pointer to it by its time (user 2026-12-17).</summary>
    private static bool s_drawing
    {
        get => s_drawingNow;
        set
        {
            if (value == s_drawingNow)
                return;
            s_drawingNow = value;
            if (value)
                s_drawingAt = Environment.TickCount64;
            else
                Gestures.Log($"hold: the pointer waited {Environment.TickCount64 - s_drawingAt} ms for a gesture");
        }
    }

    private static bool s_drawingNow;
    private static long s_drawingAt;
    private static long s_listenAt;   // when listening after the press began: its hold is logged as it ends
    private static bool s_drawPill;   // the "Draw a gesture" pill is up for it

    /// <summary>
    /// A firm press may start a recorded gesture: the pointer stays still until the fingers lift, and it shows: the pill
    /// says so and Ready to draw taps (user 2026-12-16: the pointer stopped with nothing to say why).
    /// </summary>
    /// <summary>How hard the fingers press: one finger's own pressure; more fingers share the force, so theirs is added
    /// up (asked of the strongest alone, two-finger firm presses were mostly missed, 2026-12-14 and 2026-12-16).</summary>
    private static int PressNow(Touch t)
    {
        if (t.Fingers < 2 || s_fingerCount < 2)
            return t.Pressure;
        int sum = 0;
        for (int i = 0; i < s_fingerCount; i++)
            if (!s_fingers[i].Palm)
                sum += s_fingers[i].P;
        return Math.Max(sum, t.Pressure);
    }

    private static void WaitForGesture(int fingers)
    {
        s_drawing = true;
        Gestures.Log($"firm press, {fingers} finger{(fingers == 1 ? "" : "s")}: the pointer waits for a gesture{(fingers > 1 ? $" ({s_handWhy})" : "")}");
        Listen.ShowWords("Draw a gesture", 'f');
        s_drawPill = true;
        Haptic.Moment(TapMoment.Ready, afterClick: true);
    }


    private static void HideDrawPill()
    {
        if (!s_drawPill)
            return;
        s_drawPill = false;
        if (!Slide.On)
            Listen.HideTime();
    }

    /// <summary>The fingers have lifted: runs the gesture they did, or the firm press (off: a click) if they only pressed.</summary>
    private static void GestureLifted()
    {
        if (Slide.On)
        {
            EndSlide();
            return;
        }
        if (Listen.On)
        {
            ListenLifted();
            return;
        }
        Native.KillTimer(s_hwnd, GestureTimer);
        s_drawing = false;
        HideDrawPill();
        if (Gestures.Recording || NumberPad.IsOn)
        {
            Gestures.Drop();
            return;
        }
        Gesture? g = Gestures.Lifted(out bool press);
        Answer(g, press);
    }

    /// <summary>Runs what the fingers did: the tap back first, so it is felt before the action shows.</summary>
    private static void Answer(Gesture? g, bool press)
    {
        if (g is not null)
        {
            Haptic.Moment(TapMoment.Run);
            RunAction(g.Action, g.Shortcut, g.Name);
        }
        else if (press && s_firmOn && !s_right)
        {
            Haptic.Moment(TapMoment.Run, afterClick: true);
            RunAction(s_action, s_shortcut);
        }
        else if (press)
            Click(down: true, up: true);   // just a hard click: it was held back, so it is made now
    }

    /// <summary>The number pad's press: the holds start counting, the others turn it on or off at once.</summary>
    private static void PadPress()
    {
        Native.KillTimer(s_hwnd, HoldTimer);
        Native.KillTimer(s_hwnd, KeyTimer);
        Native.KillTimer(s_hwnd, RepeatTimer);
        if (NumberPad.IsOn || s_padTurnOn != "Two-finger press")   // the holds; off is always Enter held
            StartHold();
        else
        {
            s_state = State.Dropped;
            if (NumberPad.IsOn && s_keyTyped)
                NumberPad.Untype();
            SetPad(!NumberPad.IsOn);
        }
    }

    /// <summary>The hold starts counting: the pill shows, the countdown's first tick.</summary>
    private static void StartHold()
    {
        s_state = State.PadHold;
        s_zoneHold = false;
        s_padHoldStart = Environment.TickCount64;
        s_padTicks = 0;
        Count(0);
        NumberPad.Progress(0);
        Native.SetTimer(s_hwnd, PadHoldTimer, 30, IntPtr.Zero);
    }

    /// <summary>A Press or Firm press zone that runs Number pad, with the pad off: it counts the hold first.</summary>
    private static bool ZoneHolds(int i) =>
        i >= 0 && i < Zones.Count && Zones.Get(i).Action == "Number pad" && s_padAllowed && !NumberPad.IsOn && !Profiles.Game;

    /// <summary>A zone's press turns the number pad on after the hold (Hold card's On at), as the corner does.</summary>
    private static void ZoneHold(int i)
    {
        Native.KillTimer(s_hwnd, HoldTimer);
        Native.KillTimer(s_hwnd, KeyTimer);
        Native.KillTimer(s_hwnd, RepeatTimer);
        string name = i < Zones.Count ? Zones.Get(i).Name : "?";   // the profile may have changed since the press
        PadLog.Write($"zone {name}: hold starts");
        Gestures.Log($"zone: {name} holds for Number pad");
        StartHold();
        s_zoneHold = true;   // let go early: nothing runs, not the firm press's action
    }

    /// <summary>The hold counts on: the countdown's ticks, the pill fills; done, the pad turns over.</summary>
    private static void HoldGoesOn()
    {
        if (s_state != State.PadHold)
        {
            Native.KillTimer(s_hwnd, PadHoldTimer);
            return;
        }
        double f = (Environment.TickCount64 - s_padHoldStart) / (double)s_padHoldMs;
        if (f >= 1)
        {
            Native.KillTimer(s_hwnd, PadHoldTimer);
            s_state = State.Dropped;
            PadLog.Write($"hold done: number pad {(NumberPad.IsOn ? "off" : "on")}");
            if (NumberPad.IsOn && s_keyTyped)
                NumberPad.Untype();   // the key went out before the press turned firm: take it back
            SetPad(!NumberPad.IsOn);
            return;
        }
        NumberPad.Progress(f);
        Count(f);
    }

    /// <summary>The countdown's ticks due by <paramref name="f"/> of the hold (the Hold card's Countdown).</summary>
    private static void Count(double f)
    {
        while (s_padTicks < s_ticks.Length && f >= s_ticks[s_padTicks].At)
            NumberPad.Tick(s_ticks[s_padTicks++].Tap);
    }

    // the hand: a finger has moved this far since it landed (mm), or the last one came this much later than the first,
    // or two are this far apart (mm)
    private const int HandLaterMs = 200;
    private const double HandMovedMm = 4, HandApartMm = 35, PadWmm = 160, PadHmm = 114.9;
    private static bool s_handFrame;   // the fingers are down as the hand has them, in the last frame
    private static string s_handWhy = "";

    /// <summary>
    /// Each frame: are the fingers down as a hand that points and clicks has them, one moving the pointer, another come to
    /// press? Then one has already moved, or they landed one after the other, or (the thumb) far apart. Fingers that land
    /// together, side by side, and press where they are start a recorded gesture, or are Windows' right click.
    /// </summary>
    private static void WatchHand()
    {
        s_handFrame = false;
        if (s_fingerCount is < 2 or > 3)
            return;
        long first = long.MaxValue, last = 0;
        double moved = 0;
        for (int i = 0; i < s_fingerCount; i++)
        {
            Finger f = s_fingers[i];
            (first, last) = (Math.Min(first, f.LandedMs), Math.Max(last, f.LandedMs));
            moved = Math.Max(moved, Mm(f.X - f.FirstX, f.Y - f.FirstY));
        }
        double apart = s_fingerCount == 2 ? Mm(s_fingers[0].X - s_fingers[1].X, s_fingers[0].Y - s_fingers[1].Y) : 0;
        s_handFrame = moved >= HandMovedMm || last - first >= HandLaterMs || apart >= HandApartMm;
        if (!s_handFrame)
            s_handWhy = $"landed {last - first} ms apart, {apart:0} mm between them, moved {moved:0.0} mm";
    }

    private static double Mm(double x, double y) => Math.Sqrt(x * PadWmm * x * PadWmm + y * PadHmm * y * PadHmm);

    /// <summary>
    /// This press is the hand's: Windows' own click, never held back, and the pointer moves on. Whatever the settings are
    /// (it hung on two switches at first, and froze the pointer with both off, user 2026-12-15).
    /// </summary>
    private static bool HandPress() =>
        !NumberPad.IsOn && s_touchingNow && !s_drawing && !Gestures.Recording && s_handFrame;

    // a press beside the right-click area is being made a left one (its release too)
    private static bool s_turned;

    /// <summary>The finger that presses (the one whose pressure just rose the most: another may rest harder) is where Windows
    /// makes a right click, but beside the area. Two fingers that press together are Windows' right click wherever they are.</summary>
    private static bool BesideArea()
    {
        if (!Profiles.AreaMoved || !s_touchingNow || s_fingerCount == 0 || (s_fingerCount > 1 && !s_handFrame))
            return false;
        Finger f = s_fingers[0];
        for (int i = 1; i < s_fingerCount; i++)
            if (s_fingers[i].Rise > f.Rise)
                f = s_fingers[i];
        return Profiles.Area.Beside(f.X, f.Y);
    }

    /// <summary>The left press goes out at once; the right one is dropped (1).</summary>
    private static IntPtr TurnedDown(uint msg)
    {
        (s_state, s_turned, s_right, s_upMsg) = (State.Replayed, true, false, msg + 1);
        ReplayDown();
        Native.PostMessage(s_hwnd, WmHand, 2, s_fingerCount);
        return 1;
    }

    private static bool TouchFresh => Environment.TickCount64 - s_lastTouchMs <= (NumberPad.IsOn && s_typeTouch ? TapClickMs : TouchFreshMs);

    /// <summary>The number pad is on and reads the presses itself (the trackpad's button, or fingers landing): Windows' clicks are dropped.</summary>
    private static bool PadReadsPresses => NumberPad.IsOn && (TouchReader.ButtonKnown || s_typeTouch);

    /// <summary>The hook only compares and posts: it must return fast or every click waits.</summary>
    [UnmanagedCallersOnly]
    private static IntPtr Hook(int code, IntPtr wParam, IntPtr lParam)
    {
        try
        {
            var m = (Native.MSLLHOOKSTRUCT*)lParam;
            if (Profiles.Game)
            {
                // a game: everything passes, but Windows' tap-to-click for a tap that a zone took (no finger is down then,
                // so a press never counts)
                uint g = (uint)wParam;
                if (code >= 0 && (m->flags & Native.LLMHF_INJECTED) == 0)
                {
                    if (g is Native.WM_LBUTTONDOWN or Native.WM_RBUTTONDOWN && !s_touchingNow && GameZones.TakeTapClick())
                    {
                        s_gameUp = g + 1;
                        return 1;
                    }
                    if (g == Native.WM_RBUTTONDOWN && BesideArea())
                    {
                        s_gameLeft = true;   // beside the right-click area: a left click, sent
                        Send(right: false, down: true, up: false);
                        Native.PostMessage(s_hwnd, WmHand, 2, s_fingerCount);
                        return 1;
                    }
                    if (s_gameLeft && g == Native.WM_RBUTTONUP)
                    {
                        s_gameLeft = false;
                        Send(right: false, down: false, up: true);
                        return 1;
                    }
                    if (s_gameUp != 0 && g == s_gameUp)
                    {
                        s_gameUp = 0;
                        return 1;
                    }
                }
                return Native.CallNextHookEx(s_hook, code, wParam, lParam);
            }
            // By the pointer: the pill follows a mouse, not a finger on the trackpad (user 2026-12-15: typing slides the
            // finger, the pill stayed under it no more)
            if (code >= 0 && (uint)wParam == Native.WM_MOUSEMOVE && NumberPad.IsOn
                && !(s_touchingNow || (s_lastTouchMs != 0 && Environment.TickCount64 - s_lastTouchMs <= TapClickMs)))
                NumberPad.PointerAt(m->X, m->Y);
            if (code >= 0 && (m->flags & Native.LLMHF_INJECTED) == 0)
            {
                uint msg = (uint)wParam;
                if (msg == Native.WM_MOUSEMOVE && Listen.TimeShown && !Slide.On)
                    Native.PostMessage(s_hwnd, WmHidePill, IntPtr.Zero, IntPtr.Zero);   // gone as the pointer moves on (user 2026-12-14)
                // Firm Press, then Draw listening: the trackpad moves, clicks and scrolls nothing; a mouse moving ends it
                if (Listen.On)
                {
                    bool pad = s_lastTouchMs != 0 && Environment.TickCount64 - s_lastTouchMs <= TapClickMs;
                    switch (msg)
                    {
                        case Native.WM_LBUTTONDOWN:
                        case Native.WM_RBUTTONDOWN:
                        case Native.WM_MBUTTONDOWN:
                            s_state = State.Dropped;
                            s_upMsg = msg + 1;
                            // clicked again before any shape: clicking, not drawing; ends it, both clicks go out
                            if (msg == Native.WM_LBUTTONDOWN && s_listenClick && s_released && Gestures.StillSoFar)
                                Native.PostMessage(s_hwnd, WmListenClick, IntPtr.Zero, IntPtr.Zero);
                            return 1;
                        case Native.WM_MOUSEMOVE:
                        case Native.WM_MOUSEWHEEL:
                        case Native.WM_MOUSEHWHEEL:
                            if (!pad)
                                Native.PostMessage(s_hwnd, WmListenEnd, IntPtr.Zero, IntPtr.Zero);
                            else if (msg != Native.WM_MOUSEMOVE)
                                s_wheels++;
                            return 1;
                    }
                }
                // a gesture is being recorded: the trackpad moves, clicks and scrolls nothing (a mouse still does). A button
                // already down when it started (the click on Add gesture) still comes up.
                if (s_lastTouchMs != 0 && Environment.TickCount64 - s_lastTouchMs <= TapClickMs && Gestures.Recording)
                    switch (msg)
                    {
                        case Native.WM_LBUTTONDOWN:
                        case Native.WM_RBUTTONDOWN:
                        case Native.WM_MBUTTONDOWN:
                            s_state = State.Dropped;
                            s_upMsg = msg + 1;
                            return 1;
                        case Native.WM_MOUSEMOVE:
                        case Native.WM_MOUSEWHEEL:
                        case Native.WM_MOUSEHWHEEL:
                            return 1;
                    }
                switch (msg)
                {
                    case Native.WM_LBUTTONDOWN:
                    case Native.WM_RBUTTONDOWN:
                    case Native.WM_MBUTTONDOWN:
                    {
                        bool right = msg == Native.WM_RBUTTONDOWN;
                        // the number pad is on: the trackpad's button is the press (OnFrame); Windows' click is dropped
                        if (PadReadsPresses)
                        {
                            if (TouchFresh || s_buttonPress)
                                return 1;
                            break;
                        }
                        if (s_drawing && TouchFresh)
                        {
                            s_state = State.Dropped;   // pressed again while drawing: part of the gesture
                            s_upMsg = msg + 1;
                            return 1;
                        }
                        // the hand: a thumb or index press while another finger moves the pointer is
                        // Windows' own click, never held back
                        // beside the right-click area (moved from Windows' corner): Windows' right press is a left one from
                        // here on; its own never reaches the app, a left one is sent
                        s_turned = false;
                        bool turn = right && !NumberPad.IsOn && BesideArea();
                        if (HandPress())
                        {
                            s_state = State.Idle;
                            Native.KillTimer(s_hwnd, HoldTimer);
                            if (turn)
                                return TurnedDown(msg);
                            if (msg != Native.WM_MBUTTONDOWN)
                                Out(right, replayed: false);
                            Native.PostMessage(s_hwnd, WmHand, right ? 1 : IntPtr.Zero, s_fingerCount);   // written off the hook
                            break;
                        }
                        if (s_state != State.Idle)
                        {
                            Native.KillTimer(s_hwnd, PadHoldTimer);
                            Native.KillTimer(s_hwnd, RepeatTimer);
                            s_state = State.Idle;   // the last up never came
                        }
                        if (msg != Native.WM_MBUTTONDOWN && !NumberPad.IsOn)
                        {
                            // a zone's tap ran its action: Windows' tap-to-click that follows it never reaches the app
                            if (!s_touchingNow && s_zoneTapMs != 0 && Environment.TickCount64 - s_zoneTapMs <= TapClickMs)
                            {
                                s_zoneTapMs = 0;
                                s_state = State.Dropped;
                                s_upMsg = msg + 1;
                                return 1;
                            }
                            // a click in a Press zone is the zone's, not the app's
                            if (s_touchingNow && TouchFresh && Zones.At(s_touch, Zones.Press) is int pressed and >= 0)
                            {
                                s_upMsg = msg + 1;
                                if (ZoneHolds(pressed))
                                {
                                    // Number pad: the hold counts first, as the corner's (user 2026-12-16)
                                    s_state = State.PadHold;
                                    s_right = false;
                                    s_downX = m->X;
                                    s_downY = m->Y;
                                    Native.PostMessage(s_hwnd, WmZoneHold, pressed, IntPtr.Zero);
                                    return 1;
                                }
                                s_state = State.Dropped;
                                Native.PostMessage(s_hwnd, WmZone, pressed, 1);   // run off the hook
                                return 1;
                            }
                        }
                        // a middle click (three fingers clicking) only types, while the number pad is on
                        if (!TouchFresh || (msg == Native.WM_MBUTTONDOWN && !NumberPad.IsOn))
                            break;
                        if (turn)
                            (right, s_turned) = (false, true);
                        s_right = right;
                        s_upMsg = msg + 1;   // each button's up follows its down
                        // the second click of a double-click (in Windows' time, near the first): never firm
                        long downNow = Environment.TickCount64;
                        s_second = !right && downNow - s_prevDownMs <= Native.GetDoubleClickTime()
                            && Math.Abs(m->X - s_prevDownX) <= DoubleSlopPx && Math.Abs(m->Y - s_prevDownY) <= DoubleSlopPx;
                        (s_prevDownMs, s_prevDownX, s_prevDownY) = (right ? long.MinValue / 2 : downNow, m->X, m->Y);
                        s_downTouch = s_touch;
                        s_downMs = Environment.TickCount64;
                        s_downPeak = s_touch.Pressure;
                        s_downX = m->X;
                        s_downY = m->Y;
                        if (NumberPad.IsOn)
                        {
                            s_state = State.PadKey;   // decided at the next frame with the button down
                            (s_keyTyped, s_decided, s_noKey, s_onRelease) = (false, false, false, false);
                            // in the corner's way only Enter can turn into the off hold, so the others type at once; the other
                            // ways wait 45 ms to see whether the press turns firm (the off press)
                            s_mayType = true;   // only Enter can be the off hold, and it waits for its release
                            return 1;
                        }
                        bool pad = s_padAllowed && !Gestures.Recording && s_padTurnOn switch
                        {
                            // the bottom-right of the trackpad clicks right (Windows' right-click zone): turned left, that's the corner
                            "Hold in the corner" => InCorner(s_touch),
                            "Hold anywhere" => true,
                            "Two-finger press" => true,
                            _ => false,
                        };
                        if (s_padAllowed)
                            Native.PostMessage(s_hwnd, WmLogDown, pad ? 1 : IntPtr.Zero, IntPtr.Zero);   // written off the hook
                        // held back to see whether it turns firm: the number pad, the firm press (its action, or Firm Press, then Draw), a gesture
                        // (a tap comes once its finger has lifted: it can't turn firm, so it goes straight through)
                        // (the second click of a double-click isn't held back for a firm press or a gesture: it goes out at once)
                        if (s_touchingNow && (pad || (!s_second && (((s_firmOn || PressDraws) && !right) || Gestures.StartsFirm(s_touch.Fingers))) || Zones.At(s_touch, Zones.Firm) >= 0))
                        {
                            s_state = State.Holding;
                            s_downButton = s_button;
                            s_padPlace = pad;
                            // two fingers set down together may still turn firm: the right click waits for them to lift,
                            // move, or TwoWaitMs (asked within HoldMs, most two-finger firm presses were missed, 2026-12-14)
                            bool two = s_touch.Fingers == 2 && !s_handFrame && Gestures.StartsFirm(2);
                            Native.SetTimer(s_hwnd, HoldTimer, pad ? PadWaitMs : two ? TwoWaitMs : HoldMs, IntPtr.Zero);
                            return 1;   // held back for now
                        }
                        if (turn)
                            return TurnedDown(msg);
                        if (msg != Native.WM_MBUTTONDOWN)
                            Out(right, replayed: false);
                        break;
                    }
                    case Native.WM_MOUSEMOVE:
                    {
                        Moves++;   // TouchReader's report gaps say whether the pointer still moved
                        if (s_out && Environment.TickCount64 - s_lastTouchMs > 300)
                            s_out = false;   // it moves with no finger on the trackpad: a mouse's press, not ours to let go
                        if (s_downX == int.MinValue)
                            (s_downX, s_downY) = (m->X, m->Y);
                        int dx = Math.Abs(m->X - s_downX), dy = Math.Abs(m->Y - s_downY);
                        if (s_state == State.Holding && (dx > MoveSlopPx || dy > MoveSlopPx))
                        {
                            s_state = State.Replayed;
                            Native.KillTimer(s_hwnd, HoldTimer);
                            s_replayPending = true;
                            Native.PostMessage(s_hwnd, WmReplayDown, IntPtr.Zero, IntPtr.Zero);   // a drag
                        }
                        else if (s_state == State.PadHold && (dx > HoldSlopPx || dy > HoldSlopPx))
                        {
                            s_state = State.Dropped;   // moved: not a hold
                            Native.PostMessage(s_hwnd, WmHoldLetGo, IntPtr.Zero, IntPtr.Zero);
                        }
                        if (s_state == State.PadHold || ((NumberPad.IsOn || s_drawing) && TouchFresh))
                            return 1;   // the pointer stays still
                        break;
                    }
                    case Native.WM_MOUSEWHEEL:
                    case Native.WM_MOUSEHWHEEL:
                        if ((NumberPad.IsOn || s_drawing) && TouchFresh)
                            return 1;   // no scrolling under the number pad or a gesture
                        if (s_wheelRests && Environment.TickCount64 - s_lastTouchMs <= WheelRestMs)
                        {
                            s_wheelsAfter++;
                            return 1;   // the rest of a shape drawn after a firm press
                        }
                        break;
                    case Native.WM_LBUTTONUP:
                    case Native.WM_RBUTTONUP:
                    case Native.WM_MBUTTONUP:
                    {
                        State was = s_state;
                        if (PadReadsPresses)
                        {
                            // the press that turned it on ends here (its down was held back); every other is the button's
                            if (!s_buttonPress && was != State.Idle && msg == s_upMsg)
                                s_state = State.Idle;
                            if (TouchFresh || s_buttonPress || was != State.Idle)
                                return 1;
                            break;
                        }
                        bool ours = s_out && msg == (s_outRight ? Native.WM_RBUTTONUP : Native.WM_LBUTTONUP);
                        if (was == State.Idle || msg != s_upMsg)
                        {
                            if (ours)
                                In();
                            break;
                        }
                        s_state = State.Idle;
                        bool turned = s_turned;
                        s_turned = false;
                        if (was == State.Replayed && s_replayPending)
                        {
                            // the drag's replayed press hasn't been sent yet: this up would come before it, and its press
                            // would then stay down. Kept back; the replay sends the whole click instead.
                            s_replayLetGo = true;
                            return 1;
                        }
                        switch (was)
                        {
                            case State.Replayed when turned:
                                // its sent left press is let go the same way
                                if (s_out)
                                    In();
                                Send(right: false, down: false, up: true);
                                return 1;
                            case State.Holding:
                                Native.KillTimer(s_hwnd, HoldTimer);
                                Native.PostMessage(s_hwnd, WmReplayClick, IntPtr.Zero, IntPtr.Zero);
                                return 1;
                            case State.PadHold:
                                Native.PostMessage(s_hwnd, WmHoldLetGo, NumberPad.IsOn || s_right ? IntPtr.Zero : 1, IntPtr.Zero);
                                return 1;
                            case State.PadKey:
                                // a key in the right-click zone (Enter, wide) types as any other
                                Native.PostMessage(s_hwnd, WmPadKey, IntPtr.Zero, IntPtr.Zero);
                                return 1;
                            case State.Firm:
                                if (Listen.On && !s_released)
                                    Native.PostMessage(s_hwnd, WmListenShow, IntPtr.Zero, IntPtr.Zero);   // the firm press let go
                                return 1;
                            case State.Dropped:
                                return 1;   // the press's click never reaches the app
                        }
                        if (ours)
                            In();
                        break;
                    }
                }
            }
        }
        catch
        {
        }
        return Native.CallNextHookEx(s_hook, code, wParam, lParam);
    }

    // ---------------------------------------------------------------- no button left down

    // a press of the trackpad's that the apps have got (passed on, or replayed) and whose release they haven't: a lost
    // release would turn every move into a drag (user 2026-12-14, twice), so it is watched and let go if need be
    private static bool s_out, s_outRight, s_outReplayed, s_outButton;
    private static long s_outMs, s_buttonUpMs;
    private const int ButtonUpMs = 300, FingersGoneMs = 1000;

    /// <summary>The apps have a press now. <paramref name="replayed"/>: sent by this program, else Windows' own passed on.</summary>
    private static void Out(bool right, bool replayed)
    {
        (s_out, s_outRight, s_outReplayed, s_outButton) = (true, right, replayed, s_button);
        s_outMs = Environment.TickCount64;
        s_buttonUpMs = 0;
        Native.SetTimer(s_hwnd, DownTimer, 100, IntPtr.Zero);
    }

    /// <summary>The apps have its release too. Held a while with the trackpad's button never down: Windows' own tap and drag.</summary>
    private static void In()
    {
        long held = Environment.TickCount64 - s_outMs;
        s_out = false;
        if (!s_outButton && held >= 300)
            Native.PostMessage(s_hwnd, WmTapDrag, (IntPtr)held, IntPtr.Zero);   // written off the hook
    }

    /// <summary>Each frame: whether the trackpad's button is part of this press, and since when it is up again.</summary>
    private static void WatchDown(Touch t)
    {
        if (!s_out)
            return;
        s_outButton |= t.Button;
        if (t.Button)
            s_buttonUpMs = 0;
        else if (s_outButton && s_buttonUpMs == 0)
            s_buttonUpMs = Environment.TickCount64;
    }

    /// <summary>
    /// Every 100 ms while the apps have a press: the trackpad's button came up, or every finger has left, a while ago and
    /// no release came: it is sent. A tap and drag has no button, so there only the fingers count.
    /// </summary>
    private static void CheckDown()
    {
        if (!s_out)
        {
            Native.KillTimer(s_hwnd, DownTimer);
            return;
        }
        long now = Environment.TickCount64, up = s_buttonUpMs == 0 ? 0 : now - s_buttonUpMs, gone = now - Math.Max(s_lastTouchMs, s_outMs);
        if (up < ButtonUpMs && gone < FingersGoneMs)
            return;
        s_out = false;
        Native.KillTimer(s_hwnd, DownTimer);
        Send(s_outRight, down: false, up: true);
        Gestures.Log($"click: a button was left down, let go now ({(s_outReplayed ? "replayed" : "Windows' own")} {(s_outRight ? "right" : "left")} press, "
            + $"{(s_outButton ? "a click" : "a tap")}, {now - s_outMs} ms ago; button up for {up} ms, last finger {gone} ms ago; state {(int)s_state})");
        if (s_state == State.Replayed)
            s_state = State.Idle;
    }

    // a drag's press is to be replayed (posted from the hook, not sent yet); the button came up before it was
    private static bool s_replayPending, s_replayLetGo;

    /// <summary>The press held back goes out now; until it has (WmReplaySent) its release is kept back, then sent after it.</summary>
    private static void ReplayDown()
    {
        (s_replayPending, s_replayRight) = (true, s_right);
        Click(down: true, up: false);
    }

    private static bool s_replayRight;

    /// <summary>The replayed press is with the apps: from here on its release may pass, or follows now if it came meanwhile.</summary>
    private static void ReplaySent()
    {
        if (!s_replayPending)
            return;
        s_replayPending = false;
        if (s_replayLetGo)
        {
            s_replayLetGo = false;
            Send(s_replayRight, down: false, up: true);
            Gestures.Log("click: let go while its press was being sent, released after it");
        }
        else
            Out(s_replayRight, replayed: true);
    }

    private static void Click(bool down, bool up) => Send(s_right, down, up);

    // Never on the input thread: SendInput waits for mouse events on their way, and those wait for this thread's hook. A
    // release coming at that moment had both wait until Windows gave up after 0.3 s and let it past the hook; the press
    // went out after it and stayed down, a drag that never ended (found 2026-12-14).
    private static readonly System.Collections.Concurrent.BlockingCollection<(bool Right, bool Down, bool Up)> s_clicks = new();
    private static Thread? s_clicker;

    private static void Send(bool right, bool down, bool up)
    {
        if (s_clicker is null)
        {
            s_clicker = new Thread(Clicks) { IsBackground = true, Name = "CuttingBoard clicks", Priority = ThreadPriority.Highest };
            s_clicker.Start();
        }
        s_clicks.Add((right, down, up));
    }

    private static void Clicks()
    {
        Native.INPUT* inputs = stackalloc Native.INPUT[2];
        foreach (var (right, down, up) in s_clicks.GetConsumingEnumerable())
        {
            uint n = 0;
            if (down)
                inputs[n++] = new Native.INPUT { type = Native.INPUT_MOUSE, u = { mi = new Native.MOUSEINPUT { dwFlags = right ? Native.MOUSEEVENTF_RIGHTDOWN : Native.MOUSEEVENTF_LEFTDOWN } } };
            if (up)
                inputs[n++] = new Native.INPUT { type = Native.INPUT_MOUSE, u = { mi = new Native.MOUSEINPUT { dwFlags = right ? Native.MOUSEEVENTF_RIGHTUP : Native.MOUSEEVENTF_LEFTUP } } };
            Native.SendInput(n, inputs, sizeof(Native.INPUT));
            if (down && !up)
                Native.PostMessage(s_hwnd, WmReplaySent, IntPtr.Zero, IntPtr.Zero);
        }
    }

    private static bool s_gameLeft;   // in a game a press beside the right-click area is a left one, down now
    private static uint s_gameUp;      // the release of a tap's click dropped in a game
    private static long s_zoneTapMs;   // a zone's tap ran its action then: Windows' click for it is dropped

    /// <summary>A zone's action, and its tap back (the zone's Haptic tap and the Tap back page's "A zone runs").</summary>
    private static void RunZone(int i, bool afterClick)
    {
        if (i < 0 || i >= Zones.Count)
            return;
        Settings.Zone z = Zones.Get(i);
        Gestures.Log($"zone: {z.Name} ({z.Trigger}) runs {z.Action}");
        RunAction(z.Action, z.Detail, z.Name);
        if (z.Haptic)
            Haptic.Moment(TapMoment.Zone, afterClick);
    }

    /// <summary>Runs a gesture's or the firm press's action (Settings.GestureActions).</summary>
    /// <param name="front">The window in front when the gesture began (zero: whichever is in front now).</param>
    private static void RunAction(string action, string shortcut, string name = "Firm press", IntPtr front = default)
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
            case "Task View":
                Keys.Send(Keys.Parse("Win+Tab"));
                break;
            case "Mute":
                Keys.Send(Keys.Parse("Mute"));
                break;
            case "Play / pause":
                Keys.Send(Keys.Parse("PlayPause"));
                break;
            case "Number pad":
                TogglePad();
                break;
            case "Custom shortcut":
                Keys.Send(Keys.Parse(shortcut));
                break;
            case "Open app":
                // ToFront borrows the input of the app in front, so it runs here, on the input thread (it is quick);
                // starting a program, a website or a file runs on a thread of its own (Launcher.Later)
                if (AppTarget.Parse(shortcut) is AppTarget t)
                    Launcher.Open(t, front);
                break;
            case "Run command":
                Launcher.RunForGesture(CommandTarget.Parse(shortcut), name);
                break;
        }
    }
}

/// <summary>Key shortcuts as text ("Ctrl+Shift+S", "Ctrl+K+C"), sent as injected key presses in the order written.</summary>
internal static unsafe class Keys
{
    private const ushort VK_LWIN = 0x5B;

    /// <summary>The virtual keys of a shortcut in the order written; empty when it can't be read (see KeyNames).</summary>
    public static ushort[] Parse(string text) => KeyNames.Parse(text);

    /// <summary>Presses the keys in order and lets them go in reverse.</summary>
    public static void Send(ushort[] keys)
    {
        if (keys.Length == 0 || keys.Length > KeyNames.Max)
            return;
        Native.INPUT* inputs = stackalloc Native.INPUT[16];
        uint n = 0;
        foreach (ushort vk in keys)
            inputs[n++] = KeyInput(vk, up: false);
        for (int i = keys.Length - 1; i >= 0; i--)
            inputs[n++] = KeyInput(keys[i], up: true);
        Native.SendInput(n, inputs, sizeof(Native.INPUT));
    }

    /// <summary>Presses the keys in order, or lets them go in reverse: a key held in a game (GameZones).</summary>
    public static void Hold(ushort[] keys, bool up)
    {
        if (keys.Length == 0 || keys.Length > KeyNames.Max)
            return;
        Native.INPUT* inputs = stackalloc Native.INPUT[KeyNames.Max];
        for (int i = 0; i < keys.Length; i++)
            inputs[i] = KeyInput(keys[up ? keys.Length - 1 - i : i], up);
        Native.SendInput((uint)keys.Length, inputs, sizeof(Native.INPUT));
    }

    private static Native.INPUT KeyInput(ushort vk, bool up)
    {
        // arrows, Home / End, Page Up / Down, Insert / Delete, Win, the menu key and Num/ are extended keys
        bool extended = vk is >= 0x21 and <= 0x2E or VK_LWIN or 0x5D or 0x6F;
        uint flags = (up ? Native.KEYEVENTF_KEYUP : 0) | (extended ? Native.KEYEVENTF_EXTENDEDKEY : 0);
        return new Native.INPUT { type = Native.INPUT_KEYBOARD, u = { ki = new Native.KEYBDINPUT { wVk = vk, wScan = (ushort)Native.MapVirtualKey(vk, 0), dwFlags = flags } } };
    }
}

/// <summary>
/// A log of the number pad's corner presses (%LOCALAPPDATA%\CuttingBoard\numpad.log), to see why a hold didn't start:
/// where the click was, how hard it got, what came of it. Written on the input thread, never from the hook; kept short.
/// </summary>
internal static class PadLog
{
    private static readonly string Path = System.IO.Path.Combine(Settings.Folder, "numpad.log");

    public static void Write(string line) => LogFile.Write(Path, 200_000, line);
}
