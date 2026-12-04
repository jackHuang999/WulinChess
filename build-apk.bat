@echo off
rem  build-apk.bat -Version 1.0.0
rem  See tools\android-signing\build-apk.ps1 for options.
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0tools\android-signing\build-apk.ps1" %*
exit /b %errorlevel%
