using System;
using System.Runtime.InteropServices;

namespace CuttingBoard.Agent;

/// <summary>Win32, GDI+ and DWM calls for the tray flyout (<see cref="Flyout"/>). Agent only: the app doesn't link this.</summary>
internal static unsafe partial class Native
{
    // (WM_PAINT, WM_ERASEBKGND, SW_HIDE, WS_EX_TOPMOST, HWND_TOPMOST, PAINTSTRUCT, SIZE, PT, MONITORINFO and the paint and
    // window calls are the number pad's, NumberPad.cs; WM_MOUSEMOVE and WM_LBUTTONUP are NativeInput.cs')
    public const uint WM_ACTIVATE = 0x0006, WM_KEYDOWN = 0x0100, WM_MOUSELEAVE = 0x02A3;
    public const int WA_INACTIVE = 0, VK_ESCAPE = 0x1B, SW_SHOW = 5;
    public const uint SWP_NOZORDER = 0x0004;
    public const uint TME_LEAVE = 0x00000002;
    public const uint MONITOR_DEFAULTTONEAREST = 2;
    public const uint SRCCOPY = 0x00CC0020;
    public const uint FR_PRIVATE = 0x10;
    public const uint DT_RIGHT = 0x02, DT_END_ELLIPSIS = 0x8000, TA_BASELINE = 24;

    [LibraryImport("gdi32.dll")]
    public static partial uint SetTextAlign(IntPtr hdc, uint align);

    [LibraryImport("gdi32.dll", EntryPoint = "TextOutW", StringMarshalling = StringMarshalling.Utf16)]
    public static partial int TextOut(IntPtr hdc, int x, int y, string text, int count);
    public const uint DWMWA_WINDOW_CORNER_PREFERENCE = 33, DWMWA_BORDER_COLOR = 34;

    [StructLayout(LayoutKind.Sequential)]
    public struct TRACKMOUSEEVENT
    {
        public uint cbSize, dwFlags;
        public IntPtr hwndTrack;
        public uint dwHoverTime;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct NOTIFYICONIDENTIFIER
    {
        public uint cbSize;
        public IntPtr hWnd;
        public uint uID;
        public Guid guidItem;
    }

    [LibraryImport("user32.dll")]
    public static partial int TrackMouseEvent(TRACKMOUSEEVENT* tme);

    [LibraryImport("user32.dll", EntryPoint = "LoadCursorW")]
    public static partial IntPtr LoadCursor(IntPtr instance, IntPtr name);

    [LibraryImport("shcore.dll")]
    public static partial int GetDpiForMonitor(IntPtr monitor, int type, out uint dpiX, out uint dpiY);

    [LibraryImport("shell32.dll")]
    public static partial int Shell_NotifyIconGetRect(NOTIFYICONIDENTIFIER* id, RECT* rect);

    [LibraryImport("gdi32.dll")]
    public static partial IntPtr CreateCompatibleBitmap(IntPtr hdc, int w, int h);

    [LibraryImport("gdi32.dll")]
    public static partial int BitBlt(IntPtr dst, int x, int y, int w, int h, IntPtr src, int sx, int sy, uint rop);

    [LibraryImport("gdi32.dll", EntryPoint = "AddFontResourceExW", StringMarshalling = StringMarshalling.Utf16)]
    public static partial int AddFontResourceEx(string path, uint flags, IntPtr reserved);

    [LibraryImport("dwmapi.dll")]
    public static partial int DwmSetWindowAttribute(IntPtr hwnd, uint attribute, void* value, uint size);

    // ---------------------------------------------------------------- GDI+ (anti-aliased shapes)
    public const int SmoothingModeAntiAlias = 4, PixelOffsetModeHalf = 4, UnitPixel = 2, FillModeAlternate = 0;

    [StructLayout(LayoutKind.Sequential)]
    public struct GdiplusStartupInput
    {
        public uint GdiplusVersion;
        public IntPtr DebugEventCallback;
        public int SuppressBackgroundThread, SuppressExternalCodecs;
    }

    [LibraryImport("gdiplus.dll")]
    public static partial int GdiplusStartup(out nuint token, GdiplusStartupInput* input, IntPtr output);

    [LibraryImport("gdiplus.dll")]
    public static partial int GdipCreateFromHDC(IntPtr hdc, out IntPtr graphics);

    [LibraryImport("gdiplus.dll")]
    public static partial int GdipDeleteGraphics(IntPtr graphics);

    [LibraryImport("gdiplus.dll")]
    public static partial int GdipSetSmoothingMode(IntPtr graphics, int mode);

    [LibraryImport("gdiplus.dll")]
    public static partial int GdipSetPixelOffsetMode(IntPtr graphics, int mode);

    [LibraryImport("gdiplus.dll")]
    public static partial int GdipCreateSolidFill(uint argb, out IntPtr brush);

    [LibraryImport("gdiplus.dll")]
    public static partial int GdipDeleteBrush(IntPtr brush);

    [LibraryImport("gdiplus.dll")]
    public static partial int GdipCreatePen1(uint argb, float width, int unit, out IntPtr pen);

    [LibraryImport("gdiplus.dll")]
    public static partial int GdipDeletePen(IntPtr pen);

    [LibraryImport("gdiplus.dll")]
    public static partial int GdipCreatePath(int fillMode, out IntPtr path);

    [LibraryImport("gdiplus.dll")]
    public static partial int GdipDeletePath(IntPtr path);

    [LibraryImport("gdiplus.dll")]
    public static partial int GdipAddPathArc(IntPtr path, float x, float y, float w, float h, float start, float sweep);

    [LibraryImport("gdiplus.dll")]
    public static partial int GdipClosePathFigure(IntPtr path);

    [LibraryImport("gdiplus.dll")]
    public static partial int GdipFillPath(IntPtr graphics, IntPtr brush, IntPtr path);

    [LibraryImport("gdiplus.dll")]
    public static partial int GdipDrawPath(IntPtr graphics, IntPtr pen, IntPtr path);

    [LibraryImport("gdiplus.dll")]
    public static partial int GdipFillEllipse(IntPtr graphics, IntPtr brush, float x, float y, float w, float h);

    [LibraryImport("gdiplus.dll")]
    public static partial int GdipFillRectangle(IntPtr graphics, IntPtr brush, float x, float y, float w, float h);
}
