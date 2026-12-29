<p align="center"><img src="docs/art/banner-en.png" width="100%" alt="CuttingBoard: slice your trackpad into gestures, zones and a number pad"></p>

<p align="center">
  <a href="#-why-cuttingboard"><img src="docs/art/en-star.svg" height="40" alt="Why"></a>
  <a href="#-features"><img src="docs/art/en-layout-grid.svg" height="40" alt="Features"></a>
  <a href="#-install"><img src="docs/art/en-download.svg" height="40" alt="Install"></a>
  <a href="#-quick-start"><img src="docs/art/en-play.svg" height="40" alt="Start"></a>
  <a href="#-faq"><img src="docs/art/en-circle-help.svg" height="40" alt="FAQ"></a>
  <a href="#-build-from-source"><img src="docs/art/en-hammer.svg" height="40" alt="Build"></a>
</p>
<p align="center">
  <a href="README.zh-TW.md"><img src="docs/art/en-lang.svg" height="28" alt="繁體中文"></a>
  <img src="docs/art/en-windows.svg" height="28" alt="Windows 11">
  <a href="https://github.com/vitoplantamura/MagicTrackpad2ForWindows/releases"><img src="docs/art/en-driver.svg" height="28" alt="Needs the MagicTrackpad2ForWindows driver"></a>
  <a href="LICENSE"><img src="docs/art/en-license.svg" height="28" alt="GPLv2 license"></a>
</p>

CuttingBoard runs on top of the [MagicTrackpad2ForWindows](https://github.com/vitoplantamura/MagicTrackpad2ForWindows) driver by Vito Plantamura, which is signed by Microsoft and supports the Magic Trackpad 2 over USB (Lightning and USB-C) and Bluetooth. CuttingBoard adds a settings app that explains every option, plus new ways to use the surface, and leaves the driver as it is.

- **Click the way you like**: drag a dot on a feel pad from light to firm, or go silent, and feel each change right away.
- **More from one surface**: press firmly and draw a shape to run a gesture, draw zones of any size with their own action, or turn the whole surface into a number pad.
- **Always at hand**: the battery level sits in the tray, and every feature is one click away in its flyout.

<p align="center"><img src="docs/art/en-overview.png" width="100%" alt="See every finger, live: Where it touches, how big it is and how hard it presses."></p>

## <img src="docs/art/icons/star.svg" width="20" height="20" alt=""> Why CuttingBoard

The other way to use a Magic Trackpad on Windows is [Magic Utilities](https://magicutilities.net/magic-trackpad/features), a paid app with its own driver. How they compare:

| | CuttingBoard | Magic Utilities |
| :--- | :--- | :--- |
| **Price** | **Free and open source** (GPLv2) | Paid licence per device for 1, 2 or 5 years, 28-day trial |
| **Gestures** | **Shapes you draw yourself**, five-finger slides, looping desktops | A fixed set, several of them configurable |
| **Zones** | **Anywhere on the surface**, by tap or press | Up to 3 button areas along the bottom |
| **Click feel** | **Strength, snap and thump**, or silent | Click pressure, or silent |
| **Per-app profiles** | **Yes** | Not listed |
| **Number pad** | **Yes** | Not listed |
| **Battery** | In the tray, with a low battery alert | Indicator, with custom alerts |
| **Setup** | The driver first, then CuttingBoard (no release yet: build it) | **One installer** |
| **Devices** | Magic Trackpad 2, Lightning and USB-C | **Any Magic Trackpad, Magic Mouse and Magic Keyboard** |

<sub>Magic Utilities as its website described it on 18 December 2026; "Not listed" means we found no mention of it there.</sub>

## <img src="docs/art/icons/layout-grid.svg" width="20" height="20" alt=""> Features

### In the tray

<p align="center"><img src="docs/art/en-flyout.png" width="100%" alt="Everything, one click away: Click the tray icon for the battery and your features."></p>

- **Battery**: the level as a bar or as digits, in your theme's colours; hover to see the % and how it's connected.
- **Flyout**: one click shows the battery and your features as tiles; click a tile to turn it on or off, or click **Open CuttingBoard**.
- **Menu**: right-click to start with Windows, or change the icon's style and colour.

### Click and pointer

<p align="center"><img src="docs/art/en-click.png" width="100%" alt="A click that feels right: Light to firm, a mix of your own, or silent."></p>

- **Click feel**: Light, Medium, Firm, or your own on a feel pad (Snap across, Intensity up, Thump on the side). Silent clicks too.
- **Pointer**: stop the pointer as a finger lifts, ignore hovering fingers, palm rejection, hold the pointer still on a click. The page measures how your fingers lift off, so you can tune it to your hand.
- **Live view**: every finger on the trackpad, with its size and pressure, drawn as you touch.

### Gestures

<p align="center"><img src="docs/art/en-gesture-editor-1.png" width="100%" alt="Draw it, and it runs: Draw your own shape three times, then pick what it does."></p>

- **Firm press, then draw**: press harder than a click, then draw a shape you recorded to run its action: open an app, press keys, change a setting.
- **Five-finger slides**: volume, brightness or playback, in steps you feel.
- **Loop desktops**: Windows' four-finger swipe wraps around from the last desktop to the first.

### Zones and profiles

<p align="center"><img src="docs/art/en-zones.png" width="100%" alt="Zones of any size, anywhere: Draw one, move it, resize it, then pick what it does."></p>

- **Zones**: corners, edges or any rectangle, each with its own tap or press action, snapping to the edges as you draw.
- **Profiles**: a set of zones for each app, and a default one for everywhere else. Game profiles are off by default and never send clicks or movement of their own.

### Number pad

<p align="center"><img src="docs/art/en-number-pad.png" width="100%" alt="A number pad under your fingers: Hold the corner to start, type, and hold it again to stop."></p>

- **The surface as a keypad**: hold a corner to turn it on (or pick another trigger), type by clicking or tapping, and hold Enter to turn it off.
- **Felt and shown**: a haptic tap on each key, and a small on-screen pill for Num Lock.

### Tap back

- **What you feel, and when**: pick a tap pattern for each moment (a gesture runs, a slide steps, a key types): 12 built in, or make your own.

**[More screenshots](docs/SCREENSHOTS.md)**

## <img src="docs/art/icons/download.svg" width="20" height="20" alt=""> Install

1. Install the **MagicTrackpad2ForWindows driver** from its [releases](https://github.com/vitoplantamura/MagicTrackpad2ForWindows/releases). Windows 11; Windows 10 through the [driver's workaround](https://github.com/vitoplantamura/MagicTrackpad2ForWindows#note-about-windows-10).
2. Download CuttingBoard from [Releases](https://github.com/zelvet-velvet/CuttingBoard/releases) and unzip it into a folder of its own (coming with the first release).

## <img src="docs/art/icons/play.svg" width="20" height="20" alt=""> Quick start

1. Run `CuttingBoard.Agent.exe` (no admin). The battery appears in the tray; Windows 11 may put a new icon under the **^** at first, so drag it onto the taskbar.
2. Click the icon for the flyout, then **Open CuttingBoard**.
3. On **Click**, pick a feel and **Apply**. The first Apply asks for admin once; later ones don't.

## <img src="docs/art/icons/circle-help.svg" width="20" height="20" alt=""> FAQ

<details>
<summary><b>Does it change the driver?</b></summary>

No. The driver reports every finger to Windows as a Precision Touchpad (position, contact size, pressure, palm), and Windows passes these reports to apps through Raw Input. CuttingBoard reads them, and talks to the driver's own interfaces for settings, battery and taps. If a feature ever needs a driver change, it goes upstream as a pull request, so the driver stays signed.
</details>

<details>
<summary><b>Does it need admin?</b></summary>

Only the first time you apply a driver setting (click feel, pointer options): Windows asks once, and CuttingBoard's helper sets up a task so later changes need no prompt. The agent, gestures, zones and number pad run under your own account.
</details>

<details>
<summary><b>The battery shows over Bluetooth but not over USB</b></summary>

Over USB, the driver only answers apps without admin rights when its `AllowNonAdminAccess` option is on. Once, from an admin Command Prompt:

```
tools\setoption.bat AllowNonAdminAccess 1
```

then reconnect the trackpad. Over Bluetooth it works out of the box: the driver tells Windows the level about once a minute, so right after connecting it says "Not reported yet" for up to a minute.
</details>

<details>
<summary><b>Do its gestures clash with Windows' own?</b></summary>

No, they start differently: a CuttingBoard gesture starts with a firm press, which Windows doesn't use for anything. The Gestures page shows which three- and four-finger swipes Windows uses, and opens Windows' settings if you want to change them.
</details>

<details>
<summary><b>How much does it use?</b></summary>

The agent is one native program, about 14 MB, at ~0 % CPU while you aren't touching the trackpad. The settings app only runs while its window is open.
</details>

## <img src="docs/art/icons/hammer.svg" width="20" height="20" alt=""> Build from source

For contributors: to use CuttingBoard, [install](#-install) the release instead.

Visual Studio 2022 or later with the .NET desktop and **Desktop development with C++** workloads (NativeAOT links with the C++ tools), and the .NET 10 SDK. Windows App SDK is restored from NuGet.

Publish all three into one folder: the agent opens the settings app from its own folder, and the settings app finds the admin helper next to itself.

```
dotnet publish CuttingBoard.Agent/CuttingBoard.Agent.csproj -c Release -r win-x64 -o dist -p:DebugType=none
dotnet publish AmtPtpControlPanel.WinUI3/AmtPtpControlPanel.WinUI3.csproj -c Release -p:PublishProfile=win-x64 -o dist -p:DebugType=none
dotnet publish CuttingBoard.Helper/CuttingBoard.Helper.csproj -c Release -r win-x64 -o dist -p:DebugType=none
```

| Folder | What it is |
| :--- | :--- |
| `CuttingBoard.Agent/` | The background agent (C#, NativeAOT, no UI framework): tray, flyout, gestures, zones, number pad |
| `AmtPtpControlPanel.WinUI3/` | The settings app (WinUI 3, .NET 8), opened on demand and gone when closed |
| `CuttingBoard.Helper/` | Applies driver settings: after one admin prompt, through a scheduled task without one |
| `CuttingBoard.Probe/` | A test program for the input questions (pressure, click hold-back, background input). Not shipped |
| `tools/` | Test scripts from upstream |

<details>
<summary><b>The input probe</b> (test program)</summary>

```
dotnet publish CuttingBoard.Probe/CuttingBoard.Probe.csproj -c Release -r win-x64 --self-contained false -o dist\probe
```

`dist\probe\CuttingBoard.Probe.exe` (no admin) shows the finger pressure and each click's peak, can hold every left click back to catch a firm press, counts touch frames while another app is in front, and tries the jump between the first and last virtual desktop. It logs to `%LOCALAPPDATA%\CuttingBoard\probe`. The click hold-back uses a low-level mouse hook: it is off until ticked and stops when the window closes.
</details>

## Credits

- [Vito Plantamura](https://github.com/vitoplantamura) and the contributors to [MagicTrackpad2ForWindows](https://github.com/vitoplantamura/MagicTrackpad2ForWindows), including the WinUI 3 control panel this app is built from (commit [`9be00f5`](https://github.com/vitoplantamura/MagicTrackpad2ForWindows/commit/9be00f5)).
- [imbushuo](https://github.com/imbushuo) and the contributors to [mac-precision-touchpad](https://github.com/imbushuo/mac-precision-touchpad).
- Icons by [Lucide](https://lucide.dev) (ISC license).

"Apple" and "Magic Trackpad" are trademarks of Apple Inc. CuttingBoard is not affiliated with or endorsed by Apple.

## License

[GPLv2](LICENSE), same as upstream.
