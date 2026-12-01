@echo off
setlocal
echo Stopping any previously running PC Console Agent instance...
taskkill /F /IM PCConsole.Agent.exe >nul 2>&1
timeout /t 1 /nobreak >nul
cd /d "%~dp0PCConsole.Agent"
set DOTNET_ENVIRONMENT=Development
echo Starting PC Console Agent on your interactive Windows desktop...
if exist "%~dp0PCConsole.Agent\bin\Debug\net8.0-windows\PCConsole.Agent.exe" (
    "%~dp0PCConsole.Agent\bin\Debug\net8.0-windows\PCConsole.Agent.exe" --console
) else (
    dotnet run --no-launch-profile -- --console
)
echo.
echo PC Console Agent exited (code %ERRORLEVEL%).
pause
