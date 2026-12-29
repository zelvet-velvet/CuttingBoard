using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;

namespace CuttingBoard.Agent;

/// <summary>
/// The tray flyout (Vellum Tray flyout, 2026-12-18): one click on the tray icon opens it above the icon, at once. The
/// trackpad's card (name, connection, battery % and bar) over the app's four features as tiles, as the Overview's
/// Features card: Number pad, Firm press, Loop desktops, Zones; a tile is the switch. Its last row opens CuttingBoard,
/// as Windows' own flyouts end. It closes when it loses the focus or on Esc. Drawn in the app's theme: shapes with GDI+ (anti-aliased), words and the
/// Lucide icons with GDI (ClearType), on DWM's rounded corners and border (Windows 11; square on Windows 10).
/// </summary>
internal static unsafe class Flyout
{
    private const string WindowClass = "CuttingBoard.Flyout";
    private const float W = 340, H = 402, Margin = 12;           // the screen's size, its distance from the taskbar
    private const float TileW = 143, TileH = 76, TileGap = 10;   // 2 × 2 in the 316 wide card
    private const string UiFont = "Segoe UI Variable Text", DisplayFont = "Segoe UI Variable Display", IconFont = "lucide";
    // the charging bolt on the bar: its box, its ink (the box less Lucide's 2/24 each side), the gap each side of it
    private const int BoltBox = 20;
    private const float BoltInk = BoltBox * 20 / 24f, BoltGap = 4;

    /// <summary>The latest battery reading and when it was read (set by the agent).</summary>
    public static BatteryReading Battery;
    public static DateTime BatteryAt;
    /// <summary>A feature was switched here: the agent reloads its settings and tells the app.</summary>
    public static Action? Changed;
    /// <summary>The last row: opens CuttingBoard (the agent's own Open).</summary>
    public static Action? OpenApp;
    private const float LinkY = 350, LinkH = 40;   // framed as the cards above (user 2026-12-18)
    private const int Link = 4;   // the hover and hit index of the last row (0-3: the tiles)

    private static IntPtr s_hwnd, s_owner;
    private static nuint s_gdiplus;
    private static bool s_fontLoaded;
    private static float s_s = 1;     // pixels per design unit
    private static int s_hover = -1;
    private static long s_hiddenAt;
    private static bool s_tracking;

    private readonly record struct Tile(string Key, string Label, char Icon, bool On, bool Usable, string Line);

    public static bool IsOpen => s_hwnd != IntPtr.Zero && Native.IsWindowVisible(s_hwnd);

    /// <summary>Closed a moment ago: by the click on the tray icon that took the focus from it. That click doesn't open it again.</summary>
    public static bool JustHidden => Environment.TickCount64 - s_hiddenAt < 400;

    /// <summary>Enter on the tray icon: opens the flyout, or closes it if open.</summary>
    public static void Toggle(IntPtr owner)
    {
        if (IsOpen)
            Hide();
        else if (!JustHidden)
            Show(owner);
    }

    public static void Hide()
    {
        if (!IsOpen)
            return;
        Native.ShowWindow(s_hwnd, Native.SW_HIDE);
        s_hiddenAt = Environment.TickCount64;
        s_hover = -1;
    }

    /// <summary>Draws it again if it's open (a new battery reading).</summary>
    public static void Redraw()
    {
        if (IsOpen)
            Native.InvalidateRect(s_hwnd, null, false);
    }

    private static void Show(IntPtr owner)
    {
        s_owner = owner;
        if (!Create())
            return;

        // above the icon, on its screen, Margin from the taskbar and the screen's edges
        Native.PT anchor;
        var id = new Native.NOTIFYICONIDENTIFIER { cbSize = (uint)sizeof(Native.NOTIFYICONIDENTIFIER), hWnd = owner, uID = 1 };
        Native.RECT icon;
        if (Native.Shell_NotifyIconGetRect(&id, &icon) == 0)
            anchor = new Native.PT { X = (icon.left + icon.right) / 2, Y = (icon.top + icon.bottom) / 2 };
        else
        {
            Native.PT at;
            Native.GetCursorPos(&at);
            anchor = at;
        }
        IntPtr monitor = Native.MonitorFromPoint(anchor, Native.MONITOR_DEFAULTTONEAREST);
        var mi = new Native.MONITORINFO { cbSize = (uint)sizeof(Native.MONITORINFO) };
        Native.GetMonitorInfo(monitor, &mi);
        s_s = Native.GetDpiForMonitor(monitor, 0, out uint dpi, out _) == 0 && dpi > 0 ? dpi / 96f : 1;
        int w = P(W), h = P(H), m = P(Margin);
        Native.RECT work = mi.rcWork, screen = mi.rcMonitor;
        int x, y;
        int AlongX() => Math.Clamp(anchor.X - w / 2, work.left + m, Math.Max(work.left + m, work.right - m - w));
        int AlongY() => Math.Clamp(anchor.Y - h / 2, work.top + m, Math.Max(work.top + m, work.bottom - m - h));
        if (work.top > screen.top)
            (x, y) = (AlongX(), work.top + m);          // taskbar at the top
        else if (work.left > screen.left)
            (x, y) = (work.left + m, AlongY());         // on the left
        else if (work.right < screen.right)
            (x, y) = (work.right - m - w, AlongY());    // on the right
        else
            (x, y) = (AlongX(), work.bottom - m - h);   // at the bottom (or hidden)

        Look();
        s_hover = -1;
        Native.SetWindowPos(s_hwnd, Native.HWND_TOPMOST, x, y, w, h, Native.SWP_SHOWWINDOW);
        Native.SetForegroundWindow(s_hwnd);
        Native.InvalidateRect(s_hwnd, null, false);
    }

    private static bool Create()
    {
        if (s_hwnd != IntPtr.Zero)
            return true;
        if (s_gdiplus == 0)
        {
            var input = new Native.GdiplusStartupInput { GdiplusVersion = 1 };
            if (Native.GdiplusStartup(out s_gdiplus, &input, IntPtr.Zero) != 0)
                return false;
        }
        if (!s_fontLoaded)
        {
            s_fontLoaded = true;
            string font = Path.Combine(AppContext.BaseDirectory, "Resources", "Fonts", "lucide.ttf");
            if (File.Exists(font))
                Native.AddFontResourceEx(font, Native.FR_PRIVATE, IntPtr.Zero);
        }
        IntPtr instance = Native.GetModuleHandle(null);
        fixed (char* cls = WindowClass)
        {
            Native.WNDCLASSEXW wc = new()
            {
                cbSize = (uint)sizeof(Native.WNDCLASSEXW),
                lpfnWndProc = &WndProc,
                hInstance = instance,
                hCursor = Native.LoadCursor(IntPtr.Zero, 32512),   // IDC_ARROW
                lpszClassName = cls,
            };
            Native.RegisterClassEx(&wc);
            s_hwnd = Native.CreateWindowEx(Native.WS_EX_TOOLWINDOW | Native.WS_EX_TOPMOST, cls, cls, Native.WS_POPUP,
                0, 0, 0, 0, s_owner, IntPtr.Zero, instance, IntPtr.Zero);
        }
        return s_hwnd != IntPtr.Zero;
    }

    /// <summary>Rounded corners and a border in the theme's line colour (DWM, Windows 11).</summary>
    private static void Look()
    {
        int round = 2;   // DWMWCP_ROUND
        Native.DwmSetWindowAttribute(s_hwnd, Native.DWMWA_WINDOW_CORNER_PREFERENCE, &round, 4);
        uint border = ColorRef(Theme.Of(Theme.Saved).Line);
        Native.DwmSetWindowAttribute(s_hwnd, Native.DWMWA_BORDER_COLOR, &border, 4);
    }

    [UnmanagedCallersOnly]
    private static IntPtr WndProc(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam)
    {
        try
        {
            switch (msg)
            {
                case Native.WM_PAINT:
                    Paint(hwnd);
                    return 0;
                case Native.WM_ERASEBKGND:
                    return 1;
                case Native.WM_ACTIVATE when Native.LoWord(wParam) == Native.WA_INACTIVE:
                    Hide();
                    return 0;
                case Native.WM_KEYDOWN when (int)wParam == Native.VK_ESCAPE:
                    Hide();
                    return 0;
                case Native.WM_DPICHANGED:
                    return 0;   // sized for its screen in Show
                case Native.WM_MOUSEMOVE:
                {
                    if (!s_tracking)
                    {
                        var tme = new Native.TRACKMOUSEEVENT { cbSize = (uint)sizeof(Native.TRACKMOUSEEVENT), dwFlags = Native.TME_LEAVE, hwndTrack = hwnd };
                        s_tracking = Native.TrackMouseEvent(&tme) != 0;
                    }
                    int over = HitTile(Native.SignedLoWord(lParam), Native.SignedHiWord(lParam));
                    if (over != s_hover)
                    {
                        s_hover = over;
                        Native.InvalidateRect(hwnd, null, false);
                    }
                    return 0;
                }
                case Native.WM_MOUSELEAVE:
                    s_tracking = false;
                    if (s_hover != -1)
                    {
                        s_hover = -1;
                        Native.InvalidateRect(hwnd, null, false);
                    }
                    return 0;
                case Native.WM_LBUTTONUP:
                {
                    int hit = HitTile(Native.SignedLoWord(lParam), Native.SignedHiWord(lParam));
                    if (hit == Link)
                    {
                        Hide();
                        OpenApp?.Invoke();
                    }
                    else if (hit >= 0)
                        Flip(Tiles()[hit]);
                    return 0;
                }
            }
        }
        catch
        {
            // An exception must not cross into Windows' callback: it would end the process.
        }
        return Native.DefWindowProc(hwnd, msg, wParam, lParam);
    }

    // ------------------------------------------------------------------ the features

    /// <summary>The Overview's four features, with a shorter line under the name (a tile is 143 wide).</summary>
    private static Tile[] Tiles()
    {
        string start = Settings.NumberPadTurnOnNow switch
        {
            "Hold in the corner" => "Hold the corner",
            "Hold anywhere" => "Hold anywhere",
            "Two-finger press" => "Two-finger press",
            _ => "From the tray",
        };
        Settings.UpgradeFirmPress();
        string action = Settings.Get(Settings.FirmPressAction, Settings.FirmPressDefault);
        if (action == "Custom shortcut" && Settings.Get(Settings.FirmPressShortcut, "") is { Length: > 0 } keys)
            action = keys;
        bool loops = WindowsGestures.FourFingerSwitchesDesktops();
        int zones = Settings.HasZones ? Settings.Zones.Count(z => z.Trigger != "Slide" && z.Profile.Length == 0) : 0;
        return
        [
            new("np", "Number pad", '\ue1bc', Settings.GetBool(Settings.NumberPadOn, false), true, start),
            new("press", "Firm press", '\ue345', Settings.GetBool(Settings.FirmPressOn, false), true,
                action == Settings.FirmPressNothing ? "Starts a gesture" : $"Press harder: {action}"),
            new("loop", "Loop desktops", '\ue146', loops && Settings.GetBool(Settings.LoopDesktops, false), loops,
                loops ? "Last to the first" : "Windows' swipe differs"),
            new("zones", "Zones", '\ue0ff', Settings.GetBool(Settings.ZonesOn, false), true,
                zones == 0 ? "None set yet" : zones == 1 ? "1 zone" : $"{zones} zones"),
        ];
    }

    private static void Flip(Tile t)
    {
        if (!t.Usable)
            return;
        string key = t.Key switch
        {
            "np" => Settings.NumberPadOn,
            "press" => Settings.FirmPressOn,
            "loop" => Settings.LoopDesktops,
            _ => Settings.ZonesOn,
        };
        Settings.SetBool(key, !t.On);
        Changed?.Invoke();
        Native.InvalidateRect(s_hwnd, null, false);
    }

    private static (float X, float Y) TileAt(int n) =>
        (Margin + TileGap + n % 2 * (TileW + TileGap), 156 + TileGap + n / 2 * (TileH + TileGap));

    private static int HitTile(int px, int py)
    {
        float x = px / s_s, y = py / s_s;
        for (int n = 0; n < 4; n++)
        {
            var (tx, ty) = TileAt(n);
            if (x >= tx && x < tx + TileW && y >= ty && y < ty + TileH)
                return n;
        }
        return x >= Margin && x < W - Margin && y >= LinkY && y < LinkY + LinkH ? Link : -1;
    }

    // ------------------------------------------------------------------ drawing

    private static int P(float v) => (int)MathF.Round(v * s_s);

    private static void Paint(IntPtr hwnd)
    {
        Native.PAINTSTRUCT ps;
        IntPtr hdc = Native.BeginPaint(hwnd, &ps);
        Native.RECT rc;
        Native.GetClientRect(hwnd, &rc);
        int w = rc.right, h = rc.bottom;
        IntPtr dc = Native.CreateCompatibleDC(hdc);
        IntPtr bmp = Native.CreateCompatibleBitmap(hdc, w, h);
        IntPtr oldBmp = Native.SelectObject(dc, bmp);
        Render(dc, w, h);
        Native.BitBlt(hdc, 0, 0, w, h, dc, 0, 0, Native.SRCCOPY);
        Native.SelectObject(dc, oldBmp);
        Native.DeleteObject(bmp);
        Native.DeleteDC(dc);
        Native.EndPaint(hwnd, &ps);
    }

    /// <summary>The whole flyout, w × h pixels, on a memory DC.</summary>
    private static void Render(IntPtr dc, int w, int h)
    {
        Theme t = Theme.Of(Theme.Saved);
        Tile[] tiles = Tiles();
        BatteryReading r = Battery;
        int level = r.Ok ? Math.Clamp(r.Level, 0, 100) : -1;
        bool charging = r.Charging;
        uint batColour = level > 20 || charging ? t.Good : level >= 10 ? t.Warn : t.Loud;

        // shapes
        Native.GdipCreateFromHDC(dc, out IntPtr g);
        Native.GdipSetSmoothingMode(g, Native.SmoothingModeAntiAlias);
        Native.GdipSetPixelOffsetMode(g, Native.PixelOffsetModeHalf);
        Fill(g, t.Paper, 0, 0, w, h);
        Card(g, t, Margin, Margin, W - 2 * Margin, 132);
        float barX = Margin + 16, barY = Margin + 132 - 18 - 6, barW = W - 56;
        // charging (folio "Tray flyout · charging", user 2026-12-29): a bolt follows the fill, 4 clear of it and of the track
        // on each side, so the track picks up again after it; the bar's scale leaves the bolt its room, so it never runs
        // past the bar's end
        float boltRoom = charging ? BoltGap + BoltInk + BoltGap : 0;
        float fillW = level > 0 ? Math.Max(6, (barW - boltRoom) * level / 100f) : 0;
        float trackX = charging ? barX + fillW + boltRoom : barX;
        if (trackX < barX + barW)
            RoundFill(g, t.Paper, trackX, barY, barX + barW - trackX, 6, 3);
        if (level > 0)
            RoundFill(g, batColour, barX, barY, fillW, 6, 3);
        Card(g, t, Margin, 156, W - 2 * Margin, 182);
        for (int n = 0; n < 4; n++)
        {
            var (tx, ty) = TileAt(n);
            Tile tile = tiles[n];
            if (tile.On)
            {
                RoundFill(g, t.Selection, tx, ty, TileW, TileH, 8);
                RoundStroke(g, t.Accent, tx, ty, TileW, TileH, 8, 2);
            }
            else
            {
                RoundFill(g, s_hover == n && tile.Usable ? t.Selection : t.Paper, tx, ty, TileW, TileH, 8);
                RoundStroke(g, t.Edge, tx, ty, TileW, TileH, 8, 1);
            }
        }
        Card(g, t, Margin, LinkY, W - 2 * Margin, LinkH);
        if (s_hover == Link)
        {
            RoundFill(g, t.Selection, Margin, LinkY, W - 2 * Margin, LinkH, 10);
            RoundStroke(g, t.Line, Margin, LinkY, W - 2 * Margin, LinkH, 10, 1);
        }

        // words and icons
        Native.SetBkMode(dc, Native.TRANSPARENT);
        Text(dc, "Magic Trackpad 2", 15, 700, t.Text, Margin + 16, Margin + 14, W - 120);
        // as the app's sidebar (ShellWindow.ShowDevice, DeviceStatus): connected while the level reads, or the driver is there but
        // hasn't told it yet; the way it's connected even then
        bool connected = r.Ok || r.Problem is BatteryProblem.Pending or BatteryProblem.NoAccess;
        Connection how = r.Connection != Connection.None ? r.Connection
            : r.Problem == BatteryProblem.Pending ? Connection.Bluetooth : r.Problem == BatteryProblem.NoAccess ? Connection.Usb : Connection.None;
        string conn = !connected ? "Not connected" : how == Connection.Usb ? "USB" : "Bluetooth";
        float connW = TextWidth(dc, conn, 12, 400, UiFont);
        float connRight = W - Margin - 16;
        Text(dc, conn, 12, 400, t.Dim, connRight - connW - 2, Margin + 14, connRight + 2);
        // its Lucide icon left of the word (bluetooth, usb-c-port; user 2026-12-18), as the app's sidebar: the text colour
        // while connected, dim when not, with a status dot on its corner, green or dim (drawn last, over it)
        float iconX = connRight - connW - 8 - 16, iconY = Margin + 14 - 1;
        Text(dc, (how == Connection.Usb ? '\ue73d' : '\ue05c').ToString(), 16, 400, connected ? t.Text : t.Dim,
            iconX, iconY, iconX + 20, 0, IconFont);

        // the level, its % on the same baseline
        string number = level >= 0 ? level.ToString() : "–";
        uint numberColour = level < 0 ? t.Dim : level > 20 || charging ? t.Text : batColour;
        float baseline = Margin + 46 + 37;
        Baseline(dc, number, 34, 700, numberColour, Margin + 16, baseline, DisplayFont);
        float numberW = TextWidth(dc, number, 34, 700, DisplayFont);
        Baseline(dc, "%", 15, 400, t.Dim, Margin + 16 + numberW + 4, baseline, UiFont);

        (string note, uint noteColour, int noteWeight) = level >= 0
            ? charging ? ("Charging", t.Good, 600)
            : r.Charged ? ("Charged", t.Good, 600)
            : level <= 20 ? ("Charge soon", batColour, 600) : (Updated(), t.Dim, 400)
            : r.Problem switch
            {
                BatteryProblem.Pending => ("Not reported yet", t.Dim, 400),
                BatteryProblem.NoAccess => ("Unknown over USB", t.Dim, 400),
                BatteryProblem.Failed => ("The driver didn't answer", t.Dim, 400),
                _ => ("Turn the trackpad on", t.Dim, 400),
            };
        Text(dc, note, 12, noteWeight, noteColour, W / 2, Margin + 66, W - Margin - 16, Native.DT_RIGHT);
        if (charging)   // Lucide's zap at 20: its ink 2/24 in from each side of its box, centred on the bar
        {
            float boltX = Margin + 16 + fillW + BoltGap - BoltBox * 2 / 24f;
            Text(dc, "\ue1b4", BoltBox, 400, t.Good, boltX, Margin + 132 - 18 - 3 - BoltBox / 2f, boltX + BoltBox + 4, 0, IconFont);
        }

        for (int n = 0; n < 4; n++)
        {
            var (tx, ty) = TileAt(n);
            Tile tile = tiles[n];
            Text(dc, tile.Icon.ToString(), 18, 400, tile.On ? t.Accent : t.Dim, tx + 12, ty + 12, tx + 12 + 24, 0, IconFont);
            Text(dc, tile.Label, 13, tile.On ? 600 : 400, tile.On ? t.Text : t.Dim, tx + 12, ty + 30, tx + TileW - 10);
            Text(dc, tile.On || !tile.Usable ? tile.Line : "Off", 11, 400, t.Dim, tx + 12, ty + 50, tx + TileW - 10);
        }
        // the last row: Open CuttingBoard, an arrow at its right
        Text(dc, "\ue426", 16, 400, t.Dim, Margin + 12, LinkY + 12, Margin + 12 + 20, 0, IconFont);
        Text(dc, "Open CuttingBoard", 13, 400, t.Text, Margin + 38, LinkY + 11, W - Margin - 40);
        Text(dc, "\ue06f", 16, 400, t.Dim, W - Margin - 12 - 16, LinkY + 12, W - Margin - 12 + 4, 0, IconFont);

        Native.GdipDeleteGraphics(g);

        // the dot on the icon's corner, ringed in the card's colour (the sidebar's 8 with a 1.5 ring; here 5, user 2026-12-18)
        Native.GdipCreateFromHDC(dc, out g);
        Native.GdipSetSmoothingMode(g, Native.SmoothingModeAntiAlias);
        Native.GdipSetPixelOffsetMode(g, Native.PixelOffsetModeHalf);
        float cx = (iconX + 8 + 6) * s_s, cy = (iconY + 9 - 6) * s_s, rd = 2.5f * s_s, ring = 1.5f * s_s;
        Native.GdipCreateSolidFill(Argb(t.Tile), out IntPtr under);
        Native.GdipFillEllipse(g, under, cx - rd - ring, cy - rd - ring, 2 * (rd + ring), 2 * (rd + ring));
        Native.GdipDeleteBrush(under);
        Native.GdipCreateSolidFill(Argb(connected ? t.Good : t.Dim), out IntPtr dot);
        Native.GdipFillEllipse(g, dot, cx - rd, cy - rd, 2 * rd, 2 * rd);
        Native.GdipDeleteBrush(dot);
        Native.GdipDeleteGraphics(g);
    }

    private static string Updated()
    {
        if (BatteryAt == default)
            return "";
        int min = (int)(DateTime.Now - BatteryAt).TotalMinutes;
        return min < 1 ? "Updated just now" : min == 1 ? "Updated 1 min ago" : $"Updated {min} min ago";
    }

    private static void Card(IntPtr g, Theme t, float x, float y, float w, float h)
    {
        RoundFill(g, t.Tile, x, y, w, h, 10);
        RoundStroke(g, t.Line, x, y, w, h, 10, 1);
    }

    private static void Fill(IntPtr g, uint rgb, float x, float y, float w, float h)
    {
        Native.GdipCreateSolidFill(Argb(rgb), out IntPtr b);
        Native.GdipFillRectangle(g, b, x, y, w, h);
        Native.GdipDeleteBrush(b);
    }

    /// <summary>A rounded rectangle in design units, in pixels on whole pixels.</summary>
    private static IntPtr RoundPath(float x, float y, float w, float h, float r)
    {
        Native.GdipCreatePath(Native.FillModeAlternate, out IntPtr p);
        float d = 2 * r;
        Native.GdipAddPathArc(p, x, y, d, d, 180, 90);
        Native.GdipAddPathArc(p, x + w - d, y, d, d, 270, 90);
        Native.GdipAddPathArc(p, x + w - d, y + h - d, d, d, 0, 90);
        Native.GdipAddPathArc(p, x, y + h - d, d, d, 90, 90);
        Native.GdipClosePathFigure(p);
        return p;
    }

    private static void RoundFill(IntPtr g, uint rgb, float x, float y, float w, float h, float r)
    {
        IntPtr p = RoundPath(P(x), P(y), P(x + w) - P(x), P(y + h) - P(y), r * s_s);
        Native.GdipCreateSolidFill(Argb(rgb), out IntPtr b);
        Native.GdipFillPath(g, b, p);
        Native.GdipDeleteBrush(b);
        Native.GdipDeletePath(p);
    }

    /// <summary>An outline drawn inside the shape, as Vellum draws strokes, its width whole pixels.</summary>
    private static void RoundStroke(IntPtr g, uint rgb, float x, float y, float w, float h, float r, float sw)
    {
        float px = Math.Max(1, MathF.Round(sw * s_s)), half = px / 2;
        IntPtr p = RoundPath(P(x) + half, P(y) + half, P(x + w) - P(x) - px, P(y + h) - P(y) - px, Math.Max(0.5f, r * s_s - half));
        Native.GdipCreatePen1(Argb(rgb), px, Native.UnitPixel, out IntPtr pen);
        Native.GdipDrawPath(g, pen, p);
        Native.GdipDeletePen(pen);
        Native.GdipDeletePath(p);
    }

    private static IntPtr Font(float size, int weight, string face) =>
        Native.CreateFont(-P(size), 0, 0, 0, weight, 0, 0, 0, 1, 0, 0, Native.CLEARTYPE_QUALITY, 0, face);

    /// <summary>One line from its top, cut with … at <paramref name="right"/>.</summary>
    private static void Text(IntPtr dc, string text, float size, int weight, uint rgb, float x, float top, float right,
        uint align = 0, string face = UiFont)
    {
        if (text.Length == 0)
            return;
        IntPtr f = Font(size, weight, face);
        IntPtr old = Native.SelectObject(dc, f);
        Native.SetTextColor(dc, ColorRef(rgb));
        var rect = new Native.RECT { left = P(x), top = P(top), right = P(right), bottom = P(top) + P(size) * 2 };
        Native.DrawText(dc, text, -1, &rect, Native.DT_SINGLELINE | Native.DT_NOPREFIX | Native.DT_END_ELLIPSIS | align);
        Native.SelectObject(dc, old);
        Native.DeleteObject(f);
    }

    private static void Baseline(IntPtr dc, string text, float size, int weight, uint rgb, float x, float baseline, string face)
    {
        IntPtr f = Font(size, weight, face);
        IntPtr old = Native.SelectObject(dc, f);
        Native.SetTextColor(dc, ColorRef(rgb));
        uint align = Native.SetTextAlign(dc, Native.TA_BASELINE);
        Native.TextOut(dc, P(x), P(baseline), text, text.Length);
        Native.SetTextAlign(dc, align);
        Native.SelectObject(dc, old);
        Native.DeleteObject(f);
    }

    private static float TextWidth(IntPtr dc, string text, float size, int weight, string face)
    {
        IntPtr f = Font(size, weight, face);
        IntPtr old = Native.SelectObject(dc, f);
        Native.SIZE sz;
        Native.GetTextExtentPoint32(dc, text, text.Length, &sz);
        Native.SelectObject(dc, old);
        Native.DeleteObject(f);
        return sz.cx / s_s;
    }

    private static uint Argb(uint rgb) => 0xFF000000 | rgb;
    private static uint ColorRef(uint rgb) => ((rgb & 0xFF) << 16) | (rgb & 0xFF00) | ((rgb >> 16) & 0xFF);

    /// <summary>The app's themes (AmtPtpControlPanel.WinUI3 Themes.cs; keep the two in step), the tokens the flyout uses.</summary>
    private readonly record struct Theme(uint Paper, uint Tile, uint Line, uint Edge, uint Text, uint Dim, uint Loud,
        uint Accent, uint Good, uint Warn, uint Selection)
    {
        public static string Saved
        {
            get
            {
                string s = Settings.Get(Settings.Theme, "ink");
                return s switch { "maple" => "night", "paper" or "board" => "tomato", "wood" => "oak", _ => s };
            }
        }

        public static Theme Of(string name) => name switch
        {
            "oak" => new(0xE2CDB0, 0xF6ECDC, 0x8A6840, 0x7A5A38, 0x33271E, 0x624C38, 0x9A2318, 0x7B4B22, 0x1F5C33, 0x7E3F00, 0xEAD9BF),
            "aluminium" => new(0xE3E6EA, 0xF6F7F8, 0xA7A8AA, 0x818386, 0x15181C, 0x4E5661, 0xB42318, 0x1D5FA6, 0x12663A, 0x984C00, 0xDDDEE0),
            "night" => new(0x1B1518, 0x2E2529, 0x665A5F, 0x7E7076, 0xF5E9DC, 0xB3A29A, 0xFF8375, 0xEDB57C, 0x62C67D, 0xF0B44C, 0x43363B),
            "tomato" => new(0xEEE7DD, 0xFBF8F3, 0x8F795F, 0x77624C, 0x2E2826, 0x65574C, 0xA3123F, 0xB93A2B, 0x1F6B38, 0x8A4500, 0xE9DFD1),
            _ => new(0x0B0B0C, 0x202021, 0x545455, 0x6A6A6A, 0xF5F5F5, 0x9A9A9C, 0xFF6B5E, 0xF5F5F5, 0x6FCF97, 0xF2994A, 0x313132),
        };
    }
}
