using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace CuttingBoard.Agent;

internal enum Connection { None, Bluetooth, Usb }

internal enum BatteryProblem
{
    None,
    /// <summary>Neither driver interface exists: trackpad off, disconnected, or driver not installed.</summary>
    NotFound,
    /// <summary>The driver refuses a normal user: <c>AllowNonAdminAccess</c> is not set.</summary>
    NoAccess,
    /// <summary>The interface exists but the request failed.</summary>
    Failed,
    /// <summary>Bluetooth: the trackpad is connected but the driver hasn't published a level yet
    /// (it does so about once a minute; drivers before battery reporting never do).</summary>
    Pending,
}

internal readonly record struct BatteryReading(int Level, Connection Connection, BatteryProblem Problem)
{
    public bool Ok => Problem == BatteryProblem.None && Level >= 0;
}

/// <summary>
/// Reads the battery level from the MagicTrackpad2ForWindows driver.
/// Bluetooth: the filter driver publishes the level every 60 s as the Windows device property
/// System.Devices.BatteryLife on the trackpad's HID device, which any user may read; its control
/// device is admin-only by design. USB: command 0x01 on the USB driver's named pipe, which a normal
/// user may open only with the driver option <c>AllowNonAdminAccess = 1</c>.
/// </summary>
internal static unsafe class Battery
{
    private const string UsbPipe = @"\\.\pipe\AmtPtpControlPanelUsbUmInterface";

    // System.Devices.BatteryLife (PKEY_Devices_BatteryLife), a BYTE percentage.
    private static readonly Guid BatteryLifeFmtid =
        new(0x49cd1f76, 0x5626, 0x4b17, 0xa4, 0xe8, 0x18, 0xb4, 0xaa, 0x1a, 0x22, 0x13);
    private const uint BatteryLifePid = 10;

    // The Bluetooth trackpad's HID collection the filter driver sits on: Magic Trackpad 2
    // (PID 0265) and the USB-C model (PID 0324), Bluetooth HID service {00001124-...}.
    private const string BtHidPrefix = @"HID\{00001124-0000-1000-8000-00805F9B34FB}_VID&0001004C_PID&";
    private static readonly string[] BtHidPids = { "0265&COL01", "0324&COL01" };

    private const byte UsbCmdGetBattery = 0x01;
    private const byte UsbStatusOk = 0x00;

    private static Connection s_last = Connection.Bluetooth;

    /// <summary>Tries the connection that answered last time first. Never blocks longer than ~250 ms.</summary>
    public static BatteryReading Read()
    {
        BatteryReading first = s_last == Connection.Usb ? ReadUsb() : ReadBluetooth();
        if (first.Ok)
            return first;

        BatteryReading second = s_last == Connection.Usb ? ReadBluetooth() : ReadUsb();
        if (second.Ok)
        {
            s_last = second.Connection;
            return second;
        }

        // Report the most useful problem: "no access" tells the user what to do.
        if (first.Problem == BatteryProblem.NoAccess || second.Problem == BatteryProblem.NoAccess)
            return new BatteryReading(-1, Connection.None, BatteryProblem.NoAccess);
        if (first.Problem == BatteryProblem.Pending || second.Problem == BatteryProblem.Pending)
            return new BatteryReading(-1, Connection.None, BatteryProblem.Pending);
        if (first.Problem == BatteryProblem.Failed || second.Problem == BatteryProblem.Failed)
            return new BatteryReading(-1, Connection.None, BatteryProblem.Failed);
        return new BatteryReading(-1, Connection.None, BatteryProblem.NotFound);
    }

    /// <summary>
    /// The level from the trackpad's HID collection that carries it. The trackpad can show as more than one matching
    /// collection (e.g. <c>…COL01\A&…</c> with the level and <c>…COL01&COL01\B&…</c> without), in any order, so
    /// every match is tried: the first with a level wins; none yet with any present means Pending.
    /// </summary>
    private static BatteryReading ReadBluetooth()
    {
        List<string> ids = FindBluetoothTrackpads();
        bool pending = false, found = false;
        foreach (string id in ids)
        {
            if (Native.CM_Locate_DevNode(out uint devInst, id, Native.CM_LOCATE_DEVNODE_NORMAL) != Native.CR_SUCCESS)
                continue;
            found = true;
            Native.DEVPROPKEY key = new() { fmtid = BatteryLifeFmtid, pid = BatteryLifePid };
            byte level = 0;
            uint size = 1;
            uint cr = Native.CM_Get_DevNode_Property(devInst, &key, out uint type, &level, ref size, 0);
            if (cr == Native.CR_SUCCESS && type == Native.DEVPROP_TYPE_BYTE && size == 1 && level <= 100)
                return new BatteryReading(level, Connection.Bluetooth, BatteryProblem.None);
            if (cr == Native.CR_NO_SUCH_VALUE)
                pending = true;
        }
        if (!found)
            return new BatteryReading(-1, Connection.Bluetooth, BatteryProblem.NotFound);
        return new BatteryReading(-1, Connection.Bluetooth, pending ? BatteryProblem.Pending : BatteryProblem.Failed);
    }

    /// <summary>The instance ids of a present Bluetooth Magic Trackpad's HID collections (empty: none).</summary>
    private static List<string> FindBluetoothTrackpads()
    {
        var found = new List<string>();
        const uint flags = Native.CM_GETIDLIST_FILTER_ENUMERATOR | Native.CM_GETIDLIST_FILTER_PRESENT;
        for (int attempt = 0; attempt < 3; attempt++)
        {
            if (Native.CM_Get_Device_ID_List_Size(out uint length, "HID", flags) != Native.CR_SUCCESS || length == 0)
                return found;

            char[] buffer = new char[length];
            uint cr;
            fixed (char* p = buffer)
                cr = Native.CM_Get_Device_ID_List("HID", p, length, flags);
            if (cr == Native.CR_BUFFER_SMALL)
                continue; // a device arrived between the two calls
            if (cr != Native.CR_SUCCESS)
                return found;

            // A multi-string: ids separated by '\0', ended by an empty one.
            foreach (string id in new string(buffer).Split('\0', StringSplitOptions.RemoveEmptyEntries))
            {
                if (!id.StartsWith(BtHidPrefix, StringComparison.OrdinalIgnoreCase))
                    continue;
                foreach (string pid in BtHidPids)
                    if (id.AsSpan(BtHidPrefix.Length).StartsWith(pid, StringComparison.OrdinalIgnoreCase))
                    {
                        found.Add(id);
                        break;
                    }
            }
            return found;
        }
        return found;
    }

    private static BatteryReading ReadUsb()
    {
        IntPtr h = OpenPipe();
        if (h == Native.INVALID_HANDLE_VALUE)
            return Fail(Connection.Usb, Marshal.GetLastPInvokeError());

        try
        {
            byte cmd = UsbCmdGetBattery;
            uint n = 0;
            if (!Native.WriteFile(h, &cmd, 1, &n, IntPtr.Zero) || n != 1)
                return Fail(Connection.Usb, Marshal.GetLastPInvokeError());

            // Reply: [status][payload].
            byte* reply = stackalloc byte[2];
            uint got = 0;
            while (got < 2)
            {
                if (!Native.ReadFile(h, reply + got, 2 - got, &n, IntPtr.Zero) || n == 0)
                    return Fail(Connection.Usb, Marshal.GetLastPInvokeError());
                got += n;
            }

            if (reply[0] != UsbStatusOk)
                return new BatteryReading(-1, Connection.Usb, BatteryProblem.Failed);
            return new BatteryReading(Math.Min((int)reply[1], 100), Connection.Usb, BatteryProblem.None);
        }
        finally
        {
            Native.CloseHandle(h);
        }
    }

    /// <summary>Opens the pipe directly: fails at once when it doesn't exist, waits briefly only when busy.</summary>
    private static IntPtr OpenPipe()
    {
        for (int attempt = 0; attempt < 2; attempt++)
        {
            IntPtr h = Native.CreateFile(UsbPipe, Native.GENERIC_READ | Native.GENERIC_WRITE, 0, IntPtr.Zero,
                Native.OPEN_EXISTING, 0, IntPtr.Zero);
            if (h != Native.INVALID_HANDLE_VALUE)
                return h;
            if (Marshal.GetLastPInvokeError() != Native.ERROR_PIPE_BUSY || !Native.WaitNamedPipe(UsbPipe, 250))
                break;
        }
        return Native.INVALID_HANDLE_VALUE;
    }

    private static BatteryReading Fail(Connection c, int error) => new(-1, c, error switch
    {
        Native.ERROR_FILE_NOT_FOUND or Native.ERROR_PATH_NOT_FOUND => BatteryProblem.NotFound,
        Native.ERROR_ACCESS_DENIED => BatteryProblem.NoAccess,
        _ => BatteryProblem.Failed,
    });
}
