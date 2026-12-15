using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace CuttingBoard.Agent;

/// <summary>
/// Moves what is playing (Playback slide), through Windows' media controls, those behind the media keys
/// (GlobalSystemMediaTransportControlsSessionManager): they say where a player is and jump to a time, in the background
/// too, with no key sent to the app in front. Measured 2026-12-14: YouTube and a page's own audio in a Chromium browser
/// jump exactly, the call takes 2-4 ms. A player that doesn't join them, or can't jump (a live stream), can't be moved.
/// Called through COM by slot (the agent has no WinRT projection; ids and order from Windows.Media.winmd), on a thread of
/// its own: the input thread only says how far.
/// </summary>
internal static unsafe partial class Media
{
    public enum State { Looking, Found, None }

    private const int SeekGapMs = 120;      // no more often than this while sliding; the last one always goes out
    private const int StillThereMs = 2000;  // just moved: the player's own time may be old yet, so go on from ours

    private static readonly object s_lock = new();
    private static readonly AutoResetEvent s_wake = new(false);
    private static Thread? s_thread;
    private static State s_state;
    private static bool s_begin;
    private static double s_from, s_to, s_min, s_max, s_moved;   // seconds

    /// <summary>A slide starts: finds what is playing.</summary>
    public static void Begin()
    {
        lock (s_lock)
            (s_state, s_begin, s_moved) = (State.Looking, true, 0);
        if (s_thread is null)
        {
            s_thread = new Thread(Run) { IsBackground = true, Name = "CuttingBoard media" };
            s_thread.SetApartmentState(ApartmentState.MTA);
            s_thread.Start();
        }
        s_wake.Set();
    }

    /// <summary>On (or back) by this many seconds, kept inside what is playing.</summary>
    public static void Move(double seconds)
    {
        lock (s_lock)
        {
            if (s_state != State.Found)
            {
                s_moved += seconds;   // told once it is found
                return;
            }
            s_to = Math.Clamp(s_to + seconds, s_min, s_max);
        }
        s_wake.Set();
    }

    /// <summary>Where it is now: the state, the time moved to, where it began, and the whole length.</summary>
    public static (State State, double At, double From, double Length) Now
    {
        get
        {
            lock (s_lock)
                return (s_state, s_to - s_min, s_from - s_min, s_max - s_min);
        }
    }

    private static void Run()
    {
        RoInitialize(1);   // multithreaded
        IntPtr manager = IntPtr.Zero, session = IntPtr.Zero;
        double sent = double.NaN;
        long sentMs = 0;
        while (true)
        {
            s_wake.WaitOne();
            try
            {
                bool begin;
                lock (s_lock)
                    (begin, s_begin) = (s_begin, false);
                if (begin)
                {
                    Release(ref session);
                    if (manager == IntPtr.Zero)
                        manager = Manager();
                    double at = 0, min = 0, max = 0;
                    session = manager == IntPtr.Zero ? IntPtr.Zero : Best(manager, out at, out min, out max);
                    long since = Environment.TickCount64 - sentMs;
                    if (since < StillThereMs && sent >= min && sent <= max)
                        at = sent + since / 1000.0;
                    lock (s_lock)
                    {
                        if (session == IntPtr.Zero)
                            s_state = State.None;
                        else
                        {
                            (s_min, s_max, s_from) = (min, max, Math.Clamp(at, min, max));
                            s_to = Math.Clamp(s_from + s_moved, min, max);
                            s_state = State.Found;
                        }
                    }
                    sent = double.NaN;
                    if (session == IntPtr.Zero)
                        Gestures.Log("playback: nothing is playing that can be moved");
                }
                while (session != IntPtr.Zero)
                {
                    double to;
                    lock (s_lock)
                    {
                        if (s_begin || s_state != State.Found)
                            break;
                        to = s_to;
                        if (to == sent || (double.IsNaN(sent) && to == s_from))
                            break;
                    }
                    long wait = SeekGapMs - (Environment.TickCount64 - sentMs);
                    if (wait > 0)
                    {
                        Thread.Sleep((int)wait);
                        continue;   // the newest place by then
                    }
                    IntPtr op;
                    if (((delegate* unmanaged[Stdcall]<IntPtr, long, IntPtr*, int>)Slot(session, 24))(session, (long)(to * 1e7), &op) >= 0)   // TryChangePlaybackPositionAsync
                        Release(ref op);
                    (sent, sentMs) = (to, Environment.TickCount64);
                }
            }
            catch (Exception e)
            {
                Gestures.Log("playback: " + e.Message);
            }
        }
    }

    /// <summary>Windows' current player if it can be moved, else one that is playing, else any that can; its time in seconds.</summary>
    private static IntPtr Best(IntPtr manager, out double at, out double min, out double max)
    {
        (at, min, max) = (0, 0, 0);
        IntPtr s;
        if (((delegate* unmanaged[Stdcall]<IntPtr, IntPtr*, int>)Slot(manager, 6))(manager, &s) >= 0 && s != IntPtr.Zero)   // GetCurrentSession
        {
            if (Times(s, out at, out min, out max, out _))
                return s;
            Release(ref s);
        }
        IntPtr all;
        if (((delegate* unmanaged[Stdcall]<IntPtr, IntPtr*, int>)Slot(manager, 7))(manager, &all) < 0 || all == IntPtr.Zero)   // GetSessions
            return IntPtr.Zero;
        IntPtr best = IntPtr.Zero;
        uint n = 0;
        ((delegate* unmanaged[Stdcall]<IntPtr, uint*, int>)Slot(all, 7))(all, &n);   // IVectorView.Size
        for (uint i = 0; i < n; i++)
        {
            if (((delegate* unmanaged[Stdcall]<IntPtr, uint, IntPtr*, int>)Slot(all, 6))(all, i, &s) < 0 || s == IntPtr.Zero)   // GetAt
                continue;
            if (Times(s, out double a, out double lo, out double hi, out bool playing) && (best == IntPtr.Zero || playing))
            {
                Release(ref best);
                (best, at, min, max) = (s, a, lo, hi);
                if (playing)
                    break;
            }
            else
                Release(ref s);
        }
        Release(ref all);
        return best;
    }

    /// <summary>Where a player is and how far it can be moved; false when it can't be.</summary>
    private static bool Times(IntPtr session, out double at, out double min, out double max, out bool playing)
    {
        (at, min, max, playing) = (0, 0, 0, false);
        IntPtr info = IntPtr.Zero, controls = IntPtr.Zero, t = IntPtr.Zero;
        try
        {
            byte can = 0;
            int status = 0;
            if (Get(session, 9, &info) < 0 || info == IntPtr.Zero || Get(info, 6, &controls) < 0 || controls == IntPtr.Zero)   // GetPlaybackInfo, Controls
                return false;
            ((delegate* unmanaged[Stdcall]<IntPtr, byte*, int>)Slot(controls, 20))(controls, &can);   // IsPlaybackPositionEnabled
            ((delegate* unmanaged[Stdcall]<IntPtr, int*, int>)Slot(info, 7))(info, &status);          // PlaybackStatus: 4 playing
            playing = status == 4;
            if (can == 0 || Get(session, 8, &t) < 0 || t == IntPtr.Zero)   // GetTimelineProperties
                return false;
            long end = Time(t, 7), lo = Time(t, 8), hi = Time(t, 9), pos = Time(t, 10), when = Time(t, 11);
            if (hi <= lo)
                (lo, hi) = (Time(t, 6), end);
            if (hi - lo < 10_000_000)
                return false;   // no length: a live stream
            (min, max, at) = (lo / 1e7, hi / 1e7, pos / 1e7);
            if (playing && when > 0)
                at += Math.Clamp((DateTime.UtcNow.ToFileTimeUtc() - when) / 1e7, 0, max - min);   // it has played on since it said so
            at = Math.Clamp(at, min, max);
            return true;
        }
        finally
        {
            Release(ref info);
            Release(ref controls);
            Release(ref t);
        }
    }

    private static int Get(IntPtr o, int slot, IntPtr* value) => ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr*, int>)Slot(o, slot))(o, value);

    private static long Time(IntPtr o, int slot)
    {
        long v = 0;
        ((delegate* unmanaged[Stdcall]<IntPtr, long*, int>)Slot(o, slot))(o, &v);
        return v;
    }

    private static void* Slot(IntPtr o, int slot) => (*(void***)o)[slot];

    private static void Release(ref IntPtr o)
    {
        if (o != IntPtr.Zero)
            ((delegate* unmanaged[Stdcall]<IntPtr, uint>)Slot(o, 2))(o);
        o = IntPtr.Zero;
    }

    private static IntPtr Manager()
    {
        const string name = "Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager";
        if (WindowsCreateString(name, name.Length, out IntPtr h) < 0)
            return IntPtr.Zero;
        IntPtr statics = IntPtr.Zero, op = IntPtr.Zero, async = IntPtr.Zero, manager = IntPtr.Zero;
        try
        {
            Guid iid = new("2050c4ee-11a0-57de-aed7-c97c70338245"), info = new("00000036-0000-0000-c000-000000000046");
            if (RoGetActivationFactory(h, &iid, out statics) < 0 || Get(statics, 6, &op) < 0 || op == IntPtr.Zero)   // RequestAsync
                return IntPtr.Zero;
            if (((delegate* unmanaged[Stdcall]<IntPtr, Guid*, IntPtr*, int>)Slot(op, 0))(op, &info, &async) < 0)   // IAsyncInfo
                return IntPtr.Zero;
            for (int i = 0; i < 200; i++)
            {
                int status = 0;   // started, completed, cancelled, error
                ((delegate* unmanaged[Stdcall]<IntPtr, int*, int>)Slot(async, 7))(async, &status);
                if (status != 0)
                    break;
                Thread.Sleep(5);
            }
            return Get(op, 8, &manager) >= 0 ? manager : IntPtr.Zero;   // GetResults
        }
        finally
        {
            Release(ref async);
            Release(ref op);
            Release(ref statics);
            WindowsDeleteString(h);
        }
    }

    [LibraryImport("combase.dll")]
    private static partial int RoInitialize(int type);

    [LibraryImport("combase.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int WindowsCreateString(string s, int length, out IntPtr h);

    [LibraryImport("combase.dll")]
    private static partial int WindowsDeleteString(IntPtr h);

    [LibraryImport("combase.dll")]
    private static partial int RoGetActivationFactory(IntPtr id, Guid* iid, out IntPtr factory);
}
