using System.Diagnostics;
using System.Security.AccessControl;
using System.Security.Principal;
using AmtPtpControlPanel.WinUI3;
using Microsoft.Win32;
using static CuttingBoard.Helper.HelperProtocol;

namespace CuttingBoard.Helper
{
    /// <summary>
    /// The admin helper (always run elevated). The drivers' values live under HKLM and only an admin may ask them to
    /// reload (their control device refuses everyone else). <c>--setup SID Name=Value …</c> comes from the settings
    /// app's one admin prompt: writes the values, then installs this exe for later: a copy in an admins-only folder and
    /// a scheduled task, that user's, which runs the copy with the highest rights. <c>--request</c> comes from that
    /// task: the values are in the user's request file, the exit code also goes to the result file. The task runs the
    /// admins-only copy, never the published exe (which may sit in a folder anything of the user's can change).
    /// </summary>
    internal static class Program
    {
        private static readonly string[] Names =
        {
            "ButtonDisabled", "FeedbackClick", "FeedbackRelease", "StopPressure", "StopSize",
            "IgnoreButtonFinger", "IgnoreNearFingers", "PalmRejection", "InvertMovement", "AllowNonAdminAccess",
        };

        private static readonly string[] ServiceKeys =
        {
            @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\WUDF\Services\AmtPtpDeviceUsbUm",
            @"SYSTEM\CurrentControlSet\Services\AmtPtpHidFilter",
        };

        private static int Main(string[] args)
        {
            if (args.Length == 1 && args[0] == RequestArgument)
                return Request();

            if (args.Length >= 2 && args[0] == SetupArgument)
            {
                SecurityIdentifier user;
                try
                {
                    user = new SecurityIdentifier(args[1]);
                }
                catch (ArgumentException)
                {
                    return BadArguments;
                }
                Log("setup (admin prompt)");
                int result = Write(args[2..]);
                if (result == Ok)
                {
                    try
                    {
                        Setup(user);
                    }
                    catch (Exception e)
                    {
                        Log($"  setup failed: {e.Message}");   // the values are in; the next Apply asks again
                    }
                }
                return result;
            }
            return BadArguments;
        }

        /// <summary>From the task: the values in the request file; the answer in the result file.</summary>
        private static int Request()
        {
            int code;
            try
            {
                // the gap between these two is the Task Scheduler's; the steps after it are the drivers'
                Log($"request written {File.GetLastWriteTime(RequestFile):HH:mm:ss.fff}, helper started {Process.GetCurrentProcess().StartTime:HH:mm:ss.fff}");
                code = Write(File.ReadAllLines(RequestFile));
            }
            catch
            {
                code = BadArguments;
            }
            Log($"  answered {code}");
            try
            {
                File.WriteAllText(ResultFile, code.ToString());
            }
            catch
            {
            }
            return code;
        }

        /// <summary>Writes Name=Value pairs (known names, whole numbers) into the installed drivers' keys and reloads them.</summary>
        private static int Write(IEnumerable<string> pairs)
        {
            var values = new Dictionary<string, int>();
            foreach (string a in pairs)
            {
                string[] kv = a.Split('=', 2);
                if (kv.Length != 2 || !Names.Contains(kv[0]) || !int.TryParse(kv[1], out int v))
                    return BadArguments;
                values[kv[0]] = v;
            }
            if (values.Count == 0)
                return BadArguments;

            int written = 0;
            try
            {
                foreach (string service in ServiceKeys)
                {
                    using RegistryKey? key = Registry.LocalMachine.OpenSubKey(service, writable: true);
                    if (key is null)
                        continue;   // that driver isn't installed: don't make its key
                    using RegistryKey parameters = key.CreateSubKey("Parameters", writable: true);
                    foreach (var (name, value) in values)
                        parameters.SetValue(name, value, RegistryValueKind.DWord);
                    written++;
                }
            }
            catch
            {
                return WriteFailed;
            }
            if (written == 0)
                return NoDriver;
            Log($"  wrote {values.Count} values into {written} driver key(s)");
            // the USB driver's pipe only when it's there: connecting to a missing pipe waits its full 250 ms
            var watch = Stopwatch.StartNew();
            if (File.Exists(@"\\.\pipe\AmtPtpControlPanelUsbUmInterface"))
                Log($"  USB reload {(UsbDevice.ReloadSettings() ? "ok" : "failed")} in {watch.ElapsedMilliseconds} ms");
            watch.Restart();
            Log($"  Bluetooth reload {(BtDevice.SendIoctl(BtDevice.IOCTL_RELOAD_SETTINGS) ? "ok" : "failed")} in {watch.ElapsedMilliseconds} ms");
            // who may open the haptic device is set when the device starts, not on reload: restart the trackpad
            if (values.ContainsKey("AllowNonAdminAccess"))
                RestartTrackpads();
            return Ok;
        }

        /// <summary>
        /// Restarts each device the Bluetooth filter serves now (its service's Enum key lists them), so a changed
        /// AllowNonAdminAccess applies at once: the driver sets its devices' access when they start. A second or two;
        /// the pointer pauses meanwhile.
        /// </summary>
        private static void RestartTrackpads()
        {
            try
            {
                using RegistryKey? e = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\AmtPtpHidFilter\Enum");
                if (e?.GetValue("Count") is not int count)
                    return;
                for (int i = 0; i < count; i++)
                {
                    if (e.GetValue(i.ToString()) is not string id || id.Contains('"'))
                        continue;
                    var watch = Stopwatch.StartNew();
                    using Process? p = Process.Start(new ProcessStartInfo("pnputil.exe", $"/restart-device \"{id}\"") { CreateNoWindow = true, UseShellExecute = false });
                    bool done = p?.WaitForExit(15000) ?? false;
                    Log($"  restarted {id}: {(done ? $"exit {p!.ExitCode}" : "no answer")} in {watch.ElapsedMilliseconds} ms");
                }
            }
            catch (Exception ex)
            {
                Log($"  restart failed: {ex.Message}");
            }
        }

        /// <summary>
        /// The copy in an admins-only folder (Administrators and SYSTEM may change it, users only run it), the task for
        /// this user that runs it with the highest rights, and the earlier per-user registry grant taken off again.
        /// </summary>
        private static void Setup(SecurityIdentifier user)
        {
            Directory.CreateDirectory(InstalledDir);
            var acl = new DirectorySecurity();
            acl.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
            var inherit = InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit;
            acl.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null), FileSystemRights.FullControl, inherit, PropagationFlags.None, AccessControlType.Allow));
            acl.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null), FileSystemRights.FullControl, inherit, PropagationFlags.None, AccessControlType.Allow));
            acl.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid, null), FileSystemRights.ReadAndExecute, inherit, PropagationFlags.None, AccessControlType.Allow));
            new DirectoryInfo(InstalledDir).SetAccessControl(acl);
            File.Copy(Environment.ProcessPath!, InstalledExe, overwrite: true);   // keeps the time: the app compares it

            string xml = $"""
                <?xml version="1.0" encoding="UTF-16"?>
                <Task version="1.2" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
                  <RegistrationInfo><Description>CuttingBoard: applies the trackpad driver settings the app asks for (no prompt each time).</Description></RegistrationInfo>
                  <Principals><Principal id="Author"><UserId>{user.Value}</UserId><LogonType>InteractiveToken</LogonType><RunLevel>HighestAvailable</RunLevel></Principal></Principals>
                  <Settings>
                    <MultipleInstancesPolicy>Queue</MultipleInstancesPolicy>
                    <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
                    <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
                    <AllowStartOnDemand>true</AllowStartOnDemand>
                    <ExecutionTimeLimit>PT1M</ExecutionTimeLimit>
                  </Settings>
                  <Actions Context="Author"><Exec><Command>{System.Security.SecurityElement.Escape(InstalledExe)}</Command><Arguments>{RequestArgument}</Arguments></Exec></Actions>
                </Task>
                """;
            string xmlFile = Path.Combine(Path.GetTempPath(), "CuttingBoard-task.xml");
            File.WriteAllText(xmlFile, xml, System.Text.Encoding.Unicode);
            using (Process? p = Process.Start(new ProcessStartInfo("schtasks.exe", $"/create /tn \"{TaskName}\" /xml \"{xmlFile}\" /f") { CreateNoWindow = true, UseShellExecute = false }))
                p?.WaitForExit();
            File.Delete(xmlFile);

            // an earlier build let this user write the keys directly; that didn't reload the drivers, so take it off
            foreach (string service in ServiceKeys)
            {
                using RegistryKey? key = Registry.LocalMachine.OpenSubKey(service + @"\Parameters", RegistryKeyPermissionCheck.ReadWriteSubTree, RegistryRights.FullControl);
                if (key is null)
                    continue;
                RegistrySecurity rs = key.GetAccessControl();
                rs.PurgeAccessRules(user);
                key.SetAccessControl(rs);
            }
            Log("  installed the copy and the task");
        }

        /// <summary>One timed line in helper.log (kept short: cut to its last 200 lines when it passes 400).</summary>
        private static void Log(string line)
        {
            try
            {
                Directory.CreateDirectory(RequestDir);
                File.AppendAllText(LogFile, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} {line}{Environment.NewLine}");
                string[] all = File.ReadAllLines(LogFile);
                if (all.Length > 400)
                    File.WriteAllLines(LogFile, all[^200..]);
            }
            catch
            {
            }
        }
    }
}
