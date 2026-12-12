using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Microsoft.Win32;

namespace CuttingBoard.Agent;

/// <summary>
/// The settings the agent and the settings app share: one file per user,
/// <c>%LOCALAPPDATA%\CuttingBoard\settings.ini</c>, as <c>Key=Value</c> lines (zones one <c>Zone=</c> line each).
/// Plain text, so the NativeAOT agent needs no JSON and the file can be read and fixed by hand. The app writes it and
/// then posts the agent <c>CuttingBoard.SettingsChanged</c>; the agent reads it again (a cached copy is kept until
/// the file's time changes). Start with Windows is not in here: Windows reads that from the Run key (Startup).
/// </summary>
internal static class Settings
{
    public static readonly string Folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CuttingBoard");
    public static readonly string FilePath = Path.Combine(Folder, "settings.ini");

    /// <summary>The keys, so both programs spell them the same.</summary>
    public const string TrayIconStyle = "TrayIconStyle", LowBatteryAlert = "LowBatteryAlert", Theme = "Theme",
        NumberPadOn = "NumberPad.On", NumberPadTurnOn = "NumberPad.TurnOn", NumberPadTurnOff = "NumberPad.TurnOff",
        NumberPadLayout = "NumberPad.Layout", NumberPadHaptic = "NumberPad.HapticPerKey", NumberPadAutoOff = "NumberPad.AutoOff",
        NumberPadPosition = "NumberPad.Position", ZonesSnap = "Zones.Snap",
        FirmPressOn = "FirmPress.On", GesturesTapBack = "Gestures.TapBack", GesturesTapBackFeel = "Gestures.TapBackFeel", FirmPressAction = "FirmPress.Action", FirmPressShortcut = "FirmPress.Shortcut",
        FirmPressThreshold = "FirmPress.Threshold", GesturesTapBackPattern = "Gestures.TapBackPattern",
        GesturesTapBackPreset = "Gestures.TapBackPreset", GesturesTapBackSnap = "Gestures.TapBackSnap",
        GesturesTapBackSaved = "Gestures.TapBackSaved", GesturesTapBackBuiltIns = "Gestures.TapBackBuiltIns";

    /// <summary>How hard a firm press is (pressure 0-255), set on the Click page's Try it: 130-220, below that hard
    /// normal clicks set it off, above it it's hard to reach (Phase 2: clicks peaked 65-128, hard presses 199-238).</summary>
    public const int FirmPressThresholdDefault = 150, FirmPressThresholdMin = 130, FirmPressThresholdMax = 220;

    public static int FirmThreshold =>
        int.TryParse(Get(FirmPressThreshold, ""), out int v) ? Math.Clamp(v, FirmPressThresholdMin, FirmPressThresholdMax) : FirmPressThresholdDefault;

    /// <summary>The firm press's action until one is picked (the Gestures screen's example).</summary>
    public const string FirmPressDefault = "Copy";

    /// <summary>The tap back's strength until fine-tuned: the Firm click preset (FeedbackClick encoding: strength,
    /// snap &lt;&lt; 8, thump &lt;&lt; 16).</summary>
    public const int TapBackDefault = 0x08081E;

    private const string ZoneKey = "Zone";

    /// <summary>
    /// The tap back's pattern (the Gestures page's Tap back panel): up to <see cref="PatternTap.MaxTaps"/> taps, each at
    /// its time (0-300 ms after the first) with its own strength, snap and thump. Saved as
    /// <c>Gestures.TapBackPattern=0:30,8,8;80:30,8,8</c>; before patterns, one feel in <c>Gestures.TapBackFeel</c>.
    /// </summary>
    public static PatternTap[] TapBackPattern
    {
        get
        {
            var taps = PatternTap.Parse(Get(GesturesTapBackPattern, ""));
            if (taps.Length > 0)
                return taps;
            if (int.TryParse(Get(GesturesTapBackFeel, ""), out int v) && v > 0 && v <= 0xFFFFFF)
                return new[] { PatternTap.Of(0, v) };
            return PatternTap.Presets[0].Taps;
        }
    }

    /// <summary>
    /// The user's own tap-back patterns, saved by name on the Tap back panel's cards (only Single is built in). Saved as
    /// <c>Gestures.TapBackSaved=Soft double&gt;0:20,4,4;80:20,4,4¦My rising&gt;…</c>: a name may not hold '¦' or '&gt;'
    /// ('|' can't part them: the file takes it out of every value).
    /// </summary>
    public static List<(string Name, PatternTap[] Taps)> TapBackSaved
    {
        get
        {
            var list = new List<(string, PatternTap[])>();
            foreach (string entry in Get(GesturesTapBackSaved, "").Split('¦', StringSplitOptions.RemoveEmptyEntries))
            {
                int gt = entry.IndexOf('>');
                var taps = gt > 0 ? PatternTap.Parse(entry[(gt + 1)..]) : Array.Empty<PatternTap>();
                if (taps.Length > 0)
                    list.Add((entry[..gt].Trim(), taps));
            }
            return list;
        }
        set => Set(GesturesTapBackSaved, string.Join('¦', value.Select(p => $"{CleanName(p.Name)}>{PatternTap.Format(p.Taps)}")));
    }

    /// <summary>A pattern's name as it can be saved: no '¦', '|' or '&gt;', at most 24 characters.</summary>
    public static string CleanName(string name)
    {
        string s = new string(name.Where(c => c != '¦' && c != '|' && c != '>' && !char.IsControl(c)).ToArray()).Trim();
        return s.Length > 24 ? s[..24].TrimEnd() : s;
    }

    /// <summary>One zone: a rectangle in fractions of the surface (0-1), what starts it and what it does.</summary>
    public sealed record Zone(string Name, string Trigger, string Action, bool Haptic, double X, double Y, double W, double H);

    private static readonly object s_lock = new();
    private static Dictionary<string, string> s_values = new(StringComparer.OrdinalIgnoreCase);
    private static List<Zone> s_zones = new();
    private static DateTime s_readTime = DateTime.MinValue;

    public static string Get(string key, string fallback)
    {
        lock (s_lock)
        {
            Refresh();
            return s_values.TryGetValue(key, out string? v) && v.Length > 0 ? v : fallback;
        }
    }

    public static bool GetBool(string key, bool fallback) => Get(key, fallback ? "1" : "0") == "1";

    public static void Set(string key, string value)
    {
        lock (s_lock)
        {
            Refresh();
            if (s_values.TryGetValue(key, out string? old) && old == value)
                return;
            s_values[key] = value;
            Save();
        }
    }

    public static void SetBool(string key, bool value) => Set(key, value ? "1" : "0");

    public static IReadOnlyList<Zone> Zones
    {
        get
        {
            lock (s_lock)
            {
                Refresh();
                return s_zones.ToArray();
            }
        }
    }

    /// <summary>Has the file got a zones list yet (none written: the app shows its examples)?</summary>
    public static bool HasZones
    {
        get
        {
            lock (s_lock)
            {
                Refresh();
                return s_values.ContainsKey("Zones");
            }
        }
    }

    public static void SetZones(IEnumerable<Zone> zones)
    {
        lock (s_lock)
        {
            Refresh();
            var list = new List<Zone>(zones);
            if (s_values.ContainsKey("Zones") && list.Count == s_zones.Count && Same(list))
                return;   // nothing changed (the page saves after every redraw)
            s_zones = list;
            s_values["Zones"] = list.Count.ToString(CultureInfo.InvariantCulture);
            Save();
        }
    }

    private static bool Same(List<Zone> list)
    {
        for (int i = 0; i < list.Count; i++)
            if (list[i] != s_zones[i])
                return false;
        return true;
    }

    /// <summary>Reads the file again when it changed on disk; the first time without a file, takes the older registry values.</summary>
    private static void Refresh()
    {
        DateTime time;
        try
        {
            time = File.Exists(FilePath) ? File.GetLastWriteTimeUtc(FilePath) : DateTime.MinValue;
        }
        catch
        {
            return;
        }
        if (time == DateTime.MinValue)
        {
            if (s_readTime == DateTime.MinValue && s_values.Count == 0)
                Migrate();
            return;
        }
        if (time == s_readTime)
            return;
        string[] lines;
        try
        {
            lines = File.ReadAllLines(FilePath, Encoding.UTF8);
        }
        catch (IOException)
        {
            return;   // being written: the next read gets it
        }
        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var zones = new List<Zone>();
        foreach (string raw in lines)
        {
            string line = raw.Trim();
            if (line.Length == 0 || line[0] == '#')
                continue;
            int eq = line.IndexOf('=');
            if (eq <= 0)
                continue;
            string key = line[..eq].Trim(), value = line[(eq + 1)..].Trim();
            if (key.Equals(ZoneKey, StringComparison.OrdinalIgnoreCase))
            {
                if (ParseZone(value) is Zone z)
                    zones.Add(z);
            }
            else
                values[key] = value;
        }
        s_values = values;
        s_zones = zones;
        s_readTime = time;
    }

    /// <summary>Before this file: the tray icon style and the theme were in HKCU\Software\CuttingBoard.</summary>
    private static void Migrate()
    {
        try
        {
            using RegistryKey? k = Registry.CurrentUser.OpenSubKey(@"Software\CuttingBoard");
            foreach (string name in new[] { TrayIconStyle, Theme })
                if (k?.GetValue(name) is string v && v.Length > 0)
                    s_values[name] = v;
        }
        catch
        {
        }
    }

    // a zone line: Name|Trigger|Action|Haptic|X|Y|W|H ('|' can't be typed into a name: it's dropped when saving)
    private static Zone? ParseZone(string value)
    {
        string[] p = value.Split('|');
        if (p.Length != 8)
            return null;
        var n = new double[4];
        for (int i = 0; i < 4; i++)
            if (!double.TryParse(p[4 + i], NumberStyles.Float, CultureInfo.InvariantCulture, out n[i]) || n[i] < 0 || n[i] > 1)
                return null;
        return new Zone(p[0], p[1], p[2], p[3] == "1", n[0], n[1], n[2], n[3]);
    }

    private static string Clean(string s) => s.Replace("|", "").Replace("\r", "").Replace("\n", "");

    private static string Num(double d) => Math.Round(d, 4).ToString(CultureInfo.InvariantCulture);

    /// <summary>The whole file, through a temporary one, so a reader never sees half of it.</summary>
    private static void Save()
    {
        var sb = new StringBuilder();
        sb.AppendLine("# CuttingBoard settings, shared by the settings app and the agent. Zone=Name|Trigger|Action|Haptic|X|Y|W|H (fractions of the surface)");
        var keys = new List<string>(s_values.Keys);
        keys.Sort(StringComparer.OrdinalIgnoreCase);
        foreach (string key in keys)
            if (!key.Equals("Zones", StringComparison.OrdinalIgnoreCase))
                sb.Append(key).Append('=').AppendLine(Clean(s_values[key]));
        if (s_values.ContainsKey("Zones"))
        {
            sb.AppendLine("Zones=" + s_zones.Count.ToString(CultureInfo.InvariantCulture));
            foreach (Zone z in s_zones)
                sb.Append(ZoneKey).Append('=').Append(Clean(z.Name)).Append('|').Append(Clean(z.Trigger)).Append('|')
                  .Append(Clean(z.Action)).Append('|').Append(z.Haptic ? '1' : '0').Append('|').Append(Num(z.X)).Append('|')
                  .Append(Num(z.Y)).Append('|').Append(Num(z.W)).Append('|').AppendLine(Num(z.H));
        }
        try
        {
            Directory.CreateDirectory(Folder);
            string temp = FilePath + ".tmp";
            File.WriteAllText(temp, sb.ToString(), new UTF8Encoding(false));
            File.Move(temp, FilePath, overwrite: true);
            s_readTime = File.GetLastWriteTimeUtc(FilePath);
        }
        catch
        {
            // not saved: the value stays for this run
        }
    }
}

/// <summary>One tap of the tap back's pattern: when (ms after the first) and how it feels (the driver's three bytes).</summary>
internal readonly record struct PatternTap(int At, int Strength, int Snap, int Thump)
{
    public const int MaxTaps = 6, SpanMs = 300, MaxSnap = 0x20, MaxThump = 0x40;

    /// <summary>The driver's 24-bit value: strength, snap, thump from the low byte up, each in its safe range.</summary>
    public int Value => Math.Clamp(Strength, 0, 255) | Math.Clamp(Snap, 0, MaxSnap) << 8 | Math.Clamp(Thump, 0, MaxThump) << 16;

    public static PatternTap Of(int at, int value) => new(at, value & 0xFF, Math.Min((value >> 8) & 0xFF, MaxSnap), Math.Min((value >> 16) & 0xFF, MaxThump));

    /// <summary>The built-in patterns (then the user's own, <see cref="Settings.TapBackSaved"/>): Single always shows
    /// (Reset goes back to it), the rest only while Settings › Tap back › Built-in patterns is on. Strengths near the
    /// click's own (macOS's Light / Medium / Firm press 21 / 23 / 30), a little stronger so the tap back is felt apart.</summary>
    public static readonly (string Name, string Desc, PatternTap[] Taps)[] Presets =
    {
        ("Single", "Built in · one tap", new PatternTap[] { new(0, 30, 8, 8) }),
        ("Double", "Built in · two quick taps", new PatternTap[] { new(0, 30, 8, 8), new(80, 30, 8, 8) }),
        ("Rising", "Built in · each stronger", new PatternTap[] { new(0, 18, 4, 4), new(90, 26, 6, 8), new(150, 36, 10, 12) }),
        ("Heartbeat", "Built in · strong, then soft", new PatternTap[] { new(0, 36, 8, 20), new(110, 20, 4, 8) }),
    };

    public static PatternTap[] Parse(string text)
    {
        var taps = new List<PatternTap>();
        foreach (string part in text.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            string[] tv = part.Split(':');
            string[] f = tv.Length == 2 ? tv[1].Split(',') : Array.Empty<string>();
            if (f.Length != 3 || !int.TryParse(tv[0], out int at) || !int.TryParse(f[0], out int st) || !int.TryParse(f[1], out int sn)
                || !int.TryParse(f[2], out int th))
                continue;
            taps.Add(new(Math.Clamp(at, 0, SpanMs), Math.Clamp(st, 0, 255), Math.Clamp(sn, 0, MaxSnap), Math.Clamp(th, 0, MaxThump)));
            if (taps.Count == MaxTaps)
                break;
        }
        taps.Sort((a, b) => a.At.CompareTo(b.At));
        return taps.ToArray();
    }

    public static string Format(IEnumerable<PatternTap> taps)
    {
        var sb = new StringBuilder();
        foreach (var t in taps)
        {
            if (sb.Length > 0)
                sb.Append(';');
            sb.Append(CultureInfo.InvariantCulture, $"{t.At}:{t.Strength},{t.Snap},{t.Thump}");
        }
        return sb.ToString();
    }
}
