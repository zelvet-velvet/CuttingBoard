using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;

namespace CuttingBoard.Probe;

/// <summary>
/// The desktop loop: read the virtual desktops from the registry, and jump straight to one of them by moving a
/// window of our own there (the documented IVirtualDesktopManager) and bringing it forward, which makes Windows
/// switch to that desktop in one slide. Windows only lets the app with the last input take the foreground, and
/// touch input read through Raw Input doesn't count, so the window is brought forward with the foreground app's
/// input state attached (<see cref="Win32.ForceForeground"/>). The fallback presses Ctrl+Win+Arrow once per desktop
/// in between (one slide each).
/// </summary>
internal sealed class DesktopLoop
{
    /// <summary>Auto: Windows' internal switch with its slide, else the keys.</summary>
    /// DirectOnly (move a window there and bring it forward) is kept for the record: Windows grants the foreground
    /// but no longer switches desktop for it (build 26300), so the window doesn't offer it.
    public enum Method { Auto, InternalSlide, InternalInstant, KeysOnly, DirectOnly }

    private const string Key = @"Software\Microsoft\Windows\CurrentVersion\Explorer\VirtualDesktops";

    [ComImport, Guid("a5cd92ff-29be-454c-8d04-d82879fb3f1b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IVirtualDesktopManager
    {
        [PreserveSig] int IsWindowOnCurrentVirtualDesktop(IntPtr hwnd, out int onCurrent);
        [PreserveSig] int GetWindowDesktopId(IntPtr hwnd, out Guid desktop);
        [PreserveSig] int MoveWindowToDesktop(IntPtr hwnd, ref Guid desktop);
    }

    [ComImport, Guid("aa509086-5ca9-4c25-8f95-589d3c07b48a")]
    private class VirtualDesktopManagerClass { }

    private readonly ProbeLog _log;
    private bool _busy;

    public DesktopLoop(ProbeLog log) => _log = log;

    /// <summary>The desktops in order and the index of the current one (-1 if unknown).</summary>
    public static (List<Guid> Ids, int Current) Read()
    {
        var ids = new List<Guid>();
        using (RegistryKey? k = Registry.CurrentUser.OpenSubKey(Key))
        {
            if (k?.GetValue("VirtualDesktopIDs") is byte[] raw)
                for (int i = 0; i + 16 <= raw.Length; i += 16)
                    ids.Add(new Guid(raw.AsSpan(i, 16)));
        }
        // Live from Explorer when its interface is available: the registry's copy is written late, after the slide,
        // so a quick second swipe would read the desktop it came from.
        Guid? current = InternalDesktops.Current()
                        ?? ReadGuid($@"Software\Microsoft\Windows\CurrentVersion\Explorer\SessionInfo\{System.Diagnostics.Process.GetCurrentProcess().SessionId}\VirtualDesktops")
                        ?? ReadGuid(Key);
        return (ids, current is Guid c ? ids.IndexOf(c) : -1);
    }

    private static Guid? ReadGuid(string key)
    {
        using RegistryKey? k = Registry.CurrentUser.OpenSubKey(key);
        return k?.GetValue("CurrentVirtualDesktop") is byte[] b && b.Length == 16 ? new Guid(b) : null;
    }

    /// <summary>Jumps from desktop <paramref name="from"/> (as read when the swipe started) to <paramref name="target"/>;
    /// returns which way worked and how long it took.</summary>
    public async Task<string> JumpTo(int target, int from, Method method)
    {
        if (_busy)
            return "busy";
        _busy = true;
        long t0 = _log.Ms;
        try
        {
            var (ids, _) = Read();
            if (target < 0 || target >= ids.Count)
                return $"no desktop {target + 1} ({ids.Count} desktops)";

            string result = "FAILED";
            if (method is Method.Auto or Method.InternalSlide or Method.InternalInstant)
            {
                bool animate = method != Method.InternalInstant;
                try
                {
                    string? mismatch = InternalDesktops.Verify(ids, from, target);
                    if (mismatch != null)
                        _log.Event($"desktop jump {from + 1} -> {target + 1}: internal switch NOT used: {mismatch}");
                    else
                    {
                        int hr = InternalDesktops.Switch(ids[target], animate);
                        bool arrived = hr == 0 && await Arrived(target, tries: 10);
                        _log.Event($"desktop jump {from + 1} -> {target + 1}: internal switch{(animate ? " with slide" : "")} hr=0x{hr:X8} {(arrived ? "worked" : "did not switch")}");
                        if (arrived)
                            result = animate ? "internal, one slide" : "internal, instant";
                    }
                }
                catch (Exception e)
                {
                    _log.Event($"desktop jump {from + 1} -> {target + 1}: internal switch unavailable: {e.Message}");
                }
            }
            if (result == "FAILED" && method == Method.DirectOnly)
            {
                using var helper = new Form
                {
                    FormBorderStyle = FormBorderStyle.None,
                    ShowInTaskbar = true,
                    StartPosition = FormStartPosition.Manual,
                    Location = new Point(0, 0),
                    Size = new Size(1, 1),
                    Text = "CuttingBoard desktop jump",
                };
                helper.Show();
                var mgr = (IVirtualDesktopManager)new VirtualDesktopManagerClass();
                Guid id = ids[target];
                int hr = mgr.MoveWindowToDesktop(helper.Handle, ref id);
                bool fg = Win32.ForceForeground(helper.Handle);
                bool arrived = await Arrived(target, tries: 5);
                _log.Event($"desktop jump {from + 1} -> {target + 1}: direct (MoveWindowToDesktop hr=0x{hr:X8}, foreground {(fg ? "granted" : "refused")}) {(arrived ? "worked" : "did not switch")}");
                helper.Hide();
                if (arrived)
                    result = "direct, one slide";
            }
            if (result == "FAILED" && method != Method.DirectOnly) // the backup if the internal interface changed
            {
                int now = Read().Current;
                if (now < 0)
                    now = from;
                int steps = Math.Abs(target - now);
                int arrow = target > now ? Win32.VK_RIGHT : Win32.VK_LEFT;
                for (int i = 0; i < steps; i++)
                    Win32.Keys(Win32.VK_CONTROL, Win32.VK_LWIN, arrow, -arrow, -Win32.VK_LWIN, -Win32.VK_CONTROL);
                result = await Arrived(target, tries: 15) ? $"Ctrl+Win+Arrow ×{steps} ({steps} slides)" : "FAILED";
            }
            result += $", {_log.Ms - t0} ms";
            _log.Event($"desktop jump {from + 1} -> {target + 1} ({method}): {result}");
            return result;
        }
        catch (Exception e)
        {
            _log.Event($"desktop jump error: {e.Message}");
            return "error: " + e.Message;
        }
        finally
        {
            _busy = false;
        }
    }

    private static async Task<bool> Arrived(int target, int tries)
    {
        for (int i = 0; i < tries; i++)
        {
            await Task.Delay(100);
            if (Read().Current == target)
                return true;
        }
        return false;
    }
}
