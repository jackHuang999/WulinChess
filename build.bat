@echo off
echo === 棋盤論劍闖江湖 - 建置腳本 ===
rem  build.bat [版本號]；省略時依 version.txt 與目前時間產生
set "VERSION=%~1"
if "%VERSION%"=="" for /f "usebackq delims=" %%v in (`powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0tools\release\version.ps1"`) do set "VERSION=%%v"
if "%VERSION%"=="" (echo 無法取得版本號！ & exit /b 1)
echo 版本號：%VERSION%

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
  --self-contained true ^
  -p:PublishSingleFile=true ^
  -p:Version=%VERSION% -p:FileVersion=%VERSION% -p:InformationalVersion=%VERSION% ^
  -o ./publish
if %errorlevel% neq 0 (echo 後端發布失敗！ & exit /b 1)

echo.
echo [檢查] 共用原始碼能否以 Android 目標編譯...
dotnet workload list 2>nul | findstr /b /c:"android " >nul
if errorlevel 1 (
  echo 未安裝 .NET android workload，略過。
) else (
  dotnet build backend/WulinChess.Android/WulinChess.Android.csproj -t:Compile -c Release -v q --nologo
  if errorlevel 1 (echo Android 版編譯失敗！桌機版已打包完成，但請修正後再發布 APK。 & exit /b 1)
)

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
