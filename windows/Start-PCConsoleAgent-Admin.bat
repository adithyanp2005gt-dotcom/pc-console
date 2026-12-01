@echo off
setlocal

echo Checking PC Console Agent executable...
set "EXE_PATH="
if exist "%~dp0PCConsole.Agent.exe" set "EXE_PATH=%~dp0PCConsole.Agent.exe"
if not defined EXE_PATH if exist "%~dp0dist\portable\PCConsole.Agent.exe" set "EXE_PATH=%~dp0dist\portable\PCConsole.Agent.exe"
if not defined EXE_PATH if exist "%LocalAppData%\Programs\PC Console\PCConsole.Agent.exe" set "EXE_PATH=%LocalAppData%\Programs\PC Console\PCConsole.Agent.exe"
if not defined EXE_PATH if exist "%~dp0PCConsole.Agent\bin\Debug\net8.0-windows\PCConsole.Agent.exe" set "EXE_PATH=%~dp0PCConsole.Agent\bin\Debug\net8.0-windows\PCConsole.Agent.exe"

if not defined EXE_PATH (
    echo Could not find PCConsole.Agent.exe. Run windows\build-release.ps1 first.
    pause
    exit /b 1
)

sc query PawnIO >nul 2>&1
if errorlevel 1 (
    echo.
    echo [Optional Driver] PawnIO is not installed yet.
    echo For CPU Package Power (W) and deeper AMD/Intel MSR sensors, install PawnIO:
    echo   winget install --exact --id namazso.PawnIO
    echo.
)

echo Stopping any currently running standard PC Console Agent...
taskkill /F /IM PCConsole.Agent.exe >nul 2>&1
timeout /t 1 /nobreak >nul

echo Launching PC Console Agent silently as Administrator (approve the UAC prompt)...
powershell -NoProfile -ExecutionPolicy Bypass -Command "Start-Process -FilePath '%EXE_PATH%' -ArgumentList '--no-browser' -WorkingDirectory (Split-Path -Parent '%EXE_PATH%') -Verb RunAs"
