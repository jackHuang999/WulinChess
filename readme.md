# 棋盤論劍闖江湖

![棋盤論劍闖江湖](frontend/src/assets/wuxia/cover.webp)

武俠風格的線上象棋對戰遊戲，支援暗棋與全盤象棋（明棋）。用瀏覽器就能玩，同一個區域網路的手機掃 QR Code 即可加入。

## 遊戲畫面

### 大廳

![大廳：爭霸賽入口與各場地即時狀態](docs/screenshots/lobby.webp)

### 武林盟主爭霸賽

![爭霸賽的晉級對戰表](docs/screenshots/tournament.png)

### 對局

![對局畫面：人物面板、台詞與棋盤](docs/screenshots/game.webp)

### 全盤象棋

![象棋對局：棋盤、將軍提示、人物台詞與棋譜](docs/screenshots/xiangqi.png)

## 特色

- **兩種棋**：暗棋（4×8 半盤）與全盤象棋（9×10），開新局時選擇
- **12 個武林場地**：每個場地同時進行一局，大廳即時顯示各場地狀態
- **多種對戰組合**：真人對真人、真人對 AI、AI 對 AI（你在場邊觀戰）
- **20 位武俠人物**：開局、吃子、勝負各有台詞；暗棋吃掉將帥、象棋將死對手時施展大絕招
- **五級 AI**：工讀生、入門弟子、大師兄、掌門人、一代宗師，兩種棋都適用
- **武林盟主爭霸賽**：八強淘汰賽，可選暗棋或象棋，親自下場或交給 AI 代打
- **觀戰、罐頭訊息、斷線重連**
- **棋局總覽**（`/admin`）：一頁看完 12 個場地的即時盤面

## 遊戲規則

### 暗棋

使用 4×8 棋盤，開局時 32 顆棋子全部覆蓋。輪到自己時可以翻一顆棋、移動一步或吃子。第一顆翻開的棋子決定先手方的顏色。

| 規則 | 說明 |
| --- | --- |
| 移動 | 上下左右一格 |
| 階級 | 將 > 士 > 象 > 車 > 馬 > 砲 > 卒，可吃同級或較低級的棋子 |
| 卒與將 | 卒可以吃將，將不能吃卒 |
| 砲 | 移動時走一格；吃子時須沿直線隔著剛好一顆棋子（砲架），距離與階級不限 |
| 暗子 | 尚未翻開的棋子不能移動，也不能被吃 |
| 勝負 | 吃光對手棋子，或讓對手無棋可走 |
| 和局 | 全部翻開後雙方都無法再吃子，或長時間沒有進展時依對局類型判和 |

### 全盤象棋（明棋）

標準中國象棋：9×10 棋盤，32 顆棋子開局即明擺，紅方先走（誰執紅由系統隨機決定）。

| 規則 | 說明 |
| --- | --- |
| 走法 | 依中國象棋：馬有蹩腿、象有塞眼且不過河、將士不出九宮、炮隔一子吃子、兵卒過河後可橫走 |
| 將帥 | 雙方將帥不可在同一直線上照面；被將軍必須應將 |
| 勝負 | 將死對方，或讓對方無棋可走（困斃） |
| 長將、長捉 | 同一局面第 3 次出現時裁定：長將或長捉的一方判負，雙方情節相同則和局（採簡化棋例） |
| 和局 | 60 回合沒有吃子、雙方都沒有能過河進攻的棋子、300 回合上限，或雙方協議（真人對真人） |

操作與介面：

- 點選或拖曳棋子走子，可走的位置會標示出來；執黑時棋盤自動轉向
- 中文記譜的棋譜欄（手機按「棋譜」展開）
- AI 具備開局庫；掌門人與一代宗師使用更深的搜尋
- 人物會在將軍、吃車、失車時開口；將死時施展大絕招

詳細規則與設計見 [全盤象棋開發計畫](docs/全盤象棋開發計畫.md)。

## 開始遊玩

### 環境需求

- [.NET 10 SDK](https://dotnet.microsoft.com/download)
- [Node.js](https://nodejs.org/) 20.19+、22.12+ 或 24+

### 下載與安裝

```bash
git clone https://github.com/jackHuang999/WulinChess.git
cd WulinChess
cd frontend
npm install
cd ..
```

### 直接執行

```bash
cd frontend
npm run build
cd ..
dotnet run --project backend/WulinChess.Api/WulinChess.Api.csproj
```

開啟 <http://localhost:5000>。

### 執行測試

```bash
dotnet test backend/WulinChess.Tests
```

### 打包成單一執行檔

Windows：

```bat
build.bat
```

產出 `publish/WulinChess.Api.exe`，執行的電腦需安裝 .NET 10 的 ASP.NET Core Runtime。`Content/` 與 `wwwroot/` 要跟執行檔放在一起，分享時請複製整個 `publish` 資料夾。

Linux：

```bash
bash build.sh
```

產出 `publish/WulinChess.Api`（內含 Runtime）。

### 和朋友對戰

在一台電腦上執行遊戲，其他裝置連到同一個區域網路後，開啟 `http://<那台電腦的 IP>:5000`，或掃描大廳右上角的 QR Code。連不上時請確認防火牆已開放該連接埠。

要改用其他位址或連接埠：

```bash
WulinChess.Api.exe --urls http://0.0.0.0:5100
```

## 技術架構

| 部分 | 技術 |
| --- | --- |
| 前端 | Angular 21（TypeScript）、`@microsoft/signalr` |
| 後端 | ASP.NET Core 10（C#）、SignalR |
| 資料 | 記憶體狀態，無資料庫（重新啟動後對局不保留） |

所有遊戲邏輯與合法性驗證都在伺服器端，前端只負責顯示與輸入。

```
backend/    ASP.NET Core 專案（Content/ 放人物、場地、台詞與象棋開局庫）與測試專案
frontend/   Angular 專案
docs/       爭霸賽規格、象棋開發計畫、AI 強度說明、待辦功能
tools/      頭像、場地背景等圖片處理腳本
```

人物、場地與台詞定義在 `backend/WulinChess.Api/Content/wuxia.json`，修改後重新打包即可生效。

## 相關文件

- [全盤象棋開發計畫](docs/全盤象棋開發計畫.md)
- [武林盟主爭霸賽規格](docs/武林盟主爭霸賽.md)
- [象棋版爭霸賽規格](docs/象棋爭霸賽.md)
- [AI 強度說明](docs/AI強度說明.md)
- [待辦功能](docs/待辦功能.md)

## 授權條款

本專案以 [MIT License](LICENSE) 授權。
