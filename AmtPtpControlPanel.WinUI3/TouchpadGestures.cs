using System.Runtime.InteropServices;

namespace AmtPtpControlPanel.WinUI3
{
    /// <summary>
    /// Claims Windows' own 3-, 4- and 5-finger touchpad gestures (swipes and taps: Task View, switching apps and desktops)
    /// for this app while it is in front (the Overview, so they can be watched), through Windows 11's <c>Windows.UI.Input.TouchpadGesturesController</c>
    /// (documented, marked Experimental). While claimed, Windows doesn't act on them; the touches still arrive through
    /// Raw Input. Windows itself stops it when the app leaves the foreground. Tested on build 26300 (2026-12-12).
    /// Called through COM rather than the C# projection: the app builds against the 19041 SDK, which doesn't have the
    /// class. Interface ids and method order from Windows.UI.winmd; the vtable starts after IInspectable's six slots.
    /// </summary>
    internal static class TouchpadGestures
    {
        private const string ClassId = "Windows.UI.Input.TouchpadGesturesController";
        private static readonly Guid IidStatics = new("207ef171-1a73-51cd-a694-8840e09dbafa");
        private const uint AllGestures = 63;   // TouchpadGlobalGestureKinds: 3/4/5-finger manipulations and actions

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int GetBool(IntPtr self, out byte value);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int GetObject(IntPtr self, out IntPtr value);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int PutBool(IntPtr self, byte value);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int PutUInt(IntPtr self, uint value);

        [DllImport("combase.dll", CharSet = CharSet.Unicode)]
        private static extern int WindowsCreateString(string source, int length, out IntPtr hstring);

        [DllImport("combase.dll")]
        private static extern int WindowsDeleteString(IntPtr hstring);

        [DllImport("combase.dll")]
        private static extern int RoGetActivationFactory(IntPtr classId, ref Guid iid, out IntPtr factory);

        private static IntPtr s_controller;   // ITouchpadGesturesController, kept for the app's life
        private static bool s_failed;

        /// <summary>Claims (true) or gives back (false) the gestures. False when Windows doesn't offer it (before Windows 11's API).</summary>
        public static bool Claim(bool on)
        {
            Pages.SettingsPage.TellAgentPaused(on ? ShellWindow.Hwnd : IntPtr.Zero);   // CuttingBoard's own gestures and Loop desktops too
            IntPtr c = Controller();
            if (c == IntPtr.Zero)
                return false;
            if (on && Slot<PutUInt>(c, 9)(c, AllGestures) < 0)   // put_SupportedGestures
                return false;
            return Slot<PutBool>(c, 7)(c, on ? (byte)1 : (byte)0) >= 0;   // put_Enabled
        }

        private static IntPtr Controller()
        {
            if (s_controller != IntPtr.Zero || s_failed)
                return s_controller;
            s_failed = true;
            if (WindowsCreateString(ClassId, ClassId.Length, out IntPtr name) < 0)
                return IntPtr.Zero;
            try
            {
                Guid iid = IidStatics;
                if (RoGetActivationFactory(name, ref iid, out IntPtr statics) < 0 || statics == IntPtr.Zero)
                    return IntPtr.Zero;
                try
                {
                    if (Slot<GetBool>(statics, 6)(statics, out byte supported) < 0 || supported == 0)   // IsSupported
                        return IntPtr.Zero;
                    if (Slot<GetObject>(statics, 7)(statics, out IntPtr controller) < 0)                // CreateForProcess
                        return IntPtr.Zero;
                    s_controller = controller;
                    s_failed = false;
                    return controller;
                }
                finally
                {
                    Marshal.Release(statics);
                }
            }
            finally
            {
                WindowsDeleteString(name);
            }
        }

        private static T Slot<T>(IntPtr obj, int index) where T : Delegate
        {
            IntPtr vtable = Marshal.ReadIntPtr(obj);
            return Marshal.GetDelegateForFunctionPointer<T>(Marshal.ReadIntPtr(vtable, index * IntPtr.Size));
        }
    }
}
