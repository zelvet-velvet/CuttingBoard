using Microsoft.Win32;

namespace AmtPtpControlPanel.WinUI3
{
    public sealed class TrackpadSettings
    {
        // These defaults are only used when a value is missing from the registry, so they
        // must match the fallbacks in the drivers (PtpFilterReadSettings in
        // AmtPtpHidFilter/Driver.c and AmtPtpServiceTouchInputInterruptType5 in
        // AmtPtpDeviceUsbUm/InputInterrupt.c). Otherwise the UI shows settings that the
        // trackpad is not actually using.
        public int ButtonDisabled;
        public int FeedbackClick = 0x08081E;
        public int FeedbackRelease = 0x020218;
        public int StopPressure = -1;
        public int StopSize = -1;
        public int IgnoreButtonFinger;
        public int IgnoreNearFingers = 1;
        public int PalmRejection = 0;
        public int InvertMovement = 0;
        public int AllowNonAdminAccess = 0;
    }

    /// <summary>
    /// Reads the drivers' settings (HKLM, any user may read them). Writing them is the admin helper's
    /// (CuttingBoard.Helper), started by DriverSettings.Apply.
    /// </summary>
    public static class SettingsService
    {
        private const string UmdfParametersPath =
            @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\WUDF\Services\AmtPtpDeviceUsbUm\Parameters";

        private const string FilterParametersPath =
            @"SYSTEM\CurrentControlSet\Services\AmtPtpHidFilter\Parameters";

        public static TrackpadSettings Load()
        {
            TrackpadSettings s = new TrackpadSettings();

            try
            {
                // The USB driver's key is read first, as before. Installing or updating the
                // driver package recreates that key empty while the Bluetooth filter's key
                // survives, so a value missing from it is taken from the Bluetooth key.
                using (RegistryKey? usb = Registry.LocalMachine.OpenSubKey(UmdfParametersPath))
                using (RegistryKey? bt = Registry.LocalMachine.OpenSubKey(FilterParametersPath))
                {
                    int Get(string name, int fallback) => GetInt32(usb, name) ?? GetInt32(bt, name) ?? fallback;

                    s.ButtonDisabled = Get("ButtonDisabled", s.ButtonDisabled);
                    s.FeedbackClick = Get("FeedbackClick", s.FeedbackClick);
                    s.FeedbackRelease = Get("FeedbackRelease", s.FeedbackRelease);
                    s.StopPressure = Get("StopPressure", s.StopPressure);
                    s.StopSize = Get("StopSize", s.StopSize);
                    s.IgnoreButtonFinger = Get("IgnoreButtonFinger", s.IgnoreButtonFinger);
                    s.IgnoreNearFingers = Get("IgnoreNearFingers", s.IgnoreNearFingers);
                    s.PalmRejection = Get("PalmRejection", s.PalmRejection);
                    s.InvertMovement = Get("InvertMovement", s.InvertMovement);
                    s.AllowNonAdminAccess = Get("AllowNonAdminAccess", s.AllowNonAdminAccess);
                }
            }
            catch
            {
                // Fall back to defaults if the driver parameters cannot be read.
            }

            return s;
        }

        private static int? GetInt32(RegistryKey? key, string name)
        {
            try
            {
                if (key?.GetValue(name) is int i)
                    return i;
            }
            catch
            {
            }

            return null;
        }
    }
}
