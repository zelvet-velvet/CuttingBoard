using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using AmtPtpControlPanel.WinUI3;

namespace CuttingBoard.Probe;

/// <summary>
/// Writes what the probe sees to %LOCALAPPDATA%\CuttingBoard\probe: every touch frame as CSV, and the events
/// (clicks, hold-back decisions, swipes, desktop jumps) as text, so the results can be read afterwards.
/// </summary>
internal sealed class ProbeLog : IDisposable
{
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly StreamWriter _frames;
    private readonly StreamWriter _events;
    private readonly StringBuilder _line = new();

    public string Folder { get; }
    public event Action<string>? EventLogged;

    public ProbeLog()
    {
        Folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CuttingBoard", "probe");
        Directory.CreateDirectory(Folder);
        string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
        _frames = new StreamWriter(Path.Combine(Folder, $"frames-{stamp}.csv"), false, Encoding.UTF8);
        _events = new StreamWriter(Path.Combine(Folder, $"events-{stamp}.log"), false, Encoding.UTF8);
        _frames.WriteLine("ms,foreground,button,contacts,max_pressure,contacts_detail(id:tip:pressure:x:y:major_mm)");
    }

    public long Ms => _clock.ElapsedMilliseconds;

    public void Frame(TouchFrame f, bool foreground, int maxPressure)
    {
        _line.Clear();
        _line.Append(Ms).Append(',').Append(foreground ? 1 : 0).Append(',').Append(f.ButtonDown ? 1 : 0).Append(',')
             .Append(f.Contacts.Count).Append(',').Append(maxPressure).Append(',');
        for (int i = 0; i < f.Contacts.Count; i++)
        {
            TouchContact c = f.Contacts[i];
            if (i > 0)
                _line.Append(';');
            _line.Append(c.Id).Append(':').Append(c.Tip ? 1 : 0).Append(':').Append(c.Pressure).Append(':')
                 .Append(c.X.ToString("0.###", CultureInfo.InvariantCulture)).Append(':')
                 .Append(c.Y.ToString("0.###", CultureInfo.InvariantCulture)).Append(':')
                 .Append(c.MajorMm.ToString("0.#", CultureInfo.InvariantCulture));
        }
        _frames.WriteLine(_line);
    }

    public void Event(string text)
    {
        string line = $"{Ms,8} ms  {text}";
        _events.WriteLine(line);
        EventLogged?.Invoke(line);
    }

    public void Flush()
    {
        _frames.Flush();
        _events.Flush();
    }

    public void Dispose()
    {
        _frames.Dispose();
        _events.Dispose();
    }
}
