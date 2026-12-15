using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace CuttingBoard.Agent;

/// <summary>
/// The volume of the sound output in use (Volume slide), set straight to a value through Windows' audio interface
/// (IAudioEndpointVolume), so it goes by 1 % (the volume keys go by 2, user 2026-12-14). Windows' own volume bar shows for
/// the keys only: the slide shows its pill. Louder also unmutes, as the key does. On a thread of its own: the input thread
/// only says how far.
/// </summary>
internal static unsafe partial class Volume
{
    private static readonly object s_lock = new();
    private static readonly AutoResetEvent s_wake = new(false);
    private static Thread? s_thread;
    private static Media.State s_state;
    private static bool s_begin;
    private static double s_from, s_to, s_moved;   // percent

    public static void Begin()
    {
        lock (s_lock)
            (s_state, s_begin, s_moved) = (Media.State.Looking, true, 0);
        if (s_thread is null)
        {
            s_thread = new Thread(Run) { IsBackground = true, Name = "CuttingBoard volume" };
            s_thread.SetApartmentState(ApartmentState.MTA);
            s_thread.Start();
        }
        s_wake.Set();
    }

    /// <summary>Louder (or quieter) by this many percent.</summary>
    public static void Move(double percent)
    {
        lock (s_lock)
        {
            if (s_state != Media.State.Found)
            {
                s_moved += percent;
                return;
            }
            s_to = Math.Clamp(s_to + percent, 0, 100);
        }
        s_wake.Set();
    }

    public static (Media.State State, double At, double From) Now
    {
        get
        {
            lock (s_lock)
                return (s_state, s_to, s_from);
        }
    }

    private static void Run()
    {
        CoInitializeEx(IntPtr.Zero, 0);   // multithreaded
        IntPtr volume = IntPtr.Zero;
        int sent = -1;
        while (true)
        {
            s_wake.WaitOne();
            bool begin;
            lock (s_lock)
                (begin, s_begin) = (s_begin, false);
            if (begin)
            {
                // looked up each time: headphones may have been plugged in since
                Release(ref volume);
                volume = Output();
                float level = 0;
                bool ok = volume != IntPtr.Zero && ((delegate* unmanaged[Stdcall]<IntPtr, float*, int>)Slot(volume, 9))(volume, &level) >= 0;   // GetMasterVolumeLevelScalar
                lock (s_lock)
                {
                    s_from = level * 100;
                    s_to = Math.Clamp(s_from + s_moved, 0, 100);
                    s_state = ok ? Media.State.Found : Media.State.None;
                }
                sent = (int)Math.Round(level * 100);
                if (!ok)
                    Gestures.Log("volume: no sound output");
            }
            while (true)
            {
                int to;
                lock (s_lock)
                {
                    if (s_begin || s_state != Media.State.Found)
                        break;
                    to = (int)Math.Round(s_to);
                }
                if (to == sent)
                    break;
                if (to > sent)
                    ((delegate* unmanaged[Stdcall]<IntPtr, int, Guid*, int>)Slot(volume, 14))(volume, 0, null);   // SetMute
                ((delegate* unmanaged[Stdcall]<IntPtr, float, Guid*, int>)Slot(volume, 7))(volume, to / 100f, null);   // SetMasterVolumeLevelScalar
                sent = to;
            }
        }
    }

    /// <summary>The volume of the output Windows plays through now; zero for none.</summary>
    private static IntPtr Output()
    {
        Guid cls = new("bcde0395-e52f-467c-8e3d-c4579291692e"), iid = new("a95664d2-9614-4f35-a746-de8db63617e6"), vol = new("5cdf2c82-841e-4546-9722-0cf74078229a");
        IntPtr all = IntPtr.Zero, device = IntPtr.Zero, volume = IntPtr.Zero;
        if (CoCreateInstance(&cls, IntPtr.Zero, 23, &iid, &all) >= 0 && all != IntPtr.Zero
            && ((delegate* unmanaged[Stdcall]<IntPtr, int, int, IntPtr*, int>)Slot(all, 4))(all, 0, 1, &device) >= 0 && device != IntPtr.Zero)   // GetDefaultAudioEndpoint: render, multimedia
            ((delegate* unmanaged[Stdcall]<IntPtr, Guid*, uint, IntPtr, IntPtr*, int>)Slot(device, 3))(device, &vol, 23, IntPtr.Zero, &volume);   // Activate
        Release(ref device);
        Release(ref all);
        return volume;
    }

    private static void* Slot(IntPtr o, int slot) => (*(void***)o)[slot];

    private static void Release(ref IntPtr o)
    {
        if (o != IntPtr.Zero)
            ((delegate* unmanaged[Stdcall]<IntPtr, uint>)Slot(o, 2))(o);
        o = IntPtr.Zero;
    }

    [LibraryImport("ole32.dll")]
    private static partial int CoInitializeEx(IntPtr reserved, uint kind);

    [LibraryImport("ole32.dll")]
    private static partial int CoCreateInstance(Guid* cls, IntPtr outer, uint context, Guid* iid, IntPtr* o);
}
