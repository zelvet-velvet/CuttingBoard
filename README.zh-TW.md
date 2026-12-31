<p align="center"><img src="docs/art/banner-zh.png" width="100%" alt="CuttingBoard：把觸控板切成手勢、區域與數字鍵盤"></p>

<p align="center">
  <a href="#-為什麼選-cuttingboard"><img src="docs/art/zh-why.svg" width="16.66%" alt="選我！"></a><a href="#-功能"><img src="docs/art/zh-features.svg" width="16.66%" alt="功能"></a><a href="#-安裝"><img src="docs/art/zh-install.svg" width="16.66%" alt="安裝"></a><a href="#-快速開始"><img src="docs/art/zh-start.svg" width="16.66%" alt="開始"></a><a href="#-常見問題"><img src="docs/art/zh-faq.svg" width="16.66%" alt="問答"></a><a href="#-從原始碼建置"><img src="docs/art/zh-build.svg" width="16.66%" alt="建置"></a><br>
  <img src="docs/art/zh-windows.svg" width="16.5%" alt="Windows 11"><a href="https://github.com/vitoplantamura/MagicTrackpad2ForWindows/releases"><img src="docs/art/zh-driver.svg" width="50.23%" alt="需安裝 MagicTrackpad2ForWindows 驅動程式"></a><a href="LICENSE"><img src="docs/art/zh-license.svg" width="16.74%" alt="GPLv2 授權"></a><a href="README.md"><img src="docs/art/zh-lang.svg" width="16.5%" alt="English"></a>
</p>

CuttingBoard 讓 Apple Magic Trackpad 2（巧控板）在 Windows 上更好用：點擊手感自己調、手勢自己畫、觸控板的任何一塊都能指定動作，還能拿來打數字。免費，而且開放原始碼。

搭配 Vito Plantamura 開發的 [MagicTrackpad2ForWindows](https://github.com/vitoplantamura/MagicTrackpad2ForWindows) 驅動程式使用。驅動程式有 Microsoft 簽章，USB 和藍牙都能用，Lightning 與 USB-C 兩種機型都支援。CuttingBoard 不會修改驅動程式。

- **手感自己調**：拖曳圓點，從安靜到清脆、由輕到重，也可以完全靜音
- **手勢、區域與數字鍵盤**：重壓後畫個形狀就能執行動作，也能畫出任意大小的區域，或把整塊觸控板變成數字鍵盤
- **就在手邊**：電量就在通知區域，常用功能點一下就到
- **看見每根手指**：碰到哪裡、面積多大、壓得多重，即時顯示，畫面沿用自驅動程式本身的控制面板

<p align="center"><img src="docs/art/zh-gesture-editor-1.png" width="100%" alt="畫出來就執行：自己的形狀畫三次，再選要做什麼。"></p>

## <img src="docs/art/icons/why.svg" width="24" height="24" alt=""> 為什麼選 CuttingBoard

想在 Windows 上用 Magic Trackpad，另一個選擇是 [Magic Utilities](https://magicutilities.net/magic-trackpad/features)，一套內附驅動程式的付費軟體。兩者比較如下：

| | CuttingBoard | Magic Utilities |
| :--- | :--- | :--- |
| **價格** | **免費且開放原始碼**（GPLv2） | 每台裝置付費授權（1、2 或 5 年），可試用 28 天 |
| **手勢** | **自己畫的形狀**、五指滑動、桌面循環 | 固定的手勢組合，部分可調整，包含三指拖曳 |
| **區域** | **觸控板上任何位置**，輕點、按下、重壓或滑動 | 最多 3 個按鈕區 |
| **點擊手感** | **強度、清脆度與厚實度**，或靜音 | 點擊壓力，或靜音 |
| **各 app 專屬設定檔** | **有** | 未列出 |
| **數字鍵盤** | **有** | 未列出 |
| **電量** | 顯示於通知區域，有充電狀態與低電量提醒 | 電量顯示，可自訂提醒 |
| **安裝** | 先裝驅動程式，再裝 CuttingBoard | **一個安裝程式** |
| **裝置** | Magic Trackpad 2，Lightning 與 USB-C | **所有 Magic Trackpad、Magic Mouse 與 Magic Keyboard** |

<sub>Magic Utilities 的資訊取自其官網（2026 年 12 月 18 日）；「未列出」表示官網上沒有提到。</sub>

## <img src="docs/art/icons/features.svg" width="24" height="24" alt=""> 功能

### 通知區域

<p align="center"><img src="docs/art/zh-flyout.png" width="100%" alt="電量與開關，都在通知區域：點一下圖示，就能看電量、開關功能。"></p>

- **電量**：以圖形或數字顯示，配色跟著主題走，充電時會出現閃電。滑鼠移過去可看百分比與連線方式，電量低時會提醒
- **面板**：點一下圖示，就能看到電量和四個方塊：Number pad（數字鍵盤）、Firm press（重壓）、Loop desktops（桌面循環）、Zones（區域）。點方塊即可開關，其他設定請點 **Open CuttingBoard**
- **選單**：按右鍵可設定開機自動啟動、圖示樣式與顏色

### 點擊與游標

<p align="center"><img src="docs/art/zh-click.png" width="100%" alt="點擊手感隨你調：由輕到重、自己調配，也可以靜音點擊。"></p>

- **點擊手感**：輕、中、重，或自己調配：Snap（安靜到清脆）、Intensity（輕到重）與 Thump（厚實感）。開啟靜音點擊後，清脆聲與厚實感都會關閉
- **游標**：手指抬起時不亂跳、忽略不小心碰到的手掌與懸空的手指、點擊時固定不動。設定頁會實際測量抬起手指的習慣，方便照著調整

### 手勢

<p align="center"><img src="docs/art/zh-gesture-editor-3.png" width="100%" alt="辨識標準自己調：當場試畫，看看有多像。"></p>

- **重壓再畫**：比一般點擊更用力按下去，再畫出錄好的形狀，就能開啟 app、送出按鍵、執行指令、靜音等
- **只重壓**：不畫形狀也行，可以直接幫重壓指定動作，例如複製
- **五指滑動**：調整音量、亮度或播放進度，每跳一格都有觸感回饋
- **桌面循環**：用 Windows 的四指滑動切換桌面時，滑過最後一個會接回第一個

### 區域與設定檔

<p align="center"><img src="docs/art/zh-zones.png" width="100%" alt="區域大小、位置都隨你：畫一塊，移動、縮放，再選要做什麼。"></p>

- **區域**：想畫在哪裡、畫多大都可以，會自動貼齊邊緣。每個區域各有動作，用輕點、按下、重壓或滑動觸發
- **設定檔**：每個 app 可以各有一組區域，其他地方則套用預設的那一組
- **遊戲設定檔**：app 的設定檔也能設成遊戲模式，在區域上輕點或按住就會送出按鍵。點擊則保留觸控板原生的點擊，不會用軟體把輕點變成點擊，因為遊戲可能把這種點擊當成外掛。因此每次點擊都要實際按下去，詳見[常見問題的《英雄聯盟》](#-常見問題)。預設關閉，要到 Settings 開啟

### 數字鍵盤

<p align="center"><img src="docs/art/zh-number-pad.png" width="100%" alt="觸控板變數字鍵盤：按住角落開啟，打完數字，再按住就關閉。"></p>

- **開啟方式**：按住右下角即可開啟，也可改用其他方式。點擊或輕點都能輸入，再按住同一個角落的 Enter 就會關閉
- **摸得到也看得到**：每按一鍵都有一下觸感回饋，畫面上也有小小的 Num Lock 提示

### 觸感回饋

- **手指感覺得到**：執行手勢、滑動跳格或輸入按鍵時，觸控板會輕輕震一下。每種情況都有 12 種樣式可以選，也可以自己做

### 即時畫面

<p align="center"><img src="docs/art/zh-overview.png" width="100%" alt="每根手指，即時看見：碰到哪裡、面積多大、壓得多重，一目了然。"></p>

- **看見每根手指**：碰到哪裡、面積多大、壓得多重，即時顯示，畫面沿用自驅動程式本身的控制面板

**[更多畫面](docs/SCREENSHOTS.zh-TW.md)**

## <img src="docs/art/icons/install.svg" width="24" height="24" alt=""> 安裝

1. 先移除其他觸控板驅動程式，以免衝突：Magic Utilities、Trackpad++、Apple 官方的驅動程式，或這套驅動程式的舊版
2. 到[驅動程式的發布頁面](https://github.com/vitoplantamura/MagicTrackpad2ForWindows/releases)下載並安裝 **MagicTrackpad2ForWindows 驅動程式**，需要 2.3 以上版本。適用 Windows 11；Windows 10 請參考[驅動程式的替代做法](https://github.com/vitoplantamura/MagicTrackpad2ForWindows#note-about-windows-10)
3. 從 [Releases](https://github.com/zelvet-velvet/CuttingBoard/releases) 下載 CuttingBoard，解壓縮到獨立的資料夾。程式沒有數位簽章，第一次執行時 Windows 可能會顯示「Windows 已保護您的電腦」

## <img src="docs/art/icons/start.svg" width="24" height="24" alt=""> 快速開始

1. 執行 `CuttingBoard.Agent.exe`，電量會出現在通知區域。如果 Windows 把圖示收進 **^** 裡，拖到工作列上即可
2. 點一下圖示。功能一開始都是關閉的，點方塊就能開啟
3. 點 **Open CuttingBoard**，到 **Click** 頁選好手感，按 **Apply**，再點一下觸控板試試。第一次套用時 Windows 會要求系統管理員權限
4. 到 **Settings** 頁，在 **Driver access** 按 **Allow**。這樣才會有觸感回饋，用 USB 連線時也才看得到電量

## <img src="docs/art/icons/faq.svg" width="24" height="24" alt=""> 常見問題

<details>
<summary><b>會修改驅動程式嗎？</b></summary>

不會。驅動程式原本就會告訴 Windows 每根手指的位置、大小與力道。CuttingBoard 透過 Windows 的 Raw Input 讀取這些資料，並用驅動程式本身的介面處理設定、電量與觸感回饋。若日後有功能需要修改驅動程式，會向驅動程式的專案送 pull request，這樣驅動程式才能保有簽章。
</details>

<details>
<summary><b>還能用驅動程式本身的控制面板嗎？</b></summary>

可以。兩者寫入的是同一組驅動程式設定，最後儲存的那一邊就是觸控板實際使用的設定。
</details>

<details>
<summary><b>需要系統管理員權限嗎？</b></summary>

只需要一次，就是第一次套用驅動程式設定時（點擊手感、游標選項或 Driver access）。CuttingBoard 的輔助程式接著會建立排程工作，之後再改設定就不會再問；更新版本後會再問一次。其他功能都以一般使用者帳戶執行。

這個排程工作會以系統管理員權限執行輔助程式，並從你自己資料夾裡的檔案讀取要求，所以任何以你的帳戶執行的程式，也能不經詢問更改這些驅動程式設定，包括 Driver access。它只接受驅動程式本身的設定，且只能是整數。若不想保留，可照解除安裝的第 3 步刪除這個工作。
</details>

<details>
<summary><b>USB 連線時沒有電量，或感覺不到觸感回饋</b></summary>

在 CuttingBoard 的 **Settings** 頁，於 **Driver access** 按 **Allow**；若使用 USB，請再重新接上觸控板。按下後會開啟驅動程式的 `AllowNonAdminAccess` 選項，讓沒有系統管理員權限的 app 也能存取驅動程式，而且會套用到電腦上的所有 app，不只 CuttingBoard。

藍牙連線的電量不需額外設定。
</details>

<details>
<summary><b>會與 Windows 內建手勢衝突嗎？</b></summary>

不會。畫的手勢從重壓開始，滑動則用五指，這兩種 Windows 都沒有使用。Gestures 頁也會列出 Windows 的三指與四指手勢，若要變更可直接開啟 Windows 設定。
</details>

<details>
<summary><b>可以用來玩《英雄聯盟》嗎？</b></summary>

可以，但不算理想：每次點擊都要實際按下觸控板，輕點不算。

**為什麼輕點不能當點擊？** 要把輕點變成點擊，就得由 CuttingBoard 用軟體送出。遊戲分得出這種點擊和真的點擊，反作弊系統可能當成外掛，讓帳號有風險。所以在遊戲設定檔中，點擊一律交給觸控板本身，也就是 Windows 原生的點擊。

**玩起來如何？** 用一根手指移動游標；在底部的 Right click（右鍵）區域按下是右鍵，在區域上方按下是左鍵。在練習工具中實測，走路、攻擊、選取都能用，但每次點擊都要用力按，久了很累。要認真玩，還是用滑鼠比較好。

**仍然由軟體送出的有：**
- 指定給區域的按鍵（輕點或按住時送出）。沒有設定這類區域，就不會送出按鍵
- 把 Right click 區域移離右下角之後的左鍵點擊，所以請留在原位

無法保證反作弊系統不會誤判，使用前請先確認遊戲的規定。設定方式：先在 Settings 開啟 **Game profiles**，再到 Zones 頁新增 League of Legends 的設定檔。
</details>

<details>
<summary><b>會占用多少資源？</b></summary>

很少。常駐的只有一個小型原生程式，在工作管理員中約占 3 MB 記憶體，沒碰觸控板時 CPU 使用率幾乎是 0%。設定 app 只有開著視窗時才會執行。
</details>

<details>
<summary><b>如何解除安裝？</b></summary>

1. 在通知區域圖示的選單中關閉 **Start with Windows**，再選 **Quit**
2. 刪除 CuttingBoard 資料夾與 `%LOCALAPPDATA%\CuttingBoard`（設定、手勢與區域都存在這裡）
3. 如果套用過驅動程式設定，請刪除 `%ProgramData%\CuttingBoard`，並在工作排程器中刪除 `CuttingBoard\Driver settings` 工作，兩者都需要系統管理員權限

驅動程式會保留，並維持最後一次套用的設定。
</details>

## <img src="docs/art/icons/build.svg" width="24" height="24" alt=""> 從原始碼建置

需要 Visual Studio 2022 或更新版本，並安裝 **.NET 桌面開發**與**使用 C++ 的桌面開發**工作負載，以及 .NET 10 SDK。Windows App SDK 由 NuGet 還原。

三個程式請發布到同一個資料夾，否則會找不到彼此：

```
dotnet publish CuttingBoard.Agent/CuttingBoard.Agent.csproj -c Release -r win-x64 -o dist -p:DebugType=none
dotnet publish AmtPtpControlPanel.WinUI3/AmtPtpControlPanel.WinUI3.csproj -c Release -p:PublishProfile=win-x64 -o dist -p:DebugType=none
dotnet publish CuttingBoard.Helper/CuttingBoard.Helper.csproj -c Release -r win-x64 -o dist -p:DebugType=none
```

接著執行 `dist\CuttingBoard.Agent.exe`，再照[快速開始](#-快速開始)操作。

| 資料夾 | 內容 |
| :--- | :--- |
| `CuttingBoard.Agent/` | 背景 agent（C#、NativeAOT，無 UI 框架）：通知區域、面板、手勢、區域、數字鍵盤 |
| `AmtPtpControlPanel.WinUI3/` | 設定 app（WinUI 3、.NET 8），需要時才開啟，關掉視窗就結束 |
| `CuttingBoard.Helper/` | 套用驅動程式設定：詢問一次系統管理員後，透過排程工作執行，不再詢問 |
| `CuttingBoard.Probe/` | 測試輸入行為用的程式（壓力、延後點擊、背景輸入），不包含在發布版本中 |
| `tools/` | 測試腳本，多數來自上游 |

<details>
<summary><b>輸入探測程式</b>（測試用）</summary>

```
dotnet publish CuttingBoard.Probe/CuttingBoard.Probe.csproj -c Release -r win-x64 --self-contained false -o dist\probe
```

`dist\probe\CuttingBoard.Probe.exe`（不需系統管理員）顯示手指壓力與每次點擊的峰值，可延後每次左鍵點擊以判斷重壓，計算其他 app 在前景時收到的觸控影格數，並測試第一個與最後一個虛擬桌面之間的切換。記錄寫入 `%LOCALAPPDATA%\CuttingBoard\probe`。延後點擊使用低階滑鼠 hook：勾選後才會啟用，關閉視窗就停止。
</details>

## 問題與回報

請[開一個 issue](https://github.com/zelvet-velvet/CuttingBoard/issues)。回報錯誤時，請附上 Windows 版本、驅動程式版本，以及使用 USB 還是藍牙連線。

## 支持一下

CuttingBoard 是利用空閒時間做的。覺得好用的話，可以請我喝杯咖啡！

<a href="https://ko-fi.com/zelvet_velvet"><img src="docs/art/zh-kofi.svg" height="46" alt="在 Ko-fi 請我喝杯咖啡"></a>

## 致謝

- [Vito Plantamura](https://github.com/vitoplantamura) 與 [MagicTrackpad2ForWindows](https://github.com/vitoplantamura/MagicTrackpad2ForWindows) 的貢獻者，包括本 app 所沿用的 WinUI 3 控制面板及其觸控板即時畫面（commit [`9be00f5`](https://github.com/vitoplantamura/MagicTrackpad2ForWindows/commit/9be00f5)）
- [imbushuo](https://github.com/imbushuo) 與 [mac-precision-touchpad](https://github.com/imbushuo/mac-precision-touchpad) 的貢獻者
- 圖示來自 [Lucide](https://lucide.dev)（ISC 授權）

開發過程使用 AI 程式工具（Claude Code）協助。

「Apple」與「Magic Trackpad」為 Apple Inc. 的商標。CuttingBoard 與 Apple 無關，也未經 Apple 認可。

## 授權

[GPLv2](LICENSE)，與上游相同。
