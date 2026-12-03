@echo off
echo === 棋盤論劍闖江湖 - 建置腳本 ===

echo.
echo [1/3] 編譯 Angular 前端...
cd frontend
call npm run build
if %errorlevel% neq 0 (echo Angular 建置失敗！ & exit /b 1)
cd ..

echo.
echo [2/3] 發布後端為單一 .exe...
dotnet publish backend/WulinChess.Api/WulinChess.Api.csproj ^
  -c Release ^
  -r win-x64 ^
  --self-contained false ^
  -p:PublishSingleFile=true ^
  -o ./publish
if %errorlevel% neq 0 (echo 後端發布失敗！ & exit /b 1)

echo.
echo [3/3] 完成！
echo 執行檔位於：publish\WulinChess.Api.exe
echo 執行後開啟瀏覽器輸入 http://localhost:5000 即可遊玩
