using System;

namespace CuttingBoard.Agent;

/// <summary>
/// Dark or light popup menus, as the taskbar's own menus are. Win32 menus have no documented dark mode; Windows'
/// own apps (Explorer, Notepad) use two uxtheme exports known only by ordinal, available since Windows 10 1903:
/// 135 SetPreferredAppMode and 136 FlushMenuThemes. If they're missing the menu simply stays light.
/// </summary>
internal static unsafe class MenuTheme
{
    private const int ForceDark = 2, ForceLight = 3;

    private static bool s_loaded;
    private static delegate* unmanaged<int, int> s_setPreferredAppMode;
    private static delegate* unmanaged<void> s_flushMenuThemes;

    /// <summary>Follows the taskbar: call at start and when the theme changes.</summary>
    public static void Apply(bool light)
    {
        if (!s_loaded)
        {
            s_loaded = true;
            if (Environment.OSVersion.Version.Build < 18362)
                return;
            IntPtr ux = Native.LoadLibraryEx("uxtheme.dll", IntPtr.Zero, Native.LOAD_LIBRARY_SEARCH_SYSTEM32);
            if (ux == IntPtr.Zero)
                return;
            s_setPreferredAppMode = (delegate* unmanaged<int, int>)Native.GetProcAddressOrdinal(ux, 135);
            s_flushMenuThemes = (delegate* unmanaged<void>)Native.GetProcAddressOrdinal(ux, 136);
        }
        if (s_setPreferredAppMode == null || s_flushMenuThemes == null)
            return;
        s_setPreferredAppMode(light ? ForceLight : ForceDark);
        s_flushMenuThemes();
    }
}
