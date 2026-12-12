using System;
using System.Collections.Generic;
using System.Globalization;

namespace CuttingBoard.Agent;

/// <summary>
/// Key shortcuts as text ("Ctrl+Shift+S", "Ctrl+K+C", "Win+Shift+Left"): the agent reads them (Keys.Parse) and the
/// settings app writes them when it records keys (shared with it as a linked file). A shortcut is up to
/// <see cref="Max"/> keys in the order they were pressed down, any mix of modifiers and other keys. A key with no
/// name here is written as its virtual-key code ("0x6A").
/// </summary>
internal static class KeyNames
{
    public const int Max = 8;

    private static readonly (ushort Vk, string Name)[] Named =
    {
        (0x11, "Ctrl"), (0x10, "Shift"), (0x12, "Alt"), (0x5B, "Win"),
        (0x09, "Tab"), (0x0D, "Enter"), (0x1B, "Esc"), (0x20, "Space"), (0x08, "Backspace"),
        (0x21, "PageUp"), (0x22, "PageDown"), (0x23, "End"), (0x24, "Home"),
        (0x25, "Left"), (0x26, "Up"), (0x27, "Right"), (0x28, "Down"),
        (0x2C, "PrintScreen"), (0x2D, "Insert"), (0x2E, "Delete"), (0x13, "Pause"), (0x14, "CapsLock"),
        (0x5D, "Menu"), (0x90, "NumLock"), (0x91, "ScrollLock"),
        (0xBA, "Semicolon"), (0xBB, "Equals"), (0xBC, "Comma"), (0xBD, "Minus"), (0xBE, "Period"), (0xBF, "Slash"),
        (0xC0, "Backquote"), (0xDB, "LeftBracket"), (0xDC, "Backslash"), (0xDD, "RightBracket"), (0xDE, "Quote"),
        (0x6A, "Num*"), (0x6B, "Num+"), (0x6D, "Num-"), (0x6E, "Num."), (0x6F, "Num/"),
        (0xAD, "Mute"), (0xAE, "VolumeDown"), (0xAF, "VolumeUp"),
        (0xB0, "NextTrack"), (0xB1, "PreviousTrack"), (0xB2, "StopMedia"), (0xB3, "PlayPause"),
    };

    private static readonly Dictionary<string, ushort> Aliases = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Control"] = 0x11, ["Windows"] = 0x5B, ["Return"] = 0x0D, ["Escape"] = 0x1B,
        ["PgUp"] = 0x21, ["PgDn"] = 0x22, ["PrtSc"] = 0x2C, ["Ins"] = 0x2D, ["Del"] = 0x2E,
    };

    public static bool IsModifier(ushort vk) => Generic(vk) is 0x10 or 0x11 or 0x12 or 0x5B;

    /// <summary>Left / right Shift, Ctrl, Alt and Win as the one key of each (sent as the left one).</summary>
    public static ushort Generic(ushort vk) => vk switch
    {
        0xA0 or 0xA1 => 0x10,
        0xA2 or 0xA3 => 0x11,
        0xA4 or 0xA5 => 0x12,
        0x5C => 0x5B,
        _ => vk,
    };

    public static string Name(ushort vk)
    {
        vk = Generic(vk);
        if (vk is >= 0x41 and <= 0x5A or >= 0x30 and <= 0x39)
            return ((char)vk).ToString();
        if (vk is >= 0x60 and <= 0x69)
            return "Num" + (char)('0' + vk - 0x60);
        if (vk is >= 0x70 and <= 0x87)
            return "F" + (vk - 0x6F);
        foreach (var (v, n) in Named)
            if (v == vk)
                return n;
        return "0x" + vk.ToString("X2", CultureInfo.InvariantCulture);
    }

    /// <summary>A key's code from its name; 0 when unknown.</summary>
    public static ushort Vk(string name)
    {
        if (name.Length == 1 && char.ToUpperInvariant(name[0]) is var c && (c is >= 'A' and <= 'Z' || c is >= '0' and <= '9'))
            return c;
        if (name.Length is 2 or 3 && name[0] is 'F' or 'f' && int.TryParse(name.AsSpan(1), out int f) && f is >= 1 and <= 24)
            return (ushort)(0x6F + f);
        if (name.Length == 4 && name.StartsWith("Num", StringComparison.OrdinalIgnoreCase) && name[3] is >= '0' and <= '9')
            return (ushort)(0x60 + name[3] - '0');
        if (name.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
            && ushort.TryParse(name.AsSpan(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out ushort hex) && hex is > 0 and < 0xFF)
            return hex;
        foreach (var (v, n) in Named)
            if (string.Equals(n, name, StringComparison.OrdinalIgnoreCase))
                return v;
        return Aliases.TryGetValue(name, out ushort a) ? a : (ushort)0;
    }

    /// <summary>The keys of a shortcut in order; empty when a key is unknown, repeated, or there are more than Max.</summary>
    public static ushort[] Parse(string text)
    {
        // "+" splits the keys; "Num+" keeps its own "+" (a "+" right after "Num")
        var parts = new List<string>();
        int start = 0;
        for (int i = 0; i <= text.Length; i++)
        {
            if (i < text.Length && (text[i] != '+' || (i - start == 3 && text.AsSpan(start, 3).Equals("Num", StringComparison.OrdinalIgnoreCase))))
                continue;
            string p = text[start..i].Trim();
            if (p.Length > 0)
                parts.Add(p);
            start = i + 1;
        }
        if (parts.Count == 0 || parts.Count > Max)
            return Array.Empty<ushort>();
        var keys = new ushort[parts.Count];
        for (int i = 0; i < parts.Count; i++)
        {
            ushort vk = Vk(parts[i]);
            if (vk == 0 || Array.IndexOf(keys, vk, 0, i) >= 0)
                return Array.Empty<ushort>();
            keys[i] = vk;
        }
        return keys;
    }

    public static string Join(IReadOnlyList<ushort> keys)
    {
        var names = new string[keys.Count];
        for (int i = 0; i < keys.Count; i++)
            names[i] = Name(keys[i]);
        return string.Join("+", names);
    }
}
