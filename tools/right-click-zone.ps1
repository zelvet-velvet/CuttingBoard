# The size of Windows' touchpad right-click zone, past the largest in Settings (50 x 33), with Windows' documented call
# (SystemParametersInfo, SPI_SETTOUCHPADPARAMETERS). Percent of the trackpad, from the bottom right corner.
#   right-click-zone.ps1                 shows the size now
#   right-click-zone.ps1 -w 100 -h 40    the whole bottom 40 %
#   right-click-zone.ps1 -w 50 -h 33     Settings' largest again
param([int]$w = -1, [int]$h = -1)
Add-Type @'
using System;
using System.Runtime.InteropServices;
public static class Pad {
    [StructLayout(LayoutKind.Sequential)]
    public struct P { public uint Version, MaxContacts, Legacy, State, Options, Sensitivity, CursorSpeed, Feedback, ClickForce, ZoneW, ZoneH; }
    [DllImport("user32.dll", SetLastError = true)]
    public static extern bool SystemParametersInfoW(uint action, uint size, ref P p, uint flags);
}
'@
$p = New-Object Pad+P
$p.Version = 1
$size = [Runtime.InteropServices.Marshal]::SizeOf($p)
if (-not [Pad]::SystemParametersInfoW(0xAE, $size, [ref]$p, 0)) { throw "read failed, error $([Runtime.InteropServices.Marshal]::GetLastWin32Error())" }
"now: $($p.ZoneW) % wide, $($p.ZoneH) % high (cursor speed $($p.CursorSpeed), feedback $($p.Feedback), click force $($p.ClickForce), options 0x$('{0:X}' -f $p.Options))"
if ($w -lt 0 -and $h -lt 0) { return }
if ($w -ge 0) { $p.ZoneW = [Math]::Min($w, 100) }
if ($h -ge 0) { $p.ZoneH = [Math]::Min($h, 100) }
if (-not [Pad]::SystemParametersInfoW(0xAF, $size, [ref]$p, 3)) { throw "change failed, error $([Runtime.InteropServices.Marshal]::GetLastWin32Error())" }
"set: $($p.ZoneW) % wide, $($p.ZoneH) % high"
