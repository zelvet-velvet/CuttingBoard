using System;
using System.Linq;

namespace CuttingBoard.Agent;

/// <summary>
/// Zones (Phase 6): parts of the trackpad drawn on the Zones page, each running its action when one finger taps,
/// clicks or presses firmly inside it (its Trigger). Only one finger: two or more are Windows' and the gestures'. The
/// click that would have gone to the app is dropped (FirmPress's hook): a Press zone's own, a Tap zone's tap-to-click
/// that Windows sends after the finger lifts. A Firm press zone holds its click back as the firm press does; a click
/// that doesn't turn firm goes on as a click. Off while the number pad is on, a gesture is being recorded or the
/// settings app is in front (Gestures.Paused). A Right click zone isn't run here: it is Windows' own (Profiles).
/// Runs on the input thread.
/// </summary>
internal static class Zones
{
    public const string Tap = "Tap", Press = "Press", Firm = "Firm press", Slide = "Slide", Hold = "Hold";   // Hold: a game profile's only (GameZones)

    // a tap: lifted this soon, moved this little (fractions of the surface: about 5 mm on the trackpad), one finger throughout
    private const long TapMs = 250;
    private const float TapMove = 0.035f;

    private static Settings.Zone[] s_all = Array.Empty<Settings.Zone>();     // every profile's
    private static Settings.Zone[] s_zones = Array.Empty<Settings.Zone>();   // the running profile's
    private static bool s_on;

    // the tap being watched: where and when its finger landed, the zone it landed in (-1: none, or not a tap any more)
    private static int s_tapZone = -1;
    private static long s_tapMs;
    private static float s_tapX, s_tapY;
    private static bool s_wasTouching;

    /// <summary>The Overview's and the Zones page's switch: off until turned on, as zones saved before they ran (the
    /// page's examples) would otherwise take clicks at once.</summary>
    public static bool Enabled => Settings.GetBool(Settings.ZonesOn, false);

    public static void Read()
    {
        s_on = Settings.HasZones;
        // the page's switch is every profile's zones, a game's too (Game mode, 2026-12-15); an app profile turned off
        // doesn't run at all (Profiles), so its zones never come up
        bool on = Enabled;
        string[] games = Settings.Profiles.Where(p => p.Game).Select(p => p.Name).ToArray();
        s_all = s_on && on
            ? Settings.Zones.Select(z => Settings.Upgraded(z.Action, z.Detail) is var (a, d) ? z with { Action = a, Detail = d } : z)
                .Where(z => z.Action.Length > 0 && z.Action != Settings.RightClickAction && z.Trigger != Slide).ToArray()
            : Array.Empty<Settings.Zone>();
        NeedsHook = s_all.Any(z => !games.Contains(z.Profile));
        Use();
    }

    /// <summary>The zones of the profile that runs now (Profiles).</summary>
    public static void Use()
    {
        s_zones = Array.FindAll(s_all, z => z.Profile == Profiles.Now);
        s_tapZone = -1;
    }

    /// <summary>Zones listen now: some are set, and nothing else has the trackpad.</summary>
    public static bool On => s_zones.Length > 0 && !Gestures.Paused && !NumberPad.IsOn;

    /// <summary>Some zone is pressed (a click or a firm press): the mouse hook must see the clicks.</summary>
    public static bool NeedsHook { get; private set; }

    /// <summary>The zone of that trigger under one finger at (x, y), or -1.</summary>
    public static int At(Touch t, string trigger)
    {
        if (!On || !t.Touching || t.Fingers != 1)
            return -1;
        for (int i = 0; i < s_zones.Length; i++)
        {
            Settings.Zone z = s_zones[i];
            if (z.Trigger == trigger && t.X >= z.X && t.X <= z.X + z.W && t.Y >= z.Y && t.Y <= z.Y + z.H)
                return i;
        }
        return -1;
    }

    public static int Count => s_zones.Length;

    public static Settings.Zone Get(int i) => s_zones[i];

    /// <summary>
    /// Every touch frame: follows a finger that landed in a Tap zone. Returns the zone when it lifted as a tap
    /// (soon, still, alone, no click of the trackpad's button), else -1.
    /// </summary>
    public static int Frame(Touch t)
    {
        bool landed = t.Touching && !s_wasTouching;
        s_wasTouching = t.Touching;
        if (!On)
        {
            s_tapZone = -1;
            return -1;
        }
        if (landed)
        {
            s_tapZone = At(t, Tap);
            (s_tapMs, s_tapX, s_tapY) = (Environment.TickCount64, t.X, t.Y);
            return -1;
        }
        if (s_tapZone < 0)
            return -1;
        if (t.Touching)
        {
            if (t.Fingers != 1 || t.Button || Math.Abs(t.X - s_tapX) > TapMove || Math.Abs(t.Y - s_tapY) > TapMove
                || Environment.TickCount64 - s_tapMs > TapMs)
                s_tapZone = -1;   // a second finger, a click, a move or a rest: not a tap
            return -1;
        }
        int zone = s_tapZone;
        s_tapZone = -1;
        return Environment.TickCount64 - s_tapMs <= TapMs ? zone : -1;
    }
}
