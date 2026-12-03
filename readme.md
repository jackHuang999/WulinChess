
舊程序仍在執行中，需先強制終止：
pkill -f WulinChess.Api
後端重新編譯指令
dotnet build backend/WulinChess.Api/WulinChess.Api.csproj
若要直接執行：
dotnet run --project backend/WulinChess.Api/WulinChess.Api.cspr

單一 .exe 模式（給朋友用）
步驟 1：先 build Angular
cd /home/jack/projects/WulinChess/frontend
npm run build


步驟 2：發布後端為 .exe（Linux 版）

-- 封裝exe 其內包含 .NET 6.0 Runtime
cd /home/jack/projects/WulinChess
dotnet publish backend/WulinChess.Api/WulinChess.Api.csproj \
  -c Release -r win-x64 --self-contained true \
  -p:PublishSingleFile=true -o ./publish

--體積將從 ~82MB 縮小至 ~5–12MB。目標機器需預先安裝 .NET 6.0 Runtime。
  cd /home/jack/projects/WulinChess
dotnet publish backend/WulinChess.Api/WulinChess.Api.csproj \
  -c Release -r win-x64 --self-contained false \
  -p:PublishSingleFile=true -o ./publish


  或直接跑腳本（Windows 上）：


build.bat
步驟 3：執行

把 publish/WulinChess.Api.exe 傳給朋友

方式 A：朋友當 Host（兩人連同一台機器）

朋友的電腦執行 WulinChess.Api.exe
    ↓
朋友開瀏覽器 → http://localhost:5000         ✅
你開瀏覽器   → http://朋友的IP:5000         ✅  (需同一個網路/區網)
朋友需要：

開防火牆允許 port 5000
或用 ngrok 等工具對外穿透
方式 B：你自己當 Host（更常見）

你的電腦執行 WulinChess.Api.exe
    ↓
你開瀏覽器   → http://localhost:5000         ✅
朋友開瀏覽器 → http://你的IP:5000           ✅