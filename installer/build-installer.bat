@echo off
rem  build-installer.bat [version]   default: the file version of publish\WulinChess.Api.exe
rem  Run build.bat in the project root first (it produces publish\).
setlocal
set ISCC=
if exist "%ProgramFiles(x86)%\Inno Setup 6\ISCC.exe" set ISCC=%ProgramFiles(x86)%\Inno Setup 6\ISCC.exe
if exist "%ProgramFiles%\Inno Setup 6\ISCC.exe" set ISCC=%ProgramFiles%\Inno Setup 6\ISCC.exe
if exist "%LOCALAPPDATA%\Programs\Inno Setup 6\ISCC.exe" set ISCC=%LOCALAPPDATA%\Programs\Inno Setup 6\ISCC.exe
if "%ISCC%"=="" (echo Inno Setup 6 not found. & exit /b 1)
if not exist "%~dp0..\publish\WulinChess.Api.exe" (echo publish\ not found. Run build.bat first. & exit /b 1)
set "VERSION=%~1"
if "%VERSION%"=="" for /f "usebackq delims=" %%v in (`powershell -NoProfile -Command "(Get-Item -LiteralPath '%~dp0..\publish\WulinChess.Api.exe').VersionInfo.FileVersion"`) do set "VERSION=%%v"
if "%VERSION%"=="" (echo Cannot read the version of publish\WulinChess.Api.exe & exit /b 1)
echo Installer version: %VERSION%
"%ISCC%" /DMyAppVersion=%VERSION% "%~dp0WulinChess.iss"
exit /b %errorlevel%
