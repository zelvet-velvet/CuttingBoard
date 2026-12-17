using System;
using System.Collections.Generic;
using System.Linq;

namespace CuttingBoard.Agent;

/// <summary>
/// The recorded gestures at work (Phase 5): follows the fingers (<see cref="GestureCapture"/>), and once they have all
/// lifted runs the recorded gesture they did, if any. A gesture starts with a firm press (one or two fingers would
/// otherwise move the pointer or scroll; <see cref="FirmPress"/> tells the firm press from a click and keeps the pointer
/// still meanwhile) or on touch (three fingers and more). Everything runs on the input thread; nothing is followed while no
/// gesture is on. Each go that could have been one is written to gestures.log, with how close it came.
/// </summary>
internal static class Gestures
{
    private static List<Gesture> s_on = new();
    private static float s_widest, s_widestW, s_palmMm, s_palmW;   // this go's widest finger and widest palm, mm (for the log)
    // those that run without Firm Press, then Draw: not with 3 or 4 fingers while Windows uses that many
    private static List<Gesture> s_free = new();

    // the slides (Settings.IsSlide), apart: they start as the fingers move, never by the shape they made
    private static List<Gesture> s_slides = new(), s_freeSlides = new();

    /// <summary>Firm Press, then Draw is listening: every touch is followed, and any gesture may come, however it starts.</summary>
    public static bool Listening
    {
        get => s_listening;
        set
        {
            s_listening = value;
            Drop();
        }
    }
    private static bool s_listening;

    /// <summary>The last go the fingers made stood still (a press, not a shape).</summary>
    public static bool LastStill { get; private set; }
    private static readonly GestureCapture s_capture = new();
    private static IntPtr s_recorder, s_pauser;

    // resting this long at the end of a shape runs it, the fingers still down; longer when another gesture could still
    // come of it (a swipe down that turns into an L)
    private const int RestMs = 60, RestLongMs = 220;
    private static bool s_done;      // this touch has had its answer
    private static bool s_looked;    // this rest has been looked at

    /// <summary>A gesture that starts on touch is on: every touch of three fingers and more is followed.</summary>
    private static bool s_touch;

    /// <summary>A gesture that starts with a firm press of one finger / of two and more is on.</summary>
    public static bool FirmOne { get; private set; }
    public static bool FirmMany { get; private set; }
    /// <summary>A gesture of one finger is on: else one finger moving while listening is only the pointer.</summary>
    public static bool OneFinger { get; private set; }

    public static bool On => s_on.Count > 0 || s_slides.Count > 0 || s_free.Count > 0 || s_freeSlides.Count > 0 || RecorderOpen;

    /// <summary>The settings app is recording a gesture, in front or not: the touches and the mouse hook stay on.</summary>
    public static bool RecorderOpen => s_recorder != IntPtr.Zero && Native.IsWindow(s_recorder);

    /// <summary>Recording, with the settings app in front: the trackpad is its alone, no pointer, click, scroll or gesture.</summary>
    public static bool Recording => s_recorder != IntPtr.Zero && Native.GetForegroundWindow() == s_recorder;

    /// <summary>Gestures and the desktop loop rest: recording, or the settings app in front shows the touches (the Overview).</summary>
    public static bool Paused => Recording || (s_pauser != IntPtr.Zero && Native.GetForegroundWindow() == s_pauser);

    /// <summary>Whether a firm press of this many fingers starts a gesture.</summary>
    public static bool StartsFirm(int fingers) => !Paused && (fingers > 1 ? FirmMany : FirmOne);

    public static void Read()
    {
        s_on = new List<Gesture>();
        s_free = new List<Gesture>();
        s_slides = new List<Gesture>();
        s_freeSlides = new List<Gesture>();
        (s_touch, FirmOne, FirmMany) = (false, false, false);
        OneFinger = Settings.Gestures.Any(g => g.On && g.Fingers == 1);
        bool three = WindowsGestures.Uses(3), four = WindowsGestures.Uses(4);
        // a gesture that starts with a firm press runs only while Firm press is on: off, a firm press is a click and the
        // pointer never waits (user 2026-12-16)
        bool firm = Settings.GetBool(Settings.FirmPressOn, false);
        foreach (Gesture g in Settings.Gestures.Concat(Gesture.FiveFingers()))
            if (g.On && (g.Slides || !Settings.IsSlide(g.Action)) && (g.Action != "Custom shortcut" || KeyNames.Parse(g.Shortcut).Length > 0))
            {
                // the Swipes tab's five fingers are Windows-like touch gestures: never after a firm press, where five
                // fingers draw your own (user 2026-12-17: a five-finger shape after the press ran 5 fingers right)
                if (!g.AnyHand)
                    (g.Slides ? s_slides : s_on).Add(g);
                if (g.Fingers == 3 && three || g.Fingers == 4 && four)
                    continue;   // Windows would take it: only after a firm press (Firm Press, then Draw)
                if (g.Firm && !firm)
                    continue;   // Firm press is off
                (g.Slides ? s_freeSlides : s_free).Add(g);
                s_touch |= !g.Firm;
                FirmOne |= g.Firm && g.Fingers == 1;
                FirmMany |= g.Firm && g.Fingers > 1;
            }
        Drop();
    }

    /// <summary>The settings app starts (its window) or stops (zero) recording.</summary>
    public static void Record(IntPtr window)
    {
        s_recorder = window;
        Drop();
    }

    /// <summary>The settings app pauses the gestures while it is in front (its window), or no longer (zero).</summary>
    public static void Pause(IntPtr window)
    {
        s_pauser = window;
        Drop();
    }

    /// <summary>
    /// A whole frame; <paramref name="drawing"/>: a firm press started a gesture. True while the fingers are followed and
    /// should be ended by <see cref="Lifted"/> even if the trackpad never reports them gone.
    /// </summary>
    public static bool Frame(bool drawing)
    {
        if ((s_on.Count == 0 && s_slides.Count == 0 && s_free.Count == 0 && s_freeSlides.Count == 0) || Paused)
            return false;
        Span<(int Id, float X, float Y)> now = stackalloc (int, float, float)[TouchReader.MaxContacts];
        int n = 0;
        for (int i = 0; i < TouchReader.ContactCount; i++)
            if (TouchReader.Contacts[i] is var c && (!c.Palm || s_capture.Tracks(c.Id)))   // a followed finger stays one
            {
                now[n++] = (c.Id, c.X, c.Y);
                if (c.Mm > s_widest)
                    (s_widest, s_widestW) = (c.Mm, c.WideMm);
            }
            else if (TouchReader.Contacts[i].Palm && TouchReader.Contacts[i].Mm > s_palmMm)
                (s_palmMm, s_palmW) = (TouchReader.Contacts[i].Mm, TouchReader.Contacts[i].WideMm);
        drawing |= s_listening;
        if (n == 0 || (!drawing && !(s_touch && (n >= 3 || s_capture.Fingers >= 3))))
            return s_capture.Active;
        s_capture.Frame(now[..n], drawing, Environment.TickCount64);
        return true;
    }

    /// <summary>The slide the fingers have just started, after a frame; null for none (yet).</summary>
    public static Gesture? SlideStarts()
    {
        if (s_done || Paused || !s_capture.Active || s_capture.Ended)
            return null;
        foreach (Gesture g in s_listening ? s_slides : s_freeSlides)
        {
            if (g.Fingers != s_capture.Fingers || (!s_listening && g.Firm != s_capture.Firm))
                continue;
            float dx = 0, dy = 0;
            for (int i = 0; i < s_capture.Fingers; i++)
            {
                var p = s_capture.Path(i);
                (dx, dy) = (dx + (p[^1].X - p[0].X) / s_capture.Fingers, dy + (p[^1].Y - p[0].Y) / s_capture.Fingers);
            }
            if (g.Kind == SlideKind.Round ? GestureTake.StartsDial(Middle()) : GestureTake.StartsSlide(dx, dy, g.SlidesUpright))
                return g;
        }
        return null;
    }

    /// <summary>Where the middle of the fingers has gone, mm.</summary>
    private static IEnumerable<(float X, float Y)> Middle()
    {
        int n = s_capture.Fingers, all = int.MaxValue;
        for (int i = 0; i < n; i++)
            all = Math.Min(all, s_capture.Path(i).Count);
        for (int k = 0; k < all; k++)
        {
            float x = 0, y = 0;
            for (int i = 0; i < n; i++)
                (x, y) = (x + s_capture.Path(i)[k].X / n, y + s_capture.Path(i)[k].Y / n);
            yield return (x, y);
        }
    }

    /// <summary>
    /// Looks, after each frame, whether the gesture is done while fingers are still on the trackpad: the first finger has
    /// lifted, or they rest at the end of a shape that fits. Then it can be felt (the tap back), not only seen. False: not yet.
    /// </summary>
    public static bool Early(out Gesture? found, out bool press)
    {
        (found, press) = (null, false);
        if (s_done || !s_capture.Active)
            return false;
        if (s_capture.Ended)
        {
            found = Look(s_capture.SoFar(), out press);
            return s_done = true;
        }
        if (s_capture.RestMs < RestMs)
        {
            s_looked = false;
            return false;
        }
        if (s_looked || s_capture.RestMs < (Others() ? RestLongMs : RestMs))
            return false;
        s_looked = true;
        if (s_capture.SoFar() is not { Still: false } go || Gesture.Find(s_listening ? s_on : s_free, go) is null)
            return false;
        found = Look(go, out press);
        return s_done = true;
    }

    /// <summary>More than one gesture with these fingers and this start is on.</summary>
    private static bool Others()
    {
        int n = 0;
        foreach (Gesture g in s_listening ? s_on : s_free)
            if (g.Fingers == s_capture.Fingers && g.Firm == s_capture.Firm)
                n++;
        return n > 1;
    }

    /// <summary>The fingers have lifted: the gesture they did, or null.</summary>
    /// <param name="press">It was only a firm press of one or two fingers, and no recorded gesture.</param>
    public static Gesture? Lifted(out bool press)
    {
        press = false;
        bool answered = s_done;
        GestureTake? take = s_capture.Active ? s_capture.Finish() : null;
        s_done = s_looked = false;
        return answered ? null : Look(take, out press);
    }

    private static Gesture? Look(GestureTake? take, out bool press)
    {
        press = false;
        if (take is not GestureTake go)
            return null;
        LastStill = go.Still;
        Gesture? found = go.Still && (go.Fingers == 1 || s_listening) ? null : Gesture.Find(s_listening ? s_on : s_free, go, anyStart: s_listening);
        press = found is null && go is { Firm: true, Fingers: <= 2, Still: true };
        var near = new System.Text.StringBuilder();
        foreach (Gesture g in s_listening ? s_on : s_free)
            if (g.Measure(s_listening ? go with { Firm = g.Firm } : go) is Gesture.Fit f)
                near.Append($"  {g.Name} {f.Average:0.00} of {g.Limit:0.00}, worst {f.Worst:0.00}{(g.WorstLimit is float w ? $" of {w:0.00}" : "")}, wobble {f.Wobble:0.00}{(g.WobbleLimit is float x ? $" of {x:0.00}" : "")}");
        // the touch sizes, to set the palm's size by (TouchReader.PalmMm, user 2026-12-17)
        string sizes = $", widest finger {s_widest:0.0} × {s_widestW:0.0} mm{(s_palmMm > 0 ? $", a palm {s_palmMm:0.0} × {s_palmW:0.0} mm" : "")}";
        (s_widest, s_widestW, s_palmMm, s_palmW) = (0, 0, 0, 0);
        Log($"{(s_listening ? "after the press: " : "")}{go.Fingers} finger{(go.Fingers > 1 ? "s" : "")}{(go.Firm ? ", firm" : "")}, {go.Ms} ms, {go.Size:0} mm{sizes}: {(found is null ? "nothing" : found.Name)}{(near.Length > 0 ? " |" + near : "")}");
        return found;
    }

    /// <summary>What the fingers have done so far stands still (or nothing yet).</summary>
    /// <summary>How many fingers the shape so far has.</summary>
    public static int FingersSoFar => s_capture.Fingers;

    public static bool StillSoFar => s_capture.SoFar() is not { Still: false };

    public static void Drop()
    {
        Slide.Stop();
        s_capture.Reset();
        s_done = s_looked = false;
    }

    private static readonly string LogPath = System.IO.Path.Combine(Settings.Folder, "gestures.log");

    public static void Log(string line) => LogFile.Write(LogPath, 100_000, line);
}
