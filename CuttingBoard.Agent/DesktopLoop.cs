using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32;

namespace CuttingBoard.Agent;

/// <summary>
/// Loop desktops (Phase 5, from the Phase 2 probe, test B5): Windows' 4-finger swipe stops at the last desktop; past it,
/// CuttingBoard goes on to the first (and back from the first to the last). The current desktop is read live from
/// Explorer when the swipe starts (Windows switches on the same swipe, and the registry's copy is written after the
/// slide); when the fingers lift past ~12 % of the width and the swipe started on the last (or first) desktop, it
/// switches with Explorer's internal interface: one slide (Slide, default) or none (Instant). That interface is
/// undocumented and changes between builds, so it is checked against the registry first (count, current, target);
/// any mismatch falls back to Ctrl+Win+Arrow once per desktop in between. Only while Windows' 4-finger left and right
/// both switch desktops (<see cref="WindowsGestures.FourFingerSwitchesDesktops"/>).
///
/// Frames come from the input thread (<see cref="FirmPress"/>); the Explorer calls run on a worker thread of their own,
/// so the mouse hook never waits on another process.
/// </summary>
internal static unsafe partial class DesktopLoop
{
    private const double MinSwipe = 0.12;   // of the trackpad's width
    private const int NextSign = -1;        // Windows: fingers moving left go to the next desktop
    private const string DesktopsKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\VirtualDesktops";
    private const ushort VK_CONTROL = 0x11, VK_LWIN = 0x5B, VK_LEFT = 0x25, VK_RIGHT = 0x27;

    private static readonly BlockingCollection<Action> s_work = new();
    private static Thread? s_worker;

    // input thread
    private static bool s_swiping, s_paused;
    private static bool s_five;   // a fifth finger joined: a five-finger gesture, not Windows' swipe
    private static float s_startX, s_lastX;

    // worker thread: as read when the swipe started
    private static int s_from = -1, s_count;
    private static bool s_windowsSwitches;

    /// <summary>On in the settings (Gestures › Loop desktops); read on the input thread.</summary>
    public static bool On { get; private set; }
    private static bool s_instant;

    /// <summary>Reads the settings (the input thread's Apply); starts the worker the first time it is on.</summary>
    public static void Read()
    {
        On = Settings.GetBool(Settings.LoopDesktops, false);
        s_instant = Settings.LoopDesktopsInstant;
        if (!On)
            s_swiping = false;
        else if (s_worker is null)
        {
            s_worker = new Thread(Work) { IsBackground = true, Name = "CuttingBoard desktops" };
            s_worker.SetApartmentState(ApartmentState.STA);
            s_worker.Start();
        }
    }

    /// <summary>A whole touch frame, on the input thread.</summary>
    public static void OnFrame(Touch t)
    {
        if (!On)
            return;
        int n = TouchReader.ContactCount;
        float x = 0;
        for (int i = 0; i < n; i++)
            x += TouchReader.Contacts[i].X;
        x = n > 0 ? x / n : s_lastX;

        if (t.Fingers >= 5)
            s_five = true;   // until all lift: a five-finger gesture never loops the desktops
        if (t.Fingers < 3 && !s_swiping)
            s_five = false;
        if (!s_swiping && t.Fingers == 4 && !s_five)
        {
            s_swiping = true;
            s_startX = s_lastX = x;
            s_paused = Gestures.Paused;
            if (!s_paused)
                s_work.Add(SwipeStarted);
        }
        else if (s_swiping && t.Fingers >= 4)
            s_lastX = x;
        else if (s_swiping && t.Fingers < 3)
        {
            s_swiping = false;
            bool five = s_five;
            s_five = false;
            if (s_paused || five)
                return;   // the settings app had the trackpad when the swipe started
            double dx = s_lastX - s_startX;
            bool instant = s_instant;
            s_work.Add(() => SwipeEnded(dx, instant));
        }
    }

    private static void Work()
    {
        CoInitializeEx(IntPtr.Zero, COINIT_APARTMENTTHREADED);
        foreach (Action a in s_work.GetConsumingEnumerable())
        {
            try
            {
                a();
            }
            catch (Exception e)
            {
                Log("error: " + e.Message);
            }
        }
    }

    private static void SwipeStarted()
    {
        s_windowsSwitches = WindowsGestures.FourFingerSwitchesDesktops();
        if (!s_windowsSwitches)
        {
            s_from = -1;
            return;
        }
        (List<Guid> ids, int current) = Desktops();
        s_from = current;
        s_count = ids.Count;
    }

    private static void SwipeEnded(double dx, bool instant)
    {
        int from = s_from, count = s_count;
        if (!s_windowsSwitches || from < 0 || count < 2 || Math.Abs(dx) < MinSwipe)
            return;
        int direction = Math.Sign(dx) * NextSign;   // +1: towards the next desktop
        int target = direction > 0 && from == count - 1 ? 0
                   : direction < 0 && from == 0 ? count - 1
                   : -1;
        if (target < 0)
            return;   // not past an end: Windows' own slide
        (List<Guid> ids, int now) = Desktops();
        if (now != from)
            return;   // Windows moved already
        Log($"swipe {dx:+0.00;-0.00} past the end of desktop {from + 1} of {count}: to {target + 1}{(instant ? ", instant" : "")}: {JumpTo(ids, from, target, instant)}");
    }

    /// <summary>Switches straight to <paramref name="target"/>; says which way worked.</summary>
    private static string JumpTo(List<Guid> ids, int from, int target, bool instant)
    {
        string? why = Internal.Verify(ids, target);
        if (why is null)
        {
            int hr = Internal.Switch(ids[target], animate: !instant);
            if (hr == 0 && Arrived(target, 10))
                return instant ? "internal, instant" : "internal, one slide";
            why = $"switch hr=0x{hr:X8}";
        }
        // the fallback: one Ctrl+Win+Arrow per desktop in between
        int now = Desktops().Current;
        if (now < 0)
            now = from;
        int steps = Math.Abs(target - now);
        ushort arrow = target > now ? VK_RIGHT : VK_LEFT;
        for (int i = 0; i < steps; i++)
            Keys.Send(new[] { VK_CONTROL, VK_LWIN, arrow });
        return $"internal not used ({why}); Ctrl+Win+Arrow ×{steps}{(Arrived(target, 15) ? "" : ", did not arrive")}";
    }

    private static bool Arrived(int target, int tries)
    {
        for (int i = 0; i < tries; i++)
        {
            Thread.Sleep(100);
            if (Desktops().Current == target)
                return true;
        }
        return false;
    }

    /// <summary>The desktops in order (registry) and the current one's index (live from Explorer, else the registry; -1 unknown).</summary>
    private static (List<Guid> Ids, int Current) Desktops()
    {
        var ids = new List<Guid>();
        using (RegistryKey? k = Registry.CurrentUser.OpenSubKey(DesktopsKey))
            if (k?.GetValue("VirtualDesktopIDs") is byte[] raw)
                for (int i = 0; i + 16 <= raw.Length; i += 16)
                    ids.Add(new Guid(raw.AsSpan(i, 16)));
        Guid? current = Internal.Current() ?? RegistryCurrent();
        return (ids, current is Guid c ? ids.IndexOf(c) : -1);
    }

    private static Guid? RegistryCurrent()
    {
        using RegistryKey? k = Registry.CurrentUser.OpenSubKey(DesktopsKey);
        return k?.GetValue("CurrentVirtualDesktop") is byte[] b && b.Length == 16 ? new Guid(b) : null;
    }

    private static readonly string LogPath = System.IO.Path.Combine(Settings.Folder, "desktops.log");

    private static void Log(string line)
    {
        try
        {
            var f = new System.IO.FileInfo(LogPath);
            if (f.Exists && f.Length > 100_000)
                f.Delete();
            System.IO.File.AppendAllText(LogPath, $"{DateTime.Now:HH:mm:ss.fff} {line}\r\n");
        }
        catch
        {
        }
    }

    /// <summary>
    /// Explorer's internal virtual desktop interface (IVirtualDesktopManagerInternal, the Windows 11 24H2 ids that
    /// build 26300 still registers), called through its vtable: NativeAOT has no built-in COM. Slots count from 0,
    /// IUnknown's three first. Kept for the agent's life; dropped and fetched again when a call fails (Explorer restarted).
    /// </summary>
    private static class Internal
    {
        private static readonly Guid ClsidImmersiveShell = new("C2F03A33-21F5-47FA-B4BB-156362A2F239");
        private static readonly Guid IidServiceProvider = new("6D5140C1-7436-11CE-8034-00AA006009FA");
        private static readonly Guid SidManagerInternal = new("C5E0CDCA-7B6E-41B2-9FC4-D93975CC467B");
        private static readonly Guid IidManagerInternal = new("53F5CA0B-158F-4124-900C-057158060B27");
        private const int SlotRelease = 2, SlotQueryService = 3;
        private const int SlotGetCount = 3, SlotGetCurrent = 6, SlotSwitch = 9, SlotFind = 14, SlotSwitchAnimated = 22;
        private const int SlotGetId = 4;   // IVirtualDesktop

        private static IntPtr s_manager;

        private static void* Slot(IntPtr p, int i) => (*(void***)p)[i];

        private static void Release(IntPtr p)
        {
            if (p != IntPtr.Zero)
                ((delegate* unmanaged[Stdcall]<IntPtr, uint>)Slot(p, SlotRelease))(p);
        }

        private static IntPtr Manager()
        {
            if (s_manager != IntPtr.Zero)
                return s_manager;
            Guid clsid = ClsidImmersiveShell, iid = IidServiceProvider;
            if (CoCreateInstance(&clsid, IntPtr.Zero, CLSCTX_LOCAL_SERVER, &iid, out IntPtr provider) < 0)
                return IntPtr.Zero;
            Guid sid = SidManagerInternal, mid = IidManagerInternal;
            IntPtr manager;
            int hr = ((delegate* unmanaged[Stdcall]<IntPtr, Guid*, Guid*, IntPtr*, int>)Slot(provider, SlotQueryService))(provider, &sid, &mid, &manager);
            Release(provider);
            return s_manager = hr == 0 ? manager : IntPtr.Zero;
        }

        private static void Drop()
        {
            Release(s_manager);
            s_manager = IntPtr.Zero;
        }

        private static Guid? Id(IntPtr desktop)
        {
            Guid id;
            int hr = ((delegate* unmanaged[Stdcall]<IntPtr, Guid*, int>)Slot(desktop, SlotGetId))(desktop, &id);
            return hr == 0 ? id : null;
        }

        private static IntPtr Find(IntPtr m, Guid id)
        {
            IntPtr d;
            return ((delegate* unmanaged[Stdcall]<IntPtr, Guid*, IntPtr*, int>)Slot(m, SlotFind))(m, &id, &d) == 0 ? d : IntPtr.Zero;
        }

        /// <summary>The current desktop's id, or null when the interface isn't there.</summary>
        public static Guid? Current()
        {
            for (int attempt = 0; attempt < 2; attempt++)
            {
                IntPtr m = Manager();
                if (m == IntPtr.Zero)
                    return null;
                IntPtr d;
                if (((delegate* unmanaged[Stdcall]<IntPtr, IntPtr*, int>)Slot(m, SlotGetCurrent))(m, &d) == 0)
                {
                    Guid? id = Id(d);
                    Release(d);
                    return id;
                }
                Drop();
            }
            return null;
        }

        /// <summary>Null when the interface agrees with the registry (count, current, target), else what doesn't.</summary>
        public static string? Verify(List<Guid> ids, int target)
        {
            IntPtr m = Manager();
            if (m == IntPtr.Zero)
                return "interface not available";
            int count;
            if (((delegate* unmanaged[Stdcall]<IntPtr, int*, int>)Slot(m, SlotGetCount))(m, &count) != 0 || count != ids.Count)
            {
                Drop();
                return $"count {count} vs registry {ids.Count}";
            }
            if (Current() is not Guid cur || !ids.Contains(cur))
                return "current desktop not in the registry's list";
            IntPtr t = Find(m, ids[target]);
            if (t == IntPtr.Zero)
                return "target not found";
            bool same = Id(t) == ids[target];
            Release(t);
            return same ? null : "target id differs";
        }

        /// <summary>Switches to the desktop with this id, with Windows' slide or at once.</summary>
        public static int Switch(Guid id, bool animate)
        {
            IntPtr m = Manager();
            if (m == IntPtr.Zero)
                return -1;
            IntPtr d = Find(m, id);
            if (d == IntPtr.Zero)
                return -1;
            int hr = ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, int>)Slot(m, animate ? SlotSwitchAnimated : SlotSwitch))(m, d);
            Release(d);
            return hr;
        }
    }

    private const uint CLSCTX_LOCAL_SERVER = 0x4, COINIT_APARTMENTTHREADED = 0x2;

    [LibraryImport("ole32.dll")]
    private static partial int CoInitializeEx(IntPtr reserved, uint init);

    [LibraryImport("ole32.dll")]
    private static partial int CoCreateInstance(Guid* clsid, IntPtr outer, uint context, Guid* iid, out IntPtr obj);
}
