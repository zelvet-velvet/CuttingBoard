<p align="center"><img src="docs/art/banner-en.png" width="100%" alt="CuttingBoard: slice your trackpad into gestures, zones and a number pad"></p>

<p align="center">
  <a href="#-why-cuttingboard"><img src="docs/art/en-why.svg" width="16.66%" alt="Why"></a><a href="#-features"><img src="docs/art/en-features.svg" width="16.66%" alt="Features"></a><a href="#-install"><img src="docs/art/en-install.svg" width="16.66%" alt="Install"></a><a href="#-quick-start"><img src="docs/art/en-start.svg" width="16.66%" alt="Start"></a><a href="#-faq"><img src="docs/art/en-faq.svg" width="16.66%" alt="FAQ"></a><a href="#-build-from-source"><img src="docs/art/en-build.svg" width="16.66%" alt="Build"></a><br>
  <img src="docs/art/en-windows.svg" width="16.5%" alt="Windows 11"><a href="https://github.com/vitoplantamura/MagicTrackpad2ForWindows/releases"><img src="docs/art/en-driver.svg" width="50.23%" alt="Needs the MagicTrackpad2ForWindows driver"></a><a href="LICENSE"><img src="docs/art/en-license.svg" width="16.74%" alt="GPLv2 license"></a><a href="README.zh-TW.md"><img src="docs/art/en-lang.svg" width="16.5%" alt="繁體中文"></a>
</p>

CuttingBoard is a free, open-source app that makes the Apple Magic Trackpad 2 do more on Windows: tune the click, draw your own gestures, give any part of the surface an action, or type numbers.

CuttingBoard runs on the [MagicTrackpad2ForWindows](https://github.com/vitoplantamura/MagicTrackpad2ForWindows) driver by Vito Plantamura, which is signed by Microsoft and works over USB and Bluetooth, with both the Lightning and the USB-C model. The driver itself is not modified.

- **Adjustable click**: drag a dot from quiet to crisp and soft to strong, or go silent.
- **Gestures, zones and a number pad**: press firmly and draw a shape to run an action, draw zones of any size, or turn the whole trackpad into a number pad.
- **Always at hand**: the battery level sits in the tray, with the main features one click away.
- **See every finger**: where it touches, how big it is and how hard it presses, live. This view comes from the driver's own control panel.

<p align="center"><img src="docs/art/en-gesture-editor-1.png" width="100%" alt="Draw it, and it runs: Draw your own shape three times, then pick what it does."></p>

## <img src="docs/art/icons/why.svg" width="24" height="24" alt=""> Why CuttingBoard

The other way to use a Magic Trackpad on Windows is [Magic Utilities](https://magicutilities.net/magic-trackpad/features), a paid app with its own driver. How they compare:

| | CuttingBoard | Magic Utilities |
| :--- | :--- | :--- |
| **Price** | **Free and open source** (GPLv2) | Paid licence per device for 1, 2 or 5 years, 28-day trial |
| **Gestures** | **Shapes you draw yourself**, five-finger slides, looping desktops | A fixed set, several of them configurable, including three-finger dragging |
| **Zones** | **Anywhere on the surface**, by tap, press, firm press or slide | Up to 3 button areas |
| **Click feel** | **Strength, snap and thump**, or silent | Click pressure, or silent |
| **Per-app profiles** | **Yes** | Not listed |
| **Number pad** | **Yes** | Not listed |
| **Battery** | In the tray, with charging and a low battery alert | Indicator, with custom alerts |
| **Setup** | The driver first, then CuttingBoard | **One installer** |
| **Devices** | Magic Trackpad 2, Lightning and USB-C | **Any Magic Trackpad, Magic Mouse and Magic Keyboard** |

<sub>Magic Utilities as its website described it on 18 December 2026; "Not listed" means we found no mention of it there.</sub>

## <img src="docs/art/icons/features.svg" width="24" height="24" alt=""> Features

### In the tray

<p align="center"><img src="docs/art/en-flyout.png" width="100%" alt="Battery and switches in the tray: Click the icon to see the level and turn features on or off."></p>

- **Battery**: the level as a shape or in digits, in your theme's colours, with a bolt while it charges. Hover for the % and the connection, and get an alert when it runs low.
- **Flyout**: click the icon for the battery and four tiles: Number pad, Firm press, Loop desktops and Zones. Click a tile to turn it on or off, or **Open CuttingBoard** for the rest.
- **Menu**: right-click to start with Windows, or to change the icon's style and colour.

### Click and pointer

<p align="center"><img src="docs/art/en-click.png" width="100%" alt="Adjust how the click feels: Light to firm, a mix of your own, or silent."></p>

- **Click feel**: Light, Medium or Firm, or your own mix: Snap (quiet to crisp), Intensity (soft to strong) and Thump. Silent clicking turns the snap and thump off.
- **Pointer**: stop it jumping as a finger lifts, ignore a resting palm or a hovering finger, and hold it still while you click. The page measures how your fingers lift, to help you choose the settings.

### Gestures

<p align="center"><img src="docs/art/en-gesture-editor-3.png" width="100%" alt="As strict as you like: Try it on the spot and see how close you came."></p>

- **Firm press, then draw**: press harder than a click, then draw a recorded shape to open an app, press keys, run a command, mute the sound and more.
- **Firm press alone**: give a firm press its own action, such as Copy, with no shape to draw.
- **Five-finger slides**: volume, brightness or playback, in steps you feel.
- **Loop desktops**: Windows' four-finger swipe wraps around from the last desktop to the first.

### Zones and profiles

<p align="center"><img src="docs/art/en-zones.png" width="100%" alt="Zones of any size, anywhere: Draw one, move it, resize it, then pick what it does."></p>

- **Zones**: draw one anywhere, in any size; it snaps to the edges as you draw. Each has its own action, on a tap, a press, a firm press or a slide.
- **Profiles**: a set of zones for each app, and a default one everywhere else.
- **Game profiles**: an app's profile can also run as a game, where a tap or a hold on a zone sends a key. Clicks stay the trackpad's own, never a tap turned into a click by software, which a game could flag. So every click is a press: see [League of Legends in the FAQ](#-faq). Off until you turn it on in Settings.

### Number pad

<p align="center"><img src="docs/art/en-number-pad.png" width="100%" alt="A number pad under your fingers: Hold the corner to start, type, and hold it again to stop."></p>

- **Turn it on**: hold the bottom-right corner, or pick another way. Type by clicking or tapping, and hold Enter, in that same corner, to turn it off.
- **Feel and see it**: a tap for each key, and a small pill on screen that shows Num Lock.

### Tap back

- **Feel what happened**: the trackpad taps your finger when a gesture runs, a slide steps or a key types. Pick from 12 patterns for each, or make your own.

### Live view

<p align="center"><img src="docs/art/en-overview.png" width="100%" alt="See every finger, live: Where it touches, how big it is and how hard it presses."></p>

- **See every finger**: where it touches, how big it is and how hard it presses, live. This view comes from the driver's own control panel.

**[More screenshots](docs/SCREENSHOTS.md)**

## <img src="docs/art/icons/install.svg" width="24" height="24" alt=""> Install

1. Uninstall any other trackpad driver first: Magic Utilities, Trackpad++, Apple's own or an older version of this one. Two drivers conflict.
2. Install the **MagicTrackpad2ForWindows driver**, version 2.3 or later, from its [releases](https://github.com/vitoplantamura/MagicTrackpad2ForWindows/releases). Made for Windows 11; for Windows 10, see the [driver's workaround](https://github.com/vitoplantamura/MagicTrackpad2ForWindows#note-about-windows-10).
3. Download CuttingBoard from [Releases](https://github.com/zelvet-velvet/CuttingBoard/releases) and unzip it into a folder of its own. The programs are not code-signed, so Windows may show "Windows protected your PC" the first time.

## <img src="docs/art/icons/start.svg" width="24" height="24" alt=""> Quick start

1. Run `CuttingBoard.Agent.exe`. The battery appears in the tray; if Windows hides it under the **^**, drag it onto the taskbar.
2. Click the icon. The features are off at first: click a tile to turn one on.
3. Click **Open CuttingBoard**. On **Click**, pick a feel, press **Apply**, then click the trackpad to feel it. Windows asks for admin the first time.
4. On **Settings**, press **Allow** at **Driver access**. The trackpad can then tap your finger, and show its battery over USB.

## <img src="docs/art/icons/faq.svg" width="24" height="24" alt=""> FAQ

<details>
<summary><b>Does it change the driver?</b></summary>

No. The driver already tells Windows where each finger is, how big and how hard it presses. CuttingBoard reads that through Windows' Raw Input, and uses the driver's own interfaces for settings, battery and taps. If a feature ever needs a driver change, it goes to the driver's project as a pull request, so the driver stays signed.
</details>

<details>
<summary><b>Can I still use the driver's own Control Panel?</b></summary>

Yes. Both write the same driver settings, so whichever saved last is what the trackpad uses.
</details>

<details>
<summary><b>Does it need admin?</b></summary>

Once, the first time you apply a driver setting (click feel, pointer options or Driver access). CuttingBoard's helper then sets up a scheduled task, so later changes don't ask; a new version asks once more. Everything else runs under your own account.

The task runs the helper with admin rights and takes its requests from a file in your own folder, so any program running under your account can also change these driver settings without a prompt, Driver access included. It accepts only the driver's own settings, as whole numbers. To take that away, delete the task, as in step 3 of uninstalling.
</details>

<details>
<summary><b>The battery doesn't show over USB, or I feel no taps</b></summary>

Open **Settings** in CuttingBoard and press **Allow** at **Driver access**, then reconnect the trackpad if it's on USB. This turns on the driver's `AllowNonAdminAccess` option, which gives every app on the PC access to the driver without admin rights, not only CuttingBoard.

Over Bluetooth the battery needs no setup.
</details>

<details>
<summary><b>Do its gestures clash with Windows' own?</b></summary>

No. Drawn gestures start with a firm press and slides use five fingers; Windows uses neither. The Gestures page also shows what Windows does with three and four fingers, and opens its settings if you want to change them.
</details>

<details>
<summary><b>Can I play League of Legends with it?</b></summary>

You can, but it isn't ideal: every click has to be a real press of the trackpad, not a tap.

**Why taps don't click.** To turn a tap into a click, CuttingBoard would have to send the click by software. Games can tell such clicks from real ones, and an anti-cheat may take them for a bot, which could put your account at risk. So in a game profile CuttingBoard leaves clicking to the trackpad's own clicks, as Windows makes them.

**How it plays.** One finger moves the pointer. A press along the bottom, in the Right click zone, is a right click; a press above it is a left click. In our test in the practice tool, walking, attacking and selecting all worked, but pressing for every click is tiring. For serious play, use a mouse.

**What is still sent by software:**
- The keys you give to zones, on a tap or a hold. With no such zones, no keys are sent.
- Left clicks, if you move the Right click zone out of the bottom right corner. Leave it where it is.

We can't promise what a game's anti-cheat accepts, so check the game's rules first. To set it up, turn on **Game profiles** in Settings, then add the League of Legends profile on the Zones page.
</details>

<details>
<summary><b>How much does it use?</b></summary>

Very little. The part that stays running is one small native program: about 3 MB of memory in Task Manager, and about 0 % CPU while you aren't touching the trackpad. The settings app only runs while its window is open.
</details>

<details>
<summary><b>How do I uninstall it?</b></summary>

1. In the tray menu, turn off **Start with Windows**, then choose **Quit**.
2. Delete the CuttingBoard folder and `%LOCALAPPDATA%\CuttingBoard` (your settings, gestures and zones).
3. If you ever applied driver settings, delete `%ProgramData%\CuttingBoard` and, in Task Scheduler, the task `CuttingBoard\Driver settings`. Both need admin.

The driver stays installed and keeps the last settings you applied.
</details>

## <img src="docs/art/icons/build.svg" width="24" height="24" alt=""> Build from source

You need Visual Studio 2022 or later with the **.NET desktop development** and **Desktop development with C++** workloads, and the .NET 10 SDK. NuGet restores the Windows App SDK.

Publish all three programs into the same folder, or they won't find each other:

```
dotnet publish CuttingBoard.Agent/CuttingBoard.Agent.csproj -c Release -r win-x64 -o dist -p:DebugType=none
dotnet publish AmtPtpControlPanel.WinUI3/AmtPtpControlPanel.WinUI3.csproj -c Release -p:PublishProfile=win-x64 -o dist -p:DebugType=none
dotnet publish CuttingBoard.Helper/CuttingBoard.Helper.csproj -c Release -r win-x64 -o dist -p:DebugType=none
```

Then run `dist\CuttingBoard.Agent.exe` and follow the [quick start](#-quick-start).

| Folder | What it is |
| :--- | :--- |
| `CuttingBoard.Agent/` | The background agent (C#, NativeAOT, no UI framework): tray, flyout, gestures, zones, number pad |
| `AmtPtpControlPanel.WinUI3/` | The settings app (WinUI 3, .NET 8), opened on demand and gone when closed |
| `CuttingBoard.Helper/` | Applies driver settings: after one admin prompt, through a scheduled task without one |
| `CuttingBoard.Probe/` | A test program for the input questions (pressure, click hold-back, background input). Not shipped |
| `tools/` | Test scripts, most of them from upstream |

<details>
<summary><b>The input probe</b> (test program)</summary>

```
dotnet publish CuttingBoard.Probe/CuttingBoard.Probe.csproj -c Release -r win-x64 --self-contained false -o dist\probe
```

`dist\probe\CuttingBoard.Probe.exe` (no admin) shows the finger pressure and each click's peak, can hold every left click back to catch a firm press, counts touch frames while another app is in front, and tries the jump between the first and last virtual desktop. It logs to `%LOCALAPPDATA%\CuttingBoard\probe`. The click hold-back uses a low-level mouse hook: it is off until ticked and stops when the window closes.
</details>

## Questions and bugs

[Open an issue](https://github.com/zelvet-velvet/CuttingBoard/issues). For a bug, include your Windows version, the driver's version, and whether the trackpad is on USB or Bluetooth.

## Support

CuttingBoard is free and made in my spare time. If it helps you, a coffee keeps it going.

<a href="https://ko-fi.com/zelvet_velvet"><img src="docs/art/en-kofi.svg" height="46" alt="Buy me a coffee on Ko-fi"></a>

## Credits

- [Vito Plantamura](https://github.com/vitoplantamura) and the contributors to [MagicTrackpad2ForWindows](https://github.com/vitoplantamura/MagicTrackpad2ForWindows), including the WinUI 3 control panel this app is built from, with its live view of the trackpad (commit [`9be00f5`](https://github.com/vitoplantamura/MagicTrackpad2ForWindows/commit/9be00f5)).
- [imbushuo](https://github.com/imbushuo) and the contributors to [mac-precision-touchpad](https://github.com/imbushuo/mac-precision-touchpad).
- Icons by [Lucide](https://lucide.dev) (ISC license).

Built with help from AI coding tools (Claude Code).

"Apple" and "Magic Trackpad" are trademarks of Apple Inc. CuttingBoard is not affiliated with or endorsed by Apple.

## License

[GPLv2](LICENSE), same as upstream.
