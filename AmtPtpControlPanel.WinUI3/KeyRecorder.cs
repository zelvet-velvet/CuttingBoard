using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using CuttingBoard.Agent;

namespace AmtPtpControlPanel.WinUI3
{
    /// <summary>
    /// Records a key shortcut with a low-level keyboard hook, so the keys pressed reach nothing else while recording:
    /// not the app, not Windows (Win+E, Ctrl+Shift+Esc, the Start menu), not the agent's own firm press shortcut.
    /// Every key held at once counts, up to KeyNames.Max, in the order pressed; the shortcut ends when all are let go.
    /// Only while CuttingBoard is in front: the first key with another window in front stops it and passes through.
    /// Ctrl+Alt+Del and Win+L stay Windows' own.
    /// </summary>
    internal static unsafe class KeyRecorder
    {
        private const int WH_KEYBOARD_LL = 13;
        private const uint LLKHF_INJECTED = 0x10;

        [StructLayout(LayoutKind.Sequential)]
        private struct KBDLLHOOKSTRUCT
        {
            public uint vkCode, scanCode, flags, time;
            public IntPtr extraInfo;
        }

        [DllImport("user32.dll", SetLastError = true)]
        private static extern IntPtr SetWindowsHookExW(int id, delegate* unmanaged<int, IntPtr, IntPtr, IntPtr> proc, IntPtr module, uint thread);

        [DllImport("user32.dll")]
        private static extern bool UnhookWindowsHookEx(IntPtr hook);

        [DllImport("user32.dll")]
        private static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        private static IntPtr s_hook;
        private static readonly List<ushort> s_keys = new();
        private static readonly HashSet<ushort> s_held = new();
        private static Action<string>? s_shown;
        private static Action<ushort[]>? s_done;

        public static bool Recording => s_hook != IntPtr.Zero;

        /// <summary>CuttingBoard's window is the one in front (recording ends when it isn't).</summary>
        public static bool AppInFront => GetForegroundWindow() == ShellWindow.Hwnd;

        /// <summary>Starts recording: <paramref name="shown"/> gets the keys so far, <paramref name="done"/> the whole shortcut.</summary>
        public static void Start(Action<string> shown, Action<ushort[]> done)
        {
            Stop();
            s_shown = shown;
            s_done = done;
            s_hook = SetWindowsHookExW(WH_KEYBOARD_LL, &Hook, Native.GetModuleHandle(null), 0);
        }

        public static void Stop()
        {
            if (s_hook != IntPtr.Zero)
                UnhookWindowsHookEx(s_hook);
            s_hook = IntPtr.Zero;
            s_keys.Clear();
            s_held.Clear();
            s_shown = null;
            s_done = null;
        }

        [UnmanagedCallersOnly]
        private static IntPtr Hook(int code, IntPtr wParam, IntPtr lParam)
        {
            IntPtr hook = s_hook;
            try
            {
                var k = (KBDLLHOOKSTRUCT*)lParam;
                if (code < 0 || (k->flags & LLKHF_INJECTED) != 0)
                    return CallNextHookEx(hook, code, wParam, lParam);
                if (GetForegroundWindow() != ShellWindow.Hwnd)
                {
                    Stop();
                    return CallNextHookEx(hook, code, wParam, lParam);
                }
                ushort vk = KeyNames.Generic((ushort)k->vkCode);
                uint msg = (uint)wParam;
                if (msg is 0x100 or 0x104) // key down (also with Alt)
                {
                    if (s_held.Add(vk) && s_keys.Count < KeyNames.Max && !s_keys.Contains(vk))
                    {
                        s_keys.Add(vk);
                        s_shown?.Invoke(KeyNames.Join(s_keys));
                    }
                }
                else if (msg is 0x101 or 0x105 && s_held.Remove(vk) && s_held.Count == 0 && s_keys.Count > 0)
                {
                    var keys = s_keys.ToArray();
                    var done = s_done;
                    Stop();
                    done?.Invoke(keys);
                }
                return (IntPtr)1; // swallowed
            }
            catch
            {
                return CallNextHookEx(hook, code, wParam, lParam);
            }
        }
    }
}
