using System;

namespace CuttingBoard.Agent;

/// <summary>
/// The Volume slide at work: while the fingers of its gesture stay down, the volume follows them along the gesture's axis
/// (up or right: louder), in Windows' own 2 % steps, sent as the volume keys, so Windows shows its volume bar. It counts
/// each finger's own movement, so one that lifts or lands on the way makes no jump. Input thread only.
/// </summary>
internal static class Slide
{
    private const int StepsPerTap = 5;       // 10 %
    private const int TapGapMs = 40;         // a fast slide: no closer than this, they would blur into a buzz
    private const ushort VkVolumeDown = 0xAE, VkVolumeUp = 0xAF;
    private static readonly PatternTap[] s_tick = { new(0, 14, 2, 2) };

    private static readonly Contact[] s_before = new Contact[TouchReader.MaxContacts];
    private static int s_beforeCount, s_fingers;
    private static bool s_upright, s_taps;
    private static float s_stepMm, s_along;  // movement not yet made into a step
    private static int s_toTap, s_steps;
    private static long s_tapAt;
    private static string s_name = "";

    /// <summary>A slide is going on: the touches are its alone.</summary>
    public static bool On { get; private set; }

    public static void Start(Gesture g)
    {
        SlideTarget t = SlideTarget.Parse(g.Shortcut);
        (s_upright, s_taps, s_stepMm, s_fingers, s_name) = (g.SlidesUpright, t.Taps, t.StepMm, g.Fingers, g.Name);
        (s_along, s_toTap, s_steps, s_tapAt) = (0, 0, 0, 0);
        On = true;
        Keep();
    }

    /// <summary>A whole frame with fingers on the trackpad.</summary>
    public static void Frame()
    {
        float sum = 0;
        int n = 0;
        for (int i = 0; i < TouchReader.ContactCount; i++)
            if (TouchReader.Contacts[i] is { Palm: false } c)
                for (int j = 0; j < s_beforeCount; j++)
                    if (s_before[j].Id == c.Id)
                    {
                        sum += s_upright ? (s_before[j].Y - c.Y) * GestureTake.PadH : (c.X - s_before[j].X) * GestureTake.PadW;
                        n++;
                        break;
                    }
        Keep();
        // they never lift together: the last one or two leaving don't count
        if (n == 0 || n < Math.Min(s_fingers, 3))
            return;
        s_along += sum / n;
        int steps = (int)(s_along / s_stepMm);
        if (steps == 0)
            return;
        s_along -= steps * s_stepMm;
        s_steps += steps;
        var key = new[] { steps > 0 ? VkVolumeUp : VkVolumeDown };
        for (int i = Math.Abs(steps); i > 0; i--)
            Keys.Send(key);
        s_toTap += steps;
        if (Math.Abs(s_toTap) < StepsPerTap)
            return;
        s_toTap %= StepsPerTap;
        long now = Environment.TickCount64;
        if (s_taps && now - s_tapAt >= TapGapMs)
        {
            s_tapAt = now;
            Haptic.Pulse(s_tick);
        }
    }

    public static void Stop()
    {
        if (!On)
            return;
        On = false;
        Gestures.Log($"{s_name}: slid {s_steps * 2:+0;-0;0} %");
    }

    private static void Keep()
    {
        s_beforeCount = 0;
        for (int i = 0; i < TouchReader.ContactCount; i++)
            if (!TouchReader.Contacts[i].Palm)
                s_before[s_beforeCount++] = TouchReader.Contacts[i];
    }
}
