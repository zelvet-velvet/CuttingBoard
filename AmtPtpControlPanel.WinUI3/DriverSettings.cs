using System.Diagnostics;
using System.Security.Principal;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using CuttingBoard.Helper;

namespace AmtPtpControlPanel.WinUI3
{
    /// <summary>One click event's feel (dos1, LinuxMagicForce): strength 0-255, sharpness 0-32, depth 0-64.</summary>
    public readonly record struct Feel(int Strength, int Sharpness, int Depth)
    {
        public const int MaxSharpness = 0x20, MaxDepth = 0x40;   // above: "experimental hardware-stress settings"

        /// <summary>The driver's 24-bit value: strength, sharpness, depth from the low byte up (each kept in its safe range).</summary>
        public int Value => Math.Clamp(Strength, 0, 255) | Math.Clamp(Sharpness, 0, MaxSharpness) << 8 | Math.Clamp(Depth, 0, MaxDepth) << 16;

        public static Feel Of(int value) => new(value & 0xFF, Math.Min((value >> 8) & 0xFF, MaxSharpness), Math.Min((value >> 16) & 0xFF, MaxDepth));

        public Feel Silent => this with { Sharpness = 0, Depth = 0 };
    }

    /// <summary>
    /// The driver settings as the Click and Pointer pages show them (Vellum Click, Pointer), turned into the drivers'
    /// registry values and back. The click is a press feel and a release feel; Light / Medium / Firm are macOS's
    /// values for both, silent zeroes their sharpness and depth. They set how the click feels, not the force to click
    /// (the trackpad's firmware clicks on its own).
    /// </summary>
    public sealed record DriverChoices
    {
        public Feel Press = Presets[1].Press;
        public Feel Release = Presets[1].Release;
        public bool ReleaseFollows = true;
        public int Feedback;                // 0 Normal, 1 Strong (the safe maximum), 2 Off (the button off too)
        public int LiftMode;                // 0 Off, 1 by pressure, 2 by size
        public int LiftValue = 7;
        public bool Palm;
        public bool Hover = true;
        public bool ClickFinger;
        public bool Invert;

        /// <summary>macOS's Light, Medium, Firm (dos1): press and release.</summary>
        public static readonly (Feel Press, Feel Release)[] Presets =
        {
            (new(0x15, 4, 4), new(0x10, 0, 0)), (new(0x17, 6, 6), new(0x14, 0, 0)), (new(0x1E, 8, 8), new(0x18, 2, 2)),
        };

        /// <summary>
        /// Strong: the strongest click within the safe ranges (LinuxMagicForce: sharpness at most 0x20, depth at most
        /// 0x40); the upstream panel's 0xFFFFFF went past both.
        /// </summary>
        public const int Strongest = 0x4020FF;

        /// <summary>
        /// The release a press brings when the release follows it: a preset's own release; else a little weaker (80 %)
        /// with 6 less sharpness and depth, which is how macOS's three releases sit under their presses.
        /// </summary>
        public static Feel Follow(Feel press)
        {
            foreach (var (p, r) in Presets)
            {
                if (press == p)
                    return r;
                if (press == p.Silent)
                    return r.Silent;
            }
            return new((int)Math.Round(press.Strength * 0.8), Math.Max(0, press.Sharpness - 6), Math.Max(0, press.Depth - 6));
        }

        /// <summary>0-2: the preset the feel matches (silent or not), 3: Custom.</summary>
        public int Preset
        {
            get
            {
                for (int i = 0; i < Presets.Length; i++)
                    if (Press.Strength == Presets[i].Press.Strength && (Press == Presets[i].Press || Press == Presets[i].Press.Silent)
                        && (Release == Presets[i].Release || Release == Presets[i].Release.Silent))
                        return i;
                return 3;
            }
        }

        public bool Silent => Press.Sharpness == 0 && Press.Depth == 0 && Release.Sharpness == 0 && Release.Depth == 0;

        public DriverChoices WithPreset(int i) => this with
        {
            Press = Silent ? Presets[i].Press.Silent : Presets[i].Press,
            Release = Silent ? Presets[i].Release.Silent : Presets[i].Release,
            ReleaseFollows = true,
        };

        public DriverChoices WithSilent(bool on)
        {
            // a custom feel is its snap and thump, which silent drops: it becomes silent Light (user 2026-12-11)
            if (on)
                return Preset == 3
                    ? this with { Press = Presets[0].Press.Silent, Release = Presets[0].Release.Silent, ReleaseFollows = true }
                    : this with { Press = Press.Silent, Release = Release.Silent };
            // back from silent: a preset gets its own sharpness and depth back, a custom feel Medium's
            int i = Preset;
            Feel p = i < 3 ? Presets[i].Press : Press with { Sharpness = 6, Depth = 6 };
            return this with { Press = p, Release = ReleaseFollows ? Follow(p) : (i < 3 ? Presets[i].Release : Release) };
        }

        public DriverChoices WithPress(Feel f) => this with { Press = f, Release = ReleaseFollows ? Follow(f) : Release };

        public static DriverChoices From(TrackpadSettings s)
        {
            var c = new DriverChoices();
            if (s.ButtonDisabled != 0)
                c.Feedback = 2;
            else if (s.FeedbackClick is Strongest or 0xFFFFFF)
                c.Feedback = 1;
            else
            {
                c.Press = Feel.Of(s.FeedbackClick);
                c.Release = Feel.Of(s.FeedbackRelease);
                c.ReleaseFollows = c.Release == Follow(c.Press);
            }
            if (s.StopPressure >= 0)
                (c.LiftMode, c.LiftValue) = (1, s.StopPressure);
            else if (s.StopSize >= 0)
                (c.LiftMode, c.LiftValue) = (2, s.StopSize);
            c.Palm = s.PalmRejection != 0;
            c.Hover = s.IgnoreNearFingers != 0;
            c.ClickFinger = s.IgnoreButtonFinger != 0;
            c.Invert = s.InvertMovement != 0;
            return c;
        }

        /// <summary>The registry values for these choices (AllowNonAdminAccess is not one of them).</summary>
        public Dictionary<string, int> Values()
        {
            int click = Press.Value, release = Release.Value;
            if (Feedback == 1)
                (click, release) = (Strongest, Strongest);
            if (Feedback == 2)
                (click, release) = (0, 0);
            return new()
            {
                ["ButtonDisabled"] = Feedback == 2 ? 1 : 0,
                ["FeedbackClick"] = click,
                ["FeedbackRelease"] = release,
                ["StopPressure"] = LiftMode == 1 ? LiftValue : -1,
                ["StopSize"] = LiftMode == 2 ? LiftValue : -1,
                ["IgnoreButtonFinger"] = ClickFinger ? 1 : 0,
                ["IgnoreNearFingers"] = Hover ? 1 : 0,
                ["PalmRejection"] = Palm ? 1 : 0,
                ["InvertMovement"] = Invert ? 1 : 0,
            };
        }

        /// <summary>The press and release a Test click plays (nothing with the feedback off).</summary>
        public (int Press, int Release) TestClick => Feedback switch
        {
            2 => (0, 0),
            1 => (Strongest, Strongest),
            _ => (Press.Value, Release.Value),
        };

        /// <summary>How many of the settings a person sees differ (the click's feel counts once per press and release).</summary>
        public int Differences(DriverChoices o)
        {
            int n = 0;
            if (Feedback != o.Feedback) n++;
            if (Feedback == 0 && o.Feedback == 0)
            {
                if (Press != o.Press) n++;
                if (Release != o.Release) n++;
            }
            if (LiftMode != o.LiftMode) n++;
            else if (LiftMode != 0 && LiftValue != o.LiftValue) n++;
            if (Palm != o.Palm) n++;
            if (Hover != o.Hover) n++;
            if (ClickFinger != o.ClickFinger) n++;
            if (Invert != o.Invert) n++;
            return n;
        }
    }

    /// <summary>
    /// The driver settings the app shows: what the drivers use (Saved, read from the registry: no admin needed) and what
    /// the pages have changed (Pending). Apply writes the changes through the admin helper (one admin prompt the first
    /// time, then its task); Reset throws the unsaved changes away. Shared by the Click and Pointer pages, so a change
    /// on one still shows as unsaved on the other.
    /// </summary>
    public static class DriverSettings
    {
        public static DriverChoices Saved { get; private set; } = DriverChoices.From(SettingsService.Load());
        public static DriverChoices Pending { get; private set; } = Saved;

        /// <summary>Raised when Pending or Saved changes (the Apply bar recounts).</summary>
        public static event Action? Changed;

        /// <summary>Raised when Pending was put back to Saved (Reset): pages show it again.</summary>
        public static event Action? Reverted;

        public static int Unsaved => Pending.Differences(Saved);

        public static bool AccessAllowed => SettingsService.Load().AllowNonAdminAccess != 0;

        public static void Change(Func<DriverChoices, DriverChoices> edit)
        {
            Pending = edit(Pending);
            Changed?.Invoke();
        }

        /// <summary>Throws the unsaved changes away: back to what the drivers use.</summary>
        public static void Reset()
        {
            Pending = Saved;
            Reverted?.Invoke();
            Changed?.Invoke();
        }

        /// <summary>Writes Pending through the helper. Returns null when done, else why not (in words).</summary>
        public static async Task<string?> Apply()
        {
            // through the helper's task (no prompt) once it's set up; the first time, one admin prompt sets it up
            string? error = await AdminHelper.Apply(Pending.Values());
            if (error is null)
            {
                Saved = DriverChoices.From(SettingsService.Load()) with { ReleaseFollows = Pending.ReleaseFollows };
                Pending = Saved;
                Changed?.Invoke();
                Pages.SettingsPage.TellAgent();   // the number pad's key taps follow silent clicking
            }
            return error;
        }

        /// <summary>
        /// Silent clicking at once (the Typing panel keeps every change as it's made): only that, on top of what the
        /// drivers use; other changes waiting for Apply on the Click and Pointer pages stay waiting.
        /// </summary>
        public static async Task<string?> ApplySilent(bool on)
        {
            DriverChoices next = Saved.WithSilent(on);
            string? error = await AdminHelper.Apply(next.Values());
            if (error is null)
            {
                bool waiting = Unsaved > 0;
                Saved = DriverChoices.From(SettingsService.Load()) with { ReleaseFollows = next.ReleaseFollows };
                Pending = waiting ? Pending.WithSilent(on) : Saved;
                Reverted?.Invoke();   // a page behind shows it again
                Changed?.Invoke();
                Pages.SettingsPage.TellAgent();
            }
            return error;
        }

        /// <summary>Lets the app and the agent reach the drivers without admin (battery over USB, haptic taps).</summary>
        public static Task<string?> AllowAccess()
        {
            var v = new Dictionary<string, int> { ["AllowNonAdminAccess"] = 1 };
            return AdminHelper.Apply(v);
        }
    }

    /// <summary>
    /// Asks the admin helper (<c>CuttingBoard.Helper.exe</c>, published next to this exe) to write the driver
    /// settings. The first Apply starts it with one admin prompt; it writes the values and installs a copy of itself
    /// plus a scheduled task. Every later Apply writes a request file and starts the task: no prompt. When the
    /// installed copy differs from the helper next to this exe (a new build), the next Apply asks once more.
    /// </summary>
    public static class AdminHelper
    {
        /// <summary>Not the helper's: the task started but no answer came in time (never a reason to prompt).</summary>
        private const int NoAnswer = -1;

        private static string Bundled => Path.Combine(Path.GetDirectoryName(Environment.ProcessPath!)!, HelperProtocol.ExeName);

        /// <summary>Applies the values: through the task when it's set up for this build, else with one admin prompt.</summary>
        public static async Task<string?> Apply(Dictionary<string, int> values)
        {
            int? code = await ThroughTask(values);
            if (code is int c)
                return Message(c);
            return await RunElevated(values);
        }

        private static string? Message(int code) => code switch
        {
            HelperProtocol.Ok => null,
            NoAnswer => "The trackpad driver didn't answer in time; the change may still arrive. Try Apply again if not.",
            HelperProtocol.NoDriver => "No trackpad driver is installed.",
            HelperProtocol.WriteFailed => "The driver settings couldn't be written.",
            _ => $"The admin helper stopped (code {code}).",
        };

        /// <summary>The installed copy is the helper next to this exe (same size and time): the task may run it.</summary>
        private static bool HelperCurrent()
        {
            try
            {
                var mine = new FileInfo(Bundled);
                var copy = new FileInfo(HelperProtocol.InstalledExe);
                return mine.Exists && copy.Exists && copy.Length == mine.Length && copy.LastWriteTimeUtc == mine.LastWriteTimeUtc;
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// The request through the task: its exit code, NoAnswer when it started but didn't answer in time, or null when
        /// the task can't be used (not set up, stale): only then does Apply prompt.
        /// </summary>
        private static async Task<int?> ThroughTask(Dictionary<string, int> values)
        {
            if (!HelperCurrent())
                return null;
            try
            {
                Directory.CreateDirectory(HelperProtocol.RequestDir);
                File.Delete(HelperProtocol.ResultFile);
                await File.WriteAllLinesAsync(HelperProtocol.RequestFile, values.Select(v => $"{v.Key}={v.Value}"));
                using (Process? run = Process.Start(new ProcessStartInfo("schtasks.exe", $"/run /tn \"{HelperProtocol.TaskName}\"") { CreateNoWindow = true, UseShellExecute = false }))
                {
                    if (run is null)
                        return null;
                    await run.WaitForExitAsync();
                    if (run.ExitCode != 0)
                        return null;   // no such task for this user
                }
                for (int i = 0; i < 400; i++)   // up to 10 s, looking every 25 ms (an apply takes a fraction of a second)
                {
                    await Task.Delay(25);
                    if (File.Exists(HelperProtocol.ResultFile) && int.TryParse((await File.ReadAllTextAsync(HelperProtocol.ResultFile)).Trim(), out int code))
                        return code;
                }
                return NoAnswer;   // it was started: a prompt wouldn't help (helper.log shows where it waited)
            }
            catch
            {
                return null;
            }
        }

        /// <summary>The helper started elevated (one prompt): writes the values and sets the task up. null: done; else why not.</summary>
        private static async Task<string?> RunElevated(Dictionary<string, int> values)
        {
            if (!File.Exists(Bundled))
                return $"The admin helper ({HelperProtocol.ExeName}) is missing next to the app.";
            var start = new ProcessStartInfo(Bundled)
            {
                UseShellExecute = true,
                Verb = "runas",
                // this user's SID, from the unelevated app: the prompt may be approved with another admin account
                Arguments = $"{HelperProtocol.SetupArgument} {WindowsIdentity.GetCurrent().User!.Value} "
                            + string.Join(" ", values.Select(v => $"{v.Key}={v.Value}")),
            };
            try
            {
                using Process? p = Process.Start(start);
                if (p is null)
                    return "The admin helper didn't start.";
                await p.WaitForExitAsync();
                return Message(p.ExitCode);
            }
            catch (System.ComponentModel.Win32Exception e) when (e.NativeErrorCode == 1223)
            {
                return "Not applied: the admin prompt was cancelled.";
            }
        }
    }

    /// <summary>
    /// One click of the trackpad's haptic motor, without admin (the drivers allow it with AllowNonAdminAccess):
    /// Bluetooth, IOCTL_PTPFILTER_ACTUATE on \\.\AmtPtpHapticDeviceUm; USB, command 0x02 on the driver's pipe
    /// (the repo's tools/haptic_test.py).
    /// </summary>
    public static class Haptics
    {
        private const uint IoctlActuate = 0x0022A008;   // CTL_CODE(FILE_DEVICE_UNKNOWN, 0x802, METHOD_BUFFERED, FILE_WRITE_ACCESS)
        private const uint GenericWrite = 0x40000000, OpenExisting = 3;

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern SafeFileHandle CreateFileW(string name, uint access, uint share, IntPtr sa, uint disposition, uint flags, IntPtr template);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool DeviceIoControl(SafeFileHandle h, uint code, ref uint input, uint inSize, IntPtr output, uint outSize, out uint returned, IntPtr overlapped);

        [DllImport("winmm.dll")]
        private static extern uint timeBeginPeriod(uint ms);

        [DllImport("winmm.dll")]
        private static extern uint timeEndPeriod(uint ms);

        /// <summary>
        /// The tap back's pattern, each tap at its time (the Tap back panel's Play pattern; the agent plays it the same way
        /// when a gesture runs). The timer runs at 1 ms meanwhile, so 80 ms apart is 80, not 78-94. False when no tap
        /// reached the trackpad (no driver took it: driver access off, or the trackpad not connected).
        /// </summary>
        internal static bool Play(IReadOnlyList<CuttingBoard.Agent.PatternTap> taps, int from = -1)
        {
            bool any = false;
            timeBeginPeriod(1);
            try
            {
                var clock = System.Diagnostics.Stopwatch.StartNew();
                int first = from >= 0 ? from : taps.Count > 0 ? taps[0].At : 0;   // from: the bar's line starts there, the first tap may be later
                foreach (var t in taps)
                {
                    long wait = t.At - first - clock.ElapsedMilliseconds;
                    if (wait > 0)
                        System.Threading.Thread.Sleep((int)wait);
                    any |= Click(t.Value);
                }
            }
            finally
            {
                timeEndPeriod(1);
            }
            return any;
        }

        /// <summary>A click of <paramref name="strength"/> (the FeedbackClick encoding). False when no driver took it.</summary>
        public static bool Click(int strength)
        {
            if (strength <= 0)
                return false;
            using (SafeFileHandle h = CreateFileW(@"\\.\AmtPtpHapticDeviceUm", GenericWrite, 3, IntPtr.Zero, OpenExisting, 0, IntPtr.Zero))
            {
                uint value = (uint)strength;
                if (!h.IsInvalid && DeviceIoControl(h, IoctlActuate, ref value, 4, IntPtr.Zero, 0, out _, IntPtr.Zero))
                    return true;
            }
            try
            {
                using var pipe = new NamedPipeClientStream(".", "AmtPtpControlPanelUsbUmInterface", PipeDirection.InOut);
                pipe.Connect(250);
                pipe.Write(new byte[] { 0x02, (byte)strength, (byte)(strength >> 8), (byte)(strength >> 16) });
                pipe.Flush();
                var answer = new byte[2];
                return pipe.Read(answer, 0, 2) == 2 && answer[0] == 0;
            }
            catch
            {
                return false;
            }
        }
    }
}
