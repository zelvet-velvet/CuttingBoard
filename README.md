<p align="center">
  <img src="docs/logo.svg" alt="CuttingBoard logo: a cutting board with a knife and a tomato" width="180">
</p>

# CuttingBoard

**Magic Trackpad 2 control center for Windows.**
*Slice your trackpad into gestures, zones and macros.*

CuttingBoard is an app that runs on top of the [MagicTrackpad2ForWindows](https://github.com/vitoplantamura/MagicTrackpad2ForWindows) driver by Vito Plantamura. That driver is signed by Microsoft and supports the Magic Trackpad 2 over USB (Lightning and USB-C) and Bluetooth. CuttingBoard adds a modern settings app and new ways to use the surface, without changing the driver.

> [!NOTE]
> Early days. The app currently starts from the upstream WinUI 3 control panel (imported from commit [`9be00f5`](https://github.com/vitoplantamura/MagicTrackpad2ForWindows/commit/9be00f5)).

## Requirements

1. Windows 11 (Windows 10 through the [upstream workaround](https://github.com/vitoplantamura/MagicTrackpad2ForWindows#note-about-windows-10)).
2. The **MagicTrackpad2ForWindows driver**, installed from its [releases](https://github.com/vitoplantamura/MagicTrackpad2ForWindows/releases).

## Roadmap

- **Modern settings app**: Windows 11 look (Mica, Fluent), every driver option (click strength, silent clicking, haptics, lift-off behaviour, palm rejection) laid out so it's obvious what each one does.
- **Battery in the tray**: an icon in the bottom right of the taskbar showing the battery percentage, with a low-battery alert.
- **Live touch view**: exact finger positions, contact size and pressure, drawn in real time.
- **Pressure actions**: different actions for a light press and a deep press.
- **Custom gestures**: map multi-finger swipes, taps and drawn shapes to actions.
- **Number pad mode**: turn the surface into a numeric keypad.
- **Zones & macros**: split the surface into regions (corners, edges, any rectangle) and give each one its own action, shortcut or macro.

## How it works

The driver reports every finger to Windows as a Precision Touchpad, including position, contact size, pressure and palm detection, and Windows passes these reports to apps through Raw Input. CuttingBoard reads them and talks to the driver's control interfaces for settings, battery and haptics. If a feature ever needs a driver change, it goes upstream as a pull request so the driver stays signed.

## Layout

| Folder | What it is |
| :--- | :--- |
| `CuttingBoard.Agent/` | The background agent (C#, NativeAOT, no UI framework): tray battery now, gestures and zones later. ~0 % CPU idle |
| `CuttingBoard.Probe/` | A test program for the input questions (pressure, click hold-back, background input, desktop loop). Not shipped |
| `AmtPtpControlPanel.WinUI3/` | The settings app (WinUI 3, .NET 8), opened on demand; published as a folder (its DLLs sit beside the exe) |
| `tools/` | Test scripts from upstream: Raw Input viewer, haptic test, driver option setter |

## Build

Visual Studio 2022 or later with the .NET desktop and **Desktop development with C++** workloads (NativeAOT links with the C++ tools), .NET 10 SDK. Windows App SDK is restored from NuGet.

Publish all three into one folder: the agent opens the settings app from its own folder, and the settings app finds the admin helper next to itself (it applies driver settings after one admin prompt, then through a scheduled task without one).

```
dotnet publish CuttingBoard.Agent/CuttingBoard.Agent.csproj -c Release -r win-x64 -o dist -p:DebugType=none
dotnet publish AmtPtpControlPanel.WinUI3/AmtPtpControlPanel.WinUI3.csproj -c Release -p:PublishProfile=win-x64 -o dist -p:DebugType=none
dotnet publish CuttingBoard.Helper/CuttingBoard.Helper.csproj -c Release -r win-x64 -o dist -p:DebugType=none
```

Run `dist\CuttingBoard.Agent.exe` (no admin). Its tray icon shows the trackpad's battery as a level, or as the number in the digit styles (hover for the % and the connection). Right-click it for Start with Windows, the icon style and its colour: plain, or on a tile in your theme's colours.

### Battery without admin

- **Bluetooth**: works as is. The driver publishes the level to Windows about once a minute, and the agent reads it from there. Right after connecting, the tooltip says "not reported yet" for up to a minute.
- **USB**: the driver answers a normal user only with its `AllowNonAdminAccess` option on. Once, from an admin Command Prompt:

  ```
  tools\setoption.bat AllowNonAdminAccess 1
  ```

  then reconnect the trackpad. Until then the tray icon is an empty grey pad over USB.

### Input probe (test program)

```
dotnet publish CuttingBoard.Probe/CuttingBoard.Probe.csproj -c Release -r win-x64 --self-contained false -o dist\probe
```

`dist\probe\CuttingBoard.Probe.exe` (no admin) shows the finger pressure and each click's peak, can hold every left click back to catch a firm press, counts touch frames while another app is in front, and tries the jump between the first and last virtual desktop. It logs to `%LOCALAPPDATA%\CuttingBoard\probe`. The click hold-back uses a low-level mouse hook: it is off until ticked and stops when the window closes.

## Credits

- [Vito Plantamura](https://github.com/vitoplantamura) and the contributors to [MagicTrackpad2ForWindows](https://github.com/vitoplantamura/MagicTrackpad2ForWindows), including the WinUI 3 control panel this app starts from.
- [imbushuo](https://github.com/imbushuo) and the contributors to [mac-precision-touchpad](https://github.com/imbushuo/mac-precision-touchpad).

"Apple" and "Magic Trackpad" are trademarks of Apple Inc. CuttingBoard is not affiliated with or endorsed by Apple.

## License

[GPLv2](LICENSE), same as upstream.
