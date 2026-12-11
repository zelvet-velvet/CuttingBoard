using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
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
        NumberPadPosition = "NumberPad.Position", ZonesSnap = "Zones.Snap";

    private const string ZoneKey = "Zone";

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
