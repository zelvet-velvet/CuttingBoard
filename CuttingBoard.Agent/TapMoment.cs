using System;
using System.Globalization;
using System.Linq;

namespace CuttingBoard.Agent;

/// <summary>
/// A moment the trackpad taps back at (the Tap back page, user 2026-12-14): each has a switch and a pattern of its own.
/// The number pad's keys and hold have theirs on its own page, as they go with typing and with the hold's length. All of
/// them, the number pad's too, rest while <see cref="AllOn"/> is off. Shared by the agent, which plays them, and the app.
/// </summary>
internal sealed record TapMoment(string Id, string Name, string Title, bool FirstOn, string First)
{
    public static readonly TapMoment
        Run = new("run", "A gesture runs", "A gesture runs", true, "Single"),
        Ready = new("ready", "Ready to draw", "Ready to draw", false, "Tick"),
        No = new("no", "Not recognised", "Not recognised", false, "Buzz"),
        Step = new("step", "Each step", "Each step of a slide", true, "Tick"),
        End = new("end", "At the end", "A slide reaches its end", false, "Thud"),
        Zone = new("zone", "A zone runs", "A zone runs", true, "Single");   // and the zone's own Haptic tap is on

    private const string AllKey = "TapBack.On";

    /// <summary>The switch over all of them: off, the trackpad only clicks.</summary>
    public static bool AllOn
    {
        get => Settings.GetBool(AllKey, true);
        set => Settings.SetBool(AllKey, value);
    }

    /// <summary>
    /// With silent clicking, every pattern plays without its Snap and Thump (the sound), so the trackpad stays quiet
    /// (the Tap back page's Quiet with silent clicks; on by default). Off: patterns play as drawn (user 2026-12-16).
    /// </summary>
    public static bool QuietWithSilent
    {
        get => Settings.GetBool("TapBack.QuietWithSilent", true);
        set => Settings.SetBool("TapBack.QuietWithSilent", value);
    }

    // a gesture running keeps the keys it had before there were others
    private string OnKey => Id == "run" ? Settings.GesturesTapBack : $"TapBack.{Id}.On";
    private string PatternKey => Id == "run" ? Settings.GesturesTapBackPattern : $"TapBack.{Id}.Pattern";

    public bool On
    {
        get => Settings.GetBool(OnKey, FirstOn);
        set => Settings.SetBool(OnKey, value);
    }

    /// <summary>One short tap only: a slide's steps can come 40 ms apart, two taps would run into the next step's.</summary>
    public bool OneTap => Id == "step";

    public PatternTap[] Taps
    {
        get
        {
            var taps = Id == "run" ? Settings.TapBackPattern : PatternTap.Parse(Settings.Get(PatternKey, ""));
            if (taps.Length == 0)
                taps = PatternTap.Preset(First);
            return OneTap ? taps[..1] : taps;
        }
        set => Settings.Set(PatternKey, PatternTap.Format(value));
    }

    /// <summary>How long the pattern's bar is: 300 ms unless picked longer, never shorter than its last tap.</summary>
    public int Length
    {
        get
        {
            int last = Taps[^1].At, set = int.TryParse(Settings.Get($"TapBack.{Id}.Length", ""), out int v) ? v : PatternTap.Lengths[0];
            return PatternTap.Lengths.FirstOrDefault(l => l >= set && l >= last, PatternTap.SpanMs);
        }
        set => Settings.Set($"TapBack.{Id}.Length", value.ToString(CultureInfo.InvariantCulture));
    }

    // ---------------------------------------------------------------- how often a slide's step is felt

    private static string EveryKey(string action) => action == Settings.PlaybackSlide ? "TapBack.EverySeconds" : "TapBack.EveryPercent";

    /// <summary>A step is felt after this many percent, or seconds for playback: one setting for every slide.</summary>
    public static int Every(string action)
    {
        if (int.TryParse(Settings.Get(EveryKey(action), ""), out int v) && Array.IndexOf(SlideTarget.Choices(action), v) >= 0)
            return v;
        // until it is set here: what a slide had when each had its own
        foreach (Gesture g in Settings.Gestures)
            if (Settings.IsSlide(g.Action) && g.Action == Settings.PlaybackSlide == (action == Settings.PlaybackSlide) && SlideTarget.Parse(g.Shortcut) is { Every: > 0 } t)
                return t.EveryFor(action);
        return new SlideTarget("Normal", true).EveryFor(action);
    }

    public static void SetEvery(string action, int every) => Settings.Set(EveryKey(action), every.ToString(CultureInfo.InvariantCulture));
}
