using System;
using System.Runtime.InteropServices;

namespace CuttingBoard.Probe;

/// <summary>
/// Explorer's internal virtual desktop interface, the one virtual-desktop tools use: it can switch straight to
/// any desktop with Windows' own single slide. Undocumented: its layout changes between Windows builds, and each
/// change gets a new interface id. These are the Windows 11 24H2 ids, which build 26300 (26H2) still registers.
///
/// Before switching, <see cref="Verify"/> reads the desktop count, the current desktop and the target through the
/// interface and compares them with the registry; any mismatch means a different layout, and nothing is switched.
/// Unused methods are placeholders that only keep the method order.
/// </summary>
internal static class InternalDesktops
{
    private static readonly Guid ClsidImmersiveShell = new("C2F03A33-21F5-47FA-B4BB-156362A2F239");
    private static readonly Guid SidVirtualDesktopManagerInternal = new("C5E0CDCA-7B6E-41B2-9FC4-D93975CC467B");

    [ComImport, Guid("6D5140C1-7436-11CE-8034-00AA006009FA"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IServiceProvider
    {
        [PreserveSig]
        int QueryService(ref Guid service, ref Guid riid, [MarshalAs(UnmanagedType.IUnknown)] out object? obj);
    }

    [ComImport, Guid("3F07F4BE-B107-441A-AF0F-39D82529072C"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IVirtualDesktop
    {
        [PreserveSig] int IsViewVisible(IntPtr view, out int visible);
        [PreserveSig] int GetId(out Guid id);
    }

    [ComImport, Guid("53F5CA0B-158F-4124-900C-057158060B27"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IVirtualDesktopManagerInternal
    {
        [PreserveSig] int GetCount(out int count);                                      // 0
        [PreserveSig] int MoveViewToDesktop(IntPtr view, IntPtr desktop);               // 1
        [PreserveSig] int CanViewMoveDesktops(IntPtr view, out int can);                // 2
        [PreserveSig] int GetCurrentDesktop(out IVirtualDesktop desktop);               // 3
        [PreserveSig] int GetDesktops(out IntPtr array);                                // 4
        [PreserveSig] int GetAdjacentDesktop(IntPtr from, int direction, out IntPtr d); // 5
        [PreserveSig] int SwitchDesktop(IVirtualDesktop desktop);                       // 6
        [PreserveSig] int SwitchDesktopAndMoveForegroundView(IntPtr desktop);           // 7
        [PreserveSig] int CreateDesktop(out IntPtr desktop);                            // 8
        [PreserveSig] int MoveDesktop(IntPtr desktop, int index);                       // 9
        [PreserveSig] int RemoveDesktop(IntPtr desktop, IntPtr fallback);               // 10
        [PreserveSig] int FindDesktop(ref Guid id, out IVirtualDesktop desktop);        // 11
        [PreserveSig] int GetDesktopSwitchIncludeExcludeViews(IntPtr d, out IntPtr a, out IntPtr b); // 12
        [PreserveSig] int SetDesktopName(IntPtr desktop, IntPtr name);                  // 13
        [PreserveSig] int SetDesktopWallpaper(IntPtr desktop, IntPtr path);             // 14
        [PreserveSig] int UpdateWallpaperPathForAllDesktops(IntPtr path);               // 15
        [PreserveSig] int CopyDesktopState(IntPtr view0, IntPtr view1);                 // 16
        [PreserveSig] int CreateRemoteDesktop(IntPtr path, out IntPtr desktop);         // 17
        [PreserveSig] int SwitchRemoteDesktop(IntPtr desktop, IntPtr switchType);       // 18
        [PreserveSig] int SwitchDesktopWithAnimation(IVirtualDesktop desktop);          // 19
    }

    private static IVirtualDesktopManagerInternal? s_manager;

    private static IVirtualDesktopManagerInternal Manager()
    {
        if (s_manager != null)
            return s_manager;
        Type shell = Type.GetTypeFromCLSID(ClsidImmersiveShell, throwOnError: true)!;
        var provider = (IServiceProvider)Activator.CreateInstance(shell)!;
        Guid sid = SidVirtualDesktopManagerInternal, iid = typeof(IVirtualDesktopManagerInternal).GUID;
        int hr = provider.QueryService(ref sid, ref iid, out object? obj);
        if (hr != 0 || obj is null)
            throw new InvalidOperationException($"this Windows build has a different desktop interface (QueryService 0x{hr:X8})");
        return s_manager = (IVirtualDesktopManagerInternal)obj;
    }

    /// <summary>The current desktop's id, live from Explorer (the registry's copy is written late, after the slide),
    /// or null if the interface isn't available.</summary>
    public static Guid? Current()
    {
        try
        {
            return Manager().GetCurrentDesktop(out IVirtualDesktop d) == 0 && d.GetId(out Guid id) == 0 ? id : null;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>Checks the interface against the registry; null when it matches, else what didn't.</summary>
    public static string? Verify(System.Collections.Generic.List<Guid> ids, int current, int target)
    {
        IVirtualDesktopManagerInternal m = Manager();
        if (m.GetCount(out int count) != 0 || count != ids.Count)
            return $"count {count} vs registry {ids.Count}";
        if (m.GetCurrentDesktop(out IVirtualDesktop cur) != 0 || cur.GetId(out Guid curId) != 0 || !ids.Contains(curId))
            return "current desktop isn't one of the registry's desktops";
        Guid want = ids[target];
        if (m.FindDesktop(ref want, out IVirtualDesktop t) != 0 || t.GetId(out Guid tid) != 0 || tid != want)
            return "target desktop not found";
        return null;
    }

    /// <summary>Switches to the desktop with this id: with Windows' slide, or at once.</summary>
    public static int Switch(Guid id, bool animate)
    {
        IVirtualDesktopManagerInternal m = Manager();
        int hr = m.FindDesktop(ref id, out IVirtualDesktop d);
        if (hr != 0)
            return hr;
        return animate ? m.SwitchDesktopWithAnimation(d) : m.SwitchDesktop(d);
    }
}
