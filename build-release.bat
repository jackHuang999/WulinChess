@echo off
rem  APK + PC + installer with one shared version.
rem  build-release.bat [version]
setlocal
cd /d "%~dp0"
set "RELEASE=%~1"
if "%RELEASE%"=="" for /f "usebackq delims=" %%v in (`powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0tools\release\version.ps1"`) do set "RELEASE=%%v"
if "%RELEASE%"=="" (echo Cannot get the version. & exit /b 1)
echo Release version: %RELEASE%

call "%~dp0build-apk.bat" -Version %RELEASE%
if errorlevel 1 exit /b 1
call "%~dp0build.bat" %RELEASE%
if errorlevel 1 exit /b 1
cd /d "%~dp0"
call "%~dp0installer\build-installer.bat" %RELEASE%
if errorlevel 1 exit /b 1
echo Done: %RELEASE%
