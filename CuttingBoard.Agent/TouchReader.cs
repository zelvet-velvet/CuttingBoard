using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace CuttingBoard.Agent;

/// <summary>
/// The trackpad's touch frames through Raw Input, decoded with the HID parser (no driver access): per frame, whether a
/// finger touches, how many, the highest finger pressure and where that finger is. A lean copy of the settings app's TouchpadReader for the agent
/// (NativeAOT): only what the firm press and the number pad need. Input reaches the window given to Start even while
/// another app is in front (RIDEV_INPUTSINK).
/// </summary>
internal static unsafe class TouchReader
{
    private const ushort PageGenericDesktop = 0x01, PageDigitizer = 0x0D;
    private const ushort UsageY = 0x31;
    private const ushort UsageX = 0x30, UsageTouchPad = 0x05, UsagePressure = 0x30, UsageTipSwitch = 0x42, UsageContactCount = 0x54, UsageContactId = 0x51, UsageConfidence = 0x47;
    private const ushort PageVendor = 0xFF00, VendorTouchMajor = 0x03, VendorTouchMinor = 0x04, VendorFingerType = 0x06;
    private const ushort UsageWidth = 0x48;
    // a touch this long or longer is a palm, mm (as the settings app's TouchContact.PalmMm): by its size, not by how many
    // touch (user 2026-12-17; 15 took the thumb, 18 mm, for a palm)
    private const float PalmMm = 20;   // the trackpad's own guess of the finger: 6 = palm
    private const ushort PageButton = 0x09;
    public const int MaxContacts = 16;

    private sealed class Device
    {
        public IntPtr Preparsed;
        public ushort[] Fingers = Array.Empty<ushort>();   // the link collections holding one finger each
        public float ContactMm;   // mm per unit of a touch's size, as the settings app reads it (the Width usage, or X)
        public int MinX, MaxX = 1, MinY, MaxY = 1;          // the surface in the report's units
    }

    private static readonly Dictionary<IntPtr, Device?> s_devices = new();
    private static byte* s_buffer;
    private static uint s_bufferSize;
    private static int s_pending;        // contacts still to come in this frame (hybrid reporting)
    private static bool s_frameTouch;
    private static int s_framePressure, s_frameFingers;
    private static float s_frameX, s_frameY;
    private static bool s_frameButton;
    private static readonly Contact[] s_building = new Contact[MaxContacts];
    private static int s_buildingCount;

    /// <summary>Every finger of the last whole frame (the first <see cref="ContactCount"/>): its id, where, how hard.</summary>
    public static readonly Contact[] Contacts = new Contact[MaxContacts];
    public static int ContactCount { get; private set; }

    /// <summary>The trackpad has reported its button pressed at least once: a click can be told from a tap.</summary>
    public static bool ButtonKnown { get; private set; }

    /// <summary>
    /// A whole frame: does a finger touch, the highest pressure of the touching fingers (0-255), how many touch, and
    /// where the pressing one is, in fractions of the surface (0,0 top left; the one with the highest pressure).
    /// </summary>
    public static Action<Touch>? Frame;

    public static bool Start(IntPtr hwnd) => Register(hwnd, Native.RIDEV_INPUTSINK);

    public static void Stop()
    {
        Register(IntPtr.Zero, Native.RIDEV_REMOVE);
        s_pending = 0;
    }

    private static bool Register(IntPtr hwnd, uint flags)
    {
        Native.RAWINPUTDEVICE rid = new() { usUsagePage = PageDigitizer, usUsage = UsageTouchPad, dwFlags = flags, hwndTarget = hwnd };
        return Native.RegisterRawInputDevices(&rid, 1, (uint)sizeof(Native.RAWINPUTDEVICE));
    }

    /// <summary>Call from the window procedure on WM_INPUT (lParam), before DefWindowProc.</summary>
    public static void OnInput(IntPtr rawInput)
    {
        uint headerSize = (uint)sizeof(Native.RAWINPUTHEADER);
        uint size = 0;
        if (Native.GetRawInputData(rawInput, Native.RID_INPUT, null, &size, headerSize) != 0 || size == 0)
            return;
        if (size > s_bufferSize)
        {
            NativeMemory.Free(s_buffer);
            s_bufferSize = Math.Max(size, 1024);
            s_buffer = (byte*)NativeMemory.Alloc(s_bufferSize);
        }
        if (Native.GetRawInputData(rawInput, Native.RID_INPUT, s_buffer, &size, headerSize) != size)
            return;

        var header = (Native.RAWINPUTHEADER*)s_buffer;
        if (header->dwType != Native.RIM_TYPEHID || GetDevice(header->hDevice) is not Device device)
            return;

        // a finger was down and no report came for a while: the trackpad or Bluetooth went quiet (or this thread was held
        // up, which FirmPress logs as "input: held up"); logged to match a frozen pointer to it (user 2026-12-17)
        long now = Environment.TickCount64;
        if (s_lastTouching && now - s_lastReportMs >= GapMs)
            Gestures.Log($"trackpad: no report for {now - s_lastReportMs} ms while a finger was down; the pointer moved {FirmPress.Moves - s_movesAt} times meanwhile{(FirmPress.Moves == s_movesAt ? " (frozen: the trackpad or Bluetooth)" : " (not frozen: a report went missing)")}");
        s_lastReportMs = now;
        s_movesAt = FirmPress.Moves;

        // RAWHID after the header: dwSizeHid, dwCount, then dwCount reports
        uint sizeHid = *(uint*)(s_buffer + headerSize);
        uint count = *(uint*)(s_buffer + headerSize + 4);
        byte* reports = s_buffer + headerSize + 8;
        for (uint i = 0; i < count; i++)
            ParseReport(device, reports + i * sizeHid, sizeHid);
        s_lastTouching = s_frameTouch;
    }

    private const int GapMs = 150;
    private static long s_lastReportMs, s_movesAt;
    private static bool s_lastTouching;

    private static void ParseReport(Device d, byte* report, uint length)
    {
        // Hybrid reporting: the first report of a frame carries the total contact count, the next ones 0.
        uint contacts = 0;
        Native.HidP_GetUsageValue(Native.HidP_Input, PageDigitizer, 0, UsageContactCount, &contacts, d.Preparsed, report, length);
        if (contacts > 0 || s_pending <= 0)
        {
            s_pending = (int)contacts;
            s_frameTouch = false;
            s_framePressure = -1;
            s_frameFingers = 0;
            s_buildingCount = 0;
            // the physical button (the click itself; Windows' tap-to-click never sets it)
            s_frameButton = false;
            uint bn = 8;
            ushort* buttons = stackalloc ushort[8];
            if (Native.HidP_GetUsages(Native.HidP_Input, PageButton, 0, buttons, &bn, d.Preparsed, report, length) == Native.HIDP_STATUS_SUCCESS)
                for (int i = 0; i < bn; i++)
                    s_frameButton |= buttons[i] == 1;
            ButtonKnown |= s_frameButton;
        }

        ushort* usages = stackalloc ushort[16];
        foreach (ushort link in d.Fingers)
        {
            if (s_pending <= 0)
                break;
            s_pending--;
            uint n = 16;
            bool tip = false, sure = false;
            if (Native.HidP_GetUsages(Native.HidP_Input, PageDigitizer, link, usages, &n, d.Preparsed, report, length) == Native.HIDP_STATUS_SUCCESS)
                for (int i = 0; i < n; i++)
                {
                    tip |= usages[i] == UsageTipSwitch;
                    sure |= usages[i] == UsageConfidence;
                }
            if (!tip)
                continue;
            s_frameTouch = true;
            s_frameFingers++;
            uint pressure = 0, x = 0, y = 0, id = 0;
            Native.HidP_GetUsageValue(Native.HidP_Input, PageDigitizer, link, UsagePressure, &pressure, d.Preparsed, report, length);
            Native.HidP_GetUsageValue(Native.HidP_Input, PageDigitizer, link, UsageContactId, &id, d.Preparsed, report, length);
            Native.HidP_GetUsageValue(Native.HidP_Input, PageGenericDesktop, link, UsageX, &x, d.Preparsed, report, length);
            Native.HidP_GetUsageValue(Native.HidP_Input, PageGenericDesktop, link, UsageY, &y, d.Preparsed, report, length);
            float fx = Math.Clamp((float)((int)x - d.MinX) / Math.Max(1, d.MaxX - d.MinX), 0, 1);
            float fy = Math.Clamp((float)((int)y - d.MinY) / Math.Max(1, d.MaxY - d.MinY), 0, 1);
            if (s_buildingCount < MaxContacts)
            {
                uint kind = 0, major = 0, minor = 0;
                Native.HidP_GetUsageValue(Native.HidP_Input, PageVendor, link, VendorFingerType, &kind, d.Preparsed, report, length);
                bool sized = Native.HidP_GetUsageValue(Native.HidP_Input, PageVendor, link, VendorTouchMajor, &major, d.Preparsed, report, length) == Native.HIDP_STATUS_SUCCESS && major > 0;
                Native.HidP_GetUsageValue(Native.HidP_Input, PageVendor, link, VendorTouchMinor, &minor, d.Preparsed, report, length);
                // the touch's length and width (raw << 2, as the Width usage), in mm as the settings app has them
                float mm = sized ? (major << 2) * d.ContactMm : 0, wide = (minor << 2) * d.ContactMm;
                s_building[s_buildingCount++] = new Contact((int)id, (int)pressure, fx, fy, sized ? mm >= PalmMm : !sure || kind == 6) { Mm = mm, WideMm = wide };
            }
            if ((int)pressure > s_framePressure)
            {
                s_framePressure = (int)pressure;
                s_frameX = fx;
                s_frameY = fy;
            }
        }

        if (s_pending <= 0)
        {
            Array.Copy(s_building, Contacts, s_buildingCount);
            ContactCount = s_buildingCount;
            Frame?.Invoke(new Touch(s_frameTouch, Math.Max(0, s_framePressure), s_frameFingers, s_frameX, s_frameY, s_frameButton));
        }
    }

    private static Device? GetDevice(IntPtr handle)
    {
        if (s_devices.TryGetValue(handle, out Device? known))
            return known;
        Device? d = Describe(handle);
        s_devices[handle] = d;   // null too: not a touchpad, don't ask again
        return d;
    }

    private static Device? Describe(IntPtr handle)
    {
        uint size = 0;
        Native.GetRawInputDeviceInfo(handle, Native.RIDI_PREPARSEDDATA, null, &size);
        if (size == 0)
            return null;
        IntPtr preparsed = (IntPtr)NativeMemory.Alloc(size);
        Native.HIDP_CAPS caps;
        if (Native.GetRawInputDeviceInfo(handle, Native.RIDI_PREPARSEDDATA, (void*)preparsed, &size) == uint.MaxValue
            || Native.HidP_GetCaps(preparsed, &caps) != Native.HIDP_STATUS_SUCCESS
            || caps.UsagePage != PageDigitizer || caps.Usage != UsageTouchPad)
        {
            NativeMemory.Free((void*)preparsed);
            return null;
        }

        // every finger collection has its own X
        ushort n = 32;
        Native.HIDP_VALUE_CAPS* xs = stackalloc Native.HIDP_VALUE_CAPS[32];
        var fingers = new List<ushort>();
        var d = new Device();
        if (Native.HidP_GetSpecificValueCaps(Native.HidP_Input, PageGenericDesktop, 0, UsageX, xs, &n, preparsed) == Native.HIDP_STATUS_SUCCESS)
            for (int i = 0; i < n; i++)
            {
                if (!fingers.Contains(xs[i].LinkCollection))
                    fingers.Add(xs[i].LinkCollection);
                (d.MinX, d.MaxX) = (xs[i].LogicalMin, xs[i].LogicalMax);
            }
        n = 32;
        if (Native.HidP_GetSpecificValueCaps(Native.HidP_Input, PageGenericDesktop, 0, UsageY, xs, &n, preparsed) == Native.HIDP_STATUS_SUCCESS && n > 0)
            (d.MinY, d.MaxY) = (xs[0].LogicalMin, xs[0].LogicalMax);
        if (fingers.Count == 0)
        {
            NativeMemory.Free((void*)preparsed);
            return null;
        }
        fingers.Sort();
        // a touch's size in mm: by the Width usage's physical size when it has one, else the X axis' (as the settings app)
        static float MmPer(Native.HIDP_VALUE_CAPS c)
        {
            float unit = (c.Units & 0xFF) switch { 0x11 => 10f, 0x13 => 25.4f, _ => 0 };
            int exp = (int)(c.UnitsExp & 0xF);
            if (exp > 7)
                exp -= 16;
            int physical = c.PhysicalMax - c.PhysicalMin, logical = Math.Max(1, c.LogicalMax - c.LogicalMin);
            return unit > 0 && physical > 0 ? physical * MathF.Pow(10, exp) * unit / logical : 0;
        }
        n = 32;
        Native.HIDP_VALUE_CAPS* ws = stackalloc Native.HIDP_VALUE_CAPS[32];
        float per = 0;
        if (Native.HidP_GetSpecificValueCaps(Native.HidP_Input, PageDigitizer, 0, UsageWidth, ws, &n, preparsed) == Native.HIDP_STATUS_SUCCESS && n > 0)
            per = MmPer(ws[0]);
        n = 32;
        if (per <= 0 && Native.HidP_GetSpecificValueCaps(Native.HidP_Input, PageGenericDesktop, 0, UsageX, xs, &n, preparsed) == Native.HIDP_STATUS_SUCCESS && n > 0)
            per = MmPer(xs[0]);
        d.ContactMm = per > 0 ? per : GestureTake.PadW / Math.Max(1, d.MaxX - d.MinX);
        d.Preparsed = preparsed;
        d.Fingers = fingers.ToArray();
        return d;
    }
}

/// <summary>One touch frame: a finger down, the highest pressure, how many fingers, where the pressing one is (0-1), the
/// trackpad's button pressed (a real click, not a tap).</summary>
internal readonly record struct Touch(bool Touching, int Pressure, int Fingers, float X, float Y, bool Button = false);

/// <summary>One finger in a frame: the trackpad's id for it (kept while it stays down), how hard, where (0-1),
/// a palm (the driver's or the trackpad's own word for it).</summary>
internal readonly record struct Contact(int Id, int Pressure, float X, float Y, bool Palm = false)
{
    /// <summary>The touch's length, mm; 0 when not reported.</summary>
    public float Mm { get; init; }
    /// <summary>The touch's width, mm; 0 when not reported.</summary>
    public float WideMm { get; init; }
}
