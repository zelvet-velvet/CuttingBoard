using System;
using System.Collections.Generic;
using Microsoft.Win32;

namespace CuttingBoard.Agent;

/// <summary>
/// What Windows does with 3 and 4 fingers, read from its touchpad settings (no admin; CuttingBoard never writes them:
/// they are set in Windows' Touchpad › Advanced gestures, decided 2026-12-14). Mapped on build 26300 by changing each
/// dropdown and logging the registry (Feature feasibility, Windows' own gestures and desktop loop). Shared with the
/// settings app, whose Gestures page shows them.
/// </summary>
internal static class WindowsGestures
{
    public const string Key = @"Software\Microsoft\Windows\CurrentVersion\PrecisionTouchPad";
    private const int Custom = 0xFFFF;   // "set per direction" for a swipe, "a choice outside the old list" for a tap

    public const int SwitchDesktops = 4;

    /// <summary>A tap's value: its place in Windows' list.</summary>
    private static readonly string[] Taps =
        { "Nothing", "Open search", "Notification center", "Play/pause", "Middle mouse button", "Mouse back button", "Mouse forward button", "Custom shortcut" };

    /// <summary>A swipe direction's value: its place in Windows' list, but for 11 and 12 (Maximize sits before Snap right).</summary>
    private static readonly string[] Swipes =
    {
        "Nothing", "Switch apps", "Task View", "Show desktop", "Switch desktops", "Hide other apps", "Create desktop",
        "Remove desktop", "Forward", "Back", "Snap left", "Maximize window", "Snap right", "Minimize window", "Next track",
        "Previous track", "Volume up", "Volume down", "Mute",
    };

    /// <summary>Up, down, left, right as Windows sets them until a direction is changed (the values are absent till then).</summary>
    private static int[] Defaults(int fingers) => fingers == 3 ? new[] { 2, 3, 1, 1 } : new[] { 2, 3, SwitchDesktops, SwitchDesktops };

    /// <summary>One finger count: the tap and the four swipes, as Windows names them.</summary>
    public readonly record struct Row(string Tap, string Up, string Down, string Left, string Right)
    {
        /// <summary>Left and right in one cell when they match, else both.</summary>
        public string Sideways => Left == Right ? Left : $"Left: {Left} · Right: {Right}";
    }

    /// <summary>What a cell showing a custom shortcut starts with, before its keys.</summary>
    private const string CustomName = "Custom shortcut";

    public static Row Read(int fingers)
    {
        using RegistryKey? k = Registry.CurrentUser.OpenSubKey(Key);
        string name = fingers == 3 ? "Three" : "Four";
        int[] swipe = Directions(k, name, fingers);
        string Swipe(int i, string way) => SwipeName(swipe[i], Value(k, $"{name}Finger{way}KeyParams"));
        return new Row(TapName(k, name, fingers), Swipe(0, "Up"), Swipe(1, "Down"), Swipe(2, "Left"), Swipe(3, "Right"));
    }

    /// <summary>Windows does something with this many fingers (a tap or a swipe that isn't Nothing): 3 and 4 only.</summary>
    public static bool Uses(int fingers)
    {
        if (fingers is not (3 or 4))
            return false;
        Row r = Read(fingers);
        return r.Tap != "Nothing" || r.Up != "Nothing" || r.Down != "Nothing" || r.Left != "Nothing" || r.Right != "Nothing";
    }

    /// <summary>Windows switches desktops with a 4-finger swipe both ways: the desktop loop builds on that.</summary>
    public static bool FourFingerSwitchesDesktops()
    {
        using RegistryKey? k = Registry.CurrentUser.OpenSubKey(Key);
        int[] d = Directions(k, "Four", 4);
        return d[2] == SwitchDesktops && d[3] == SwitchDesktops;
    }

    private static int[] Directions(RegistryKey? k, string name, int fingers)
    {
        int[] d = Defaults(fingers);
        if (Value(k, $"{name}FingerSlideEnabled") == 0)
            return new[] { 0, 0, 0, 0 };
        string[] ways = { "Up", "Down", "Left", "Right" };
        for (int i = 0; i < 4; i++)
            if (Value(k, $"{name}Finger{ways[i]}") is int v)
                d[i] = v;
        return d;
    }

    private static string TapName(RegistryKey? k, string name, int fingers)
    {
        int? v = Value(k, $"Custom{name}FingerTap");
        if (v is null && Value(k, $"{name}FingerTapEnabled") is int e && e != Custom)
            v = e;
        // Windows' defaults: 3 fingers open search, 4 the notification center
        int tap = v ?? (fingers == 3 ? 1 : 2);
        if (tap == Array.IndexOf(Taps, CustomName))
            return Shortcut(Value(k, $"Custom{name}FingerTapKeyParams"));
        return tap >= 0 && tap < Taps.Length ? Taps[tap] : "Other";
    }

    /// <summary>
    /// A custom shortcut's keys ("Shortcut: [ Ctrl+L Win+Right ]"), from its KeyParams value: the key's virtual-key code in the high word
    /// (0: modifiers alone), the modifiers in the low one: 1 Ctrl, 2 Shift, 4 left Win, 8 right Win, 16 Alt. Undocumented:
    /// read from how Windows' own sender (twinui.dll, build 26300) takes it apart. No value, or bits it doesn't know:
    /// only "Custom shortcut", never a guess.
    /// </summary>
    private static string Shortcut(int? keyParams)
    {
        uint v = (uint)(keyParams ?? 0), mods = v & 0xFFFF, vk = v >> 16;
        if (v == 0 || (mods & ~0x1Fu) != 0 || vk > 0xFE)
            return CustomName;
        var keys = new List<string>();
        if ((mods & 1) != 0) keys.Add("Ctrl");
        if ((mods & 4) != 0) keys.Add("L Win");
        if ((mods & 8) != 0) keys.Add("R Win");
        if ((mods & 0x10) != 0) keys.Add("Alt");
        if ((mods & 2) != 0) keys.Add("Shift");
        if (vk != 0) keys.Add(KeyNames.Name((ushort)vk));
        return $"Shortcut: [ {string.Join("+", keys)} ]";
    }

    private static string SwipeName(int v, int? keyParams) =>
        v == Custom ? Shortcut(keyParams) : v >= 0 && v < Swipes.Length ? Swipes[v] : "Other";

    private static int? Value(RegistryKey? k, string name) => k?.GetValue(name) is int v ? v : null;
}
