using System;
using System.Runtime.InteropServices;

namespace CuttingBoard.Agent;

/// <summary>
/// The number pad (Phase 4, the Number pad page): while it is on, the trackpad is the numpad of a full-size keyboard,
/// 4 columns by 5 rows: Num Lock / * ⌫ on top, 7 8 9, 4 5 6 and 1 2 3 with − + down the right and a tall Enter beside
/// 1 2 3 and C 0 . at the bottom. Unlike a keyboard's, the tall + is split into − and +, the top right (− there) is
/// Backspace, so a number can be fixed on the pad, and the wide 0 is split into C and 0 (user 2026-12-14): C sends Esc,
/// which clears Windows' Calculator, whatever Num Lock is. Num Lock is the pad's own (the keyboard's
/// is left alone): off, the digits are Home ↑ PgUp ← → End ↓ PgDn Ins Del as printed under them. A click types the key
/// under the finger that clicked (other fingers may rest on the pad; a tap types nothing), with a light haptic tap. The trackpad may be turned a quarter to stand tall (Settings
/// NumberPadTurn): touches are read as the user sees the surface, so the keys stay upright. Turned on and off on the input thread (FirmPress: the press, the
/// tray, Auto off), with a pattern felt for each (two taps up when on, falling when off) and a pill on screen saying
/// so. All on the input thread.
/// </summary>
internal static unsafe partial class NumberPad
{
    private const ushort NumLock = 0x90, Back = 0x08, Clear = 0x1B;

    /// <summary>One key: its cells, what it types with Num Lock on, and off (0: nothing).</summary>
    private readonly record struct Key(int Row, int Col, int Rows, int Cols, ushort Vk, ushort NavVk);

    private static readonly Key[] Numpad =
    {
        new(0, 0, 1, 1, NumLock, NumLock), new(0, 1, 1, 1, 0x6F, 0x6F), new(0, 2, 1, 1, 0x6A, 0x6A), new(0, 3, 1, 1, Back, Back),
        new(1, 0, 1, 1, 0x37, 0x24), new(1, 1, 1, 1, 0x38, 0x26), new(1, 2, 1, 1, 0x39, 0x21), new(1, 3, 1, 1, 0x6D, 0x6D),
        new(2, 0, 1, 1, 0x34, 0x25), new(2, 1, 1, 1, 0x35, 0), new(2, 2, 1, 1, 0x36, 0x27), new(2, 3, 1, 1, 0x6B, 0x6B),
        new(3, 0, 1, 1, 0x31, 0x23), new(3, 1, 1, 1, 0x32, 0x28), new(3, 2, 1, 1, 0x33, 0x22), new(3, 3, 2, 1, 0x0D, 0x0D),
        new(4, 0, 1, 1, Clear, Clear), new(4, 1, 1, 1, 0x30, 0x2D), new(4, 2, 1, 1, 0x6E, 0x2E),
    };

    private const ushort Enter = 0x0D;

    private static volatile bool s_on;
    private static bool s_numLock = true;
    private static string s_feel = "Light";
    private static bool s_silent;

    /// <summary>What the last key did, so a press that turned into the off press can take it back.</summary>
    private static ushort s_lastVk;
    private static string s_position = "Bottom centre", s_hint = "", s_turn = "Wide", s_style = "Full";

    /// <summary>On now (read from the tray's thread too).</summary>
    public static bool IsOn => s_on;

    /// <summary>Auto off: idle this long turns it off (0: never).</summary>
    public static int AutoOffMs { get; private set; } = 30000;

    /// <summary>When a key was last typed, or the pad turned on.</summary>
    public static long LastUsedMs { get; private set; }

    public static void Read()
    {
        s_feel = Settings.NumberPadFeelNow;
        s_silent = Haptic.SilentClicking;
        s_turn = Settings.NumberPadTurnNow;
        AutoOffMs = Settings.Get(Settings.NumberPadAutoOff, "After 30 s idle") switch
        {
            "Never" => 0,
            "After 10 s idle" => 10000,
            "After 1 min idle" => 60000,
            _ => 30000,
        };
        s_position = Settings.NumberPadPillPlaceNow;
        s_style = Settings.NumberPadPillStyleNow;
        Pill.Colors(Settings.Get(Settings.Theme, "ink"));
        s_hint = "Hold Enter to stop";   // every way turns off the same (user 2026-12-13)
        if (s_on)
            Pill.Show(Title, Hint, -1, s_position);
        else if (Environment.GetEnvironmentVariable("CB_PILL_TEST") is { Length: > 0 } test)
        {
            // only to look at the pill (the pad stays off): CB_PILL_TEST=on or off, Num Lock's state
            s_numLock = test == "on";
            PadLog.Write($"pill test {test} at {s_position}, {s_style}");
            Pill.Show(Title, Hint, -1, s_position);
        }
    }

    public static void SetOn(bool on)
    {
        if (on == s_on)
            return;
        s_on = on;
        s_numLock = true;
        s_lastVk = 0;
        LastUsedMs = Environment.TickCount64;
        Haptic.Pulse(Settings.NumberPadDoneTapsNow(on));
        Program.ShowPadState(on);
        if (on)
            Pill.Show(Title, Hint, -1, s_position);
        else
            Pill.Hide();
    }

    /// <summary>The pointer moved (the mouse hook): with the pill By the pointer, it follows.</summary>
    public static void PointerAt(int x, int y)
    {
        if (s_position == "By the pointer")
            Pill.Follow(x, y);
    }

    /// <summary>A tick of the hold's countdown (the Hold card's Countdown).</summary>
    public static void Tick(PatternTap tap) => Haptic.Pulse(new[] { tap });

    /// <summary>The hold's progress on the pill (0-1); below 0 the hold ended without a change.</summary>
    public static void Progress(double f)
    {
        if (f < 0)
        {
            if (s_on)
                Pill.Show(Title, Hint, -1, s_position);
            else
                Pill.Hide();
            return;
        }
        Pill.Show(s_on ? "Keep holding to stop" : "Keep holding for the number pad", s_on ? "Let go to keep it on" : "Let go to cancel", f, s_position);
    }

    private static string Title => s_numLock ? "Number pad" : "Num Lock";   // the navigation keys locked in (user 2026-12-13)

    /// <summary>The pill's second line: how to stop, or with Num Lock off what the keys do now.</summary>
    private static string Hint => s_numLock ? s_hint : "Navigation keys";   // arrows, Home, End, PgUp, PgDn, Ins, Del

    /// <summary>
    /// The touch as the user sees the surface (fractions, x right, y down): turned left, the trackpad's top edge is on
    /// the user's left, so its right edge is at the top; turned right, the other way.
    /// </summary>
    public static Touch Upright(Touch t) => s_turn switch
    {
        "Turned left" => t with { X = t.Y, Y = 1 - t.X },
        "Turned right" => t with { X = 1 - t.Y, Y = t.X },
        _ => t,
    };

    /// <summary>The key covering the point (fractions of the surface): 4 columns by 5 rows, Enter two rows tall.</summary>
    private static Key At(Touch at)
    {
        at = Upright(at);
        int col = Math.Clamp((int)(at.X * 4), 0, 3), row = Math.Clamp((int)(at.Y * 5), 0, 4);
        foreach (Key k in Numpad)
            if (row >= k.Row && row < k.Row + k.Rows && col >= k.Col && col < k.Col + k.Cols)
                return k;
        return default;
    }

    /// <summary>The key's name for the log (as Num Lock is now).</summary>
    public static string Name(Touch at)
    {
        Key k = At(at);
        return (s_numLock ? k.Vk : k.NavVk) switch
        {
            NumLock => "Num", Back => "⌫", Clear => "C", Enter => "Enter", 0x6F => "/", 0x6A => "*", 0x6D => "-", 0x6B => "+", 0x6E => ".",
            >= 0x30 and <= 0x39 and var v => ((char)v).ToString(),
            0 => "none",
            var v => $"vk{v:X2}",
        };
    }

    /// <summary>The key under the finger where the press began (fractions of the surface) is typed.</summary>
    public static void Type(Touch at)
    {
        Key k = At(at);
        ushort vk = s_numLock ? k.Vk : k.NavVk;
        s_lastVk = vk;
        LastUsedMs = Environment.TickCount64;
        if (vk == NumLock)
        {
            s_numLock = !s_numLock;
            Pill.Show(Title, Hint, -1, s_position);
        }
        else if (vk != 0)
            Keys.Send(new[] { vk });
        if (vk != 0 && KeyFeel(vk) is { Length: > 0 } taps)
            Haptic.Pulse(taps);
    }

    /// <summary>The key's tap (the Typing panel's Feel per key): Enter a double tap, ⌫ a softer one, none when Off.</summary>
    private static PatternTap[] KeyFeel(ushort vk)
    {
        PatternTap tap = s_feel switch
        {
            "Off" => default,
            "Firm" => new(0, 32, 10, 8),
            _ => new(0, 20, 6, 0),
        };
        if (tap.Strength == 0)
            return Array.Empty<PatternTap>();
        if (s_silent)
            tap = tap with { Snap = 0, Thump = 0 };   // silent clicking: the key's own tap is as quiet as the click
        return vk switch
        {
            Enter => new[] { tap, tap with { At = 70 } },
            Back => new[] { tap with { Strength = tap.Strength * 7 / 10, Thump = 0 } },
            _ => new[] { tap },
        };
    }

    /// <summary>The last key repeats while held (Hold to repeat): ⌫ and the arrows (Num Lock off) only.</summary>
    public static bool LastRepeats => s_lastVk is Back or (>= 0x25 and <= 0x28);

    /// <summary>The held key again (Hold to repeat), without a tap each time.</summary>
    public static void Repeat()
    {
        if (!LastRepeats)
            return;
        LastUsedMs = Environment.TickCount64;
        Keys.Send(new[] { s_lastVk });
    }

    /// <summary>
    /// Takes the last key back when its press became the off press: a character is rubbed out (Backspace), Num Lock
    /// flips back; a move, Enter, C or Backspace can't be undone.
    /// </summary>
    public static void Untype()
    {
        ushort vk = s_lastVk;
        s_lastVk = 0;
        if (vk == NumLock)
            s_numLock = !s_numLock;
        else if (vk is >= 0x30 and <= 0x39 or 0x6A or 0x6B or 0x6D or 0x6E or 0x6F)
            Keys.Send(new[] { Back });
    }

    /// <summary>
    /// The pill (Vellum Number pad · Pill option B): a small rounded box on top of everything that never takes the focus
    /// or the clicks. Where: a corner, the middle of the top or bottom edge (above the taskbar), by the pointer, or hidden.
    /// Style: Full (the Num Lock badge, the title and the hint), Compact (badge and title) or Badge. The badge says Num
    /// Lock at a glance: NUM on the accent while numbers type, the arrows on amber while it's off. While a hold counts
    /// the pill is Full, with a bar filling.
    /// </summary>
    private static class Pill
    {
        private const string Class = "CuttingBoard.Agent.Pill";
        private static IntPtr s_hwnd;
        private static string s_title = "", s_sub = "", s_drawn = "Full";
        private static double s_fill = -1;
        private static int s_w, s_h;

        // the theme's colours (0xRRGGBB), kept in step with the app's Themes.All: tile, edge, text, dim, accent, onaccent, warn
        private static uint s_tile = 0x202021, s_edge = 0x6A6A6A, s_text = 0xF5F5F5, s_dim = 0x9A9A9C, s_accent = 0xF5F5F5, s_onAccent = 0x0B0B0C, s_warn = 0xF2994A;

        public static void Colors(string theme)
        {
            string[] c = theme switch
            {
                "oak" or "wood" => new[] { "F6ECDC", "7A5A38", "33271E", "624C38", "7B4B22", "FFFFFF", "7E3F00" },
                "aluminium" => new[] { "F6F7F8", "818386", "15181C", "4E5661", "1D5FA6", "FFFFFF", "984C00" },
                "night" or "maple" => new[] { "2E2529", "7E7076", "F5E9DC", "B3A29A", "EDB57C", "2A1B10", "F0B44C" },
                "tomato" or "board" or "paper" => new[] { "FBF8F3", "77624C", "2E2826", "65574C", "B93A2B", "FFFFFF", "8A4500" },
                _ => new[] { "202021", "6A6A6A", "F5F5F5", "9A9A9C", "F5F5F5", "0B0B0C", "F2994A" },
            };
            (s_tile, s_edge, s_text, s_dim, s_accent, s_onAccent, s_warn) = (Hex(c[0]), Hex(c[1]), Hex(c[2]), Hex(c[3]), Hex(c[4]), Hex(c[5]), Hex(c[6]));
        }

        private static uint Hex(string h) => Convert.ToUInt32(h, 16);

        private const uint OffAmber = 0xFFB300, OffInk = 0x1A1A1A;   // Num Lock off's badge

        public static void Show(string title, string sub, double fill, string place)
        {
            if (place == "Hidden")
            {
                Hide();
                return;
            }
            (s_title, s_sub, s_fill) = (title, sub, fill);
            s_drawn = fill >= 0 ? "Full" : s_style;
            if (s_hwnd == IntPtr.Zero && !Create())
                return;
            uint dpi = Native.GetDpiForSystem();
            // as wide as its words (no empty space after them, user 2026-12-13): the badge, then the longer line
            int w = s_drawn switch
            {
                "Badge" => Scale(56, dpi),
                "Compact" => Scale(7 + 44 + 8 + 16, dpi) + Measure(s_title, 12, 600, dpi),
                _ => Math.Max(Scale(14 + 44 + 10 + 22, dpi) + Math.Max(Measure(s_title, 13, 600, dpi), Measure(s_sub, 11, 400, dpi)), fill >= 0 ? Scale(240, dpi) : 0),
            };
            int h = Scale(s_drawn == "Full" ? 52 : 34, dpi), m = Scale(16, dpi);

            // the work area of the screen the pointer is on (By the pointer), else of the main screen
            Native.PT at;
            Native.GetCursorPos(&at);
            Native.RECT work;
            Native.SystemParametersInfo(Native.SPI_GETWORKAREA, 0, &work, 0);
            int left = work.left + m, centre = work.left + (work.right - work.left - w) / 2, right = work.right - w - m;
            int top = work.top + m, bottom = work.bottom - h - m;
            var (x, y) = place switch
            {
                "Top left" => (left, top),
                "Top centre" => (centre, top),
                "Top right" => (right, top),
                "Bottom left" => (left, bottom),
                "Bottom right" => (right, bottom),
                "By the pointer" => NearPointer(at.X, at.Y, w, h),
                _ => (centre, bottom),
            };
            Draw(x, y, w, h, dpi);
        }

        public static void Hide()
        {
            if (s_hwnd != IntPtr.Zero)
                Native.ShowWindow(s_hwnd, Native.SW_HIDE);
        }

        /// <summary>By the pointer: the pill moves along with it, below and right, kept on the screen the pointer is on;
        /// only the place changes (no redraw), and asynchronously, as this runs in the mouse hook.</summary>
        public static void Follow(int px, int py)
        {
            if (s_hwnd == IntPtr.Zero || !Native.IsWindowVisible(s_hwnd))
                return;
            Native.RECT r;
            Native.GetWindowRect(s_hwnd, &r);
            var (x, y) = NearPointer(px, py, r.right - r.left, r.bottom - r.top);
            if (x != r.left || y != r.top)
                Native.SetWindowPos(s_hwnd, Native.HWND_TOPMOST, x, y, 0, 0, Native.SWP_NOACTIVATE | Native.SWP_NOSIZE | Native.SWP_ASYNCWINDOWPOS);
        }

        private static (int X, int Y) NearPointer(int px, int py, int w, int h)
        {
            uint dpi = Native.GetDpiForSystem();
            var at = new Native.PT { X = px, Y = py };
            Native.MONITORINFO mi = new() { cbSize = (uint)sizeof(Native.MONITORINFO) };
            Native.RECT work;
            if (Native.GetMonitorInfo(Native.MonitorFromPoint(at, 2), &mi))
                work = mi.rcWork;
            else
                Native.SystemParametersInfo(Native.SPI_GETWORKAREA, 0, &work, 0);
            return (Math.Clamp(px + Scale(18, dpi), work.left, work.right - w), Math.Clamp(py + Scale(22, dpi), work.top, work.bottom - h));
        }

        private static int Scale(int v, uint dpi) => (int)Math.Round(v * dpi / 96.0);

        private static IntPtr Font(int px, int weight, uint dpi) =>
            Native.CreateFont(-Scale(px, dpi), 0, 0, 0, weight, 0, 0, 0, 1, 0, 0, Native.ANTIALIASED_QUALITY, 0, "Segoe UI Variable Text");

        /// <summary>How wide the words are drawn in Segoe UI Variable at that size and weight.</summary>
        private static int Measure(string text, int px, int weight, uint dpi)
        {
            IntPtr dc = Native.GetDC(IntPtr.Zero), f = Font(px, weight, dpi), old = Native.SelectObject(dc, f);
            Native.SIZE size;
            Native.GetTextExtentPoint32(dc, text, text.Length, &size);
            Native.SelectObject(dc, old);
            Native.DeleteObject(f);
            Native.ReleaseDC(IntPtr.Zero, dc);
            return size.cx;
        }

        private static bool Create()
        {
            IntPtr instance = Native.GetModuleHandle(null);
            fixed (char* cls = Class)
            {
                Native.WNDCLASSEXW wc = new()
                {
                    cbSize = (uint)sizeof(Native.WNDCLASSEXW),
                    lpfnWndProc = &WndProc,
                    hInstance = instance,
                    lpszClassName = cls,
                };
                Native.RegisterClassEx(&wc);
                s_hwnd = Native.CreateWindowEx(Native.WS_EX_TOOLWINDOW | Native.WS_EX_TOPMOST | Native.WS_EX_LAYERED | Native.WS_EX_TRANSPARENT | Native.WS_EX_NOACTIVATE,
                    cls, cls, Native.WS_POPUP, 0, 0, 0, 0, IntPtr.Zero, IntPtr.Zero, instance, IntPtr.Zero);
            }
            return s_hwnd != IntPtr.Zero;
        }

        [UnmanagedCallersOnly]
        private static IntPtr WndProc(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam) => Native.DefWindowProc(hwnd, msg, wParam, lParam);

        // ---------------------------------------------------------------- drawing: smooth edges, per-pixel alpha
        // (the window used to be cut by a region and filled with GDI, so its rounding was jagged, user 2026-12-13)

        private static float[] s_px = Array.Empty<float>();   // premultiplied r, g, b, a, 0..1

        private static void Draw(int x, int y, int w, int h, uint dpi)
        {
            (s_w, s_h) = (w, h);
            s_px = new float[w * h * 4];
            float k = dpi / 96f;
            float r = s_drawn == "Badge" ? 12 * k : h / 2f;
            FillRound(0, 0, w, h, r, s_tile, 1);   // opaque, so the words can be drawn with ClearType on it
            StrokeRound(0.5f, 0.5f, w - 1, h - 1, r - 0.5f, 1, s_edge, 1);   // the frame (user 2026-12-13)

            float bx = s_drawn switch { "Badge" => (w - 44 * k) / 2, "Compact" => 7 * k, _ => 14 * k };
            float by = (h - 24 * k) / 2 - (s_fill >= 0 ? 2 * k : 0);
            Badge(bx, by, k, dpi);
            if (s_drawn == "Compact")
                Text(s_title, 12, 600, s_text, (int)(59 * k), 0, w, h, dpi);
            else if (s_drawn == "Full")
            {
                int up = s_fill >= 0 ? (int)(2 * k) : 0;
                Text(s_title, 13, 600, s_text, (int)(68 * k), (int)(8 * k) - up, w, (int)(27 * k) - up, dpi);
                Text(s_sub, 11, 400, s_dim, (int)(68 * k), (int)(26 * k) - up, w, (int)(44 * k) - up, dpi);
            }
            if (s_fill >= 0)
            {
                float x0 = 26 * k, x1 = w - 26 * k, ty = h - 7 * k, th = 3 * k;
                FillRound(x0, ty, x1 - x0, th, th / 2, s_edge, 1);
                FillRound(x0, ty, (x1 - x0) * (float)Math.Clamp(s_fill, 0, 1), th, th / 2, s_accent, 1);
            }
            Present(x, y);
        }

        /// <summary>Num Lock's badge, 44 × 24: NUM on the accent, or crisp arrows (left, right, up, down) on amber.</summary>
        private static void Badge(float x, float y, float k, uint dpi)
        {
            bool on = s_numLock;
            float bw = 44 * k, bh = 24 * k;
            // off: solid amber with near-black arrows, the black-on-amber pairing (Material's Amber 600, made for black
            // on it, about 11:1); the same in every theme (user 2026-12-13: the tint looked made up)
            FillRound(x, y, bw, bh, 7 * k, on ? s_accent : OffAmber, 1);
            if (on)
            {
                Text("Num", 14, 700, s_onAccent, (int)x, (int)y, (int)(x + bw), (int)(y + bh), dpi, centre: true, clearType: false);
                return;
            }
            // the arrow keys: ▲ over ▼, ◀ and ▶ either side at the middle (user 2026-12-13), each a solid head apart from the others (a cross with
            // arrowheads, or four heads round a point, ran together into a diamond at this size, user 2026-12-13)
            float cx = MathF.Round(x + bw / 2), cy = MathF.Round(y + bh / 2), step = MathF.Round(11 * k), hw = 4.5f * k, hh = 3f * k;   // 9 wide, 6 deep (user 2026-12-13: a bit bigger)
            float row1 = cy - MathF.Round(6 * k), row2 = cy + MathF.Round(6 * k);   // ▲ and ▼ 6 px apart
            foreach (var (ox, oy, dx, dy) in new[] { (cx, row1, 0, -1), (cx - step, cy, -1, 0), (cx, row2, 0, 1), (cx + step, cy, 1, 0) })
            {
                // centred on (ox, oy): the tip hh out along (dx, dy), the base hh back, hw wide each side
                float tx = ox + dx * hh, ty = oy + dy * hh, bx0 = ox - dx * hh - dy * hw, by0 = oy - dy * hh - dx * hw,
                    bx1 = ox - dx * hh + dy * hw, by1 = oy - dy * hh + dx * hw;
                Paint(ox - 7 * k, oy - 7 * k, ox + 7 * k, oy + 7 * k, OffInk, 1, (px, py) => Triangle(px, py, tx, ty, bx0, by0, bx1, by1));
            }
        }

        /// <summary>Signed distance to a triangle (negative inside).</summary>
        private static float Triangle(float px, float py, float ax, float ay, float bx, float by, float cx, float cy)
        {
            float d = MathF.Min(Segment(px, py, ax, ay, bx, by), MathF.Min(Segment(px, py, bx, by, cx, cy), Segment(px, py, cx, cy, ax, ay)));
            float c1 = (bx - ax) * (py - ay) - (by - ay) * (px - ax), c2 = (cx - bx) * (py - by) - (cy - by) * (px - bx), c3 = (ax - cx) * (py - cy) - (ay - cy) * (px - cx);
            bool inside = (c1 >= 0 && c2 >= 0 && c3 >= 0) || (c1 <= 0 && c2 <= 0 && c3 <= 0);
            return inside ? -d : d;
        }

        private static void FillRound(float x, float y, float w, float h, float r, uint rgb, float op)
        {
            if (w <= 0 || h <= 0)
                return;
            float cx = x + w / 2, cy = y + h / 2;
            r = MathF.Min(r, MathF.Min(w, h) / 2);
            Paint(x - 1, y - 1, x + w + 1, y + h + 1, rgb, op, (px, py) => RoundRect(px - cx, py - cy, w / 2, h / 2, r));
        }

        private static void StrokeRound(float x, float y, float w, float h, float r, float sw, uint rgb, float op)
        {
            float cx = x + w / 2, cy = y + h / 2;
            r = MathF.Min(r, MathF.Min(w, h) / 2);
            Paint(x - 2, y - 2, x + w + 2, y + h + 2, rgb, op, (px, py) => MathF.Abs(RoundRect(px - cx, py - cy, w / 2, h / 2, r)) - sw / 2);
        }

        private static void Paint(float x0, float y0, float x1, float y1, uint rgb, float op, Func<float, float, float> distance)
        {
            for (int y = Math.Max(0, (int)y0); y < Math.Min(s_h, (int)MathF.Ceiling(y1)); y++)
                for (int x = Math.Max(0, (int)x0); x < Math.Min(s_w, (int)MathF.Ceiling(x1)); x++)
                {
                    float cov = Math.Clamp(0.5f - distance(x + 0.5f, y + 0.5f), 0, 1);
                    if (cov > 0)
                        Blend(x, y, rgb, cov * op);
                }
        }

        private static void Blend(int x, int y, uint rgb, float a)
        {
            int i = (y * s_w + x) * 4;
            float r = ((rgb >> 16) & 0xFF) / 255f, g = ((rgb >> 8) & 0xFF) / 255f, b = (rgb & 0xFF) / 255f;
            s_px[i] = r * a + s_px[i] * (1 - a);
            s_px[i + 1] = g * a + s_px[i + 1] * (1 - a);
            s_px[i + 2] = b * a + s_px[i + 2] * (1 - a);
            s_px[i + 3] = a + s_px[i + 3] * (1 - a);
        }

        private static float RoundRect(float px, float py, float hw, float hh, float r)
        {
            float qx = MathF.Abs(px) - hw + r, qy = MathF.Abs(py) - hh + r;
            return MathF.Sqrt(MathF.Max(qx, 0) * MathF.Max(qx, 0) + MathF.Max(qy, 0) * MathF.Max(qy, 0)) + MathF.Min(MathF.Max(qx, qy), 0) - r;
        }

        private static float Segment(float px, float py, float ax, float ay, float bx, float by)
        {
            float vx = bx - ax, vy = by - ay, wx = px - ax, wy = py - ay;
            float t = Math.Clamp((wx * vx + wy * vy) / (vx * vx + vy * vy), 0, 1);
            float dx = wx - vx * t, dy = wy - vy * t;
            return MathF.Sqrt(dx * dx + dy * dy);
        }

        /// <summary>
        /// Words drawn by GDI with ClearType on the pill's own colours under them (they sit on opaque parts: the pill's body
        /// or the badge), then copied back, so they are as sharp as any Windows text (the grey-coverage way blurred them).
        /// </summary>
        private static void Text(string text, int px, int weight, uint rgb, int l, int t, int r, int b, uint dpi, bool centre = false, bool clearType = true)
        {
            IntPtr dc = Native.CreateCompatibleDC(IntPtr.Zero);
            Native.BITMAPINFOHEADER bmi = new() { biSize = (uint)sizeof(Native.BITMAPINFOHEADER), biWidth = s_w, biHeight = -s_h, biPlanes = 1, biBitCount = 32 };
            void* raw;
            IntPtr bmp = Native.CreateDIBSection(dc, &bmi, Native.DIB_RGB_COLORS, &raw, IntPtr.Zero, 0);
            uint* p = (uint*)raw;
            for (int i = 0; i < s_w * s_h; i++)
            {
                float a = s_px[i * 4 + 3];
                uint R = 0, G = 0, B = 0;
                if (a > 0)
                {
                    R = (uint)MathF.Round(Math.Clamp(s_px[i * 4] / a, 0, 1) * 255);
                    G = (uint)MathF.Round(Math.Clamp(s_px[i * 4 + 1] / a, 0, 1) * 255);
                    B = (uint)MathF.Round(Math.Clamp(s_px[i * 4 + 2] / a, 0, 1) * 255);
                }
                p[i] = (R << 16) | (G << 8) | B;
            }
            IntPtr oldBmp = Native.SelectObject(dc, bmp);
            IntPtr f = Native.CreateFont(-Scale(px, dpi), 0, 0, 0, weight, 0, 0, 0, 1, 0, 0,
                clearType ? Native.CLEARTYPE_QUALITY : Native.ANTIALIASED_QUALITY, 0, "Segoe UI Variable Text");   // on a light badge, greyscale: no colour fringes
            IntPtr oldFont = Native.SelectObject(dc, f);
            Native.SetBkMode(dc, Native.TRANSPARENT);
            Native.SetTextColor(dc, ((rgb & 0xFF) << 16) | (rgb & 0xFF00) | ((rgb >> 16) & 0xFF));   // COLORREF is 0x00BBGGRR
            var rect = new Native.RECT { left = l, top = t, right = r, bottom = b };
            Native.DrawText(dc, text, -1, &rect, Native.DT_SINGLELINE | Native.DT_VCENTER | Native.DT_NOPREFIX | (centre ? Native.DT_CENTER : 0));
            Native.GdiFlush();
            for (int y = Math.Max(0, t); y < Math.Min(s_h, b); y++)
                for (int x = Math.Max(0, l); x < Math.Min(s_w, r); x++)
                {
                    int i = y * s_w + x;
                    float a = s_px[i * 4 + 3];
                    if (a < 0.99f)
                        continue;   // only on the opaque parts
                    uint v = p[i];
                    s_px[i * 4] = ((v >> 16) & 0xFF) / 255f;
                    s_px[i * 4 + 1] = ((v >> 8) & 0xFF) / 255f;
                    s_px[i * 4 + 2] = (v & 0xFF) / 255f;
                }
            Native.SelectObject(dc, oldFont);
            Native.DeleteObject(f);
            Native.SelectObject(dc, oldBmp);
            Native.DeleteObject(bmp);
            Native.DeleteDC(dc);
        }

        /// <summary>The picture to the window, with its alpha (UpdateLayeredWindow), on top, not taking the focus.</summary>
        private static void Present(int x, int y)
        {
            IntPtr screen = Native.GetDC(IntPtr.Zero), dc = Native.CreateCompatibleDC(screen);
            Native.BITMAPINFOHEADER bmi = new() { biSize = (uint)sizeof(Native.BITMAPINFOHEADER), biWidth = s_w, biHeight = -s_h, biPlanes = 1, biBitCount = 32 };
            void* raw;
            IntPtr bmp = Native.CreateDIBSection(dc, &bmi, Native.DIB_RGB_COLORS, &raw, IntPtr.Zero, 0);
            uint* p = (uint*)raw;
            for (int i = 0; i < s_w * s_h; i++)
            {
                uint A = (uint)MathF.Round(Math.Clamp(s_px[i * 4 + 3], 0, 1) * 255), R = (uint)MathF.Round(Math.Clamp(s_px[i * 4], 0, 1) * 255),
                    G = (uint)MathF.Round(Math.Clamp(s_px[i * 4 + 1], 0, 1) * 255), B = (uint)MathF.Round(Math.Clamp(s_px[i * 4 + 2], 0, 1) * 255);
                p[i] = (A << 24) | (R << 16) | (G << 8) | B;   // premultiplied, as UpdateLayeredWindow wants
            }
            IntPtr old = Native.SelectObject(dc, bmp);
            var dst = new Native.PT { X = x, Y = y };
            var src = new Native.PT();
            var size = new Native.SIZE { cx = s_w, cy = s_h };
            var blend = new Native.BLENDFUNCTION { BlendOp = 0, SourceConstantAlpha = 255, AlphaFormat = 1 };
            bool ok = Native.UpdateLayeredWindow(s_hwnd, screen, &dst, &size, dc, &src, 0, &blend, 2);
            if (!ok)
                PadLog.Write($"pill: UpdateLayeredWindow failed ({Marshal.GetLastPInvokeError()}), {s_w}x{s_h} at {x},{y}");
            Native.SelectObject(dc, old);
            Native.DeleteObject(bmp);
            Native.DeleteDC(dc);
            Native.ReleaseDC(IntPtr.Zero, screen);
            Native.SetWindowPos(s_hwnd, Native.HWND_TOPMOST, 0, 0, 0, 0, Native.SWP_NOACTIVATE | Native.SWP_NOSIZE | Native.SWP_NOMOVE | Native.SWP_SHOWWINDOW);
        }
    }
}

internal static unsafe partial class Native
{
    public const uint WS_EX_TOPMOST = 0x00000008, WS_EX_TRANSPARENT = 0x00000020, WS_EX_LAYERED = 0x00080000, WS_EX_NOACTIVATE = 0x08000000;
    public const uint LWA_ALPHA = 0x2, SPI_GETWORKAREA = 0x0030;
    public const uint SWP_NOACTIVATE = 0x0010, SWP_SHOWWINDOW = 0x0040;
    public const int SW_HIDE = 0;
    public const uint WM_PAINT = 0x000F, WM_ERASEBKGND = 0x0014;
    public static readonly IntPtr HWND_TOPMOST = -1;
    public const int NULL_PEN = 8;
    public const uint CLEARTYPE_QUALITY = 5;
    public const uint SWP_NOSIZE = 0x0001, SWP_NOMOVE = 0x0002, SWP_ASYNCWINDOWPOS = 0x4000, DT_NOPREFIX = 0x800;

    [StructLayout(LayoutKind.Sequential)]
    public struct BLENDFUNCTION
    {
        public byte BlendOp, BlendFlags, SourceConstantAlpha, AlphaFormat;
    }

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool UpdateLayeredWindow(IntPtr hwnd, IntPtr dst, PT* ptDst, SIZE* size, IntPtr src, PT* ptSrc, uint key, BLENDFUNCTION* blend, uint flags);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool IsWindowVisible(IntPtr hwnd);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool GetWindowRect(IntPtr hwnd, RECT* rect);

    [StructLayout(LayoutKind.Sequential)]
    public struct SIZE
    {
        public int cx, cy;
    }

    [LibraryImport("user32.dll")]
    public static partial IntPtr GetDC(IntPtr hwnd);

    [LibraryImport("user32.dll")]
    public static partial int ReleaseDC(IntPtr hwnd, IntPtr dc);

    [LibraryImport("gdi32.dll", EntryPoint = "GetTextExtentPoint32W", StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool GetTextExtentPoint32(IntPtr dc, string text, int count, SIZE* size);

    [StructLayout(LayoutKind.Sequential)]
    public struct PT
    {
        public int X, Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct MONITORINFO
    {
        public uint cbSize;
        public RECT rcMonitor, rcWork;
        public uint dwFlags;
    }

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool GetCursorPos(PT* pt);

    [LibraryImport("user32.dll")]
    public static partial IntPtr MonitorFromPoint(PT pt, uint flags);

    [LibraryImport("user32.dll", EntryPoint = "GetMonitorInfoW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool GetMonitorInfo(IntPtr monitor, MONITORINFO* info);

    [LibraryImport("gdi32.dll")]
    public static partial IntPtr GetStockObject(int obj);

    [LibraryImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool RoundRect(IntPtr hdc, int left, int top, int right, int bottom, int w, int h);

    [StructLayout(LayoutKind.Sequential)]
    public struct PAINTSTRUCT
    {
        public IntPtr hdc;
        public int fErase;
        public RECT rcPaint;
        public int fRestore, fIncUpdate;
        public fixed byte rgbReserved[32];
    }

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool SetLayeredWindowAttributes(IntPtr hwnd, uint key, byte alpha, uint flags);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int w, int h, uint flags);

    [LibraryImport("user32.dll")]
    public static partial int SetWindowRgn(IntPtr hwnd, IntPtr rgn, [MarshalAs(UnmanagedType.Bool)] bool redraw);

    [LibraryImport("gdi32.dll")]
    public static partial IntPtr CreateRoundRectRgn(int x1, int y1, int x2, int y2, int w, int h);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool InvalidateRect(IntPtr hwnd, RECT* rect, [MarshalAs(UnmanagedType.Bool)] bool erase);

    [LibraryImport("user32.dll", EntryPoint = "SystemParametersInfoW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool SystemParametersInfo(uint action, uint param, void* value, uint winIni);

    [LibraryImport("user32.dll")]
    public static partial IntPtr BeginPaint(IntPtr hwnd, PAINTSTRUCT* ps);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool EndPaint(IntPtr hwnd, PAINTSTRUCT* ps);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool GetClientRect(IntPtr hwnd, RECT* rect);

    [LibraryImport("user32.dll")]
    public static partial int FillRect(IntPtr hdc, RECT* rect, IntPtr brush);

    [LibraryImport("gdi32.dll")]
    public static partial IntPtr CreateSolidBrush(uint color);
}
