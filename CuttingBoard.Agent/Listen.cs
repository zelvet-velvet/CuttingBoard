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

    /// <summary>The pill: a dotted stroke, "Draw a gesture", and under them the time left as a line.</summary>
    private static void Draw(double left)
    {
        if (!Create())
            return;
        uint dpi = Native.GetDpiForSystem();
        float k = dpi / 96f;
        const string words = "Draw a gesture";
        bool hidden = Place == "Hidden";
        int w = hidden ? 1 : Scale(16 + 18 + 10 + 22, dpi) + Measure(words, 13, 600, dpi), h = hidden ? 1 : Scale(40, dpi);
        if (w != s_w || h != s_h || !Native.IsWindowVisible(s_pill))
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
        s_px = new float[w * h * 4];
        if (hidden)
        {
            // one all but clear pixel: there to take the front (so Windows' gestures can be held), not to be seen
            s_px[3] = 1 / 255f;
            Present();
            return;
        }
        FillRound(0, 0, w, h, h / 2f, s_tile, 1);
        StrokeRound(0.5f, 0.5f, w - 1, h - 1, h / 2f - 0.5f, 1, s_edge, 1);
        // a gesture's dotted line, as on the Gestures page: five dots on a soft S
        for (int i = 0; i < 5; i++)
        {
            float t = i / 4f, x = (16 + 16 * t) * k, y = h / 2f - 2 * k + MathF.Sin(t * MathF.PI * 1.6f - 0.4f) * 4.5f * k;
            float r = (i == 4 ? 2.1f : 1.5f) * k;
            FillRound(x - r, y - r, 2 * r, 2 * r, r, s_accent, 1);
        }
        Text(words, 13, 600, s_text, (int)(42 * k), 0, w, h - (int)(4 * k), dpi);
        float x0 = 20 * k, x1 = w - 20 * k, ly = h - 7 * k, lh = 2 * k;
        FillRound(x0, ly, x1 - x0, lh, lh / 2, s_track, 1);
        FillRound(x0, ly, (x1 - x0) * (float)Math.Clamp(left, 0, 1), lh, lh / 2, s_accent, 1);
        Present();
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

    private static void Paint(float x0, float y0, float x1, float y1, uint rgb, float op, Func<float, float, float> distance)
    {
        for (int y = Math.Max(0, (int)y0); y < Math.Min(s_h, (int)MathF.Ceiling(y1)); y++)
            for (int x = Math.Max(0, (int)x0); x < Math.Min(s_w, (int)MathF.Ceiling(x1)); x++)
            {
                float a = Math.Clamp(0.5f - distance(x + 0.5f, y + 0.5f), 0, 1) * op;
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
