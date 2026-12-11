using System;
using System.IO;

namespace CuttingBoard.Helper
{
    /// <summary>
    /// What the settings app and the admin helper agree on: the helper's file and task, its arguments, the request,
    /// result and log files, and its exit codes. Compiled into both (the app links this file).
    /// </summary>
    public static class HelperProtocol
    {
        /// <summary>The helper as published, next to the settings app's exe.</summary>
        public const string ExeName = "CuttingBoard.Helper.exe";

        public const string TaskName = @"CuttingBoard\Driver settings";

        /// <summary><c>--setup SID Name=Value …</c>: from the admin prompt. <c>--request</c>: from the task.</summary>
        public const string SetupArgument = "--setup", RequestArgument = "--request";

        public const int Ok = 0, BadArguments = 2, NoDriver = 3, WriteFailed = 4;

        /// <summary>The installed copy the task runs, in an admins-only folder (users may only run it).</summary>
        public static readonly string InstalledDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "CuttingBoard", "Helper");
        public static readonly string InstalledExe = Path.Combine(InstalledDir, "CuttingBoard-helper.exe");

        /// <summary>This user's: the task runs as the same user, so the helper finds the same files.</summary>
        public static readonly string RequestDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CuttingBoard");
        public static readonly string RequestFile = Path.Combine(RequestDir, "driver-request.txt");
        public static readonly string ResultFile = Path.Combine(RequestDir, "driver-result.txt");
        public static readonly string LogFile = Path.Combine(RequestDir, "helper.log");
    }
}
