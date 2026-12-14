using System;
using System.Runtime.InteropServices;

namespace CuttingBoard.Agent;

/// <summary>
/// Firm Press, then Draw (Vellum Gestures · Press, then draw): after a firm press CuttingBoard listens for a gesture for a
/// moment. Its pill ("Draw a gesture", a line that shrinks as the time runs out) takes the front meanwhile, so Windows lets
/// it hold Windows' own 3-, 4- and 5-finger gestures (TouchpadGesturesController only answers the app in front: tested
/// on the trackpad 2026-12-14), and keys come to it (any key ends listening). When it ends the front goes back to the
/// window that had it. Runs on the input thread.
/// </summary>
internal static unsafe partial class Listen
{
    public static bool On { get; private set; }
    private static IntPtr s_pill, s_before, s_controller;

    /// <summary>Where the pill shows (Settings.NumberPadPillPlaces, as the number pad's); Hidden: no pill, the front is still taken.</summary>
    public static string Place = "By the pointer";
    private static bool s_noController;

    /// <summary>The window that was in front as the press began (it gets the front back).</summary>
    public static IntPtr Before => s_before;

    /// <summary>The pill is up (the firm press has been let go).</summary>
    public static bool Shown { get; private set; }

    /// <summary>Starts listening, as the press turns firm: nothing shows yet.</summary>
    public static void Start(IntPtr notify)
    {
        if (On)
            return;
        On = true;
        Shown = false;
        s_notify = notify;
        IntPtr front = Launcher.GetForegroundWindow();
        s_before = front != s_pill ? front : s_before;
    }

    /// <summary>The firm press let go (user 2026-12-14): the pill by the pointer, in front, Windows' gestures held.</summary>
    public static void Show()
    {
        if (!On || Shown)
            return;
        Shown = true;
        s_dpi = Launcher.CursorDpi();   // the monitor it shows on, not the main one (125 % and 100 % side by side)
        int moves = 1;
        Native.SystemParametersInfo(0x1042, 0, &moves, 0);   // SPI_GETCLIENTAREAANIMATION: Windows' Animation effects
        s_drawMs = moves != 0 ? Environment.TickCount64 : 0;
        Draw(1);
        Launcher.ToFront(s_pill);
        Claim(true);
    }

    /// <summary>Done: Windows' gestures back, the pill gone, the front back where it was.</summary>
    public static void Stop()
    {
        if (!On)
            return;
        On = false;
        bool shown = Shown;
        Shown = false;
        if (!shown)
            return;   // ended before the press was let go: the front never moved
        Claim(false);
        if (s_pill != IntPtr.Zero)
            Native.ShowWindow(s_pill, Native.SW_HIDE);
        if (s_before != IntPtr.Zero && IsWindow(s_before) != 0)
            Launcher.ToFront(s_before);
        s_before = IntPtr.Zero;
    }

    /// <summary>The time left, 1 to 0: the line in the pill.</summary>
    public static void Progress(double left)
    {
        if (Shown)
            Draw(left);
    }

    // ---------------------------------------------------------------- Windows' gestures

    private static void Claim(bool on)
    {
        IntPtr c = Controller();
        if (c == IntPtr.Zero)
            return;
        void** vt = *(void***)c;
        if (on)
            ((delegate* unmanaged[Stdcall]<IntPtr, uint, int>)vt[9])(c, 63);   // put_SupportedGestures: 3/4/5-finger, all
        ((delegate* unmanaged[Stdcall]<IntPtr, byte, int>)vt[7])(c, on ? (byte)1 : (byte)0);   // put_Enabled
    }

    /// <summary>Windows.UI.Input.TouchpadGesturesController for this process (as the settings app's TouchpadGestures).</summary>
    private static IntPtr Controller()
    {
        if (s_controller != IntPtr.Zero || s_noController)
            return s_controller;
        s_noController = true;
        RoInitialize(1);   // multithreaded; already set up: fine
        const string name = "Windows.UI.Input.TouchpadGesturesController";
        if (WindowsCreateString(name, name.Length, out IntPtr h) < 0)
            return IntPtr.Zero;
        try
        {
            Guid iid = new("207ef171-1a73-51cd-a694-8840e09dbafa");
            if (RoGetActivationFactory(h, &iid, out IntPtr st) < 0 || st == IntPtr.Zero)
                return IntPtr.Zero;
            void** vt = *(void***)st;
            byte ok;
            IntPtr c;
            if (((delegate* unmanaged[Stdcall]<IntPtr, byte*, int>)vt[6])(st, &ok) >= 0 && ok != 0
                && ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr*, int>)vt[7])(st, &c) >= 0)
            {
                s_controller = c;
                s_noController = false;
            }
            ((delegate* unmanaged[Stdcall]<IntPtr, uint>)vt[2])(st);
            return s_controller;
        }
        finally
        {
            WindowsDeleteString(h);
        }
    }

    // ---------------------------------------------------------------- the pill

    private const string Class = "CuttingBoard.Agent.Listen";
    private static IntPtr s_notify;
    /// <summary>The message posted to the input thread's window when a key ends it.</summary>
    public const uint WmKey = Native.WM_APP + 10;

    private static float[] s_px = Array.Empty<float>();
    private static int s_w, s_h, s_x, s_y;
    private static uint s_tile = 0x202021, s_edge = 0x6A6A6A, s_text = 0xF5F5F5, s_accent = 0xF5F5F5, s_track = 0x464647;

    /// <summary>The theme's colours (tile, edge, text, accent, divider), as the number pad's pill.</summary>
    public static void Colors(string theme)
    {
        string[] c = theme switch
        {
            "graphite" => new[] { "242527", "6D6E70", "E8E9EB", "4F70A8", "48494B" },
            "aluminium" => new[] { "F6F7F8", "818386", "15181C", "1D5FA6", "BEC0C2" },
            "maple" => new[] { "28241F", "726D66", "EFE8DF", "C98A4B", "4D4842" },
            "paper" => new[] { "FEFEFD", "898887", "1C1B19", "2D5B8A", "C6C5C4" },
            _ => new[] { "202021", "6A6A6A", "F5F5F5", "F5F5F5", "464647" },
        };
        (s_tile, s_edge, s_text, s_accent, s_track) = (Hex(c[0]), Hex(c[1]), Hex(c[2]), Hex(c[3]), Hex(c[4]));
    }

    private static uint Hex(string h) => Convert.ToUInt32(h, 16);

    private static bool Create()
    {
        if (s_pill != IntPtr.Zero)
            return true;
        IntPtr instance = Native.GetModuleHandle(null);
        fixed (char* cls = Class)
        {
            Native.WNDCLASSEXW wc = new() { cbSize = (uint)sizeof(Native.WNDCLASSEXW), lpfnWndProc = &WndProc, hInstance = instance, lpszClassName = cls };
            Native.RegisterClassEx(&wc);
            // it takes the front (so Windows' gestures can be held), so no WS_EX_NOACTIVATE; clicks go through it
            s_pill = Native.CreateWindowEx(Native.WS_EX_TOOLWINDOW | Native.WS_EX_TOPMOST | Native.WS_EX_LAYERED | Native.WS_EX_TRANSPARENT,
                cls, cls, Native.WS_POPUP, 0, 0, 0, 0, IntPtr.Zero, IntPtr.Zero, instance, IntPtr.Zero);
        }
        return s_pill != IntPtr.Zero;
    }

    [UnmanagedCallersOnly]
    private static IntPtr WndProc(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam)
    {
        if (msg is 0x0100 or 0x0104 && On && s_notify != IntPtr.Zero)   // WM_KEYDOWN, WM_SYSKEYDOWN: any key ends it
        {
            Native.PostMessage(s_notify, WmKey, wParam, IntPtr.Zero);
            return IntPtr.Zero;
        }
        return Native.DefWindowProc(hwnd, msg, wParam, lParam);
    }

    private static int Scale(int v, uint dpi) => (int)Math.Round(v * dpi / 96.0);

    // ---- its layout, at 100 % (user 2026-12-14): two columns, as the number pad's pill. The icon stands on the left;
    // beside it the words over the time left, both from the same left edge to the same right edge. 12 clear above the
    // capitals and under the line; 16 before the icon, 20 after the words (a round end beside letters wants a little more)
    private const int High = 44, IconLeft = 16, Gap = 12, RightPad = 20;
    private const float IconScale = 1.2f, IconWide = 19.55f * IconScale;   // its ink: 19.55 of its 20
    private const float ColumnLeft = IconLeft + IconWide + Gap, Bearing = 1.2f;   // the D starts this far into its own room
    private const float LineMiddle = 30.5f;

    // what doesn't change while it is up (the frame, the words, the line's track), drawn once
    private static float[] s_still = Array.Empty<float>();

    /// <summary>The pill: a finger drawing a line (<see cref="Icon"/>), "Draw a gesture", under it the time left (<see cref="TimeLeft"/>).</summary>
    private static void Draw(double left)
    {
        if (!Create())
            return;
        uint dpi = s_dpi;
        float k = dpi / 96f;
        const string words = "Draw a gesture";
        bool hidden = Place == "Hidden";
        int w = hidden ? 1 : (int)MathF.Round((ColumnLeft - Bearing + RightPad) * k) + Measure(words, 13, 600, dpi), h = hidden ? 1 : Scale(High, dpi);
        bool fresh = w != s_w || h != s_h || !Native.IsWindowVisible(s_pill);
        if (fresh)
        {
            // placed once, on the screen the pointer is on (the pointer stays still while listening)
            Native.PT at;
            Native.GetCursorPos(&at);
            Native.MONITORINFO mi = new() { cbSize = (uint)sizeof(Native.MONITORINFO) };
            Native.RECT work = default;
            if (Native.GetMonitorInfo(Native.MonitorFromPoint(at, 2), &mi))
                work = mi.rcWork;
            int m = Scale(16, dpi), l0 = work.left + m, r0 = work.right - w - m, centre = work.left + (work.right - work.left - w) / 2;
            int top = work.top + m, bottom = work.bottom - h - m;
            (s_x, s_y) = Place switch
            {
                "Top left" => (l0, top),
                "Top centre" => (centre, top),
                "Top right" => (r0, top),
                "Bottom left" => (l0, bottom),
                "Bottom centre" => (centre, bottom),
                "Bottom right" => (r0, bottom),
                _ => (Math.Clamp(at.X + Scale(18, dpi), work.left, work.right - w), Math.Clamp(at.Y + Scale(22, dpi), work.top, work.bottom - h)),
            };
        }
        (s_w, s_h) = (w, h);
        if (hidden)
        {
            // one all but clear pixel: there to take the front (so Windows' gestures can be held), not to be seen
            s_px = new float[] { 0, 0, 0, 1 / 255f };
            Present();
            return;
        }
        float x0 = MathF.Round(ColumnLeft * k), x1 = w - MathF.Round(RightPad * k), y = MathF.Round((LineMiddle - 1) * k) + MathF.Round(2 * k) / 2;   // the line on whole pixels, so it stays sharp
        if (fresh)
        {
            s_px = new float[w * h * 4];
            FillRound(0, 0, w, h, h / 2f, s_tile, 1);
            StrokeRound(0.5f, 0.5f, w - 1, h - 1, h / 2f - 0.5f, 1, s_edge, 1);
            Text(words, 13, 600, s_text, (int)MathF.Round((ColumnLeft - Bearing) * k), 0, w, (int)MathF.Round(31.4f * k), dpi);
            FillRound(x0, y - MathF.Round(2 * k) / 2, x1 - x0, MathF.Round(2 * k), k, s_track, 1);
            s_still = s_px;
        }
        s_px = (float[])s_still.Clone();
        Icon((IconLeft - 0.15f * IconScale) * k, h / 2f - 9 * IconScale * k, k * IconScale);
        TimeLeft(x0, x1, y, k, (float)Math.Clamp(left, 0, 1));
        Present();
    }

    /// <summary>
    /// The time left, in the icon's own words: the line a finger drew, fainter towards its start, the fingertip at its end
    /// going back along the track as the time runs out, and gone with it.
    /// </summary>
    private static void TimeLeft(float x0, float x1, float y, float k, float left)
    {
        float tip = 3 * k, half = MathF.Round(2 * k) / 2, end = x0 + tip + (x1 - x0 - 2 * tip) * left;
        Paint(x0, y - half - 1, end, y + half + 1, s_accent, 0.4f, 1, x0, end, (px, py) => RoundRect(px - (x0 + end) / 2, py - y, (end - x0) / 2, half, half));
        FillRound(end - tip, y - tip, 2 * tip, 2 * tip, tip, s_accent, 1);
    }

    private static uint s_dpi = 96;
    private static long s_drawMs;         // when the icon began to draw itself; 0: at once
    private const int DrawnInMs = 420;

    /// <summary>
    /// 20 × 20, the Gestures page's own picture of a gesture made small: a finger (the disc) at the end of the wave it
    /// drew, the line fainter towards where it began. It draws itself once as the pill comes up. (It was five dots of 3 px,
    /// a smudge at this size, user 2026-12-14.)
    /// </summary>
    private static void Icon(float x, float y, float k)
    {
        const int n = 24;
        float u = s_drawMs == 0 ? 1 : Math.Clamp((Environment.TickCount64 - s_drawMs) / (float)DrawnInMs, 0.04f, 1);
        u = 1 - (1 - u) * (1 - u) * (1 - u);   // quick off, soft to rest
        Span<float> px = stackalloc float[n + 1], py = stackalloc float[n + 1];
        for (int i = 0; i <= n; i++)
        {
            float t = u * i / n, a = (1 - t) * (1 - t) * (1 - t), b = 3 * (1 - t) * (1 - t) * t, c = 3 * (1 - t) * t * t, d = t * t * t;
            px[i] = x + k * (1.4f * a + 5.5f * b + 9.5f * c + 15.8f * d);
            py[i] = y + k * (11f * a + 23f * b - 2.5f * c + 6.4f * d);
        }
        float half = 1.25f * k, R = (s_accent >> 16 & 0xFF) / 255f, G = (s_accent >> 8 & 0xFF) / 255f, B = (s_accent & 0xFF) / 255f;
        for (int iy = Math.Max(0, (int)(y - k)); iy < Math.Min(s_h, (int)(y + 21 * k)); iy++)
            for (int ix = Math.Max(0, (int)(x - k)); ix < Math.Min(s_w, (int)(x + 21 * k)); ix++)
            {
                float cx = ix + 0.5f, cy = iy + 0.5f, best = float.MaxValue, along = 0;
                for (int i = 0; i < n; i++)
                {
                    float dx = px[i + 1] - px[i], dy = py[i + 1] - py[i], l = dx * dx + dy * dy;
                    float t = l > 0 ? Math.Clamp(((cx - px[i]) * dx + (cy - py[i]) * dy) / l, 0, 1) : 0;
                    float ex = cx - px[i] - dx * t, ey = cy - py[i] - dy * t, e = ex * ex + ey * ey;
                    if (e < best)
                        (best, along) = (e, (i + t) / n);
                }
                float a = Math.Clamp(0.5f - (MathF.Sqrt(best) - half), 0, 1) * (0.4f + 0.6f * along);
                if (a <= 0)
                    continue;
                int p = (iy * s_w + ix) * 4;
                (s_px[p], s_px[p + 1], s_px[p + 2], s_px[p + 3]) = (R * a + s_px[p] * (1 - a), G * a + s_px[p + 1] * (1 - a), B * a + s_px[p + 2] * (1 - a), a + s_px[p + 3] * (1 - a));
            }
        float r = 3.9f * k;
        FillRound(px[n] - r, py[n] - r, 2 * r, 2 * r, r, s_accent, 1);
    }

    private static int Measure(string text, int px, int weight, uint dpi)
    {
        IntPtr dc = Native.GetDC(IntPtr.Zero), f = Font(px, weight, dpi, Native.ANTIALIASED_QUALITY), old = Native.SelectObject(dc, f);
        Native.SIZE size;
        Native.GetTextExtentPoint32(dc, text, text.Length, &size);
        Native.SelectObject(dc, old);
        Native.DeleteObject(f);
        Native.ReleaseDC(IntPtr.Zero, dc);
        return size.cx;
    }

    private static IntPtr Font(int px, int weight, uint dpi, uint quality) =>
        Native.CreateFont(-Scale(px, dpi), 0, 0, 0, weight, 0, 0, 0, 1, 0, 0, quality, 0, "Segoe UI Variable Text");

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

    private static void Paint(float x0, float y0, float x1, float y1, uint rgb, float op, Func<float, float, float> distance) =>
        Paint(x0, y0, x1, y1, rgb, op, op, 0, 1, distance);

    /// <summary>As strong as <paramref name="op0"/> at <paramref name="from"/> and <paramref name="op1"/> at <paramref name="to"/>, across.</summary>
    private static void Paint(float x0, float y0, float x1, float y1, uint rgb, float op0, float op1, float from, float to, Func<float, float, float> distance)
    {
        for (int y = Math.Max(0, (int)y0); y < Math.Min(s_h, (int)MathF.Ceiling(y1)); y++)
            for (int x = Math.Max(0, (int)x0); x < Math.Min(s_w, (int)MathF.Ceiling(x1)); x++)
            {
                float a = Math.Clamp(0.5f - distance(x + 0.5f, y + 0.5f), 0, 1) * (op0 + (op1 - op0) * Math.Clamp((x + 0.5f - from) / (to - from), 0, 1));
                if (a <= 0)
                    continue;
                int i = (y * s_w + x) * 4;
                s_px[i] = ((rgb >> 16) & 0xFF) / 255f * a + s_px[i] * (1 - a);
                s_px[i + 1] = ((rgb >> 8) & 0xFF) / 255f * a + s_px[i + 1] * (1 - a);
                s_px[i + 2] = (rgb & 0xFF) / 255f * a + s_px[i + 2] * (1 - a);
                s_px[i + 3] = a + s_px[i + 3] * (1 - a);
            }
    }

    private static float RoundRect(float px, float py, float hw, float hh, float r)
    {
        float qx = MathF.Abs(px) - hw + r, qy = MathF.Abs(py) - hh + r;
        return MathF.Sqrt(MathF.Max(qx, 0) * MathF.Max(qx, 0) + MathF.Max(qy, 0) * MathF.Max(qy, 0)) + MathF.Min(MathF.Max(qx, qy), 0) - r;
    }

    /// <summary>Words with ClearType on the pill's own colour, copied back where the pill is opaque (as the number pad's pill).</summary>
    private static void Text(string text, int px, int weight, uint rgb, int l, int t, int r, int b, uint dpi)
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
        IntPtr oldBmp = Native.SelectObject(dc, bmp), f = Font(px, weight, dpi, Native.CLEARTYPE_QUALITY), oldFont = Native.SelectObject(dc, f);
        Native.SetBkMode(dc, Native.TRANSPARENT);
        Native.SetTextColor(dc, ((rgb & 0xFF) << 16) | (rgb & 0xFF00) | ((rgb >> 16) & 0xFF));
        var rect = new Native.RECT { left = l, top = t, right = r, bottom = b };
        Native.DrawText(dc, text, -1, &rect, Native.DT_SINGLELINE | Native.DT_VCENTER | Native.DT_NOPREFIX);
        Native.GdiFlush();
        for (int y = Math.Max(0, t); y < Math.Min(s_h, b); y++)
            for (int x = Math.Max(0, l); x < Math.Min(s_w, r); x++)
            {
                int i = y * s_w + x;
                if (s_px[i * 4 + 3] < 0.99f)
                    continue;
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

    private static void Present()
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
            p[i] = (A << 24) | (R << 16) | (G << 8) | B;
        }
        IntPtr old = Native.SelectObject(dc, bmp);
        var dst = new Native.PT { X = s_x, Y = s_y };
        var src = new Native.PT();
        var size = new Native.SIZE { cx = s_w, cy = s_h };
        var blend = new Native.BLENDFUNCTION { BlendOp = 0, SourceConstantAlpha = 255, AlphaFormat = 1 };
        Native.UpdateLayeredWindow(s_pill, screen, &dst, &size, dc, &src, 0, &blend, 2);
        Native.SelectObject(dc, old);
        Native.DeleteObject(bmp);
        Native.DeleteDC(dc);
        Native.ReleaseDC(IntPtr.Zero, screen);
        if (!Native.IsWindowVisible(s_pill))
            Native.SetWindowPos(s_pill, Native.HWND_TOPMOST, 0, 0, 0, 0, Native.SWP_NOSIZE | Native.SWP_NOMOVE | Native.SWP_SHOWWINDOW);
    }

    [LibraryImport("combase.dll")]
    private static partial int RoInitialize(int type);

    [LibraryImport("combase.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int WindowsCreateString(string s, int length, out IntPtr h);

    [LibraryImport("combase.dll")]
    private static partial int WindowsDeleteString(IntPtr h);

    [LibraryImport("combase.dll")]
    private static partial int RoGetActivationFactory(IntPtr id, Guid* iid, out IntPtr factory);

    [LibraryImport("user32.dll")]
    private static partial int IsWindow(IntPtr w);
}
