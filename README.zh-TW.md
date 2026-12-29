<p align="center"><img src="docs/art/banner-zh.png" width="100%" alt="CuttingBoard：把觸控板切成手勢、區域與數字鍵盤"></p>

<p align="center">
  <a href="#-為什麼選-cuttingboard"><img src="docs/art/zh-star.svg" height="40" alt="選我！"></a>
  <a href="#-功能"><img src="docs/art/zh-layout-grid.svg" height="40" alt="功能"></a>
  <a href="#-安裝"><img src="docs/art/zh-download.svg" height="40" alt="安裝"></a>
  <a href="#-快速開始"><img src="docs/art/zh-play.svg" height="40" alt="開始"></a>
  <a href="#-常見問題"><img src="docs/art/zh-circle-help.svg" height="40" alt="問答"></a>
  <a href="#-從原始碼建置"><img src="docs/art/zh-hammer.svg" height="40" alt="建置"></a>
</p>
<p align="center">
  <a href="README.md"><img src="docs/art/zh-lang.svg" height="28" alt="English"></a>
  <img src="docs/art/zh-windows.svg" height="28" alt="Windows 11">
  <a href="https://github.com/vitoplantamura/MagicTrackpad2ForWindows/releases"><img src="docs/art/zh-driver.svg" height="28" alt="需安裝 MagicTrackpad2ForWindows 驅動程式"></a>
  <a href="LICENSE"><img src="docs/art/zh-license.svg" height="28" alt="GPLv2 授權"></a>
</p>

CuttingBoard 建立在 Vito Plantamura 開發的 [MagicTrackpad2ForWindows](https://github.com/vitoplantamura/MagicTrackpad2ForWindows) 驅動程式上。這套驅動程式有 Microsoft 簽章，支援 USB（Lightning 與 USB-C）和藍牙連線的 Magic Trackpad 2。CuttingBoard 不動驅動程式本身，而是加上一個把每個選項都講清楚的設定 app，以及更多使用觸控板的方式。

- **手感自己調**：在觸感板上拖一拖，點擊從輕到重任你選，也能靜音，調完馬上就感受得到
- **一塊板子，多種玩法**：重壓後畫出自己錄的手勢、在任何位置畫出大小隨意的區域，整塊觸控板還能變成數字鍵盤
- **隨手可及**：電量就在通知區域，點一下就能叫出功能面板

<p align="center"><img src="docs/art/zh-overview.png" width="100%" alt="每根手指，即時看見：碰到哪裡、面積多大、壓得多重，一目了然。"></p>

## <img src="docs/art/icons/star.svg" width="20" height="20" alt=""> 為什麼選 CuttingBoard

想在 Windows 上用 Magic Trackpad，另一個選擇是 [Magic Utilities](https://magicutilities.net/magic-trackpad/features)，一套自帶驅動程式的付費軟體。兩者比較如下：

| | CuttingBoard | Magic Utilities |
| :--- | :--- | :--- |
| **價格** | **免費且開放原始碼**（GPLv2） | 每台裝置付費授權（1、2 或 5 年），可試用 28 天 |
| **手勢** | **自己畫的形狀**、五指滑動、桌面循環 | 固定的手勢組合，部分可調整 |
| **區域** | **觸控板上任何位置**，輕點或按下 | 底部最多 3 個按鈕區 |
| **點擊手感** | **強度、清脆度與厚實度**，或靜音 | 點擊壓力，或靜音 |
| **各 app 專屬設定檔** | **有** | 未列出 |
| **數字鍵盤** | **有** | 未列出 |
| **電量** | 顯示於通知區域，有低電量提醒 | 電量顯示，可自訂提醒 |
| **安裝** | 先裝驅動程式，再裝 CuttingBoard（尚未發布，需自行建置） | **一個安裝程式** |
| **裝置** | Magic Trackpad 2，Lightning 與 USB-C | **所有 Magic Trackpad、Magic Mouse 與 Magic Keyboard** |

<sub>Magic Utilities 的內容依其網站於 2026 年 12 月 18 日的說明；「未列出」表示我們在該網站上未找到相關說明。</sub>

## <img src="docs/art/icons/layout-grid.svg" width="20" height="20" alt=""> 功能

### 通知區域

<p align="center"><img src="docs/art/zh-flyout.png" width="100%" alt="點一下，全都有：點通知區域的圖示，就能看電量、開關功能。"></p>

- **電量**：可用電量條或數字顯示，配色跟著你的主題走；滑鼠移過去就能看到百分比與連線方式
- **面板**：點一下圖示，就能看到電量和各功能的磚塊；點磚塊即可開關功能，或點 **Open CuttingBoard** 開啟設定
- **選單**：按右鍵可設定開機自動啟動、圖示樣式與顏色

### 點擊與游標

<p align="center"><img src="docs/art/zh-click.png" width="100%" alt="點擊手感隨你調：由輕到重、自己調配，也可以靜音點擊。"></p>

- **點擊手感**：輕、中、重，或在觸感板上自訂（橫軸是 Snap、縱軸是 Intensity，旁邊另有 Thump），也可以靜音
- **游標**：手指抬起時立刻停住游標、忽略懸空的手指、防止手掌誤觸、點擊時固定游標。頁面還能實測你抬起手指的方式，依你的手來調整
- **即時檢視**：手指一碰到觸控板，就即時畫出每根手指的位置、大小與壓力

### 手勢

<p align="center"><img src="docs/art/zh-gesture-editor-1.png" width="100%" alt="畫出來就執行：自己的形狀畫三次，再選它要做什麼。"></p>

- **重壓再畫**：比一般點擊更用力按下去，接著畫出事先錄好的形狀，就會執行對應的動作，例如開啟 app、送出按鍵、切換設定
- **五指滑動**：調整音量、亮度或播放進度，每跳一格都有觸感回饋
- **桌面循環**：用 Windows 的四指滑動切換桌面時，滑過最後一個會接回第一個

### 區域與設定檔

<p align="center"><img src="docs/art/zh-zones.png" width="100%" alt="區域大小、位置都隨你：畫一塊，移動、縮放，再選它要做什麼。"></p>

- **區域**：角落、邊緣或任意矩形都能設成區域，各自指定輕點或按下的動作，畫的時候會自動貼齊邊緣
- **設定檔**：每個 app 可以有自己的一組區域，其他地方則套用一個預設設定檔。遊戲設定檔預設關閉，也不會自己送出點擊或移動游標

### 數字鍵盤

<p align="center"><img src="docs/art/zh-number-pad.png" width="100%" alt="指尖下的數字鍵盤：按住角落開啟，輸入數字，再按住即關閉。"></p>

- **整塊觸控板變數字鍵盤**：按住角落開啟（也可改用其他方式），點擊或輕觸都能輸入，按住 Enter 即關閉
- **摸得到也看得到**：每按一鍵都有一下觸感回饋，畫面上也有小小的 Num Lock 提示

### 觸感回饋

- **什麼時候、什麼感覺**：手勢執行、滑動跳格、按鍵輸入等時刻，都能各自指定觸感樣式，內建 12 種，也可以自己做

**[更多畫面](docs/SCREENSHOTS.zh-TW.md)**

## <img src="docs/art/icons/download.svg" width="20" height="20" alt=""> 安裝

1. 到[驅動程式的發布頁面](https://github.com/vitoplantamura/MagicTrackpad2ForWindows/releases)下載並安裝 **MagicTrackpad2ForWindows 驅動程式**。適用 Windows 11；Windows 10 請參考[驅動程式的替代做法](https://github.com/vitoplantamura/MagicTrackpad2ForWindows#note-about-windows-10)
2. 從 [Releases](https://github.com/zelvet-velvet/CuttingBoard/releases) 下載 CuttingBoard，解壓縮到一個專用資料夾（第一版發布後提供）

## <img src="docs/art/icons/play.svg" width="20" height="20" alt=""> 快速開始

1. 執行 `CuttingBoard.Agent.exe`（不需系統管理員權限）。電量會出現在通知區域；Windows 11 可能會先把新圖示收進 **^** 裡，把它拖到工作列上即可
2. 點一下圖示開啟面板，再點 **Open CuttingBoard**
3. 到 **Click** 頁選好手感後按 **Apply**。第一次套用會要求一次系統管理員權限，之後就不會再問

## <img src="docs/art/icons/circle-help.svg" width="20" height="20" alt=""> 常見問題

<details>
<summary><b>會修改驅動程式嗎？</b></summary>

不會。驅動程式以精確式觸控板（Precision Touchpad）向 Windows 回報每根手指（位置、接觸大小、壓力、手掌），Windows 再透過 Raw Input 交給 app。CuttingBoard 讀取這些資料，並透過驅動程式本身的介面處理設定、電量與觸感回饋。若日後有功能需要修改驅動程式，會以 pull request 提交到上游，讓驅動程式保有簽章。
</details>

<details>
<summary><b>需要系統管理員權限嗎？</b></summary>

只有第一次套用驅動程式設定（點擊手感、游標選項）時需要：Windows 會詢問一次，CuttingBoard 的輔助程式接著建立排程工作，之後再改設定就不會跳出提示。agent、手勢、區域與數字鍵盤都以你自己的帳戶執行。
</details>

<details>
<summary><b>藍牙可顯示電量，USB 卻不行</b></summary>

以 USB 連線時，驅動程式需開啟 `AllowNonAdminAccess` 選項才會回應一般使用者。請以系統管理員身分開啟命令提示字元，執行一次：

```
tools\setoption.bat AllowNonAdminAccess 1
```

然後重新接上觸控板。藍牙不需額外設定：驅動程式約每分鐘向 Windows 回報一次電量，因此剛連線時最多一分鐘會顯示「Not reported yet」。
</details>

<details>
<summary><b>會與 Windows 內建手勢衝突嗎？</b></summary>

不會，兩者的觸發方式不同：CuttingBoard 的手勢從重壓開始，而 Windows 沒有替重壓指定任何功能。Gestures 頁會列出 Windows 使用的三指與四指滑動，若要變更可直接開啟 Windows 設定。
</details>

<details>
<summary><b>會占用多少資源？</b></summary>

agent 是單一原生程式，約 14 MB，沒碰觸控板時 CPU 使用率約 0%。設定 app 只在視窗開著時執行。
</details>

## <img src="docs/art/icons/hammer.svg" width="20" height="20" alt=""> 從原始碼建置

給想參與開發的人：只想使用 CuttingBoard，請直接[安裝](#-安裝)發布版本。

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
| `tools/` | 來自上游的測試腳本 |

<details>
<summary><b>輸入探測程式</b>（測試用）</summary>

```
dotnet publish CuttingBoard.Probe/CuttingBoard.Probe.csproj -c Release -r win-x64 --self-contained false -o dist\probe
```

`dist\probe\CuttingBoard.Probe.exe`（不需系統管理員）顯示手指壓力與每次點擊的峰值，可延後每次左鍵點擊以判斷重壓，在其他 app 位於前景時計算觸控影格數，並測試第一個與最後一個虛擬桌面之間的切換。記錄寫入 `%LOCALAPPDATA%\CuttingBoard\probe`。延後點擊使用低階滑鼠掛鉤：勾選後才開啟，關閉視窗即停止。
</details>

## 致謝

- [Vito Plantamura](https://github.com/vitoplantamura) 與 [MagicTrackpad2ForWindows](https://github.com/vitoplantamura/MagicTrackpad2ForWindows) 的貢獻者，包括本 app 所沿用的 WinUI 3 控制面板（commit [`9be00f5`](https://github.com/vitoplantamura/MagicTrackpad2ForWindows/commit/9be00f5)）
- [imbushuo](https://github.com/imbushuo) 與 [mac-precision-touchpad](https://github.com/imbushuo/mac-precision-touchpad) 的貢獻者
- 圖示來自 [Lucide](https://lucide.dev)（ISC 授權）

「Apple」與「Magic Trackpad」為 Apple Inc. 的商標。CuttingBoard 與 Apple 無關，也未獲 Apple 背書。

## 授權

[GPLv2](LICENSE)，與上游相同。
