# Android 版（APK）開發計畫

狀態：**M0～M5 完成，第一個正式版 1.0.0 已打包並裝機驗證**（2026-12-04）。尚待：熱點與另一支手機掃碼（M4）、熄屏滿 30 分鐘驗收（M3，暫緩）。

目標：產出一個可直接安裝的 `.apk`，**後端 Host 就在手機裡執行**。不需要電腦、不需要外網；同一個 Wi-Fi（或手機熱點）下的其他裝置可以用瀏覽器掃 QR Code 加入。

## 1. 成品樣貌

```
┌─ Android App（單一程序）──────────────────────────┐
│  MainActivity：全螢幕 WebView → http://127.0.0.1:5000 │
│  HostService（前景服務）                              │
│    └ Kestrel + SignalR + 遊戲服務（現有 C# 程式碼）   │
│       監聽 0.0.0.0:5000                               │
└──────────────────────────────────────────────┘
          ▲ 區域網路 HTTP / WebSocket
     其他手機、平板、電腦的瀏覽器
```

- 本機單人（對 AI、AI 觀戰、爭霸賽）完全離線可玩。
- Angular 前端、Hub、遊戲邏輯與桌機版**共用同一份原始碼**，不分叉（硬性要求，見第 3 節）。
- APK 是**完整版**，不是刪減功能的簡易版。
- 桌機版（`build.bat` → exe）行為不變。

## 2. 技術路線

主要難題：**微軟沒有提供 Android 版的 ASP.NET Core runtime pack**。在 Android 專案直接寫 `<FrameworkReference Include="Microsoft.AspNetCore.App" />` 會建置失敗（NETSDK1082，見 [dotnet/aspnetcore#35077](https://github.com/dotnet/aspnetcore/issues/35077)）。

| 路線 | 做法 | 優點 | 風險／代價 |
|---|---|---|---|
| **A（採用）** | .NET for Android App，以 `<Reference HintPath>` 引用本機 `dotnet\shared\Microsoft.AspNetCore.App\<版本>\` 的 DLL，Kestrel 跑在 App 程序裡 | 單一程序、全 C#、不必另外下載套件 | 非官方支援；.NET 10 已於 M0 實機驗證；.NET 升版要跟著改版本路徑 |
| B（備案） | 後端發布成 `linux-bionic-arm64` 原生執行檔，改名 `lib*.so` 放進 APK，由 App 以子程序啟動 | 後端幾乎就是現在的主控台程式 | 需下載 linux-arm64 的 ASP.NET runtime pack；bionic 目標支援有限；子程序可能被系統回收 |
| C（不建議） | 拿掉 ASP.NET Core，自寫內嵌伺服器，或把規則與 AI 改寫成 TypeScript | 沒有相容性風險 | 工作量大，且違反共用原始碼的要求 |
| D（不採用） | Termux 之類的環境執行 | 免改程式 | 不是一個可直接安裝的 APK |

### 2.1 路線 A 的實作要點

| 項目 | 做法 |
|---|---|
| 框架 | `net10.0-android`，最低 API 26，目標 API 36（框架預設） |
| ASP.NET Core | 引用 shared runtime 的 DLL（版本跟著目前的 SDK，排除 IIS、HttpSys） |
| `Microsoft.Extensions.*` | DI 相關取自同一份 shared runtime，避免型別不一致；其餘可用 NuGet |
| 啟動伺服器 | 在前景服務中啟動 Kestrel，監聽 5000；啟動寫法與桌機版相同（`WebApplication`） |
| 保持執行 | 常駐通知、CPU WakeLock、服務設為 `Sticky`、防止重複啟動 |
| 前端與內容 | Angular 產物與 `Content` 放進 `Assets`，版本改變時解到內部儲存；版本號由建置自動帶入，更新時**整個清掉**舊的 `wwwroot`（輸出是平放的） |
| 快取 | 圖片與音樂檔名沒有雜湊，不可設長期快取 |
| 區網位址 | `ConnectivityManager`，Java `NetworkInterface` 備援 |
| 建置設定 | `InvariantGlobalization=true`（避免啟動時載入語系組件而崩潰）；Debug 版 `AndroidLinkMode=None`；`EmbedAssembliesIntoApk=true`。M0 確認中文與記譜不受影響 |

## 3. 原始碼共用：一套程式、兩個殼

目的：**改一個功能只改一次。** 本專案後端是純 C# 遊戲邏輯與記憶體狀態，目前沒有看到依賴 Windows 的功能，畫面是同一份 Angular，因此條件適合完整共用（實際以 M0、M2 建出 APK 為準）。

```
backend/
  WulinChess.Api/          # 桌機版，也是所有共用原始碼的所在
    WulinHost.cs           # 服務註冊與路由（M1 已抽出）
    ContentPaths.cs        # 內容檔位置，由啟動外殼決定
    Program.cs             # 只剩桌機的啟動外殼
  WulinChess.Android/      # 新增（net10.0-android），只放手機外殼
    WulinChess.Android.csproj   # 以 <Compile Include="..\WulinChess.Api\**\*.cs"> 連結原始碼
    GlobalUsings.cs        # 補上 Web SDK 的隱含 using
    MainActivity.cs        # WebView
    GameServer.cs          # 在程序內啟動伺服器
    HostService.cs         # 前景服務、WakeLock、Wi-Fi lock、閒置關閉
    AppShutdown.cs         # 結束整個 App
    RemoteConnections.cs   # 統計其他裝置連線（中介層）
    BatteryPrompt.cs       # 電池最佳化說明
    AndroidLanAddress.cs   # 手機的區域網路位址
    PayloadExtractor.cs    # 首次啟動／更新後解出 wwwroot 與 Content
build-apk.bat
```

連結原始碼時排除 `Program.cs` 與 `bin`、`obj`。不用專案參考，因為 `WulinChess.Api` 是 Web SDK 的執行檔專案，Android 專案無法直接參考它的框架相依。

### 3.1 怎麼分

| 部分 | 份數 | 內容 |
|---|---|---|
| 規則、AI、爭霸賽、Hub、DTO | 一份 | Android 專案編譯同一批 `.cs` |
| 服務註冊與路由 | 一份 | `WulinHost` |
| Angular 前端 | 一份 | 同一次 `npm run build`，只在執行時判斷是否在 App 內 |
| 人物、台詞、場地、音樂 | 一份 | 打包時放進 APK |
| 啟動外殼 | 各一份 | 桌機是 `Program.cs`；手機是 Activity、前景服務、資源解壓 |

### 3.2 規定

- **硬性要求：** 任何里程碑若需要複製一份遊戲程式才能過關，先停下來討論。
- 共用程式裡**不寫 `#if ANDROID`**；平台差異（內容檔路徑、區網位址偵測）以介面或設定傳入。
- 現在的 `Program.cs` 用 `WebApplication` 與 Minimal API。M0 已確認 Android 上可直接用（見 7.2），`WulinHost` 兩邊共用同一種寫法。
- 平時的建置腳本也編譯一次 Android 專案，改壞了當場發現。

### 3.3 仍需要動 Android 專案的情況

- 手機本身的行為（通知、返回鍵、熄屏）。
- 用到新的 ASP.NET Core 元件或 NuGet 套件：Android 端要補引用（引用清單盡量用萬用字元）。
- .NET 升版：shared runtime 的版本路徑要跟著更新（讓建置自動抓版本）。

日常新增棋種、改規則、調 AI、改畫面或台詞都不用碰 Android 專案。

## 4. 需要修改的地方

### 4.1 後端（共用程式碼）

| 項目 | 現況 | 修改 |
|---|---|---|
| 啟動 | ✅ `WulinHost.Build(builder, content, configureShell)` | 外殼在 builder 指定內容根目錄與 `wwwroot`，並自行決定監聽網址與啟停 |
| 內容檔路徑 | ✅ `ContentPaths`（預設仍是執行檔旁的 `Content`） | Android 傳入解出資源的資料夾 |
| 區域網路位址 | ✅ `ILanAddressProvider`，桌機實作 `LanAddress` 讀不到的項目會略過 | Android 在 builder 上先註冊自己的實作（`ConnectivityManager` ＋ Java `NetworkInterface`），另需測熱點 |
| 關閉功能的掛接點 | ✅ `configureShell` 參數 | Android 用來統計其他裝置的連線（見 4.3） |
| 剪裁（trimming） | 不適用 | SignalR 與 JSON 靠反射。Debug 設 `AndroidLinkMode=None`；Release 沿用預設（只剪 SDK 組件），M0 以實機 Release 版驗證，有問題再關閉 |

### 4.2 Android 殼層

- **WebView**：開啟 JavaScript、DOM Storage；允許不經手勢播放音訊（開場音樂可直接播）；只允許 `127.0.0.1` 的明文 HTTP；外部連結交給系統瀏覽器。
- **啟動順序**：啟動畫面 → 解出資源 → 啟動 Kestrel → 就緒後才載入頁面；失敗時顯示錯誤文字。
- **連接埠**：固定 5000，被占用時換下一個並提示（換埠會讓 localStorage 的靜音設定等看似遺失，因為來源不同）。
- **前景服務**：伺服器執行期間顯示常駐通知「江湖開張中」，並持有 CPU WakeLock 與 Wi-Fi lock，避免切到背景或熄屏後斷線；通知上提供「關閉伺服器」（見 4.3）。重複啟動要有保護，避免連接埠衝突。
- **返回鍵**：優先走 WebView 歷史（對局頁沿用現有的離開確認視窗），在大廳按返回則詢問是否結束（見 4.3）。
- **螢幕**：支援直向與橫向，旋轉時不重建 Activity；處理瀏海與手勢列的安全區域；對局中保持螢幕常亮。
- **電池最佳化**：首次啟動時說明原因，請使用者允許本 App「不受電池最佳化限制」（拒絕仍可使用）。部分廠牌（小米、OPPO、vivo 等）另有自己的背景限制，需手動設定，在說明畫面提示。
- **熄屏**：伺服器靠前景服務、CPU WakeLock 與 Wi-Fi lock 維持。開 Host 的手機上的玩家另當別論：熄屏後 WebView 可能被放慢或暫停，亮屏後要能接回原局（沿用 60 秒重連期限）。

### 4.3 關閉伺服器

關閉功能**全部做在 Android 外殼**，不改前端畫面，也不改 Hub。

| 情境 | 行為 |
|---|---|
| 通知列按「關閉伺服器」 | Android 原生通知按鈕，結束服務與 App |
| 在大廳按返回鍵 | 跳出原生對話框詢問是否結束；沒開通知權限時靠這個方式關閉 |
| 關閉時有其他裝置在線 | 先在對話框顯示人數，確認後才關閉（從通知列按下時也一樣） |
| 閒置 | 沒有其他裝置連線，且 App 在背景超過 15 分鐘，自動結束 |
| 在最近使用清單滑掉 App | 沒有其他裝置連線就一併關閉；有人在線則保留伺服器與通知 |
| 按 Home 鍵 | 只移到背景，伺服器照常運作 |

- 關閉時依序停掉 Kestrel、釋放 CPU WakeLock 與 Wi-Fi lock、移除常駐通知。
- 「其他裝置」指非本機（非 `127.0.0.1`）的 SignalR 連線，由外殼透過 `WulinHost` 的掛接點插入中介層統計。
- **不做打烊訊息**：關閉後其他裝置不會收到通知，只會看到連線中斷、重連失敗。
- 大廳不另加「結束」按鈕。

### 4.4 前端

- **另開分頁**：場地與爭霸賽用 `window.open`。App 內的 WebView 只有一頁，需加「App 模式」判斷，一律在本頁換路由，「關閉分頁」改為「返回大廳」。遠端瀏覽器不受影響。
- **邀請 QR Code**：App 以 `127.0.0.1` 開啟，現有 `ShareUrlService` 已會改用區域網路網址，只需實機確認。沒有任何區域網路時隱藏 QR Code 並提示「開啟 Wi-Fi 或熱點即可邀請同道」。
- **版面**：現有手機直向版面沿用；實機檢查象棋棋盤、爭霸賽對戰表、`/admin`。

## 5. 行為差異與限制

- **App 被系統結束或手機重開，所有對局就消失**（伺服器是記憶體狀態，沒有資料庫）。本計畫不做存檔。
- **AI 棋力**：思考以時間為上限（0.8／1.8／3.2 秒），手機較慢時是搜得較淺，不是等得較久。實機需量測掌門人、一代宗師的象棋搜尋深度；落差太大再調 `SearchProfile`。
- **耗電**：象棋高難度 AI 對 AI 連續對弈會明顯發熱。
- **連線範圍**：僅限區域網路。外網對戰不在本計畫內。
- **安全**：區域網路內任何人都能連入手機上的伺服器（與現在的電腦版相同）。公共 Wi-Fi 上建議加一個「僅限本機」開關（改監聽 `127.0.0.1`）。
- **APK 大小**：M2 的 Release 版約 52 MB（含 arm64 與 x64；素材壓縮後約 26 MB）。M5 只出 arm64 會再小一些，音樂不需要另外降位元率。

## 6. 開發環境

| 項目 | 本機現況（2026-12-04） |
|---|---|
| .NET SDK 10.0.404、`android` workload | 已安裝（36.1.118；安裝前建置回報 NETSDK1147） |
| ASP.NET Core shared runtime | 有 10.0.15（路線 A 直接引用） |
| Android SDK | `C:\Program Files (x86)\Android\android-sdk`（platforms 至 36） |
| JDK | 17（`C:\Program Files (x86)\Android\openjdk\jdk-17.0.14`），可建置 |
| 測試裝置 | 需要一支 Android 實機（arm64）；模擬器僅能驗證 x64 組建 |
| 需下載 | 路線 A 不需 runtime pack（NuGet 套件仍會在還原時下載）；路線 B 才需要 |

## 7. 里程碑

| 里程碑 | 內容 | 完成標準 | 估計 |
|---|---|---|---|
| **M0 可行性驗證** | 依 2.1 的設定做最小 `net10.0-android` App：Kestrel + 一個 SignalR Hub + WebView 一頁 HTML；試 `WebApplication` 能否使用。路線 A 失敗才試 B | **實機 Release 版**上，手機本身與另一台裝置都能透過 Hub 收發訊息；啟動寫法定案 | 0.5～1 天 |
| M1 後端可嵌入 | 抽出 `WulinHost`、內容路徑可設定、`LanAddress` 容錯 | 現有測試全過（含暗棋 300 局指紋），桌機版打包正常 | 0.5 天 |
| M2 App 本體 | 新專案、資源解出、WebView、啟動畫面 | 手機上可完整下完暗棋與象棋對 AI、爭霸賽 | 1～2 天 |
| M3 手機行為 | 前景服務、返回鍵、關閉伺服器（4.3）、旋轉、安全區域、App 模式、音訊（背景靜音） | 切到背景 5 分鐘、旋轉後對局仍在；熄屏驗收通過（7.1）；4.3 各情境實機通過，關閉後通知消失、連接埠釋放 | 1～2 天 |
| M4 區網對戰 | 位址偵測、QR Code、Wi-Fi 與熱點測試 | 另一支手機掃碼加入、觀戰、斷線重連 | 1 天 |
| M5 打包發布 | `build-apk.bat`（先建前端再建 APK）、簽章、圖示、版本號、瘦身 | 產出已簽章 `publish/WulinChess.apk`，全新手機可安裝；更新安裝後資源有換新 | 1 天 |

估計合計 5～8 個工作天，前提是 M0 走路線 A 成功。

### 7.1 熄屏驗收（M3，實機 Release 版）

| 項目 | 通過標準 |
|---|---|
| Host 手機熄屏 30 分鐘 | 另一支手機能持續下棋、AI 照常回應，期間不斷線 |
| Wi-Fi | 上述條件通過 |
| 手機熱點 | 上述條件通過；記錄熱點是否會自動關閉及需要的設定 |
| Host 本人對局中按電源鍵熄屏再亮屏 | 60 秒內亮屏能接回原局 |
| 電池最佳化 | 允許與拒絕兩種情況各測一次，記錄差異 |

熄屏不暫停閒置計時：輪到的一方超過 5 分鐘（象棋爭霸賽 10 分鐘）沒下棋仍判負，測試時雙方需持續走子。

簽章金鑰（keystore）與密碼**不進版控**；金鑰遺失後，已安裝的使用者必須先解除安裝才能裝新版。

### 7.2 M0 驗證結果（2026-12-04）

以一次性的最小 App 驗證（Kestrel + 一個 SignalR Hub + WebView 一頁 HTML），驗證完已刪除。

| 項目 | 結果 |
|---|---|
| 路線 A | **可行**。Release 建置 0 警告 0 錯誤，APK 約 25 MB（不含遊戲素材，含 arm64 與 x64） |
| 啟動寫法 | **可直接用 `WebApplication` 與 Minimal API**，不必改用 `WebHostBuilder` |
| 組件引用 | 萬用字元引用 shared runtime 10.0.15（排除 HttpSys、IIS） |
| 模擬器（API 35，x64） | 本機 WebView 經 WebSocket 連上 Hub；電腦端用戶端經模擬器連接埠轉向連入，雙向廣播都收到；中文內容正常 |
| 熄屏 | 沒有前景服務與 WakeLock 的驗證程式，模擬器休眠後伺服器不回應，喚醒後恢復：4.2 的措施是必要的 |
| arm64 實機（Samsung SM-S9310，Android 17，Release 版） | Kestrel 啟動、本機 WebView 經 WebSocket 收發正常；電腦端用戶端經 USB 連接埠轉發連入，雙向廣播都收到 |
| 版面 | API 35 與實機上網頁頂端都被標題列蓋住：M2 需不用標題列並處理安全區域 |
| 區域網路（手機走 Wi-Fi，電腦走有線，不經 USB 轉發） | 電腦端 SignalR 用戶端以手機 IP 連入，雙向廣播都收到 |
| **尚未驗證**（留給後續里程碑） | 手機熱點、另一支手機的瀏覽器、遊戲本身的程式碼在 Android 上編譯與執行 |

### 7.3 M1 結果（2026-12-04）

| 項目 | 結果 |
|---|---|
| 現有測試 | 163 項全過（含暗棋 300 局指紋） |
| 桌機版 | 單一執行檔發布成功並可啟動；重構前後的 API、靜態檔回應標頭、SignalR negotiate 結果相同 |
| Android 試編譯 | 共用原始碼（排除 `Program.cs`）以 `net10.0-android` 編譯 0 錯誤；1 個警告：`LanAddress` 讀預設閘道在 Android 不支援（已容錯，Android 會換掉此實作） |
| Android 需補的 global using | `Microsoft.AspNetCore.Builder`／`Hosting`／`Http`／`Routing`、`Microsoft.Extensions.Configuration`／`DependencyInjection`／`Hosting`／`Logging` |

### 7.4 M2 結果（2026-12-04）

建置（先在 `frontend/` 執行 `npm run build`）：

```
dotnet build backend/WulinChess.Android/WulinChess.Android.csproj -c Release
```

- 前端與內容檔在建置時打成 `payload.zip`，以其雜湊為版本號；App 啟動時版本不同就整個重新解開。
- App 模式（4.4）：WebView 的 User-Agent 附加 `WulinChessApp`，前端一律在本頁換路由，不另開分頁。
- WebView 的 `TextZoom` 固定 100：預設會套用系統字型大小（實機設定 1.3 倍），造成字過大、版面擠壓。
- 已提前做了部分 M3 項目：沒有標題列、避開系統列與瀏海、旋轉不重建 Activity、對局中螢幕常亮、基本返回鍵（有上一頁就回上一頁，否則退到背景）。
- `-p:WebViewDebug=true` 可用 Chrome DevTools 連進 App 內網頁，只供測試。

| 實機驗證（SM-S9310，Android 17） | 結果 |
|---|---|
| 啟動、大廳、場地圖片 | 正常 |
| 暗棋真人對 AI | 使用者在手機上實際開局 |
| 象棋真人對 AI | App 網頁內走子，AI 回應、中文棋譜正確；投降與確認視窗正常 |
| 爭霸賽畫面 | 設定、抽籤、開戰、投降淘汰、對戰表、返回大廳正常 |
| 完整對局（電腦經 USB 呼叫手機伺服器） | 暗棋 AI 對 AI 73 步分出勝負；象棋 AI 對 AI 50 步將死 |
| 完整爭霸賽（同上，AI 代打） | 暗棋打到決賽奪冠；象棋打到決賽落敗 |
| 桌機版測試 | 163 項全過 |

尚未確認：返回鍵、音樂與音效是否出聲、象棋棋盤的實機觀感、QR Code（M4）、AI 搜尋深度（第 5 節）。

### 7.5 M3 結果（2026-12-04）

模擬器（API 35）驗證，用 `-p:WebViewDebug=true` 的測試版（閒置時間縮短為 1 分鐘）；「其他裝置」以模擬器連接埠轉向連入。

| 項目 | 結果 |
|---|---|
| 前景服務 | 類型 connectedDevice，常駐通知與 WakeLock 正常 |
| 首次啟動 | 先要求通知權限，再顯示電池最佳化說明 |
| 熄屏＋強制 Doze 150 秒 | 遠端連線持續有回應，通知顯示在線人數 |
| 大廳按返回 | 顯示「關閉／取消／退到背景」 |
| 對局頁按返回 | 網頁的離開確認視窗 |
| 有人在線時要求關閉 | 對話框顯示人數 |
| 確認關閉、無人在線時由通知關閉 | 程序、通知、連接埠都消失（以 `ActionClose` 啟動模擬通知按鈕） |
| 閒置自動關閉 | 生效；因每 30 秒檢查一次，比設定值晚 30～60 秒 |
| 移除工作（滑掉 App） | 無人在線一併關閉；有人在線保留伺服器，重新開啟沿用同一個（以 `am stack remove` 模擬） |
| 旋轉、背景 | 不重建頁面；背景時 `visibilityState` 為 hidden（音樂據此靜音） |
| 螢幕常亮 | 只在對局頁 |
| 實機（SM-S9310） | 發布版已安裝，伺服器與前景服務啟動正常 |

#### M3 實機驗收（使用者，SM-S9310）

大致測試正常；Host 熄屏時另一台電腦可連入開局對戰（當時經 USB 充電中，已持有 WakeLock 約 15 分鐘）。**熄屏滿 30 分鐘（拔除 USB）未測，暫緩。**

### 7.6 M4 結果（2026-12-04）

- `AndroidLanAddress`：只列熱點、Wi-Fi、有線、USB／藍牙共用介面，排序以熱點優先；行動網路與 VPN 不列。
- 大廳每次回到前景重查網址，App 內另外每 5 秒重查；沒有區域網路時隱藏 QR Code 與邀請連結，顯示「開啟 Wi-Fi 或熱點即可邀請同道」。桌機版沒有區網位址時行為不變。

| 項目 | 結果 |
|---|---|
| 模擬器：有網路 | QR 網址取 Wi-Fi 位址 |
| 模擬器：關閉 Wi-Fi 與行動網路，再開啟 | 提示出現、QR 隱藏；恢復網路後自動回復 |
| 模擬器（連接埠轉向連入）：建立、加入、觀戰、翻牌、斷線重連、認輸 | 全部通過 |
| 桌機版測試 | 163 項全過 |
| 實機 0.4 版經公司 Wi-Fi（電腦連入）：建立、加入、觀戰、翻牌、斷線重連、認輸 | 全部通過 |
| 實機位址偵測 | 只回報 Wi-Fi 位址，行動網路位址已排除 |
| **尚未驗證** | 熱點、另一支手機掃碼加入 |

### 7.7 M5 打包發布

**第一次**（只做一次，密碼由 keytool 直接詢問）：

```
powershell -ExecutionPolicy Bypass -File toolsndroid-signing\create-keystore.ps1
```

**每次發布**：

```
build-apk.bat                              # 版本號依 version.txt 與目前時間產生
build-apk.bat -Version 1.0.1209.1530       # 指定版本號
build-release.bat                          # APK、PC 版、安裝包用同一版號
```

- 流程：建置前端 → arm64 Release → 簽章 → `publish\WulinChess-v<版本>.apk`，最後印出簽章者。
- 金鑰預設在專案的 `keystore\wulinchess.keystore`；`/keystore/`、`*.keystore`、`*.jks` 都列入 `.gitignore`，版控上沒有備份，須另外保存。密碼只放在打包程序的環境變數，不寫入檔案或命令列。
- 版本號為 `<version.txt>.<月日>.<時分>`，前兩段在根目錄 `version.txt` 手動維護。versionCode 與版本號分開，取 2025-01-01 起算的分鐘數，只會往上升（月日時分跨年會歸零，不能拿來換算）。不改寫專案檔。
- `-DebugKey`：以開發用除錯金鑰打包，只供自己測試，檔名帶 `-debugkey`。
- App 圖示：自適應圖示，由 `tools/android-icon/make_icon.py` 從封面人物產生。
- `build.bat` 打包桌機版後會順便以 Android 目標編譯一次共用原始碼（未安裝 workload 則略過）。

| 驗證（除錯金鑰，1.0.0） | 結果 |
|---|---|
| APK 大小 | 37.4 MB（只含 arm64；先前含兩種架構為 52.5 MB） |
| 實機安裝與啟動 | 正常，版本 1.0.0 |
| 經 Wi-Fi：建立、加入、觀戰、重連、認輸；象棋與暗棋 AI 對 AI；爭霸賽文本 | 通過 |
| 腳本錯誤處理 | 沒有金鑰、版本格式錯誤時停止並說明 |
| 正式金鑰 1.0.0（`CN=WulinChess`，arm64，37.4 MB） | 解除舊版後全新安裝於 SM-S9310，啟動、前景服務、經 Wi-Fi 對戰與 AI 對局通過 |
| **尚未驗證** | 在另一支手機上安裝、正式版之間覆蓋安裝後資源換新 |

## 8. 預設決定（有不同想法請在 M0 前提出）

| # | 議題 | 預設 |
|---|---|---|
| 1 | 發布方式 | 直接傳 APK 安裝（側載），不上架 Google Play |
| 2 | 最低版本 | Android 8.0（API 26） |
| 3 | CPU 架構 | 正式版僅 arm64-v8a；開發時另建 x64 供模擬器 |
| 4 | 區網加入 | 保留，預設開啟 |
| 5 | App 名稱 | 棋盤論劍闖江湖 |
