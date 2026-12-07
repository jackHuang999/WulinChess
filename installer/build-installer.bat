@echo off
rem  build-installer.bat [version]   e.g. build-installer.bat 1.0.2
rem  Run build.bat in the project root first (it produces publish\).
setlocal
set ISCC=
if exist "%ProgramFiles(x86)%\Inno Setup 6\ISCC.exe" set ISCC=%ProgramFiles(x86)%\Inno Setup 6\ISCC.exe
if exist "%ProgramFiles%\Inno Setup 6\ISCC.exe" set ISCC=%ProgramFiles%\Inno Setup 6\ISCC.exe
if exist "%LOCALAPPDATA%\Programs\Inno Setup 6\ISCC.exe" set ISCC=%LOCALAPPDATA%\Programs\Inno Setup 6\ISCC.exe
if "%ISCC%"=="" (echo Inno Setup 6 not found. & exit /b 1)
if not exist "%~dp0..\publish\WulinChess.Api.exe" (echo publish\ not found. Run build.bat first. & exit /b 1)
if "%~1"=="" (
  "%ISCC%" "%~dp0WulinChess.iss"
) else (
  "%ISCC%" /DMyAppVersion=%~1 "%~dp0WulinChess.iss"
)
exit /b %errorlevel%
