using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Microsoft.Win32;

namespace CuttingBoard.Agent;

/// <summary>
/// The settings the agent and the settings app share: one file per user,
/// <c>%LOCALAPPDATA%\CuttingBoard\settings.ini</c>, as <c>Key=Value</c> lines (zones one <c>Zone=</c> line each).
/// Plain text, so the NativeAOT agent needs no JSON and the file can be read and fixed by hand. The app writes it and
/// then posts the agent <c>CuttingBoard.SettingsChanged</c>; the agent reads it again (a cached copy is kept until
/// the file's time changes). Start with Windows is not in here: Windows reads that from the Run key (Startup).
/// </summary>
internal static class Settings
{
    public static readonly string Folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CuttingBoard");
    public static readonly string FilePath = Path.Combine(Folder, "settings.ini");

    /// <summary>The keys, so both programs spell them the same.</summary>
    public const string TrayIconStyle = "TrayIconStyle", TrayIconColour = "TrayIconColour", LowBatteryAlert = "LowBatteryAlert", Theme = "Theme", AppScrollSpeed = "App.ScrollSpeed",
        NumberPadOn = "NumberPad.On", NumberPadTurnOn = "NumberPad.TurnOn", NumberPadTurnOff = "NumberPad.TurnOff",
        NumberPadHaptic = "NumberPad.HapticPerKey", NumberPadAutoOff = "NumberPad.AutoOff",
        NumberPadPosition = "NumberPad.Position", NumberPadPillStyle = "NumberPad.PillStyle", NumberPadHold = "NumberPad.Hold", NumberPadTurn = "NumberPad.Turn", NumberPadCountdown = "NumberPad.Countdown", NumberPadPreview = "NumberPad.Preview",
        NumberPadDone = "NumberPad.Done", NumberPadHoldTaps = "NumberPad.HoldPattern", NumberPadHoldSaved = "NumberPad.HoldSaved",
        NumberPadTypeWith = "NumberPad.TypeWith", NumberPadResting = "NumberPad.Resting", NumberPadFeel = "NumberPad.Feel",
        NumberPadRepeat = "NumberPad.Repeat", NumberPadBetween = "NumberPad.Between", ZonesSnap = "Zones.Snap", ZonesOn = "Zones.On",
        GameProfiles = "GameProfiles", ProfileList = "Profiles", ProfileTry = "Profiles.Try", ProfileBase = "Profiles.Base", ThumbRightClick = "ThumbRightClick", ThumbRightClickArea = "ThumbRightClick.Area",
        FirmPressOn = "FirmPress.On", GesturesTapBack = "Gestures.TapBack", GesturesTapBackFeel = "Gestures.TapBackFeel", FirmPressAction = "FirmPress.Action", FirmPressShortcut = "FirmPress.Shortcut",
        GesturesPressDraw = "Gestures.PressThenDraw", GesturesPillPlace = "Gestures.PillPlace", GesturesDrawWithin = "Gestures.DrawWithinMs",
        FirmPressThreshold = "FirmPress.Threshold", GesturesTapBackPattern = "Gestures.TapBackPattern",
        GesturesTapBackPreset = "Gestures.TapBackPreset", GesturesTapBackSnap = "Gestures.TapBackSnap",
        GesturesTapBackSaved = "Gestures.TapBackSaved",
        LoopDesktops = "Gestures.LoopDesktops", LoopDesktopsMode = "Gestures.LoopDesktopsMode";

    /// <summary>Loop desktops jumps with Windows' slide (default) or at once.</summary>
    public static bool LoopDesktopsInstant => Get(LoopDesktopsMode, "Slide") == "Instant";

    /// <summary>
    /// A profile of the Zones page: what the trackpad does while its app is in front. <see cref="Id"/>: a Store app's id,
    /// or a program (matched by its file's name); empty: a normal profile, which runs everywhere else once picked
    /// (<see cref="BaseProfile"/>; Default, no profile, until one is). A usual one has zones of its
    /// own; in a <see cref="Game"/> one CuttingBoard rests but for its zones (GameZones), and the clicks are Windows' own.
    /// <see cref="RightClick"/>: from before Right click was a zone's action (<see cref="MoveRightClicks"/>), now "As in
    /// Windows". <see cref="On"/>: a game one can be turned off and kept.
    /// </summary>
    public sealed record Profile(string Name, string Id, bool Game, string RightClick, bool On = true)
    {
        /// <summary>No app turns it on: it runs everywhere else, when picked.</summary>
        public bool Normal => Id.Length == 0 && !Game;

        public RightArea Area => RightArea.Parse(RightClick);
    }

    /// <summary>
    /// The right-click area in percent of the trackpad; <see cref="Own"/> false: as set in Windows. Windows has its area only
    /// from the bottom right corner, so it gets one that reaches over this (<see cref="BoxW"/>, <see cref="BoxH"/>), and the
    /// agent makes left clicks of the presses <see cref="Beside"/> it (FirmPress).
    /// </summary>
    public readonly record struct RightArea(int X, int Y, int W, int H)
    {
        public const int Min = 5;
        public static readonly RightArea Default = new(0, 60, 100, 40), Windows = new(0, 0, 0, 0);

        public bool Own => W > 0 && H > 0;
        public int BoxW => 100 - X;
        public int BoxH => 100 - Y;
        /// <summary>In Windows' corner: nothing is beside it, every click is Windows' own.</summary>
        public bool InCorner => X + W >= 100 && Y + H >= 100;

        /// <summary>At this place (0-1) Windows makes a right click, but it isn't in the area.</summary>
        public bool Beside(double x, double y) =>
            Own && !InCorner && x * 100 >= X && y * 100 >= Y && (x * 100 > X + W || y * 100 > Y + H);

        public string Format() => $"{X} {Y} {W} {H}";

        public static RightArea Of(int x, int y, int w, int h)
        {
            (w, h) = (Math.Clamp(w, Min, 100), Math.Clamp(h, Min, 100));
            return new(Math.Clamp(x, 0, 100 - w), Math.Clamp(y, 0, 100 - h), w, h);
        }

        public static RightArea Parse(string text)
        {
            int[] n = Array.ConvertAll(text.Split(' '), v => int.TryParse(v, out int i) ? i : -1);
            if (text == "As in Windows" || (n.Length is 2 or 4 && n[^1] == 0))
                return Windows;
            if (Array.IndexOf(n, -1) >= 0 || n.Length is not (2 or 4))
                return text == "Bottom half" ? new(0, 50, 100, 50) : Default;   // the choices it had at first
            return n.Length == 4 ? Of(n[0], n[1], n[2], n[3]) : Of(100 - n[0], 100 - n[1], n[0], n[1]);
        }
    }

    /// <summary>A zone's action that is no action of CuttingBoard's: Windows' own right-click zone is set to it while its
    /// profile runs (Profiles), so a press there is the trackpad's right button, in a game too. Pressed, one a profile.</summary>
    public const string RightClickAction = "Right click";

    /// <summary>A Right click zone as Windows' area, in percent.</summary>
    public static RightArea AreaOf(Zone z) =>
        RightArea.Of((int)Math.Round(z.X * 100), (int)Math.Round(z.Y * 100), (int)Math.Round(z.W * 100), (int)Math.Round(z.H * 100));

    /// <summary>
    /// Before Right click was a zone's action, Default had a Thumb right click switch with its area, and a game profile its
    /// area: each becomes a Right click zone of its profile (where it has none), once.
    /// </summary>
    public static void MoveRightClicks()
    {
        var zones = Zones.ToList();
        bool changed = false;
        void To(string profile, RightArea a)
        {
            if (!a.Own || zones.Any(z => z.Profile == profile && z.Action == RightClickAction))
                return;
            zones.Add(new Zone(RightClickAction, "Press", RightClickAction, false, a.X / 100.0, a.Y / 100.0, a.W / 100.0, a.H / 100.0, "", profile));
            changed = true;
        }
        if (GetBool(ThumbRightClick, false))
            To("", RightArea.Parse(Get(ThumbRightClickArea, "")));
        var all = AllProfiles;
        foreach (Profile p in all.Where(p => p.Game && p.Area.Own))
            To(p.Name, p.Area);
        if (changed)
            SetZones(zones);
        if (GetBool(ThumbRightClick, false))
            SetBool(ThumbRightClick, false);
        if (all.Any(p => p.RightClick != "As in Windows"))
            AllProfiles = all.ConvertAll(p => p with { RightClick = "As in Windows" });
    }

    /// <summary>The normal profile picked to run everywhere no app's profile does ("" Default; one deleted meanwhile: Default).</summary>
    public static string BaseProfile =>
        Get(ProfileBase, "") is var b && AllProfiles.Exists(p => p.Name == b && p.Normal) ? b : "";

    /// <summary>The agent keeps the name of the profile that runs here (empty: Default), for the Zones page to show.</summary>
    public static readonly string ProfileNowPath = Path.Combine(Folder, "profile-now.txt");

    /// <summary>The profiles, game ones only while Settings › Features › Game profiles is on.</summary>
    public static List<Profile> Profiles => AllProfiles.FindAll(p => !p.Game || GetBool(GameProfiles, false));

    public static List<Profile> AllProfiles
    {
        get
        {
            var list = new List<Profile>();
            foreach (string one in Get(ProfileList, "").Split(';', StringSplitOptions.RemoveEmptyEntries))
                if (one.Split(',') is { Length: 4 or 5 } p && p[0].Length > 0)
                    list.Add(new Profile(Uri.UnescapeDataString(p[0]), Uri.UnescapeDataString(p[1]), p[2] == "1", Uri.UnescapeDataString(p[3]), p.Length < 5 || p[4] == "1"));
            return list;
        }
        set => Set(ProfileList, string.Join(';', value.ConvertAll(p =>
            $"{Uri.EscapeDataString(p.Name)},{Uri.EscapeDataString(p.Id)},{(p.Game ? 1 : 0)},{Uri.EscapeDataString(p.RightClick)},{(p.On ? 1 : 0)}")));
    }

    /// <summary>How hard a firm press is (pressure 0-255), set on the Click page's Try it: 130-220, below that hard
    /// normal clicks set it off, above it it's hard to reach (Phase 2: clicks peaked 65-128, hard presses 199-238).</summary>
    public const int FirmPressThresholdDefault = 150, FirmPressThresholdMin = 130, FirmPressThresholdMax = 220;

    public static int FirmThreshold =>
        int.TryParse(Get(FirmPressThreshold, ""), out int v) ? Math.Clamp(v, FirmPressThresholdMin, FirmPressThresholdMax) : FirmPressThresholdDefault;

    /// <summary>The firm press's action until one is picked (the Gestures screen's example).</summary>
    public const string FirmPressDefault = "Copy";

    /// <summary>The tap back's strength until fine-tuned: the Firm click preset (FeedbackClick encoding: strength,
    /// snap &lt;&lt; 8, thump &lt;&lt; 16).</summary>
    public const int TapBackDefault = 0x08081E;

    private const string ZoneKey = "Zone", GestureKey = "Gesture";

    /// <summary>Open Calculator, from before Open app: Open app with Calculator picked. Its detail (the keys of a custom
    /// shortcut, the app, the command) otherwise as it was.</summary>
    /// <summary>The firm press's action that does nothing: the press only starts gestures.</summary>
    public const string FirmPressNothing = "Nothing";

    /// <summary>
    /// Firm press got its own switch (user 2026-12-16): FirmPress.On is the switch, Nothing an action. Before, Nothing
    /// was the switch off; so once, a firm press that was off gets Nothing as its action, and turned on it starts
    /// gestures only, as before.
    /// </summary>
    public static void UpgradeFirmPress()
    {
        string done = Get("FirmPress.Switch", "");
        if (done == "2")
            return;
        if (done == "" && !GetBool(FirmPressOn, false))
            Set(FirmPressAction, FirmPressNothing);
        // Firm Press, then Draw became how the firm press's gestures are drawn (Draw: After it), under its switch: on, it
        // keeps Firm press on, as it ran without it before
        if (GetBool(GesturesPressDraw, false))
            SetBool(FirmPressOn, true);
        Set("FirmPress.Switch", "2");
    }

    public static (string Action, string Detail) Upgraded(string action, string detail) =>
        action == "Open Calculator" ? ("Open app", AppTarget.Calculator.Format()) : (action, detail);

    /// <summary>Firm Press, then Draw: how long it waits for a gesture once the fingers have lifted, ms (1, 2 or 3 s).</summary>
    public static int DrawWithinMs => int.TryParse(Get(GesturesDrawWithin, ""), out int v) && v is 1000 or 2000 or 3000 ? v : 2000;

    /// <summary>The action that follows the fingers while they move (Slide), not once they are done: only for a gesture that moves.</summary>
    public const string VolumeSlide = "Volume slide", PlaybackSlide = "Playback slide",
        BrightnessSlide = "Brightness slide", UndoRedo = "Undo / redo";

    /// <summary>The Swipes tab's five fingers: what each does, and its detail (keys, app, command); "": nothing.</summary>
    public static readonly string[] FiveWays = { "Tap", "Up", "Down", "Left", "Right" };

    public static (string Action, string Detail) Five(string way)
    {
        string v = Get("Five." + way, "");
        int bar = v.IndexOf(':');   // the file takes '|' out of every value; the detail is escaped, so ':' only parts them
        return bar < 0 ? (v, "") : (v[..bar], Uri.UnescapeDataString(v[(bar + 1)..]));
    }

    public static void SetFive(string way, string action, string detail) =>
        Set("Five." + way, action.Length == 0 ? "" : action + ":" + Uri.EscapeDataString(detail));

    /// <summary>One speed for every slide (the Swipes tab's Slides card); until set, what a slide gesture had.</summary>
    public static string SlideSpeed
    {
        get
        {
            string v = Get("Slides.Speed", "");
            if (Array.IndexOf(SlideTarget.Speeds, v) >= 0)
                return v;
            foreach (Gesture g in Gestures)
                if (IsSlide(g.Action))
                    return SlideTarget.Parse(g.Shortcut).Speed;
            return "Normal";
        }
        set => Set("Slides.Speed", value);
    }

    /// <summary>An action that follows the fingers (the agent's Slide).</summary>
    public static bool IsSlide(string action) => action is VolumeSlide or BrightnessSlide or PlaybackSlide or UndoRedo;

    /// <summary>What a gesture or a firm press can run (the agent's FirmPress.RunAction; the slides: gestures only, Slide).</summary>
    public static readonly string[] GestureActions =
        { "Copy", "Paste", "Open app", "Run command", "Show desktop", "Task View", "Number pad", VolumeSlide, BrightnessSlide, PlaybackSlide, UndoRedo, "Mute", "Play / pause", "Custom shortcut" };

    /// <summary>
    /// The tap back's pattern (the Gestures page's Tap back panel): up to <see cref="PatternTap.MaxTaps"/> taps, each at
    /// its time (0-300 ms after the first) with its own strength, snap and thump. Saved as
    /// <c>Gestures.TapBackPattern=0:30,8,8;80:30,8,8</c>; before patterns, one feel in <c>Gestures.TapBackFeel</c>.
    /// </summary>
    public static PatternTap[] TapBackPattern
    {
        get
        {
            var taps = PatternTap.Parse(Get(GesturesTapBackPattern, ""));
            if (taps.Length > 0)
                return taps;
            if (int.TryParse(Get(GesturesTapBackFeel, ""), out int v) && v > 0 && v <= 0xFFFFFF)
                return new[] { PatternTap.Of(0, v) };
            return PatternTap.Preset("Single");
        }
    }

    /// <summary>
    /// The user's own tap-back patterns, saved by name on the Tap back panel's cards (only Single is built in). Saved as
    /// <c>Gestures.TapBackSaved=Soft double&gt;0:20,4,4;80:20,4,4¦My rising&gt;…</c>: a name may not hold '¦' or '&gt;'
    /// ('|' can't part them: the file takes it out of every value).
    /// </summary>
    public static List<(string Name, PatternTap[] Taps)> TapBackSaved
    {
        get => ReadSaved(GesturesTapBackSaved, PatternTap.SpanMs, PatternTap.MaxTaps);
        set => Set(GesturesTapBackSaved, string.Join('¦', value.Select(p => $"{CleanName(p.Name)}>{PatternTap.Format(p.Taps)}")));
    }

    /// <summary>A pattern's name as it can be saved: no '¦', '|' or '&gt;', at most 24 characters.</summary>
    public static string CleanName(string name)
    {
        string s = new string(name.Where(c => c != '¦' && c != '|' && c != '>' && !char.IsControl(c)).ToArray()).Trim();
        return s.Length > 24 ? s[..24].TrimEnd() : s;
    }

    /// <summary>
    /// How the number pad turns on and off, the Number pad page's Turn on. Off is always on the trackpad, Enter held firmly whichever way turned it on
    /// (while it's on the trackpad is the keypad and the pointer can't reach the tray): the default, a firm press held for
    /// <see cref="NumberPadHoldMs"/> on the bottom-right corner (Enter) as held; held anywhere; two fingers pressing firmly; or on
    /// from the tray, off with a firm press held anywhere. Auto off turns it off too.
    /// </summary>
    public static readonly string[] NumberPadTurnOns = { "Hold in the corner", "Hold anywhere", "Two-finger press", "From the tray" };

    /// <summary>What each way says under its name in the Turn on menu.</summary>
    public static readonly string[] NumberPadTurnOnHints =
    {
        "Hold the marked corner (Enter) 1 s, on and off", "A firm press held 1 s anywhere; hold Enter to stop",
        "Two fingers press firmly; hold Enter to stop", "On from the tray; hold Enter to stop",
    };

    public static readonly string[] NumberPadHolds = { "1 s", "1.5 s", "2 s" };

    public static string NumberPadTurnOnNow
    {
        get
        {
            // the earlier ways: Tray only is From the tray, Press in the corner (one firm press, easy to set off) the hold
            string v = Get(NumberPadTurnOn, NumberPadTurnOns[0]) switch { "Tray only" => "From the tray", var x => x };
            return Array.IndexOf(NumberPadTurnOns, v) >= 0 ? v : NumberPadTurnOns[0];
        }
    }

    /// <summary>
    /// How the trackpad is held for the number pad (the Number pad page's Trackpad tiles): wide as usual (the default), or
    /// turned a quarter to stand tall, its top edge (the battery side) on the user's left or right, so the 4 × 5 keys
    /// come out near square.
    /// </summary>
    public static readonly string[] NumberPadTurns = { "Wide", "Turned left", "Turned right" };

    public static string NumberPadTurnNow
    {
        get
        {
            string v = Get(NumberPadTurn, NumberPadTurns[0]);
            return Array.IndexOf(NumberPadTurns, v) >= 0 ? v : NumberPadTurns[0];
        }
    }

    /// <summary>
    /// How the Number pad page draws a turned trackpad (Settings › Features › Number pad preview): always landscape (the
    /// default: the trackpad as it's made, its top edge on top, the keypad turned inside it) or as you hold it (standing
    /// tall, the keys upright).
    /// </summary>
    public static readonly string[] NumberPadPreviews = { "As you hold it", "Always landscape" };

    public static bool NumberPadPreviewLandscape => Get(NumberPadPreview, "Always landscape") != "As you hold it";

    /// <summary>How long the hold to turn the number pad on or off lasts (the Number pad page's Hold card, On at).</summary>
    /// <summary>The hold in ms: any time typed on the Hold card's On at ("1.2 s"), 0.5 to 3 s, to a tenth.</summary>
    public static int NumberPadHoldMs
    {
        get
        {
            string v = Get(NumberPadHold, "1 s").Replace("s", "").Trim();
            return double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out double s)
                ? (int)Math.Round(Math.Clamp(s, 0.5, 3) * 10) * 100 : 1000;
        }
    }

    /// <summary>A hold time as it's saved and shown: "1 s", "1.5 s".</summary>
    public static string HoldWords(int ms) => (ms / 1000.0).ToString("0.#", CultureInfo.InvariantCulture) + " s";

    /// <summary>
    /// What the hold feels like as it counts (the Number pad page's Hold card, Countdown): Thirds (the default, a light tick
    /// at the start, a third and two thirds: steady), Build-up (ticks coming faster and stronger: you feel the end
    /// coming), Last call (quiet, then one firm tap at 70%: let go now to cancel) or Silent (only the done taps).
    /// Each for a different need (user 2026-12-13); Quarters and Rising, too alike, were folded in.
    /// </summary>
    public static readonly string[] NumberPadCountdowns = { "Thirds", "Build-up", "Last call", "Silent" };

    /// <summary>What is felt when the hold is done (the Hold card, When done): Rise, fall (the default: on two taps
    /// rising, off falling), Double, Heartbeat.</summary>
    public static readonly string[] NumberPadDones = { "Rise, fall", "Double", "Heartbeat" };

    public static string NumberPadCountdownNow => Get(NumberPadCountdown, "Thirds") switch
    {
        "Rising" => "Build-up",   // the old picks, kept close
        "Quarters" => "Thirds",
        _ => Pick(NumberPadCountdown, NumberPadCountdowns),
    };

    public static string NumberPadDoneNow => Pick(NumberPadDone, NumberPadDones);

    /// <summary>Where the pill shows while the number pad is on (Vellum Number pad · Pill option B): the corners, the
    /// middles of the top and bottom (above the taskbar), by the pointer, or hidden.</summary>
    public static readonly string[] NumberPadPillPlaces =
        { "Top left", "Top centre", "Top right", "Bottom left", "Bottom centre", "Bottom right", "By the pointer", "Hidden" };

    public static string NumberPadPillPlaceNow => Get(NumberPadPosition, "Bottom centre") switch
    {
        "Top of the screen" => "Top centre",   // the old two places
        "Above the taskbar" => "Bottom centre",
        var v when Array.IndexOf(NumberPadPillPlaces, v) >= 0 => v,
        _ => "Bottom centre",
    };

    /// <summary>How much the pill says: Full (Num Lock's badge, the title, how to stop), Compact (badge and title), Badge.</summary>
    public static readonly string[] NumberPadPillStyles = { "Full", "Compact", "Badge" };

    public static string NumberPadPillStyleNow => Pick(NumberPadPillStyle, NumberPadPillStyles);

    private static string Pick(string key, string[] choices)
    {
        string v = Get(key, choices[0]);
        return Array.IndexOf(choices, v) >= 0 ? v : choices[0];
    }

    /// <summary>The countdown's ticks: each at a fraction of the hold, and how it feels.</summary>
    public static (double At, PatternTap Tap)[] NumberPadTicks(string countdown) => countdown switch
    {
        "Build-up" => new[] { (0.0, Tick(8)), (0.40, Tick(12)), (0.65, Tick(17)), (0.82, Tick(23)), (0.94, Tick(30)) },
        "Last call" => new[] { (0.70, new PatternTap(0, 32, 8, 6)) },
        "Silent" => Array.Empty<(double, PatternTap)>(),
        _ => new[] { (0.0, Tick(14)), (1 / 3.0, Tick(14)), (2 / 3.0, Tick(14)) },
    };

    private static PatternTap Tick(int strength) => new(0, strength, 4, 0);

    /// <summary>The taps felt when the hold is done and the number pad turns <paramref name="on"/> or off.</summary>
    public static PatternTap[] NumberPadDoneTaps(string done, bool on) => done switch
    {
        "Double" => new PatternTap[] { new(0, 30, 8, 8), new(80, 30, 8, 8) },
        "Heartbeat" => new PatternTap[] { new(0, 36, 8, 20), new(110, 20, 4, 8) },
        _ => on ? new PatternTap[] { new(0, 24, 6, 6), new(90, 34, 10, 10) } : new PatternTap[] { new(0, 34, 10, 10), new(90, 18, 4, 0) },
    };

    /// <summary>
    /// The hold as one pattern in its own time (the Hold pattern panel): a tap before <see cref="HoldOn"/> is a countdown
    /// tap at that share of the hold, in thousandths (so it stretches with On at); one from HoldOn on is felt when the
    /// hold is done, that many ms after it. Up to <see cref="HoldMaxTaps"/>, the done ones within 300 ms.
    /// </summary>
    public const int HoldOn = 1000, HoldDoneMs = 300, HoldMaxTaps = 10;

    /// <summary>A built-in hold: the countdown's ticks, then the done taps (turning <paramref name="on"/> or off).</summary>
    public static PatternTap[] NumberPadBuiltInHold(string countdown, string done, bool on)
    {
        var all = new List<PatternTap>();
        foreach (var (at, tap) in NumberPadTicks(countdown))
            all.Add(tap with { At = (int)Math.Round(at * HoldOn) });
        foreach (PatternTap t in NumberPadDoneTaps(done, on))
            all.Add(t with { At = HoldOn + t.At });
        return all.ToArray();
    }

    /// <summary>The user's own hold (empty: the Countdown and When done picks).</summary>
    public static PatternTap[] NumberPadCustomHold => PatternTap.Parse(Get(NumberPadHoldTaps, ""), HoldOn + HoldDoneMs, HoldMaxTaps);

    /// <summary>The hold felt now, in its own time: the user's own, or the built-in Countdown and When done.</summary>
    public static PatternTap[] NumberPadHoldTapsNow(bool on)
    {
        var custom = NumberPadCustomHold;
        return custom.Length > 0 ? custom : NumberPadBuiltInHold(NumberPadCountdownNow, NumberPadDoneNow, on);
    }

    /// <summary>A hold's time in ms from its start, for a hold of <paramref name="holdMs"/>.</summary>
    public static int HoldRealMs(int at, int holdMs) => at < HoldOn ? (int)Math.Round(at * (double)holdMs / HoldOn) : holdMs + at - HoldOn;

    /// <summary>Back from ms (a hold of <paramref name="holdMs"/>) to the hold's own time.</summary>
    public static int HoldOwnTime(int ms, int holdMs) =>
        ms < holdMs ? Math.Min(HoldOn - 1, (int)Math.Round(ms * (double)HoldOn / holdMs)) : HoldOn + Math.Min(HoldDoneMs, ms - holdMs);

    /// <summary>A whole hold as one pattern, ms from its start: the countdown, then the done taps at On (the Hold card's Play).</summary>
    public static PatternTap[] NumberPadHoldPattern(int holdMs, bool on) =>
        NumberPadHoldTapsNow(on).Select(t => t with { At = HoldRealMs(t.At, holdMs) }).ToArray();

    /// <summary>The countdown's taps, each at its share of the hold (0-1).</summary>
    public static (double At, PatternTap Tap)[] NumberPadHoldTicks() =>
        NumberPadHoldTapsNow(true).Where(t => t.At < HoldOn).Select(t => (t.At / (double)HoldOn, t with { At = 0 })).ToArray();

    /// <summary>The taps felt as the hold is done and the pad turns <paramref name="on"/> or off, ms after.</summary>
    public static PatternTap[] NumberPadDoneTapsNow(bool on) =>
        NumberPadHoldTapsNow(on).Where(t => t.At >= HoldOn).Select(t => t with { At = t.At - HoldOn }).ToArray();

    /// <summary>The user's own holds, saved by name on the Hold pattern panel's cards (as <see cref="TapBackSaved"/>).</summary>
    public static List<(string Name, PatternTap[] Taps)> NumberPadHoldSavedList
    {
        get => ReadSaved(NumberPadHoldSaved, HoldOn + HoldDoneMs, HoldMaxTaps);
        set => Set(NumberPadHoldSaved, string.Join('¦', value.Select(p => $"{CleanName(p.Name)}>{PatternTap.Format(p.Taps)}")));
    }

    private static List<(string Name, PatternTap[] Taps)> ReadSaved(string key, int span, int max)
    {
        var list = new List<(string, PatternTap[])>();
        foreach (string entry in Get(key, "").Split('¦', StringSplitOptions.RemoveEmptyEntries))
        {
            int gt = entry.IndexOf('>');
            var taps = gt > 0 ? PatternTap.Parse(entry[(gt + 1)..], span, max) : Array.Empty<PatternTap>();
            if (taps.Length > 0)
                list.Add((entry[..gt].Trim(), taps));
        }
        return list;
    }

    // ---- typing while the number pad is on (the Typing panel)

    /// <summary>What types a key: a finger landing on it (Touch, no click: the hand stays off the pad), a click (the
    /// default) or a firm click, for a hand resting heavily. Lightest first, as the Typing panel shows them.</summary>
    public static readonly string[] NumberPadTypeWiths = { "Touch", "Click", "Firm click" };

    /// <summary>The feel of each key: off, light (the default) or firm; Enter a double tap, ⌫ a softer one.</summary>
    public static readonly string[] NumberPadFeels = { "Off", "Light", "Firm" };

    /// <summary>A click on the line between two keys: the key nearer the finger now (the default), or the one it landed on.</summary>
    public static readonly string[] NumberPadBetweens = { "The nearer key", "The key you were on" };

    public static string NumberPadTypeWithNow =>
        Get(NumberPadTypeWith, "Click") is var v && Array.IndexOf(NumberPadTypeWiths, v) >= 0 ? v : "Click";

    /// <summary>The feel per key; before the Typing panel, Haptic per key off was Off.</summary>
    public static string NumberPadFeelNow => Get(NumberPadFeel, "") is var v && Array.IndexOf(NumberPadFeels, v) >= 0 ? v
        : GetBool(NumberPadHaptic, true) ? "Light" : "Off";

    public static string NumberPadBetweenNow => Pick(NumberPadBetween, NumberPadBetweens);

    /// <summary>One zone: a rectangle in fractions of the surface (0-1), what starts it and what it does, with the
    /// action's detail (the keys of a custom shortcut, the app, the command) as for a gesture, and the profile it is of
    /// ("" Default).</summary>
    public sealed record Zone(string Name, string Trigger, string Action, bool Haptic, double X, double Y, double W, double H, string Detail = "", string Profile = "");

    private static readonly object s_lock = new();
    private static Dictionary<string, string> s_values = new(StringComparer.OrdinalIgnoreCase);
    private static List<Zone> s_zones = new();
    private static List<Gesture> s_gestures = new();
    private static DateTime s_readTime = DateTime.MinValue;

    public static string Get(string key, string fallback)
    {
        lock (s_lock)
        {
            Refresh();
            return s_values.TryGetValue(key, out string? v) && v.Length > 0 ? v : fallback;
        }
    }

    public static bool GetBool(string key, bool fallback) => Get(key, fallback ? "1" : "0") == "1";

    public static void Set(string key, string value)
    {
        lock (s_lock)
        {
            Refresh();
            if (s_values.TryGetValue(key, out string? old) && old == value)
                return;
            s_values[key] = value;
            Save();
        }
    }

    public static void SetBool(string key, bool value) => Set(key, value ? "1" : "0");

    public static IReadOnlyList<Zone> Zones
    {
        get
        {
            lock (s_lock)
            {
                Refresh();
                return s_zones.ToArray();
            }
        }
    }

    /// <summary>Has the file got a zones list yet (none written: the app shows its examples)?</summary>
    public static bool HasZones
    {
        get
        {
            lock (s_lock)
            {
                Refresh();
                return s_values.ContainsKey("Zones");
            }
        }
    }

    /// <summary>The recorded gestures (Gestures page), in the order they were added.</summary>
    public static IReadOnlyList<Gesture> Gestures
    {
        get
        {
            lock (s_lock)
            {
                Refresh();
                return s_gestures.ToArray();
            }
        }
    }

    public static void SetGestures(IEnumerable<Gesture> gestures)
    {
        lock (s_lock)
        {
            Refresh();
            s_gestures = new List<Gesture>(gestures);
            Save();
        }
    }

    public static void SetZones(IEnumerable<Zone> zones)
    {
        lock (s_lock)
        {
            Refresh();
            var list = new List<Zone>(zones);
            if (s_values.ContainsKey("Zones") && list.Count == s_zones.Count && Same(list))
                return;   // nothing changed (the page saves after every redraw)
            s_zones = list;
            s_values["Zones"] = list.Count.ToString(CultureInfo.InvariantCulture);
            Save();
        }
    }

    private static bool Same(List<Zone> list)
    {
        for (int i = 0; i < list.Count; i++)
            if (list[i] != s_zones[i])
                return false;
        return true;
    }

    /// <summary>Reads the file again when it changed on disk; the first time without a file, takes the older registry values.</summary>
    private static void Refresh()
    {
        DateTime time;
        try
        {
            time = File.Exists(FilePath) ? File.GetLastWriteTimeUtc(FilePath) : DateTime.MinValue;
        }
        catch
        {
            return;
        }
        if (time == DateTime.MinValue)
        {
            if (s_readTime == DateTime.MinValue && s_values.Count == 0)
                Migrate();
            return;
        }
        if (time == s_readTime)
            return;
        string[] lines;
        try
        {
            lines = File.ReadAllLines(FilePath, Encoding.UTF8);
        }
        catch (IOException)
        {
            return;   // being written: the next read gets it
        }
        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var zones = new List<Zone>();
        var gestures = new List<Gesture>();
        foreach (string raw in lines)
        {
            string line = raw.Trim();
            if (line.Length == 0 || line[0] == '#')
                continue;
            int eq = line.IndexOf('=');
            if (eq <= 0)
                continue;
            string key = line[..eq].Trim(), value = line[(eq + 1)..].Trim();
            if (key.Equals(ZoneKey, StringComparison.OrdinalIgnoreCase))
            {
                if (ParseZone(value) is Zone z)
                    zones.Add(z);
            }
            else if (key.Equals(GestureKey, StringComparison.OrdinalIgnoreCase))
            {
                if (Gesture.Parse(value) is Gesture g)
                    gestures.Add(g);
            }
            else
                values[key] = value;
        }
        s_values = values;
        s_zones = zones;
        s_gestures = gestures;
        s_readTime = time;
    }

    /// <summary>Before this file: the tray icon style and the theme were in HKCU\Software\CuttingBoard.</summary>
    private static void Migrate()
    {
        try
        {
            using RegistryKey? k = Registry.CurrentUser.OpenSubKey(@"Software\CuttingBoard");
            foreach (string name in new[] { TrayIconStyle, Theme })
                if (k?.GetValue(name) is string v && v.Length > 0)
                    s_values[name] = v;
        }
        catch
        {
        }
    }

    // a zone line: Name|Trigger|Action|Haptic|X|Y|W|H|Detail|Profile, the last only outside Default ('|' can't be typed into a name: it's dropped when saving;
    // the detail is escaped, so it keeps its own; before Phase 6 there was no detail)
    private static Zone? ParseZone(string value)
    {
        string[] p = value.Split('|');
        if (p.Length is not (8 or 9 or 10))
            return null;
        var n = new double[4];
        for (int i = 0; i < 4; i++)
            if (!double.TryParse(p[4 + i], NumberStyles.Float, CultureInfo.InvariantCulture, out n[i]) || n[i] < 0 || n[i] > 1)
                return null;
        return new Zone(p[0], p[1], p[2], p[3] == "1", n[0], n[1], n[2], n[3], p.Length >= 9 ? Uri.UnescapeDataString(p[8]) : "",
            p.Length == 10 ? Uri.UnescapeDataString(p[9]) : "");
    }

    private static string Clean(string s) => s.Replace("|", "").Replace("\r", "").Replace("\n", "");

    private static string Num(double d) => Math.Round(d, 4).ToString(CultureInfo.InvariantCulture);

    /// <summary>The whole file, through a temporary one, so a reader never sees half of it.</summary>
    private static void Save()
    {
        var sb = new StringBuilder();
        sb.AppendLine("# CuttingBoard settings, shared by the settings app and the agent. Zone=Name|Trigger|Action|Haptic|X|Y|W|H|Detail|Profile (fractions of the surface)");
        var keys = new List<string>(s_values.Keys);
        keys.Sort(StringComparer.OrdinalIgnoreCase);
        foreach (string key in keys)
            if (!key.Equals("Zones", StringComparison.OrdinalIgnoreCase))
                sb.Append(key).Append('=').AppendLine(Clean(s_values[key]));
        if (s_values.ContainsKey("Zones"))
        {
            sb.AppendLine("Zones=" + s_zones.Count.ToString(CultureInfo.InvariantCulture));
            foreach (Zone z in s_zones)
                sb.Append(ZoneKey).Append('=').Append(Clean(z.Name)).Append('|').Append(Clean(z.Trigger)).Append('|')
                  .Append(Clean(z.Action)).Append('|').Append(z.Haptic ? '1' : '0').Append('|').Append(Num(z.X)).Append('|')
                  .Append(Num(z.Y)).Append('|').Append(Num(z.W)).Append('|').Append(Num(z.H)).Append('|').Append(Uri.EscapeDataString(z.Detail))
                  .AppendLine(z.Profile.Length > 0 ? "|" + Uri.EscapeDataString(z.Profile) : "");
        }
        foreach (Gesture g in s_gestures)
            sb.Append(GestureKey).Append('=').AppendLine(g.Format());
        try
        {
            Directory.CreateDirectory(Folder);
            string temp = FilePath + ".tmp";
            File.WriteAllText(temp, sb.ToString(), new UTF8Encoding(false));
            File.Move(temp, FilePath, overwrite: true);
            s_readTime = File.GetLastWriteTimeUtc(FilePath);
        }
        catch
        {
            // not saved: the value stays for this run
        }
    }
}

/// <summary>One tap of the tap back's pattern: when (ms after the first) and how it feels (the driver's three bytes).</summary>
internal readonly record struct PatternTap(int At, int Strength, int Snap, int Thump)
{
    public const int MaxTaps = 6, SpanMs = 800, MaxSnap = 0x20, MaxThump = 0x40;

    /// <summary>
    /// How long a pattern's bar can be, ms; <see cref="SpanMs"/> is the longest. Not any number: 300 fits a gesture, as a tap
    /// is only felt with a finger on the trackpad and they are off soon after one; longer is for a finger that stays.
    /// </summary>
    public static readonly int[] Lengths = { 300, 500, 800 };

    /// <summary>The driver's 24-bit value: strength, snap, thump from the low byte up, each in its safe range.</summary>
    public int Value => Math.Clamp(Strength, 0, 255) | Math.Clamp(Snap, 0, MaxSnap) << 8 | Math.Clamp(Thump, 0, MaxThump) << 16;

    public static PatternTap Of(int at, int value) => new(at, value & 0xFF, Math.Min((value >> 8) & 0xFF, MaxSnap), Math.Min((value >> 16) & 0xFF, MaxThump));

    /// <summary>The built-in patterns (then the user's own, <see cref="Settings.TapBackSaved"/>). Strengths near the click's
    /// own (macOS's Light / Medium / Firm press 21 / 23 / 30), a little stronger so the tap back is felt apart.</summary>
    public static readonly (string Name, string Desc, PatternTap[] Taps)[] Presets =
    {
        ("Tick", "A light touch", new PatternTap[] { new(0, 16, 4, 0) }),
        ("Single", "One tap", new PatternTap[] { new(0, 30, 8, 8) }),
        ("Thud", "One deep tap", new PatternTap[] { new(0, 38, 2, 40) }),
        ("Double", "Two quick taps", new PatternTap[] { new(0, 30, 8, 8), new(80, 30, 8, 8) }),
        ("Knock", "Two, further apart", new PatternTap[] { new(0, 34, 12, 14), new(180, 34, 12, 14) }),
        ("Triple", "Three quick taps", new PatternTap[] { new(0, 26, 8, 6), new(70, 26, 8, 6), new(140, 26, 8, 6) }),
        ("Rising", "Softer, then firm", new PatternTap[] { new(0, 18, 4, 4), new(90, 26, 6, 8), new(150, 36, 10, 12) }),
        ("Falling", "Firm, then softer", new PatternTap[] { new(0, 36, 10, 12), new(90, 26, 6, 8), new(150, 18, 4, 4) }),
        ("Heartbeat", "Strong, then soft", new PatternTap[] { new(0, 36, 8, 20), new(110, 20, 4, 8) }),
        ("Gallop", "Two pairs", new PatternTap[] { new(0, 30, 8, 8), new(60, 18, 4, 4), new(160, 30, 8, 8), new(220, 18, 4, 4) }),
        ("Roll", "Six, building up", new PatternTap[] { new(0, 12, 4, 0), new(50, 16, 4, 2), new(100, 20, 6, 4), new(150, 24, 6, 6), new(200, 28, 8, 8), new(250, 34, 10, 10) }),
        ("Buzz", "Blunt, for a no", new PatternTap[] { new(0, 22, 0, 12), new(35, 22, 0, 12), new(70, 22, 0, 12), new(105, 22, 0, 12) }),
    };

    /// <summary>A built-in pattern's taps by its name.</summary>
    public static PatternTap[] Preset(string name) => Array.Find(Presets, p => p.Name == name).Taps;

    /// <summary>As felt with silent clicking: no snap, no thump, every tap as soft as the click is then.</summary>
    public static PatternTap[] Quiet(PatternTap[] taps) => Array.ConvertAll(taps, t => t with { Snap = 0, Thump = 0 });

    public static PatternTap[] Parse(string text) => Parse(text, SpanMs, MaxTaps);

    /// <summary>A pattern written as text, its times within <paramref name="span"/> ms, at most <paramref name="max"/> taps.</summary>
    public static PatternTap[] Parse(string text, int span, int max)
    {
        var taps = new List<PatternTap>();
        foreach (string part in text.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            string[] tv = part.Split(':');
            string[] f = tv.Length == 2 ? tv[1].Split(',') : Array.Empty<string>();
            if (f.Length != 3 || !int.TryParse(tv[0], out int at) || !int.TryParse(f[0], out int st) || !int.TryParse(f[1], out int sn)
                || !int.TryParse(f[2], out int th))
                continue;
            taps.Add(new(Math.Clamp(at, 0, span), Math.Clamp(st, 0, 255), Math.Clamp(sn, 0, MaxSnap), Math.Clamp(th, 0, MaxThump)));
            if (taps.Count == max)
                break;
        }
        taps.Sort((a, b) => a.At.CompareTo(b.At));
        return taps.ToArray();
    }

    public static string Format(IEnumerable<PatternTap> taps)
    {
        var sb = new StringBuilder();
        foreach (var t in taps)
        {
            if (sb.Length > 0)
                sb.Append(';');
            sb.Append(CultureInfo.InvariantCulture, $"{t.At}:{t.Strength},{t.Snap},{t.Thump}");
        }
        return sb.ToString();
    }
}
