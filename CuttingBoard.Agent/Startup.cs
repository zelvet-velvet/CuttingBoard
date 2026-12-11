using System;
using System.IO;
using Microsoft.Win32;

namespace CuttingBoard.Agent;

/// <summary>
/// Start with Windows through the user's own Run key: no admin, no prompt at sign-in. It always starts the agent:
/// called from the settings app (which links this file), the agent is the exe of that name next to the app.
/// </summary>
internal static class Startup
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "CuttingBoard";
    public const string AgentExe = "CuttingBoard.Agent.exe";

    /// <summary>This exe when it is the agent, else the agent next to it.</summary>
    public static string AgentPath
    {
        get
        {
            string me = Environment.ProcessPath!;
            return string.Equals(Path.GetFileName(me), AgentExe, StringComparison.OrdinalIgnoreCase)
                ? me
                : Path.Combine(Path.GetDirectoryName(me)!, AgentExe);
        }
    }

    public static bool AgentPresent => File.Exists(AgentPath);

    private static string Command => $"\"{AgentPath}\"";

    /// <summary>On only when the entry points at this agent (a moved exe counts as off).</summary>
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
