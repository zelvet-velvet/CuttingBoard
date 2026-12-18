<p align="center">
  <img src="docs/logo.svg" alt="CuttingBoard 標誌：一塊砧板，上面有刀與番茄" width="180">
</p>

<h1 align="center">CuttingBoard</h1>

<p align="center"><b>Windows 上的 Magic Trackpad 2 控制中心。</b><br><i>把觸控板切成手勢、區域與數字鍵盤。</i></p>

<!-- nav -->
<table><tr><td width="16.67%"><a href="#-為何不用驅動程式附的面板"><img src="docs/nav/zh-star.svg" align="middle" alt="選我！"></a></td><td width="16.67%"><a href="#-功能"><img src="docs/nav/zh-blocks.svg" align="middle" alt="功能"></a></td><td width="16.67%"><a href="#-安裝"><img src="docs/nav/zh-download.svg" align="middle" alt="安裝"></a></td><td width="16.67%"><a href="#-快速開始"><img src="docs/nav/zh-play.svg" align="middle" alt="開始"></a></td><td width="16.67%"><a href="#-建置"><img src="docs/nav/zh-braces.svg" align="middle" alt="建置"></a></td><td width="16.67%"><a href="#-常見問題"><img src="docs/nav/zh-question.svg" align="middle" alt="問答"></a></td></tr></table>
<table><tr><td width="25.00%"><a href="README.md"><img src="docs/nav/zh-lang.svg" align="middle" alt="English"></a></td><td width="25.00%"><img src="docs/nav/zh-windows.svg" align="middle" alt="Windows 11"></td><td width="25.00%"><a href="https://github.com/vitoplantamura/MagicTrackpad2ForWindows/releases"><img src="docs/nav/zh-driver.svg" align="middle" alt="需安裝 MagicTrackpad2ForWindows 驅動程式"></a></td><td width="25.00%"><a href="LICENSE"><img src="docs/nav/zh-license.svg" align="middle" alt="GPLv2 授權"></a></td></tr></table>
<!-- /nav -->

CuttingBoard 執行於 Vito Plantamura 的 [MagicTrackpad2ForWindows](https://github.com/vitoplantamura/MagicTrackpad2ForWindows) 驅動程式之上。該驅動程式經 Microsoft 簽署，支援以 USB（Lightning 與 USB-C）及藍牙連線的 Magic Trackpad 2。CuttingBoard 提供說明每個選項的設定 app，以及使用觸控板的新方式，不修改驅動程式。

- **依手感調整**：於可拖曳的觸感板上設定點擊的手感，從輕到重，可選靜音，每次調整立即感受
- **一塊觸控板多種用途**：重壓後畫出自己錄製的手勢，角落與邊緣變成按鈕，整塊觸控板變成數字鍵盤
- **隨手可及**：電量顯示於通知區域，點一下即開啟列出各功能的面板

<p align="center"><img src="docs/flyout.png" width="340" alt="通知區域面板：Magic Trackpad 2 以藍牙連線，電量 82%，一分鐘前更新；四個開啟中的功能磚：Number pad（按住角落）、Firm press（開始手勢）、Loop desktops（最後一個到第一個）、Zones（3 個區域）；最下方為 Open CuttingBoard"><br><sub>點一下通知區域圖示：電量、以功能磚呈現的各功能，以及開啟 app 的入口</sub></p>

## <img src="docs/icons/h/star.svg" width="18" height="19" alt=""> 為何不用驅動程式附的面板

**驅動程式讓觸控板能用；CuttingBoard 讓觸控板合你的手。** 驅動程式附有一個設定其選項的控制面板。CuttingBoard 由該面板出發，並做得更多：

| | 驅動程式附的面板 | CuttingBoard |
| :--- | :--- | :--- |
| **點擊** | <img src="docs/icons/h/cross.svg" width="9" height="13" alt=""> 一個強度滑桿 | <img src="docs/icons/h/check.svg" width="12" height="13" alt=""> **輕、中、重或自訂，可選靜音；調整時即可感受** |
| **電量** | <img src="docs/icons/h/cross.svg" width="9" height="13" alt=""> 在其視窗內，需按更新 | <img src="docs/icons/h/check.svg" width="12" height="13" alt=""> **顯示於通知區域，電量低時變色；數秒內顯示「Not connected」** |
| **系統管理員提示** | <img src="docs/icons/h/cross.svg" width="9" height="13" alt=""> 每次開啟：以系統管理員執行 | <img src="docs/icons/h/check.svg" width="12" height="13" alt=""> **只在第一次套用時一次** |
| **手勢** | <img src="docs/icons/h/cross.svg" width="9" height="13" alt=""> 僅 Windows 內建 | <img src="docs/icons/h/check.svg" width="12" height="13" alt=""> **重壓後畫出手勢、五指滑動、桌面循環** |
| **區域** | <img src="docs/icons/h/cross.svg" width="9" height="13" alt=""> 無 | <img src="docs/icons/h/check.svg" width="12" height="13" alt=""> **觸控板的部分區域各有動作，可依 app 設定** |
| **數字鍵盤** | <img src="docs/icons/h/cross.svg" width="9" height="13" alt=""> 無 | <img src="docs/icons/h/check.svg" width="12" height="13" alt=""> **整塊觸控板當作數字鍵盤，每個按鍵皆有觸感回饋** |
| **背景執行** | <img src="docs/icons/h/cross.svg" width="9" height="13" alt=""> 無 | <img src="docs/icons/h/check.svg" width="12" height="13" alt=""> **一個小型原生程式，約 14 MB，閒置時 CPU 約 0%** |

## <img src="docs/icons/h/blocks.svg" width="18" height="19" alt=""> 功能

### 通知區域

- **電量**：以電量條或數字顯示，使用你的主題顏色；滑鼠移上可看百分比與連線方式
- **面板**：點一下顯示電量，各功能以功能磚呈現；點功能磚即可開關，或點 **Open CuttingBoard**
- **選單**：按右鍵設定開機時啟動、圖示樣式與顏色

### 點擊與游標

- **點擊手感**：輕、中、重，或在觸感板上自訂（橫向為 Snap，縱向為 Intensity，旁邊為 Thump），亦可靜音
- **游標**：手指抬起時停住游標、忽略懸空的手指、防誤觸、點擊時固定游標。頁面會量測你抬起手指的方式，方便依你的手設定
- **即時檢視**：觸控板上每根手指的位置、大小與壓力，即時繪出

### 手勢

- **重壓後畫出手勢**：比點擊更用力地按下，再畫出錄製好的形狀以執行動作：開啟 app、按下按鍵、變更設定
- **五指滑動**：調整音量、亮度等，每一段皆有觸感回饋
- **桌面循環**：Windows 的四指滑動可從最後一個桌面回到第一個

### 區域與設定檔

- **區域**：角落、邊緣或任意矩形，各有輕點或按下的動作，可貼齊邊緣
- **設定檔**：依 app 設定區域；另選一個設定檔用於其他所有地方。遊戲設定檔預設關閉，且不會自行送出點擊或游標移動

### 數字鍵盤

- **整塊觸控板當作數字鍵盤**：按住角落開啟（或選擇其他方式），以點擊或輕觸輸入，按住 Enter 關閉
- **有觸感也看得見**：每個按鍵一下觸感回饋，Num Lock 以小型提示顯示

### 觸感回饋

- **感受什麼、何時感受**：每個時刻（手勢執行、滑動每一段、按鍵輸入）各有觸感樣式，可選 Single、Double、Rising、Heartbeat 或自訂

## <img src="docs/icons/h/download.svg" width="18" height="19" alt=""> 安裝

1. 從[發布頁面](https://github.com/vitoplantamura/MagicTrackpad2ForWindows/releases)安裝 **MagicTrackpad2ForWindows 驅動程式**。適用 Windows 11；Windows 10 請參考[驅動程式的替代做法](https://github.com/vitoplantamura/MagicTrackpad2ForWindows#note-about-windows-10)
2. CuttingBoard 尚未發布版本：請[自行建置](#-建置)至同一個資料夾

## <img src="docs/icons/h/play.svg" width="14" height="19" alt=""> 快速開始

1. 執行 `CuttingBoard.Agent.exe`（不需系統管理員）。電量會出現在通知區域；Windows 11 一開始可能把新圖示收在 **^** 之下，請拖曳到工作列上
2. 點一下圖示開啟面板，再點 **Open CuttingBoard**
3. 在 **Click** 頁選擇手感並按 **Apply**。第一次套用會詢問一次系統管理員權限，之後不再詢問

## <img src="docs/icons/h/braces.svg" width="16" height="19" alt=""> 建置

Visual Studio 2022 或更新版本，含 .NET 桌面開發與 **使用 C++ 的桌面開發** 工作負載（NativeAOT 以 C++ 工具連結），以及 .NET 10 SDK。Windows App SDK 由 NuGet 還原。

三者請發布至同一個資料夾：agent 從自己的資料夾開啟設定 app，設定 app 則在自己旁邊尋找系統管理員輔助程式。

```
dotnet publish CuttingBoard.Agent/CuttingBoard.Agent.csproj -c Release -r win-x64 -o dist -p:DebugType=none
dotnet publish AmtPtpControlPanel.WinUI3/AmtPtpControlPanel.WinUI3.csproj -c Release -p:PublishProfile=win-x64 -o dist -p:DebugType=none
dotnet publish CuttingBoard.Helper/CuttingBoard.Helper.csproj -c Release -r win-x64 -o dist -p:DebugType=none
```

| 資料夾 | 內容 |
| :--- | :--- |
| `CuttingBoard.Agent/` | 背景 agent（C#、NativeAOT，無 UI 框架）：通知區域、面板、手勢、區域、數字鍵盤 |
| `AmtPtpControlPanel.WinUI3/` | 設定 app（WinUI 3、.NET 8），需要時開啟，關閉即結束 |
| `CuttingBoard.Helper/` | 套用驅動程式設定：詢問一次系統管理員後，透過排程工作執行，不再詢問 |
| `CuttingBoard.Probe/` | 輸入相關問題的測試程式（壓力、延後點擊、背景輸入）。不隨附發布 |
| `tools/` | 來自上游的測試腳本，以及產生本頁連結的 `readme-nav.py` |

<details>
<summary><b>輸入探測程式</b>（測試用）</summary>

```
dotnet publish CuttingBoard.Probe/CuttingBoard.Probe.csproj -c Release -r win-x64 --self-contained false -o dist\probe
```

`dist\probe\CuttingBoard.Probe.exe`（不需系統管理員）顯示手指壓力與每次點擊的峰值，可延後每次左鍵點擊以判斷重壓，在其他 app 位於前景時計算觸控影格數，並測試第一個與最後一個虛擬桌面之間的切換。記錄寫入 `%LOCALAPPDATA%\CuttingBoard\probe`。延後點擊使用低階滑鼠掛鉤：勾選後才開啟，關閉視窗即停止。
</details>

## <img src="docs/icons/h/question.svg" width="13" height="19" alt=""> 常見問題

<details>
<summary><b>會修改驅動程式嗎？</b></summary>

不會。驅動程式以精確式觸控板（Precision Touchpad）向 Windows 回報每根手指（位置、接觸大小、壓力、手掌），Windows 再透過 Raw Input 交給 app。CuttingBoard 讀取這些資料，並透過驅動程式本身的介面處理設定、電量與觸感回饋。若日後有功能需要修改驅動程式，會以 pull request 提交至上游，讓驅動程式維持簽署。
</details>

<details>
<summary><b>需要系統管理員權限嗎？</b></summary>

只在第一次套用驅動程式設定（點擊手感、游標選項）時：Windows 詢問一次，CuttingBoard 的輔助程式會建立排程工作，之後變更不再詢問。agent、手勢、區域與數字鍵盤皆以你的身分執行。
</details>

<details>
<summary><b>藍牙可顯示電量，USB 卻不行</b></summary>

以 USB 連線時，驅動程式需開啟 `AllowNonAdminAccess` 選項才會回應一般使用者。請以系統管理員身分開啟命令提示字元，執行一次：

```
tools\setoption.bat AllowNonAdminAccess 1
```

再重新連接觸控板。藍牙則可直接使用：驅動程式約每分鐘向 Windows 回報一次電量，因此剛連線時最多一分鐘會顯示「Not reported yet」。
</details>

<details>
<summary><b>會與 Windows 內建手勢衝突嗎？</b></summary>

兩者的起始方式不同：CuttingBoard 的手勢以重壓開始，而 Windows 並未賦予重壓任何意義。Gestures 頁會列出 Windows 使用的三指與四指滑動，若要變更可直接開啟 Windows 設定。
</details>

<details>
<summary><b>會占用多少資源？</b></summary>

agent 是一個原生程式，約 14 MB，未觸碰觸控板時 CPU 約 0%。設定 app 只在其視窗開啟時執行。
</details>

## 致謝

- [Vito Plantamura](https://github.com/vitoplantamura) 與 [MagicTrackpad2ForWindows](https://github.com/vitoplantamura/MagicTrackpad2ForWindows) 的貢獻者，包括本 app 起始的 WinUI 3 控制面板（commit [`9be00f5`](https://github.com/vitoplantamura/MagicTrackpad2ForWindows/commit/9be00f5)）
- [imbushuo](https://github.com/imbushuo) 與 [mac-precision-touchpad](https://github.com/imbushuo/mac-precision-touchpad) 的貢獻者
- 圖示來自 [Lucide](https://lucide.dev)（ISC 授權）

「Apple」與「Magic Trackpad」為 Apple Inc. 的商標。CuttingBoard 與 Apple 無關，亦未經 Apple 認可。

## 授權

[GPLv2](LICENSE)，與上游相同。
