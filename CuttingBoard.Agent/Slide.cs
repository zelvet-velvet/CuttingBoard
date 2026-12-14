using System;

namespace CuttingBoard.Agent;

/// <summary>
/// A slide at work: while the fingers of its gesture stay down, the volume, the brightness, what is playing or the undo
/// steps follow them. A straight
/// gesture is a slider (up or right: louder, on), a round one a dial (clockwise: louder, on). <see cref="Volume"/>,
/// <see cref="Brightness"/> and <see cref="Media"/> (playback) do it, shown on a pill; undo and redo are the app's own keys. It counts each finger's own movement, so one that lifts or lands on the way makes no jump.
/// Input thread only.
/// </summary>
internal static class Slide
{
    private const int TapGapMs = 40;         // a fast slide: no closer than this, they would blur into a buzz

    private static readonly Contact[] s_before = new Contact[TouchReader.MaxContacts];
    private static int s_beforeCount, s_fingers;
    private static bool s_upright, s_dial;
    private static string s_what = "";        // its action
    private static ushort[] s_undo = Array.Empty<ushort>(), s_redo = Array.Empty<ushort>();   // none: not in this app
    private static TurnMeter s_turn;
    private static float s_x, s_y;           // the fingers' middle since it started, mm
    private static double s_perMm;            // playback: seconds, else percent
    private static double s_every, s_feltAt;  // a tap back after this much (percent, seconds), and where the last one was
    private static float s_wayBack;          // gone this far against the way the arrows point, mm
    private static bool s_back, s_moving, s_atEnd;
    private static float s_stepMm, s_along;  // movement not yet made into a step
    private static int s_steps;
    private static long s_tapAt;
    private static string s_name = "";

    /// <summary>A slide is going on: the touches are its alone.</summary>
    public static bool On { get; private set; }

    public static void Start(Gesture g)
    {
        SlideTarget t = SlideTarget.Parse(g.Shortcut) with { Speed = Settings.SlideSpeed };
        (s_upright, s_stepMm, s_fingers, s_name) = (g.SlidesUpright, t.StepMm, g.Fingers, g.Name);
        (s_dial, s_what) = (g.Kind == SlideKind.Round, g.Action);
        s_perMm = s_what == Settings.PlaybackSlide ? t.SecondsPerMm : 2 / t.StepMm;
        (s_every, s_feltAt, s_wayBack, s_back, s_moving, s_atEnd) = (TapMoment.Every(s_what), 0, 0, false, false, true);
        (s_turn, s_x, s_y) = (default, 0, 0);
        (s_along, s_steps, s_tapAt) = (0, 0, 0);
        On = true;
        Keep();
        switch (s_what)
        {
            case Settings.PlaybackSlide:
                Media.Begin();
                break;
            case Settings.BrightnessSlide:
                Brightness.Begin(Launcher.PointerMonitor);
                break;
            case Settings.VolumeSlide:
                Volume.Begin();
                break;
            case Settings.UndoRedo:
                s_stepMm = t.UndoMm;
                IntPtr front = Launcher.GetForegroundWindow();
                bool terminal = Launcher.IsTerminal(front);
                (s_undo, s_redo) = terminal ? (Array.Empty<ushort>(), Array.Empty<ushort>()) : (Keys.Parse("Ctrl+Z"), Keys.Parse(Launcher.RedoKeys(front)));
                break;
        }
    }

    /// <summary>A whole frame with fingers on the trackpad.</summary>
    public static void Frame()
    {
        float dx = 0, dy = 0;
        int n = 0;
        for (int i = 0; i < TouchReader.ContactCount; i++)
            if (TouchReader.Contacts[i] is { Palm: false } c)
                for (int j = 0; j < s_beforeCount; j++)
                    if (s_before[j].Id == c.Id)
                    {
                        dx += (c.X - s_before[j].X) * GestureTake.PadW;
                        dy += (c.Y - s_before[j].Y) * GestureTake.PadH;
                        n++;
                        break;
                    }
        Keep();
        // they never lift together: the last one or two leaving don't count
        if (n == 0 || n < Math.Min(s_fingers, 3))
            return;
        (dx, dy) = (dx / n, dy / n);
        (s_x, s_y) = (s_x + dx, s_y + dy);
        float mm = s_dial ? s_turn.Add(s_x, s_y) / 360 * SlideTarget.MmPerTurn : s_upright ? -dy : dx;
        Way(mm);
        if (s_what != Settings.UndoRedo)
        {
            Far(mm);
            return;
        }
        ShowPill();
        s_along += mm;
        int steps = (int)(s_along / s_stepMm);
        if (steps == 0)
            return;
        s_along -= steps * s_stepMm;
        s_steps += steps;
        for (int i = Math.Abs(steps); i > 0; i--)
            Keys.Send(steps > 0 ? s_redo : s_undo);
        if (s_undo.Length > 0)
            Tap();
    }

    private const float TurnMm = 2;   // less than this the other way is the hand's shake

    /// <summary>The way the fingers go now, for the pill's arrows: at once at first, then after a little way back.</summary>
    private static void Way(float mm)
    {
        if (mm == 0)
            return;
        if (!s_moving)
            (s_moving, s_back) = (true, mm < 0);
        else if (mm < 0 == s_back)
            s_wayBack = 0;
        else if ((s_wayBack += MathF.Abs(mm)) >= TurnMm)
            (s_back, s_wayBack) = (!s_back, 0);
    }

    /// <summary>It is this far from where it began: a tap back for every <see cref="s_every"/>.</summary>
    private static void Felt(double gone)
    {
        if (Math.Abs(gone - s_feltAt) < s_every)
            return;
        s_feltAt += Math.Truncate((gone - s_feltAt) / s_every) * s_every;
        Tap();
    }

    /// <summary>Volume, brightness and playback: as far as the fingers went, not in steps.</summary>
    private static void Far(float mm)
    {
        double by = mm * s_perMm;
        if (by != 0)
            switch (s_what)
            {
                case Settings.PlaybackSlide:
                    Media.Move(by);
                    break;
                case Settings.BrightnessSlide:
                    Brightness.Move(by);
                    break;
                default:
                    Volume.Move(by);
                    break;
            }
        ShowPill();
        // as far as it really went: nothing is felt past the end, or with nothing to move
        var (state, at, from) = s_what switch
        {
            Settings.PlaybackSlide => (Media.Now.State, Media.Now.At, Media.Now.From),
            Settings.BrightnessSlide => Brightness.Now,
            _ => Volume.Now,
        };
        if (state != Media.State.Found)
            return;
        Felt(at - from);
        double top = s_what == Settings.PlaybackSlide ? Media.Now.Length : 100;
        bool end = at <= 0 || at >= top;
        if (end && !s_atEnd)
            Haptic.Moment(TapMoment.End);   // it came to an end, not began there
        s_atEnd = end;
    }

    /// <summary>Its pill as it is now; none for undo (the app shows it).</summary>
    public static void ShowPill()
    {
        if (s_what == Settings.PlaybackSlide)
            Listen.ShowTime(s_back);
        else if (s_what == Settings.BrightnessSlide)
            Listen.ShowLevel('s', "Brightness", Brightness.Now, "This screen can't be set");
        else if (s_what == Settings.VolumeSlide)
            Listen.ShowLevel('v', "Volume", Volume.Now, "No sound output");
        else if (s_what == Settings.UndoRedo && s_undo.Length == 0)
            Listen.ShowWords("Undo is off in terminals", s_back ? 'b' : 'f');
    }

    private static void Tap()
    {
        long now = Environment.TickCount64;
        if (now - s_tapAt < TapGapMs)
            return;
        s_tapAt = now;
        Haptic.Moment(TapMoment.Step);
    }

    public static void Stop()
    {
        if (!On)
            return;
        On = false;
        switch (s_what)
        {
            case Settings.PlaybackSlide:
                var (state, at, from, length) = Media.Now;
                if (state == Media.State.Found)
                    Gestures.Log($"{s_name}: playback {at - from:+0;-0;0} s, to {at:0} of {length:0} s");
                break;
            case Settings.BrightnessSlide:
                Brightness.End();
                var (found, now, before) = Brightness.Now;
                if (found == Media.State.Found)
                    Gestures.Log($"{s_name}: brightness {before:0} to {now:0} %");
                break;
            case Settings.UndoRedo:
                Gestures.Log($"{s_name}: {(s_undo.Length == 0 ? "undo not in a terminal" : $"undo / redo {s_steps:+0;-0;0}")}");
                break;
            default:
                var (heard, loud, quiet) = Volume.Now;
                if (heard == Media.State.Found)
                    Gestures.Log($"{s_name}: volume {quiet:0} to {loud:0} %");
                break;
        }
    }

    private static void Keep()
    {
        s_beforeCount = 0;
        for (int i = 0; i < TouchReader.ContactCount; i++)
            if (!TouchReader.Contacts[i].Palm)
                s_before[s_beforeCount++] = TouchReader.Contacts[i];
    }
}
