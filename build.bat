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
if exist publish\WulinChess.Api.exe (2>nul (>>publish\WulinChess.Api.exe call ) || goto :running)
if exist publish\wwwroot rmdir /s /q publish\wwwroot
if exist publish\wwwroot goto :notcleared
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
exit /b 0

:running
echo publish\WulinChess.Api.exe 正在執行中，請先關閉再打包！
exit /b 1

:notcleared
echo 無法清除 publish\wwwroot，請關閉使用中的程式後再打包！
exit /b 1
