# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## 專案狀態

暗棋玩法已完成；全盤象棋（明棋）開發中（計畫見 `docs/全盤象棋開發計畫.md`，M0～M7 完成）；絕技暗棋已完成（見 `docs/絕技暗棋開發計畫.md`，M0～M6）。UI 上三種棋為「標準暗棋／絕技暗棋／標準象棋」。技術堆疊如下：

- **前端**：Angular 21（TypeScript，NgModule + zone.js），搭配 `@microsoft/signalr` 客戶端
- **後端**：ASP.NET Core 10（C#），SignalR Hub，記憶體狀態（無資料庫）

```bash
# 前端 (Angular 21，位於 frontend/，需 Node.js 20.19+ / 22.12+ / 24+)
npm install                        # 安裝相依套件（首次）
npm run build                      # 編譯並輸出到 backend/WulinChess.Api/wwwroot/
npm run start                      # 啟動開發伺服器 http://localhost:4200

# 後端 (ASP.NET Core 10，位於 backend/，需 .NET 10 SDK)
dotnet build backend/WulinChess.Api/WulinChess.Api.csproj     # 建置
dotnet run --project backend/WulinChess.Api/WulinChess.Api.csproj  # 啟動（http://localhost:5000）
dotnet test backend/WulinChess.Tests                               # 測試

# Android 版 (backend/WulinChess.Android，需 .NET 10 android workload；先執行 npm run build)
dotnet build backend/WulinChess.Android/WulinChess.Android.csproj -c Release   # APK 在 bin/Release/net10.0-android/
build-apk.bat                      # 發布版：前端＋arm64＋正式金鑰簽章 → publish/（金鑰見 docs/Android版開發計畫.md 7.7）

# 版本號：<version.txt 的前兩段（手動維護）>.<月日>.<時分>，PC 與 Android 共用（tools/release/version.ps1）
# Android 的 versionCode 另取 2025-01-01 起算的分鐘數（只能往上升）
build-release.bat                  # APK＋PC＋安裝包，一次產生、三者同一版號；build-apk.bat／build.bat 單獨執行時各自取當下時間

# 一鍵打包成單一 .exe（Windows）
build.bat
# 或 Linux/Mac
bash build.sh
# 產出位於 publish/WulinChess.Api.exe，執行後開啟 http://localhost:5000
# build.bat 與 build.sh 皆為自含式發布，執行端不必安裝 .NET

# 電腦版安裝包（Windows，需 Inno Setup 6；先執行 build.bat）
installer\build-installer.bat      # 產出 installer/output/WulinChess-Setup-v<版本>.exe（版本號讀自 publish 的 exe）
# installer/WulinChess.iss 只收 exe、aspnetcorev2_inprocess.dll、appsettings.json、Content/、wwwroot/；publish 新增必要檔案時要一併加入
# 捷徑執行 installer/start-game.bat（啟動伺服器後開啟 http://localhost:5000）
```

## 架構說明

後端 SignalR Hub 扮演**狀態機**的角色，所有遊戲邏輯皆在伺服器端處理；前端僅負責顯示與輸入。

### 後端 (ASP.NET Core SignalR)

**啟動**：服務註冊與路由在 `WulinHost.Build`（桌機的 `Program.cs` 只是啟動外殼；Android 版外殼在 `backend/WulinChess.Android`，以連結方式編譯 Api 的原始碼，計畫見 `docs/Android版開發計畫.md`；前端以 `core/venue-tab.ts` 的 `isApp()` 判斷是否在 App 內，App 內不另開分頁）。內容檔一律經 `ContentPaths` 取得，不要直接用 `AppContext.BaseDirectory`；平台差異以介面（如 `ILanAddressProvider`）或 `Build` 的參數傳入，不寫 `#if ANDROID`。

**棋種抽象**：`GameRoom.Variant`（`Dark`｜`DarkSkill`｜`Xiangqi`）決定盤面尺寸、規則與 AI。規則實作 `IGameLogicService`（暗棋＝`GameLogicService`，起始盤面由 `DarkBoardFactory` 產生），以 `IGameRulesProvider.For(variant)` 取用；AI 實作 `IVariantAi`（暗棋＝`DarkChessAi`／`HardAiSearch`），`AiPlayerService` 只負責落子時機與廣播。新增棋種時各註冊一份即可。象棋規則在 `Services/Xiangqi/`：`XiangqiPosition`（局面、FEN、Zobrist）、`XiangqiMoveGen`（著法與將軍判定，規則與日後的 AI 共用）、`XiangqiLogicService`（勝負與和局，原因記在 `GameRoom.EndReason`）；`RepetitionJudge`（長將、長捉簡化棋例與 60 回合自然限著，規則見計畫書 2.6、2.7）、`XiangqiNotation`（中文記譜，存 `GameRoom.MoveList`）；AI 為 `XiangqiAi`／`XiangqiSearch`（迭代加深 Alpha-Beta）／`XiangqiEvaluator`（掌門人、一代宗師另啟用 `TranspositionTable` 等進階剪枝；開局庫 `XiangqiOpeningBook` 讀 `Content/xiangqi-openings.json`，以中文記譜撰寫，寫錯會在啟動時報錯），`GameRoom.PositionHistory`（局面雜湊、著法性質、是否吃子）供裁定與 AI 避免重複局面。暗棋的 50 步和局只套用於暗棋。`IGameLogicService.StartGame` 在每次開局時呼叫（象棋：先手方執紅）。`Tests` 的 `DarkChessPlayoutTests` 以固定種子重播 300 局比對指紋，刻意修改暗棋規則時才更新期望值。

**絕技暗棋**（`DarkSkill`）：標準暗棋加上每位人物一招、每局一次的絕技。只有真人能發動，AI 沒有絕技但要遵守效果。
- 規則層 `SkillDarkLogicService` 包住 `GameLogicService`（標準暗棋行為不變）；招式在 `Services/Skills/`，一招一個 `ISkill`（`SkillCatalog` 以人物 id 對應），發動、可否發動與每手結算在 `SkillEngine`，加強走法在 `SkillMoves`。本局狀態集中在 `GameRoom.Skill`（`SkillState`：各座位進度、持續效果、「這一手」加強、額外一步），每次開局重建。
- 通用限制：雙方各自前 3 手、盤上不足 5 枚時不能用；不能指定將／帥，絕技也吃不了將／帥；發動不佔手。
- **識破**：發動當下依 `SkillState.SuccessRate` 擲骰，失敗＝沒有任何效果但算用掉。一般對戰成功率 75%（`GameRoom.SkillSuccessRate` 預設值），爭霸賽三輪 75%／50%／20%（`TournamentRoom.RoundSkillSuccess`）。直接建立的 `SkillState`（測試）必定成功。
- AI：`SkillDarkAi` 沿用 `DarkChessAi`；`HardAiSearch` 讀取持續效果一併搜尋（沒有效果時行為與標準暗棋相同）。
- Hub：`UseSkill(targets)`、`GetSkillView()`、`SkipSkillStep()`；推送 `SkillUsed`、`SkillEffects`、`SkillPeek`（只給發動者，偷看結果不得進群組廣播）、`SkillStepSkipped`。
- 前端：`SkillService`（選目標與面板狀態）、對局頁的絕技列／橫幅／流星（時間常數在 `core/skill-timing.ts`）、選角確認視窗 `<app-character-confirm>`。台詞在 `wuxia.json` 各人物的 `skill` 與共用的 `skillCounter`；音效 `10-skill`、`11-skill-countered` 由 `tools/sfx-art/generate_skill.py` 產生。
- 爭霸賽只開放「自己下」，絕技每盤重置。

**`GameRoom` 資料模型**（記憶體儲存，無資料庫）：
- `Variant` — 棋種
- `RoomId` — 即場地 id（一個場地同時只有一局，12 個場地＝最多 12 局）
- `Players` — `[0]` 玩家A、`[1]` 玩家B；每個座位可為真人（連線 ID）、AI（`AI_A`/`AI_B`，含難度）或等待線上玩家加入的空位
- `Spectators` — 觀戰者連線（AI 對 AI 時的建立者）；沒有觀戰者也沒有連線中的真人時，對局結束並釋出場地
- `Board` — 棋子陣列（暗棋 4×8、象棋 10×9）（儲存棋子種類、正反面、顏色）
- `CurrentTurnConnectionId`、`Status`（`Waiting | InProgress | Finished`）

**對局流程**：選場地 → 設定玩家A（真人/AI＋人物＋AI 強度）→ 設定玩家B。第一個真人座位是建立者本人；兩個座位都是真人時，B 由線上加入者自選人物；兩個都是 AI 時建立者觀戰。先手隨機。有 AI 參與的對局不開放協議和局，改為連續 50 步無吃子/翻牌自動和局。連續 30 步無吃子/翻牌後（`GameEventService.AiPreferFlipIdle`），只要還有暗子，AI 只在翻子與吃子之間選擇。

**Hub 方法**（客戶端 → 伺服器）：
- `CreateMatch(venueId, seatA, seatB, variant)` — 在空場地建立對局（座位：`{ type: Human|Ai, characterId, difficulty }`；`variant`：`Dark`｜`DarkSkill`｜`Xiangqi`；絕技暗棋至少一個真人座位）
- `JoinVenue(venueId, characterId)` — 以自選人物加入場地中等待線上玩家的空位並開戰
- `WatchMatch(venueId)` — 以觀戰者身份進入進行中的對局（回傳 `GameStart`，前端進入觀戰模式）
- `SendQuickChat(index)` — 對戰中的真人玩家送出罐頭訊息（`wuxia.json` 的 `quickChats`，所有人物共用；只送索引，每人每 3 秒一則），以 `Dialogue`（event `QuickChat`）廣播成台詞泡泡
- `LeaveMatch()` — 取消等候、結束觀戰，或在進行中的對局認輸（開新局時也會自動離開舊局）
- `GetVenueStatuses()` — 各場地狀態與座位（變動時廣播 `VenuesUpdated`）
- `FlipCard(row, col)`、`MovePiece(fromRow, fromCol, toRow, toCol)` — 翻牌、移動或吃子；輪到 AI 座位時由 `AiPlayerService` 在背景落子（AI 對 AI 會連續進行）

**AI 難度**（以武林身份呈現，代碼由弱到強）：`Easy` 工讀生（隨機）、`Normal` 入門弟子（貪心吃最大）、`Advanced` 大師兄／`Hard` 掌門人／`Master` 一代宗師（共用 `HardAiSearch` Alpha-Beta 搜尋，差別在 `SearchProfile`：搜尋深度上限 2／3／6、吃子延伸 2／4／8、每步思考 0.8／1.8／3.2 秒；第 1 層不受時限）。三級都有：重複走位扣分只針對走到空格（紀錄取 `GameRoom.QuietMoves`，吃子或翻牌即清空）、這一手就吃子的小幅加分。只有 `Hard`／`Master` 啟用 `SearchFlipReply`（搜尋內部以「讓一手、對手接著走」近似翻牌，不可連讓兩手）與 `UseEndgame`（`DarkEndgame`：盤面全翻開且 ≤4 子時現場做逆向分析查表，電腦版與 Android 版相同）；`Advanced` 刻意不啟用，保持級距。
- `WatchOverview()` — 後台總覽頁（`/admin`）訂閱所有場地的即時盤面；總覽資料刻意不含連線 ID（`Reconnect` 以舊連線 ID 認人）

**武俠內容**：20 位人物、12 個場地（即 12 個線上對戰房間）與台詞放在 `backend/WulinChess.Api/Content/wuxia.json`（打包後在執行檔旁的 `Content/`），啟動時載入。人物頭像在 `frontend/src/assets/wuxia/avatars/`（由 `tools/avatar-art/extract_avatars.py` 從 5×4 合成圖 `tools/avatar-art/avatars-sheet.webp` 依序裁出）；12 張場地背景（`frontend/src/assets/wuxia/venues/*.webp`）由 `tools/venue-art/extract_from_sheet.py` 從 GPT 合成圖 `tools/venue-art/venues-sheet.jpg`（4×3、左上角印有場地名）裁出並抹除名稱；`tools/venue-art/draw.py` 是程式繪製的備用 SVG 版本。改完需重新打包。對局頁的背景以柔焦＋壓暗呈現。台詞由伺服器依事件（開局、吃士 `captureBig`、吃將帥放大絕招 `captureGeneral`、將／士被吃 `lostBig`、被炮轟、翻出己方將帥 `flipGeneral`、快輸了 `nearDefeat`（剩 ≤3 子且比對手少 ≥2 子，每局每人一次，優先於同一步的被吃台詞）、勝、負）挑選後以 `Dialogue` 廣播；`{opponent}` 會換成對手名字。棋步、勝負與台詞的廣播集中在 `GameEventService`（真人與 AI 共用）。吃將／帥時順序為：先送 `CaptureGeneral`（前端播大絕招 3.9 秒：蓄力 2.5 秒後爆發，期間不接受棋盤操作）→ 伺服器等 `UltimateShowTime`（4 秒）→ `PieceMoved`、對手台詞與勝負；招式台詞泡泡在演出結束後才冒出。象棋走另一條路徑（`BroadcastXiangqiMoveAsync`）：台詞事件為吃車 `captureBig`、將軍 `check`（每人間隔 6 步）、快輸了（子力落後超過一車半）、被炮打掉車馬炮、失車 `lostBig`；將死或困斃時順序為 `PieceMoved` → 停 0.9 秒 → `CaptureGeneral` → 演出播完 → `GameOver`；前端結算畫面再延後 3 秒（`MATE_BOARD_MS`）讓雙方看清終局盤面。人物的 `xiangqiLines` 有對應事件時取代 `lines`。

**武林盟主爭霸賽**（規格見 `docs/武林盟主爭霸賽.md`）：8 人淘汰賽（8→4→2→1），由 `TournamentService`（單例，記憶體）在背景推進——顯示對戰表（首次出現時七位對手逐一抽籤動畫；等主玩家按「開戰」，不自動倒數）→ 非主玩家場次各 50% 隨機（先結算但藏起來，主玩家的對局打完才公開）→ 開主玩家的對局 → 勝者晉級。
- Hub：`CreateTournament(mode, characterId, difficulty)`（`Human` 自己下／`Ai` 代打觀戰）、`GetTournament`、`TournamentReconnect(id, oldConnId)`、`SkipBracket`、`LeaveTournament`、`TournamentDraw`；伺服器推送 `TournamentUpdate`（`phase`：Bracket｜Playing｜Finished）與 `TournamentDrawAvailable`。
- 賽事對局是 `GameRoom`，`RoomId` 為 `t{賽事id}_{輪次}`、`TournamentId` 有值，**不佔場地**，也不進 `GetVenueStatuses`／`/admin`／`WatchMatch`；`VenueId` 只當背景主題（7 場各抽不同場地）。
- 對手強度依輪次：`Normal`／`Advanced`／`Master`。和局一律重打（座位對調、重洗棋盤、先手重抽），最多重打 2 次，第 3 次仍和局則抽籤；AI 對 AI 無暗子後 50 步自動和局，真人對 AI 無暗子後 20 步出現手動「和局重新再戰／和局抽籤」。賽事不開放協議和局與上訴。
- 結束判定經 `GameEventService.GameFinished` 回呼進賽事：真人投降／離開／斷線／逾時＝淘汰；AI 觀戰者離開（`RoomAbandoned`）＝賽事直接結束。賽事不佔房間時不受 `CleanUpService` 的 5 分鐘閒置清理影響，已結束的賽事保留 30 分鐘。
- 象棋版（規格見 `docs/象棋爭霸賽.md`）：`CreateTournament` 多帶 `variant`，一屆一種棋。和局由象棋規則判定；每場最多打 2 盤（重賽時上一盤黑方改執紅），仍和比終局子力（`XiangqiEvaluator.Material`）、相同抽籤，並送 `TournamentDecided` 給結算畫面。真人連續 60 步無吃子可手動提和；象棋賽事對局閒置逾時為 10 分鐘（`CleanUpService.TimeoutFor`）。上述暗棋的步數規則只適用暗棋賽事。
- 前端：`/tournament`（設定）、`/tournament/:id`（對戰表）；大廳的「參加爭霸賽」另開分頁（名稱 `wulinchess_tournament`，重複點會回到同一分頁），該分頁內的「返回大廳」改為「關閉分頁」、中途離開賽事後關閉分頁；`SignalrService` 以 sessionStorage `wulinchess_tournament` 記住賽事以重連；對局頁依 `GameState.tournamentId` 調整（無上訴、結束後回對戰表）。

**每次操作的伺服器端驗證**：
1. 發送者是否為當前行動玩家？
2. 移動路徑是否合法？（上下左右一格，砲有特殊規則）
3. 吃子是否符合等級規則？（將 > 士 > 象 > 車 > 馬 > 砲 > 卒，卒可吃將）
4. 將不可吃卒，卒只可吃將跟卒(最小吃最大)
5. 砲不可以直接吃鄰近棋子，一定要砲架翻山吃子，翻山吃子無階級限制皆可吃；砲移動（不吃子）時與其他棋子相同，只能上下左右走一格
6. 尚未翻開的暗子 一律不能直接吃或移動
**棋盤初始化**：建立 32 顆棋子陣列，以 Fisher-Yates 演算法洗牌，分配至 4×8 矩陣。

**每步限時**（`TurnClockService`）：暗棋 30 秒、絕技暗棋 45 秒、象棋 60 秒（`LimitFor`），只計真人的回合；AI 的回合與 AI 對 AI 不限時，一般場地與爭霸賽都適用。
- 從最近一步起算（開局等 `FirstMoveNotBefore`，即先攻／後攻動畫播完），超過限時再加 3 秒緩衝（`Grace`）判該真人負，`reason` 為 `Timeout`；斷線中的真人改由斷線保留機制處理。
- `GameStateDto.turnLimitSeconds`（`null`＝不限時）交給前端倒數：人物卡顯示秒數，最後 10 秒轉紅，輪到自己時最後 5 秒有提示音。前端只負責顯示，判定以伺服器為準。

**斷線與殘局**：
- 真人玩家與觀戰者斷線後都保留位置 `GameEventService.DisconnectGrace`（60 秒；觀戰者記在 `GameRoom.DisconnectedSpectators`，逾時仍無人觀看的 AI 對 AI 才結束並釋出場地），期間可重連（前端以 sessionStorage 記住對局，重新整理對局頁會自動以舊連線 ID 呼叫 `Reconnect` 接回）；逾時判對手勝（雙方都斷線則和局）。
- 對局中離開對局頁（含瀏覽器「上一頁」）會先以模態視窗確認，確認後判投降；也可按「投降」。全站不用原生 `confirm()`，一律用 `ConfirmDialogService.ask()`（視窗元件 `<app-confirm-dialog>` 放在 AppComponent）。
- `CleanUpService` 每分鐘檢查，超過 5 分鐘（`CleanUpService.RoomTimeout`）沒有棋步的房間會先結算再移除：有人斷線則斷線方判負，否則輪到的一方超時判負（真人回合通常會先被每步限時判定；象棋賽事的 10 分鐘亦同）。
- `GameOver` 帶 `reason`：`Forfeit`（認輸/中途離開）、`Disconnect`（斷線未歸）、`Timeout`（閒置逾時），結算畫面會顯示原因。

**SignalR Groups**：每個房間皆為一個 SignalR Group，確保廣播只在兩位玩家之間同步。

### 前端 (Angular 21)

- **`SignalrService`** — 封裝所有 Hub 通訊；`ready` 在連線建立後才 resolve
- **部署子路徑** — 可放在任意子路徑（`/`、`/chess/`、`/ChessGame/`…，例如 IIS 反向代理），前綴不寫死、不必重新打包。`index.html` 開頭的內嵌腳本以第一個應用程式路由（`lobby`／`game`／`tournament`／`admin`）之前的部分設定 `<base href>`；前綴本身不可取這四個名字。後端不處理前綴，代理須去掉前綴再轉給 `localhost:5000`，`/chess` 要先轉成 `/chess/`，並啟用 WebSocket。程式規則（`core/base-path.ts`）：HTTP 請求用相對路徑（`api/content`，不加開頭 `/`）；SignalR 與 `window.open`／`location.href` 用 `withBase()`；比對目前路徑用 `appPathname()`（不含前綴，勿直接用 `location.pathname`）；分享網址、QR Code 用 `location.origin + basePrefix()`；模板連結用相對路徑（`href="admin"`）。新增任何絕對路徑（`/xxx`）前先確認會不會在子路徑下失效
- **棋盤縮放** — `GameBoardComponent.computeCellSize()` 依版面寬高算格子大小（30～78px；寬度小於 500px 時縮小外圍留白，取 `innerWidth` 與 `clientWidth` 較小者），讓手機直向放得下 8 欄。後端對 `index.html` 回傳 `Cache-Control: no-cache`，重新打包後手機不會沿用舊版
- **象棋介面** — 對局頁依 `GameState.variant` 切換棋盤：象棋用 `XiangqiBoardComponent`（SVG 格線、棋子在交叉點、後傾 12 度、點選或拖曳走子、執黑時旋轉 180 度）。可走的點由伺服器下發（`GameStateDto`／`MoveResultDto` 的 `legalMoves`、`inCheck`），前端不重寫規則；象棋真人局隨時可提和。棋譜欄 `MoveListComponent`（寬度 ≥ 900px 固定在右側，否則由資訊列「棋譜」按鈕開合）。大廳在玩家A 步驟選棋種，場地卡片與 `/admin` 顯示棋種
- **音效** — `SoundService`（Web Audio；使用者第一次點擊或按鍵後才能發聲）播放 `frontend/src/assets/wuxia/sfx/*.mp3`（由 `tools/sfx-art/generate.py` 合成）：翻牌、移動、吃子、將軍示警、大絕招（爆發點 2.5 秒，與 scss 的 `$ult-burst` 一致）、勝／敗（與結算畫面同時）、奪得盟主（對戰表頁）。靜音開關 `<app-sound-toggle>`（只在對局頁；對戰表頁的奪冠歡呼沿用設定），存 localStorage `wulinchess_muted`
- **背景音樂** — `MusicService` 在對局頁循環播放場地曲目（`wuxia.json` 場地的 `music`，檔案在 `frontend/src/assets/wuxia/music/`，AAC 96 kbps `.m4a`），首尾交疊淡接；大絕招與勝負音效時壓低音量，分頁在背景時靜音；開關 `<app-music-toggle>` 與音效分開，存 localStorage `wulinchess_music_off`
- **開場封面** — 首次進首頁（`AppComponent`）以封面搭配 `assets/wuxia/music/00 開場音樂.m4a`（`core/intro-music.ts`，淡入淡出各 1 秒），封面長度跟著音樂；瀏覽器不允許自動播放時顯示「點一下進入江湖」；點封面可跳過；背景音樂關閉或載入失敗時為 2 秒無聲封面
- **`ContentService`** — 由 `/api/content` 取得人物與場地清單（不含台詞）
- **`ShareUrlService`** — 大廳右上角 QR Code 與等候邀請連結的網址根；以 localhost 開啟時改用 `/api/server-info` 回報的區域網路網址（實體網卡優先，可「換網址」切換並記住）
- **`GameStateService`** — 以 `BehaviorSubject<GameState>` 驅動響應式 UI；須在 `AppComponent` 就建立，否則會錯過 `GameStart`
- **頁面** — `/lobby`（12 個場地即時總覽；每個場地下方有狀態標籤與按鈕：空場→開新局、有人等候→加入戰局、對戰中→觀戰，皆以 `window.open` 另開分頁，分頁名稱 `wulinchess_venue_<id>`，見 `core/venue-tab.ts`）、`/lobby/venue/:venueId`（依場地狀態：玩家A → 玩家B 設定、加入等候中的對局，或自動進入觀戰；也是邀請連結／QR Code 的網址，舊的 `/lobby?venue=` 會導向這裡；場地分頁在取消等候、按「關閉分頁」或對局結束 10 秒後自動關閉；無法關閉時（如由邀請連結開啟）改回總覽。總覽按鈕會帶 `?expect=<按下時的場地狀態>`，與實際狀態不符時先提示（如「此戰局稍早已結束」）而不直接進入其他流程。總覽在回到前景（`visibilitychange`／`focus`）及 SignalR 重連後會重抓 `GetVenueStatuses`，補上手機暫停背景分頁時錯過的 `VenuesUpdated`）、`/game/:roomId`（人物面板、台詞氣泡、場地背景；AI 對 AI 為觀戰模式）、`/admin`（12 個場地即時總覽，寬螢幕依場地數排成兩列）
