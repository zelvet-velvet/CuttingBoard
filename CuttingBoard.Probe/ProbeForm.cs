using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using AmtPtpControlPanel.WinUI3;

namespace CuttingBoard.Probe;

/// <summary>
/// The Phase 2 probe: 1 pressure and clicks, 2 click hold-back, 3 touch input in the background, 4 desktop loop.
/// Everything it sees also goes to the log (see <see cref="ProbeLog"/>).
/// </summary>
internal sealed class ProbeForm : Form
{
    private readonly ProbeLog _log = new();
    private readonly TouchpadReader _reader = new();
    private readonly ClickHold _hold;
    private readonly DesktopLoop _desktops;

    private readonly PressureGraph _graph = new();
    private readonly Label _live = new();
    private readonly TrackBar _threshold = new();
    private readonly Label _thresholdValue = new();
    private readonly ListBox _clicks = new();
    private readonly CheckBox _holdOn = new();
    private readonly TrackBar _delay = new();
    private readonly Label _delayValue = new();
    private readonly CheckBox _firmSwallows = new();
    private readonly Label _holdStatus = new();
    private readonly Label _background = new();
    private readonly ToolStripStatusLabel _status = new();
    private readonly Label _desktopInfo = new();
    private readonly CheckBox _loopOn = new();
    private readonly ComboBox _method = new();
    private readonly Label _scaleLive = new();
    private readonly Label _scaleDetail = new();
    private readonly NumericUpDown _known = new();
    private TabPage? _scalePage;
    private Button? _tareButton, _calibrateButton, _recordButton;
    private readonly Label _desktopStatus = new();
    private readonly ListBox _events = new();
    private readonly Timer _paint = new() { Interval = 33 };
    private readonly Timer _second = new() { Interval = 1000 };

    // 1 · the click in progress
    private bool _wasDown;
    private long _clickStart;
    private int _clickPeak, _clickPeakEarly, _clickNo;
    private long _clickFirmAt = -1;

    // 3 · background counters
    private long _frames, _framesBackground, _framesThisSecond;
    private int _rate;

    // 4 · the 4-finger swipe in progress. Windows: fingers moving left (dx < 0) go to the next desktop.
    private bool _swiping;
    private double _swipeStartX, _swipeLastX;
    private int _swipeFromDesktop;
    private const int NextSign = -1;
    private int _swipeDesktopCount;

    // 5 · scale: the summed pressure of the touches, averaged over ~0.5 s
    // Summed pressure per frame with its time, for the scale's averages (~90 frames a second: 512 is ~5 s).
    private readonly int[] _sums = new int[512];
    private readonly long[] _sumTimes = new long[512];
    private int _sumHead, _sumCount, _contactsNow, _paintTicks;
    private long _aloneSince = -1;   // when the current run of one finger with the button up began
    // The scale averages 1.5 s of frames: a finger's pressure wobbles by about +-5 units, and the average of many
    // frames moves far less (and falls between whole units, so finer than the byte's ~2 g steps).
    private const int ScaleWindowMs = 1500;
    // Steady: the 1.5 s average stays within this many units for SteadyMs. A locked reading unlocks past LockBreak.
    private const double SteadyUnits = 1.5, LockBreak = 2.5;
    private const int SteadyMs = 1000;
    private readonly Queue<(long T, double Mean)> _means = new();   // the 1.5 s average, 10 times a second
    private double _tare, _gramsPerUnit = LoadCalibration();
    private bool _zeroed;
    private double _locked = double.NaN;   // the weight (units above zero) held on screen once steady
    // The weight above zero, taken only while one finger rests still: a click on the buttons below (a second
    // finger, pressing) must not leak into the zero, the calibration or a logged weighing.
    private readonly TextBox _what = new();
    private const string ProbeKey = @"Software\CuttingBoard\Probe";

    public ProbeForm()
    {
        Text = "CuttingBoard probe · Phase 2 input tests";
        Font = new Font("Segoe UI", 9f);
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(900, 760);
        MinimumSize = new Size(760, 600);

        _hold = new ClickHold(this, _log);
        _desktops = new DesktopLoop(_log);

        // One tab per test; everything sizes itself and wraps, so nothing clips at any text scale.
        var tabs = new TabControl { Dock = DockStyle.Fill, Padding = new Point(14, 6) };
        tabs.TabPages.Add(BuildPressure());
        tabs.TabPages.Add(BuildHold());
        tabs.TabPages.Add(BuildBackground());
        tabs.TabPages.Add(BuildDesktops());
        tabs.TabPages.Add(BuildScale());

        _events.Dock = DockStyle.Bottom;
        _events.Height = 170;
        _events.Font = new Font("Consolas", 9f);
        _events.HorizontalScrollbar = true;
        _events.IntegralHeight = false;
        var eventsTitle = new Label { Text = $"Events (newest first) · log in {_log.Folder}", Dock = DockStyle.Bottom, AutoSize = false, Height = 26,
                                      Padding = new Padding(8, 6, 0, 0), Font = new Font(Font, FontStyle.Bold) };
        var strip = new StatusStrip { SizingGrip = true };
        _status.Spring = true;
        _status.TextAlign = ContentAlignment.MiddleLeft;
        strip.Items.Add(_status);

        // Docking runs from the last added control to the first: the strip and the log take the bottom, tabs the rest.
        Controls.Add(tabs);
        Controls.Add(eventsTitle);
        Controls.Add(_events);
        Controls.Add(strip);

        _log.EventLogged += line => { _events.Items.Insert(0, line); if (_events.Items.Count > 500) _events.Items.RemoveAt(500); };
        _hold.Decided += text => _holdStatus.Text = "Last click: " + text;
        _reader.FrameReceived += OnFrame;
        _paint.Tick += (_, _) => { _graph.Tick(_log.Ms); if (++_paintTicks % 3 == 0) ShowScale(); };
        _second.Tick += (_, _) => OnSecond();
        Load += (_, _) =>
        {
            _log.Event(_reader.Start(Handle) ? "Raw Input started (touchpad, also in the background)" : "Raw Input FAILED to start");
            _paint.Start();
            _second.Start();
            ShowDesktops();
        };
        FormClosed += (_, _) =>
        {
            _hold.Dispose();
            _reader.Dispose();
            _log.Dispose();
        };
    }

    // ------------------------------------------------------------------ layout

    private const int ContentWidth = 820;

    private static TabPage Page(string title, out FlowLayoutPanel body)
    {
        body = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            AutoScroll = true,
            Padding = new Padding(14, 12, 14, 12),
        };
        var page = new TabPage(title) { UseVisualStyleBackColor = true };
        page.Controls.Add(body);
        return page;
    }

    private static Label Note(string text, bool dim = false, float size = 9f, bool bold = false) => new()
    {
        Text = text,
        AutoSize = true,
        MaximumSize = new Size(ContentWidth, 0),
        ForeColor = dim ? SystemColors.GrayText : SystemColors.ControlText,
        Font = new Font("Segoe UI", size, bold ? FontStyle.Bold : FontStyle.Regular),
        Margin = new Padding(0, 4, 0, 8),
    };

    private static void Live(Label l, float size = 9f, bool bold = false)
    {
        l.AutoSize = true;
        l.MaximumSize = new Size(ContentWidth, 0);
        l.Font = new Font("Segoe UI", size, bold ? FontStyle.Bold : FontStyle.Regular);
        l.Margin = new Padding(0, 4, 0, 8);
    }

    private static FlowLayoutPanel Row(params Control[] items)
    {
        var row = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 2, 0, 8) };
        foreach (Control c in items)
        {
            c.Anchor = AnchorStyles.Left;
            if (c is Label or CheckBox or Button)
                c.AutoSize = true;
            row.Controls.Add(c);
        }
        return row;
    }

    private static CheckBox Check(CheckBox c, string text)
    {
        c.Text = text;
        c.AutoSize = true;
        c.Margin = new Padding(0, 4, 0, 6);
        return c;
    }

    private TabPage BuildPressure()
    {
        TabPage page = Page("1 · Pressure", out FlowLayoutPanel body);
        _graph.Size = new Size(ContentWidth, 220);
        _graph.Margin = new Padding(0, 0, 0, 6);
        Live(_live);
        _live.Text = "Touch the trackpad.";
        _threshold.Minimum = 1;
        _threshold.Maximum = 255;
        _threshold.TickFrequency = 25;
        _threshold.Value = 150;
        _threshold.Width = 380;
        _threshold.ValueChanged += (_, _) => ApplyThreshold();
        _thresholdValue.AutoSize = true;
        _clicks.Size = new Size(ContentWidth, 170);
        _clicks.Font = new Font("Consolas", 9f);
        _clicks.IntegralHeight = false;
        body.Controls.AddRange(new Control[]
        {
            Note("Do about 10 normal clicks, then about 10 firm presses: press hard in one go, as if the click were stiffer "
               + "(not a click first and then a push). Every click reads about 70–80 at the moment it clicks; a firm press "
               + "keeps rising. Set the slider between the two groups: normal clicks should say \"normal\", firm ones \"FIRM after … ms\"."),
            _graph,
            _live,
            Row(new Label { Text = "Firm press from" }, _threshold, _thresholdValue),
            Note("Clicks, newest first: peak pressure, pressure within the hold-back delay, and when it reached the firm level", bold: true),
            _clicks,
        });
        ApplyThreshold();
        return page;
    }

    private TabPage BuildHold()
    {
        TabPage page = Page("2 · Click hold-back", out FlowLayoutPanel body);
        _holdOn.CheckedChanged += (_, _) => _hold.Enabled = _holdOn.Checked;
        _delay.Minimum = 4;
        _delay.Maximum = 25;
        _delay.Value = 12;
        _delay.Width = 300;
        _delay.ValueChanged += (_, _) => ApplyDelay();
        _delayValue.AutoSize = true;
        _firmSwallows.Checked = true;
        _firmSwallows.CheckedChanged += (_, _) => _hold.FirmSwallows = _firmSwallows.Checked;
        Live(_holdStatus, 11f, bold: true);
        _holdStatus.Text = "Off. Clicks go through as usual.";
        body.Controls.AddRange(new Control[]
        {
            Note("Every left click waits a moment, so a firm press can be caught before its click goes through. "
               + "Use Windows normally for a minute (buttons, double-click a file, drag a window, select text): does it feel OK? "
               + "Then firm-press something. Untick when done; it also stops when the probe closes."),
            Check(_holdOn, "Hold every left click back"),
            Row(new Label { Text = "Delay" }, _delay, _delayValue),
            Check(_firmSwallows, "A firm press swallows its click"),
            _holdStatus,
        });
        ApplyDelay();
        return page;
    }

    private TabPage BuildBackground()
    {
        TabPage page = Page("3 · Background", out FlowLayoutPanel body);
        Live(_background, 12f, bold: true);
        body.Controls.AddRange(new Control[]
        {
            Note("Click another app so it is in front, keep the probe visible, and use the trackpad. "
               + "\"While another app was in front\" should keep rising (the counts are also in the status bar)."),
            _background,
        });
        return page;
    }

    private TabPage BuildDesktops()
    {
        TabPage page = Page("4 · Desktop loop", out FlowLayoutPanel body);
        Live(_desktopInfo, 10f, bold: true);
        _method.DropDownStyle = ComboBoxStyle.DropDownList;
        _method.Items.AddRange(new object[] { "Slide (as Windows)", "Instant" });
        _method.SelectedIndex = 0;
        _method.Width = 200;
        _loopOn.CheckedChanged += (_, _) => _log.Event($"loop on 4-finger swipe {(_loopOn.Checked ? "ON" : "OFF")}");
        var first = new Button { Text = "Jump to the first desktop in 3 s" };
        var last = new Button { Text = "Jump to the last desktop in 3 s" };
        first.Click += async (_, _) => await JumpLater(first: true);
        last.Click += async (_, _) => await JumpLater(first: false);
        Live(_desktopStatus, 11f, bold: true);
        body.Controls.AddRange(new Control[]
        {
            Note("With 3 desktops: on the last one, swipe 4 fingers once more past it; it should slide straight to the first. "
               + "From the first, the other way. Normal swipes between desktops must not jump."),
            _desktopInfo,
            Check(_loopOn, "Loop: a 4-finger swipe past the last (or first) desktop goes to the other end"),
            Row(new Label { Text = "Switch with" }, _method),
            Row(first, last),
            _desktopStatus,
        });
        return page;
    }

    private TabPage BuildScale()
    {
        TabPage page = Page("5 · Scale", out FlowLayoutPanel body);
        _scalePage = page;
        Live(_scaleLive, 28f, bold: true);
        _scaleLive.Text = "Rest one fingertip on the pad";
        Live(_scaleDetail);
        var tare = _tareButton = new Button { Text = "Zero again (tare) · F5" };
        // Clicking presses the pad, so don't zero now: wait for the resting finger to be alone and still again.
        tare.Click += (_, _) =>
        {
            _zeroed = false;
            _locked = double.NaN;
            _means.Clear();
            _log.Event("scale: zero again asked, waiting for one still finger");
        };
        _known.Minimum = 1;
        _known.Maximum = 5000;
        _known.DecimalPlaces = 1;
        _known.Value = 100;
        _known.Width = 90;
        var calibrate = _calibrateButton = new Button { Text = "Calibrate: this weight is on the pad · F6" };
        calibrate.Click += (_, _) =>
        {
            double net = _locked;
            if (_zeroed && double.IsNaN(net))
            {
                _log.Event("scale: calibration skipped, the reading is still moving (wait for the lock)");
                return;
            }
            if (!_zeroed || double.IsNaN(net) || net < 2)
            {
                _log.Event($"scale: calibration skipped, reading {net:0.0} (rest a finger, wait for 0, then put the weight on)");
                return;
            }
            _gramsPerUnit = (double)_known.Value / net;
            SaveCalibration(_gramsPerUnit);
            _log.Event($"scale: calibrated, {_known.Value} g reads {net:0.0} -> {_gramsPerUnit:0.###} g per unit (saved)");
        };
        _what.Width = 220;
        _what.PlaceholderText = "what is on it, e.g. phone 187 g";
        var record = _recordButton = new Button { Text = "Write this weighing to the log · F7" };
        record.Click += (_, _) =>
        {
            double net = _locked;
            if (_zeroed && double.IsNaN(net))
            {
                _log.Event("scale: weighing skipped, the reading is still moving (wait for the lock)");
                return;
            }
            if (!_zeroed || double.IsNaN(net))
            {
                _log.Event("scale: weighing skipped, no steady reading yet (one finger resting still)");
                return;
            }
            _log.Event($"scale: weighing \"{_what.Text}\": {net:0.0} units" + (_gramsPerUnit > 0 ? $" = {net * _gramsPerUnit:0.0} g" : "") + $" (zero {_tare:0.0}, wobble ±{Wobble(_log.Ms):0.0})");
        };
        body.Controls.AddRange(new Control[]
        {
            Note("Works like a kitchen scale, with one catch: the trackpad only measures while it feels a finger. "
               + "Rest one fingertip lightly near an edge and keep it still: the scale zeroes itself. Put the item down "
               + "beside the finger. Lifting the finger resets it, so use the keys F5, F6, F7 for the buttons: "
               + "clicking them on the trackpad would take the finger off."),
            _scaleLive,
            _scaleDetail,
            Row(tare),
            Note("Calibrate once with something of known weight (it is remembered):", bold: true),
            Row(new Label { Text = "Known weight" }, _known, new Label { Text = "g" }, calibrate),
            Note("Then weigh other things of known weight and write each one to the log, so we can check the grams:", bold: true),
            Row(_what, record),
        });
        return page;
    }

    /// <summary>F5 / F6 / F7 press the scale's buttons, so the resting finger never leaves the pad.</summary>
    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (_scalePage is { } page && page.Parent is TabControl t && t.SelectedTab == page)
        {
            Button? b = keyData switch { Keys.F5 => _tareButton, Keys.F6 => _calibrateButton, Keys.F7 => _recordButton, _ => null };
            if (b != null)
            {
                b.PerformClick();
                return true;
            }
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    private void Zero(string how)
    {
        _tare = WindowMean(_log.Ms);
        _zeroed = true;
        _locked = double.NaN;
        _log.Event($"scale: zeroed {how} at {_tare:0.0}");
    }

    private static double LoadCalibration()
    {
        using var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(ProbeKey);
        return k?.GetValue("ScaleGramsPerUnit") is string s
               && double.TryParse(s, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double v) ? v : 0;
    }

    private static void SaveCalibration(double v)
    {
        using var k = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(ProbeKey);
        k.SetValue("ScaleGramsPerUnit", v.ToString("R", System.Globalization.CultureInfo.InvariantCulture));
    }

    private void ApplyThreshold()
    {
        _graph.Threshold = _hold.Threshold = _threshold.Value;
        _thresholdValue.Text = _threshold.Value.ToString();
    }

    private void ApplyDelay()
    {
        _hold.DelayMs = _delay.Value * 10;
        _delayValue.Text = $"{_hold.DelayMs} ms";
    }

    // ------------------------------------------------------------------ input

    private void OnFrame(TouchFrame f)
    {
        bool front = Win32.IsOurWindowInFront();
        int max = 0;
        int tips = 0;
        double sumX = 0;
        foreach (TouchContact c in f.Contacts)
        {
            if (!c.Tip)
                continue;
            tips++;
            sumX += c.X;
            max = Math.Max(max, c.Pressure);
        }

        _log.Frame(f, front, max);
        _frames++;
        _framesThisSecond++;
        if (!front)
            _framesBackground++;

        long now = _log.Ms;
        _graph.Add(now, max, f.ButtonDown);
        _hold.OnPressure(max);
        TrackClick(f.ButtonDown, max, now);
        TrackSwipe(tips, tips > 0 ? sumX / tips : 0);
        int sum = 0;
        foreach (TouchContact c in f.Contacts)
            if (c.Tip)
                sum += Math.Max(c.Pressure, 0);
        _sums[_sumHead] = sum;
        _sumTimes[_sumHead] = now;
        _sumHead = (_sumHead + 1) % _sums.Length;
        _sumCount = Math.Min(_sumCount + 1, _sums.Length);
        _contactsNow = tips;
        if (tips == 1 && !f.ButtonDown)
        {
            if (_aloneSince < 0)
                _aloneSince = now;
        }
        else
            _aloneSince = -1;

        _live.Text = tips == 0
            ? "No finger."
            : $"{tips} finger(s) · pressure " + string.Join("  ", f.Contacts.Where(c => c.Tip).Select(c => c.Pressure))
              + (f.ButtonDown ? "   · button DOWN" : "");
    }

    private void TrackClick(bool down, int pressure, long now)
    {
        if (down && !_wasDown)
        {
            _clickStart = now;
            _clickPeak = _clickPeakEarly = 0;
            _clickFirmAt = -1;
        }
        if (down)
        {
            _clickPeak = Math.Max(_clickPeak, pressure);
            if (_clickFirmAt < 0 && pressure >= _threshold.Value)
                _clickFirmAt = now - _clickStart;
            if (now - _clickStart <= _hold.DelayMs)
                _clickPeakEarly = Math.Max(_clickPeakEarly, pressure);
        }
        if (!down && _wasDown)
        {
            _clickNo++;
            string kind = _clickFirmAt < 0 ? "normal"
                        : _clickFirmAt <= _hold.DelayMs ? $"FIRM after {_clickFirmAt} ms (in time)"
                        : $"firm after {_clickFirmAt} ms (too late for {_hold.DelayMs} ms)";
            string line = $"#{_clickNo,-3} peak {_clickPeak,3}   at click {_clickPeakEarly,3}   held {now - _clickStart,4} ms   {kind}";
            _clicks.Items.Insert(0, line);
            _log.Event("click " + line);
        }
        _wasDown = down;
    }

    private void TrackSwipe(int tips, double x)
    {
        if (!_swiping && tips >= 4)
        {
            _swiping = true;
            _swipeStartX = _swipeLastX = x;
            // Read at the start: Windows switches on the same swipe.
            (var ids, _swipeFromDesktop) = DesktopLoop.Read();
            _swipeDesktopCount = ids.Count;
            return;
        }
        if (_swiping && tips >= 4)
            _swipeLastX = x;
        if (_swiping && tips < 3)
        {
            _swiping = false;
            _ = AfterSwipe(_swipeLastX - _swipeStartX, _swipeFromDesktop);
        }
    }

    /// <summary>The desktop to jump to when this swipe goes past the last (or first) desktop, else -1.</summary>
    private int PastEndTarget(double dx, int from, int count)
    {
        if (!_loopOn.Checked || from < 0 || count < 2 || Math.Abs(dx) < 0.12)
            return -1;
        int direction = Math.Sign(dx) * NextSign; // +1: towards the next desktop
        return direction > 0 && from == count - 1 ? 0
             : direction < 0 && from == 0 ? count - 1
             : -1;
    }

    private async Task Jump(double dx, int from, int target, string when)
    {
        int now = DesktopLoop.Read().Current;
        if (now != from)
        {
            _log.Event($"4-finger swipe dx {dx:+0.00;-0.00} ({when}): no jump, Windows already left desktop {from + 1} (now {now + 1})");
            return;
        }
        _log.Event($"4-finger swipe dx {dx:+0.00;-0.00} past the end of {from + 1} ({when}): jumping to {target + 1}");
        _desktopStatus.Text = $"Swipe past the end: jumping to desktop {target + 1}…";
        string result = await _desktops.JumpTo(target, from, Method);
        _desktopStatus.Text = $"Loop {from + 1} → {target + 1} ({when}): {result}";
        ShowDesktops();
    }

    private DesktopLoop.Method Method => _method.SelectedIndex == 1 ? DesktopLoop.Method.InternalInstant : DesktopLoop.Method.InternalSlide;

    /// <summary>At lift-off: jump if the swipe went past the end; otherwise wait
    /// for Windows' own slide and learn its direction (which way is "next").</summary>
    private async Task AfterSwipe(double dx, int from)
    {
        int target = PastEndTarget(dx, from, _swipeDesktopCount);
        if (target >= 0)
        {
            await Jump(dx, from, target, "on lift");
            return;
        }
        await Task.Delay(700); // Windows' own slide, then the registry says where it went
        var (ids, to) = DesktopLoop.Read();
        _log.Event($"4-finger swipe dx {dx:+0.00;-0.00} (of the width): desktop {from + 1} -> {to + 1} of {ids.Count}");
        ShowDesktops();
    }

    /// <summary>The mean summed pressure over the last ScaleWindowMs.</summary>
    private double WindowMean(long now)
    {
        double total = 0;
        int n = 0;
        for (int i = 0; i < _sumCount; i++)
            if (now - _sumTimes[i] <= ScaleWindowMs)
            {
                total += _sums[i];
                n++;
            }
        return n == 0 ? 0 : total / n;
    }

    /// <summary>Half the spread of the raw frames in the window: how much the finger wobbles.</summary>
    private double Wobble(long now)
    {
        int lo = int.MaxValue, hi = int.MinValue;
        for (int i = 0; i < _sumCount; i++)
            if (now - _sumTimes[i] <= ScaleWindowMs)
            {
                lo = Math.Min(lo, _sums[i]);
                hi = Math.Max(hi, _sums[i]);
            }
        return lo > hi ? 0 : (hi - lo) / 2.0;
    }

    private string Weight(double units, string format) =>
        _gramsPerUnit > 0 ? (units * _gramsPerUnit).ToString(format) + " g" : units.ToString("0.0") + " units";

    /// <summary>10 times a second: zero itself once the resting finger is steady, then show the weight, locked
    /// once it has settled (TrackWeight does the same: a result only once the reading holds still).</summary>
    private void ShowScale()
    {
        long now = _log.Ms;
        if (_contactsNow == 0)
        {
            if (_zeroed)
                _log.Event("scale: finger lifted, reset");
            _zeroed = false;
            _locked = double.NaN;
            _means.Clear();
            _scaleLive.Text = "Rest one fingertip on the pad";
            _scaleDetail.Text = "";
            return;
        }
        double mean = WindowMean(now);
        // Clean: the whole window is one finger with the button up (no click mixed in).
        bool clean = _aloneSince >= 0 && now - _aloneSince >= ScaleWindowMs;
        if (!clean)
            _means.Clear();
        else
            _means.Enqueue((now, mean));
        while (_means.Count > 0 && now - _means.Peek().T > SteadyMs)
            _means.Dequeue();
        // Steady: a full second of clean averages, all within SteadyUnits.
        bool steady = false;
        double settled = mean;
        if (_means.Count > 0 && now - _means.Peek().T >= SteadyMs - 150)
        {
            double lo = double.MaxValue, hi = double.MinValue, total = 0;
            foreach (var (_, m) in _means)
            {
                lo = Math.Min(lo, m);
                hi = Math.Max(hi, m);
                total += m;
            }
            steady = hi - lo <= SteadyUnits;
            settled = total / _means.Count;
        }

        if (!_zeroed)
        {
            if (steady)
                Zero("automatically");
            else
                _scaleLive.Text = "Hold the finger still…";
        }
        if (_zeroed)
        {
            double net = mean - _tare;
            if (!double.IsNaN(_locked) && clean && Math.Abs(net - _locked) > LockBreak)
                _locked = double.NaN;   // the weight changed
            if (double.IsNaN(_locked) && steady)
                _locked = settled - _tare;
            if (!double.IsNaN(_locked))
                _scaleLive.Text = Weight(Math.Max(_locked, 0), "0") + "  ✓";
            else if (clean)
                _scaleLive.Text = Weight(Math.Max(net, 0), "0") + "  …";
            // during a click and just after, the screen keeps what it showed
        }
        _scaleDetail.Text = $"Reading {mean:0.0} (wobble ±{Wobble(now):0.0}) · zero {(_zeroed ? _tare.ToString("0.0") : "–")} · "
                          + $"{_contactsNow} touch(es) · "
                          + (_gramsPerUnit > 0 ? $"{_gramsPerUnit:0.###} g per unit" : "not calibrated (shows units)")
                          + " · ✓ = settled, F6 / F7 take it";
    }

    private async Task JumpLater(bool first)
    {
        for (int s = 3; s > 0; s--)
        {
            _desktopStatus.Text = $"Jumping in {s} s: switch to another desktop or app now.";
            await Task.Delay(1000);
        }
        var (ids, from) = DesktopLoop.Read();
        int target = first ? 0 : ids.Count - 1;
        string result = await _desktops.JumpTo(target, from, Method);
        _desktopStatus.Text = $"To desktop {target + 1}: {result}";
        ShowDesktops();
    }

    private void ShowDesktops()
    {
        var (ids, current) = DesktopLoop.Read();
        _desktopInfo.Text = ids.Count == 0 ? "Desktops not found in the registry."
            : $"{ids.Count} desktop(s), now on {(current >= 0 ? (current + 1).ToString() : "?")}. Fingers left = next desktop";
    }

    private void OnSecond()
    {
        _rate = (int)_framesThisSecond;
        _framesThisSecond = 0;
        _status.Text = $"Touch frames: {_frames} ({_rate}/s) · while another app was in front: {_framesBackground}";
        _background.Text = $"Frames: {_frames} in total, {_rate}/s now\n"
                         + $"While another app was in front: {_framesBackground}\n"
                         + $"Probe in front now: {(Win32.IsOurWindowInFront() ? "yes" : "no")}";
        _log.Flush();
    }
}
