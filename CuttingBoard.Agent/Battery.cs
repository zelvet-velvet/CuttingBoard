using System;
using System.Collections.Generic;
using System.Linq;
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

/// <summary>Whether the trackpad is on a charger or cable. Unknown: it didn't say (not read, or a model without the report).</summary>
internal enum Power { Unknown, Battery, External }

internal readonly record struct BatteryReading(int Level, Connection Connection, BatteryProblem Problem, Power Power = Power.Unknown)
{
    public bool Ok => Problem == BatteryProblem.None && Level >= 0;

    /// <summary>On a charger or cable and not full yet.</summary>
    public bool Charging => Ok && Power == Power.External && Level < 100;

    /// <summary>On a charger or cable and full.</summary>
    public bool Charged => Ok && Power == Power.External && Level >= 100;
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

    // The Bluetooth device's "connected" flag (DEVPKEY {83DA6326-…}, 15 on BTHENUM\DEV_<address>), a BOOLEAN: False within a
    // second of the trackpad going off, while its HID collections and their last BatteryLife stay ~30 s more (seen
    // 2026-12-18). The device node stays while paired.
    private static readonly Guid ConnectedFmtid = new(0x83da6326, 0x97a6, 0x4088, 0x94, 0x53, 0xa1, 0x92, 0x3f, 0x57, 0x3b, 0x29);
    private const uint ConnectedPid = 15;
    private static string? s_btDevice;   // BTHENUM\DEV_<address>\…, found once from the trackpad's HID collection

    // The trackpad's own battery report 0x90, [0x90, status, level], answered on its vendor collection (COL02, usage page
    // FF00 / 0014), which a normal user may open: no driver change needed. Status bit 1 (0x02) is set while a charger or
    // cable gives power. Read on the USB-C model 2026-12-29: 90-04-2D on battery, 90-03-2D plugged in at the same 45 %;
    // the Linux magicmouse patches (2026-07) and mmarfil/magic-trackpad-battery read bit 1 the same way. Bits 0 and 2
    // are not relied on (bit 0 was set while charging at 45 %, not only when full).
    private const byte BatteryReportId = 0x90, StatusExternalPower = 0x02;
    private static readonly string[] BtVendorPids = { "0265&COL02", "0324&COL02" };
    private static readonly Guid HidInterface = new(0x4d1e55b2, 0xf16f, 0x11cf, 0x88, 0xcb, 0x00, 0x11, 0x11, 0x00, 0x00, 0x30);
    private static string? s_reportPath;   // the vendor collection's interface path, found once while it stays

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
        if (BluetoothLink() == false)
            return new BatteryReading(-1, Connection.Bluetooth, BatteryProblem.NotFound);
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
                return new BatteryReading(level, Connection.Bluetooth, BatteryProblem.None, ReadReport()?.Power ?? Power.Unknown);
            if (cr == Native.CR_NO_SUCH_VALUE)
                pending = true;
        }
        if (!found)
            return new BatteryReading(-1, Connection.Bluetooth, BatteryProblem.NotFound);
        // the driver hasn't published a level yet: the trackpad's own report has one
        if (ReadReport() is (int now, Power power))
            return new BatteryReading(now, Connection.Bluetooth, BatteryProblem.None, power);
        return new BatteryReading(-1, Connection.Bluetooth, pending ? BatteryProblem.Pending : BatteryProblem.Failed);
    }

    /// <summary>
    /// Whether the paired Bluetooth trackpad is connected now, from its Bluetooth device's flag; null when not known (none
    /// paired and present yet, or Windows doesn't say). Cheap: one property read once the device is found.
    /// </summary>
    public static bool? BluetoothLink()
    {
        string? id = s_btDevice ?? FindBluetoothDevice();
        if (id is null)
            return null;
        if (Native.CM_Locate_DevNode(out uint devInst, id, Native.CM_LOCATE_DEVNODE_NORMAL) != Native.CR_SUCCESS)
        {
            s_btDevice = null;   // unpaired: found again from the HID collection
            return null;
        }
        Native.DEVPROPKEY key = new() { fmtid = ConnectedFmtid, pid = ConnectedPid };
        byte value = 0;
        uint size = 1;
        uint cr = Native.CM_Get_DevNode_Property(devInst, &key, out uint type, &value, ref size, 0);
        return cr == Native.CR_SUCCESS && type == Native.DEVPROP_TYPE_BOOLEAN && size == 1 ? value != 0 : null;
    }

    /// <summary>
    /// The trackpad's Bluetooth device, from a present HID collection: its parent is the Bluetooth HID service,
    /// <c>BTHENUM\{00001124-…}_VID&amp;…\9&amp;8E04A68&amp;0&amp;04B5B27AE72C_C00000000</c>; the device is its sibling
    /// <c>BTHENUM\DEV_04B5B27AE72C\9&amp;8E04A68&amp;0&amp;BLUETOOTHDEVICE_04B5B27AE72C</c>.
    /// </summary>
    private static string? FindBluetoothDevice()
    {
        char* buffer = stackalloc char[400];
        foreach (string hid in FindBluetoothTrackpads())
        {
            if (Native.CM_Locate_DevNode(out uint devInst, hid, Native.CM_LOCATE_DEVNODE_NORMAL) != Native.CR_SUCCESS
                || Native.CM_Get_Parent(out uint parent, devInst, 0) != Native.CR_SUCCESS
                || Native.CM_Get_Device_ID(parent, buffer, 400, 0) != Native.CR_SUCCESS)
                continue;
            string service = new(buffer);
            int slash = service.LastIndexOf('\\'), amp = service.LastIndexOf('&'), under = service.LastIndexOf('_');
            if (slash < 0 || amp < slash || under < amp)
                continue;
            string prefix = service[(slash + 1)..(amp + 1)], address = service[(amp + 1)..under];
            string device = $"BTHENUM\\DEV_{address}\\{prefix}BLUETOOTHDEVICE_{address}";
            if (Native.CM_Locate_DevNode(out _, device, Native.CM_LOCATE_DEVNODE_NORMAL) == Native.CR_SUCCESS)
                return s_btDevice = device;
        }
        return null;
    }

    /// <summary>Whether the Bluetooth trackpad is on power, asked of it now (a 3-byte report); null when it can't say.
    /// Safe from any thread.</summary>
    public static Power? ReadPower() => ReadReport()?.Power;

    /// <summary>The level and power from the trackpad's battery report over Bluetooth, asked of it directly; null when
    /// it can't be read (no vendor collection, or the trackpad didn't answer).</summary>
    private static (int Level, Power Power)? ReadReport()
    {
        for (int attempt = 0; attempt < 2; attempt++)
        {
            string? path = s_reportPath ??= FindReportPath();
            if (path is null)
                return null;
            // no read or write access: a HID collection may still be asked for a report so, and the system's own
            // handle on it doesn't conflict
            IntPtr h = Native.CreateFile(path, 0, Native.FILE_SHARE_READ | Native.FILE_SHARE_WRITE, IntPtr.Zero,
                Native.OPEN_EXISTING, 0, IntPtr.Zero);
            if (h == Native.INVALID_HANDLE_VALUE)
            {
                s_reportPath = null;   // gone (unpaired, reconnected under a new path): found again once
                continue;
            }
            try
            {
                byte* report = stackalloc byte[3];
                report[0] = BatteryReportId;
                report[1] = report[2] = 0;
                if (!Native.HidD_GetInputReport(h, report, 3) || report[0] != BatteryReportId || report[2] > 100)
                    return null;
                return (report[2], (report[1] & StatusExternalPower) != 0 ? Power.External : Power.Battery);
            }
            finally
            {
                Native.CloseHandle(h);
            }
        }
        return null;
    }

    /// <summary>The interface path of a present Bluetooth trackpad's vendor collection (COL02), or null.</summary>
    private static string? FindReportPath()
    {
        foreach (string id in FindBluetoothCollections(BtVendorPids))
        {
            Guid hid = HidInterface;
            if (Native.CM_Get_Device_Interface_List_Size(out uint length, &hid, id, Native.CM_GET_DEVICE_INTERFACE_LIST_PRESENT) != Native.CR_SUCCESS
                || length <= 1)
                continue;
            char[] buffer = new char[length];
            uint cr;
            fixed (char* p = buffer)
                cr = Native.CM_Get_Device_Interface_List(&hid, id, p, length, Native.CM_GET_DEVICE_INTERFACE_LIST_PRESENT);
            if (cr != Native.CR_SUCCESS)
                continue;
            string first = new string(buffer).Split('\0', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "";
            if (first.Length > 0)
                return first;
        }
        return null;
    }

    /// <summary>The instance ids of a present Bluetooth Magic Trackpad's HID collections (empty: none).</summary>
    private static List<string> FindBluetoothTrackpads() => FindBluetoothCollections(BtHidPids);

    /// <summary>The instance ids of a present Bluetooth Magic Trackpad's HID collections whose id goes on with one of
    /// <paramref name="pids"/> (empty: none).</summary>
    private static List<string> FindBluetoothCollections(string[] pids)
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
                foreach (string pid in pids)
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
            // on the cable it has power
            return new BatteryReading(Math.Min((int)reply[1], 100), Connection.Usb, BatteryProblem.None, Power.External);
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
