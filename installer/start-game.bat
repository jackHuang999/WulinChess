@echo off
cd /d "%~dp0"
rem Start the server in its own window (close that window to stop the game), then open the browser.
start "WulinChess" "%~dp0WulinChess.Api.exe"
timeout /t 3 /nobreak >nul
start "" "http://localhost:5000"
