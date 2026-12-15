using System;
using System.Runtime.InteropServices;

namespace CuttingBoard.Agent;

/// <summary>Win32 and HID calls for touch input, the mouse hook and injected input (the firm press).</summary>
internal static unsafe partial class Native
{
    // ---------------------------------------------------------------- raw input
    public const uint WM_INPUT = 0x00FF;
    public const uint RID_INPUT = 0x10000003;
    public const uint RIM_TYPEHID = 2;
    public const uint RIDI_PREPARSEDDATA = 0x20000005;
    public const uint RIDEV_REMOVE = 0x00000001, RIDEV_INPUTSINK = 0x00000100;

    [StructLayout(LayoutKind.Sequential)]
    public struct RAWINPUTDEVICE
    {
        public ushort usUsagePage;
        public ushort usUsage;
        public uint dwFlags;
        public IntPtr hwndTarget;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct RAWINPUTHEADER
    {
        public uint dwType;
        public uint dwSize;
        public IntPtr hDevice;
        public IntPtr wParam;
    }

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool RegisterRawInputDevices(RAWINPUTDEVICE* devices, uint count, uint size);

    [LibraryImport("user32.dll")]
    public static partial uint GetRawInputData(IntPtr rawInput, uint command, void* data, uint* size, uint headerSize);

    [LibraryImport("user32.dll", EntryPoint = "GetRawInputDeviceInfoW")]
    public static partial uint GetRawInputDeviceInfo(IntPtr device, uint command, void* data, uint* size);

    // ---------------------------------------------------------------- HID parser
    public const int HIDP_STATUS_SUCCESS = 0x00110000;
    public const int HidP_Input = 0;

    [StructLayout(LayoutKind.Sequential)]
    public struct HIDP_CAPS
    {
        public ushort Usage, UsagePage, InputReportByteLength, OutputReportByteLength, FeatureReportByteLength;
        public fixed ushort Reserved[17];
        public ushort NumberLinkCollectionNodes, NumberInputButtonCaps, NumberInputValueCaps, NumberInputDataIndices,
            NumberOutputButtonCaps, NumberOutputValueCaps, NumberOutputDataIndices,
            NumberFeatureButtonCaps, NumberFeatureValueCaps, NumberFeatureDataIndices;
    }

    /// <summary>HIDP_VALUE_CAPS (72 bytes); the Range / NotRange union as its first two words.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct HIDP_VALUE_CAPS
    {
        public ushort UsagePage;
        public byte ReportID, IsAlias;
        public ushort BitField, LinkCollection, LinkUsage, LinkUsagePage;
        public byte IsRange, IsStringRange, IsDesignatorRange, IsAbsolute, HasNull, Reserved;
        public ushort BitSize, ReportCount;
        public fixed ushort Reserved2[5];
        public uint UnitsExp, Units;
        public int LogicalMin, LogicalMax, PhysicalMin, PhysicalMax;
        public ushort UsageMin, UsageMax;   // NotRange: Usage, Reserved1
        public fixed ushort RangeRest[6];
    }

    [LibraryImport("hid.dll")]
    public static partial int HidP_GetCaps(IntPtr preparsed, HIDP_CAPS* caps);

    [LibraryImport("hid.dll")]
    public static partial int HidP_GetSpecificValueCaps(int reportType, ushort usagePage, ushort link, ushort usage,
        HIDP_VALUE_CAPS* caps, ushort* length, IntPtr preparsed);

    [LibraryImport("hid.dll")]
    public static partial int HidP_GetUsageValue(int reportType, ushort usagePage, ushort link, ushort usage, uint* value,
        IntPtr preparsed, byte* report, uint length);

    [LibraryImport("hid.dll")]
    public static partial int HidP_GetUsages(int reportType, ushort usagePage, ushort link, ushort* usages, uint* count,
        IntPtr preparsed, byte* report, uint length);

    // ---------------------------------------------------------------- mouse hook
    public const int WH_MOUSE_LL = 14;
    public const uint WM_MOUSEMOVE = 0x0200, WM_LBUTTONDOWN = 0x0201, WM_LBUTTONUP = 0x0202, WM_RBUTTONDOWN = 0x0204, WM_RBUTTONUP = 0x0205,
        WM_MBUTTONDOWN = 0x0207, WM_MBUTTONUP = 0x0208, WM_MOUSEWHEEL = 0x020A, WM_MOUSEHWHEEL = 0x020E;
    public const uint LLMHF_INJECTED = 0x01;

    [StructLayout(LayoutKind.Sequential)]
    public struct MSLLHOOKSTRUCT
    {
        public int X, Y;
        public uint mouseData, flags, time;
        public nuint dwExtraInfo;
    }

    [LibraryImport("user32.dll", EntryPoint = "SetWindowsHookExW", SetLastError = true)]
    public static partial IntPtr SetWindowsHookEx(int id, delegate* unmanaged<int, IntPtr, IntPtr, IntPtr> proc, IntPtr module, uint thread);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool UnhookWindowsHookEx(IntPtr hook);

    [LibraryImport("user32.dll")]
    public static partial IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr wParam, IntPtr lParam);

    // ---------------------------------------------------------------- injected input
    public const uint INPUT_MOUSE = 0, INPUT_KEYBOARD = 1;
    public const uint MOUSEEVENTF_LEFTDOWN = 0x0002, MOUSEEVENTF_LEFTUP = 0x0004, MOUSEEVENTF_RIGHTDOWN = 0x0008, MOUSEEVENTF_RIGHTUP = 0x0010;
    public const uint KEYEVENTF_EXTENDEDKEY = 0x0001, KEYEVENTF_KEYUP = 0x0002;

    [StructLayout(LayoutKind.Sequential)]
    public struct MOUSEINPUT
    {
        public int dx, dy;
        public uint mouseData, dwFlags, time;
        public nuint dwExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct KEYBDINPUT
    {
        public ushort wVk, wScan;
        public uint dwFlags, time;
        public nuint dwExtraInfo;
    }

    [StructLayout(LayoutKind.Explicit)]
    public struct INPUTUNION
    {
        [FieldOffset(0)] public MOUSEINPUT mi;
        [FieldOffset(0)] public KEYBDINPUT ki;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct INPUT
    {
        public uint type;
        public INPUTUNION u;
    }

    /// <summary>A virtual key's scan code (type 0): many games read that, not the key.</summary>
    [LibraryImport("user32.dll", EntryPoint = "MapVirtualKeyW")]
    public static partial uint MapVirtualKey(uint code, uint type);

    [LibraryImport("user32.dll", SetLastError = true)]
    public static partial uint SendInput(uint count, INPUT* inputs, int size);

    // ---------------------------------------------------------------- haptic tap
    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool DeviceIoControl(IntPtr device, uint code, void* input, uint inSize, void* output, uint outSize,
        uint* returned, IntPtr overlapped);
}
