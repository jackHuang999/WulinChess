# 暗棋 AI 強度說明

AI 的計算全部在後端（伺服器端）執行，前端只負責顯示與輸入。大廳「AI 強度」預設為 **大師兄**。

## 五個強度等級

| 身份 | 代碼 | 演算法 | 搜尋深度上限 | 吃子延伸 | 每步思考 |
|---|---|---|---|---|---|
| 工讀生 | `Easy` | 完全隨機 | — | — | — |
| 入門弟子 | `Normal` | 有子就吃最大的，否則隨機翻牌 | 1 步 | — | — |
| 大師兄 | `Advanced` | Alpha-Beta 搜尋 | 2 層 | 2 層 | 0.8 秒 |
| 掌門人 | `Hard` | Alpha-Beta 搜尋 | 3 層 | 4 層 | 1.8 秒 |
| 一代宗師 | `Master` | Alpha-Beta 搜尋 | 6 層 | 8 層 | 3.2 秒 |

- **搜尋深度上限**：迭代加深最多往後推算幾層；實際深度受思考時間限制，先到者為準。
- **吃子延伸**：搜尋到底時若還有連續吃子，再延伸幾層把交換算完，避免送子。
- **每步思考**：第 1 層一定算完，之後超過時間就採用最後一個算完的深度結果。
- **久無進展**：連續 30 步沒有吃子或翻牌後，只要還有暗子，AI 只在翻子與吃子之間選擇（所有難度適用）。
- 所有難度每步至少間隔 0.8 秒（`MinMoveDelay`），思考時間計入其中。

## 搜尋型 AI（大師兄／掌門人／一代宗師）的特點

- 翻牌只在根節點計算，依剩餘暗子的種類與數量加權平均，取期望分數；搜尋內部以靜態評估近似。
- 評估函數：棋子價值（卒 = 100；砲 280 高於車、馬，因翻山吃子不限等級）＋ 行動力 ＋ 追擊。
- 重複走同一步會扣分，避免來回空轉；同分時加入些微隨機，讓每局走法不同。

## 手動調整位置

| 要調整的項目 | 檔案 |
|---|---|
| 三個搜尋型難度的深度、延伸、思考時間 | `backend/WulinChess.Api/Services/AiPlayerService.cs`（`AdvancedProfile` / `HardProfile` / `MasterProfile`） |
| 工讀生、入門弟子的邏輯 | 同上檔案的 `GetEasyMove` / `GetNormalMove` |
| AI 最短出手間隔 | 同上檔案的 `MinMoveDelay` |
| 棋子價值、行動力／追擊權重、重複扣分 | `backend/WulinChess.Api/Services/HardAiSearch.cs`（`BaseValue`、`MobilityWeight`、`PursuitWeight`、`RepetitionPenalty`） |
| 新增／刪除等級、顯示名稱 | 後端 `AiPlayerService.Difficulties` ＋ 前端 `frontend/src/app/models/content.model.ts`（`DIFFICULTIES` / `DIFFICULTY_LABEL`） |

修改後須執行 `build.bat` 重新打包才會生效。
