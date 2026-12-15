using System;
using System.Collections.Concurrent;
using System.IO;
using System.Threading;

namespace CuttingBoard.Agent;

/// <summary>
/// The agent's logs, written on a thread of their own. The input thread must never wait for the disk: while it does,
/// Windows holds every mouse event back, then gives up on the hook and lets them past it.
/// </summary>
internal static class LogFile
{
    private static readonly BlockingCollection<(string Path, string Line, int Max)> s_lines = new();
    private static Thread? s_writer;

    /// <summary>Adds a line with the time now; a file over <paramref name="max"/> bytes starts anew.</summary>
    public static void Write(string path, int max, string line)
    {
        s_lines.Add((path, $"{DateTime.Now:HH:mm:ss.fff} {line}\r\n", max));
        if (s_writer is not null)
            return;
        var t = new Thread(Run) { IsBackground = true, Name = "CuttingBoard log", Priority = ThreadPriority.BelowNormal };
        if (Interlocked.CompareExchange(ref s_writer, t, null) is null)
            t.Start();
    }

    private static void Run()
    {
        foreach (var (path, line, max) in s_lines.GetConsumingEnumerable())
            try
            {
                var f = new FileInfo(path);
                if (f.Exists && f.Length > max)
                    f.Delete();
                File.AppendAllText(path, line);
            }
            catch
            {
            }
    }
}
