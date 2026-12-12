using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace CuttingBoard.Agent;

/// <summary>
/// The trackpad's touch frames through Raw Input, decoded with the HID parser (no driver access): per frame, whether a
/// finger touches and the highest finger pressure. A lean copy of the settings app's TouchpadReader for the agent
/// (NativeAOT, no delegates): only what the firm press needs. Input reaches the window given to Start even while
/// another app is in front (RIDEV_INPUTSINK).
/// </summary>
internal static unsafe class TouchReader
{
    private const ushort PageGenericDesktop = 0x01, PageDigitizer = 0x0D;
    private const ushort UsageX = 0x30, UsageTouchPad = 0x05, UsagePressure = 0x30, UsageTipSwitch = 0x42, UsageContactCount = 0x54;

    private sealed class Device
    {
        public IntPtr Preparsed;
        public ushort[] Fingers = Array.Empty<ushort>();   // the link collections holding one finger each
    }

    private static readonly Dictionary<IntPtr, Device?> s_devices = new();
    private static byte* s_buffer;
    private static uint s_bufferSize;
    private static int s_pending;        // contacts still to come in this frame (hybrid reporting)
    private static bool s_frameTouch;
    private static int s_framePressure;

    /// <summary>A whole frame: does a finger touch, and the highest pressure of the touching fingers (0-255).</summary>
    public static Action<bool, int>? Frame;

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

        // RAWHID after the header: dwSizeHid, dwCount, then dwCount reports
        uint sizeHid = *(uint*)(s_buffer + headerSize);
        uint count = *(uint*)(s_buffer + headerSize + 4);
        byte* reports = s_buffer + headerSize + 8;
        for (uint i = 0; i < count; i++)
            ParseReport(device, reports + i * sizeHid, sizeHid);
    }

    private static void ParseReport(Device d, byte* report, uint length)
    {
        // Hybrid reporting: the first report of a frame carries the total contact count, the next ones 0.
        uint contacts = 0;
        Native.HidP_GetUsageValue(Native.HidP_Input, PageDigitizer, 0, UsageContactCount, &contacts, d.Preparsed, report, length);
        if (contacts > 0 || s_pending <= 0)
        {
            s_pending = (int)contacts;
            s_frameTouch = false;
            s_framePressure = 0;
        }

        ushort* usages = stackalloc ushort[16];
        foreach (ushort link in d.Fingers)
        {
            if (s_pending <= 0)
                break;
            s_pending--;
            uint n = 16;
            bool tip = false;
            if (Native.HidP_GetUsages(Native.HidP_Input, PageDigitizer, link, usages, &n, d.Preparsed, report, length) == Native.HIDP_STATUS_SUCCESS)
                for (int i = 0; i < n; i++)
                    tip |= usages[i] == UsageTipSwitch;
            if (!tip)
                continue;
            s_frameTouch = true;
            uint pressure = 0;
            if (Native.HidP_GetUsageValue(Native.HidP_Input, PageDigitizer, link, UsagePressure, &pressure, d.Preparsed, report, length) == Native.HIDP_STATUS_SUCCESS)
                s_framePressure = Math.Max(s_framePressure, (int)pressure);
        }

        if (s_pending <= 0)
            Frame?.Invoke(s_frameTouch, s_framePressure);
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
        if (Native.HidP_GetSpecificValueCaps(Native.HidP_Input, PageGenericDesktop, 0, UsageX, xs, &n, preparsed) == Native.HIDP_STATUS_SUCCESS)
            for (int i = 0; i < n; i++)
                if (!fingers.Contains(xs[i].LinkCollection))
                    fingers.Add(xs[i].LinkCollection);
        if (fingers.Count == 0)
        {
            NativeMemory.Free((void*)preparsed);
            return null;
        }
        fingers.Sort();
        return new Device { Preparsed = preparsed, Fingers = fingers.ToArray() };
    }
}
