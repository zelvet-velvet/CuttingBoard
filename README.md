<p align="center">
  <img src="docs/logo.svg" alt="CuttingBoard logo: a cutting board with a knife and a tomato" width="180">
</p>

<h1 align="center">CuttingBoard</h1>

<p align="center"><b>Magic Trackpad 2 control center for Windows.</b><br><i>Slice your trackpad into gestures, zones and a number pad.</i></p>

<!-- nav -->
<table><tr><td width="16.67%"><a href="#-why-not-the-drivers-own-panel"><img src="docs/nav/en-star.svg" align="middle" alt="Why"></a></td><td width="16.67%"><a href="#-features"><img src="docs/nav/en-blocks.svg" align="middle" alt="Features"></a></td><td width="16.67%"><a href="#-install"><img src="docs/nav/en-download.svg" align="middle" alt="Install"></a></td><td width="16.67%"><a href="#-quick-start"><img src="docs/nav/en-play.svg" align="middle" alt="Start"></a></td><td width="16.67%"><a href="#-build"><img src="docs/nav/en-braces.svg" align="middle" alt="Build"></a></td><td width="16.67%"><a href="#-faq"><img src="docs/nav/en-question.svg" align="middle" alt="FAQ"></a></td></tr></table>
<table><tr><td width="25.00%"><a href="README.zh-TW.md"><img src="docs/nav/en-lang.svg" align="middle" alt="繁體中文"></a></td><td width="25.00%"><img src="docs/nav/en-windows.svg" align="middle" alt="Windows 11"></td><td width="25.00%"><a href="https://github.com/vitoplantamura/MagicTrackpad2ForWindows/releases"><img src="docs/nav/en-driver.svg" align="middle" alt="Needs the MagicTrackpad2ForWindows driver"></a></td><td width="25.00%"><a href="LICENSE"><img src="docs/nav/en-license.svg" align="middle" alt="GPLv2 license"></a></td></tr></table>
<!-- /nav -->

CuttingBoard runs on top of the [MagicTrackpad2ForWindows](https://github.com/vitoplantamura/MagicTrackpad2ForWindows) driver by Vito Plantamura, which is signed by Microsoft and supports the Magic Trackpad 2 over USB (Lightning and USB-C) and Bluetooth. It adds a settings app that explains every option, and new ways to use the surface, without changing the driver.

- **Feel it your way**: set how a click feels, light to firm, silent or not, on a pad you drag, and feel each change at once.
- **More from one surface**: a firm press starts a gesture you drew, corners and edges become buttons, the surface becomes a number pad.
- **Always at hand**: the battery in the tray, and one click for a flyout with your features.

<p align="center"><img src="docs/flyout.png" width="340" alt="The tray flyout: Magic Trackpad 2 connected over Bluetooth at 82 %, updated a minute ago; four tiles, all on: Number pad (hold the corner), Firm press (starts a gesture), Loop desktops (last to the first), Zones (3 zones); Open CuttingBoard at the bottom"><br><sub>One click on the tray icon: the battery, your features as tiles, and the way to the app</sub></p>

## <img src="docs/icons/h/star.svg" width="18" height="19" alt=""> Why not the driver's own panel

**The driver makes the trackpad work; CuttingBoard makes it yours.** The driver comes with a control panel for its options. CuttingBoard starts from that panel and goes further:

| | The driver's panel | CuttingBoard |
| :--- | :--- | :--- |
| **The click** | <img src="docs/icons/h/cross.svg" width="9" height="13" alt=""> One strength slider | <img src="docs/icons/h/check.svg" width="12" height="13" alt=""> **Light, Medium, Firm or your own, silent or not; felt as you change it** |
| **Battery** | <img src="docs/icons/h/cross.svg" width="9" height="13" alt=""> In its window, with an Update button | <img src="docs/icons/h/check.svg" width="12" height="13" alt=""> **In the tray, coloured as it runs low; "Not connected" within seconds** |
| **Admin prompt** | <img src="docs/icons/h/cross.svg" width="9" height="13" alt=""> Every time it opens: it runs as admin | <img src="docs/icons/h/check.svg" width="12" height="13" alt=""> **Once, the first time you apply** |
| **Gestures** | <img src="docs/icons/h/cross.svg" width="9" height="13" alt=""> Windows' own only | <img src="docs/icons/h/check.svg" width="12" height="13" alt=""> **Firm press, then draw; five-finger slides; loop desktops** |
| **Zones** | <img src="docs/icons/h/cross.svg" width="9" height="13" alt=""> None | <img src="docs/icons/h/check.svg" width="12" height="13" alt=""> **Parts of the surface with their own action, per app** |
| **Number pad** | <img src="docs/icons/h/cross.svg" width="9" height="13" alt=""> None | <img src="docs/icons/h/check.svg" width="12" height="13" alt=""> **The surface as a keypad, felt key by key** |
| **In the background** | <img src="docs/icons/h/cross.svg" width="9" height="13" alt=""> Nothing runs | <img src="docs/icons/h/check.svg" width="12" height="13" alt=""> **A small native agent, about 14 MB and ~0 % CPU at rest** |

## <img src="docs/icons/h/blocks.svg" width="18" height="19" alt=""> Features

### In the tray

- **Battery**: the level as a bar or as digits, in your theme's colours; hover for the % and the connection.
- **Flyout**: one click shows the battery and your features as tiles; click a tile to switch it, or **Open CuttingBoard**.
- **Menu**: right-click for Start with Windows, the icon's style and colour.

### Click and pointer

- **Click feel**: Light, Medium, Firm, or your own on a feel pad (across is Snap, up is Intensity, Thump beside it). Silent clicks too.
- **Pointer**: stop the pointer as a finger lifts, ignore hovering fingers, palm rejection, hold the pointer still on a click. The page measures your own lift-off so you can set it to your hand.
- **Live view**: every finger on the trackpad, with its size and pressure, drawn as you touch.

### Gestures

- **Firm press, then draw**: press harder than a click, then draw a shape you recorded to run its action: open an app, press keys, change a setting.
- **Five-finger slides**: volume, brightness and more, in steps you feel.
- **Loop desktops**: Windows' four-finger swipe goes from the last desktop to the first.

### Zones and profiles

- **Zones**: corners, edges or any rectangle, each with its own tap or press action, snapped to the edges.
- **Profiles**: zones per app; one profile runs everywhere else. Game profiles are off by default and send no clicks or movement of their own.

### Number pad

- **The surface as a keypad**: hold a corner to turn it on (or another way you pick), type by click or touch, hold Enter to turn it off.
- **Felt and shown**: a tap for each key, and a small pill for Num Lock.

### Tap back

- **What you feel, and when**: a tap pattern for each moment (a gesture runs, a slide steps, a key types), from Single, Double, Rising, Heartbeat or your own.

## <img src="docs/icons/h/download.svg" width="18" height="19" alt=""> Install

1. Install the **MagicTrackpad2ForWindows driver** from its [releases](https://github.com/vitoplantamura/MagicTrackpad2ForWindows/releases). Windows 11; Windows 10 through the [driver's workaround](https://github.com/vitoplantamura/MagicTrackpad2ForWindows#note-about-windows-10).
2. CuttingBoard has no release yet: [build it](#-build) into one folder.

## <img src="docs/icons/h/play.svg" width="14" height="19" alt=""> Quick start

1. Run `CuttingBoard.Agent.exe` (no admin). The battery appears in the tray; Windows 11 may put a new icon under the **^** at first, so drag it onto the taskbar.
2. Click the icon for the flyout, then **Open CuttingBoard**.
3. On **Click**, pick a feel and **Apply**. The first Apply asks for admin once; later ones don't.

## <img src="docs/icons/h/braces.svg" width="16" height="19" alt=""> Build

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
| `tools/` | Test scripts from upstream, and `readme-nav.py` for this page's links |

<details>
<summary><b>The input probe</b> (test program)</summary>

```
dotnet publish CuttingBoard.Probe/CuttingBoard.Probe.csproj -c Release -r win-x64 --self-contained false -o dist\probe
```

`dist\probe\CuttingBoard.Probe.exe` (no admin) shows the finger pressure and each click's peak, can hold every left click back to catch a firm press, counts touch frames while another app is in front, and tries the jump between the first and last virtual desktop. It logs to `%LOCALAPPDATA%\CuttingBoard\probe`. The click hold-back uses a low-level mouse hook: it is off until ticked and stops when the window closes.
</details>

## <img src="docs/icons/h/question.svg" width="13" height="19" alt=""> FAQ

<details>
<summary><b>Does it change the driver?</b></summary>

No. The driver reports every finger to Windows as a Precision Touchpad (position, contact size, pressure, palm), and Windows passes these reports to apps through Raw Input. CuttingBoard reads them, and talks to the driver's own interfaces for settings, battery and taps. If a feature ever needs a driver change, it goes upstream as a pull request, so the driver stays signed.
</details>

<details>
<summary><b>Does it need admin?</b></summary>

Only the first time you apply a driver setting (click feel, pointer options): Windows asks once, and CuttingBoard's helper sets up a task so later changes need no prompt. The agent, the gestures, zones and number pad run as you.
</details>

<details>
<summary><b>The battery shows over Bluetooth but not over USB</b></summary>

Over USB the driver answers a normal user only with its `AllowNonAdminAccess` option on. Once, from an admin Command Prompt:

```
tools\setoption.bat AllowNonAdminAccess 1
```

then reconnect the trackpad. Over Bluetooth it works as is: the driver tells Windows the level about once a minute, so right after connecting it says "Not reported yet" for up to a minute.
</details>

<details>
<summary><b>Do its gestures clash with Windows' own?</b></summary>

They start differently: a gesture starts with a firm press, which Windows gives no meaning. The Gestures page shows which three- and four-finger swipes Windows uses, and opens Windows' settings if you want to change them.
</details>

<details>
<summary><b>How much does it use?</b></summary>

The agent is one native program, about 14 MB, at ~0 % CPU while you aren't touching the trackpad. The settings app runs only while its window is open.
</details>

## Credits

- [Vito Plantamura](https://github.com/vitoplantamura) and the contributors to [MagicTrackpad2ForWindows](https://github.com/vitoplantamura/MagicTrackpad2ForWindows), including the WinUI 3 control panel this app starts from (commit [`9be00f5`](https://github.com/vitoplantamura/MagicTrackpad2ForWindows/commit/9be00f5)).
- [imbushuo](https://github.com/imbushuo) and the contributors to [mac-precision-touchpad](https://github.com/imbushuo/mac-precision-touchpad).
- Icons by [Lucide](https://lucide.dev) (ISC license).

"Apple" and "Magic Trackpad" are trademarks of Apple Inc. CuttingBoard is not affiliated with or endorsed by Apple.

## License

[GPLv2](LICENSE), same as upstream.
