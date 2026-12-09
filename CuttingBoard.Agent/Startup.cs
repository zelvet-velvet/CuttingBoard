using System;
using Microsoft.Win32;

namespace CuttingBoard.Agent;

/// <summary>Start with Windows through the user's own Run key: no admin, no prompt at sign-in.</summary>
internal static class Startup
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "CuttingBoard";

    private static string Command => $"\"{Environment.ProcessPath}\"";

    /// <summary>On only when the entry points at this exe (a moved exe counts as off).</summary>
    public static bool IsOn
    {
        get
        {
            using RegistryKey? k = Registry.CurrentUser.OpenSubKey(RunKey);
            return k?.GetValue(ValueName) is string v && string.Equals(v, Command, StringComparison.OrdinalIgnoreCase);
        }
    }

    public static void Set(bool on)
    {
        using RegistryKey k = Registry.CurrentUser.CreateSubKey(RunKey);
        if (on)
            k.SetValue(ValueName, Command, RegistryValueKind.String);
        else
            k.DeleteValue(ValueName, throwOnMissingValue: false);
    }
}
